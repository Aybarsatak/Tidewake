// Macros, kept to what a player can do by hand (Deepwoken rulebook 1.1.1):
//  - Your own macros: one press runs up to ten inputs once. No repeats, no loops, no reading the game.
//  - Join retry: clicks the server under your mouse, closes Roblox's "Teleport Failed" box, and tries again.
//    To find that box it looks at a picture of the middle of the screen. It never reads the game itself.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tidewake
{
    public class Macro
    {
        public string Trigger { get; set; }
        public List<string> Steps { get; set; }
        public int Pause { get; set; }               // milliseconds between steps, 0 = all at the same time
        public List<int> Waits { get; set; }         // own wait after each step, or null to use Pause everywhere
        public int WaitAfter(int step) { return Math.Max(MacroRunner.MinPause, Waits != null && step < Waits.Count ? Waits[step] : Pause); }
        public bool OnlyAfterAttack { get; set; }
        public int AttackWindow { get; set; }        // milliseconds after the click, 0 = the default
        public int Window() { return AttackWindow > 0 ? AttackWindow : MacroRunner.DefaultWindow; }
        public bool Enabled { get; set; }

        public string Text()
        {
            var w = Enumerable.Range(0, Math.Max(1, Steps.Count - 1)).Select(i => WaitAfter(i)).Distinct().ToList();
            return Trigger.Replace("Mouse side button", "Side button") + ":  " + string.Join(Pause == 0 ? " + " : " > ", Steps.Select(k => k == "Left click" ? "M1" : k == "Right click" ? "M2" : k)) +
                (Pause == 0 ? "" : w.Count > 1 ? "  (own waits)" : "  (" + w[0] + " ms)") + (OnlyAfterAttack ? "  after M1" : "");
        }
        // A key as the last step stays down while you hold the trigger, so parry turns into block. Clicks don't.
        public bool HoldsLast() { return !Steps.Last().EndsWith("click"); }
        public bool Valid()
        {
            return Trigger != null && Steps != null && Steps.Count >= 1 && Steps.Count <= MacroRunner.MaxSteps &&
                Steps.All(k => Remap.Targets.Contains(k)) && Remap.Sources.Contains(Trigger) && (Pause != 0 || Steps.Distinct().Count() == Steps.Count) &&
                (Waits == null || Waits.All(v => v >= MacroRunner.MinPause && v <= MacroRunner.MaxWait));
        }
    }

    // A named group of macros, for example one per build. Only the chosen set runs.
    public class MacroSet
    {
        public const int Max = 20;
        public string Name { get; set; }
        public List<Macro> Macros { get; set; }

        public static string CleanName(string text, int number)
        {
            string t = (text ?? "").Trim();
            return t.Length == 0 ? "Set " + number : t.Length > 24 ? t.Substring(0, 24) : t;
        }
    }

    public class MacroRunner
    {
        public const int MaxSteps = 10, LongSteps = 4, MaxWait = 1000, Hold = 20, DefaultWindow = 300, MinPause = 10;      // milliseconds
        class Run
        {
            public Macro M; public bool Skipped, LastDown; public Func<bool> InGame;
            public bool Long { get { return M.Steps.Count >= LongSteps && M.Pause > 0; } }
        }
        volatile bool stop;          // ends a long macro early
        readonly Action<string, bool> send; readonly Action<int> sleep; readonly Func<long> clock;
        readonly BlockingCollection<Action> queue = new BlockingCollection<Action>();
        readonly Dictionary<string, Run> held = new Dictionary<string, Run>();
        readonly HashSet<string> plain = new HashSet<string>();
        volatile Dictionary<string, Macro> macros = new Dictionary<string, Macro>();
        const long Never = -100000;
        long attacked = Never; Thread worker;

        public MacroRunner(Action<string, bool> send, Action<int> sleep, Func<long> clock) { this.send = send; this.sleep = sleep; this.clock = clock; }

        public bool Any { get { return macros.Count > 0; } }
        // A click while a macro key or block (F) is down doesn't start a new attack, so it doesn't count.
        bool blocking;
        public void Attacked() { if (held.Count == 0 && plain.Count == 0 && !blocking) attacked = clock(); }

        public void Set(IEnumerable<Macro> list)
        {
            var d = new Dictionary<string, Macro>();
            foreach (Macro m in list) if (m.Enabled && m.Valid()) d[m.Trigger] = m;
            macros = d;
            if (d.Count == 0 || worker != null) return;
            worker = new Thread(() => { foreach (Action job in queue.GetConsumingEnumerable()) job(); }) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "macro" };
            worker.Start();
        }

        // Called for real keys only. Returns true if Tidewake takes over this press.
        public bool Handle(string from, bool down, Func<bool> inGame)
        {
            Run run; Macro m;
            if (from == "F") blocking = down;
            // Pressing F or any macro button ends a long macro that is still running, so you can always parry.
            if (down && !held.ContainsKey(from) && (from == "F" || macros.ContainsKey(from))) stop = true;
            if (!down)
            {
                plain.Remove(from);
                if (!held.TryGetValue(from, out run)) return false;
                held.Remove(from);
                if (!run.Skipped && run.M.HoldsLast()) { Run r = run; queue.Add(() => { if (r.LastDown) send(r.M.Steps.Last(), false); }); }
                return true;
            }
            if (held.ContainsKey(from)) return true;          // auto-repeat while holding
            if (plain.Contains(from) || !macros.TryGetValue(from, out m)) return false;
            if (!inGame() || (m.OnlyAfterAttack && clock() - attacked > m.Window())) { plain.Add(from); return false; }
            run = new Run { M = m, InGame = inGame, Skipped = queue.Count >= 3 };  // don't pile up when keys are mashed
            held[from] = run;
            attacked = Never;                                     // one click allows one feint, so the next press parries
            if (!run.Skipped) { Run r = run; queue.Add(() => Play(r)); }
            return true;
        }

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        static bool Modifier(string k) { return k == "Left Ctrl" || k == "Left Shift" || k == "Left Alt"; }

        // Waits in short slices during a long macro. Returns false if it should end here.
        bool Wait(Run run, int ms)
        {
            if (!run.Long) { sleep(ms); return true; }
            for (; ms > 0; ms -= 25) { if (stop) return false; sleep(Math.Min(25, ms)); }
            return !stop && run.InGame();
        }

        void Play(Run run)
        {
            Macro m = run.M;
            stop = false;
            // Windows normally rounds short pauses up to about 16 ms, so ask for exact ones during the macro.
            bool exact = false; try { exact = timeBeginPeriod(1) == 0; } catch (Exception) { }
            int n = m.Steps.Count;
            if (m.Pause == 0)
            {
                foreach (string k in m.Steps) send(k, true);
                sleep(Hold);
                for (int i = 0; i < n; i++) if (i < n - 1 || !m.HoldsLast()) send(m.Steps[i], false);
                run.LastDown = m.HoldsLast();
            }
            else
            {
                // Ctrl, Shift and Alt stay down through the next button, then let go, so a macro can use them again.
                var down = new Stack<string>();
                for (int i = 0; i < n; i++)
                {
                    if (i > 0 && !Wait(run, m.WaitAfter(i - 1))) break;
                    string k = m.Steps[i];
                    send(k, true); sleep(Hold);
                    if (i == n - 1 && m.HoldsLast()) run.LastDown = true;
                    else if (i < n - 1 && Modifier(k)) down.Push(k);
                    else { send(k, false); while (down.Count > 0) send(down.Pop(), false); }
                }
                while (down.Count > 0) { string k = down.Pop(); if (!run.LastDown || k != m.Steps[n - 1]) send(k, false); }
            }
            if (exact) timeEndPeriod(1);
        }
    }

    public enum JoinStop { None, Joined, Moved, LeftRoblox, TimeUp, Stuck }
    public enum JoinStep { Wait, ClickServer, ClickOk }

    public class JoinRetry
    {
        public const int NoAnswer = 8, MaxOkTries = 5;        // seconds without a box before clicking the server again
        public readonly int X, Y;
        readonly string connection; readonly DateTime start; readonly double pause;
        DateTime? server, ok, seen; int okTries;

        public JoinRetry(string connection, int x, int y, DateTime now, int pauseMs)
        { this.connection = connection; X = x; Y = y; start = now; pause = Math.Max(1000, pauseMs) / 1000.0; }

        // Without a visible connection there is no way to notice a successful join, so the run is kept short.
        public int LimitSeconds { get { return string.IsNullOrEmpty(connection) ? 30 : 600; } }

        public JoinStop Check(DateTime now, string connectionNow, int mx, int my, bool gameInFront)
        {
            if (!gameInFront) return JoinStop.LeftRoblox;
            if (Math.Abs(mx - X) > 12 || Math.Abs(my - Y) > 12) return JoinStop.Moved;
            if ((connectionNow ?? "") != (connection ?? "")) return JoinStop.Joined;
            if (okTries >= MaxOkTries) return JoinStop.Stuck;
            return (now - start).TotalSeconds > LimitSeconds ? JoinStop.TimeUp : JoinStop.None;
        }

        public JoinStep Next(DateTime now, bool boxOpen)
        {
            if (boxOpen)
            {
                if (seen == null) seen = now;
                if ((now - seen.Value).TotalSeconds < 0.3) return JoinStep.Wait;                // let it finish opening
                if (ok != null && (now - ok.Value).TotalSeconds < 1) return JoinStep.Wait;
                ok = now; okTries++; return JoinStep.ClickOk;
            }
            seen = null;
            bool answered = ok != null && (server == null || ok > server);
            if (server != null && !answered && (now - server.Value).TotalSeconds < NoAnswer) return JoinStep.Wait;
            if (answered && (now - ok.Value).TotalSeconds < pause) return JoinStep.Wait;
            server = now; okTries = 0; return JoinStep.ClickServer;
        }
    }

    // Finds the single wide white button of Roblox's grey message box in a picture.
    public static class FullBox
    {
        // Returns the middle of the button, or null. "px" is 0xAARRGGBB, row by row; cx is the middle of the game.
        public static Tuple<int, int> Find(int[] px, int w, int h, int cx)
        {
            if (cx < 0 || cx >= w) return null;
            for (int y = 0; y < h; y += 2)
            {
                if (!White(px[y * w + cx])) continue;
                int l = cx, r = cx;
                while (l > 0 && White(px[y * w + l - 1])) l--;
                while (r < w - 1 && White(px[y * w + r + 1])) r++;
                int bw = r - l + 1;
                if (bw < 200 || Math.Abs((l + r) / 2 - cx) > bw / 10) continue;
                int col = l + bw / 8, t = y, b = y;                    // beside the "Ok" text
                while (t > 0 && White(px[(t - 1) * w + col])) t--;
                while (b < h - 1 && White(px[(b + 1) * w + col])) b++;
                double shape = bw / (double)(b - t + 1);
                if (shape < 7.5 || shape > 13) continue;               // two-button boxes have narrower buttons
                int gap = Math.Max(4, bw / 40), my = (t + b) / 2;
                if (l - gap < 0 || r + gap >= w || t - gap < 0 || b + gap >= h) continue;
                if (Grey(px[my * w + l - gap]) && Grey(px[my * w + r + gap]) && Grey(px[(t - gap) * w + col]) && Grey(px[(b + gap) * w + col]))
                    return Tuple.Create((l + r) / 2, my);
            }
            return null;
        }
        static bool White(int c) { return (c >> 16 & 255) > 225 && (c >> 8 & 255) > 225 && (c & 255) > 225; }
        static bool Grey(int c)
        {
            int r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255;
            return r > 38 && r < 80 && g > 38 && g < 80 && b > 38 && b < 84 && Math.Abs(r - g) < 10 && Math.Abs(g - b) < 10;
        }
    }
}
