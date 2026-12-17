using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Ignite
{
    /// <summary>settings.ini in %LOCALAPPDATA%\Ignite. The popup's settings panel writes it too.</summary>
    public sealed class Config
    {
        public string Theme = "azure";
        /// <summary>auto (Windows display language), en or de.</summary>
        public string Language = "auto";
        public string Position = "bottom-right";
        public int Seconds = 15;
        public bool Sound = false;
        public bool Firmware = true;
        /// <summary>When nobody is at the PC, keep the card until mouse/keyboard is used, then count down.</summary>
        public bool WaitForMe = true;
        /// <summary>0 = auto: 8 % of the CPU or 0.75 busy cores, whichever is more.</summary>
        public double Cpu = 0;
        public double Disk = 40;
        public double Calm = 5;
        public int MaxWait = 300;

        public static string Dir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ignite Boot Notifier");

        /// <summary>Write to a temp file, then swap it in, so a crash or kill mid-write never leaves half a file.</summary>
        public static void WriteAtomic(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        static string FilePath => Path.Combine(Dir, "settings.ini");

        public static Config Load()
        {
            var c = new Config();
            try
            {
                if (!File.Exists(FilePath)) return c;
                foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == ';' || line[0] == '#' || line[0] == '[') continue;
                    int eq = line.IndexOf('=');
                    if (eq < 1) continue;
                    var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    var v = line.Substring(eq + 1).Trim();
                    switch (key)
                    {
                        case "theme": c.Theme = v.ToLowerInvariant(); break;
                        case "language": c.Language = NormalizeLanguage(v); break;
                        case "position": c.Position = NormalizePosition(v); break;
                        case "seconds": c.Seconds = Clamp(Int(v, c.Seconds), 4, 120); break;
                        case "sound": c.Sound = Bool(v, c.Sound); break;
                        case "firmware": c.Firmware = Bool(v, c.Firmware); break;
                        case "waitforme": c.WaitForMe = Bool(v, c.WaitForMe); break;
                        case "cpu": c.Cpu = v.Equals("auto", StringComparison.OrdinalIgnoreCase) ? 0 : Clamp(Num(v, c.Cpu), 2, 90); break;
                        case "disk": c.Disk = Clamp(Num(v, c.Disk), 1, 100); break;
                        case "calm": c.Calm = Clamp(Num(v, c.Calm), 1, 30); break;
                        case "maxwait": c.MaxWait = Clamp(Int(v, c.MaxWait), 20, 900); break;
                    }
                }
            }
            catch { }
            return c;
        }

        public void Save()
        {
            try
            {
                var ci = CultureInfo.InvariantCulture;
                var sb = new StringBuilder();
                sb.AppendLine("; Ignite boot notifier settings");
                sb.AppendLine("; The popup's settings panel (the ... button or a right-click) changes most of these for you.");
                sb.AppendLine();
                sb.AppendLine("; auto (the Windows display language), en (English) or de (Deutsch)");
                sb.AppendLine("language=" + Language);
                sb.AppendLine("; azure, violet, cyan, ember, toxic, crimson, rose, gold, ice, mono, windows (your Windows accent color)");
                sb.AppendLine("theme=" + Theme);
                sb.AppendLine("; bottom-right, bottom-left, top-right, top-left");
                sb.AppendLine("position=" + Position);
                sb.AppendLine("; how long the popup stays (it pauses while the mouse is on it)");
                sb.AppendLine("seconds=" + Seconds.ToString(ci));
                sb.AppendLine("; nobody at the PC when it is ready: keep the popup until mouse or keyboard is used, then count down");
                sb.AppendLine("waitforme=" + (WaitForMe ? "on" : "off"));
                sb.AppendLine("; soft chime when the PC is ready");
                sb.AppendLine("sound=" + (Sound ? "on" : "off"));
                sb.AppendLine("; count the BIOS/UEFI POST time in the total");
                sb.AppendLine("firmware=" + (Firmware ? "on" : "off"));
                sb.AppendLine();
                sb.AppendLine("; When is the PC \"ready\"? First Explorer must have launched all your startup apps.");
                sb.AppendLine("; Then, for calm seconds in a row: average CPU at or under cpu % (auto = 8 % or 0.75 busy");
                sb.AppendLine("; cores, whichever is more), the Windows drive at or under disk % busy, and no burst of new");
                sb.AppendLine("; processes. disk=100 ignores the drive.");
                sb.AppendLine("cpu=" + (Cpu > 0 ? Cpu.ToString(ci) : "auto"));
                sb.AppendLine("disk=" + Disk.ToString(ci));
                sb.AppendLine("calm=" + Calm.ToString(ci));
                sb.AppendLine("; stop waiting this many seconds after sign-in and show the time anyway");
                sb.AppendLine("maxwait=" + MaxWait.ToString(ci));
                WriteAtomic(FilePath, sb.ToString());
            }
            catch { }
        }

        public void SaveIfMissing()
        {
            if (!File.Exists(FilePath)) Save();
        }

        public static string NormalizeLanguage(string v)
        {
            v = (v ?? "").Trim().ToLowerInvariant();
            return v == "en" || v == "de" ? v : "auto";
        }

        public static string NormalizePosition(string v)
        {
            v = (v ?? "").Trim().ToLowerInvariant().Replace(' ', '-').Replace('_', '-');
            switch (v)
            {
                case "top-left": case "top-right": case "bottom-left": case "bottom-right": return v;
                default: return "bottom-right";
            }
        }

        public bool AtRight => Position.EndsWith("right", StringComparison.Ordinal);
        public bool AtBottom => Position.StartsWith("bottom", StringComparison.Ordinal);

        static int Int(string v, int d) =>
            int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) ? r : d;

        static double Num(string v, double d) =>
            double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double r)
            && !double.IsNaN(r) && !double.IsInfinity(r) ? r : d;

        static bool Bool(string v, bool d)
        {
            switch (v.ToLowerInvariant())
            {
                case "on": case "true": case "yes": case "1": return true;
                case "off": case "false": case "no": case "0": return false;
                default: return d;
            }
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
