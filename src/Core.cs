// Tidewake core: settings, Roblox FastFlags, Windows tweaks, network tests.
// Never opens, reads or changes the Roblox process, its program files or its memory.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Tidewake
{
    public class WebModule
    {
        public string Name { get; set; }
        public string Url { get; set; }
        public bool Enabled { get; set; }
        public bool IsWiki() { return Url == Wiki; }   // the built-in reader
        public const string Wiki = "wiki";
    }

    public class Settings
    {
        public string Hotkey { get; set; }
        public string MenuHotkey { get; set; }
        public bool KeysOn { get; set; }
        public List<Macro> Macros { get; set; }          // the chosen set's list
        public List<MacroSet> MacroSets { get; set; }
        public int ActiveSet { get; set; }
        public string SetKey { get; set; }               // switches to the next set, or null
        public string PlayerName { get; set; }
        public bool FeintOn { get; set; }      // v5 and v6 only, moved into Macros
        public bool FeintOnlyAfterAttack { get; set; }
        public int FeintPause { get; set; }
        public string Theme { get; set; }
        public string Accent { get; set; }      // own accent colour, or null for the theme's
        public bool BuilderAdded { get; set; }
        public string JoinKey { get; set; }
        public string SwapMode { get; set; }    // "Before", "After", "Both" or null
        public bool SilentTwice { get; set; }   // 2x: do the move, swap, do it again
        public bool InsanityMode { get; set; }
        public int InsanityStrength { get; set; }    // how much brighter: 0 low, 1 medium, 2 high
        public string InsanityKey { get; set; }
        public string ScreenBackup { get; set; }     // original monitor colours while the correction is on
        public bool RegionNotice { get; set; }
        public int PingLimit { get; set; }
        public string FlowKey { get; set; }     // toolbar number of Silentheart's Flow State, or null
        public int JoinEveryMs { get; set; }
        public List<KeyMap> KeyMaps { get; set; }
        public int OverlayOpacity { get; set; }
        public int PanelWidth { get; set; }
        public List<WebModule> Modules { get; set; }
        public bool NotesEnabled { get; set; }

        public bool FlagsOn { get; set; }
        public int Texture { get; set; }      // -1 = leave to Roblox
        public int Msaa { get; set; }         // 0 = leave to Roblox
        public int Grass { get; set; }        // -1 = leave to Roblox
        public int Detail { get; set; }       // -1 = leave to Roblox
        public string Renderer { get; set; }
        public bool NoFog { get; set; }        // up to v8 only, moved into FlagItems
        public List<FlagItem> FlagItems { get; set; }
        public List<string> FlagsWritten { get; set; }
        public bool LevelChecked { get; set; }
        public bool Version11Added { get; set; }
        public bool AutoUpdate { get; set; }
        public string UpdateToken { get; set; }   // encrypted by Windows for this user account
        public bool CloseOnLeave { get; set; }
        public bool NoBackground { get; set; }

        public bool PowerPlan { get; set; }
        public bool GameMode { get; set; }
        public bool NoRecording { get; set; }
        public bool FastGpu { get; set; }

        public string PowerPlanToRestore { get; set; }
        public Dictionary<string, string> RegistryBackup { get; set; }
        public string BestRegion { get; set; }

        public Settings()
        {
            Hotkey = "F8"; MenuHotkey = "F7"; JoinKey = "F6"; FeintPause = 20; Theme = "Lantern"; JoinEveryMs = 1000; KeyMaps = new List<KeyMap>(); OverlayOpacity = 100; PanelWidth = 480; NotesEnabled = true;
            Modules = new List<WebModule>();
            RegistryBackup = new Dictionary<string, string>();
            Flags.Preset(this, "Balanced");
            FlagsOn = false; CloseOnLeave = true; NoBackground = true; RegionNotice = true; PingLimit = 100; InsanityStrength = 1; AutoUpdate = true;
            PowerPlan = GameMode = NoRecording = FastGpu = true;
        }

        public static string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tidewake");
        static string FilePath { get { return Path.Combine(Folder, "settings.json"); } }
        public static string NotesPath { get { return Path.Combine(Folder, "notes.txt"); } }

        public static Settings Load()
        {
            Settings s = null;
            try
            {
                if (File.Exists(FilePath))
                    s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath));
            }
            catch (Exception) { }
            if (s == null) s = new Settings();
            if (s.RegistryBackup == null) s.RegistryBackup = new Dictionary<string, string>();
            if (s.KeyMaps == null) s.KeyMaps = new List<KeyMap>();
            if (s.MenuHotkey == s.Hotkey) s.MenuHotkey = s.Hotkey == "F7" ? "F6" : "F7";
            if (s.JoinKey == s.Hotkey || s.JoinKey == s.MenuHotkey)
                s.JoinKey = new[] { "F6", "F10", "End" }.First(k => k != s.Hotkey && k != s.MenuHotkey);
            if (s.FlagItems == null)
            {
                s.FlagItems = FlagList.Starting();
                foreach (FlagItem f in s.FlagItems) if (f.Name == Flags.NoFogKey) f.Enabled = s.NoFog;
                s.NoFog = false;
            }
            s.FlagItems.RemoveAll(f => f == null || f.Name == null || FlagList.Clean(f.Name, f.Value) == null);
            // Version 9 suggested level 10, which locks Roblox's slider when ticked. Release it once.
            if (!s.LevelChecked) { if (FlagList.GetLevel(s.FlagItems) == 10) FlagList.SetLevel(s.FlagItems, 0); s.LevelChecked = true; }
            if (!s.Version11Added) { List<string> none; FlagList.Merge(s.FlagItems, FlagList.Read(FlagList.Version11, out none)); s.Version11Added = true; }
            if (s.FlagsWritten == null) s.FlagsWritten = new List<string>();
            if (s.Macros == null) s.Macros = new List<Macro>();
            s.Macros.RemoveAll(m => m == null || !m.Valid());
            if (s.MacroSets == null) s.MacroSets = new List<MacroSet>();
            s.MacroSets.RemoveAll(q => q == null || q.Macros == null);
            if (s.MacroSets.Count == 0) s.MacroSets.Add(new MacroSet { Name = "Main", Macros = s.Macros });
            foreach (MacroSet q in s.MacroSets) q.Macros.RemoveAll(m => m == null || !m.Valid());
            s.ChooseSet(s.ActiveSet);
            if (s.FeintOn)
            {
                if (!s.Macros.Any(m => m.Trigger == "F"))
                    s.Macros.Add(new Macro { Trigger = "F", Steps = new List<string> { "Right click", "F" }, Pause = Math.Max(10, s.FeintPause), OnlyAfterAttack = s.FeintOnlyAfterAttack, Enabled = true });
                s.FeintOn = false;
            }
            if (s.SetKey == s.Hotkey || s.SetKey == s.MenuHotkey || s.SetKey == s.JoinKey) s.SetKey = null;
            if (s.InsanityKey == s.Hotkey || s.InsanityKey == s.MenuHotkey || s.InsanityKey == s.JoinKey || s.InsanityKey == s.SetKey) s.InsanityKey = null;
            if (s.Modules == null) s.Modules = new List<WebModule>();
            // Earlier versions opened the wiki's website; use the built-in reader instead.
            foreach (WebModule m in s.Modules)
                if ((m.Url ?? "").StartsWith("https://deepwoken.fandom.com/")) m.Url = WebModule.Wiki;
            if (!s.Modules.Any(m => m.IsWiki()))
                s.Modules.Insert(0, new WebModule { Name = "Deepwoken Wiki", Url = WebModule.Wiki, Enabled = true });
            if (!s.BuilderAdded)       // once only, so it stays gone if removed
            {
                if (!s.Modules.Any(m => (m.Url ?? "").Contains("//deepwoken.co")))
                    s.Modules.Insert(1, new WebModule { Name = "Builder", Url = "https://deepwoken.co/builder", Enabled = true });
                s.BuilderAdded = true;
            }
            return s;
        }

        // True if one of Tidewake's own hotkeys already uses this key.
        public bool KeyTaken(string key, string current)
        {
            return key != null && key != current && new[] { Hotkey, MenuHotkey, JoinKey, SetKey, InsanityKey }.Contains(key);
        }

        public void ChooseSet(int index)
        {
            ActiveSet = Math.Max(0, Math.Min(MacroSets.Count - 1, index));
            Macros = MacroSets[ActiveSet].Macros;
        }

        public string Player() { return !string.IsNullOrWhiteSpace(PlayerName) ? PlayerName.Trim() : Roblox.Username() ?? Environment.UserName; }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
        }
    }

    public static class Roblox
    {
        public const long DeepwokenPlace = 4111023553;
        public const string LaunchLink = "roblox://placeId=4111023553";
        const string Exe = "RobloxPlayerBeta.exe";

        public static List<string> InstallFolders()
        {
            var roots = new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Roblox", "Versions")
            };
            return FindIn(roots);
        }

        public static List<string> FindIn(IEnumerable<string> roots)
        {
            var found = new List<string>();
            foreach (string root in roots)
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (string d in Directory.GetDirectories(root))
                        if (File.Exists(Path.Combine(d, Exe))) found.Add(d);
                }
                catch (Exception) { }
            }
            return found;
        }

        // The name of the account that is signed in to Roblox on this PC, or null.
        // Looks for that one entry only. The login is kept in a different file, which is never opened.
        public static string Username()
        {
            try
            {
                string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "LocalStorage", "appStorage.json");
                if (!File.Exists(f)) return null;
                using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s)) return FindName(r.ReadToEnd());
            }
            catch (Exception) { return null; }
        }

        public static string FindName(string text)
        {
            Match m = Regex.Match(text ?? "", "\\\\?\"Username\\\\?\"\\s*:\\s*\\\\?\"([A-Za-z0-9_]{3,20})\\\\?\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        public static bool IsRunning()
        {
            Process[] ps = Process.GetProcessesByName("RobloxPlayerBeta");
            foreach (Process p in ps) p.Dispose();
            return ps.Length > 0;
        }
    }

    public static class Flags
    {
        // Set from the Performance page. NoFogKey is here only to clean up after older versions.
        public const string NoFogKey = "FFlagRenderFixFog";
        public static readonly string[] Managed = {
            "DFFlagTextureQualityOverrideEnabled", "DFIntTextureQualityOverride", "FIntDebugForceMSAASamples",
            "FIntFRMMinGrassDistance", "FIntFRMMaxGrassDistance",
            "DFIntCSGLevelOfDetailSwitchingDistance", "DFIntCSGLevelOfDetailSwitchingDistanceL12",
            "DFIntCSGLevelOfDetailSwitchingDistanceL23", "DFIntCSGLevelOfDetailSwitchingDistanceL34",
            "FFlagDebugGraphicsPreferD3D11", "FFlagDebugGraphicsPreferVulkan", NoFogKey
        };

        public static void Preset(Settings s, string name)
        {
            s.Renderer = "Automatic";
            if (name == "Max FPS") { s.Texture = 1; s.Msaa = 1; s.Grass = 0; s.Detail = 0; }
            else if (name == "Quality") { s.Texture = 3; s.Msaa = 4; s.Grass = 500; s.Detail = 750; }
            else { s.Texture = 2; s.Msaa = 1; s.Grass = 100; s.Detail = 250; }
        }

        public static Dictionary<string, object> Build(Settings s)
        {
            var f = new Dictionary<string, object>();
            if (s.FlagsOn) FromPerformance(s, f);
            // The person's own list wins over the Performance page.
            foreach (FlagItem i in s.FlagItems ?? new List<FlagItem>())
            {
                string v = FlagList.Clean(i.Name, i.Value);
                if (!i.Enabled || v == null) continue;
                if (v == "True" && i.Name.StartsWith("FFlagDebugGraphicsPrefer"))
                    foreach (string k in f.Keys.Where(k => k.StartsWith("FFlagDebugGraphicsPrefer")).ToList()) f.Remove(k);
                f[i.Name] = v;
            }
            return f;
        }

        public static bool Wanted(Settings s) { return Build(s).Count > 0; }

        // Writes the chosen flags, or puts the original file back when none are chosen.
        public static void Sync(List<string> installs, Settings s) { if (Wanted(s)) Apply(installs, s); else { Undo(installs); s.FlagsWritten = new List<string>(); } }

        static void FromPerformance(Settings s, Dictionary<string, object> f)
        {
            if (s.Texture >= 0)
            {
                f["DFFlagTextureQualityOverrideEnabled"] = "True";
                f["DFIntTextureQualityOverride"] = s.Texture.ToString();
            }
            if (s.Msaa > 0) f["FIntDebugForceMSAASamples"] = s.Msaa.ToString();
            if (s.Grass >= 0)
            {
                f["FIntFRMMinGrassDistance"] = "0";
                f["FIntFRMMaxGrassDistance"] = s.Grass.ToString();
            }
            if (s.Detail >= 0)
                foreach (string k in Managed.Where(k => k.StartsWith("DFIntCSGLevel")))
                    f[k] = s.Detail.ToString();
            if (s.Renderer == "Direct3D 11") f["FFlagDebugGraphicsPreferD3D11"] = "True";
            if (s.Renderer == "Vulkan") f["FFlagDebugGraphicsPreferVulkan"] = "True";
        }

        static string FileFor(string install) { return Path.Combine(install, "ClientSettings", "ClientAppSettings.json"); }
        static string BackupFor(string install) { return Path.Combine(install, "ClientSettings", "ClientAppSettings.before-tidewake.json"); }

        // Keeps any flags from the original file that Tidewake does not manage.
        public static int Apply(IEnumerable<string> installs, Settings s)
        {
            int n = 0; Dictionary<string, object> wanted = Build(s);
            var js = new JavaScriptSerializer();
            foreach (string dir in installs)
            {
                string file = FileFor(dir), backup = BackupFor(dir);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                // The first apply keeps a copy of the original file; an empty copy means there was none.
                if (!File.Exists(backup)) File.WriteAllText(backup, File.Exists(file) ? File.ReadAllText(file) : "");
                // Always start from that original, never from Tidewake's last result, so old flags can't get stuck.
                var all = new Dictionary<string, object>();
                try { all = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(backup)) ?? all; } catch (Exception) { }
                foreach (string k in Managed.Concat((s.FlagItems ?? new List<FlagItem>()).Select(f => f.Name))) all.Remove(k);
                foreach (var kv in wanted) all[kv.Key] = kv.Value;
                File.WriteAllText(file, js.Serialize(all));
                n++;
            }
            if (n > 0) s.FlagsWritten = wanted.Keys.ToList();
            return n;
        }

        // True if Roblox made a new version folder that has none of the chosen flags yet.
        public static bool Missing(IEnumerable<string> installs, Settings s) { return Wanted(s) && installs.Any(d => !File.Exists(BackupFor(d)) || !File.Exists(FileFor(d))); }

        public static void Undo(IEnumerable<string> installs)
        {
            foreach (string dir in installs)
            {
                string file = FileFor(dir), backup = BackupFor(dir);
                if (!File.Exists(backup)) continue;
                string old = File.ReadAllText(backup);
                if (old.Length == 0) File.Delete(file); else File.WriteAllText(file, old);
                File.Delete(backup);
            }
        }
    }

    public static class WindowsTweaks
    {
        const string Missing = "<none>";

        static void SetReg(Settings s, string path, string name, object value, RegistryValueKind kind)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(path))
            {
                string id = path + "|" + name;
                object old = k.GetValue(name);
                if (!s.RegistryBackup.ContainsKey(id))
                    s.RegistryBackup[id] = old == null ? Missing : (kind == RegistryValueKind.DWord ? "d:" : "s:") + old;
                k.SetValue(name, value, kind);
            }
        }

        static void RestoreReg(Settings s, Func<string, bool> which)
        {
            foreach (string id in s.RegistryBackup.Keys.Where(which).ToList())
            {
                string[] p = id.Split(new[] { '|' }, 2);
                string old = s.RegistryBackup[id];
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(p[0]))
                {
                    if (old == Missing) k.DeleteValue(p[1], false);
                    else if (old.StartsWith("d:")) k.SetValue(p[1], int.Parse(old.Substring(2)), RegistryValueKind.DWord);
                    else k.SetValue(p[1], old.Substring(2), RegistryValueKind.String);
                }
                s.RegistryBackup.Remove(id);
            }
        }

        const string GameBar = @"Software\Microsoft\GameBar";
        const string Dvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
        const string DvrStore = @"System\GameConfigStore";
        const string Gpu = @"Software\Microsoft\DirectX\UserGpuPreferences";

        public static void Apply(Settings s, IEnumerable<string> installs)
        {
            if (s.GameMode) SetReg(s, GameBar, "AutoGameModeEnabled", 1, RegistryValueKind.DWord);
            else RestoreReg(s, id => id.StartsWith(GameBar + "|"));

            if (s.NoRecording)
            {
                SetReg(s, Dvr, "AppCaptureEnabled", 0, RegistryValueKind.DWord);
                SetReg(s, DvrStore, "GameDVR_Enabled", 0, RegistryValueKind.DWord);
            }
            else RestoreReg(s, id => id.StartsWith(Dvr + "|") || id.StartsWith(DvrStore + "|"));

            if (s.FastGpu)
                foreach (string d in installs)
                    SetReg(s, Gpu, Path.Combine(d, "RobloxPlayerBeta.exe"), "GpuPreference=2;", RegistryValueKind.String);
            else RestoreReg(s, id => id.StartsWith(Gpu + "|"));
        }

        public static void Undo(Settings s) { RestoreReg(s, id => true); }

        static string PowerCfg(string args)
        {
            var i = new ProcessStartInfo("powercfg.exe", args)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (Process p = Process.Start(i))
            {
                string o = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);
                return o;
            }
        }

        public static string ParseGuid(string text)
        {
            Match m = Regex.Match(text ?? "", @"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
            return m.Success ? m.Value : null;
        }

        public static void PowerOn(Settings s)
        {
            if (!s.PowerPlan || s.PowerPlanToRestore != null) return;
            try
            {
                string now = ParseGuid(PowerCfg("/getactivescheme"));
                if (now == null) return;
                s.PowerPlanToRestore = now; s.Save();
                PowerCfg("/setactive SCHEME_MIN");   // Windows' name for "High performance"
            }
            catch (Exception) { }
        }

        public static void PowerRestore(Settings s)
        {
            if (s.PowerPlanToRestore == null) return;
            try { PowerCfg("/setactive " + s.PowerPlanToRestore); s.PowerPlanToRestore = null; s.Save(); }
            catch (Exception) { }
        }
    }

    public class PingStats
    {
        public int Sent, Lost;
        public double Avg, Jitter, Max;
        public double LossPct { get { return Sent == 0 ? 100 : 100.0 * Lost / Sent; } }
        public bool Ok { get { return Sent > Lost; } }

        public static PingStats From(IList<double> times, int sent)
        {
            var p = new PingStats { Sent = sent, Lost = sent - times.Count };
            if (times.Count == 0) return p;
            p.Avg = times.Average(); p.Max = times.Max();
            double d = 0;
            for (int i = 1; i < times.Count; i++) d += Math.Abs(times[i] - times[i - 1]);
            p.Jitter = times.Count > 1 ? d / (times.Count - 1) : 0;
            return p;
        }
    }

    public class Region { public string Name; public string[] Hosts; public double? Ms; }

    public static class Net
    {
        // Roblox does not publish test servers, so these are public cloud endpoints in the same parts of the world.
        public static List<Region> Regions()
        {
            Func<string, string> h = r => "dynamodb." + r + ".amazonaws.com";
            return new List<Region> {
                new Region { Name = "Europe", Hosts = new[] { h("eu-central-1") } },
                new Region { Name = "East NA", Hosts = new[] { h("us-east-1") } },
                new Region { Name = "West NA", Hosts = new[] { h("us-west-1") } },
                new Region { Name = "Asia", Hosts = new[] { h("ap-southeast-1"), h("ap-northeast-1") } },
                new Region { Name = "Oceania", Hosts = new[] { h("ap-southeast-2") } },
                new Region { Name = "South America", Hosts = new[] { h("sa-east-1") } }
            };
        }

        public static double? ConnectMs(string host, int port, int tries)
        {
            IPAddress ip;
            try { ip = Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork); }
            catch (Exception) { return null; }
            var t = new List<double>();
            for (int i = 0; i < tries; i++)
            {
                try
                {
                    using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                    {
                        Stopwatch w = Stopwatch.StartNew();
                        IAsyncResult r = s.BeginConnect(ip, port, null, null);
                        if (!r.AsyncWaitHandle.WaitOne(1500)) continue;
                        s.EndConnect(r);
                        t.Add(w.Elapsed.TotalMilliseconds);
                    }
                }
                catch (Exception) { }
            }
            if (t.Count == 0) return null;
            t.Sort();
            return t[t.Count / 2];
        }

        public static void Measure(Region r)
        {
            double? best = null;
            foreach (string h in r.Hosts)
            {
                double? m = ConnectMs(h, 443, 5);
                if (m.HasValue && (!best.HasValue || m < best)) best = m;
            }
            r.Ms = best;
        }

        public static NetworkInterface ActiveAdapter()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
                    n.OperationalStatus == OperationalStatus.Up &&
                    n.NetworkInterfaceType != NetworkInterfaceType.Loopback && Gateway(n) != null);
            }
            catch (Exception) { return null; }
        }

        public static IPAddress Gateway(NetworkInterface n)
        {
            return n.GetIPProperties().GatewayAddresses.Select(g => g.Address).FirstOrDefault(a =>
                a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
        }

        public static PingStats PingMany(IPAddress ip, int count)
        {
            var t = new List<double>();
            int sent = 0;
            using (var p = new Ping())
                for (int i = 0; i < count; i++)
                {
                    if (i == 5 && t.Count == 0) break;   // nothing is answering, so don't keep waiting
                    sent++;
                    try
                    {
                        PingReply r = p.Send(ip, 1000);
                        if (r.Status == IPStatus.Success) t.Add(r.RoundtripTime);
                    }
                    catch (Exception) { }
                    System.Threading.Thread.Sleep(100);
                }
            return PingStats.From(t, sent);
        }

        public static string Verdict(PingStats router, PingStats web, bool wifi)
        {
            bool routerBad = router != null && router.Ok && (router.LossPct >= 3 || router.Jitter > 8 || router.Avg > 15);
            if (!web.Ok) return "The internet test got no replies. A firewall or VPN may be blocking it.";
            if (routerBad) return wifi
                ? "The problem is your Wi-Fi. Use an Ethernet cable, or move closer to the router and use 5 GHz."
                : "The link to your router is unstable. Try another cable or port, and restart the router.";
            if (web.LossPct >= 3 || web.Jitter > 15)
                return "Your home network is fine, but the internet connection isn't steady. Stop downloads and streams, then test again. If it stays like this, contact your provider.";
            return wifi ? "Your connection is steady. Ethernet would still help avoid sudden spikes."
                        : "Your connection is steady. Picking the right region matters most now.";
        }
    }
}
