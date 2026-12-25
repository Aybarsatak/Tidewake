// Closes Roblox after you leave the game, instead of leaving you in Roblox's own menu.
// It asks Windows whether Roblox still has a game connection open (the same list Resource Monitor shows).
// It never reads the traffic, Roblox's logs or its memory.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tidewake
{
    public enum LeaveStep { None, Warn, Close }

    public class LeaveWatch
    {
        public const int JoinedAfter = 20, WarnAfter = 8, CloseAfter = 18;   // seconds; long enough for changing servers
        DateTime? since, lost; bool joined, warned;

        public void Reset() { since = lost = null; joined = warned = false; }

        public LeaveStep Tick(DateTime now, bool connected)
        {
            if (connected)
            {
                lost = null; warned = false;
                if (since == null) since = now;
                if ((now - since.Value).TotalSeconds >= JoinedAfter) joined = true;
                return LeaveStep.None;
            }
            since = null;
            if (!joined) return LeaveStep.None;
            if (lost == null) lost = now;
            double gone = (now - lost.Value).TotalSeconds;
            if (gone >= CloseAfter) { Reset(); return LeaveStep.Close; }
            if (gone >= WarnAfter && !warned) { warned = true; return LeaveStep.Warn; }
            return LeaveStep.None;
        }
    }

    // Tells an open Roblox window apart from one that only sits in the tray.
    public class RobloxState
    {
        public const int Settle = 5, Background = 30;       // seconds without a window
        DateTime? bare; bool had;

        // Roblox can lose its window for a moment while loading, so that alone doesn't count as closed.
        public bool Open(DateTime now, bool process, bool window)
        {
            if (window) { had = true; bare = null; return true; }
            if (!process) { had = false; bare = null; return false; }
            if (bare == null) bare = now;
            if ((now - bare.Value).TotalSeconds >= Settle) had = false;
            return had;
        }

        // True once per half minute while Roblox runs without a window. Call after Open.
        public bool InBackground(DateTime now)
        {
            if (bare == null || (now - bare.Value).TotalSeconds < Background) return false;
            bare = now; return true;
        }
        public void Reset() { bare = null; had = false; }
    }

    public static class RobloxExit
    {
        [DllImport("iphlpapi.dll")] static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool sort, int family, int kind, uint reserved);

        static HashSet<int> Ids()
        {
            var ids = new HashSet<int>();
            foreach (Process p in Process.GetProcessesByName("RobloxPlayerBeta")) using (p) ids.Add(p.Id);
            return ids;
        }

        // null = Windows didn't answer, so the caller must not act on it
        public static bool? HasGameConnection() { string c = Connections(); return c == null ? (bool?)null : c != ""; }

        // The local port numbers Roblox has open. They change when you move to another server.
        public static string Connections()
        {
            HashSet<int> ids = Ids();
            try
            {
                var ports = List(ids, 2, 12, 0, 8); ports.AddRange(List(ids, 23, 28, -1, 24));
                ports.Sort(); return string.Join(",", ports);
            }
            catch (Exception) { return null; }
        }

        static List<int> List(HashSet<int> ids, int family, int row, int addrAt, int pidAt)
        {
            int size = 0;
            GetExtendedUdpTable(IntPtr.Zero, ref size, false, family, 1, 0);
            for (int attempt = 0; attempt < 4; attempt++)
            {
                size += 4096;
                IntPtr t = Marshal.AllocHGlobal(size);
                try
                {
                    uint r = GetExtendedUdpTable(t, ref size, false, family, 1, 0);
                    if (r == 122) continue;                        // the list grew, try again
                    if (r != 0) throw new InvalidOperationException("UDP list: " + r);
                    var bytes = new byte[size]; Marshal.Copy(t, bytes, 0, size);
                    return Match(bytes, ids, row, addrAt, pidAt);
                }
                finally { Marshal.FreeHGlobal(t); }
            }
            throw new InvalidOperationException("UDP list kept changing");
        }

        public static List<int> Match(byte[] b, HashSet<int> ids, int row, int addrAt, int pidAt)
        {
            var ports = new List<int>();
            int n = BitConverter.ToInt32(b, 0);
            for (int i = 0; i < n; i++)
            {
                int o = 4 + i * row;
                bool loopback = addrAt >= 0 && b[o + addrAt] == 127;
                if (!loopback && ids.Contains(BitConverter.ToInt32(b, o + pidAt))) ports.Add(b[o + pidAt - 4] * 256 + b[o + pidAt - 3]);
            }
            return ports;
        }

        public static bool Updating()
        {
            foreach (string n in new[] { "RobloxPlayerInstaller", "RobloxPlayerLauncher" })
            {
                Process[] ps = Process.GetProcessesByName(n);
                foreach (Process p in ps) p.Dispose();
                if (ps.Length > 0) return true;
            }
            return false;
        }

        // Closes every Roblox, politely first if it has a window. Returns false if Windows wouldn't end it.
        public static bool CloseAll(bool polite)
        {
            if (polite) { Ask(); for (int i = 0; i < 20 && Roblox.IsRunning(); i++) Thread.Sleep(200); }
            for (int i = 0; i < 25 && Roblox.IsRunning(); i++) { if (i % 10 == 0) Force(); Thread.Sleep(200); }
            return !Roblox.IsRunning();
        }

        public static void Ask() { Each(p => p.CloseMainWindow()); }
        public static void Force() { Each(p => p.Kill()); }
        static void Each(Action<Process> what)
        {
            foreach (Process p in Process.GetProcessesByName("RobloxPlayerBeta"))
                using (p) { try { what(p); } catch (Exception) { } }
        }
    }
}
