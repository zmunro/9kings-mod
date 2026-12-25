using System;
using System.Collections.Generic;
using Core;
using Core.Entities;
using Gameplay;
using HarmonyLib;
using UnityEngine;

namespace NineKingsCombatLog
{
    /// <summary>State of the current battle (combat on → combat off).</summary>
    internal static class Battle
    {
        public static int Id;
        public static bool Active;
        public static float StartTime = -1f, StartReal;
        public static float StalemateStart = -1f, StalemateStop = -1f;
        public static float LastStalemateSnapshot = -1f;
        public static int MaxReactorSpawned;
        public static bool ReactorSampleLogged;
        private static readonly HashSet<int> ReactorTroops = new HashSet<int>();

        public static void MarkReactorTroop(Troop t)
        {
            if (t != null) ReactorTroops.Add(t.GetInstanceID());
        }

        public static bool IsReactorTroop(Troop t) => t != null && ReactorTroops.Contains(t.GetInstanceID());
        public static int ReactorTroopCount => ReactorTroops.Count;

        public static string WaveTypeName()
        {
            try { return Wave.GetCurrentWaveType()?.Type.ToString(); } catch { return null; }
        }

        public static string KingName(KingAffection k)
        {
            try { return k?.Scriptable != null ? k.Scriptable.name : k?.Name; } catch { return null; }
        }

        public static void WriteContext(J j)
        {
            var d = Wave.Data;
            j.I("battle", Id);
            if (d == null) return;
            j.I("wave", d.Wave).S("waveType", WaveTypeName()).S("waveKing", KingName(Wave.WaveKing)).S("playerKing", KingName(Wave.PlayerKing))
             .B("mp", d.IsMultiplayer).B("endless", d.EndlessMode).I("endlessCycle", d.EndlessCycle).B("reverse", d.IsReverseWave)
             .B("running", d.Running).B("combatOn", d.CombatOn).B("canAct", d.EntitiesCanAct).B("stalemate", d.StalemateActive)
             .B("enemiesToCastle", d.EnemiesStartedGoingToCastle).B("spawningEnemies", d.SpawningEnemies)
             .I("rainbowCards", d.JackOfRainbowCardsUsed)
             .D("timeScale", Time.timeScale).D("battleT", StartTime >= 0 ? Time.time - StartTime : -1)
             .I("AlliesAlive", Wave.AlliesAlive).I("EnemiesAlive", Wave.EnemiesAlive)
             .I("TotalAllies", Wave.TotalAllies).I("TotalEnemies", Wave.TotalEnemies);
        }

        public static void WriteSettings(J j)
        {
            try
            {
                var s = GameplayManager.settings;
                if (s == null) return;
                j.S("speedSetting", s.Speed.ToString()).B("autoAttack", s.AutoAttackEnabled).B("troopAnimations", s.TroopAnimations)
                 .B("damageIndicators", s.DamageIndicators).B("plotDamageText", s.PlotDamageText).B("battleFxOff", s.DisableBattleFX)
                 .B("enemySlowTime", s.EnableEnemySlowTime).B("skipAnimations", s.SkipAnimations).B("screenShake", s.ScreenShake)
                 .B("blood", s.BloodEnabled);
            }
            catch (Exception e) { j.S("settingsErr", e.Message); }
            j.D("maxDeltaTime", Time.maximumDeltaTime).I("targetFps", Application.targetFrameRate).I("vSync", QualitySettings.vSyncCount)
             .B("runInBackground", Application.runInBackground).B("focused", Application.isFocused)
             .I("screenW", Screen.width).I("screenH", Screen.height).B("fullScreen", Screen.fullScreen).S("fsMode", Screen.fullScreenMode.ToString());
        }

        public static void WriteOptions(J j)
        {
            try
            {
                var o = Wave.Options;
                if (o == null) return;
                var tr = Traverse.Create(o);
                foreach (var name in new[] { "StalemateStart", "StalemateStartMultiplayer", "StalemateTickDelay", "StalemateDamagePercentage",
                                             "HPCap", "StrengthCap", "EnemyHPCap", "EnemyStrengthCap", "EntityUpdatesPerFrame",
                                             "SteelCoatCap", "MaxUnits", "TimeToNextWave", "playerSmiteRayCap", "enemySmiteRayCap" })
                {
                    var f = tr.Field(name);
                    if (!f.FieldExists()) continue;
                    var v = f.GetValue();
                    if (v == null) continue;
                    j.D("opt_" + name, Convert.ToDouble(v));
                }
                j.S("mpVersion", tr.Field("m_MultiplayerVersion").GetValue() as string);
            }
            catch (Exception e) { j.S("optErr", e.Message); }
        }

