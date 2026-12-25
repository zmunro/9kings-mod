using System;
using Core.Entities;
using HarmonyLib;
using UnityEngine;

namespace NineKingsCombatLog
{
    /// <summary>
    /// One "hg_attack" line per Hourglass attack (first 200 per battle), to measure its real attack timing.
    /// Scheduler (Entity.AttackCaller): when Time.time reaches m_NextAttack, the next time is advanced once with catch-up
    /// (counting missed attacks into attackCount, which multiplies the damage), the attack runs, then it is advanced again.
    /// Each advance adds attackDelay plus a random 0..attackDelay/5.
    /// </summary>
    [HarmonyPatch(typeof(Entity), "AttackCaller")]
    internal static class P_HourglassAttackCaller
    {
        internal static Entity Active;
        internal static int AttackCount = -1;
        internal static bool Attacked;
        static int _battle = -1, _logged;
        static float _lastT = -1f;

        internal struct State { public bool On; public double NextBefore; public long Hits, Kills; public float T; }

        static void Prefix(Entity __instance, double ___m_NextAttack, out State __state)
        {
            __state = default;
            if (!(__instance is Hourglass) || !Battle.Active) return;
            __state.On = true;
            __state.NextBefore = ___m_NextAttack;
            __state.Hits = Stats.Battle.Hits;
            __state.Kills = Stats.Battle.Kills;
            __state.T = Time.time;
            Active = __instance;
            AttackCount = -1;
            Attacked = false;
        }

        static void Postfix(Entity __instance, double ___m_NextAttack, State __state)
        {
            if (!__state.On) return;
            Active = null;
            try
            {
                if (!Attacked) return;
                if (_battle != Battle.Id) { _battle = Battle.Id; _logged = 0; _lastT = -1f; }
                float t = __state.T;
                float since = _lastT >= 0 ? t - _lastT : -1f;
                _lastT = t;
                if (++_logged > 200) return;
                double delay = __instance.PlayData != null ? __instance.PlayData.attackDelay : -1;
                new J("hg_attack")
                    .I("n", _logged)
                    .S("plot", Snapshot.AreaName(__instance))
                    .D("battleT", Battle.StartTime >= 0 ? t - Battle.StartTime : -1)
                    .D("sinceLast", since)
                    .D("delay", delay)
                    .D("lateBy", t - __state.NextBefore)
                    .I("attackCount", AttackCount)
                    .D("nextIn", ___m_NextAttack - t)
                    .D("dt", Time.deltaTime)
                    .D("timeScale", Time.timeScale)
                    .D("fps", TruePopup.Fps)
                    .I("hits", Stats.Battle.Hits - __state.Hits)
                    .I("kills", Stats.Battle.Kills - __state.Kills)
                    .Write();
            }
            catch (Exception e) { Plugin.Once("hgAttackLog", e); }
        }
    }

    [HarmonyPatch(typeof(Entity), "CalculateNextAttack")]
    internal static class P_HourglassNextAttack
    {
        static void Postfix(Entity __instance, bool catchUp, ValueTuple<int, double> __result)
        {
            if (catchUp && ReferenceEquals(__instance, P_HourglassAttackCaller.Active))
            {
                P_HourglassAttackCaller.AttackCount = __result.Item1;
                P_HourglassAttackCaller.Attacked = true;
            }
        }
    }
}
