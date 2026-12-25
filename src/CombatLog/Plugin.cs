using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NineKingsCombatLog
{
    [BepInPlugin(Guid, Name, Version)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "ninekings.combatlog";
        public const string Name = "9 Kings Combat Logger";
        public const string Version = "0.7.0";

        internal static new ManualLogSource Logger;
        internal static ConfigEntry<bool> VerboseHits;
        internal static ConfigEntry<bool> ShowOverlay;
        internal static ConfigEntry<float> StalemateSnapshotEvery;
        internal static ConfigEntry<KeyCode> SnapshotKey;
        internal static ConfigEntry<bool> ShowPanel;
        internal static ConfigEntry<KeyCode> PanelKey;
        internal static ConfigEntry<bool> RealPopupStats;
        internal static ConfigEntry<float> PanelX, PanelY;
        internal static ConfigEntry<KeyCode> RealStatsKey;
        internal static readonly List<string> PatchFailures = new List<string>();
        private static readonly HashSet<string> _once = new HashSet<string>();

        private void Awake()
        {
            Logger = base.Logger;
            VerboseHits = Config.Bind("Logging", "VerboseHits", false, "Write one line per Entity.Damage call. Very large files; leave off unless asked.");
            ShowOverlay = Config.Bind("Display", "ShowOverlay", true, "Show the logger panel.");
            StalemateSnapshotEvery = Config.Bind("Logging", "StalemateSnapshotEverySeconds", 60f, "During a stalemate, take an automatic full snapshot every this many game seconds (0 = off).");
            SnapshotKey = Config.Bind("Keys", "SnapshotKey", KeyCode.F8, "Key that writes a full snapshot of every unit.");
            ShowPanel = Config.Bind("Display", "ShowPanel", true, "Expand the logger panel (false = collapsed to its title bar).");
            PanelX = Config.Bind("Display", "PanelX", 12f, "Logger panel position from the left edge, in 1080p reference pixels. Drag the title bar to change it.");
            PanelY = Config.Bind("Display", "PanelY", -170f, "Logger panel position from the top edge (negative = down), in 1080p reference pixels. Drag the title bar to change it.");
            PanelKey = Config.Bind("Keys", "PanelKey", KeyCode.F9, "Key that expands or collapses the logger panel.");
            RealPopupStats = Config.Bind("Display", "RealPopupStats", true, "Replace plot popups with a card showing the stats combat actually uses (caps, attack schedule, frame rate, game speed).");
            RealStatsKey = Config.Bind("Keys", "RealStatsKey", KeyCode.F10, "Key that switches plot popups between real stats and the game's numbers.");

            string dir = Path.Combine(Paths.BepInExRootPath, "NineKingsCombatLog");
            Log.Open(dir);

            var harmony = new Harmony(Guid);
            foreach (var type in typeof(Plugin).Assembly.GetTypes())
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0) continue;
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                }
                catch (Exception e)
                {
                    PatchFailures.Add(type.Name);
                    Logger.LogError("Patch " + type.Name + " failed: " + e.GetBaseException().Message);
                }
            }

            var j = new J("plugin_loaded").S("version", Version).S("game", Application.version).S("unity", Application.unityVersion)
                .S("arch", System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString())
                .S("os", SystemInfo.operatingSystem).I("patches", CountPatched(harmony))
                .S("failed", string.Join(",", PatchFailures.ToArray()));
            j.Write();
            Log.Flush();

            var go = new GameObject("NineKingsCombatLog");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<Runner>();
            go.AddComponent<LogPanel>();
            StatCard.Create(go);

            Logger.LogInfo(Name + " " + Version + " loaded. Logging to " + Log.FilePath + (PatchFailures.Count > 0 ? " (failed patches: " + string.Join(",", PatchFailures.ToArray()) + ")" : ""));
        }

        private static int CountPatched(Harmony h)
        {
            int n = 0;
            foreach (var _ in h.GetPatchedMethods()) n++;
            return n;
        }

        private void OnDestroy() => Log.Close();

        /// <summary>Log an exception from a hook once per key, so a broken hook can't flood the log.</summary>
        internal static void Once(string key, Exception e)
        {
            if (!_once.Add(key)) return;
            Logger.LogError("hook " + key + ": " + e);
            new J("hook_error").S("hook", key).S("err", e.GetType().Name + ": " + e.Message).Write();
        }
    }
}
