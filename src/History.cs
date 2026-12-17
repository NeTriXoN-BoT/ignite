using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Ignite
{
    public sealed class BootRecord
    {
        public string BootId;
        public DateTime Start;
        public double FirmwareMs, LoaderMs, WindowsMs, DesktopMs;
        public bool Busy;
        public string BootType = "Full boot";
        public int StartupApps;
        /// <summary>Sign-in until Explorer had launched every startup app; -1 = not logged.</summary>
        public double AppsMs = -1;
        /// <summary>Time at the sign-in screen, left out of the boot time.</summary>
        public double SignInWaitMs;
        /// <summary>Which signal marked the startup apps as launched (explorer, run keys, settle only, timeout).</summary>
        public string How = "";

        /// <summary>Total wait. Without firmware it starts when the Windows boot manager starts.</summary>
        public double TotalMs(bool firmware) => (firmware ? FirmwareMs : 0) + LoaderMs + WindowsMs + DesktopMs;

        public static BootRecord From(BootInfo b, ReadyResult r, int startupApps) => new BootRecord
        {
            BootId = b.BootId,
            Start = b.BootStart,
            FirmwareMs = b.FirmwareMs,
            LoaderMs = b.LoaderMs,
            WindowsMs = Math.Max(0, (b.Logon - b.BootStart).TotalMilliseconds - b.SignInWaitMs),
            SignInWaitMs = b.SignInWaitMs,
            How = r.How ?? "",
            DesktopMs = Math.Max(0, (r.Ready - b.Logon).TotalMilliseconds),
            Busy = r.Busy,
            BootType = b.BootType,
            StartupApps = startupApps,
            AppsMs = r.AppsLaunched.HasValue ? Math.Max(0, (r.AppsLaunched.Value - b.Logon).TotalMilliseconds) : -1,
        };
    }

    /// <summary>history.csv in %LOCALAPPDATA%\Ignite, one line per measured boot.</summary>
    public static class History
    {
        const int Keep = 250;
        static string FilePath => Path.Combine(Config.Dir, "history.csv");
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        const string Header = "# boot id;kernel start;firmware ms;loader ms;windows ms (kernel to sign-in, sign-in screen left out);desktop ms (sign-in to ready);timed out;boot type;startup apps;apps launched ms (sign-in to Explorer finished launching them, -1 unknown);sign-in screen ms (not counted);ready signal";

        /// <summary>All readable boots, oldest first. A damaged line is skipped, never the whole file.</summary>
        public static List<BootRecord> Load()
        {
            var list = new List<BootRecord>();
            foreach (var line in RawLines() ?? new string[0])
                if (TryParse(line, out var r)) list.Add(r);
            return list;
        }

        /// <summary>Adds (or replaces) one boot. Lines that cannot be read are kept as they are, so nothing is lost.</summary>
        public static void Append(BootRecord r)
        {
            try
            {
                var lines = RawLines();
                if (lines == null) return; // the file exists but could not be read: never overwrite it
                var keep = new List<string>();
                foreach (var line in lines)
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    if (TryParse(line, out var x) && x.BootId == r.BootId) continue;
                    keep.Add(line);
                }
                keep.Add(Format(r));
                if (keep.Count > Keep) keep = keep.Skip(keep.Count - Keep).ToList();
                Config.WriteAtomic(FilePath, Header + Environment.NewLine + string.Join(Environment.NewLine, keep) + Environment.NewLine);
            }
            catch { }
        }

        /// <summary>The file's lines, an empty list when there is no file yet, or null when it exists but cannot be read.</summary>
        static string[] RawLines()
        {
            try { return File.Exists(FilePath) ? File.ReadAllLines(FilePath, Encoding.UTF8) : new string[0]; }
            catch { return null; }
        }

        static bool TryParse(string line, out BootRecord r)
        {
            r = null;
            if (string.IsNullOrEmpty(line) || line[0] == '#') return false;
            var p = line.Split(';');
            if (p.Length < 9) return false;
            if (!DateTime.TryParse(p[1], Ci, DateTimeStyles.RoundtripKind, out var start)) return false;
            if (!Num(p[2], out var fw) || !Num(p[3], out var ld) || !Num(p[4], out var win) || !Num(p[5], out var desk)) return false;
            if (!int.TryParse(p[8], NumberStyles.Integer, Ci, out var apps)) return false;
            r = new BootRecord
            {
                BootId = p[0], Start = start, FirmwareMs = fw, LoaderMs = ld, WindowsMs = win, DesktopMs = desk,
                Busy = p[6] == "1", BootType = p[7], StartupApps = apps,
                AppsMs = p.Length > 9 && Num(p[9], out var a) ? a : -1,
                SignInWaitMs = p.Length > 10 && Num(p[10], out var w) ? w : 0,
                How = p.Length > 11 ? p[11] : "",
            };
            return true;
        }

        static bool Num(string s, out double v) =>
            double.TryParse(s, NumberStyles.Float, Ci, out v) && !double.IsNaN(v) && !double.IsInfinity(v) && v >= -1;

        static string Format(BootRecord x) => string.Join(";", new[]
        {
            x.BootId, x.Start.ToString("o", Ci),
            x.FirmwareMs.ToString("0", Ci), x.LoaderMs.ToString("0", Ci), x.WindowsMs.ToString("0", Ci), x.DesktopMs.ToString("0", Ci),
            x.Busy ? "1" : "0", x.BootType, x.StartupApps.ToString(Ci),
            x.AppsMs.ToString("0", Ci), x.SignInWaitMs.ToString("0", Ci), x.How,
        });
    }

    /// <summary>What the card compares the current boot against.</summary>
    public sealed class Stats
    {
        public BootRecord Previous;
        public double BestMs, AvgMs, PrevBestMs;
        public bool IsBest, First;
        /// <summary>At least one boot (this one or an earlier one) finished before the time limit.</summary>
        public bool AnyFinished;
        /// <summary>Of the last (up to) 10 finished boots, how many were slower than this one.</summary>
        public int FasterThan, Compared;
        public List<double> RecentSeconds = new List<double>();

        public static Stats From(IList<BootRecord> before, BootRecord cur, bool firmware)
        {
            var s = new Stats();
            var all = before.Where(x => x.BootId != cur.BootId).ToList();
            double total = cur.TotalMs(firmware);
            s.First = all.Count == 0;
            s.Previous = all.LastOrDefault();
            var clean = all.Where(x => !x.Busy).ToList();
            s.AnyFinished = clean.Count > 0 || !cur.Busy;
            s.PrevBestMs = clean.Count > 0 ? clean.Min(x => x.TotalMs(firmware)) : double.NaN;
            s.IsBest = !cur.Busy && clean.Count >= 3 && total < s.PrevBestMs;
            s.BestMs = double.IsNaN(s.PrevBestMs) ? total : Math.Min(s.PrevBestMs, cur.Busy ? double.MaxValue : total);
            // Average of the last 10 finished boots (timed-out ones would drag it up), this one included if it finished.
            var lastTen = clean.Skip(Math.Max(0, clean.Count - 9)).Select(x => x.TotalMs(firmware)).ToList();
            if (!cur.Busy || lastTen.Count == 0) lastTen.Add(total);
            s.AvgMs = lastTen.Average();
            var compare = clean.Skip(Math.Max(0, clean.Count - 10)).ToList();
            s.Compared = compare.Count;
            s.FasterThan = compare.Count(x => x.TotalMs(firmware) > total);
            s.RecentSeconds = all.Skip(Math.Max(0, all.Count - 11)).Select(x => x.TotalMs(firmware) / 1000)
                                 .Concat(new[] { total / 1000 }).ToList();
            return s;
        }
    }
}
