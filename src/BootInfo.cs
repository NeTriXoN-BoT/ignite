using System;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Ignite
{
    /// <summary>
    /// Everything Windows already records about this boot. Reads the System event log and the registry,
    /// which works without admin rights.
    /// </summary>
    public sealed class BootInfo
    {
        /// <summary>When the Windows kernel started (local time).</summary>
        public DateTime BootStart;
        /// <summary>BIOS/UEFI POST, from power-on until the firmware starts the Windows boot manager.</summary>
        public double FirmwareMs;
        /// <summary>Windows boot manager + loader, until the kernel takes over.</summary>
        public double LoaderMs;
        /// <summary>When the user of this session signed in (local time).</summary>
        public DateTime Logon;
        /// <summary>Time spent at the sign-in screen (lock screen, typing a PIN or password). Not boot time.</summary>
        public double SignInWaitMs;
        public string BootType = "Full boot";

        public string BootId => BootStart.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);

        public static BootInfo Read()
        {
            var b = new BootInfo();
            var now = DateTime.Now;

            // Kernel start: Kernel-General 12 "The operating system started at system time ..."
            DateTime kernel = DateTime.MinValue;
            var ev12 = Events.Latest("Microsoft-Windows-Kernel-General", 12, out DateTime t12);
            var startTime = Events.Data(ev12, "StartTime");
            if (startTime != null && DateTime.TryParse(startTime, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime k))
                kernel = k.ToLocalTime();
            else if (ev12 != null)
                kernel = t12;
            if (kernel == DateTime.MinValue)
                kernel = now - TimeSpan.FromMilliseconds(Native.GetTickCount64());

            // Kernel-Boot 27 "The boot type was ..." is written on every start, Fast Startup included.
            var ev27 = Events.Latest("Microsoft-Windows-Kernel-Boot", 27, out DateTime t27);
            if (ev27 != null)
            {
                if (t27 > kernel.AddSeconds(60)) kernel = t27; // Fast Startup resumes the old kernel session
                switch (Events.Data(ev27, "BootType"))
                {
                    case "1": b.BootType = "Fast startup"; break;
                    case "2": b.BootType = "Resumed"; break;
                    default: b.BootType = "Full boot"; break;
                }
            }
            b.BootStart = kernel;

            // Firmware boot metrics: Kernel-Boot 30, milliseconds since power-on reset.
            var ev30 = Events.Latest("Microsoft-Windows-Kernel-Boot", 30, out DateTime t30);
            if (ev30 != null && Math.Abs((t30 - kernel).TotalSeconds) < 120)
            {
                double osStart = Events.Num(Events.Data(ev30, "StartOSImageStart"));
                double exitBs = Events.Num(Events.Data(ev30, "ExitBootServicesExit"));
                if (osStart > 0 && osStart < 600000)
                {
                    b.FirmwareMs = osStart;
                    if (exitBs > osStart && exitBs - osStart < 600000) b.LoaderMs = exitBs - osStart;
                }
            }

            // A BitLocker startup PIN is typed while the boot manager waits (Kernel-Boot 32): that is not boot time.
            double bitlockerMs = 0;
            var ev32 = Events.Latest("Microsoft-Windows-Kernel-Boot", 32, out DateTime t32);
            if (ev32 != null && Math.Abs((t32 - kernel).TotalSeconds) < 120)
            {
                bitlockerMs = Math.Min(Events.Num(Events.Data(ev32, "BitlockerUserInputTime")), b.LoaderMs);
                if (bitlockerMs > 0) b.LoaderMs -= bitlockerMs;
                else bitlockerMs = 0;
            }
            if (b.FirmwareMs <= 0)
            {
                try
                {
                    using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power"))
                        if (key?.GetValue("FwPOSTTime") is int fw && fw > 0 && fw < 600000) b.FirmwareMs = fw;
                }
                catch { }
            }

            // Sign-in: the session's logon time, else Winlogon 7001, else when this process started.
            var logon = Native.SessionLogonTime();
            if (logon == null || logon < kernel.AddSeconds(-5) || logon > now.AddSeconds(5))
            {
                var ev7001 = Events.Latest("Microsoft-Windows-Winlogon", 7001, out DateTime t7001);
                if (ev7001 != null && t7001 >= kernel) logon = t7001;
            }
            if (logon == null || logon < kernel)
                using (var me = Process.GetCurrentProcess()) logon = me.StartTime;
            b.Logon = logon.Value;
            b.SignInWaitMs = bitlockerMs + SignInWait(kernel, b.Logon);

            // Only the first sign-in after the boot is a boot. An earlier Winlogon 7001 (any user) means this
            // sign-in came later: a sign-out and back in, or a second account.
            b.FirstSignIn = Events.Find("System", 7001, kernel, b.Logon.AddSeconds(-3), false,
                                xml => xml.IndexOf("'Microsoft-Windows-Winlogon'", StringComparison.Ordinal) >= 0) == null;
            return b;
        }

        /// <summary>No one signed in earlier during this boot.</summary>
        public bool FirstSignIn = true;

        /// <summary>
        /// From the sign-in screen appearing (LogonUI asking Windows for the session, LSM event 59) until the person
        /// submitted their PIN/password (Winlogon "authentication started"). With automatic sign-in this is a few ms.
        /// Without the LogonUI marker it is 0: better to count a wait than to subtract real boot time.
        /// </summary>
        static double SignInWait(DateTime kernel, DateTime logon)
        {
            var auth = Events.Find("Microsoft-Windows-Winlogon/Operational", 1, kernel, logon.AddSeconds(2), last: true);
            if (auth == null) return 0;
            var screen = Events.Find("Microsoft-Windows-TerminalServices-LocalSessionManager/Operational", 59, kernel, auth.Value, false,
                             xml => xml.IndexOf("LogonUI.exe", StringComparison.OrdinalIgnoreCase) >= 0);
            if (screen == null || auth.Value <= screen.Value) return 0;
            return (auth.Value - screen.Value).TotalMilliseconds;
        }

        /// <summary>For --simulate: the real firmware numbers, but "you just signed in".</summary>
        public static BootInfo Simulated()
        {
            var b = Read();
            var now = DateTime.Now;
            b.Logon = now;
            b.BootStart = now.AddSeconds(-24);
            return b;
        }
    }

    static class Events
    {
        static readonly XNamespace Ns = "http://schemas.microsoft.com/win/2004/08/events/event";

        public static XElement Latest(string provider, int id, out DateTime created)
        {
            created = DateTime.MinValue;
            try
            {
                var q = new EventLogQuery("System", PathType.LogName,
                    $"*[System[Provider[@Name='{provider}'] and (EventID={id})]]") { ReverseDirection = true };
                using (var reader = new EventLogReader(q))
                using (var rec = reader.ReadEvent())
                {
                    if (rec == null) return null;
                    created = rec.TimeCreated ?? DateTime.MinValue;
                    return XElement.Parse(rec.ToXml());
                }
            }
            catch { return null; }
        }

        /// <summary>Time of the first (or last) event <paramref name="id"/> in a log between two moments that passes <paramref name="match"/>.</summary>
        public static DateTime? Find(string log, int id, DateTime from, DateTime to, bool last, Func<string, bool> match = null)
        {
            try
            {
                string f = Utc(from), t = Utc(to);
                var q = new EventLogQuery(log, PathType.LogName,
                    $"*[System[(EventID={id}) and TimeCreated[@SystemTime>='{f}' and @SystemTime<='{t}']]]") { ReverseDirection = last };
                using (var reader = new EventLogReader(q))
                {
                    for (int i = 0; i < 200; i++)
                    {
                        using (var rec = reader.ReadEvent())
                        {
                            if (rec == null) return null;
                            if (match == null || match(rec.ToXml())) return rec.TimeCreated;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Time of the first event matching an XPath query in a log, or null.</summary>
        public static DateTime? FirstTime(string log, string xpath)
        {
            try
            {
                using (var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, xpath)))
                using (var rec = reader.ReadEvent())
                    return rec?.TimeCreated;
            }
            catch { return null; }
        }

        /// <summary>XPath condition: logged at or after <paramref name="t"/> (event times are UTC).</summary>
        public static string Since(DateTime t) => "TimeCreated[@SystemTime>='" + Utc(t) + "']";

        /// <summary>XPath condition: logged at or before <paramref name="t"/>.</summary>
        public static string Until(DateTime t) => "TimeCreated[@SystemTime<='" + Utc(t) + "']";

        static string Utc(DateTime t) =>
            t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

        public static string Data(XElement ev, string name) =>
            ev?.Descendants(Ns + "Data").FirstOrDefault(x => (string)x.Attribute("Name") == name)?.Value;

        public static double Num(string v) =>
            double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double r) ? r : 0;
    }
}
