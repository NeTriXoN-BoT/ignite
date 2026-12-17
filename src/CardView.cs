using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Ignite
{
    static class Fmt
    {
        public static string Sec(double ms) => (ms / 1000).ToString("0.0", L.Num) + " s";

        /// <summary>The gauge number: "64.4" seconds, or "3:02" minutes from 100 s on.</summary>
        public static void Big(double ms, out string number, out string unit)
        {
            double s = Math.Max(0, ms / 1000);
            if (s < 99.95) { number = s.ToString("0.0", L.Num); unit = L.T("SECONDS", "SEKUNDEN"); return; }
            number = MinSec(s);
            unit = L.T("MINUTES", "MINUTEN");
        }

        /// <summary>A whole boot in the same unit as the gauge: "63.8 s", or "2:08 min" from 100 s on.</summary>
        public static string Total(double ms) => ms / 1000 < 99.95 ? Sec(ms) : MinSec(Math.Max(0, ms / 1000)) + " min";

        static string MinSec(double seconds)
        {
            int whole = (int)Math.Round(seconds);
            return (whole / 60).ToString(CultureInfo.InvariantCulture) + ":" + (whole % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>WPF has no letter-spacing, so caps labels get hair spaces between the letters.</summary>
        public static string Spaced(string s) => string.Join(" ", s.Select(c => c.ToString()));

        public static Duration D(int ms) => new Duration(TimeSpan.FromMilliseconds(ms));
        public static TimeSpan T(int ms) => TimeSpan.FromMilliseconds(ms);
    }

    /// <summary>Grid that clips its children to its own rounded corners.</summary>
    sealed class ClipGrid : Grid
    {
        public double Radius = 15;

        protected override Size ArrangeOverride(Size size)
        {
            var r = base.ArrangeOverride(size);
            Clip = new RectangleGeometry(new Rect(r), Radius, Radius);
            return r;
        }
    }

    /// <summary>
    /// The boot card: a gauge ring split into firmware / Windows / desktop, the verdict, the breakdown,
    /// the boot history and a button to the startup apps.
    /// </summary>
    public sealed class CardView : Grid
    {
        public const double CardWidth = 468, Glow = 22, Pad = 20;
        const double G = 140, R = 55, Thick = 9, GapDeg = 2.4;

        internal static readonly Color TextHi = Theme.Hex("#F3F6FB"), TextMid = Theme.Hex("#A9B3C6"), TextLow = Theme.Hex("#6E7A90");
        internal static readonly Color Good = Theme.Hex("#34D399"), Warn = Theme.Hex("#FBBF24");
        internal static readonly FontFamily Display = new FontFamily("Bahnschrift");
        internal static readonly FontFamily Ui = new FontFamily("Segoe UI Variable Text, Segoe UI");
        internal static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        public readonly Border CardBorder;
        public readonly ScaleTransform ProgressScale = new ScaleTransform(1, 1);
        public event Action CloseClicked, MenuClicked, Clicked, StartupClicked;

        sealed class Phase { public string Name; public double Ms; public Color Color; }

        readonly Theme t;
        readonly BootRecord rec;
        readonly Stats st;
        readonly Config cfg;
        readonly bool animate;
        readonly double totalMs;
        readonly List<Phase> phases = new List<Phase>();
        readonly List<Action> intro = new List<Action>();
        readonly List<Path> arcs = new List<Path>();
        TextBlock gaugeNum, gaugeUnit;
        Rectangle progress;
        Run whenRun;
        readonly Border glowLayer;
        const double GlowRest = 0.5;

        public CardView(BootRecord rec, Stats st, Theme t, Config cfg, string title, string when, bool animate)
        {
            this.rec = rec; this.st = st; this.t = t; this.cfg = cfg; this.animate = animate;
            totalMs = rec.TotalMs(cfg.Firmware);
            if (cfg.Firmware && rec.FirmwareMs > 0) // VMs and old BIOS PCs report no firmware time
                phases.Add(new Phase { Name = "Firmware (BIOS)", Ms = rec.FirmwareMs, Color = t.Muted });
            phases.Add(new Phase { Name = L.T("Windows start", "Windows-Start"), Ms = rec.LoaderMs + rec.WindowsMs, Color = t.Accent });
            phases.Add(new Phase { Name = L.T("Desktop + startup apps", "Desktop + Autostart-Apps"), Ms = rec.DesktopMs, Color = t.Accent2 });

            Margin = new Thickness(Glow);
            Children.Add(new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Theme.Hex("#0A0D14")),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 24, ShadowDepth = 5, Direction = 270, Opacity = 0.55 },
            });
            // The accent glow sits on its own cached layer: the blur is computed once, and "breathing"
            // (while waiting for you) only changes the layer's opacity.
            glowLayer = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Theme.Hex("#0A0D14")),
                Effect = new DropShadowEffect { Color = t.Accent, BlurRadius = 30, ShadowDepth = 0, Opacity = 0.85 },
                CacheMode = new BitmapCache(),
                Opacity = GlowRest,
            };
            Children.Add(glowLayer);

            CardBorder = new Border
            {
                Width = CardWidth,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1),
                BorderBrush = new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop(Theme.A(t.Accent, 0xB0), 0),
                    new GradientStop(Color.FromArgb(0x1C, 255, 255, 255), 0.45),
                    new GradientStop(Theme.A(t.Accent2, 0x70), 1),
                }, new Point(0, 0), new Point(1, 1)),
                Background = new LinearGradientBrush(
                    Theme.A(Theme.Mix(Theme.Hex("#121826"), t.Accent, 0.10), 0xF7),
                    Theme.A(Theme.Mix(Theme.Hex("#080B12"), t.Accent, 0.05), 0xF7),
                    new Point(0, 0), new Point(0.4, 1)),
                Cursor = Cursors.Arrow,
            };
            CardBorder.MouseLeftButtonUp += (s, e) => Clicked?.Invoke();
            CardBorder.MouseRightButtonUp += (s, e) => { e.Handled = true; MenuClicked?.Invoke(); };
            Children.Add(CardBorder);

            var inner = new ClipGrid();
            CardBorder.Child = inner;
            inner.Children.Add(Blob(t.Accent, 0x48, 380, 280, new Thickness(-170, -160, 0, 0), HorizontalAlignment.Left, VerticalAlignment.Top));
            inner.Children.Add(Blob(t.Accent2, 0x26, 360, 260, new Thickness(0, 0, -180, -170), HorizontalAlignment.Right, VerticalAlignment.Bottom));
            inner.Children.Add(GridPattern());
            inner.Children.Add(Sweep());

            var content = new StackPanel { Margin = new Thickness(Pad, 13, Pad, 15) };
            inner.Children.Add(content);
            content.Children.Add(Header(title, when));

            var body = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(G) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var gauge = Gauge();
            body.Children.Add(gauge);
            var info = Info();
            SetColumn(info, 1);
            body.Children.Add(info);
            content.Children.Add(body);

            content.Children.Add(new Rectangle
            {
                Height = 1,
                Margin = new Thickness(0, 14, 0, 0),
                Fill = new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(0x1E, 255, 255, 255), 0.5),
                    new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 1),
                }, 0),
            });
            content.Children.Add(Footer());

            progress = new Rectangle
            {
                Height = 2,
                VerticalAlignment = VerticalAlignment.Bottom,
                Fill = new LinearGradientBrush(t.Accent, t.Accent2, 0),
                RenderTransformOrigin = new Point(0, 0.5),
                RenderTransform = ProgressScale,
                Opacity = 0.9,
                IsHitTestVisible = false,
            };
            inner.Children.Add(progress);
        }

        public void SetPinned(bool pinned) => progress.Visibility = pinned ? Visibility.Hidden : Visibility.Visible;

        public void SetWhen(string text)
        {
            if (whenRun != null) whenRun.Text = "   " + text;
        }

        /// <summary>Waiting for you to come back: the glow breathes slowly so the card catches the eye.</summary>
        /// <remarks>
        /// It breathes for the first two minutes (when you are most likely to glance over), then holds a steady
        /// bright glow, so a card left waiting for hours costs next to nothing.
        /// </remarks>
        public void SetWaiting(bool on)
        {
            int token = ++waitToken;
            glowLayer.BeginAnimation(OpacityProperty, null);
            if (!on)
            {
                glowLayer.Opacity = GlowRest;
                return;
            }
            glowLayer.Opacity = GlowAwake;
            var breathe = new DoubleAnimation(0.3, GlowAwake, Fmt.D(1600))
            {
                AutoReverse = true, RepeatBehavior = new RepeatBehavior(37), // 37 x 3.2 s = about 2 minutes, ends bright
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop,
            };
            Timeline.SetDesiredFrameRate(breathe, 20); // a slow, soft change: 20 fps is plenty
            breathe.Completed += (s, e) => { if (token == waitToken) glowLayer.Opacity = GlowAwake; };
            glowLayer.BeginAnimation(OpacityProperty, breathe);
        }

        int waitToken;
        const double GlowAwake = 1;

        /// <summary>Runs the entrance: gauge sweep and count-up, staggered rows, sparkline draw.</summary>
        public void StartIntro()
        {
            if (!animate) return;
            foreach (var a in intro) a();
            var start = DateTime.Now;
            EventHandler tick = null;
            tick = (s, e) =>
            {
                double p = Math.Max(0, Math.Min(1, ((DateTime.Now - start).TotalMilliseconds - 250) / 1400));
                double eased = 1 - Math.Pow(1 - p, 3);
                DrawGauge(eased);
                Fmt.Big(totalMs * eased, out string num, out string unit);
                gaugeNum.Text = num;
                gaugeUnit.Text = Fmt.Spaced(unit);
                if (p >= 1) CompositionTarget.Rendering -= tick;
            };
            CompositionTarget.Rendering += tick;
        }

        // ---------- header ----------

        FrameworkElement Header(string title, string when)
        {
            var g = new Grid();
            foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });

            g.Children.Add(Pulse());

            var tt = Text(Fmt.Spaced(title), 11, TextHi, FontWeights.SemiBold, Display);
            tt.Margin = new Thickness(9, 0, 0, 0);
            SetColumn(tt, 1);
            g.Children.Add(tt);

            var right = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), FontFamily = Display };
            right.Inlines.Add(new Run(Fmt.Spaced("IGNITE")) { Foreground = new SolidColorBrush(TextLow), FontWeight = FontWeights.SemiBold, FontSize = 9.5 });
            whenRun = new Run("   " + when) { Foreground = new SolidColorBrush(TextMid), FontSize = 11 };
            right.Inlines.Add(whenRun);
            SetColumn(right, 2);
            g.Children.Add(right);

            var more = IconButton("", L.T("Settings", "Einstellungen"), () => MenuClicked?.Invoke());
            SetColumn(more, 3);
            g.Children.Add(more);
            var close = IconButton("", L.T("Close", "Schließen"), () => CloseClicked?.Invoke());
            SetColumn(close, 4);
            g.Children.Add(close);
            return g;
        }

        FrameworkElement Pulse()
        {
            var g = new Grid { Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center };
            var state = rec.Busy ? Warn : Good; // amber when Ignite gave up waiting: that is not a "go"
            var ringScale = new ScaleTransform(1, 1);
            var ring = new Ellipse
            {
                Width = 8, Height = 8,
                Stroke = new SolidColorBrush(state), StrokeThickness = 1.4,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = ringScale,
                Opacity = 0,
            };
            var dot = new Ellipse
            {
                Width = 8, Height = 8,
                Fill = new SolidColorBrush(state),
                Effect = new DropShadowEffect { Color = state, BlurRadius = 9, ShadowDepth = 0, Opacity = 0.9 },
            };
            g.Children.Add(ring);
            g.Children.Add(dot);
            if (animate)
            {
                intro.Add(() =>
                {
                    // A few beats when the card appears, then it rests (no endless redraws).
                    var beats = new RepeatBehavior(5);
                    var grow = new DoubleAnimation(1, 2.6, Fmt.D(1700)) { RepeatBehavior = beats, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                    ringScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                    ringScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                    ring.BeginAnimation(OpacityProperty, new DoubleAnimation(0.9, 0, Fmt.D(1700)) { RepeatBehavior = beats });
                });
            }
            return g;
        }

        Border IconButton(string glyph, string tip, Action click)
        {
            var tb = new TextBlock
            {
                Text = glyph, FontFamily = Icons, FontSize = 10.5,
                Foreground = new SolidColorBrush(TextMid),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            var b = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(7),
                Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(2, 0, 0, 0),
                Child = tb, ToolTip = tip,
            };
            b.MouseEnter += (s, e) => { b.Background = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)); tb.Foreground = new SolidColorBrush(TextHi); };
            b.MouseLeave += (s, e) => { b.Background = Brushes.Transparent; tb.Foreground = new SolidColorBrush(TextMid); };
            b.MouseLeftButtonDown += (s, e) => e.Handled = true;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return b;
        }

        // ---------- gauge ----------

        static Point P(double deg, double r)
        {
            double a = deg * Math.PI / 180;
            return new Point(G / 2 + r * Math.Sin(a), G / 2 - r * Math.Cos(a));
        }

        static Geometry Arc(double fromDeg, double sweepDeg, double r)
        {
            if (sweepDeg <= 0.05) return Geometry.Empty;
            sweepDeg = Math.Min(sweepDeg, 359.9);
            var fig = new PathFigure { StartPoint = P(fromDeg, r), IsClosed = false, IsFilled = false };
            fig.Segments.Add(new ArcSegment(P(fromDeg + sweepDeg, r), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true));
            var geo = new PathGeometry();
            geo.Figures.Add(fig);
            return geo;
        }

        FrameworkElement Gauge()
        {
            var root = new Grid { Width = G, Height = G, VerticalAlignment = VerticalAlignment.Center };
            var c = new Canvas { Width = G, Height = G };

            var glow = new Ellipse
            {
                Width = 2 * R - 6, Height = 2 * R - 6,
                Fill = new RadialGradientBrush(Theme.A(t.Accent, 0x34), Theme.A(t.Accent, 0x00)),
            };
            Canvas.SetLeft(glow, G / 2 - R + 3); Canvas.SetTop(glow, G / 2 - R + 3);
            c.Children.Add(glow);

            for (int i = 0; i <= 27; i++)
            {
                double a = -135 + i * 10;
                bool major = i % 3 == 0;
                var p1 = P(a, R + 10);
                var p2 = P(a, R + (major ? 15.5 : 12.5));
                c.Children.Add(new Line
                {
                    X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y,
                    Stroke = new SolidColorBrush(Color.FromArgb(major ? (byte)0x5A : (byte)0x28, 255, 255, 255)),
                    StrokeThickness = major ? 1.4 : 1,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                });
            }

            var innerRing = new Ellipse { Width = 2 * (R - 13), Height = 2 * (R - 13), Stroke = new SolidColorBrush(Color.FromArgb(0x12, 255, 255, 255)), StrokeThickness = 1 };
            Canvas.SetLeft(innerRing, G / 2 - R + 13); Canvas.SetTop(innerRing, G / 2 - R + 13);
            c.Children.Add(innerRing);

            c.Children.Add(new Path
            {
                Data = Arc(-135, 270, R),
                Stroke = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255)),
                StrokeThickness = Thick,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            });

            var seg = new Canvas { Width = G, Height = G, Effect = new DropShadowEffect { Color = t.Accent, BlurRadius = 12, ShadowDepth = 0, Opacity = 0.75 } };
            for (int i = 0; i < phases.Count; i++)
            {
                var p = new Path
                {
                    Stroke = new SolidColorBrush(phases[i].Color),
                    StrokeThickness = Thick,
                    StrokeStartLineCap = i == 0 ? PenLineCap.Round : PenLineCap.Flat,
                    StrokeEndLineCap = i == phases.Count - 1 ? PenLineCap.Round : PenLineCap.Flat,
                };
                arcs.Add(p);
                seg.Children.Add(p);
            }
            c.Children.Add(seg);
            root.Children.Add(c);

            var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            Fmt.Big(animate ? 0 : totalMs, out string num, out string unit);
            gaugeNum = new TextBlock
            {
                Text = num, FontFamily = Display, FontSize = 34, FontWeight = FontWeights.SemiBold,
                Foreground = new LinearGradientBrush(TextHi, Theme.Mix(TextHi, t.Accent2, 0.45), 90),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Typography.SetNumeralAlignment(gaugeNum, FontNumeralAlignment.Tabular);
            gaugeUnit = Text(Fmt.Spaced(unit), 8.5, TextLow, FontWeights.SemiBold, Display);
            gaugeUnit.HorizontalAlignment = HorizontalAlignment.Center;
            gaugeUnit.Margin = new Thickness(0, -3, 0, 0);
            center.Children.Add(gaugeNum);
            center.Children.Add(gaugeUnit);
            root.Children.Add(center);

            DrawGauge(animate ? 0 : 1);
            return root;
        }

        void DrawGauge(double p)
        {
            double reveal = 270 * p;
            double sum = phases.Sum(x => x.Ms);
            if (sum <= 0) sum = 1;
            double cursor = 0;
            for (int i = 0; i < phases.Count; i++)
            {
                double span = 270 * phases[i].Ms / sum;
                double draw = i < phases.Count - 1 ? Math.Max(0.8, span - GapDeg) : span;
                double visible = Math.Max(0, Math.Min(draw, reveal - cursor));
                arcs[i].Data = Arc(-135 + cursor, visible, R);
                cursor += span;
            }
        }

        // ---------- verdict + breakdown ----------

        FrameworkElement Info()
        {
            var sp = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

            var label = Text(Fmt.Spaced(L.T("BOOT TIME", "STARTZEIT")), 9.5, TextLow, FontWeights.SemiBold, Display);
            sp.Children.Add(label);

            var head = Text(Headline(), 15.5, TextHi, FontWeights.SemiBold, Ui);
            head.TextWrapping = TextWrapping.Wrap;
            head.Margin = new Thickness(0, 2, 0, 0);
            sp.Children.Add(head);
            FadeIn(head, 350);

            var chip = Chip();
            chip.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(chip);
            FadeIn(chip, 1250, 380, 4);

            var legend = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            double sum = Math.Max(1, phases.Sum(x => x.Ms));
            for (int i = 0; i < phases.Count; i++)
            {
                var ph = phases[i];
                var row = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 5, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(15) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

                var dot = new Ellipse
                {
                    Width = 7, Height = 7, Fill = new SolidColorBrush(ph.Color), VerticalAlignment = VerticalAlignment.Center,
                    Effect = new DropShadowEffect { Color = ph.Color, BlurRadius = 7, ShadowDepth = 0, Opacity = 0.8 },
                };
                row.Children.Add(dot);
                var name = Text(ph.Name, 12, TextMid, FontWeights.Normal, Ui);
                SetColumn(name, 1); row.Children.Add(name);
                var val = Text(Fmt.Sec(ph.Ms), 13, TextHi, FontWeights.SemiBold, Display);
                Typography.SetNumeralAlignment(val, FontNumeralAlignment.Tabular);
                SetColumn(val, 2); row.Children.Add(val);
                var pct = Text(Math.Round(100 * ph.Ms / sum).ToString(CultureInfo.InvariantCulture) + L.T("%", " %"), 11, TextLow, FontWeights.Normal, Display);
                pct.HorizontalAlignment = HorizontalAlignment.Right;
                SetColumn(pct, 3); row.Children.Add(pct);

                legend.Children.Add(row);
                FadeIn(row, 500 + i * 140);
            }
            sp.Children.Add(legend);

            if (rec.SignInWaitMs >= 1000)
            {
                var note = Text("+ " + Fmt.Sec(rec.SignInWaitMs) + L.T(" at the sign-in screen, not counted", " am Anmeldebildschirm, nicht mitgezählt"), 10.5, TextLow, FontWeights.Normal, Ui);
                note.Margin = new Thickness(15, 6, 0, 0);
                sp.Children.Add(note);
                FadeIn(note, 950);
            }
            return sp;
        }

        string Headline()
        {
            if (rec.Busy) return L.T("Your PC stayed busy", "Der PC war lange ausgelastet");
            if (st.First) return L.T("First measured boot", "Erster gemessener Start");
            if (st.IsBest) return L.T("Your fastest boot yet", "Schnellster Start bisher");
            int n = st.Compared, k = st.FasterThan;
            if (n < 3) return L.T("Booted and ready to go", "Hochgefahren und bereit");
            if (k == n) return L.T($"Faster than all of your last {n} boots", $"Schneller als die letzten {n} Starts");
            if (k == 0) return L.T($"Slower than your last {n} boots", $"Langsamer als die letzten {n} Starts");
            return L.T($"Faster than {k} of your last {n} boots", $"Schneller als {k} der letzten {n} Starts");
        }

        FrameworkElement Chip()
        {
            string text;
            Color c;
            if (rec.Busy)
            {
                text = L.T($"Still working {cfg.MaxWait} s after sign-in", $"{cfg.MaxWait} s nach Anmeldung noch beschäftigt");
                c = Warn;
            }
            else if (st.First)
            {
                text = L.T("Every next boot is compared with it", "Jeder weitere Start wird damit verglichen");
                c = t.Accent2;
            }
            else
            {
                double diff = totalMs - st.Previous.TotalMs(cfg.Firmware);
                if (Math.Abs(diff) < 500) { text = L.T("≈ same as last boot", "≈ so schnell wie beim letzten Start"); c = TextMid; }
                else if (diff < 0) { text = "▼ " + Fmt.Sec(-diff) + L.T(" faster than last boot", " schneller als beim letzten Start"); c = Good; }
                else { text = "▲ " + Fmt.Sec(diff) + L.T(" slower than last boot", " langsamer als beim letzten Start"); c = Warn; }
            }
            var label = Text(text, 11.5, c, FontWeights.SemiBold, Ui);
            label.TextWrapping = TextWrapping.Wrap;
            return new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 3, 9, 4),
                Background = new SolidColorBrush(Theme.A(c, 0x1E)),
                BorderBrush = new SolidColorBrush(Theme.A(c, 0x55)),
                BorderThickness = new Thickness(1),
                Child = label,
            };
        }

        // ---------- footer ----------

        FrameworkElement Footer()
        {
            var g = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });

            var spark = Spark();
            g.Children.Add(spark);

            // No finished boot yet (only timed-out ones): a "best" or "average" would be made up.
            var best = Stat(L.T("BEST", "BESTZEIT"), st.AnyFinished ? Fmt.Total(st.BestMs) : "–");
            SetColumn(best, 2); g.Children.Add(best);
            var avg = Stat(L.T("AVERAGE", "SCHNITT"), st.AnyFinished ? Fmt.Total(st.AvgMs) : "–");
            SetColumn(avg, 3); g.Children.Add(avg);

            var btn = StartupButton();
            SetColumn(btn, 4); g.Children.Add(btn);
            FadeIn(g, 650);
            return g;
        }

        FrameworkElement Spark()
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 132 };
            var v = st.RecentSeconds;
            sp.Children.Add(Text(Fmt.Spaced(v.Count >= 2 ? L.T($"LAST {v.Count} BOOTS", $"LETZTE {v.Count} STARTS") : L.T("HISTORY", "VERLAUF")), 9, TextLow, FontWeights.SemiBold, Display));
            if (v.Count < 2)
            {
                var hint = Text(L.T("fills up over the next boots", "füllt sich mit den nächsten Starts"), 11, TextMid, FontWeights.Normal, Ui);
                hint.Margin = new Thickness(0, 3, 0, 0);
                hint.TextWrapping = TextWrapping.Wrap;
                sp.Children.Add(hint);
                return sp;
            }

            const double w = 104, h = 20;
            double min = v.Min(), max = v.Max();
            if (max - min < 1) { min -= 0.5; max += 0.5; }
            var pts = new PointCollection();
            for (int i = 0; i < v.Count; i++)
                pts.Add(new Point(i * w / (v.Count - 1), 2 + (1 - (v[i] - min) / (max - min)) * h));

            var canvas = new Canvas { Width = w, Height = h + 4, Margin = new Thickness(0, 5, 0, 0) };

            var fig = new PathFigure { StartPoint = new Point(0, h + 4), IsClosed = true };
            foreach (var p in pts) fig.Segments.Add(new LineSegment(p, false));
            fig.Segments.Add(new LineSegment(new Point(w, h + 4), false));
            var geo = new PathGeometry(); geo.Figures.Add(fig);
            var area = new Path { Data = geo, Fill = new LinearGradientBrush(Theme.A(t.Accent2, 0x3C), Theme.A(t.Accent2, 0x00), 90) };
            canvas.Children.Add(area);

            var line = new Polyline
            {
                Points = pts, StrokeThickness = 1.7,
                Stroke = new LinearGradientBrush(t.Accent, t.Accent2, 0),
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            };
            canvas.Children.Add(line);

            var last = pts[pts.Count - 1];
            var dot = new Ellipse
            {
                Width = 7, Height = 7, Fill = new SolidColorBrush(t.Accent2),
                Effect = new DropShadowEffect { Color = t.Accent2, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.9 },
            };
            Canvas.SetLeft(dot, last.X - 3.5); Canvas.SetTop(dot, last.Y - 3.5);
            canvas.Children.Add(dot);
            sp.Children.Add(canvas);

            if (animate)
            {
                double len = 0;
                for (int i = 1; i < pts.Count; i++) len += (pts[i] - pts[i - 1]).Length;
                double units = len / line.StrokeThickness + 2;
                line.StrokeDashArray = new DoubleCollection { units, units };
                line.StrokeDashOffset = units;
                area.Opacity = 0; dot.Opacity = 0;
                intro.Add(() =>
                {
                    line.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(units, 0, Fmt.D(900)) { BeginTime = Fmt.T(750), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
                    area.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Fmt.D(500)) { BeginTime = Fmt.T(1200) });
                    dot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Fmt.D(250)) { BeginTime = Fmt.T(1600) });
                });
            }
            return sp;
        }

        FrameworkElement Stat(string label, string value)
        {
            var sp = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Text(Fmt.Spaced(label), 9, TextLow, FontWeights.SemiBold, Display));
            var v = Text(value, 14, TextHi, FontWeights.SemiBold, Display);
            v.Margin = new Thickness(0, 2, 0, 0);
            sp.Children.Add(v);
            return sp;
        }

        FrameworkElement StartupButton()
        {
            var normal = new LinearGradientBrush(Theme.A(t.Accent, 0x3A), Theme.A(t.Accent2, 0x26), 0);
            var hot = new LinearGradientBrush(Theme.A(t.Accent, 0x66), Theme.A(t.Accent2, 0x44), 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Text(L.T("Startup apps", "Autostart-Apps"), 12, TextHi, FontWeights.SemiBold, Ui));
            var pill = new Border
            {
                Margin = new Thickness(7, 0, 0, 0), Padding = new Thickness(6, 0, 6, 1), CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(0x2A, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Child = Text(rec.StartupApps.ToString(CultureInfo.InvariantCulture), 11, TextHi, FontWeights.SemiBold, Display),
            };
            row.Children.Add(pill);
            var chevron = new TextBlock { Text = "", FontFamily = Icons, FontSize = 9, Foreground = new SolidColorBrush(TextMid), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 1, 0, 0) };
            row.Children.Add(chevron);

            var b = new Border
            {
                Margin = new Thickness(16, 0, 0, 0), Padding = new Thickness(11, 6, 9, 7),
                CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Center,
                Background = normal, BorderBrush = new SolidColorBrush(Theme.A(t.Accent, 0x90)), BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand, Child = row, ToolTip = L.T("Open Settings > Apps > Startup", "Öffnet Einstellungen > Apps > Autostart"),
            };
            b.MouseEnter += (s, e) => b.Background = hot;
            b.MouseLeave += (s, e) => b.Background = normal;
            b.MouseLeftButtonDown += (s, e) => e.Handled = true;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; StartupClicked?.Invoke(); };
            return b;
        }

        // ---------- background layers ----------

        static Ellipse Blob(Color c, byte alpha, double w, double h, Thickness m, HorizontalAlignment ha, VerticalAlignment va) => new Ellipse
        {
            Width = w, Height = h, Margin = m, HorizontalAlignment = ha, VerticalAlignment = va,
            Fill = new RadialGradientBrush(Theme.A(c, alpha), Theme.A(c, 0)),
            IsHitTestVisible = false,
        };

        static Rectangle GridPattern()
        {
            var lines = new GeometryGroup();
            lines.Children.Add(new LineGeometry(new Point(0, 0.5), new Point(18, 0.5)));
            lines.Children.Add(new LineGeometry(new Point(0.5, 0), new Point(0.5, 18)));
            var brush = new DrawingBrush(new GeometryDrawing(null, new Pen(Brushes.White, 0.6), lines))
            {
                TileMode = TileMode.Tile, Stretch = Stretch.None,
                Viewport = new Rect(0, 0, 18, 18), ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, 18, 18), ViewboxUnits = BrushMappingMode.Absolute,
            };
            return new Rectangle
            {
                Fill = brush, Opacity = 0.05, IsHitTestVisible = false,
                OpacityMask = new LinearGradientBrush(Colors.Black, Colors.Transparent, new Point(0, 0), new Point(0.6, 1)),
            };
        }

        FrameworkElement Sweep()
        {
            var move = new TranslateTransform(-220, 0);
            var tg = new TransformGroup();
            tg.Children.Add(new SkewTransform(-22, 0));
            tg.Children.Add(move);
            var r = new Rectangle
            {
                Width = 150, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false,
                RenderTransform = tg,
                Fill = new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(0x1A, 255, 255, 255), 0.5),
                    new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 1),
                }, 0),
            };
            if (!animate) r.Visibility = Visibility.Collapsed;
            else intro.Add(() => move.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-220, CardWidth + 90, Fmt.D(1300)) { BeginTime = Fmt.T(200), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }));
            return r;
        }

        // ---------- helpers ----------

        void FadeIn(FrameworkElement el, int beginMs, int durMs = 420, double dy = 6)
        {
            if (!animate) return;
            el.Opacity = 0;
            var tt = new TranslateTransform(0, dy);
            el.RenderTransform = tt;
            intro.Add(() =>
            {
                el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Fmt.D(durMs)) { BeginTime = Fmt.T(beginMs) });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, Fmt.D(durMs)) { BeginTime = Fmt.T(beginMs), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            });
        }

        internal static TextBlock Text(string s, double size, Color c, FontWeight w, FontFamily f) => new TextBlock
        {
            Text = s, FontSize = size, Foreground = new SolidColorBrush(c), FontWeight = w, FontFamily = f,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }
}
