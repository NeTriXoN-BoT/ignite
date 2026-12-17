using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Ignite
{
    /// <summary>Callbacks from the settings panel to the window.</summary>
    public sealed class SettingsActions
    {
        public Action<string> Theme, Position, Language;
        public Action<bool> Sound, Firmware, WaitForMe, Pin;

        public static SettingsActions None => new SettingsActions
        {
            Theme = _ => { }, Position = _ => { }, Language = _ => { },
            Sound = _ => { }, Firmware = _ => { }, WaitForMe = _ => { }, Pin = _ => { },
        };
    }

    /// <summary>The small panel behind the ... button / right-click: theme, corner, language and switches.</summary>
    public sealed class SettingsPanel : Border
    {
        public const double PanelWidth = 292, Shadow = 14;
        public static double TotalWidth => PanelWidth + 2 * Shadow;

        static readonly Color TextHi = CardView.TextHi, TextMid = CardView.TextMid, TextLow = CardView.TextLow;
        readonly Theme t;

        public SettingsPanel(Config cfg, bool pinned, SettingsActions act)
        {
            t = Theme.Get(cfg.Theme);
            Margin = new Thickness(Shadow);
            Width = PanelWidth;
            CornerRadius = new CornerRadius(14);
            Background = new LinearGradientBrush(
                Theme.Mix(Theme.Hex("#151B28"), t.Accent, 0.09), Theme.Mix(Theme.Hex("#0A0D15"), t.Accent, 0.05), 90);
            BorderBrush = new LinearGradientBrush(Theme.A(t.Accent, 0x99), Color.FromArgb(0x1C, 255, 255, 255), new Point(0, 0), new Point(1, 1));
            BorderThickness = new Thickness(1);
            Padding = new Thickness(16, 14, 16, 12);
            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.55 };

            var sp = new StackPanel();
            Child = sp;

            sp.Children.Add(Section(L.T("THEME", "FARBE"), t.Name, 0));
            var wrap = new WrapPanel { Margin = new Thickness(-4, 7, 0, 0) };
            foreach (var th in Theme.All())
            {
                var id = th.Id;
                wrap.Children.Add(Swatch(th, th.Id == t.Id, () => act.Theme(id)));
            }
            sp.Children.Add(wrap);

            sp.Children.Add(Section("POSITION", Pretty(cfg.Position), 12));
            sp.Children.Add(Screen(cfg.Position, act.Position));

            sp.Children.Add(Section(L.T("LANGUAGE", "SPRACHE"), "", 12));
            sp.Children.Add(LanguagePicker(act.Language));

            sp.Children.Add(Divider());
            sp.Children.Add(ToggleRow(L.T("Chime when ready", "Ton, wenn bereit"),
                                      L.T("a soft three-note sound", "ein sanfter Klang aus drei Tönen"), cfg.Sound, act.Sound));
            sp.Children.Add(ToggleRow(L.T("Count BIOS time", "BIOS-Zeit mitzählen"),
                                      L.T("include the firmware start in the total", "den Firmware-Start mit einrechnen"), cfg.Firmware, act.Firmware));
            sp.Children.Add(ToggleRow(L.T("Wait until I'm back", "Warten, bis ich da bin"),
                                      L.T("away from the PC: stays until you use it", "bleibt, bis Maus oder Tastatur benutzt wird"), cfg.WaitForMe, act.WaitForMe));
            sp.Children.Add(ToggleRow(L.T("Keep open", "Offen lassen"),
                                      L.T("stop the auto close for now", "jetzt nicht automatisch schließen"), pinned, act.Pin));
            sp.Children.Add(Divider());
            sp.Children.Add(Link(L.T("Open history and settings folder", "Ordner mit Verlauf und Einstellungen öffnen"), () =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(Config.Dir);
                    string explorer = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                    Process.Start(new ProcessStartInfo(explorer, "\"" + Config.Dir + "\"") { UseShellExecute = false });
                }
                catch { }
            }));
        }

        static string Pretty(string pos)
        {
            switch (pos)
            {
                case "top-left": return L.T("Top left", "Oben links");
                case "top-right": return L.T("Top right", "Oben rechts");
                case "bottom-left": return L.T("Bottom left", "Unten links");
                default: return L.T("Bottom right", "Unten rechts");
            }
        }

        FrameworkElement Section(string title, string value, double top)
        {
            var g = new Grid { Margin = new Thickness(0, top, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(CardView.Text(Fmt.Spaced(title), 9.5, TextLow, FontWeights.SemiBold, CardView.Display));
            var v = CardView.Text(value, 11.5, TextMid, FontWeights.Normal, CardView.Ui);
            Grid.SetColumn(v, 1);
            g.Children.Add(v);
            return g;
        }

        FrameworkElement Swatch(Theme th, bool selected, Action click)
        {
            var ring = new Ellipse
            {
                Width = 24, Height = 24, StrokeThickness = 1.6,
                Stroke = selected ? new SolidColorBrush(TextHi) : Brushes.Transparent,
            };
            var fill = new Ellipse
            {
                Width = 16, Height = 16,
                Fill = new LinearGradientBrush(th.Accent, th.Accent2, new Point(0, 0), new Point(1, 1)),
                Effect = selected ? new DropShadowEffect { Color = th.Accent, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.9 } : null,
            };
            var g = new Grid { Width = 28, Height = 28, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = th.Name };
            g.Children.Add(ring);
            g.Children.Add(fill);
            g.MouseEnter += (s, e) => { if (!selected) ring.Stroke = new SolidColorBrush(Color.FromArgb(0x60, 255, 255, 255)); };
            g.MouseLeave += (s, e) => { if (!selected) ring.Stroke = Brushes.Transparent; };
            g.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (!selected) click(); };
            return g;
        }

        FrameworkElement Screen(string current, Action<string> pick)
        {
            var screen = new Border
            {
                Width = 124, Height = 72, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)),
                Background = new SolidColorBrush(Color.FromArgb(0x0C, 255, 255, 255)),
            };
            var g = new Grid();
            screen.Child = g;
            g.Children.Add(new Rectangle
            {
                Height = 6, VerticalAlignment = VerticalAlignment.Bottom,
                Fill = new SolidColorBrush(Color.FromArgb(0x1E, 255, 255, 255)),
            });
            foreach (var pos in new[] { "top-left", "top-right", "bottom-left", "bottom-right" })
            {
                bool sel = pos == current;
                var p = pos;
                var normal = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255));
                var r = new Border
                {
                    Width = 38, Height = 16, CornerRadius = new CornerRadius(4), Cursor = Cursors.Hand,
                    HorizontalAlignment = pos.EndsWith("left") ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                    VerticalAlignment = pos.StartsWith("top") ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                    Margin = new Thickness(6, 6, 6, pos.StartsWith("bottom") ? 11 : 6),
                    Background = sel ? (Brush)new LinearGradientBrush(t.Accent, t.Accent2, 0) : normal,
                    Effect = sel ? new DropShadowEffect { Color = t.Accent, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.8 } : null,
                    ToolTip = Pretty(pos),
                };
                if (!sel)
                {
                    r.MouseEnter += (s, e) => r.Background = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255));
                    r.MouseLeave += (s, e) => r.Background = normal;
                    r.MouseLeftButtonUp += (s, e) => { e.Handled = true; pick(p); };
                }
                g.Children.Add(r);
            }
            return screen;
        }

        /// <summary>Two pill buttons: English | Deutsch. The active one is the language shown right now.</summary>
        FrameworkElement LanguagePicker(Action<string> pick)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var (code, label) in new[] { ("en", "English"), ("de", "Deutsch") })
            {
                bool sel = (code == "de") == L.De;
                var normal = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255));
                var b = new Border
                {
                    Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 5, 14, 6), CornerRadius = new CornerRadius(8),
                    Cursor = Cursors.Hand, BorderThickness = new Thickness(1),
                    Background = sel ? (Brush)new LinearGradientBrush(Theme.A(t.Accent, 0x66), Theme.A(t.Accent2, 0x44), 0) : normal,
                    BorderBrush = new SolidColorBrush(sel ? Theme.A(t.Accent, 0xAA) : Color.FromArgb(0x22, 255, 255, 255)),
                    Child = CardView.Text(label, 12, sel ? TextHi : TextMid, sel ? FontWeights.SemiBold : FontWeights.Normal, CardView.Ui),
                };
                if (!sel)
                {
                    var c = code;
                    b.MouseEnter += (s, e) => b.Background = new SolidColorBrush(Color.FromArgb(0x2C, 255, 255, 255));
                    b.MouseLeave += (s, e) => b.Background = normal;
                    b.MouseLeftButtonUp += (s, e) => { e.Handled = true; pick(c); };
                }
                row.Children.Add(b);
            }
            return row;
        }

        FrameworkElement ToggleRow(string title, string sub, bool on, Action<bool> changed)
        {
            var g = new Grid { Margin = new Thickness(0, 10, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var texts = new StackPanel();
            texts.Children.Add(CardView.Text(title, 12.5, TextHi, FontWeights.Normal, CardView.Ui));
            texts.Children.Add(CardView.Text(sub, 10.5, TextLow, FontWeights.Normal, CardView.Ui));
            g.Children.Add(texts);

            var knob = new Ellipse { Width = 12, Height = 12, Fill = Brushes.White, Margin = new Thickness(3, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center };
            var track = new Border { Width = 34, Height = 18, CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Center, Child = knob, Margin = new Thickness(10, 0, 0, 0) };
            Grid.SetColumn(track, 1);
            g.Children.Add(track);

            bool state = on;
            void Paint()
            {
                knob.HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                track.Background = state ? (Brush)new LinearGradientBrush(t.Accent, t.Accent2, 0) : new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255));
                knob.Opacity = state ? 1 : 0.75;
            }
            Paint();
            g.MouseLeftButtonUp += (s, e) => { e.Handled = true; state = !state; Paint(); changed(state); };
            return g;
        }

        static FrameworkElement Divider() => new Rectangle
        {
            Height = 1, Margin = new Thickness(0, 13, 0, 1),
            Fill = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255)),
        };

        FrameworkElement Link(string text, Action click)
        {
            var tb = CardView.Text(text + "  ›", 11.5, TextMid, FontWeights.Normal, CardView.Ui);
            tb.Margin = new Thickness(0, 9, 0, 0);
            tb.Cursor = Cursors.Hand;
            tb.MouseEnter += (s, e) => tb.Foreground = new SolidColorBrush(TextHi);
            tb.MouseLeave += (s, e) => tb.Foreground = new SolidColorBrush(TextMid);
            tb.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return tb;
        }
    }
}
