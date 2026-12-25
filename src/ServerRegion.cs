// Tells you where the server you just joined is, and how far away it is.
// Reads one thing from Roblox's log on this PC: the address of the game server. Nothing else is kept.
// That address (not yours, and no name) is sent to ipinfo.io to look up its city.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Tidewake
{
    public class ServerPlace { public string City, Country, Region; }

    public class ServerLog
    {
        static readonly Regex address = new Regex(@"UDMUX Address = (\d{1,3}(?:\.\d{1,3}){3})", RegexOptions.CultureInvariant);
        string file, tail = "", last; long at; DateTime lastAt;

        public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs"); } }

        // The address of a server that was just joined, or null. Older joins already in the file are skipped the first time.
        public string Poll(string folder, DateTime now, bool skipOld)
        {
            string newest = null; DateTime best = DateTime.MinValue;
            if (!Directory.Exists(folder)) return null;
            foreach (string f in Directory.GetFiles(folder, "*_Player_*.log")) { DateTime t = File.GetCreationTimeUtc(f); if (t > best) { best = t; newest = f; } }
            if (newest == null) return null;
            bool first = file == null;
            if (newest != file) { file = newest; at = 0; tail = ""; }
            string text;
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (first && skipOld) { at = s.Length; return null; }
                if (s.Length < at) at = 0;
                if (s.Length == at) return null;
                s.Position = at;
                var b = new byte[Math.Min(s.Length - at, 4000000)]; int n = s.Read(b, 0, b.Length); at += n;
                text = tail + Encoding.UTF8.GetString(b, 0, n);
            }
            int cut = text.LastIndexOf('\n'); tail = text.Substring(cut + 1);       // keep an unfinished line for next time
            if (tail.Length > 4000) tail = "";
            Match m = address.Matches(cut < 0 ? "" : text.Substring(0, cut)).Cast<Match>().LastOrDefault();
            if (m == null) return null;
            string ip = m.Groups[1].Value;
            if (ip == last && (now - lastAt).TotalSeconds < 20) return null;         // the same join can be written twice
            last = ip; lastAt = now; return ip;
        }
    }

    public static class ServerInfo
    {
        static readonly Dictionary<string, ServerPlace> known = new Dictionary<string, ServerPlace>();

        public static ServerPlace Find(string ip)
        {
            IPAddress a; if (!IPAddress.TryParse(ip, out a)) return null;
            lock (known) { ServerPlace k; if (known.TryGetValue(ip, out k)) return k; }
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create("https://ipinfo.io/" + a + "/json"); r.Timeout = 6000; r.UserAgent = "Tidewake";
            using (var w = r.GetResponse()) using (var s = new StreamReader(w.GetResponseStream()))
            {
                ServerPlace p = Parse(s.ReadToEnd());
                if (p != null) lock (known) known[ip] = p;
                return p;
            }
        }

        public static ServerPlace Parse(string json)
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); object city, country, zone;
            if (d == null || !d.TryGetValue("city", out city) || !d.TryGetValue("country", out country)) return null;
            d.TryGetValue("timezone", out zone);
            return new ServerPlace { City = city as string, Country = country as string, Region = RegionOf(zone as string) };
        }

        // Time zone to the names Deepwoken uses.
        public static string RegionOf(string zone)
        {
            if (string.IsNullOrEmpty(zone)) return null;
            string[] west = { "Los_Angeles", "Vancouver", "Tijuana", "Phoenix", "Boise", "Denver", "Edmonton" }, south = { "Sao_Paulo", "Bogota", "Lima", "Santiago", "Buenos_Aires", "Montevideo", "Caracas", "Fortaleza", "Bahia" };
            if (zone.StartsWith("Europe/") || zone.StartsWith("Africa/")) return "Europe";
            if (zone.StartsWith("Australia/") || zone.StartsWith("Pacific/")) return "Oceania";
            if (zone.StartsWith("Asia/")) return "Asia";
            if (!zone.StartsWith("America/")) return null;
            return west.Any(z => zone.EndsWith(z)) ? "West NA" : south.Any(z => zone.EndsWith(z)) ? "South America" : "East NA";
        }

        public static bool Bad(ServerPlace p, double? ms, int limit, string bestRegion)
        {
            return ms.HasValue ? ms.Value >= limit : p != null && p.Region != null && bestRegion != null && p.Region != bestRegion;
        }

        public static string Describe(ServerPlace p, double? ms, int limit, string bestRegion)
        {
            if (p == null && !ms.HasValue) return null;
            string where = p == null ? "Server" : "Server: " + p.City + ", " + p.Country + (p.Region == null ? "" : " (" + p.Region + ")"), ping = ms.HasValue ? "  about " + ms.Value.ToString("0") + " ms" : "";
            if (!Bad(p, ms, limit, bestRegion)) return where + ping;
            bool other = p != null && p.Region != null && bestRegion != null && p.Region != bestRegion;
            return "HIGH PING  " + where + ping + (other ? "   Set Preferred Region to " + bestRegion + " before you queue" : "");
        }
    }
}
