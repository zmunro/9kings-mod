using System;
using System.Collections.Generic;
using System.Text;
using Core;
using Core.Entities;
using Gameplay;
using UnityEngine;

namespace NineKingsCombatLog
{
    internal static class Snapshot
    {
        private static int _snapId;
        public const double FloatMax = 3.4028234663852886E+38;

        public static string Flags(TroopJobFlags f)
        {
            var sb = new StringBuilder();
            foreach (TroopJobFlags v in Enum.GetValues(typeof(TroopJobFlags)))
            {
                if (v != TroopJobFlags.None && (f & v) == v)
                {
                    if (sb.Length > 0) sb.Append('|');
                    sb.Append(v.ToString());
                }
            }
            return sb.ToString();
        }

        public static bool Finite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        public static TroopJobFlags SafeFlags(Entity e)
        {
            try { return e.Data.flags; } catch { return e._data.flags; }
        }

        /// <summary>Whether DiedEntity would decrement the side's alive count for this troop.</summary>
        public static bool CountedOnDeath(TroopJobFlags f) =>
            (f & (TroopJobFlags.IgnoredByEnemies | TroopJobFlags.InvisibleForEnemies)) == 0;

        public static string Immunity(Entity e, TroopJobFlags f)
        {
            if (e is Ghost) return "Ghost";
            if (e is Sporeling) return "Sporeling";
            if ((f & TroopJobFlags.InvisibleForEnemies) != 0) return "Invisible";
            return null;
        }

        public static long Id(Entity e) => e == null ? 0 : e._data.id;

        /// <summary>Same rule as the game's nearest/random target pickers: in the job list, alive, not ignored/invisible/disposed.</summary>
        public static bool Targetable(Troop t, TroopJobFlags f) =>
            t.indexInTroopsList != -1 && (f & (TroopJobFlags.IsAlive | TroopJobFlags.IgnoredByEnemies | TroopJobFlags.InvisibleForEnemies | TroopJobFlags.Disposed)) == TroopJobFlags.IsAlive;

        public static string AreaName(Entity e)
        {
            try { return e.Area != null ? e.Area.name : null; } catch { return null; }
        }

        public static void Take(string reason)
        {
            if (Wave.Data == null) return;
            int id = ++_snapId;
            var allies = Wave.Allies != null ? new HashSet<Troop>(Wave.Allies) : new HashSet<Troop>();
            var enemies = Wave.Enemies != null ? new HashSet<Troop>(Wave.Enemies) : new HashSet<Troop>();
            var entities = Wave.Entities != null ? new HashSet<Troop>(Wave.Entities) : new HashSet<Troop>();
            var all = new HashSet<Troop>(entities);
            all.UnionWith(allies);
            all.UnionWith(enemies);

            var begin = new J("snap_begin").I("snap", id).S("reason", reason);
            Battle.WriteContext(begin);
            begin.I("nAllies", allies.Count).I("nEnemies", enemies.Count).I("nEntities", entities.Count).I("nUnion", all.Count)
                 .I("nValid", Wave.ValidTroops?.Count ?? -1).I("reactorSpawned", Reactor.SpawnedTroops);
            begin.Write();

            int liveA = 0, liveE = 0, countedE = 0, countedA = 0, nonFinite = 0, hugeSpeed = 0, idleA = 0, idleE = 0;
            int countedUntargetableE = 0, lockedOnNonFinite = 0;
            foreach (var t in all)
            {
                if (t == null) continue;
                try
                {
                    var f = SafeFlags(t);
                    bool alive = (f & (TroopJobFlags.IsAlive | TroopJobFlags.Disposed)) == TroopJobFlags.IsAlive;
                    var pd = t.PlayData;
                    Vector3 tp = t.transform != null ? t.transform.position : Vector3.zero;
                    double speed = t._data.speed;
                    try { speed = t.Data.speed; } catch { }
                    var j = new J("ent").I("snap", id).I("id", Id(t)).S("cls", t.GetType().Name)
                        .S("card", t.CardScriptable != null ? t.CardScriptable.name : null)
                        .S("name", t.gameObject != null ? t.gameObject.name : null)
                        .B("enemy", t.IsEnemy).B("mpEnemy", t.IsMultiplayerEnemy)
                        .S("flags", Flags(f)).B("alive", alive)
                        .B("onEntities", entities.Contains(t)).B("onAllies", allies.Contains(t)).B("onEnemies", enemies.Contains(t))
                        .I("idx", t.indexInTroopsList)
                        .B("countedOnDeath", CountedOnDeath(f))
                        .S("immune", Immunity(t, f))
                        .B("reactorTroop", Battle.IsReactorTroop(t))
                        .B("boss", t is Boss).B("deathAnim", t.isDeathAnimationPlaying)
                        .D("hp", t.CurrentHP).D("maxHp", pd != null ? pd.maxHP : double.NaN)
                        .I("cluster", t.clusterSize)
                        .I("coat", pd != null ? pd.steelCoatPower : -1)
                        .D("walk", pd != null ? pd.walkSpeed : double.NaN).D("jobSpeed", speed)
                        .D("atkDelay", pd != null ? pd.attackDelay : double.NaN)
                        .D("atk", pd != null ? pd.attackStrength : double.NaN)
                        .V("pos", t.Position).V("tpos", tp)
                        .V("target", (Vector3)t._data.targetPosition)
                        .I("atkId", Id(t.m_AttackEntity))
                        .S("atkCls", t.m_AttackEntity != null ? t.m_AttackEntity.GetType().Name : null)
                        .B("atkPosFinite", t.m_AttackEntity == null || Finite(t.m_AttackEntity.Position))
                        .B("posFinite", Finite(t.Position) && Finite(tp))
                        .B("targetable", Targetable(t, f))
                        .B("randomPicker", t is Thief || t is Elf)
                        .S("plot", AreaName(t));
                    j.Write();

                    if (alive)
                    {
                        if (t.m_AttackEntity != null && !Finite(t.m_AttackEntity.Position)) lockedOnNonFinite++;
                        if (t.IsEnemy && !(t is Sporeling) && (!Targetable(t, f) || !Finite(t.Position))) countedUntargetableE++;
                        if (t.IsEnemy) { liveE++; if (CountedOnDeath(f) && !(t is Sporeling)) countedE++; if ((f & TroopJobFlags.HasAttackEntity) == 0) idleE++; }
                        else { liveA++; if (CountedOnDeath(f) && !(t is Sporeling)) countedA += 1 + t.clusterSize; if ((f & TroopJobFlags.HasAttackEntity) == 0) idleA++; }
                        if (!Finite(t.Position) || !Finite(tp)) nonFinite++;
                        if (speed > FloatMax) hugeSpeed++;
                    }
                }
                catch (Exception e)
                {
                    new J("ent_error").I("snap", id).S("err", e.GetType().Name + ": " + e.Message).Write();
                }
            }

            Battle.WriteReactors(id);

            new J("snap_end").I("snap", id)
                .I("liveAllies", liveA).I("liveEnemies", liveE).I("countableAllies", countedA).I("countableEnemies", countedE)
                .I("AlliesAlive", Wave.AlliesAlive).I("EnemiesAlive", Wave.EnemiesAlive)
                .I("idleAllies", idleA).I("idleEnemies", idleE)
                .I("nonFinitePos", nonFinite).I("speedAboveFloatMax", hugeSpeed)
                .I("enemiesUnreachable", countedUntargetableE).I("lockedOnNonFiniteTarget", lockedOnNonFinite)
                .Write();
            Log.Flush();
        }
    }
}
