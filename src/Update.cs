// Updates from this project's own GitHub releases. A download is installed only if its checksum matches
// the one GitHub gives and the program inside is really newer. If anything fails, the old files go back.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Tidewake
{
    public class Release { public Version Version; public string AssetUrl, Sha256; public long Size; }

    public static class Updater
    {
        public const string Repo = "Aybarsatak/Tidewake", Asset = "Tidewake.zip";
        const long MaxSize = 100L * 1024 * 1024;
        public static string Api = "https://api.github.com/repos/" + Repo;
        public static bool TestMode;       // lets the tests use a local server

        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }

        public static Version ParseVersion(string tag)
        {
            Version v; string t = (tag ?? "").Trim().TrimStart('v', 'V'); if (!t.Contains(".")) t += ".0";
            if (!Version.TryParse(t, out v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        // The latest release, or null if it has no usable Tidewake.zip.
        public static Release Parse(string json)
        {
            var d = new JavaScriptSerializer { MaxJsonLength = 8000000 }.Deserialize<Dictionary<string, object>>(json);
            object tag, assets; Version v;
            if (d == null || !d.TryGetValue("tag_name", out tag) || (v = ParseVersion(tag as string)) == null || !d.TryGetValue("assets", out assets)) return null;
            foreach (object o in (System.Collections.IEnumerable)assets)
            {
                var a = o as Dictionary<string, object>; object name, url, digest, size;
                if (a == null || !a.TryGetValue("name", out name) || (string)name != Asset || !a.TryGetValue("url", out url)) continue;
                a.TryGetValue("digest", out digest); a.TryGetValue("size", out size);
                string sha = digest as string;
                if (sha == null || !sha.StartsWith("sha256:") || sha.Length != 71) return null;
                return new Release { Version = v, AssetUrl = (string)url, Sha256 = sha.Substring(7).ToLowerInvariant(), Size = Convert.ToInt64(size ?? 0) };
            }
            return null;
        }

        public static Release Latest(string token)
        {
            return Parse(Encoding.UTF8.GetString(Get(Api + "/releases/latest", token, "application/vnd.github+json")));
        }

        // The token goes only to GitHub's API, never to the download server it redirects to.
        static byte[] Get(string url, string token, string accept)
        {
            if (!TestMode) ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            for (int hop = 0; hop < 4; hop++)
            {
                var u = new Uri(url); bool api = url.StartsWith(Api + "/");
                if (!api && !TestMode && (u.Scheme != "https" || !u.Host.EndsWith(".githubusercontent.com"))) throw new InvalidOperationException("Unexpected download address: " + u.Host);
                var r = (HttpWebRequest)WebRequest.Create(u);
                r.UserAgent = "Tidewake"; r.Accept = accept; r.AllowAutoRedirect = false; r.Timeout = 20000; r.ReadWriteTimeout = 30000;
                if (api && !string.IsNullOrEmpty(token)) r.Headers["Authorization"] = "Bearer " + token;
                using (var a = (HttpWebResponse)r.GetResponse())
                {
                    int code = (int)a.StatusCode;
                    if (code >= 300 && code < 400) { url = new Uri(u, a.Headers["Location"]).AbsoluteUri; continue; }
                    using (Stream s = a.GetResponseStream()) using (var m = new MemoryStream())
                    {
                        var b = new byte[65536]; int n;
                        while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > MaxSize) throw new InvalidOperationException("The download is too large."); }
                        return m.ToArray();
                    }
                }
            }
            throw new InvalidOperationException("Too many redirects.");
        }

        // Downloads, checks and unpacks the release. Returns the folder with the new files.
        public static string Prepare(Release r, string token, string work, Version current)
        {
            byte[] zip = Get(r.AssetUrl, token, "application/octet-stream");
            string sha; using (SHA256 h = SHA256.Create()) sha = BitConverter.ToString(h.ComputeHash(zip)).Replace("-", "").ToLowerInvariant();
            if (sha != r.Sha256) throw new InvalidOperationException("The download doesn't match GitHub's checksum.");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            string root = Path.GetFullPath(work) + Path.DirectorySeparatorChar;
            using (var a = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                foreach (ZipArchiveEntry e in a.Entries)
                {
                    string to = Path.GetFullPath(Path.Combine(root, e.FullName));
                    if (!to.StartsWith(root)) throw new InvalidOperationException("The download has an unsafe file path.");
                    if (e.FullName.EndsWith("/")) { Directory.CreateDirectory(to); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    using (Stream i = e.Open()) using (FileStream o = File.Create(to)) i.CopyTo(o);
                }
            string exe = Directory.GetFiles(work, "Tidewake.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (exe == null) throw new InvalidOperationException("The download has no Tidewake.exe.");
            if (AssemblyName.GetAssemblyName(exe).Version <= current) throw new InvalidOperationException("The program in the release isn't newer than this one.");
            return Path.GetDirectoryName(exe);
        }

        // Windows allows renaming a program that is running, so old files are moved aside and removed at the next start.
        public static void Swap(string from, string app)
        {
            var moved = new List<string>(); var added = new List<string>();
            try
            {
                foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                {
                    string to = Path.Combine(app, f.Substring(from.Length).TrimStart('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    if (File.Exists(to)) { if (File.Exists(to + ".old")) File.Delete(to + ".old"); File.Move(to, to + ".old"); moved.Add(to); }
                    added.Add(to); File.Copy(f, to);
                }
            }
            catch (Exception)
            {
                foreach (string f in added) try { File.Delete(f); } catch (Exception) { }
                foreach (string f in moved) try { File.Move(f + ".old", f); } catch (Exception) { }
                throw;
            }
        }

        public static void CleanUp(string app)
        {
            foreach (string d in new[] { app, Path.Combine(app, "wiki"), Path.Combine(app, "src") })
                if (Directory.Exists(d)) foreach (string f in Directory.GetFiles(d, "*.old")) try { File.Delete(f); } catch (Exception) { }
        }

        public static string Lock(string token)
        {
            return string.IsNullOrEmpty(token) ? null : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));
        }
        public static string Unlock(string saved)
        {
            try { return string.IsNullOrEmpty(saved) ? null : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(saved), null, DataProtectionScope.CurrentUser)); }
            catch (Exception) { return null; }
        }
    }
}
