using System;
using System.Reflection;
using Core;
using HarmonyLib;
using MultiplayerSystems;
using UnityEngine;

namespace NineKingsCombatLog
{
    // The only patches that change behaviour: while this mod is loaded, multiplayer cannot start and
    // no run can be submitted, so nothing played with the mod can reach a leaderboard.

    internal static class Blocked
    {
        public static int Count;
        public static float LastTime = -100f;

        public static void Note(string what)
        {
            Count++;
            LastTime = Time.realtimeSinceStartup;
            Plugin.Logger.LogWarning("Blocked " + what + ": multiplayer is disabled while the combat logger is installed. Uninstall it (see README) to play multiplayer.");
            new J("blocked_multiplayer").S("what", what).Write();
            Log.Flush();
        }

        /// <summary>An Awaitable&lt;T&gt; for the patched method's return type: completed with value, or never completed.</summary>
        public static object MakeAwaitable(Type awaitableType, object value, bool complete)
        {
            var t = awaitableType.GetGenericArguments()[0];
            var srcType = typeof(AwaitableCompletionSource<>).MakeGenericType(t);
            var src = Activator.CreateInstance(srcType);
            if (complete) srcType.GetMethod("SetResult").Invoke(src, new[] { value });
            return srcType.GetProperty("Awaitable").GetValue(src);
        }
    }

    [HarmonyPatch(typeof(MultiplayerManager), nameof(MultiplayerManager.StartGame))]
    internal static class P_BlockMultiplayerStart
    {
        static bool Prefix(ref Awaitable<bool> __result)
        {
            Blocked.Note("MultiplayerManager.StartGame");
            __result = (Awaitable<bool>)Blocked.MakeAwaitable(typeof(Awaitable<bool>), false, true);
            return false;
        }
    }

    [HarmonyPatch(typeof(Wave), nameof(Wave.StartNewGame))]
    internal static class P_BlockMultiplayerNewGame
    {
        static bool Prefix(bool isMultiplayer, ref KingAffection[] __result)
        {
            if (!isMultiplayer) return true;
            Blocked.Note("Wave.StartNewGame(isMultiplayer: true)");
            __result = Array.Empty<KingAffection>();
            return false;
        }
    }

    [HarmonyPatch(typeof(MultiplayerManager), nameof(MultiplayerManager.SubmitMultiplayerRun))]
    internal static class P_BlockSubmitMultiplayerRun
    {
        static bool Prefix()
        {
            Blocked.Note("MultiplayerManager.SubmitMultiplayerRun");
            return false;
        }
    }

    /// <summary>The two network calls that report a run. Replaced by an awaitable that never completes, so no request is sent.</summary>
    [HarmonyPatch]
    internal static class P_BlockRunNetworkCalls
    {
        static System.Collections.Generic.IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var name in new[] { "SubmitRun", "AbandonRun" })
            {
                var m = AccessTools.Method(typeof(Multiplayer), name);
                if (m != null) yield return m;
            }
        }

        static bool Prefix(MethodBase __originalMethod, ref object __result)
        {
            Blocked.Note("Multiplayer." + __originalMethod.Name);
            __result = Blocked.MakeAwaitable(((MethodInfo)__originalMethod).ReturnType, null, false);
            return false;
        }
    }
}
