// Everything drawn over the game: the side panel, the dimmed background and the hint.
// These are normal Windows windows placed on top of Roblox. Nothing is loaded into Roblox itself.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Tidewake
{
    // Kept apart so a missing WebView2 shows a message instead of stopping the app.
    class WebHost
    {
        WebView2 view;
        string pending;
        readonly bool wiki;
        const string Local = "https://tidewake.example/";
        public WebHost(bool wiki) { this.wiki = wiki; }
        public Action<string> Failed;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public Control Create()
        {
            view = new WebView2 { Dock = DockStyle.Fill };
            Init();
            return view;
        }

        async void Init()
        {
            try
            {
                string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tidewake", "WebView");
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, data, null);
                await view.EnsureCoreWebView2Async(env);
                CoreWebView2 core = view.CoreWebView2;
                core.NewWindowRequested += (s, e) => { e.Handled = true; if (wiki) External(e.Uri); else Go(e.Uri); };
                if (wiki)
                {
                    string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wiki");
                    core.SetVirtualHostNameToFolderMapping("tidewake.example", folder, CoreWebView2HostResourceAccessKind.Deny);
                    core.Settings.IsStatusBarEnabled = false;
                    core.NavigationStarting += (s, e) => { if (!e.Uri.StartsWith(Local)) { e.Cancel = true; External(e.Uri); } };
                    core.Navigate(Local + "reader.html?theme=" + Ui.Now.ForWeb());
                    Ui.Themed += () => { try { core.ExecuteScriptAsync("setTheme('" + Ui.Now.ForWeb() + "')"); } catch (Exception) { } };
                    return;
                }
                if (pending != null) Go(pending);
            }
            catch (Exception ex) { if (Failed != null) Failed(ex.Message); }
        }

        static void External(string url)
        {
            if (!MainForm.IsWebUrl(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        public void Go(string url)
        {
            if (!MainForm.IsWebUrl(url)) return;
            if (view.CoreWebView2 == null) pending = url; else view.CoreWebView2.Navigate(url);
        }
        public void Back() { if (view.CoreWebView2 != null && view.CanGoBack) view.GoBack(); }
    }

    enum Front { Unknown, Game, Tidewake, Other }

    // Finds the Roblox window and hands focus back to it. Only asks Windows where the window is.
    static class GameWindow
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Pt p);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        static readonly int me = Process.GetCurrentProcess().Id;

        public static IntPtr Find()
        {
            IntPtr found = IntPtr.Zero;
            foreach (Process p in Process.GetProcessesByName("RobloxPlayerBeta"))
                using (p) { try { if (found == IntPtr.Zero) found = p.MainWindowHandle; } catch (Exception) { } }
            return found;
        }

        public static Rectangle? Area()
        {
            IntPtr h = Find();
            if (h == IntPtr.Zero) return null;
            Rect r; var p = new Pt();
            if (IsIconic(h) || !GetClientRect(h, out r) || r.R < 200 || r.B < 150 || !ClientToScreen(h, ref p)) return null;
            return new Rectangle(p.X, p.Y, r.R, r.B);
        }

        public static Front InFront()
        {
            IntPtr w = GetForegroundWindow();
            if (w == IntPtr.Zero) return Front.Unknown;
            uint pid; GetWindowThreadProcessId(w, out pid);
            return pid == me ? Front.Tidewake : w == Find() ? Front.Game : Front.Other;
        }

        public static void Focus() { IntPtr h = Find(); if (h != IntPtr.Zero) SetForegroundWindow(h); }
    }

    // Darkens the game behind the full menu. Clicking it closes the menu.
    class Shade : Form
    {
        public Shade()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; BackColor = Color.Black; Opacity = 0.6;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
    }

    // A short hint at the top of the game that never takes focus or clicks.
    class Hint : Form
    {
        readonly Timer hide = new Timer { Interval = 6000 };
        public Hint()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; Opacity = 0.92;
            StartPosition = FormStartPosition.Manual; BackColor = Ui.Panel;
            hide.Tick += (o, e) => { hide.Stop(); Hide(); };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x20; return c; }   // no focus, no taskbar, click-through
        }
        public void Say(string text, Rectangle area, int seconds = 6)
        {
            hide.Interval = seconds * 1000;
            Controls.Clear();
            int w = TextRenderer.MeasureText(text, Ui.Body).Width + Ui.S(40);
            Controls.Add(new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = Ui.Body, ForeColor = Ui.Text });
            Bounds = new Rectangle(area.X + (area.Width - w) / 2, area.Y + Ui.S(64), w, Ui.S(40));
            Show(); hide.Stop(); hide.Start();
        }
    }

    class ModuleView : Panel
    {
        static event Action<ModuleView, string> NotesChanged;
        readonly Settings cfg;
        readonly Panel tabs, body, bar;
        readonly TextBox notes;
        readonly Action close;
        readonly Btn back;
        readonly Dictionary<WebModule, WebHost> hosts = new Dictionary<WebModule, WebHost>();
        readonly Dictionary<WebModule, Control> views = new Dictionary<WebModule, Control>();
        WebModule current;
        bool active, syncing;

        public ModuleView(Settings s, Action close)
        {
            this.close = close;
            cfg = s; Dock = DockStyle.Fill; BackColor = Ui.Bg; ForeColor = Ui.Text; Font = Ui.Body;
            body = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Bg };
            bar = new Panel { Dock = DockStyle.Top, Height = Ui.S(44), BackColor = Ui.Bg };
            tabs = new Panel { Dock = DockStyle.Top, Height = Ui.S(40), BackColor = Ui.Panel };
            back = new Btn("Back", false) { Bounds = Ui.R(8, 7, 64, 30) };
            back.Click += (o, e) => { if (current != null && hosts.ContainsKey(current)) hosts[current].Back(); };
            bar.Controls.Add(back);
            notes = new TextBox
            {
                Multiline = true, Dock = DockStyle.Fill, BackColor = Ui.Field, ForeColor = Ui.Text,
                BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical, Font = Ui.Body, Visible = false, AcceptsTab = true
            };
            if (File.Exists(Settings.NotesPath)) notes.Text = File.ReadAllText(Settings.NotesPath);
            body.Controls.Add(notes);
            Controls.Add(body); Controls.Add(bar); Controls.Add(tabs);
            notes.TextChanged += (o, e) => { if (!syncing && NotesChanged != null) NotesChanged(this, notes.Text); };
            NotesChanged += (from, text) => { if (from == this) return; syncing = true; notes.Text = text; syncing = false; };
            Rebuild();
        }

        // Pages load the first time the view is actually opened.
        public void Open() { active = true; Show(current); }

        public void SaveNotes()
        {
            try { Directory.CreateDirectory(Settings.Folder); File.WriteAllText(Settings.NotesPath, notes.Text); } catch (Exception) { }
        }

        public void Rebuild()
        {
            tabs.Controls.Clear();
            int x = 8;
            if (close != null)
            {
                var c = new Btn("Close", false) { Size = new Size(Ui.S(64), Ui.S(30)), Dock = DockStyle.Right };
                c.Click += (o, e) => close();
                tabs.Controls.Add(c);
            }
            var list = cfg.Modules.Where(m => m.Enabled).ToList();
            foreach (WebModule m in list)
            {
                WebModule mod = m;
                x = AddTab(m.Name, x, m, () => Show(mod));
            }
            if (cfg.NotesEnabled) AddTab("Notes", x, null, () => Show((WebModule)null));
            Show(list.Contains(current) ? current : list.FirstOrDefault());
        }

        int AddTab(string name, int x, WebModule tag, Action go)
        {
            int w = (int)(TextRenderer.MeasureText(name, Ui.Body).Width / Ui.Scale) + 24;
            var b = new Btn(name, false) { Bounds = Ui.R(x, 5, w, 30), Tag = tag };
            b.Click += (o, e) => go();
            tabs.Controls.Add(b);
            return x + w + 6;
        }

        WebHost Open(WebModule m)
        {
            WebHost h;
            if (hosts.TryGetValue(m, out h)) return h;
            h = new WebHost(m.IsWiki());
            h.Failed = msg => ShowError(m);
            Control c = h.Create();
            hosts[m] = h; views[m] = c;
            body.Controls.Add(c);
            h.Go(m.Url);
            return h;
        }

        void ShowError(WebModule m)
        {
            Control old;
            if (views.TryGetValue(m, out old)) old.Visible = false;
            var l = new Label
            {
                Dock = DockStyle.Fill, ForeColor = Ui.Text, Padding = new Padding(Ui.S(20)),
                Text = "This page can't be shown here. Install the free \"Microsoft Edge WebView2 Runtime\" from Microsoft, then restart Tidewake."
            };
            views[m] = l;
            body.Controls.Add(l);
            l.Visible = current == m;
        }

        void Show(WebModule m)
        {
            current = m;
            foreach (Control c in tabs.Controls) { ((Btn)c).Active = c.Tag == (object)m && c.Dock == DockStyle.None; c.Invalidate(); }
            bar.Visible = m != null && !m.IsWiki();
            if (m != null && active)
                try { Open(m); } catch (Exception) { ShowError(m); }
            foreach (var kv in views) kv.Value.Visible = kv.Key == m;
            notes.Visible = m == null && cfg.NotesEnabled;
        }
    }

    // The side panel: fills the right edge of the game window.
    class Overlay : Form
    {
        readonly Settings cfg;
        public readonly ModuleView View;
        bool overGame;

        public Overlay(Settings s)
        {
            cfg = s;
            Text = "Tidewake panel";
            FormBorderStyle = FormBorderStyle.None; TopMost = true; ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual; BackColor = Ui.Line; ForeColor = Ui.Text; Font = Ui.Body;
            Padding = new Padding(Ui.S(5), 0, 0, 0);       // drag this edge to change the width
            View = new ModuleView(s, () => Toggle());
            Controls.Add(View);
            FormClosing += (o, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Close(true); } };
        }

        public void Toggle()
        {
            if (Visible) { Close(true); return; }
            Rectangle? game = GameWindow.Area();
            overGame = game.HasValue;
            Place(game ?? Screen.PrimaryScreen.WorkingArea, Ui.S(cfg.PanelWidth));
            Opacity = Math.Max(40, Math.Min(100, cfg.OverlayOpacity)) / 100.0;
            Show(); View.Open(); Activate();
        }

        void Place(Rectangle a, int width)
        {
            int w = Math.Max(Ui.S(320), Math.Min(width, a.Width * 3 / 4));
            var r = new Rectangle(a.Right - w, a.Top, w, a.Height);
            if (Bounds != r) Bounds = r;
        }

        // Keeps the panel attached to the game, and out of the way when you switch to another program.
        public void Follow(Front front, Rectangle? game)
        {
            if (!Visible || !overGame) return;
            if (front == Front.Other || !game.HasValue) Close(false);
            else if (MouseButtons == MouseButtons.None) Place(game.Value, Width);
        }

        public void Close(bool backToGame)
        {
            if (!Visible) return;
            Save(); Hide();
            if (backToGame) GameWindow.Focus();
        }

        public void Save()
        {
            if (Visible) cfg.PanelWidth = (int)Math.Round(Width / Ui.Scale);
            try { cfg.Save(); } catch (Exception) { }
            View.SaveNotes();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x84 && PointToClient(MousePosition).X < Ui.S(5)) m.Result = (IntPtr)10;   // left edge resizes
        }
    }
}
