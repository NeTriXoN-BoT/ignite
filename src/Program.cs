using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ignite
{
    sealed class Args
    {
        public bool Boot, Simulate, Demo, Real, AllThemes, Away, Register, Unregister;
        public string Snapshot, Info, Trace, Theme, Position, Lang, Variant = "faster";
        public double Scale = 1.5;

        public static Args Parse(string[] argv)
        {
            var a = new Args();
            for (int i = 0; i < argv.Length; i++)
            {
                string Next() => i + 1 < argv.Length ? argv[++i] : null;
                switch (argv[i].ToLowerInvariant())
                {
                    case "--boot": a.Boot = true; break;            // the sign-in task
                    case "--register": a.Register = true; break;    // installer: create or update the sign-in task
                    case "--unregister": a.Unregister = true; break; // uninstaller: delete the sign-in task
                    case "--simulate": a.Simulate = true; break;    // pretend you just signed in (nothing saved)
                    case "--demo": a.Demo = true; break;            // sample data
                    case "--away": a.Away = true; break;            // test: act as if nobody is at the PC
                    case "--last": break;                           // default: show the last measured boot
                    case "--snapshot": a.Snapshot = Next(); break;  // render PNG previews and exit
                    case "--info": a.Info = Next(); break;          // write what Ignite reads about this boot to a text file
                    case "--trace": a.Trace = Next(); break;        // with --simulate: write every ready-check sample to a file
                    case "--themes": a.AllThemes = true; break;     // with --snapshot: every theme
                    case "--real": a.Real = true; break;            // with --snapshot: use the real history
                    case "--theme": a.Theme = Next(); break;
                    case "--position": a.Position = Next(); break;
                    case "--lang": a.Lang = Next(); break;
                    case "--variant": a.Variant = (Next() ?? "faster").ToLowerInvariant(); break;
                    case "--scale": double.TryParse(Next(), NumberStyles.Float, CultureInfo.InvariantCulture, out a.Scale); break;
                }
            }
            return a;
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] argv)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => CrashReport(e.ExceptionObject as Exception);
            var a = Args.Parse(argv);
            // Exit code 0 = done, 2 = failed (the installer reports it).
            if (a.Register) return LogonTask.Register() == null ? 0 : 2;
            if (a.Unregister) return LogonTask.Unregister() == null ? 0 : 2;
            var cfg = Config.Load();
            if (a.Theme != null) cfg.Theme = a.Theme.ToLowerInvariant();
            if (a.Position != null) cfg.Position = Config.NormalizePosition(a.Position);
            if (a.Lang != null) cfg.Language = Config.NormalizeLanguage(a.Lang);
            L.Use(cfg.Language);
            if (a.Snapshot != null) return Snapshot.Render(a, cfg);
            if (a.Info != null) return WriteInfo(a.Info);

            // One sign-in instance and one "show" instance at most, so Start menu > Ignite still works while the
            // sign-in instance is waiting for the PC (or for you).
            bool boot = a.Boot || a.Simulate;
            using (var mutex = new Mutex(true, boot ? @"Local\Ignite.BootNotifier.Boot" : @"Local\Ignite.BootNotifier.Show", out bool owner))
            {
                if (!owner) return 0;
                return boot ? BootFlow(a, cfg) : Ui.ShowLast(a, cfg);
            }
        }

        /// <summary>
        /// Sign-in: read the boot, wait until the PC is ready, save it, then show the card.
        /// Nothing in here touches WPF, so its libraries load only when the card is actually needed.
        /// </summary>
        static int BootFlow(Args a, Config cfg)
        {
            var info = a.Simulate ? BootInfo.Simulated() : BootInfo.Read();
            var history = History.Load();
            if (!a.Simulate)
            {
                if (history.Any(h => h.BootId == info.BootId)) return 0;     // this boot is already measured
                if (!info.FirstSignIn) return 0;                             // someone signed in earlier in this boot
                if ((info.Logon - info.BootStart).TotalMilliseconds - info.SignInWaitMs > 15 * 60000) return 0; // not a boot sign-in
                if ((DateTime.Now - info.Logon).TotalMinutes > 15) return 0; // started too late to measure
            }
            cfg.SaveIfMissing();

            ReadyResult ready;
            if (a.Trace == null) ready = ReadyWatcher.Wait(info.Logon, cfg, a.Simulate);
            else
                using (var tw = new StreamWriter(a.Trace) { AutoFlush = true })
                    ready = ReadyWatcher.Wait(info.Logon, cfg, a.Simulate, tw);

            var rec = BootRecord.From(info, ready, StartupApps.Count());
            if (!a.Simulate) History.Append(rec);
            if (Native.FullscreenBusy()) return 0; // a game is already running: it was measured, don't pop over it
            return Ui.ShowBoot(rec, history, cfg, a.Simulate, ready.Ready, a.Away);
        }

        /// <summary>Only written when Ignite crashes, so a silent failure can be found.</summary>
        internal static void CrashReport(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Config.Dir);
                File.WriteAllText(Path.Combine(Config.Dir, "crash.txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + Environment.NewLine + ex);
            }
            catch { }
        }

        static int WriteInfo(string path)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var b = BootInfo.Read();
            long readMs = sw.ElapsedMilliseconds;
            var ci = CultureInfo.InvariantCulture;
            var history = History.Load();
            string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
            string disk = "unavailable (the ready check uses CPU and processes only)";
            using (var c = ReadyWatcher.OpenDiskCounter())
            {
                if (c != null)
                {
                    Thread.Sleep(500);
                    disk = c.InstanceName + " busy " + (100 - c.NextValue()).ToString("0.0", ci) + " %";
                }
            }
            var lines = new[]
            {
                "boot id        " + b.BootId,
                "kernel start   " + b.BootStart.ToString("yyyy-MM-dd HH:mm:ss.fff", ci),
                "sign-in        " + b.Logon.ToString("yyyy-MM-dd HH:mm:ss.fff", ci) + "   (session logon time: " + (Native.SessionLogonTime()?.ToString("HH:mm:ss.fff", ci) ?? "none") + ")",
                "firmware       " + Fmt.Sec(b.FirmwareMs),
                "loader         " + Fmt.Sec(b.LoaderMs),
                "windows        " + Fmt.Sec((b.Logon - b.BootStart).TotalMilliseconds) + "   (kernel start to sign-in)",
                "first sign-in  " + (b.FirstSignIn ? "yes" : "no, someone signed in earlier in this boot"),
                "boot type      " + b.BootType,
                "sign-in screen " + Fmt.Sec(b.SignInWaitMs) + " (left out of the boot time)",
                "explorer log   " + (ShellLog.Enabled() ? "on" : "OFF (only the settled-system check can be used)"),
                "apps launched  " + (ShellLog.Step(b.Logon, sid, "Finalize") is DateTime f ? f.ToString("HH:mm:ss.fff", ci) + "   (+" + Fmt.Sec((f - b.Logon).TotalMilliseconds) + " after sign-in)" : "not logged yet"),
                "run keys done  " + (ShellLog.RunKeysDone(b.Logon, sid, RunKeysWindowEnd(b.Logon)) is DateTime rk ? rk.ToString("HH:mm:ss.fff", ci) + "   (fallback signal)" : "not found"),
                "taskbar up     " + (ShellLog.Step(b.Logon, sid, "ImmersiveShellAndTaskbar") is DateTime tb ? tb.ToString("HH:mm:ss.fff", ci) : "not logged"),
                "startup apps   " + StartupApps.Count(),
                "disk counter   " + disk,
                "shell ready    " + Native.ShellReady(),
                "fullscreen     " + Native.FullscreenBusy(),
                "measured       " + (history.Any(h => h.BootId == b.BootId) ? "yes" : "no") + ", history has " + history.Count + " boots",
                "read took      " + readMs + " ms",
            };
            File.WriteAllLines(path, lines);
            return 0;
        }

        /// <summary>Run-key events after the sign-in window (an Explorer restart days later) say nothing about this boot.</summary>
        static DateTime RunKeysWindowEnd(DateTime logon)
        {
            var end = logon.ToUniversalTime().AddMinutes(15);
            return end < DateTime.UtcNow ? end : DateTime.UtcNow;
        }

    }

    /// <summary>
    /// Everything that needs WPF. Kept apart (and not inlined) so the WPF libraries are only loaded
    /// when a card is shown, not at every sign-in.
    /// </summary>
    static class Ui
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int ShowBoot(BootRecord rec, List<BootRecord> before, Config cfg, bool simulated, DateTime readyAt, bool away)
        {
            // Gave up waiting: never dress that up as a "ready" signal.
            Func<string> title = rec.Busy ? (Func<string>)(() => L.T("STILL BUSY", "NOCH BESCHÄFTIGT"))
                               : simulated ? (Func<string>)(() => L.T("SIMULATED BOOT", "SIMULIERTER START"))
                               : () => L.T("SYSTEM READY", "SYSTEM BEREIT");
            return Run(() => new NotifierWindow(rec, before, cfg, title, null, readyAt, away));
        }

        /// <summary>Start menu / no switch: the last measured boot, or a sample card if none yet.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int ShowLast(Args a, Config cfg)
        {
            var history = History.Load();
            BootRecord rec;
            List<BootRecord> before;
            Func<string> title, when;
            if (a.Demo || history.Count == 0)
            {
                Demo.Make(a.Variant, out rec, out before);
                title = () => L.T("PREVIEW", "VORSCHAU");
                when = () => L.T("sample data", "Beispieldaten");
            }
            else
            {
                rec = history[history.Count - 1];
                before = history.Take(history.Count - 1).ToList();
                var start = rec.Start;
                title = () => L.T("LAST BOOT", "LETZTER START");
                when = () => start.ToString(L.T("ddd d MMM, HH:mm", "ddd d. MMM, HH:mm"), L.Dates);
            }
            return Run(() => new NotifierWindow(rec, before, cfg, title, when, null, a.Away));
        }

        static int Run(Func<Window> make)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { e.Handled = true; Program.CrashReport(e.Exception); app.Shutdown(1); };
            app.Startup += (s, e) => make().Show();
            return app.Run();
        }
    }

    static class Demo
    {
        public static void Make(string variant, out BootRecord rec, out List<BootRecord> before)
        {
            var now = DateTime.Now;
            double[] totals = { 68.2, 66.9, 71.4, 65.0, 63.8, 69.9, 67.1, 66.0, 64.9, 70.2, 66.3 };
            before = new List<BootRecord>();
            if (variant != "first")
            {
                for (int i = 0; i < totals.Length; i++)
                {
                    double fw = 26226, ld = 1485, win = 22400 + (i % 3) * 450;
                    before.Add(new BootRecord
                    {
                        BootId = "demo" + i, Start = now.AddDays(i - totals.Length),
                        FirmwareMs = fw, LoaderMs = ld, WindowsMs = win, DesktopMs = totals[i] * 1000 - fw - ld - win,
                        StartupApps = 19,
                    });
                }
            }
            double desktop;
            switch (variant)
            {
                case "slower": desktop = 19800; break;
                case "best": desktop = 8900; break;
                case "busy": desktop = 180000; break;
                default: desktop = 13900; break;
            }
            rec = new BootRecord
            {
                BootId = "demo", Start = now.AddMinutes(-1),
                FirmwareMs = 26226, LoaderMs = 1485, WindowsMs = 22800, DesktopMs = desktop,
                Busy = variant == "busy", StartupApps = 19,
            };
        }
    }

    /// <summary>Renders previews to a PNG without showing a window (used to check the design).</summary>
    static class Snapshot
    {
        public static int Render(Args a, Config cfg)
        {
            try
            {
                Demo.Make(a.Variant, out var rec, out var before);
                if (a.Real)
                {
                    var h = History.Load();
                    if (h.Count > 0) { rec = h[h.Count - 1]; before = h.Take(h.Count - 1).ToList(); }
                }
                var stats = Stats.From(before, rec, cfg.Firmware);
                FrameworkElement root;

                if (a.AllThemes)
                {
                    var grid = new WrapPanel { Width = 3 * (CardView.CardWidth + 2 * CardView.Glow + 8), Background = new SolidColorBrush(Theme.Hex("#1A2030")) };
                    foreach (var th in Theme.All())
                    {
                        var c = new Config { Theme = th.Id, Firmware = cfg.Firmware, MaxWait = cfg.MaxWait };
                        grid.Children.Add(new Border { Margin = new Thickness(4), Child = new CardView(rec, stats, th, c, L.T("SYSTEM READY", "SYSTEM BEREIT"), "15:06", false) });
                    }
                    root = grid;
                }
                else
                {
                    var t = Theme.Get(cfg.Theme);
                    var row = new StackPanel { Orientation = Orientation.Horizontal };
                    string title = rec.Busy ? L.T("STILL BUSY", "NOCH BESCHÄFTIGT") : L.T("SYSTEM READY", "SYSTEM BEREIT");
                    row.Children.Add(Backdrop(0, new CardView(rec, stats, t, cfg, title, "15:06", false)));
                    row.Children.Add(Backdrop(1, new CardView(rec, stats, t, cfg, title, "15:06", false)));
                    row.Children.Add(Backdrop(2, new SettingsPanel(cfg, false, SettingsActions.None)));
                    root = row;
                }

                TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display);
                root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                root.Arrange(new Rect(root.DesiredSize));
                root.UpdateLayout();

                double s = a.Scale > 0 ? a.Scale : 1.5;
                var rtb = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * s), (int)Math.Ceiling(root.ActualHeight * s), 96 * s, 96 * s, PixelFormats.Pbgra32);
                rtb.Render(root);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (var fs = File.Create(a.Snapshot)) enc.Save(fs);
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(a.Snapshot + ".error.txt", ex.ToString()); } catch { }
                return 1;
            }
        }

        // 0 = dark wallpaper, 1 = bright wallpaper, 2 = mid tone for the settings panel
        static FrameworkElement Backdrop(int kind, FrameworkElement child)
        {
            Brush bg;
            if (kind == 0) bg = new LinearGradientBrush(Theme.Hex("#0F1A2E"), Theme.Hex("#3B2350"), 30);
            else if (kind == 1) bg = new LinearGradientBrush(Theme.Hex("#E8F1FA"), Theme.Hex("#F7DCC0"), 30);
            else bg = new LinearGradientBrush(Theme.Hex("#24435A"), Theme.Hex("#5A6B3C"), 60);
            var g = new Grid { Width = kind == 2 ? 360 : 560, Height = 640, Background = bg };
            child.HorizontalAlignment = HorizontalAlignment.Center;
            child.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(child);
            return g;
        }
    }
}
