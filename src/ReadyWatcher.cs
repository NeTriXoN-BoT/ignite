using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace Ignite
{
    public struct ReadyResult
    {
        public DateTime Ready;
        /// <summary>Explorer finished launching the startup apps (null if Windows did not log it).</summary>
        public DateTime? AppsLaunched;
        public bool Busy;
        /// <summary>Which signals decided "ready" (explorer, run keys, settle only, simulated, timeout; "+ no drive" etc.).</summary>
        public string How;
    }

    /// <summary>
    /// Decides when the PC is really ready to use:
    ///  1. Explorer has finished launching this user's startup apps (its "Finalize" sign-in step, Shell-Core event 9649).
    ///     Windows without those step events: the Run/RunOnce key launch events (9705/9706). Explorer logging nothing:
    ///     the taskbar must have been up for a while, and a longer, stricter quiet stretch is required.
    ///  2. From then on, the first stretch of a few seconds in which the system is settled: low CPU load (counted in busy
    ///     cores, so small CPUs get a tight limit too), the Windows drive quiet, and (almost) no new processes.
    /// The ready moment is the START of that settled stretch, so the waiting itself is not counted.
    /// Times are UTC plus a monotonic stopwatch, so clock changes (daylight saving, time sync) cannot skew the wait.
    /// </summary>
    public static class ReadyWatcher
    {
        const int IntervalMs = 500;

        struct Sample
        {
            public DateTime From; // UTC
            public double Cpu, Disk;
            public bool HasDisk;
            public int NewProcs;
        }

        public static ReadyResult Wait(DateTime logon, Config cfg, bool skipExplorer = false, TextWriter trace = null)
        {
            var clock = Stopwatch.StartNew();
            var logonUtc = logon.ToUniversalTime();
            var started = DateTime.UtcNow;
            double maxWaitMs = Math.Max(0, cfg.MaxWait * 1000.0 - (started - logonUtc).TotalMilliseconds);
            int cores = Math.Max(1, Environment.ProcessorCount);

            // CPU limits in busy cores: auto = 8 % of the CPU or 0.75 cores, whichever is more.
            // Spikes: one sample may go up to 3.5x that (at least 2 cores), but never above 90 %.
            double cpuLimit = cfg.Cpu > 0 ? cfg.Cpu : Math.Max(8, 75.0 / cores);
            double cpuSpike = Math.Min(90, Math.Max(cpuLimit * 3.5, 200.0 / cores));
            int need = Math.Max(4, (int)Math.Round(cfg.Calm * 1000 / IntervalMs));
            int maxNewProcs = Math.Max(1, need * 3 / 10);

            Task<PerformanceCounter> diskLoading = cfg.Disk < 100 ? Task.Run(() => OpenDiskCounter()) : null;
            PerformanceCounter disk = null;
            bool diskWeak = cfg.Disk < 100; // until the Windows drive's own counter is confirmed
            bool diskGaveUp = false;

            string sid = WindowsIdentity.GetCurrent().User?.Value;
            bool shellLogOn = skipExplorer || ShellLog.Enabled();
            DateTime? launched = skipExplorer ? started : (DateTime?)null;
            string how = skipExplorer ? "simulated" : null;
            bool stepsLogged = false;
            DateTime? shellUpSince = null;
            DateTime nextShellCheck = started;

            var samples = new List<Sample>();
            int scanFrom = -1; // first sample a settled stretch may start at; -1 until the apps are launched
            Native.GetSystemTimes(out long idle0, out long kern0, out long user0);
            var pids = new HashSet<uint>();
            var next = new HashSet<uint>();
            Pids(pids);
            DateTime prev = started;
            Log($"start {started.ToLocalTime():HH:mm:ss.fff} logon {logon:HH:mm:ss.fff} cores {cores} cpuLimit {cpuLimit:0.0}% spike {cpuSpike:0}% disk<= {cfg.Disk}% calm {need} samples, shell log {(shellLogOn ? "on" : "off")}");

            ReadyResult Result(DateTime readyUtc, bool busy) => new ReadyResult
            {
                Ready = readyUtc.ToLocalTime(), Busy = busy,
                How = (how ?? "timeout") + (cfg.Disk >= 100 ? "" : disk == null ? " + no drive" : diskWeak ? " + all drives" : ""),
                AppsLaunched = how == "explorer" || how == "run keys" ? launched?.ToLocalTime() : null,
            };

            void Launched(DateTime? at, string why)
            {
                launched = at; how = why;
                scanFrom = -1; // (re)start the search for a settled stretch from this point
                Log($"apps launched {at?.ToLocalTime():HH:mm:ss.fff} via {why}");
            }

            // Same numbers on every PC (decimal point, ":" between hours and minutes), whatever the Windows language.
            void Log(FormattableString line)
            {
                if (trace != null) trace.WriteLine(FormattableString.Invariant(line));
            }

            try
            {
                while (true)
                {
                    Thread.Sleep(IntervalMs);
                    var now = DateTime.UtcNow;

                    Native.GetSystemTimes(out long idle1, out long kern1, out long user1);
                    double total = (kern1 - kern0) + (user1 - user0); // kernel time includes idle time
                    double cpu = total > 0 ? Math.Max(0, 100.0 * (1 - (idle1 - idle0) / total)) : 0;
                    idle0 = idle1; kern0 = kern1; user0 = user1;

                    Pids(next);
                    int fresh = 0;
                    foreach (var p in next) if (!pids.Contains(p)) fresh++;
                    var swap = pids; pids = next; next = swap;

                    if (diskLoading != null && diskLoading.IsCompleted)
                    {
                        disk = diskLoading.Result;
                        diskLoading = null;
                        diskWeak = disk == null || disk.InstanceName == "_Total";
                        if (diskWeak) Stricter(ref need, ref maxNewProcs);
                        Log($"drive counter: {(disk == null ? "none" : disk.InstanceName)}");
                    }
                    double diskBusy = 0;
                    bool hasDisk = false;
                    if (disk != null)
                    {
                        try { diskBusy = Math.Max(0, Math.Min(100, 100 - disk.NextValue())); hasDisk = true; }
                        catch { disk.Dispose(); disk = null; diskWeak = true; Stricter(ref need, ref maxNewProcs); }
                    }

                    samples.Add(new Sample { From = prev, Cpu = cpu, Disk = diskBusy, HasDisk = hasDisk, NewProcs = fresh });
                    prev = now;
                    Log($"{now.ToLocalTime():HH:mm:ss.fff} cpu {cpu,5:0.0} disk {(hasDisk ? diskBusy.ToString("0.0", CultureInfo.InvariantCulture) : "-"),5} new {fresh}");

                    bool shellUp = Native.ShellReady();
                    if (shellUp && shellUpSince == null) shellUpSince = now;

                    // Step 1: has Explorer finished launching the startup apps? (Explorer's own signal always wins.)
                    if ((launched == null || how == "settle only") && now >= nextShellCheck && !skipExplorer)
                    {
                        nextShellCheck = now.AddSeconds(1);
                        double sinceLogon = (now - logonUtc).TotalSeconds;
                        var fin = shellLogOn ? ShellLog.Step(logon, sid, "Finalize") ?? ShellLog.Step(logon, sid, "DesktopStartupApps") : null;
                        if (fin != null) Launched(fin.Value.ToUniversalTime(), "explorer");
                        else if (launched == null)
                        {
                            if (shellLogOn && !stepsLogged) stepsLogged = ShellLog.Step(logon, sid, "ImmersiveShellAndTaskbar") != null;
                            // Older Windows (no step events), or Explorer logged its steps but never a last one.
                            if (shellLogOn && (!stepsLogged && sinceLogon > 30 || stepsLogged && sinceLogon > 180))
                            {
                                var rk = ShellLog.RunKeysDone(logon, sid, now);
                                if (rk != null) Launched(rk.Value.ToUniversalTime(), "run keys");
                            }
                            // Nothing logged at all: wait until the taskbar has been up for 30 s, then look for a
                            // longer, stricter quiet stretch from that moment on (never earlier).
                            if (launched == null && shellUpSince != null && (now - shellUpSince.Value).TotalSeconds >= 30
                                && (!shellLogOn || !stepsLogged && sinceLogon > 60 && !ShellLog.AnyRunKeyEvent(logon, sid)))
                            {
                                Stricter(ref need, ref maxNewProcs);
                                Launched(now, "settle only");
                            }
                        }
                    }
                    if (launched != null && scanFrom < 0)
                    {
                        DateTime after = launched.Value.AddMilliseconds(-250);
                        int first = samples.FindIndex(x => x.From >= after);
                        scanFrom = first < 0 ? samples.Count : first;
                    }

                    // Step 2: the first settled stretch that starts after the apps were launched.
                    bool diskPending = diskLoading != null && clock.Elapsed.TotalSeconds < 30;
                    if (diskLoading != null && !diskPending && !diskGaveUp)
                    {
                        diskGaveUp = true; // the drive counter is too slow to open: judge without it, but stricter
                        Stricter(ref need, ref maxNewProcs);
                    }
                    if (scanFrom >= 0 && !diskPending && shellUp)
                    {
                        for (; scanFrom + need <= samples.Count; scanFrom++)
                        {
                            if (!Settled(samples, scanFrom, need, cpuLimit, cpuSpike, disk != null ? cfg.Disk : -1, maxNewProcs)) continue;
                            var ready = samples[scanFrom].From;
                            if (ready < launched.Value) ready = launched.Value;
                            if (ready < logonUtc) ready = logonUtc;
                            Log($"ready {ready.ToLocalTime():HH:mm:ss.fff}");
                            return Result(ready, false);
                        }
                    }

                    if (clock.Elapsed.TotalMilliseconds >= maxWaitMs)
                    {
                        Log($"gave up waiting");
                        return Result(now, true);
                    }
                }
            }
            finally
            {
                disk?.Dispose();
                diskLoading?.ContinueWith(t => t.Result?.Dispose()); // a counter that arrives after we are done
            }
        }

        /// <summary>Less evidence (no drive counter, no Explorer signal): demand a longer, quieter stretch.</summary>
        static void Stricter(ref int need, ref int maxNewProcs)
        {
            need = Math.Max(need, 16);
            maxNewProcs = Math.Min(maxNewProcs, 1);
        }

        /// <param name="diskLimit">-1 = no drive counter on this PC, ignore the drive.</param>
        static bool Settled(List<Sample> s, int start, int count, double cpuLimit, double cpuSpike, double diskLimit, int maxNewProcs)
        {
            double cpuSum = 0, diskSum = 0;
            int procs = 0;
            for (int i = start; i < start + count; i++)
            {
                var x = s[i];
                if (x.Cpu > cpuSpike) return false;
                if (diskLimit >= 0 && !x.HasDisk) return false;
                cpuSum += x.Cpu;
                diskSum += x.Disk;
                procs += x.NewProcs;
            }
            return cpuSum / count <= cpuLimit
                && (diskLimit < 0 || diskSum / count <= diskLimit)
                && procs <= maxNewProcs;
        }

        /// <summary>% idle of the drive Windows lives on (the average over all drives would hide a busy C:).</summary>
        internal static PerformanceCounter OpenDiskCounter()
        {
            try
            {
                string sys = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\'); // "C:"
                var names = new PerformanceCounterCategory("PhysicalDisk").GetInstanceNames();
                string inst = names.FirstOrDefault(n => n.Split(' ').Any(p => p.Equals(sys, StringComparison.OrdinalIgnoreCase))) ?? "_Total";
                var c = new PerformanceCounter("PhysicalDisk", "% Idle Time", inst, true);
                c.NextValue();
                return c;
            }
            catch { return null; }
        }

        [DllImport("psapi.dll")]
        static extern bool EnumProcesses([Out] uint[] ids, int size, out int needed);

        static readonly uint[] PidBuf = new uint[8192];

        static void Pids(HashSet<uint> into)
        {
            into.Clear();
            if (EnumProcesses(PidBuf, PidBuf.Length * 4, out int needed))
                for (int i = 0; i < needed / 4; i++) into.Add(PidBuf[i]);
        }
    }

    /// <summary>Explorer's sign-in events in Microsoft-Windows-Shell-Core/Operational, for this user only.</summary>
    static class ShellLog
    {
        const string Log = "Microsoft-Windows-Shell-Core/Operational";

        public static bool Enabled()
        {
            try { using (var c = new EventLogConfiguration(Log)) return c.IsEnabled; }
            catch { return false; }
        }

        static string Filter(int id, DateTime logon, string sid) =>
            "(EventID=" + id + ") and " + Events.Since(logon.AddSeconds(-2))
            + (sid != null ? " and Security[@UserID='" + sid + "']" : "");

        /// <summary>Event 9649 = an Explorer sign-in step finished ("Finalize" is the last one).</summary>
        public static DateTime? Step(DateTime logon, string sid, string step) =>
            Events.FirstTime(Log, "*[System[" + Filter(9649, logon, sid) + "] and EventData[Data[@Name='psz']='" + step + "']]");

        public static bool AnyRunKeyEvent(DateTime logon, string sid) =>
            Events.FirstTime(Log, "*[System[" + Filter(9705, logon, sid) + "]]") != null;

        /// <summary>
        /// Fallback for Windows without the step events: every Run/RunOnce key enumeration that started (9705) has
        /// finished (9706), the main Run key was among them, and nothing new came for 30 s
        /// (the 32-bit Run key runs in its own process and can start ~10 s after the 64-bit one). Returns the last one.
        /// </summary>
        public static DateTime? RunKeysDone(DateTime logon, string sid, DateTime nowUtc)
        {
            try
            {
                string xpath = "*[System[((EventID=9705) or (EventID=9706)) and " + Events.Since(logon.AddSeconds(-2))
                             + " and " + Events.Until(nowUtc)
                             + (sid != null ? " and Security[@UserID='" + sid + "']" : "") + "]]";
                int open = 0, n = 0;
                bool runDone = false;
                DateTime last = DateTime.MinValue;
                using (var reader = new EventLogReader(new EventLogQuery(Log, PathType.LogName, xpath)))
                {
                    for (EventRecord rec; n < 500 && (rec = reader.ReadEvent()) != null; n++)
                    {
                        using (rec)
                        {
                            open += rec.Id == 9705 ? 1 : -1;
                            if (rec.Id == 9706 && rec.ToXml().IndexOf(@"CurrentVersion\Run<", StringComparison.OrdinalIgnoreCase) >= 0) runDone = true;
                            if (rec.TimeCreated.HasValue && rec.TimeCreated.Value > last) last = rec.TimeCreated.Value;
                        }
                    }
                }
                if (n == 0 || open > 0 || !runDone || (nowUtc - last.ToUniversalTime()).TotalSeconds < 30) return null;
                return last;
            }
            catch { return null; }
        }
    }
}