        public static void Begin()
        {
            Id++;
            Active = true;
            StartTime = Time.time;
            StartReal = Time.realtimeSinceStartup;
            StalemateStart = StalemateStop = LastStalemateSnapshot = -1f;
            MaxReactorSpawned = 0;
            ReactorSampleLogged = false;
            ReactorTroops.Clear();
            Stats.Battle.Reset();
            Stats.Sec.Reset();
            var j = new J("battle_start");
            WriteContext(j);
            WriteSettings(j);
            WriteOptions(j);
            j.I("nEntities", Wave.Entities?.Count ?? -1).I("nAllies", Wave.Allies?.Count ?? -1).I("nEnemies", Wave.Enemies?.Count ?? -1)
             .S("gameVersion", Application.version).S("unity", Application.unityVersion);
            j.Write();
            WriteReactors(0);
            Log.Flush();
        }

        public static void End(string why)
        {
            if (!Active) return;
            try { Panel.BattleEnded(why); } catch (Exception e) { Plugin.Once("panelEnd", e); }
            Active = false;
            string status = null;
            try { status = Wave.GetCurrentWaveType()?.Status.ToString(); } catch { }
            var j = new J("battle_end").S("why", why).S("status", status);
            WriteContext(j);
            j.D("durationGame", Time.time - StartTime).D("durationReal", Time.realtimeSinceStartup - StartReal)
             .D("stalemateStart", StalemateStart >= 0 ? StalemateStart - StartTime : -1)
             .D("stalemateStop", StalemateStop >= 0 ? StalemateStop - StartTime : -1)
             .I("maxReactorSpawned", MaxReactorSpawned).I("reactorTroopsTotal", ReactorTroops.Count);
            Stats.Battle.WriteTo(j);
            j.R("killsByClass", Obj(Stats.Battle.KillsByClass));
            j.R("enemyKillers", Obj(Stats.Battle.EnemyKillers));
            j.R("nonFiniteEnemyKillers", Obj(Stats.Battle.NonFiniteEnemyKillers));
            j.R("castleHitsBy", Obj(Stats.Battle.CastleHitsBy));
            j.R("castleDamageBy", ObjD(Stats.Battle.CastleDamageBy));
            j.Write();
            Log.Flush();
        }

        static string ObjD(System.Collections.Generic.Dictionary<string, double> d)
        {
            var sb = new System.Text.StringBuilder("{");
            bool first = true;
            foreach (var kv in d)
            {
                if (!first) sb.Append(',');
                first = false;
                J.Esc(sb, kv.Key);
                double v = kv.Value;
                sb.Append(':');
                if (double.IsNaN(v) || double.IsInfinity(v)) J.Esc(sb, v.ToString(System.Globalization.CultureInfo.InvariantCulture));
                else sb.Append(v.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            }
            return sb.Append('}').ToString();
        }

        static string Obj(System.Collections.Generic.Dictionary<string, long> d)
        {
            var sb = new System.Text.StringBuilder("{");
            bool first = true;
            foreach (var kv in d)
            {
                if (!first) sb.Append(',');
                first = false;
                J.Esc(sb, kv.Key);
                sb.Append(':').Append(kv.Value);
            }
            return sb.Append('}').ToString();
        }

        /// <summary>One line per Reactor building: its displayed stats are what its troops get.</summary>
        public static void WriteReactors(int snap)
        {
            try
            {
                var reactors = UnityEngine.Object.FindObjectsByType<Reactor>(FindObjectsSortMode.None);
                foreach (var r in reactors)
                {
                    if (r == null) continue;
                    var j = new J("reactor").I("snap", snap).I("battle", Id).I("id", Snapshot.Id(r)).B("enemy", r.IsEnemy).B("mpEnemy", r.IsMultiplayerEnemy)
                        .I("level", r.CardLevel).I("rays", r.GetProjectiles());
                    try
                    {
                        var s = GameSnapshot.StatsSnapshot.CaptureSnapshot(r);
                        j.D("dispHp", s.MaxHP).D("dispAtk", s.Strength).D("dispWalk", s.WalkSpeed).D("dispAtkSpeed", s.AttackSpeed)
                         .D("dispCritMult", s.CritMultiplier).D("dispCritChance", s.CritChance)
                         .B("walkAboveFloatMax", s.WalkSpeed > Snapshot.FloatMax);
                    }
                    catch (Exception e) { j.S("statsErr", e.Message); }
                    var pd = r.PlayData;
                    if (pd != null)
                        j.I("coat", pd.steelCoatPower).I("carnage", pd.explosionPower).D("reinforce", pd.reinforceHealingPercentage).D("atkDelay", pd.attackDelay);
                    j.Write();
                }
            }
            catch (Exception e) { new J("reactor_error").S("err", e.Message).Write(); }
        }
    }
}
