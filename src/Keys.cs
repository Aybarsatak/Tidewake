// Reads your keys and mouse buttons while Roblox is focused, for remapping and macros.
// Remapping: one physical press sends exactly one input, held for as long as you hold it.
// Works only while the Roblox window is focused.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Tidewake
{
    public class KeyMap { public string From { get; set; } public string To { get; set; } }

    // The decision logic, kept free of Windows calls so it can be tested.
    public class Remapper
    {
        readonly Dictionary<string, string> held = new Dictionary<string, string>();
        public volatile Dictionary<string, string> Maps = new Dictionary<string, string>();

        // Returns true if the original input should be swallowed. "send" is null when nothing should be sent.
        public bool Handle(string from, bool down, Func<bool> inGame, out string send)
        {
            send = null;
            string to;
            if (!down)
            {
                if (!held.TryGetValue(from, out to)) return false;
                held.Remove(from); send = to; return true;
            }
            if (held.ContainsKey(from)) return true;          // keyboard auto-repeat while holding
            if (!Maps.TryGetValue(from, out to) || !inGame()) return false;
            held[from] = to; send = to; return true;
        }
    }

    public static class Remap
    {
        public static readonly string[] Sources = new[] { "Mouse side button (back)", "Mouse side button (forward)", "Middle click", "Delete", "Page Up", "Page Down" }
            .Concat(KeyNames()).ToArray();
        public static readonly string[] Targets = new[] { "Right click", "Left click", "Middle click" }.Concat(KeyNames()).Concat(new[] { "Esc", "Enter", "Chat key" }).ToArray();

        static IEnumerable<string> KeyNames()
        {
            for (char c = 'A'; c <= 'Z'; c++) yield return c.ToString();
            for (char c = '0'; c <= '9'; c++) yield return c.ToString();
            yield return "Space"; yield return "Tab"; yield return "Caps Lock"; yield return "Left Shift"; yield return "Left Ctrl"; yield return "Left Alt";
        }

        public static int Vk(string n)
        {
            if (n.Length == 1) return n[0];
            switch (n)
            {
                case "Space": return 0x20; case "Tab": return 0x09; case "Caps Lock": return 0x14;
                case "Delete": return 0x2E; case "Page Up": return 0x21; case "Page Down": return 0x22; case "Esc": return 0x1B; case "Enter": return 0x0D; case "Chat key": return 0xBF;
                case "Left Shift": return 0xA0; case "Left Ctrl": return 0xA2; case "Left Alt": return 0xA4;
            }
            return 0;
        }

        static readonly Dictionary<int, string> byVk = KeyNames().Concat(new[] { "Delete", "Page Up", "Page Down" }).ToDictionary(n => Vk(n));
        static readonly Remapper core = new Remapper();
        public static readonly MacroRunner Macros = new MacroRunner(Send, Thread.Sleep, () => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency);
        static Thread thread;
        static Hook keyHook, mouseHook;      // kept alive for Windows
        static IntPtr lastWindow; static bool lastIsGame;

        public static void Set(IEnumerable<KeyMap> maps, bool on)
        {
            var d = new Dictionary<string, string>();
            if (on) foreach (KeyMap m in maps) d[m.From] = m.To;
            core.Maps = d;
            if ((d.Count == 0 && !Macros.Any) || thread != null) return;
            thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "keys" };
            thread.Start();
        }

        delegate IntPtr Hook(int code, IntPtr msg, IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Hook fn, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr msg, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] static extern uint SendInput(uint n, Input[] i, int size);

        [StructLayout(LayoutKind.Sequential)] struct Mouse { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct Key { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct Input { [FieldOffset(0)] public uint type; [FieldOffset(8)] public Mouse m; [FieldOffset(8)] public Key k; }
        public static int InputSize { get { return Marshal.SizeOf(typeof(Input)); } }

        static void Run()
        {
            try
            {
                IntPtr mod = GetModuleHandle(null);
                keyHook = OnKey; mouseHook = OnMouse;
                SetWindowsHookEx(13, keyHook, mod, 0);
                SetWindowsHookEx(14, mouseHook, mod, 0);
                Application.Run();
            }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }
        }

        static bool InGame()
        {
            IntPtr w = GetForegroundWindow();
            if (w == lastWindow) return lastIsGame;
            uint pid; GetWindowThreadProcessId(w, out pid);
            bool game = false;
            try { using (Process p = Process.GetProcessById((int)pid)) game = p.ProcessName == "RobloxPlayerBeta"; } catch (Exception) { }
            lastWindow = w; lastIsGame = game;
            return game;
        }

        static bool Pass(string from, bool down)
        {
            string send;
            if (Macros.Handle(from, down, InGame)) return true;
            bool swallow = core.Handle(from, down, InGame, out send);
            if (send != null) Send(send, down);
            return swallow;
        }

        static IntPtr OnKey(int code, IntPtr msg, IntPtr data)
        {
            if (code >= 0 && (Marshal.ReadInt32(data, 8) & 0x10) == 0)      // skip inputs made by software
            {
                string name; int m = msg.ToInt32();
                if (byVk.TryGetValue(Marshal.ReadInt32(data, 0), out name) && Pass(name, m == 0x100 || m == 0x104)) return (IntPtr)1;
            }
            return CallNextHookEx(IntPtr.Zero, code, msg, data);
        }

        static IntPtr OnMouse(int code, IntPtr msg, IntPtr data)
        {
            int m = msg.ToInt32();
            if (code >= 0 && m == 0x201 && (Marshal.ReadInt32(data, 12) & 1) == 0) Macros.Attacked();
            if (code >= 0 && (m == 0x207 || m == 0x208 || m == 0x20B || m == 0x20C) && (Marshal.ReadInt32(data, 12) & 1) == 0)
            {
                string name = m < 0x20B ? "Middle click" : (Marshal.ReadInt32(data, 8) >> 16) == 1 ? Sources[0] : Sources[1];
                if (Pass(name, m == 0x207 || m == 0x20B)) return (IntPtr)1;
            }
            return CallNextHookEx(IntPtr.Zero, code, msg, data);
        }

        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Spot p);
        [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }

        static void MoveTo(int x, int y)
        {
            SetCursorPos(x, y);
            // A tiny real movement, so the game notices where the mouse is.
            foreach (int d in new[] { 1, -1 }) { var i = new Input(); i.m.dx = d; i.m.flags = 1; SendInput(1, new[] { i }, InputSize); }
            Thread.Sleep(60);
        }

        // Clicks somewhere else and puts the mouse back. If you grab the mouse meanwhile, it stays where you moved it.
        public static void ClickAt(int x, int y, int backX, int backY)
        {
            MoveTo(x, y); Click(); Thread.Sleep(60);
            Spot p; GetCursorPos(out p);
            if (Math.Abs(p.X - x) <= 12 && Math.Abs(p.Y - y) <= 12) MoveTo(backX, backY);
        }

        public static void Click() { Send("Left click", true); Thread.Sleep(40); Send("Left click", false); }

        static void Send(string to, bool down)
        {
            var i = new Input();
            if (to == "Right click") i.m.flags = down ? 0x8u : 0x10u;
            else if (to == "Left click") i.m.flags = down ? 0x2u : 0x4u;
            else if (to == "Middle click") i.m.flags = down ? 0x20u : 0x40u;
            else
            {
                i.type = 1; i.k.vk = (ushort)Vk(to);
                // Roblox goes by where a key is, so chat is the key next to right Shift on every keyboard layout.
                if (to == "Chat key") i.k.vk = (ushort)MapVirtualKey(0x35, 1);
                i.k.scan = to == "Chat key" ? (ushort)0x35 : (ushort)MapVirtualKey(i.k.vk, 0); i.k.flags = down ? 0u : 2u;
            }
            SendInput(1, new[] { i }, InputSize);
        }
    }
}
