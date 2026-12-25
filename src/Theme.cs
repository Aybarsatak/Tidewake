// Colour themes for every Tidewake window and the wiki reader.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Tidewake
{
    public class Palette
    {
        public Color Bg, Panel, Field, Line, Text, Muted, Accent, Ink;
        public Color[] Roles() { return new[] { Bg, Panel, Field, Line, Text, Muted, Accent, Ink }; }

        // Order: background, panel, field, line, text, muted text, accent
        static readonly Dictionary<string, string> all = new Dictionary<string, string> {
            { "Lantern", "0E1518 151F23 1C292E 2C3E44 E6ECEA 96AAAC E8A13C" },
            { "Deep sea", "0A1424 101E33 182A45 27406A E4EDF8 93A9C6 4FC3E8" },
            { "Crimson", "170D0F 221316 311B1F 4C2A30 F3E7E6 BC9C9C EF5B5B" },
            { "Grove", "0E1610 152118 1D2E21 2E4733 E6EEE4 9BB09C 8CCB5E" },
            { "Violet", "130F1D 1D172B 29213C 40345D ECE8F5 A99FC0 B18CFF" },
            { "Graphite", "121212 1B1B1B 272727 3D3D3D EDEDED A3A3A3 F2F2F0" },
            { "Daylight", "F4F6F5 E6EBEA FDFEFE C3CFCD 17211F 536462 A65A00" }
        };
        public static string[] Names { get { return all.Keys.ToArray(); } }

        public static Palette Get(string name, string accent)
        {
            string row; if (name == null || !all.TryGetValue(name, out row)) row = all["Lantern"];
            Color[] c = row.Split(' ').Select(h => Parse(h).Value).ToArray();
            var p = new Palette { Bg = c[0], Panel = c[1], Field = c[2], Line = c[3], Text = c[4], Muted = c[5], Accent = c[6] };
            Color? own = Parse(accent);
            if (own.HasValue) p.Accent = Readable(own.Value, p);
            p.Ink = Contrast(Color.FromArgb(0, 0, 0), p.Accent) >= Contrast(Color.FromArgb(255, 255, 255), p.Accent) ? Color.FromArgb(0, 0, 0) : Color.FromArgb(255, 255, 255);
            return p;
        }

        // Moves a chosen colour towards the text colour until it can be read, and keeps it distinct from the others.
        static Color Readable(Color a, Palette p)
        {
            for (int i = 0; i < 20 && (Contrast(a, p.Bg) < 3.5 || Contrast(a, p.Panel) < 3.5); i++)
                a = Color.FromArgb(Mix(a.R, p.Text.R), Mix(a.G, p.Text.G), Mix(a.B, p.Text.B));
            while (new[] { p.Bg, p.Panel, p.Field, p.Line, p.Text, p.Muted }.Contains(a)) a = Color.FromArgb(a.R, a.G, a.B > 0 ? a.B - 1 : 1);
            return a;
        }
        static int Mix(int a, int b) { return a + (int)Math.Round((b - a) * 0.15 + Math.Sign(b - a) * 0.5); }

        public static double Contrast(Color a, Color b)
        {
            double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }
        static double Lum(Color c) { return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B); }
        static double Ch(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }

        public static string Hex(Color c) { return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        public static Color? Parse(string h)
        {
            int v;
            if (h == null || h.Length != 6 || !int.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out v)) return null;
            return Color.FromArgb(v >> 16 & 255, v >> 8 & 255, v & 255);
        }

        // For the wiki page: "bg-panel-field-line-text-muted-accent"
        public string ForWeb() { return string.Join("-", Roles().Take(7).Select(c => Hex(c))); }
    }
}
