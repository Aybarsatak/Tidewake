// The FastFlags page's own list: reading pasted flags, checking values, and which ones Roblox accepts.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Tidewake
{
    public class FlagItem { public string Name { get; set; } public string Value { get; set; } public bool Enabled { get; set; } }

    public static class FlagList
    {
        // Roblox's allowlist (announced September 2025, later additions included). It ignores every other local flag.
        public static readonly HashSet<string> Accepted = new HashSet<string> {
            "FFlagHandleAltEnterFullscreenManually", "DFFlagTextureQualityOverrideEnabled", "DFIntTextureQualityOverride",
            "FIntDebugForceMSAASamples", "DFFlagDisableDPIScale", "FFlagDebugGraphicsPreferD3D11", "FFlagDebugGraphicsPreferVulkan",
            "FFlagDebugGraphicsPreferOpenGL", "FFlagDebugSkyGray", "DFFlagDebugPauseVoxelizer", "DFIntDebugFRMQualityLevelOverride",
            "FIntFRMMaxGrassDistance", "FIntFRMMinGrassDistance", "FIntGrassMovementReducedMotionFactor",
            "DFIntCSGLevelOfDetailSwitchingDistance", "DFIntCSGLevelOfDetailSwitchingDistanceL12",
            "DFIntCSGLevelOfDetailSwitchingDistanceL23", "DFIntCSGLevelOfDetailSwitchingDistanceL34"
        };
        // Starting numbers for flags pasted without a value.
        static readonly Dictionary<string, string> numbers = new Dictionary<string, string> {
            { "DFIntTextureQualityOverride", "2" }, { "FIntDebugForceMSAASamples", "1" }, { "DFIntDebugFRMQualityLevelOverride", "10" },
            { "FIntFRMMaxGrassDistance", "100" }, { "FIntFRMMinGrassDistance", "0" }
        };
        static readonly string[] engines = { "FFlagDebugGraphicsPreferD3D11", "FFlagDebugGraphicsPreferVulkan", "FFlagDebugGraphicsPreferOpenGL" };

        const string On = @"FFlagDisablePostFx:true FFlagDisableShadows:true FFlagDisableBloom:true FFlagDisableDepthOfField:true
            FFlagDisableGlobalShadows:true DFIntTaskSchedulerTargetFps:240 FFlagEnableReducedLatency:true FFlagFastGPULightCulling3:true
            FFlagRenderOptimizedShadows:true DFIntPhysicsStepsPerFrame:1 DFIntGCJobFrequencyMs:250 FFlagLuaAppEnableLowMemoryMode:true " + LowLatency + " " + Version11;
        // Added in version 11, and merged once into lists made by older versions.
        public const string Version11 = "FFlagDebugSkyGray:True FFlagDisablePostFx:True FIntDebugFRMOptionalMSAALevelOverride:1 FIntDebugForceMSAASamples:1 DFIntTextureQualityOverride:0 DFFlagTextureQualityOverrideEnabled:True FFlagHandleAltEnterFullscreenManually:False";
        const string Off = @"DFFlagDisableDPIScale FFlagDebugGraphicsPreferD3D11 FFlagDebugGraphicsPreferVulkan
            FFlagDebugGraphicsPreferOpenGL DFFlagDebugPauseVoxelizer DFIntDebugFRMQualityLevelOverride
            FIntFRMMaxGrassDistance FIntFRMMinGrassDistance FFlagRenderFixFog";
        public const string LowLatency = "DFIntConnectionMTUSize:1400 DFIntRakNetResendBufferArrayLength:128 DFIntRakNetResendTimeoutMS:300 DFIntNetworkPrediction:1 DFIntNetworkLatencyTolerance:1";
        public const string UltraLowLatency = "DFIntConnectionMTUSize:1380 DFIntRakNetResendBufferArrayLength:64 DFIntRakNetResendTimeoutMS:200 DFIntNetworkPrediction:0 DFIntNetworkLatencyTolerance:0";

        public static List<FlagItem> Starting()
        {
            List<string> skipped; List<FlagItem> on = Read(On, out skipped), off = Read(Off, out skipped);
            foreach (FlagItem f in off) f.Enabled = false;
            return off.Concat(on).ToList();
        }

        // Finds flags in any pasted text: one or many { } blocks, code fences, or bare names. The last value of a name wins.
        public static List<FlagItem> Read(string text, out List<string> skipped)
        {
            var found = new List<FlagItem>(); skipped = new List<string>();
            foreach (Match m in Regex.Matches(text ?? "", @"(?<![A-Za-z0-9_])((?:[DS]F|F)(?:Flag|Int|String|Log)[A-Za-z0-9_]+)""?(?:\s*:\s*(?:""([^""\r\n]*)""|([^\s,}""]+)))?"))
            {
                string name = m.Groups[1].Value, value = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : null;
                if (value == null) { if (name.Contains("FFlag") || name.StartsWith("DFFlag")) value = "True"; else numbers.TryGetValue(name, out value); }
                value = Clean(name, value);
                if (value == null) { skipped.Add(name); continue; }
                found.RemoveAll(f => f.Name == name);
                found.Add(new FlagItem { Name = name, Value = value, Enabled = true });
            }
            return found;
        }

        // The value as Roblox expects it, or null if it doesn't fit the flag's type.
        public static string Clean(string name, string value)
        {
            if (value == null) return null;
            value = value.Trim();
            if (Regex.IsMatch(name, "^[DS]?FFlag"))
                return value.ToLowerInvariant() == "true" ? "True" : value.ToLowerInvariant() == "false" ? "False" : null;
            int n;
            if (Regex.IsMatch(name, "^[DS]?F(Int|Log)")) return int.TryParse(value, out n) ? n.ToString() : null;
            return value.Length == 0 || value.Length > 500 ? null : value;
        }

        // Graphics level and lighting live in this same list, so the two pages can never disagree.
        public const string LevelKey = "DFIntDebugFRMQualityLevelOverride", SkyKey = "FFlagDebugSkyGray", LightKey = "DFFlagDebugPauseVoxelizer";
        public static readonly string[] Lighting = { "Normal", "Simple lighting", "Grey sky", "Simple lighting + grey sky" };

        static FlagItem Active(List<FlagItem> list, string name) { return list.FirstOrDefault(f => f.Name == name && f.Enabled); }
        static void Switch(List<FlagItem> list, string name, string value, bool on)
        {
            FlagItem f = list.FirstOrDefault(i => i.Name == name);
            if (f == null) { if (!on) return; list.Add(f = new FlagItem { Name = name }); }
            f.Enabled = on; if (on) f.Value = value;
        }

        // 0 = Roblox's own slider decides, 1 to 21 = locked at that level
        public static int GetLevel(List<FlagItem> list)
        {
            FlagItem f = Active(list, LevelKey); int n;
            return f == null || !int.TryParse(f.Value, out n) ? 0 : Math.Max(1, Math.Min(21, n));
        }
        public static void SetLevel(List<FlagItem> list, int level) { Switch(list, LevelKey, level.ToString(), level > 0); }

        public static int GetLighting(List<FlagItem> list)
        {
            FlagItem a = Active(list, LightKey), b = Active(list, SkyKey);
            return (a != null && a.Value == "True" ? 1 : 0) + (b != null && b.Value == "True" ? 2 : 0);
        }
        public static void SetLighting(List<FlagItem> list, int mode)
        {
            Switch(list, LightKey, "True", (mode & 1) != 0); Switch(list, SkyKey, "True", (mode & 2) != 0);
        }

        public static void Merge(List<FlagItem> list, IEnumerable<FlagItem> add)
        {
            foreach (FlagItem a in add)
            {
                FlagItem have = list.FirstOrDefault(f => f.Name == a.Name);
                if (have == null) { list.Add(a); have = a; } else { have.Value = a.Value; have.Enabled = a.Enabled; }
                if (have.Enabled) OneEngine(list, have);
            }
        }

        // Only one graphics engine can be used at a time.
        public static bool OneEngine(List<FlagItem> list, FlagItem on)
        {
            if (!engines.Contains(on.Name) || on.Value != "True") return false;
            bool changed = false;
            foreach (FlagItem f in list) if (f != on && f.Enabled && engines.Contains(f.Name)) { f.Enabled = false; changed = true; }
            return changed;
        }
    }
}
