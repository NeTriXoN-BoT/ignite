using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Microsoft.Win32;

namespace Ignite
{
    public sealed class Theme
    {
        public string Id;
        public Color Accent, Accent2;
        string nameEn, nameDe;

        public string Name => L.T(nameEn, nameDe);

        /// <summary>Muted accent used for the firmware segment.</summary>
        public Color Muted => Mix(Accent, Color.FromRgb(0xB4, 0xBC, 0xCC), 0.62);

        static readonly string[][] Presets =
        {
            // id, English name, German name, accent, second accent
            new[] { "azure",   "Azure",   "Azur",     "#2F7BFF", "#2EE6FF" },
            new[] { "violet",  "Violet",  "Violett",  "#8B5CF6", "#22D3EE" },
            new[] { "cyan",    "Cyan",    "Cyan",     "#06B6D4", "#60A5FA" },
            new[] { "ember",   "Ember",   "Glut",     "#F97316", "#FACC15" },
            new[] { "toxic",   "Toxic",   "Giftgrün", "#65D30B", "#2DD4BF" },
            new[] { "crimson", "Crimson", "Karmesin", "#E11D48", "#FB7185" },
            new[] { "rose",    "Rose",    "Rosé",     "#EC4899", "#A78BFA" },
            new[] { "gold",    "Gold",    "Gold",     "#E0A100", "#FDE68A" },
            new[] { "ice",     "Ice",     "Eis",      "#60A5FA", "#D6F1FF" },
            new[] { "mono",    "Mono",    "Mono",     "#94A3B8", "#F1F5F9" },
            new[] { "windows", "Windows accent", "Windows-Akzentfarbe", null, null },
        };

        public static IEnumerable<Theme> All() => Presets.Select(p => Get(p[0]));

        public static Theme Get(string id)
        {
            var p = Presets.FirstOrDefault(x => x[0] == id) ?? Presets[0];
            var t = new Theme { Id = p[0], nameEn = p[1], nameDe = p[2] };
            if (p[3] != null)
            {
                t.Accent = Hex(p[3]);
                t.Accent2 = Hex(p[4]);
            }
            else
            {
                var a = WindowsAccent() ?? Hex("#0078D4");
                t.Accent = a;
                t.Accent2 = Mix(a, Colors.White, 0.45);
            }
            return t;
        }

        static Color? WindowsAccent()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    if (k?.GetValue("AccentPalette") is byte[] p && p.Length >= 16)
                        return Color.FromRgb(p[12], p[13], p[14]); // entry 3 = the accent itself
                }
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    if (k?.GetValue("AccentColor") is int abgr)
                        return Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
                }
            }
            catch { }
            return null;
        }

        public static Color Hex(string h) => (Color)ColorConverter.ConvertFromString(h);

        public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
            (byte)Math.Round(a.A + (b.A - a.A) * t),
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));

        public static Color A(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);
    }
}
