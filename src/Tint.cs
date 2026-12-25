// Insanity mode: brightens dark areas on your monitor while Roblox is in front, and takes out the blue only when the picture is blue.
// This is the same kind of change as your monitor's gamma setting. The game isn't touched and draws exactly as before.
using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Tidewake
{
    public static class TintMath
    {
        public static readonly string[] Names = { "Brighter: low", "Brighter: medium", "Brighter: high" };
        static readonly double[] curve = { 0.85, 0.72, 0.60 };
        public const int MaxBlue = 15; const double BlueStep = 0.04;
        static double Curve(int strength) { return curve[Math.Max(0, Math.Min(2, strength))]; }

        // A gamma ramp is 256 red values, then 256 green, then 256 blue.
        // Black stays black and white stays white, so nothing bright turns yellow. "blue" is 0 (leave blue alone) to MaxBlue.
        public static ushort[] Correct(ushort[] original, int strength, int blue)
        {
            double e = Curve(strength), eb = e + BlueStep * Math.Max(0, Math.Min(MaxBlue, blue)); var r = new ushort[768];
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < 256; i++)
                {
                    double at = 255 * Math.Pow(i / 255.0, c == 2 ? eb : e); int lo = (int)Math.Floor(at), hi = Math.Min(255, lo + 1);
                    r[c * 256 + i] = (ushort)Math.Round(original[c * 256 + lo] + (original[c * 256 + hi] - original[c * 256 + lo]) * (at - lo));
                }
            return r;
        }

        // How much blue to take out for this average picture colour (0 to 1 each). -1 means too dark to tell.
        public static int BlueFor(double red, double green, double blue, int strength)
        {
            double rest = (red + green) / 2;
            if (blue < 0.01 || rest < 0.004) return -1;
            if (blue <= rest * 1.15) return 0;
            double e = Curve(strength), want = Math.Min(0.98, 1.08 * Math.Pow(rest, e));
            return Math.Max(0, Math.Min(MaxBlue, (int)Math.Round((Math.Log(want) / Math.Log(Math.Min(0.98, blue)) - e) / BlueStep)));
        }

        // Moves gradually, and ignores tiny changes so the picture doesn't flicker.
        public static int Next(int now, int target)
        {
            if (target < 0 || (target != 0 && target != MaxBlue && Math.Abs(target - now) < 2)) return now;
            return now + Math.Max(-4, Math.Min(4, target - now));
        }

        public static string Pack(ushort[] ramp) { var b = new byte[1536]; Buffer.BlockCopy(ramp, 0, b, 0, 1536); return Convert.ToBase64String(b); }
        public static ushort[] Unpack(string text)
        {
            try { byte[] b = Convert.FromBase64String(text ?? ""); if (b.Length != 1536) return null; var r = new ushort[768]; Buffer.BlockCopy(b, 0, r, 0, 1536); return r; }
            catch (FormatException) { return null; }
        }
    }

    public interface IScreenColour { ushort[] Get(string screen); bool Set(string screen, ushort[] ramp); }

    public class WindowsColour : IScreenColour
    {
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDC(string driver, string device, string output, IntPtr mode);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool GetDeviceGammaRamp(IntPtr dc, [Out] ushort[] ramp);
        [DllImport("gdi32.dll")] static extern bool SetDeviceGammaRamp(IntPtr dc, [In] ushort[] ramp);

        public ushort[] Get(string screen)
        {
            IntPtr dc = CreateDC(null, screen, null, IntPtr.Zero); if (dc == IntPtr.Zero) return null;
            try { var r = new ushort[768]; return GetDeviceGammaRamp(dc, r) ? r : null; } finally { DeleteDC(dc); }
        }
        public bool Set(string screen, ushort[] ramp)
        {
            IntPtr dc = CreateDC(null, screen, null, IntPtr.Zero); if (dc == IntPtr.Zero) return false;
            try { return SetDeviceGammaRamp(dc, ramp); } finally { DeleteDC(dc); }
        }
    }

    // The average colour of the picture, read the way a screenshot is. Screenshots don't include the correction itself.
    public static class PictureColour
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int fw, int fh, int mode);

        public static double[] Average(Rectangle area)
        {
            using (var b = new Bitmap(48, 27))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    IntPtr screen = GetDC(IntPtr.Zero), to = g.GetHdc();
                    try { if (!StretchBlt(to, 0, 0, 48, 27, screen, area.X, area.Y, area.Width, area.Height, 0x00CC0020)) return null; }
                    finally { g.ReleaseHdc(to); ReleaseDC(IntPtr.Zero, screen); }
                }
                return Average(b);
            }
        }
        public static double[] Average(Bitmap b)
        {
            double r = 0, g = 0, l = 0, n = b.Width * b.Height * 255.0;
            for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) { Color c = b.GetPixel(x, y); r += c.R; g += c.G; l += c.B; }
            return new[] { r / n, g / n, l / n };
        }
    }

    // Applies and removes the correction, and always knows the original colours.
    public class Tint
    {
        readonly Settings cfg; readonly IScreenColour colour; string active; int strength, blue; ushort[] original;
        public Tint(Settings cfg, IScreenColour colour) { this.cfg = cfg; this.colour = colour; }
        public bool Failed { get; private set; }

        // Call often. "screen" is the monitor Roblox is on, or null when the correction shouldn't show.
        public void Update(string screen, int takeBlue)
        {
            if (Failed && screen != null) return;
            if (screen == active && (screen == null || (strength == cfg.InsanityStrength && blue == takeBlue))) return;
            if (screen != active)
            {
                Restore();
                if (screen == null) return;
                original = colour.Get(screen);
                if (original == null) { Failed = true; return; }
                // Saved first, so a crash can't leave the screen with changed colours for good.
                cfg.ScreenBackup = screen + "|" + TintMath.Pack(original); cfg.Save();
            }
            active = screen; strength = cfg.InsanityStrength; blue = takeBlue;
            if (!colour.Set(screen, TintMath.Correct(original, strength, blue))) { Restore(); Failed = true; }
        }

        public void Restore()
        {
            active = null;
            if (cfg.ScreenBackup == null) return;
            string[] p = cfg.ScreenBackup.Split(new[] { '|' }, 2); ushort[] r = p.Length == 2 ? TintMath.Unpack(p[1]) : null;
            if (r != null) colour.Set(p[0], r);
            cfg.ScreenBackup = null; cfg.Save();
        }
        public void Retry() { Failed = false; }
    }
}
