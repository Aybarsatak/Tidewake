using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Tidewake
{
    static class Ui
    {
        public static float Scale = 1f;
        public static Palette Now = Palette.Get(null, null);
        public static Color Bg { get { return Now.Bg; } }
        public static Color Panel { get { return Now.Panel; } }
        public static Color Field { get { return Now.Field; } }
        public static Color Line { get { return Now.Line; } }
        public static Color Text { get { return Now.Text; } }
        public static Color Muted { get { return Now.Muted; } }
        public static Color Accent { get { return Now.Accent; } }
        public static Color Ink { get { return Now.Ink; } }
        public static event Action Themed;

        // Swaps each control's old theme colours for the matching new ones.
        public static void Use(Palette next, params Form[] windows)
        {
            Color[] from = Now.Roles(), to = next.Roles(); Now = next;
            foreach (Form f in windows) { Recolor(f, from, to); f.Invalidate(true); }
            if (Themed != null) Themed();
        }
        static void Recolor(Control c, Color[] from, Color[] to)
        {
            foreach (Control k in c.Controls) Recolor(k, from, to);
            int b = Array.IndexOf(from, c.BackColor), f = Array.IndexOf(from, c.ForeColor);
            if (b >= 0) c.BackColor = to[b];
            if (f >= 0) c.ForeColor = to[f];
        }
        public static Font Body, Small, Head, Big, Bold;
        public static void Init()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Scale = Math.Max(1f, g.DpiX / 96f);
            Body = F(14, FontStyle.Regular); Small = F(13, FontStyle.Regular); Bold = F(14, FontStyle.Bold);
            Head = F(24, FontStyle.Regular); Big = F(18, FontStyle.Bold);
        }
        static Font F(float px, FontStyle s) { return new Font("Segoe UI", px * Scale, s, GraphicsUnit.Pixel); }
        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static Rectangle R(int x, int y, int w, int h) { return new Rectangle(S(x), S(y), S(w), S(h)); }
        public static GraphicsPath Round(Rectangle r, int rad)
        {
            var p = new GraphicsPath(); int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
    }

    class Btn : Button
    {
        readonly bool primary; bool hot; public bool Active;
        public Btn(string text, bool primary)
        {
            Text = text; this.primary = primary; Font = primary ? Ui.Bold : Ui.Body; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = primary ? Ui.Accent : Active ? Ui.Line : Ui.Field, fg = primary ? Ui.Ink : Ui.Text;
            if (hot && Enabled) fill = ControlPaint.Light(fill, 0.15f);
            if (!Enabled) { fill = Ui.Field; fg = Ui.Muted; }
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Ui.Round(r, Ui.S(5)))
            using (var b = new SolidBrush(fill)) e.Graphics.FillPath(b, p);
            if (Focused && ShowFocusCues)
                using (GraphicsPath p = Ui.Round(r, Ui.S(5))) using (var pen = new Pen(Ui.Text, 2)) e.Graphics.DrawPath(pen, p);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // A small box that asks for one line of text. Returns null if cancelled.
    class Ask : Form
    {
        readonly TextBox box = new TextBox();
        Ask(string title, string value, int max)
        {
            Text = title; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(Ui.S(340), Ui.S(110)); BackColor = Ui.Bg; ForeColor = Ui.Text; Font = Ui.Body;
            box.Bounds = Ui.R(20, 20, 300, 28); box.MaxLength = max; box.Text = value; box.BackColor = Ui.Field; box.ForeColor = Ui.Text; box.BorderStyle = BorderStyle.FixedSingle; box.AccessibleName = title;
            var ok = new Btn("Save", true) { Bounds = Ui.R(136, 62, 88, 32), DialogResult = DialogResult.OK };
            var no = new Btn("Cancel", false) { Bounds = Ui.R(232, 62, 88, 32), DialogResult = DialogResult.Cancel };
            Controls.Add(box); Controls.Add(ok); Controls.Add(no); AcceptButton = ok; CancelButton = no;
        }
        public static string For(Form owner, string title, string value, int max)
        {
            using (var a = new Ask(title, value, max) { TopMost = owner.TopMost }) return a.ShowDialog(owner) == DialogResult.OK ? a.box.Text : null;
        }
    }

    class MainForm : Form
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
        static uint showMessage;

        static readonly string[] Hotkeys = { "F6", "F7", "F8", "F10", "Insert", "Home", "End" };
        readonly Settings cfg = Settings.Load();
        readonly Overlay overlay;
        readonly ModuleView menuView;
        readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
        readonly List<Btn> nav = new List<Btn>();
        readonly Timer watch = new Timer { Interval = 1000 }, follow = new Timer { Interval = 200 };
        readonly Shade shade = new Shade();
        readonly Hint hint = new Hint();
        NotifyIcon tray;
        Label playStatus, perfStatus, verdict, netRouter, netWeb, regionNote;
        Panel regionChart, moduleList, keyList, macroList, flagList;
        Label flagNote;
        Label hotkeyMsg;
        Btn launch;
        List<Region> regions = Net.Regions();
        readonly RobloxState state = new RobloxState(); readonly ServerLog serverLog = new ServerLog(); bool lookingUp;
        bool sawGame, launching, closing, inGame, ours; DateTime? askedToClose;
        JoinRetry join; DateTime nextLook; volatile bool joinBusy; readonly Timer joinTimer = new Timer { Interval = 100 };
        readonly LeaveWatch leave = new LeaveWatch(); DateTime launched; Point desktop;

        static readonly KeyValuePair<string, int>[] TextureOpts = Opts("Roblox decides", -1, "Lowest", 0, "Low", 1, "Medium", 2, "High", 3);
        static readonly KeyValuePair<string, int>[] MsaaOpts = Opts("Roblox decides", 0, "Off (fastest)", 1, "2x", 2, "4x", 4);
        static readonly KeyValuePair<string, int>[] GrassOpts = Opts("Roblox decides", -1, "Off (fastest)", 0, "Near", 100, "Far", 500);
        static readonly KeyValuePair<string, int>[] DetailOpts = Opts("Roblox decides", -1, "Shortest (fastest)", 0, "Medium", 250, "Long", 750);
        Btn updateBtn; Label updateNote; Release found; Btn insanity; Tint tint; volatile Balance balance = Balance.None; volatile bool looking; DateTime nextColour; bool updating; int ticks; Action greet; ComboBox setBox; Btn newSet, delSet; bool fillingSets; Label sideNote;
        ComboBox cTex, cMsaa, cGrass, cDetail, cRender, cLevel, cLight; bool showing;
        CheckBox kFlags, kPower, kMode, kRec, kGpu;

        static KeyValuePair<string, int>[] Opts(params object[] a)
        {
            var l = new List<KeyValuePair<string, int>>();
            for (int i = 0; i < a.Length; i += 2) l.Add(new KeyValuePair<string, int>((string)a[i], (int)a[i + 1]));
            return l.ToArray();
        }

        public static bool IsWebUrl(string u)
        {
            Uri x; return Uri.TryCreate(u, UriKind.Absolute, out x) && (x.Scheme == "https" || x.Scheme == "http");
        }

        public MainForm()
        {
            Ui.Use(Palette.Get(cfg.Theme, cfg.Accent), hint);
            Text = "Tidewake"; BackColor = Ui.Bg; ForeColor = Ui.Text; Font = Ui.Body;
            FormBorderStyle = FormBorderStyle.None; MaximizeBox = false;
            ClientSize = new Size(Ui.S(860), Ui.S(590)); StartPosition = FormStartPosition.CenterScreen;
            var side = new Panel { Bounds = Ui.R(0, 0, 180, 590), BackColor = Ui.Panel };
            side.Controls.Add(L("Tidewake", 20, 22, 150, 28, Ui.Big, Ui.Accent));
            side.Controls.Add(L("Unofficial launcher", 20, 50, 155, 22, Ui.Small, Ui.Muted));
            Controls.Add(side);
            MouseEventHandler drag = (o, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            };
            side.MouseDown += drag; foreach (Control c in side.Controls) c.MouseDown += drag;
            var min = new Btn("\u2013", false) { Bounds = Ui.R(776, 8, 34, 26), AccessibleName = "Minimize" };
            var x = new Btn("\u00D7", false) { Bounds = Ui.R(816, 8, 34, 26), AccessibleName = "Close" };
            min.Click += (o, e) => { if (inGame) CloseMenu(true); else WindowState = FormWindowState.Minimized; };
            x.Click += (o, e) => { if (inGame) CloseMenu(true); else Close(); };
            Controls.Add(min); Controls.Add(x);
            int y = 96;
            foreach (string n in new[] { "Play", "Wiki", "Performance", "FastFlags", "Connection", "Keys", "Macros", "Auto join", "Modules", "Settings" })
            {
                string name = n;
                var b = new Btn(n, false) { Bounds = Ui.R(12, y, 156, 38) };
                b.Click += (o, e) => Go(name);
                side.Controls.Add(b); nav.Add(b); y += 44;
                var p = new Panel { Bounds = Ui.R(180, 0, 680, 590), Visible = false, BackColor = Ui.Bg };
                Controls.Add(p); pages[n] = p;
            }
            sideNote = L("Version " + Updater.Current.ToString(2), 20, 542, 150, 44, Ui.Small, Ui.Muted);
            sideNote.Cursor = Cursors.Hand; sideNote.Click += (o, e) => Go("Settings");
            side.Controls.Add(sideNote);
            overlay = new Overlay(cfg);
            WindowsTweaks.PowerRestore(cfg);   // in case the last session ended early
            tint = new Tint(cfg, new WindowsColour()); try { tint.Restore(); } catch (Exception) { }
            BuildPlay(pages["Play"]); BuildPerf(pages["Performance"]); BuildFlags(pages["FastFlags"]); BuildNet(pages["Connection"]); BuildModules(pages["Modules"]);
            var apps = new Panel { Bounds = Ui.R(180, 0, 680, 590), Visible = false, BackColor = Ui.Bg }; Controls.Add(apps); pages["Apps"] = apps; BuildApps(apps);
            BuildKeys(pages["Keys"]); BuildMacros(pages["Macros"]); BuildJoin(pages["Auto join"]); BuildSettings(pages["Settings"]);
            menuView = new ModuleView(cfg, null); pages["Wiki"].Padding = new Padding(0, Ui.S(40), 0, 0); pages["Wiki"].Controls.Add(menuView);
            shade.Click += (o, e) => CloseMenu(true);
            MakeTray();
            StartKeys();
            Go("Play");
            Shown += (o, e) => { try { Updater.CleanUp(AppDomain.CurrentDomain.BaseDirectory); } catch (Exception) { } if (Flags.Wanted(cfg) || cfg.FlagsWritten.Count > 0) SaveFlags(); if (cfg.AutoUpdate) CheckUpdate(true); };
            watch.Tick += (o, e) => Watch();
            watch.Start();
            follow.Tick += (o, e) => FollowGame();
            follow.Start();
            FormClosing += (o, e) =>
            {
                try { UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); UnregisterHotKey(Handle, 3); UnregisterHotKey(Handle, 4); UnregisterHotKey(Handle, 5); } catch (Exception) { }
                try { tint.Restore(); } catch (Exception) { }
                overlay.Save(); menuView.SaveNotes(); WindowsTweaks.PowerRestore(cfg); if (tray != null) tray.Dispose();
            };
        }

        static Label L(string t, int x, int y, int w, int h, Font f, Color c)
        {
            return new Label { Text = t, Bounds = Ui.R(x, y, w, h), Font = f, ForeColor = c, UseMnemonic = false };
        }

        public void Go(string page)
        {
            foreach (var kv in pages) kv.Value.Visible = kv.Key == page;
            foreach (Btn b in nav) { b.Active = b.Text == page; b.Invalidate(); }
            if (page == "Play") RefreshPlay();
            if (page == "Wiki") menuView.Open();
            if (page == "Performance") ShowLevel();
        }

        // ---------- Play ----------
        void BuildPlay(Panel p)
        {
            p.Controls.Add(L("Play Deepwoken", 32, 28, 600, 36, Ui.Head, Ui.Text));
            launch = new Btn("Launch Deepwoken", true) { Bounds = Ui.R(32, 84, 260, 52) };
            launch.Click += (o, e) => Launch();
            p.Controls.Add(launch);
            var ov = new Btn("Side panel", false) { Bounds = Ui.R(304, 84, 150, 52) };
            ov.Click += (o, e) => overlay.Toggle();
            p.Controls.Add(ov);
            var quit = new Btn("Close Roblox", false) { Bounds = Ui.R(466, 84, 150, 52) };
            quit.Click += (o, e) => CloseRoblox();
            p.Controls.Add(quit);
            p.Controls.Add(L("Gank won, returning to MCK HQ", 32, 148, 610, 26, Ui.Big, Ui.Accent));
            Label praise = L("", 32, 176, 460, 24, Ui.Body, Ui.Text);
            greet = () => praise.Text = "You're a godly ganker, " + cfg.Player();
            greet();
            var rename = new Btn("Change name", false) { Bounds = Ui.R(500, 172, 116, 30) };
            rename.Click += (o, e) => { string n = Ask.For(this, "Your name", cfg.Player(), 20); if (n != null) { cfg.PlayerName = n.Trim() == "" ? null : n.Trim(); cfg.Save(); greet(); } };
            p.Controls.Add(praise); p.Controls.Add(rename);
            playStatus = L("", 32, 216, 610, 136, Ui.Body, Ui.Text);
            p.Controls.Add(playStatus);
            p.Controls.Add(L("Set these inside Deepwoken", 32, 366, 600, 26, Ui.Big, Ui.Text));
            p.Controls.Add(L("Cogwheel (top left) > Network > Preferred Region: your best region from the Connection page.\r\n\r\n" +
                "Cogwheel > Network > Ping Compensation: On. It delays incoming damage slightly, so you have more time to react.\r\n\r\n" +
                "Server list: choose the same region at the top left before you join.",
                32, 398, 610, 170, Ui.Body, Ui.Muted));
        }

        void RefreshPlay()
        {
            greet();
            int n = Roblox.InstallFolders().Count;
            playStatus.Text =
                (n > 0 ? "Roblox: found" : "Roblox: not found in the usual folders. Launching may still work.") + "\r\n\r\n" +
                "Graphics settings: " + (cfg.FlagsOn ? "on" : "off (see Performance)") + ".   FastFlags in use: " + cfg.FlagItems.Count(i => i.Enabled && FlagList.Accepted.Contains(i.Name)) + " working, " + cfg.FlagItems.Count(i => i.Enabled && !FlagList.Accepted.Contains(i.Name)) + " ignored by Roblox" + "\r\n\r\n" +
                "Best region: " + (cfg.BestRegion ?? "not tested yet. Run the test in Connection.") + "\r\n\r\n" +
                "In game: " + cfg.MenuHotkey + " opens this menu, " + cfg.Hotkey + " opens the wiki at the side.";
        }

        static bool RobloxOpen() { return GameWindow.Find() != IntPtr.Zero; }

        async void Launch()
        {
            if (launching || closing) return;
            if (Roblox.IsRunning())
            {
                // A Roblox in the tray would swallow the launch and keep old settings, so it has to go first.
                bool window = RobloxOpen();
                if (window && MessageBox.Show(this, "Roblox is already open. Close it and launch Deepwoken?\n\nIf you're in a game, you'll leave it.", "Tidewake", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                closing = true; launch.Enabled = false; launch.Text = "Closing old Roblox...";
                bool gone = await Task.Run(() => RobloxExit.CloseAll(window));
                closing = false; if (IsDisposed) return;
                LaunchDone(); askedToClose = null; state.Reset();
                if (!gone)
                {
                    MessageBox.Show(this, "Windows didn't let Tidewake close the Roblox running in the background. End it in Task Manager (Ctrl+Shift+Esc), then launch again.", "Tidewake");
                    return;
                }
            }
            StartGame();
        }

        void StartGame()
        {
            try { if (Flags.Wanted(cfg) || cfg.FlagsWritten.Count > 0) { Flags.Sync(Roblox.InstallFolders(), cfg); cfg.Save(); } }
            catch (Exception ex) { MessageBox.Show(this, "The performance settings weren't applied: " + ex.Message, "Tidewake"); }
            try
            {
                Process.Start(new ProcessStartInfo(Roblox.LaunchLink) { UseShellExecute = true });
                WindowsTweaks.PowerOn(cfg);
                sawGame = false; launching = true; ours = true; leave.Reset(); launched = DateTime.Now;
                launch.Enabled = false; launch.Text = "Starting Roblox...";
            }
            catch (Exception)
            {
                MessageBox.Show(this, "Windows couldn't open Roblox. Install it from roblox.com/download, then try again.", "Tidewake");
            }
        }

        void Watch()
        {
            if (closing) return;
            bool process = Roblox.IsRunning(), running = state.Open(DateTime.Now, process, process && RobloxOpen());
            if (!process) askedToClose = null;
            else if (askedToClose.HasValue && (DateTime.Now - askedToClose.Value).TotalSeconds > 6) { RobloxExit.Force(); askedToClose = DateTime.Now; }
            else if (cfg.NoBackground && !launching && !running && state.InBackground(DateTime.Now) && !RobloxExit.Updating()) RobloxExit.Force();
            if (++ticks % 10 == 0)
            {
                // Roblox makes a new folder when it updates, and that one starts without the flags.
                bool missing = false; try { missing = Flags.Missing(Roblox.InstallFolders(), cfg); } catch (Exception) { }
                if (missing)
                {
                    SaveFlags(); Rectangle? g = running ? GameWindow.Area() : null;
                    if (g.HasValue) hint.Say("Roblox updated itself. Restart it once to load your graphics settings.", g.Value);
                }
                if (ticks % 10800 == 0 && cfg.AutoUpdate && found == null) CheckUpdate(true);      // every 3 hours
            }
            if (launching)
            {
                Rectangle? game = running ? GameWindow.Area() : null;
                if (game.HasValue)
                {
                    LaunchDone(); Hide();
                    hint.Say(cfg.MenuHotkey + "  menu      " + cfg.Hotkey + "  wiki", game.Value);
                }
                else if ((DateTime.Now - launched).TotalSeconds > 120) LaunchDone();
            }
            CheckServer(running);
            if (running) { sawGame = true; CheckLeave(); return; }
            if (sawGame)
            {
                // The game closed: put things back and show the launcher again.
                sawGame = ours = false; leave.Reset();
                if (inGame) CloseMenu(false);
                overlay.Close(false); hint.Hide(); WindowsTweaks.PowerRestore(cfg);
                Show(); RefreshPlay();
            }
            else if (cfg.PowerPlanToRestore != null && (DateTime.Now - launched).TotalMinutes > 5) WindowsTweaks.PowerRestore(cfg);
        }

        async void CheckServer(bool running)
        {
            if (!cfg.RegionNotice || !running || lookingUp) return;
            string ip = null;
            try { ip = serverLog.Poll(ServerLog.Folder, DateTime.Now, !ours); } catch (Exception) { }
            if (ip == null) return;
            lookingUp = true;
            ServerPlace place = null; double? ms = null;
            await Task.Run(() =>
            {
                try { place = ServerInfo.Find(ip); } catch (Exception) { }
                try { PingStats s = Net.PingMany(IPAddress.Parse(ip), 5); if (s.Ok) ms = s.Avg; } catch (Exception) { }
            });
            lookingUp = false;
            Rectangle? g = GameWindow.Area(); string text = ServerInfo.Describe(place, ms, cfg.PingLimit, cfg.BestRegion);
            if (g.HasValue && text != null && !IsDisposed) hint.Say(text, g.Value, ServerInfo.Bad(place, ms, cfg.PingLimit, cfg.BestRegion) ? 14 : 7);
        }

        // Only for games started from Tidewake, so other Roblox games are left alone.
        void CheckLeave()
        {
            if (askedToClose.HasValue || !ours || !cfg.CloseOnLeave) return;
            bool? on = RobloxExit.HasGameConnection();
            if (!on.HasValue) return;
            LeaveStep step = leave.Tick(DateTime.Now, on.Value);
            if (step == LeaveStep.Close) CloseRoblox();
            else if (step == LeaveStep.Warn)
            {
                Rectangle? g = GameWindow.Area();
                if (g.HasValue) hint.Say("You left the game. Closing Roblox in 10 seconds. " + cfg.MenuHotkey + " cancels.", g.Value);
            }
        }

        void CloseRoblox()
        {
            if (!Roblox.IsRunning()) return;
            RobloxExit.Ask(); askedToClose = DateTime.Now;
        }

        void LaunchDone() { launching = false; launch.Enabled = true; launch.Text = "Launch Deepwoken"; }

        // ---------- Performance ----------
        void BuildPerf(Panel p)
        {
            p.Controls.Add(L("Performance", 32, 28, 600, 36, Ui.Head, Ui.Text));
            int x = 32;
            foreach (string n in new[] { "Max FPS", "Balanced", "Quality" })
            {
                string name = n;
                var b = new Btn(n, false) { Bounds = Ui.R(x, 78, 120, 36) };
                b.Click += (o, e) => { Flags.Preset(cfg, name); kFlags.Checked = true; ShowPerf(); perfStatus.Text = name + " selected. Press Apply."; };
                p.Controls.Add(b); x += 130;
            }
            cLevel = C(p, "Graphics level", 124, new[] { "Use Roblox's slider" }.Concat(Enumerable.Range(1, 21).Select(n => "Locked at " + n + (n == 1 ? " (fastest)" : n == 21 ? " (best looking)" : ""))));
            cLight = C(p, "Lighting", 154, FlagList.Lighting);
            cLevel.SelectedIndexChanged += (o, e) => { if (showing) return; FlagList.SetLevel(cfg.FlagItems, cLevel.SelectedIndex); LevelChanged(); };
            cLight.SelectedIndexChanged += (o, e) => { if (showing) return; FlagList.SetLighting(cfg.FlagItems, cLight.SelectedIndex); LevelChanged(); };
            insanity = new Btn("", false) { Bounds = Ui.R(506, 121, 142, 30) }; insanity.Click += (o, e) => ToggleInsanity();
            ComboBox power = D(506, 156, 142, TintMath.Names); power.AccessibleName = "Insanity mode brightness"; power.SelectedIndex = Math.Max(0, Math.Min(2, cfg.InsanityStrength));
            power.SelectedIndexChanged += (o, e) => { cfg.InsanityStrength = power.SelectedIndex; cfg.Save(); UpdateTint(); };
            ComboBox insKey = D(506, 188, 142, new[] { "Key: none" }.Concat(Hotkeys.Select(k => "Key: " + k)).ToArray()); insKey.AccessibleName = "Insanity mode key";
            insKey.SelectedIndex = Array.IndexOf(Hotkeys, cfg.InsanityKey) + 1;
            insKey.SelectedIndexChanged += (o, e) =>
            {
                string k = insKey.SelectedIndex > 0 ? Hotkeys[insKey.SelectedIndex - 1] : null;
                if (k == cfg.InsanityKey) return;
                if (cfg.KeyTaken(k, cfg.InsanityKey)) { perfStatus.Text = "Tidewake already uses that key. Choose another one."; insKey.SelectedIndex = Array.IndexOf(Hotkeys, cfg.InsanityKey) + 1; return; }
                cfg.InsanityKey = k; cfg.Save(); BindKeys(); perfStatus.Text = k == null ? "No key switches insanity mode now." : k + " switches insanity mode in game.";
            };
            p.Controls.Add(insanity); p.Controls.Add(power); p.Controls.Add(insKey); ShowInsanity();
            kFlags = K("Use these graphics settings", 32, 188); kFlags.Width = Ui.S(440); p.Controls.Add(kFlags);
            cTex = C(p, "Texture quality", 218, TextureOpts.Select(o => o.Key));
            cMsaa = C(p, "Edge smoothing", 248, MsaaOpts.Select(o => o.Key));
            cGrass = C(p, "Grass", 278, GrassOpts.Select(o => o.Key));
            cDetail = C(p, "Model detail distance", 308, DetailOpts.Select(o => o.Key));
            cRender = C(p, "Graphics engine", 338, new[] { "Automatic", "Direct3D 11", "Vulkan" });
            p.Controls.Add(L("Windows", 32, 378, 300, 26, Ui.Big, Ui.Text));
            kPower = K("High performance power plan while Roblox is open", 32, 406);
            kMode = K("Turn on Windows Game Mode", 32, 432);
            kRec = K("Turn off background game recording (also stops Xbox clips)", 32, 458);
            kGpu = K("Run Roblox on the faster graphics card", 32, 484);
            p.Controls.AddRange(new Control[] { kPower, kMode, kRec, kGpu });
            var apply = new Btn("Apply", true) { Bounds = Ui.R(32, 520, 120, 40) };
            apply.Click += (o, e) => ApplyPerf();
            var undo = new Btn("Undo everything", false) { Bounds = Ui.R(162, 520, 150, 40) };
            undo.Click += (o, e) => UndoPerf();
            p.Controls.Add(apply); p.Controls.Add(undo);
            perfStatus = L("", 326, 520, 330, 62, Ui.Small, Ui.Muted);
            p.Controls.Add(perfStatus);
            ShowPerf();
        }

        static CheckBox K(string t, int x, int y)
        {
            return new CheckBox { Text = t, Bounds = Ui.R(x, y, 620, 26), ForeColor = Ui.Text, Font = Ui.Body };
        }

        static ComboBox C(Panel p, string label, int y, IEnumerable<string> items)
        {
            p.Controls.Add(L(label, 52, y + 4, 200, 26, Ui.Body, Ui.Muted));
            var c = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Ui.Field,
                ForeColor = Ui.Text, Bounds = Ui.R(260, y, 230, 28), Font = Ui.Body, AccessibleName = label
            };
            c.Items.AddRange(items.Cast<object>().ToArray());
            p.Controls.Add(c);
            return c;
        }

        static void Pick(ComboBox c, KeyValuePair<string, int>[] o, int v) { c.SelectedIndex = Math.Max(0, Array.FindIndex(o, k => k.Value == v)); }

        void ShowInsanity() { insanity.Text = cfg.InsanityMode ? "Insanity mode: on" : "Insanity mode: off"; insanity.Active = cfg.InsanityMode; insanity.Invalidate(); }

        void ToggleInsanity()
        {
            cfg.InsanityMode = !cfg.InsanityMode; cfg.Save(); tint.Retry(); balance = Balance.None; UpdateTint(); ShowInsanity();
            perfStatus.Text = tint.Failed ? "Windows doesn't allow colour changes on this screen. HDR can cause that." :
                cfg.InsanityMode ? "Brightens the game, and fixes the colours only when insanity shows." : "Your normal colours are back.";
            Rectangle? g = GameWindow.Area(); if (g.HasValue && !inGame) hint.Say(tint.Failed ? "Insanity mode doesn't work on this screen" : cfg.InsanityMode ? "Insanity mode on" : "Insanity mode off", g.Value, 3);
        }

        // Only while Roblox or Tidewake's own windows over it are in front.
        void UpdateTint()
        {
            string screen = null;
            if (cfg.InsanityMode)
            {
                Rectangle? g = GameWindow.Area(); Front f = g.HasValue ? GameWindow.InFront() : Front.Other;
                if (f == Front.Unknown) return;
                if (g.HasValue && (f == Front.Game || (f == Front.Tidewake && (inGame || overlay.Visible)))) screen = Screen.FromRectangle(g.Value).DeviceName;
            }
            tint.Update(screen, balance);
            if (screen == null || tint.Failed || looking || inGame || overlay.Visible || DateTime.UtcNow < nextColour) return;
            // Once a second, away from the window's own thread, so it can't slow down keys or macros.
            Rectangle area = GameWindow.Area() ?? Rectangle.Empty; if (area.IsEmpty) return;
            looking = true; nextColour = DateTime.UtcNow.AddSeconds(1); int power = cfg.InsanityStrength;
            Task.Run(() =>
            {
                try { double[] c = PictureColour.Average(area); if (c != null) balance = TintMath.Next(balance, TintMath.For(c, power)); }
                catch (Exception) { }
                finally { looking = false; }
            });
        }

        void LevelChanged() { FillFlags(); perfStatus.Text = SaveFlags(); }

        void ShowLevel()
        {
            showing = true;
            cLevel.SelectedIndex = FlagList.GetLevel(cfg.FlagItems); cLight.SelectedIndex = FlagList.GetLighting(cfg.FlagItems);
            showing = false;
        }

        void ShowPerf()
        {
            ShowLevel();
            Pick(cTex, TextureOpts, cfg.Texture); Pick(cMsaa, MsaaOpts, cfg.Msaa);
            Pick(cGrass, GrassOpts, cfg.Grass); Pick(cDetail, DetailOpts, cfg.Detail);
            cRender.SelectedItem = cfg.Renderer; if (cRender.SelectedIndex < 0) cRender.SelectedIndex = 0;
            if (!kFlags.Checked) kFlags.Checked = cfg.FlagsOn;
            kPower.Checked = cfg.PowerPlan; kMode.Checked = cfg.GameMode; kRec.Checked = cfg.NoRecording; kGpu.Checked = cfg.FastGpu;
        }

        void ApplyPerf()
        {
            cfg.Texture = TextureOpts[cTex.SelectedIndex].Value; cfg.Msaa = MsaaOpts[cMsaa.SelectedIndex].Value;
            cfg.Grass = GrassOpts[cGrass.SelectedIndex].Value; cfg.Detail = DetailOpts[cDetail.SelectedIndex].Value;
            cfg.Renderer = (string)cRender.SelectedItem;
            cfg.FlagsOn = kFlags.Checked; cfg.PowerPlan = kPower.Checked; cfg.GameMode = kMode.Checked;
            cfg.NoRecording = kRec.Checked; cfg.FastGpu = kGpu.Checked;
            try
            {
                List<string> f = Roblox.InstallFolders();
                Flags.Sync(f, cfg);
                WindowsTweaks.Apply(cfg, f);
                perfStatus.Text = f.Count == 0 && Flags.Wanted(cfg)
                    ? "Saved, but Roblox wasn't found, so the FastFlags aren't active yet."
                    : "Applied. Restart Roblox if it's open.";
            }
            catch (Exception ex) { perfStatus.Text = "Not everything was applied: " + ex.Message; }
            cfg.Save();
        }

        void UndoPerf()
        {
            try
            {
                Flags.Undo(Roblox.InstallFolders()); WindowsTweaks.Undo(cfg); WindowsTweaks.PowerRestore(cfg);
                foreach (FlagItem i in cfg.FlagItems) i.Enabled = false;
                FillFlags();
                cfg.FlagsOn = cfg.PowerPlan = cfg.GameMode = cfg.NoRecording = cfg.FastGpu = false;
                kFlags.Checked = false; ShowPerf(); cfg.Save();
                perfStatus.Text = "Everything is back to how it was.";
            }
            catch (Exception ex) { perfStatus.Text = "Not everything was undone: " + ex.Message; }
        }

        // ---------- FastFlags ----------
        void BuildFlags(Panel p)
        {
            p.Controls.Add(L("FastFlags", 32, 28, 600, 36, Ui.Head, Ui.Text));
            p.Controls.Add(L("Roblox only uses flags marked Works. These replace matching Performance settings.", 32, 70, 616, 24, Ui.Small, Ui.Muted));
            flagList = new Panel { Bounds = Ui.R(32, 102, 632, 292), AutoScroll = true, BackColor = Ui.Bg };
            p.Controls.Add(flagList);
            Btn low = new Btn("Low latency", false) { Bounds = Ui.R(32, 406, 120, 32) }, ultra = new Btn("Ultra low latency", false) { Bounds = Ui.R(160, 406, 150, 32) },
                none = new Btn("Turn all off", false) { Bounds = Ui.R(318, 406, 120, 32) };
            low.Click += (o, e) => AddFlags(FlagList.LowLatency); ultra.Click += (o, e) => AddFlags(FlagList.UltraLowLatency);
            none.Click += (o, e) => { foreach (FlagItem i in cfg.FlagItems) i.Enabled = false; FillFlags(); flagNote.Text = "All off. " + SaveFlags(); };
            p.Controls.AddRange(new Control[] { low, ultra, none });
            p.Controls.Add(L("Paste more flags", 32, 450, 300, 22, Ui.Small, Ui.Muted));
            var paste = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Bounds = Ui.R(32, 472, 500, 48), BackColor = Ui.Field, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.Small, AccessibleName = "Paste more flags" };
            var add = new Btn("Add", false) { Bounds = Ui.R(544, 472, 104, 48) };
            add.Click += (o, e) => { if (AddFlags(paste.Text)) paste.Text = ""; };
            flagNote = L("Changes are saved straight away. Roblox loads them when it starts.", 32, 534, 616, 44, Ui.Small, Ui.Muted);
            p.Controls.AddRange(new Control[] { paste, add, flagNote });
            FillFlags();
        }

        // Writes the flags straight away, so there is nothing to forget.
        string SaveFlags()
        {
            string text;
            try
            {
                List<string> f = Roblox.InstallFolders(); Flags.Sync(f, cfg);
                text = f.Count == 0 ? "Saved, but Roblox wasn't found, so the flags aren't written yet." : RobloxOpen() ? "Saved. Restart Roblox to see it." : "Saved. Roblox will use it at the next start.";
            }
            catch (Exception ex) { text = "Not saved to Roblox: " + ex.Message; }
            cfg.Save();
            return text;
        }

        bool AddFlags(string text)
        {
            List<string> skipped; List<FlagItem> got = FlagList.Read(text, out skipped);
            if (got.Count == 0 && skipped.Count == 0) { flagNote.Text = "No FastFlags found in that text."; return false; }
            FlagList.Merge(cfg.FlagItems, got); FillFlags();
            flagNote.Text = got.Count + " set, " + got.Count(g => FlagList.Accepted.Contains(g.Name)) + " of them accepted by Roblox. " + SaveFlags() +
                (skipped.Count > 0 ? " Needs a valid value: " + string.Join(", ", skipped) : "");
            return true;
        }

        void FillFlags()
        {
            flagList.SuspendLayout();
            foreach (Control c in flagList.Controls.Cast<Control>().ToList()) c.Dispose();
            flagList.Controls.Clear();
            int y = 0;
            foreach (FlagItem i in cfg.FlagItems.OrderByDescending(f => FlagList.Accepted.Contains(f.Name)))
            {
                FlagItem item = i; bool works = FlagList.Accepted.Contains(i.Name);
                CheckBox k = K(i.Name, 0, y); k.Width = Ui.S(372); k.AutoEllipsis = true; k.Checked = i.Enabled;
                k.CheckedChanged += (o, e) =>
                {
                    item.Enabled = k.Checked;
                    if (k.Checked && FlagList.OneEngine(cfg.FlagItems, item)) BeginInvoke((Action)FillFlags);
                    flagNote.Text = SaveFlags();
                };
                TextBox v = T(378, y, 74); v.Text = i.Value; v.AccessibleName = i.Name + " value";
                v.Leave += (o, e) =>
                {
                    string good = FlagList.Clean(item.Name, v.Text);
                    if (good == null) flagNote.Text = item.Name.Contains("FFlag") ? "Use True or False." : "Use a whole number.";
                    else if (good != item.Value) { item.Value = good; flagNote.Text = SaveFlags(); }
                    v.Text = item.Value;
                };
                flagList.Controls.Add(k); flagList.Controls.Add(v);
                flagList.Controls.Add(L(works ? "Works" : "Ignored", 462, y + 3, 64, 24, Ui.Small, works ? Ui.Accent : Ui.Muted));
                var rm = new Btn("Remove", false) { Bounds = Ui.R(528, y, 76, 26) };
                rm.Click += (o, e) => { cfg.FlagItems.Remove(item); flagNote.Text = SaveFlags(); Point at = flagList.AutoScrollPosition; BeginInvoke((Action)(() => { FillFlags(); flagList.AutoScrollPosition = new Point(0, -at.Y); })); };
                flagList.Controls.Add(rm);
                y += 32;
            }
            flagList.ResumeLayout();
        }

        // ---------- Connection ----------
        void BuildNet(Panel p)
        {
            p.Controls.Add(L("Connection", 32, 28, 600, 36, Ui.Head, Ui.Text));
            p.Controls.Add(L("Best region", 32, 80, 300, 26, Ui.Big, Ui.Text));
            var t = new Btn("Test regions", true) { Bounds = Ui.R(498, 76, 150, 36) };
            p.Controls.Add(t);
            regionChart = new Panel { Bounds = Ui.R(32, 122, 616, 186), BackColor = Ui.Bg };
            regionChart.Paint += PaintRegions;
            p.Controls.Add(regionChart);
            regionNote = L("Estimates your ping to each part of the world. In-game ping will differ a little.", 32, 312, 616, 44, Ui.Small, Ui.Muted);
            p.Controls.Add(regionNote);
            t.Click += async (o, e) =>
            {
                t.Enabled = false; t.Text = "Testing...";
                regions = Net.Regions();
                await Task.WhenAll(regions.Select(r => Task.Run(() => Net.Measure(r))));
                Region best = regions.Where(r => r.Ms.HasValue).OrderBy(r => r.Ms.Value).FirstOrDefault();
                if (best == null) regionNote.Text = "No region answered. Check your internet connection or firewall, then test again.";
                else
                {
                    cfg.BestRegion = best.Name; cfg.Save();
                    regionNote.Text = "Choose " + best.Name + " in Deepwoken: cogwheel > Network > Preferred Region, and at the top left of the server list.";
                }
                t.Enabled = true; t.Text = "Test regions"; regionChart.Invalidate();
            };

            p.Controls.Add(L("Lag check", 32, 376, 300, 26, Ui.Big, Ui.Text));
            var c = new Btn("Find the cause", true) { Bounds = Ui.R(498, 372, 150, 36) };
            p.Controls.Add(c);
            netRouter = L("PC to router: not tested", 32, 416, 616, 24, Ui.Body, Ui.Text);
            netWeb = L("PC to internet: not tested", 32, 442, 616, 24, Ui.Body, Ui.Text);
            verdict = L("Takes about 10 seconds. For lag spikes, run it while they're happening.", 32, 476, 616, 66, Ui.Body, Ui.Muted);
            p.Controls.AddRange(new Control[] { netRouter, netWeb, verdict });
            CheckBox tell = K("Show the server's region and ping when I join. Warn above", 32, 548); tell.Width = Ui.S(430); tell.Checked = cfg.RegionNotice;
            tell.CheckedChanged += (o, e) => { cfg.RegionNotice = tell.Checked; cfg.Save(); };
            int[] limits = { 60, 80, 100, 120, 150, 200 };
            ComboBox limit = D(470, 546, 100, limits.Select(v => v + " ms").ToArray()); limit.SelectedIndex = Math.Max(0, Array.IndexOf(limits, cfg.PingLimit));
            limit.SelectedIndexChanged += (o, e) => { cfg.PingLimit = limits[limit.SelectedIndex]; cfg.Save(); };
            p.Controls.Add(tell); p.Controls.Add(limit);
            c.Click += async (o, e) =>
            {
                c.Enabled = false; c.Text = "Checking...";
                NetworkInterface n = Net.ActiveAdapter();
                bool wifi = n != null && n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                IPAddress gw = n == null ? null : Net.Gateway(n);
                Task<PingStats> a = Task.Run(() => gw == null ? null : Net.PingMany(gw, 40));
                Task<PingStats> b = Task.Run(() => Net.PingMany(IPAddress.Parse("1.1.1.1"), 40));
                PingStats r = await a, w = await b;
                netRouter.Text = "PC to router (" + (wifi ? "Wi-Fi" : "cable or other") + "): " + Describe(r);
                netWeb.Text = "PC to internet: " + Describe(w);
                verdict.Text = Net.Verdict(r, w, wifi); verdict.ForeColor = Ui.Text;
                c.Enabled = true; c.Text = "Find the cause";
            };
        }

        static string Describe(PingStats s)
        {
            if (s == null || !s.Ok) return "no reply";
            return string.Format("{0:0} ms, jitter {1:0.0} ms, {2:0}% lost", s.Avg, s.Jitter, s.LossPct);
        }

        void PaintRegions(object o, PaintEventArgs e)
        {
            double max = Math.Max(100, regions.Max(r => r.Ms ?? 0));
            Region best = regions.Where(r => r.Ms.HasValue).OrderBy(r => r.Ms.Value).FirstOrDefault();
            int y = 0;
            foreach (Region r in regions.OrderBy(r => r.Ms ?? 1e9))
            {
                TextRenderer.DrawText(e.Graphics, r.Name, r == best ? Ui.Bold : Ui.Body, Ui.R(0, y, 130, 26), Ui.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                using (var b = new SolidBrush(Ui.Field)) e.Graphics.FillRectangle(b, Ui.R(136, y + 8, 390, 10));
                if (r.Ms.HasValue)
                    using (var b = new SolidBrush(r == best ? Ui.Accent : Ui.Muted))
                        e.Graphics.FillRectangle(b, Ui.R(136, y + 8, Math.Max(3, (int)(390 * r.Ms.Value / max)), 10));
                TextRenderer.DrawText(e.Graphics, r.Ms.HasValue ? r.Ms.Value.ToString("0") + " ms" : "-", Ui.Body, Ui.R(532, y, 84, 26), Ui.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                y += 31;
            }
        }

        // ---------- Modules ----------
        void BuildModules(Panel p)
        {
            p.Controls.Add(L("Modules", 32, 28, 600, 36, Ui.Head, Ui.Text));
            p.Controls.Add(L("Tabs shown on the Wiki page and in the side panel.", 32, 76, 600, 26, Ui.Body, Ui.Muted));
            moduleList = new Panel { Bounds = Ui.R(32, 116, 616, 262), AutoScroll = true, BackColor = Ui.Bg };
            p.Controls.Add(moduleList);
            FillModules();

            p.Controls.Add(L("Add a website", 32, 396, 400, 26, Ui.Big, Ui.Text));
            p.Controls.Add(L("Name", 32, 434, 110, 26, Ui.Body, Ui.Muted));
            p.Controls.Add(L("Address", 32, 470, 110, 26, Ui.Body, Ui.Muted));
            var name = T(144, 430, 260); var url = T(144, 466, 390);
            p.Controls.Add(name); p.Controls.Add(url);
            Label msg = L("Opens as its own tab next to the wiki.", 144, 504, 500, 26, Ui.Small, Ui.Muted);
            p.Controls.Add(msg);
            var add = new Btn("Add", true) { Bounds = Ui.R(544, 464, 104, 32) };
            add.Click += (o, e) =>
            {
                string u = url.Text.Trim(); if (u != "" && !u.Contains("://")) u = "https://" + u;
                if (name.Text.Trim() == "" || !IsWebUrl(u)) { msg.Text = "Enter a name and a web address, like example.com."; return; }
                cfg.Modules.Add(new WebModule { Name = name.Text.Trim(), Url = u, Enabled = true });
                cfg.Save(); name.Text = url.Text = ""; msg.Text = "Added."; FillModules(); RebuildViews();
            };
            p.Controls.Add(add);
        }

        static TextBox T(int x, int y, int w)
        {
            return new TextBox { Bounds = Ui.R(x, y, w, 28), BackColor = Ui.Field, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.Body };
        }

        void FillModules()
        {
            moduleList.Controls.Clear();
            int y = 0;
            foreach (WebModule m in cfg.Modules)
            {
                WebModule mod = m;
                CheckBox k = K(m.Name, 0, y + 4); k.Width = Ui.S(460); k.Checked = m.Enabled;
                k.CheckedChanged += (o, e) => { mod.Enabled = k.Checked; cfg.Save(); RebuildViews(); };
                moduleList.Controls.Add(k);
                if (!m.IsWiki())
                {
                    var rm = new Btn("Remove", false) { Bounds = Ui.R(490, y, 96, 30) };
                    rm.Click += (o, e) => { cfg.Modules.Remove(mod); cfg.Save(); FillModules(); RebuildViews(); };
                    moduleList.Controls.Add(rm);
                }
                y += 38;
            }
            CheckBox n = K("Notes", 0, y + 4); n.Width = Ui.S(460); n.Checked = cfg.NotesEnabled;
            n.CheckedChanged += (o, e) => { cfg.NotesEnabled = n.Checked; cfg.Save(); RebuildViews(); };
            moduleList.Controls.Add(n);
        }

        void RebuildViews() { overlay.View.Rebuild(); menuView.Rebuild(); }

        // ---------- Keys ----------
        void BuildKeys(Panel p)
        {
            p.Controls.Add(L("Keys", 32, 28, 600, 36, Ui.Head, Ui.Text));
            p.Controls.Add(L("Put an action on an easier button. One press sends one input, and holding works too. " +
                "This only runs while Roblox is focused, including while you type in chat.", 32, 72, 616, 48, Ui.Body, Ui.Muted));
            CheckBox on = K("Use these keys in Roblox", 32, 126); on.Checked = cfg.KeysOn;
            on.CheckedChanged += (o, e) => { cfg.KeysOn = on.Checked; SaveKeys(); };
            p.Controls.Add(on);
            p.Controls.Add(L("When I press", 32, 168, 220, 24, Ui.Small, Ui.Muted));
            p.Controls.Add(L("Roblox gets", 282, 168, 200, 24, Ui.Small, Ui.Muted));
            ComboBox from = D(32, 192, 236, Remap.Sources), to = D(282, 192, 200, Remap.Targets);
            from.SelectedIndex = 0; to.SelectedIndex = 0;
            p.Controls.Add(from); p.Controls.Add(to);
            Label msg = L("Example: side button to Right click puts feint under your thumb.", 32, 230, 616, 26, Ui.Small, Ui.Muted);
            p.Controls.Add(msg);
            var add = new Btn("Add", true) { Bounds = Ui.R(496, 189, 104, 32) };
            add.Click += (o, e) =>
            {
                string f = (string)from.SelectedItem, t = (string)to.SelectedItem;
                if (f == t) { msg.Text = "Choose two different buttons."; return; }
                cfg.KeyMaps.RemoveAll(m => m.From == f);
                cfg.KeyMaps.Add(new KeyMap { From = f, To = t });
                on.Checked = true; msg.Text = "Added."; SaveKeys(); FillKeys();
            };
            p.Controls.Add(add);
            keyList = new Panel { Bounds = Ui.R(32, 272, 616, 290), AutoScroll = true, BackColor = Ui.Bg };
            p.Controls.Add(keyList);
            FillKeys();
        }

        void SaveKeys() { cfg.Save(); StartKeys(); }

        void StartKeys()
        {
            Remap.Macros.Set(cfg.Macros);
            Remap.Set(cfg.KeyMaps, cfg.KeysOn);
        }

        // ---------- Macros ----------
        void BuildMacros(Panel p)
        {
            p.Controls.Add(L("Macros", 32, 28, 110, 36, Ui.Head, Ui.Text));
            setBox = D(148, 34, 168, new string[0]); setBox.AccessibleName = "Macro set";
            newSet = new Btn("New", false) { Bounds = Ui.R(324, 32, 54, 30) };
            var nameSet = new Btn("Rename", false) { Bounds = Ui.R(384, 32, 76, 30) };
            delSet = new Btn("Delete", false) { Bounds = Ui.R(466, 32, 68, 30) };
            ComboBox setKey = D(546, 38, 102, new[] { "Swap: none" }.Concat(Hotkeys.Select(k => "Swap: " + k)).ToArray()); setKey.AccessibleName = "Next set key";
            setKey.SelectedIndex = Array.IndexOf(Hotkeys, cfg.SetKey) + 1;
            setBox.SelectedIndexChanged += (o, e) => { if (!fillingSets && setBox.SelectedIndex >= 0) UseSet(setBox.SelectedIndex); };
            newSet.Click += (o, e) =>
            {
                if (cfg.MacroSets.Count >= MacroSet.Max) return;
                int no = cfg.MacroSets.Count + 1; string n = Ask.For(this, "Name of the new set", "Set " + no, 24); if (n == null) return;
                cfg.MacroSets.Add(new MacroSet { Name = MacroSet.CleanName(n, no), Macros = new List<Macro>() }); UseSet(cfg.MacroSets.Count - 1);
            };
            nameSet.Click += (o, e) =>
            {
                MacroSet q = cfg.MacroSets[cfg.ActiveSet]; string n = Ask.For(this, "Rename this set", q.Name, 24); if (n == null) return;
                q.Name = MacroSet.CleanName(n, cfg.ActiveSet + 1); cfg.Save(); FillSets();
            };
            delSet.Click += (o, e) =>
            {
                MacroSet q = cfg.MacroSets[cfg.ActiveSet]; if (cfg.MacroSets.Count < 2) return;
                if (q.Macros.Count > 0 && MessageBox.Show(this, "Delete \"" + q.Name + "\" and its " + q.Macros.Count + (q.Macros.Count == 1 ? " macro?" : " macros?"), "Tidewake", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                cfg.MacroSets.RemoveAt(cfg.ActiveSet); UseSet(Math.Min(cfg.ActiveSet, cfg.MacroSets.Count - 1));
            };
            p.Controls.AddRange(new Control[] { setBox, newSet, nameSet, delSet, setKey });
            p.Controls.Add(L("Start from", 32, 78, 90, 26, Ui.Body, Ui.Muted));
            p.Controls.Add(L("When I press", 32, 154, 190, 22, Ui.Small, Ui.Muted));
            p.Controls.Add(L("Wait between", 230, 154, 110, 22, Ui.Small, Ui.Muted));
            p.Controls.Add(L("Then send, in this order. The box below each button is the wait after it.", 32, 210, 616, 22, Ui.Small, Ui.Muted));
            int[] pauses = { 0, 10, 20, 30, 50, 75, 100, 150, 200, 250, 300, 400, 500, 750, 1000 };
            ComboBox trigger = D(32, 174, 190, Remap.Sources);
            ComboBox pause = D(230, 174, 106, pauses.Select(v => v == 0 ? "Same time" : v + " ms").ToArray());
            var steps = new ComboBox[MacroRunner.MaxSteps]; var waits = new ComboBox[MacroRunner.MaxSteps];
            Action shade2 = () =>
            {
                for (int i = 0; i < steps.Length; i++)
                    waits[i].Visible = pause.SelectedIndex > 0 && steps[i].SelectedIndex > 0 && steps.Skip(i + 1).Any(c => c.SelectedIndex > 0);
            };
            for (int i = 0; i < steps.Length; i++)
            {
                int cx = 32 + i % 5 * 124, cy = 232 + i / 5 * 64;
                steps[i] = D(cx, cy, 116, new[] { "-" }.Concat(Remap.Targets).ToArray()); steps[i].SelectedIndex = 0; steps[i].AccessibleName = "Button " + (i + 1);
                waits[i] = D(cx, cy + 28, 116, pauses.Skip(1).Select(v => v + " ms").ToArray()); waits[i].SelectedIndex = 1; waits[i].AccessibleName = "Wait after button " + (i + 1);
                p.Controls.Add(steps[i]); p.Controls.Add(waits[i]);
            }
            pause.SelectedIndexChanged += (o, e) => { if (pause.SelectedIndex > 0) foreach (ComboBox w in waits) w.SelectedIndex = pause.SelectedIndex - 1; shade2(); };
            foreach (ComboBox c in steps) c.SelectedIndexChanged += (o, e) => shade2();
            CheckBox only = K("Only if I clicked M1 in the last", 32, 366); only.Width = Ui.S(236);
            int[] windows = { 150, 200, 250, 300, 400, 500, 700 };
            ComboBox window = D(272, 364, 100, windows.Select(v => v + " ms").ToArray()); window.SelectedIndex = 3;
            p.Controls.Add(window); p.Controls.Add(L("Otherwise the key works normally.", 384, 368, 264, 24, Ui.Small, Ui.Muted));
            Label note = L("One press runs it once. It also runs while you type in chat.", 32, 396, 616, 24, Ui.Small, Ui.Muted);
            Action<string, int, string[]> fill = (t, ms, keys) =>
            {
                trigger.SelectedItem = t; pause.SelectedIndex = Array.IndexOf(pauses, ms); only.Checked = keys.Length == 2 && keys[0] == "Right click"; window.SelectedIndex = 3;
                for (int i = 0; i < steps.Length; i++) steps[i].SelectedItem = i < keys.Length ? keys[i] : "-";
            };
            int bx = 122;
            Action<int[]> own = w => { for (int k = 0; k < w.Length; k++) waits[k].SelectedIndex = Array.IndexOf(pauses, w[k]) - 1; };
            Func<string[], string> freeKey = first => first.FirstOrDefault(k => !cfg.Macros.Any(q => q.Trigger == k)) ?? first[0];
            Action lastMove = null;
            foreach (var preset in new[] {
                Tuple.Create("Feint parry", 86, 20, new[] { "Right click", "F" }),
                Tuple.Create("Dodge cancel", 98, 50, new[] { "Q", "Right click", "Left click" }),
                Tuple.Create("Roll parry", 78, 0, new[] { "Q", "F" }),
                Tuple.Create("Golden Tongue", 112, 100, new[] { "Chat key", "E", "Enter" }),
                Tuple.Create("Leave game", 94, 150, new[] { "Esc", "L", "Enter" }) })
            {
                var pr = preset;
                var b = new Btn(pr.Item1, false) { Bounds = Ui.R(bx, 73, pr.Item2, 32) }; bx += pr.Item2 + 8;
                b.Click += (o, e) =>
                {
                    lastMove = null;
                    string t = pr.Item1 == "Feint parry" ? "F" : pr.Item1 == "Leave game" ? freeKey(new[] { "Delete", "Page Down", "Page Up" }) : freeKey(new[] { Remap.Sources[0], Remap.Sources[1], "Middle click", "Z", "T", "Y", "U" });
                    fill(t, pr.Item3, pr.Item4);
                    note.Text = pr.Item1 == "Golden Tongue" ? "Writes one letter in chat. Others can see it. Choose your key, then press Add." :
                        pr.Item1 == "Leave game" ? "Leaves straight away, also in a fight. Choose your key, then press Add." : "Choose your key, then press Add.";
                };
                p.Controls.Add(b);
            }
            p.Controls.Add(L("Silentheart", 32, 116, 90, 26, Ui.Body, Ui.Muted));
            string[] numbers = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" };
            p.Controls.Add(L("Swap (X)", 344, 154, 90, 22, Ui.Small, Ui.Muted)); p.Controls.Add(L("Flow State", 446, 154, 90, 22, Ui.Small, Ui.Muted));
            string[] swaps = { "Before", "After", "Both" };
            ComboBox swap = D(344, 174, 94, new[] { "No" }.Concat(swaps).ToArray()), flow = D(446, 174, 86, new[] { "No" }.Concat(numbers.Select(v => "Key " + v)).ToArray());
            swap.AccessibleName = "Swap weapons with Silentheart moves"; swap.SelectedIndex = Array.IndexOf(swaps, cfg.SwapMode) + 1;
            flow.AccessibleName = "Flow State toolbar key"; flow.SelectedIndex = Array.IndexOf(numbers, cfg.FlowKey) + 1;
            Action moved = () => { cfg.Save(); if (lastMove != null) lastMove(); else note.Text = "Used the next time you pick a Silentheart move."; };
            swap.SelectedIndexChanged += (o, e) => { cfg.SwapMode = swap.SelectedIndex > 0 ? swaps[swap.SelectedIndex - 1] : null; moved(); };
            flow.SelectedIndexChanged += (o, e) => { cfg.FlowKey = flow.SelectedIndex > 0 ? numbers[flow.SelectedIndex - 1] : null; moved(); };
            p.Controls.Add(swap); p.Controls.Add(flow);
            bx = 122;
            foreach (var move in new[] {
                Tuple.Create("Mayhem", 80, 30, new[] { "Q", "Left click" }, 500),
                Tuple.Create("Rising Star", 98, 50, new[] { "Left Ctrl", "Right click" }, 500),
                Tuple.Create("Relentless Hunt", 128, 200, new[] { "Space", "Left click", "Left click" }, 750),
                Tuple.Create("Ankle Cutter", 104, 100, new[] { "Left Ctrl", "Left click" }, 750) })
            {
                var mv = move;
                var b = new Btn(mv.Item1, false) { Bounds = Ui.R(bx, 111, mv.Item2, 32) }; bx += mv.Item2 + 6;
                Action use = () =>
                {
                    List<int> w; List<string> k = SilentMove(mv.Item4, mv.Item3, mv.Item5, cfg.SwapMode, cfg.FlowKey, cfg.SilentTwice, out w);
                    fill(freeKey(new[] { Remap.Sources[0], Remap.Sources[1], "Middle click", "Z", "T", "Y", "U" }), mv.Item3, k.ToArray()); own(w.ToArray());
                    note.Text = mv.Item1 == "Ankle Cutter" ? "Keep sprinting while you use it. Choose your key, then press Add." :
                        cfg.SilentTwice ? "Swap, " + mv.Item1 + ", swap, " + mv.Item1 + ". Choose your key, then press Add." : "Choose your key, then press Add.";
                };
                b.Click += (o, e) => { lastMove = use; use(); };
                p.Controls.Add(b);
            }
            var twice = new Btn(cfg.SilentTwice ? "2x: on" : "2x: off", false) { Bounds = Ui.R(bx, 111, 92, 32), Active = cfg.SilentTwice, AccessibleName = "Do Silentheart moves twice with a swap" };
            twice.Click += (o, e) => { cfg.SilentTwice = !cfg.SilentTwice; twice.Active = cfg.SilentTwice; twice.Text = cfg.SilentTwice ? "2x: on" : "2x: off"; moved(); };
            p.Controls.Add(twice);
            fill(Remap.Sources[0], 20, new string[0]);
            setKey.SelectedIndexChanged += (o, e) =>
            {
                string k = setKey.SelectedIndex > 0 ? Hotkeys[setKey.SelectedIndex - 1] : null;
                if (k == cfg.SetKey) return;
                if (cfg.KeyTaken(k, cfg.SetKey)) { note.Text = "Tidewake already uses that key. Choose another one."; setKey.SelectedIndex = Array.IndexOf(Hotkeys, cfg.SetKey) + 1; return; }
                cfg.SetKey = k; cfg.Save(); BindKeys(); note.Text = k == null ? "No key switches sets now." : k + " switches to the next macro set, also in game.";
            };
            var add = new Btn("Add", true) { Bounds = Ui.R(544, 171, 98, 32) };
            add.Click += (o, e) =>
            {
                var m = new Macro { Trigger = (string)trigger.SelectedItem, Pause = pauses[pause.SelectedIndex], OnlyAfterAttack = only.Checked, AttackWindow = windows[window.SelectedIndex], Enabled = true,
                    Steps = steps.Select(c => (string)c.SelectedItem).Where(v => v != "-").ToList() };
                if (m.Pause > 0) m.Waits = Enumerable.Range(0, steps.Length).Where(k => steps[k].SelectedIndex > 0).Select(k => pauses[waits[k].SelectedIndex + 1]).ToList();
                if (m.Steps.Count == 0) { note.Text = "Choose at least one button to send."; return; }
                if (!m.Valid()) { note.Text = "The same button can't be sent twice at the same time. Choose a wait."; return; }
                bool replaced = cfg.Macros.RemoveAll(q => q.Trigger == m.Trigger) > 0;
                cfg.Macros.Add(m); SaveKeys(); FillMacros();
                note.Text = replaced ? "Replaced the macro on that key." : "Added. To change it, add the same key again.";
            };
            macroList = new Panel { Bounds = Ui.R(32, 424, 616, 152), AutoScroll = true, BackColor = Ui.Bg };
            p.Controls.AddRange(new Control[] { trigger, pause, only, note, add, macroList });
            FillMacros(); FillSets();
        }

        // ---------- Auto join ----------
        void BuildJoin(Panel p)
        {
            p.Controls.Add(L("Auto join", 32, 28, 600, 36, Ui.Head, Ui.Text));
            p.Controls.Add(L("Keeps trying to join a full server for you.", 32, 72, 616, 26, Ui.Body, Ui.Muted));
            p.Controls.Add(L("Start and stop key", 32, 120, 220, 26, Ui.Body, Ui.Text));
            p.Controls.Add(L("Retry after", 32, 160, 220, 26, Ui.Body, Ui.Text));
            ComboBox key = D(262, 116, 130, Hotkeys), every = D(262, 156, 130, new[] { "1 second", "2 seconds", "3 seconds" });
            key.SelectedItem = cfg.JoinKey; every.SelectedIndex = Math.Max(0, Math.Min(2, cfg.JoinEveryMs / 1000 - 1));
            Label msg = L("Put your mouse on a server and press the key. If it's full, Tidewake presses Ok and tries the same spot again. It stops when you join, move the mouse, leave Roblox, or after 10 minutes.", 32, 204, 616, 70, Ui.Body, Ui.Muted);
            key.SelectedIndexChanged += (o, e) =>
            {
                string k = (string)key.SelectedItem;
                if (k == cfg.JoinKey) return;
                if (cfg.KeyTaken(k, cfg.JoinKey)) { msg.Text = "Tidewake already uses that key. Choose another one."; key.SelectedItem = cfg.JoinKey; return; }
                cfg.JoinKey = k; cfg.Save(); msg.Text = "Saved."; BindKeys();
            };
            every.SelectedIndexChanged += (o, e) => { cfg.JoinEveryMs = (every.SelectedIndex + 1) * 1000; cfg.Save(); };
            p.Controls.AddRange(new Control[] { key, every, msg });
            joinTimer.Tick += (o, e) => JoinTick();
        }

        // Adds the weapon swap, Flow State and a second round to a Silentheart move, each with its own wait.
        // "after" is how long the attack needs before the next swap. 2x always swaps before each round.
        public static List<string> SilentMove(string[] move, int wait, int after, string swap, string flow, bool twice, out List<int> waits)
        {
            var k = new List<string>(); waits = new List<int>();
            if (twice || swap == "Before" || swap == "Both") { k.Add("X"); waits.Add(150); }
            if (flow != null) { k.Add(flow); waits.Add(75); }
            for (int round = 0; round < (twice ? 2 : 1); round++)
            {
                if (round > 0) { waits.Add(after); k.Add("X"); waits.Add(150); }
                for (int i = 0; i < move.Length; i++) { k.Add(move[i]); if (i < move.Length - 1) waits.Add(wait); }
            }
            if (swap == "After" || swap == "Both") { waits.Add(after); k.Add("X"); }
            return k;
        }

        void FillSets()
        {
            fillingSets = true;
            setBox.Items.Clear();
            for (int i = 0; i < cfg.MacroSets.Count; i++) setBox.Items.Add((i + 1) + ". " + cfg.MacroSets[i].Name);
            setBox.SelectedIndex = cfg.ActiveSet;
            newSet.Enabled = cfg.MacroSets.Count < MacroSet.Max; delSet.Enabled = cfg.MacroSets.Count > 1;
            fillingSets = false;
        }

        void UseSet(int index) { cfg.ChooseSet(index); SaveKeys(); FillMacros(); FillSets(); }

        void NextSet()
        {
            if (cfg.MacroSets.Count > 1) UseSet((cfg.ActiveSet + 1) % cfg.MacroSets.Count);
            Rectangle? g = GameWindow.Area(); if (g.HasValue) hint.Say("Macros: " + cfg.MacroSets[cfg.ActiveSet].Name, g.Value);
        }

        void FillMacros()
        {
            macroList.Controls.Clear();
            if (cfg.Macros.Count == 0) macroList.Controls.Add(L("No macros yet. Pick one above or build your own.", 0, 6, 580, 26, Ui.Body, Ui.Muted));
            int y = 0;
            foreach (Macro m in cfg.Macros)
            {
                Macro mac = m;
                CheckBox k = K(m.Text(), 0, y + 3); k.Width = Ui.S(490); k.Checked = m.Enabled; k.AutoEllipsis = true;
                k.CheckedChanged += (o, e) => { mac.Enabled = k.Checked; SaveKeys(); };
                var rm = new Btn("Remove", false) { Bounds = Ui.R(498, y, 90, 30) };
                rm.Click += (o, e) => { cfg.Macros.Remove(mac); SaveKeys(); FillMacros(); };
                macroList.Controls.Add(k); macroList.Controls.Add(rm);
                y += 34;
            }
        }

        void ToggleJoin()
        {
            if (join != null) { StopJoin("Stopped trying to join."); return; }
            Rectangle? g = GameWindow.Area();
            if (!g.HasValue || GameWindow.InFront() != Front.Game || !g.Value.Contains(MousePosition)) return;
            join = new JoinRetry(RobloxExit.Connections(), MousePosition.X, MousePosition.Y, DateTime.Now, cfg.JoinEveryMs);
            nextLook = DateTime.Now; joinBusy = false;
            hint.Say("Trying to join. Move the mouse or press " + cfg.JoinKey + " to stop.", g.Value);
            joinTimer.Start();
        }

        void JoinTick()
        {
            if (join == null) { joinTimer.Stop(); return; }
            if (joinBusy) return;
            JoinStop why = join.Check(DateTime.Now, RobloxExit.Connections(), MousePosition.X, MousePosition.Y, GameWindow.InFront() == Front.Game);
            if (why != JoinStop.None)
            {
                StopJoin(why == JoinStop.Joined ? "Joining. Stopped clicking." : why == JoinStop.Stuck ? "The Roblox message didn't close, so Tidewake stopped." : why == JoinStop.TimeUp ? "Couldn't get in. Press " + cfg.JoinKey + " to try again." : "Stopped trying to join.");
                return;
            }
            if (DateTime.Now < nextLook) return;
            nextLook = DateTime.Now.AddMilliseconds(200);
            Rectangle? g = GameWindow.Area(); if (!g.HasValue) return;
            Point? ok;
            try { ok = FindOk(g.Value); }
            catch (Exception) { StopJoin("Windows didn't let Tidewake look for the message. Stopped."); return; }
            JoinStep step = join.Next(DateTime.Now, ok.HasValue);
            if (step == JoinStep.Wait) return;
            JoinRetry j = join; joinBusy = true;
            Task.Run(() =>
            {
                try { if (step == JoinStep.ClickOk) Remap.ClickAt(ok.Value.X, ok.Value.Y, j.X, j.Y); else Remap.Click(); }
                finally { joinBusy = false; }
            });
        }

        // Looks at the middle of the game for Roblox's message box and returns the middle of its Ok button.
        static Point? FindOk(Rectangle g)
        {
            int w = Math.Min(g.Width, Ui.S(1000)), top = g.Y + g.Height * 2 / 5, h = g.Bottom - top - g.Height / 10;
            var area = new Rectangle(g.X + (g.Width - w) / 2, top, w, h);
            using (var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics c = Graphics.FromImage(b)) c.CopyFromScreen(area.Location, Point.Empty, area.Size);
                var d = b.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
                var px = new int[w * h];
                try { Marshal.Copy(d.Scan0, px, 0, px.Length); } finally { b.UnlockBits(d); }
                Tuple<int, int> hit = FullBox.Find(px, w, h, w / 2);
                return hit == null ? (Point?)null : new Point(area.X + hit.Item1, area.Y + hit.Item2);
            }
        }

        void StopJoin(string text)
        {
            join = null; joinTimer.Stop();
            Rectangle? g = GameWindow.Area(); if (g.HasValue) hint.Say(text, g.Value);
        }

        void FillKeys()
        {
            keyList.Controls.Clear();
            int y = 0;
            foreach (KeyMap m in cfg.KeyMaps)
            {
                KeyMap map = m;
                keyList.Controls.Add(L(m.From, 0, y + 6, 240, 26, Ui.Body, Ui.Text));
                keyList.Controls.Add(L(m.To, 250, y + 6, 200, 26, Ui.Body, Ui.Text));
                var rm = new Btn("Remove", false) { Bounds = Ui.R(472, y, 96, 30) };
                rm.Click += (o, e) => { cfg.KeyMaps.Remove(map); SaveKeys(); FillKeys(); };
                keyList.Controls.Add(rm);
                y += 38;
            }
        }

        static ComboBox D(int x, int y, int w, string[] items)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Ui.Field, ForeColor = Ui.Text, Bounds = Ui.R(x, y, w, 28), Font = Ui.Body };
            c.Items.AddRange(items);
            return c;
        }

        // ---------- More apps ----------
        void BuildApps(Panel p)
        {
            p.Controls.Add(L("More of my apps", 32, 28, 500, 36, Ui.Head, Ui.Text));
            var card = new Panel { Bounds = Ui.R(32, 88, 616, 130), BackColor = Ui.Panel };
            card.Controls.Add(L("Rewind", 20, 18, 300, 28, Ui.Big, Ui.Text));
            card.Controls.Add(L("A lightweight clipping software, perfect for Deep. Press a key to save the last few minutes of your game.", 20, 52, 400, 60, Ui.Body, Ui.Muted));
            var get = new Btn("Get Rewind", true) { Bounds = Ui.R(460, 45, 136, 40) };
            get.Click += (o, e) => { try { Process.Start(new ProcessStartInfo("https://github.com/Aybarsatak/Aybarsataks-Rewind/releases/latest") { UseShellExecute = true }); } catch (Exception) { } };
            card.Controls.Add(get); p.Controls.Add(card);
            var back = new Btn("Back to settings", false) { Bounds = Ui.R(32, 238, 150, 34) };
            back.Click += (o, e) => Go("Settings");
            p.Controls.Add(back);
        }

        // ---------- Settings ----------
        void BuildSettings(Panel p)
        {
            p.Controls.Add(L("Settings", 32, 28, 300, 36, Ui.Head, Ui.Text));
            var more = new Btn("More of my apps", false) { Bounds = Ui.R(498, 40, 150, 34) };
            more.Click += (o, e) => Go("Apps");
            p.Controls.Add(more);
            p.Controls.Add(L("Full menu key", 32, 88, 220, 26, Ui.Body, Ui.Text));
            p.Controls.Add(L("Side panel key", 32, 128, 220, 26, Ui.Body, Ui.Text));
            p.Controls.Add(L("Side panel see-through", 32, 168, 220, 26, Ui.Body, Ui.Text));
            ComboBox menu = D(262, 84, 130, Hotkeys), wiki = D(262, 124, 130, Hotkeys), op = D(262, 164, 130, new[] { "Off", "10%", "20%", "30%", "40%" });
            menu.SelectedItem = cfg.MenuHotkey; wiki.SelectedItem = cfg.Hotkey;
            int[] ops = { 100, 90, 80, 70, 60 };
            op.SelectedIndex = Math.Max(0, Array.IndexOf(ops, cfg.OverlayOpacity));
            hotkeyMsg = L("Each key opens its window over the game. Press it again to go back.", 32, 246, 616, 24, Ui.Small, Ui.Muted);
            EventHandler changed = (o, e) =>
            {
                string a = (string)menu.SelectedItem, b = (string)wiki.SelectedItem;
                if (a == b || a == cfg.JoinKey || b == cfg.JoinKey || a == cfg.SetKey || b == cfg.SetKey || a == cfg.InsanityKey || b == cfg.InsanityKey)
                {
                    hotkeyMsg.Text = "That key is already used by Tidewake. Choose another one.";
                    menu.SelectedItem = cfg.MenuHotkey; wiki.SelectedItem = cfg.Hotkey; return;
                }
                if (a == cfg.MenuHotkey && b == cfg.Hotkey) return;
                cfg.MenuHotkey = a; cfg.Hotkey = b; cfg.Save();
                hotkeyMsg.Text = "Saved."; BindKeys();
            };
            menu.SelectedIndexChanged += changed; wiki.SelectedIndexChanged += changed;
            op.SelectedIndexChanged += (o, e) => { cfg.OverlayOpacity = ops[op.SelectedIndex]; cfg.Save(); if (overlay.Visible) overlay.Opacity = cfg.OverlayOpacity / 100.0; };
            p.Controls.AddRange(new Control[] { menu, wiki, op, hotkeyMsg });
            p.Controls.Add(L("Theme", 32, 208, 220, 26, Ui.Body, Ui.Text));
            ComboBox theme = D(262, 204, 130, Palette.Names);
            theme.SelectedItem = cfg.Theme; if (theme.SelectedIndex < 0) theme.SelectedIndex = 0;
            theme.SelectedIndexChanged += (o, e) => { cfg.Theme = (string)theme.SelectedItem; cfg.Accent = null; Retheme(); };
            var own = new Btn("Accent colour...", false) { Bounds = Ui.R(404, 202, 140, 32) };
            own.Click += (o, e) =>
            {
                using (var d = new ColorDialog { Color = Ui.Accent, FullOpen = true })
                    if (d.ShowDialog(this) == DialogResult.OK) { cfg.Accent = Palette.Hex(d.Color); Retheme(); }
            };
            p.Controls.Add(theme); p.Controls.Add(own);
            CheckBox back = K("Don't let Roblox run in the background", 32, 276); back.Checked = cfg.NoBackground;
            back.CheckedChanged += (o, e) => { cfg.NoBackground = back.Checked; cfg.Save(); };
            p.Controls.Add(back);
            CheckBox stop = K("Close Roblox when I leave Deepwoken", 32, 304); stop.Checked = cfg.CloseOnLeave;
            stop.CheckedChanged += (o, e) => { cfg.CloseOnLeave = stop.Checked; leave.Reset(); cfg.Save(); };
            p.Controls.Add(stop);
            p.Controls.Add(L("Updates", 32, 396, 300, 26, Ui.Big, Ui.Text));
            CheckBox auto = K("Update automatically when Tidewake opens", 32, 428); auto.Checked = cfg.AutoUpdate;
            auto.CheckedChanged += (o, e) => { cfg.AutoUpdate = auto.Checked; cfg.Save(); };
            updateBtn = new Btn("Check now", false) { Bounds = Ui.R(32, 462, 130, 34) };
            updateBtn.Click += (o, e) => { if (found != null) InstallUpdate(); else CheckUpdate(false); };
            updateNote = L("This is version " + Updater.Current.ToString(2) + ".", 176, 462, 472, 40, Ui.Small, Ui.Muted);
            p.Controls.Add(L("GitHub token", 32, 518, 120, 26, Ui.Body, Ui.Text));
            TextBox token = T(176, 514, 230); token.UseSystemPasswordChar = true; token.AccessibleName = "GitHub token";
            var saveToken = new Btn("Save", false) { Bounds = Ui.R(416, 513, 80, 30) };
            saveToken.Click += (o, e) =>
            {
                try { cfg.UpdateToken = Updater.Lock(token.Text.Trim()); cfg.Save(); updateNote.Text = cfg.UpdateToken == null ? "Token removed." : "Token saved."; token.Text = ""; }
                catch (Exception ex) { updateNote.Text = "Token not saved: " + ex.Message; }
            };
            p.Controls.Add(L("Only needed if the GitHub repository is private.", 32, 550, 616, 24, Ui.Small, Ui.Muted));
            p.Controls.AddRange(new Control[] { auto, updateBtn, updateNote, token, saveToken });
            p.Controls.Add(L("Works for games started with Launch Deepwoken. Closing takes about 20 seconds, so changing servers doesn't trigger it.", 32, 334, 616, 50, Ui.Small, Ui.Muted));
        }

        // ---------- Updates ----------
        async void CheckUpdate(bool quiet)
        {
            if (updating) return;
            updating = true; updateBtn.Enabled = false; if (!quiet) updateNote.Text = "Checking GitHub...";
            string token = Updater.Unlock(cfg.UpdateToken), note; bool install = false;
            try
            {
                Release r = await Task.Run(() => Updater.Latest(token));
                if (r != null && r.Version > Updater.Current)
                {
                    found = r; updateBtn.Text = "Install"; note = "Version " + r.Version.ToString(2) + " is available.";
                    install = quiet && cfg.AutoUpdate && !launching && !closing && !RobloxOpen();
                    sideNote.Text = "Version " + r.Version.ToString(2) + " is ready to install"; sideNote.ForeColor = Ui.Accent;
                }
                else { if (r != null) sideNote.Text = "Version " + Updater.Current.ToString(2) + "\nUp to date"; note = r == null ? "The latest release has no usable Tidewake.zip." : "You have the latest version, " + Updater.Current.ToString(2) + "."; }
            }
            catch (WebException ex)
            {
                var a = ex.Response as HttpWebResponse; int code = a == null ? 0 : (int)a.StatusCode;
                note = code == 404 ? "No release found. If the repository is private, save a token below." : code == 401 ? "GitHub didn't accept the token. It may have expired." :
                    code == 403 || code == 429 ? "GitHub is limiting requests. Try again later." : "Couldn't reach GitHub. Check your connection.";
            }
            catch (Exception ex) { note = "Update check failed: " + ex.Message; }
            if (IsDisposed) return;
            updateNote.Text = note; updateBtn.Enabled = true; updating = false;
            if (install) InstallUpdate();
        }

        async void InstallUpdate()
        {
            if (updating) return;
            if (launching || closing || RobloxOpen()) { updateNote.Text = "Close Roblox first, then press Install."; return; }
            updating = true; updateBtn.Enabled = false; launch.Enabled = false; updateNote.Text = "Downloading version " + found.Version.ToString(2) + "...";
            Release r = found; string token = Updater.Unlock(cfg.UpdateToken), app = AppDomain.CurrentDomain.BaseDirectory;
            string work = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TidewakeUpdate");
            try
            {
                await Task.Run(() => { Updater.Swap(Updater.Prepare(r, token, work, Updater.Current), app); try { System.IO.Directory.Delete(work, true); } catch (Exception) { } });
                Process.Start(new ProcessStartInfo(System.IO.Path.Combine(app, "Tidewake.exe"), "--updated") { UseShellExecute = false, WorkingDirectory = app });
                Close();
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                updateNote.Text = "Not updated: " + ex.Message; updateBtn.Enabled = launch.Enabled = true; updating = false;
            }
        }

        public void Retheme() { cfg.Save(); Ui.Use(Palette.Get(cfg.Theme, cfg.Accent), this, overlay, hint); }

        // ---------- In-game windows ----------
        // Over the game, this window sits in the middle of Roblox with the game dimmed behind it.
        public void ToggleMenu()
        {
            leave.Reset(); hint.Hide();
            if (inGame) { CloseMenu(true); return; }
            Rectangle? game = GameWindow.Area();
            if (!game.HasValue) { ShowDesktop(); return; }
            overlay.Close(false);
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            inGame = true; desktop = Location;
            PlaceOver(game.Value);
            shade.Show();
            TopMost = true; Show(); BringToFront(); Activate();
        }

        void PlaceOver(Rectangle g)
        {
            if (shade.Bounds != g) shade.Bounds = g;
            var p = new Point(g.X + (g.Width - Width) / 2, g.Y + Math.Max(0, (g.Height - Height) / 2));
            if (Location != p) Location = p;
        }

        void CloseMenu(bool backToGame)
        {
            if (!inGame) return;
            inGame = false;
            menuView.SaveNotes(); shade.Hide(); Hide(); TopMost = false; Location = desktop;
            if (backToGame) GameWindow.Focus();
        }

        void ShowDesktop() { Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); }

        void FollowGame()
        {
            if (cfg.InsanityMode) { try { UpdateTint(); } catch (Exception) { } }
            if (!inGame && !overlay.Visible) return;
            Front front = GameWindow.InFront(); Rectangle? game = GameWindow.Area();
            overlay.Follow(front, game);
            if (!inGame) return;
            if (front == Front.Other || !game.HasValue) CloseMenu(false);
            else if (shade.Bounds != game.Value) PlaceOver(game.Value);
        }

        void MakeTray()
        {
            try
            {
                var menu = new ContextMenuStrip();
                menu.Items.Add("Open Tidewake", null, (o, e) => ShowDesktop());
                menu.Items.Add("Quit", null, (o, e) => Close());
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                Icon = icon;
                tray = new NotifyIcon { Icon = icon, Text = "Tidewake", ContextMenuStrip = menu, Visible = true };
                tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) ShowDesktop(); };
            }
            catch (Exception) { }
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams c = base.CreateParams; c.Style |= 0x20000; c.ClassStyle |= 0x20000; return c; }   // taskbar minimize, shadow
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); BindKeys(); }

        void BindKeys()
        {
            try
            {
                string busy = "";
                UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); UnregisterHotKey(Handle, 3); UnregisterHotKey(Handle, 4); UnregisterHotKey(Handle, 5);
                if (!RegisterHotKey(Handle, 1, 0x4000, (uint)(Keys)Enum.Parse(typeof(Keys), cfg.Hotkey))) busy += cfg.Hotkey + " ";
                if (!RegisterHotKey(Handle, 2, 0x4000, (uint)(Keys)Enum.Parse(typeof(Keys), cfg.MenuHotkey))) busy += cfg.MenuHotkey + " ";
                if (!RegisterHotKey(Handle, 3, 0x4000, (uint)(Keys)Enum.Parse(typeof(Keys), cfg.JoinKey))) busy += cfg.JoinKey + " ";
                if (cfg.SetKey != null && !RegisterHotKey(Handle, 4, 0x4000, (uint)(Keys)Enum.Parse(typeof(Keys), cfg.SetKey))) busy += cfg.SetKey + " ";
                if (cfg.InsanityKey != null && !RegisterHotKey(Handle, 5, 0x4000, (uint)(Keys)Enum.Parse(typeof(Keys), cfg.InsanityKey))) busy += cfg.InsanityKey;
                if (busy != "") MessageBox.Show("Another program is using: " + busy.Trim() + ". Choose a different key in Settings, Macros or Auto join.", "Tidewake");
            }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }
        }

        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == 0x0011 || m.Msg == 0x0016) && tint != null) try { tint.Restore(); } catch (Exception) { }     // Windows is shutting down
            if (m.Msg == 0x0312)
            {
                if (m.WParam.ToInt32() == 1 && overlay != null) { CloseMenu(false); overlay.Toggle(); }
                if (m.WParam.ToInt32() == 3) ToggleJoin();
                if (m.WParam.ToInt32() == 4 && macroList != null) NextSet();
                if (m.WParam.ToInt32() == 5 && insanity != null) ToggleInsanity();
                if (m.WParam.ToInt32() == 2 && menuView != null) ToggleMenu();
            }
            if (showMessage != 0 && m.Msg == (int)showMessage) ShowDesktop();
            base.WndProc(ref m);
        }

        [STAThread]
        static void Main(string[] args)
        {
            try { SetProcessDPIAware(); showMessage = RegisterWindowMessage("TidewakeShow"); } catch (Exception) { }
            bool first;
            using (var one = new System.Threading.Mutex(true, "TidewakeLauncher", out first))
            {
                // After an update the old Tidewake is still closing, so wait for it.
                if (!first && args.Contains("--updated")) { try { first = one.WaitOne(15000); } catch (System.Threading.AbandonedMutexException) { first = true; } }
                if (!first) { PostMessage((IntPtr)0xFFFF, showMessage, IntPtr.Zero, IntPtr.Zero); return; }   // show the open one
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Ui.Init();
                Application.Run(new MainForm());
            }
        }
    }
}
