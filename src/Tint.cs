// Insanity mode: turns down blue on your monitor while Roblox is in front, to cancel the blue insanity tint.
// This is the same kind of change as your monitor's colour settings. The game isn't touched and draws exactly as before.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Tidewake
{
    public static class TintMath
    {
        public static readonly string[] Names = { "Light", "Medium", "Strong" };
        static readonly double[] green = { 0.98, 0.96, 0.93 }, blue = { 0.90, 0.80, 0.70 };

        // A gamma ramp is 256 red values, then 256 green, then 256 blue.
        public static ushort[] Correct(ushort[] original, int strength)
        {
            int s = Math.Max(0, Math.Min(2, strength)); var r = new ushort[768];
            for (int i = 0; i < 768; i++) r[i] = (ushort)Math.Round(original[i] * (i < 256 ? 1 : i < 512 ? green[s] : blue[s]));
            return r;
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

    // Applies and removes the correction, and always knows the original colours.
    public class Tint
    {
        readonly Settings cfg; readonly IScreenColour colour; string active; int strength;
        public Tint(Settings cfg, IScreenColour colour) { this.cfg = cfg; this.colour = colour; }
        public bool Failed { get; private set; }

        // Call often. "screen" is the monitor Roblox is on, or null when the correction shouldn't show.
        public void Update(string screen)
        {
            if (Failed && screen != null) return;
            if (screen == active && (screen == null || strength == cfg.InsanityStrength)) return;
            Restore();
            if (screen == null) return;
            ushort[] original = colour.Get(screen);
            if (original == null) { Failed = true; return; }
            // Saved first, so a crash can't leave the screen with changed colours for good.
            cfg.ScreenBackup = screen + "|" + TintMath.Pack(original); cfg.Save();
            if (!colour.Set(screen, TintMath.Correct(original, cfg.InsanityStrength))) { Failed = true; cfg.ScreenBackup = null; cfg.Save(); return; }
            active = screen; strength = cfg.InsanityStrength;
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
