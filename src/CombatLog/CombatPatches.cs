using System;
using System.Collections.Generic;
using Core;
using Core.Entities;
using Core.Kingdoms;
using HarmonyLib;
using StalemateSystem;
using UnityEngine;

namespace NineKingsCombatLog
{
    // All patches here only read state. None changes arguments, return values or game state.

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.EnableCombat))]
    internal static class P_EnableCombat
    {
        static void Postfix(bool combatOn)
        {
            if (Wave.Data == null || Wave.Data.IsMultiplayer) return;
            if (combatOn) Battle.Begin();
            else Battle.End("combat_off");
        }
    }

    [HarmonyPatch(typeof(StalemateManager), "OnEnableStalemate")]
    internal static class P_StalemateOn
    {
        static void Postfix()
        {
            Battle.StalemateStart = Time.time;
            var j = new J("stalemate_start");
            Battle.WriteContext(j);
            j.Write();
            Battle.LastStalemateSnapshot = Time.time;
            Snapshot.Take("stalemate_start");
        }
    }

    [HarmonyPatch(typeof(StalemateManager), "OnDisableStalemate")]
    internal static class P_StalemateOff
    {
        static void Prefix()
        {
            // Called on every combat-off too; only log a real stop of an active stalemate.
            if (Wave.Data == null || !Wave.Data.StalemateActive) return;
            Battle.StalemateStop = Time.time;
            var j = new J("stalemate_stop");
            Battle.WriteContext(j);
            j.Write();
        }
    }

    /// <summary>One line per stalemate tick: who was on the list and what the tick did to them.</summary>
    [HarmonyPatch(typeof(StalemateManager), "Damage")]
    internal static class P_StalemateTick
    {
        public static bool InTick;
        public static int Targets, TargetsA, TargetsE, Immune, CoatBlocked, NoChange, Killed, NonFinite;
        public static double HpRemovedA, HpRemovedE, MaxHpE = -1, MaxHpA = -1;
        public static readonly Dictionary<string, int> NoChangeByClass = new Dictionary<string, int>();

        static void Prefix()
        {
            InTick = true;
            Targets = TargetsA = TargetsE = Immune = CoatBlocked = NoChange = Killed = NonFinite = 0;
            HpRemovedA = HpRemovedE = 0;
            MaxHpE = MaxHpA = -1;
            NoChangeByClass.Clear();
        }

        static void Postfix()
        {
            InTick = false;
            Stats.Sec.StalemateTicks++;
            Stats.Battle.StalemateTicks++;
            var j = new J("stalemate_tick").I("battle", Battle.Id).D("battleT", Time.time - Battle.StartTime)
                .I("listCount", Wave.Entities?.Count ?? -1)
                .I("targets", Targets).I("targetsA", TargetsA).I("targetsE", TargetsE).I("immune", Immune).I("coat", CoatBlocked)
                .I("noChange", NoChange).I("killed", Killed).I("nonFiniteHp", NonFinite)
                .D("hpRemovedA", HpRemovedA).D("hpRemovedE", HpRemovedE).D("maxHpA", MaxHpA).D("maxHpE", MaxHpE)
                .I("AlliesAlive", Wave.AlliesAlive).I("EnemiesAlive", Wave.EnemiesAlive);
            var sb = new System.Text.StringBuilder("{");
            bool first = true;
            foreach (var kv in NoChangeByClass)
            {
                if (!first) sb.Append(',');
                first = false;
                J.Esc(sb, kv.Key);
                sb.Append(':').Append(kv.Value);
            }
            j.R("noChangeByClass", sb.Append('}').ToString());
            j.Write();
        }

        static Exception Finalizer(Exception __exception)
        {
            InTick = false;
            return __exception;
        }
    }

    internal static class Who
    {
        public static string Key(Entity a)
        {
            if (a == null) return "none";
            return a.GetType().Name + (Battle.IsReactorTroop(a as Troop) ? "(reactor)" : "");
        }

        public static string Card(Entity a)
        {
            try { return a != null && a.CardScriptable != null ? a.CardScriptable.name : null; } catch { return null; }
        }
    }

    internal struct HitState
    {
        public double Hp;
        public long Coat;
        public bool Alive;
    }

    /// <summary>Attacks whose hits carry no author, so kills inside them can still be credited.</summary>
    internal static class AttackSource
    {
        static readonly System.Collections.Generic.List<Entity> Stack = new System.Collections.Generic.List<Entity>();
        static readonly System.Collections.Generic.List<string> Tags = new System.Collections.Generic.List<string>();
        public static Entity Current => Stack.Count > 0 ? Stack[Stack.Count - 1] : null;
        public static string CurrentTag => Tags.Count > 0 ? Tags[Tags.Count - 1] : null;
        public static void Push(Entity e, string tag = null) { Stack.Add(e); Tags.Add(tag); }
        public static void Pop() { if (Stack.Count > 0) { Stack.RemoveAt(Stack.Count - 1); Tags.RemoveAt(Tags.Count - 1); } }
    }

    /// <summary>A dying unit with combustion stacks bursts and hits its own side, with no author: credit whoever applied the combustion.</summary>
    [HarmonyPatch(typeof(Entity), "RunCombustion")]
    internal static class P_RunCombustion
    {
        static void Prefix(Entity ___m_CombustionAuthor) => AttackSource.Push(___m_CombustionAuthor, "combustion");
        static Exception Finalizer(Exception __exception) { AttackSource.Pop(); return __exception; }
    }

    [HarmonyPatch(typeof(Exploder), nameof(Exploder.TriggerExplosion))]
    internal static class P_ExploderTrigger
    {
        static void Prefix(Entity __instance) => AttackSource.Push(__instance);
        static Exception Finalizer(Exception __exception) { AttackSource.Pop(); return __exception; }
    }

    [HarmonyPatch(typeof(Exploder), nameof(Exploder.ExploderAttack))]
    internal static class P_ExploderAttack
    {
        static void Prefix(Entity __instance) => AttackSource.Push(__instance);
        static Exception Finalizer(Exception __exception) { AttackSource.Pop(); return __exception; }
    }

    /// <summary>Base damage pipeline. Overrides that never call it (Ghost, Sporeling, Building, CastleBase) are counted separately.</summary>
    [HarmonyPatch(typeof(Entity), nameof(Entity.Damage))]
    internal static class P_EntityDamage
    {
        public static double StrengthCap = 1e9;

        // Hits in progress (Damage can nest, e.g. explosions), so a death inside a hit knows who dealt it.
        internal static readonly System.Collections.Generic.List<Entity> Authors = new System.Collections.Generic.List<Entity>();
        internal static readonly System.Collections.Generic.List<string> AuthorTags = new System.Collections.Generic.List<string>();

        static void Prefix(Entity __instance, Entity author, HitEffectColor? hitEffectCustomColor, out HitState __state)
        {
            // Some attacks (Hourglass blast, Exploder explosion and self-destruct) pass no author: use the attack in progress.
            Authors.Add(author ?? AttackSource.Current);
            // Poison (venom) and freeze ticks have no author and no record of who applied them: label them by type.
            string dot = author == null && AttackSource.Current == null && hitEffectCustomColor.HasValue
                ? (hitEffectCustomColor.Value == HitEffectColor.Poison ? "venom" : hitEffectCustomColor.Value == HitEffectColor.Freeze ? "freeze" : null) : null;
            AuthorTags.Add(author == null ? (AttackSource.CurrentTag ?? dot) : null);
            __state.Hp = __instance.CurrentHP;
            __state.Coat = __instance.PlayData != null ? __instance.PlayData.steelCoatPower : 0;
            __state.Alive = (__instance._data.flags & (TroopJobFlags.IsAlive | TroopJobFlags.Disposed)) == TroopJobFlags.IsAlive;
        }

        static void Postfix(Entity __instance, double damage, bool critical, Entity author, double __result, HitState __state)
        {
            if (author == null) author = AttackSource.Current;
            try
            {
                bool enemy = __instance.IsEnemy;
                double hp = __instance.CurrentHP;
                double removed = __state.Hp - hp;
                long coat = __instance.PlayData != null ? __instance.PlayData.steelCoatPower : 0;
                bool coatUsed = coat < __state.Coat;
                bool killed = __state.Alive && hp == 0.0;
                bool nonFinite = double.IsNaN(hp) || double.IsInfinity(hp);
                bool capped = damage > StrengthCap && !double.IsPositiveInfinity(damage);

                var s = Stats.Sec; var b = Stats.Battle;
                s.Hits++; b.Hits++;
                if (enemy) { s.HitsOnEnemies++; b.HitsOnEnemies++; s.HpRemovedEnemies += removed > 0 ? removed : 0; b.HpRemovedEnemies += removed > 0 ? removed : 0; }
                else { s.HitsOnAllies++; b.HitsOnAllies++; s.HpRemovedAllies += removed > 0 ? removed : 0; b.HpRemovedAllies += removed > 0 ? removed : 0; }
                if (capped) { s.HitsCapped++; b.HitsCapped++; }
                if (coatUsed) { s.HitsCoatBlocked++; b.HitsCoatBlocked++; }
                if (__result > 0 && removed == 0 && !coatUsed) { s.HitsNoHpChange++; b.HitsNoHpChange++; }
                if (killed) { s.Kills++; b.Kills++; }
                if (nonFinite) { s.NonFiniteHpAfterHit++; b.NonFiniteHpAfterHit++; }

                if (P_StalemateTick.InTick)
                {
                    P_StalemateTick.Targets++;
                    if (enemy) { P_StalemateTick.TargetsE++; P_StalemateTick.HpRemovedE += removed; if (__state.Hp > P_StalemateTick.MaxHpE) P_StalemateTick.MaxHpE = __state.Hp; }
                    else { P_StalemateTick.TargetsA++; P_StalemateTick.HpRemovedA += removed; if (__state.Hp > P_StalemateTick.MaxHpA) P_StalemateTick.MaxHpA = __state.Hp; }
                    if (__result < 0) P_StalemateTick.Immune++;
                    if (coatUsed) P_StalemateTick.CoatBlocked++;
                    if (killed) P_StalemateTick.Killed++;
                    if (nonFinite) P_StalemateTick.NonFinite++;
                    if (removed == 0 && !coatUsed)
                    {
                        P_StalemateTick.NoChange++;
                        string k = (enemy ? "E:" : "A:") + __instance.GetType().Name + (Battle.IsReactorTroop(__instance as Troop) ? "(reactor)" : "");
                        P_StalemateTick.NoChangeByClass.TryGetValue(k, out int n);
                        P_StalemateTick.NoChangeByClass[k] = n + 1;
                    }
                }

                if (__instance is PlayerBaseTarget) CastleHit(__instance, damage, critical, author, __result, __state.Hp, hp, removed, coatUsed);

                if (Plugin.VerboseHits.Value)
                {
                    new J("hit").I("id", Snapshot.Id(__instance)).S("cls", __instance.GetType().Name).B("enemy", enemy)
                        .D("raw", damage).D("hpBefore", __state.Hp).D("hpAfter", hp).D("ret", __result)
                        .B("coat", coatUsed).S("author", author != null ? author.GetType().Name : null).B("tick", P_StalemateTick.InTick).Write();
                }
            }
            catch (Exception e) { Plugin.Once("dmg", e); }
        }

        /// <summary>The castle is a hidden PlayerBaseTarget troop; every hit on it passes through Entity.Damage.</summary>
        static void CastleHit(Entity castle, double damage, bool critical, Entity author, double ret, double hpBefore, double hpAfter, double removed, bool coatUsed)
        {
            string key = Who.Key(author);
            double dealt = removed > 0 ? removed : 0;
            var s = Stats.Sec; var b = Stats.Battle;
            s.CastleHits++; b.CastleHits++; s.CastleDamage += dealt; b.CastleDamage += dealt;
            b.CastleHitsBy.TryGetValue(key, out long n); b.CastleHitsBy[key] = n + 1;
            b.CastleDamageBy.TryGetValue(key, out double d); b.CastleDamageBy[key] = d + dealt;
            bool lethal = hpBefore > 0 && hpAfter <= 0;
            // First 200 hits per battle in full, and always the killing blow.
            if (b.CastleHits <= 200 || lethal)
            {
                double maxHp = castle.PlayData != null ? castle.PlayData.maxHP : double.NaN;
                new J("castle_hit").I("battle", Battle.Id).D("battleT", Time.time - Battle.StartTime).B("enemyCastle", castle.IsEnemy)
                    .D("raw", damage).B("crit", critical).D("ret", ret).D("hpBefore", hpBefore).D("hpAfter", hpAfter).D("maxHp", maxHp)
                    .B("coat", coatUsed).B("lethal", lethal).I("n", b.CastleHits)
                    .S("by", key).S("byCard", Who.Card(author)).S("byPlot", Snapshot.AreaName(author))
                    .B("byEnemy", author != null && author.IsEnemy).B("byPosFinite", author == null || Snapshot.Finite(author.Position))
                    .I("byId", Snapshot.Id(author)).Write();
            }
        }

        static Exception Finalizer(Exception __exception)
        {
            if (Authors.Count > 0) Authors.RemoveAt(Authors.Count - 1);
            if (AuthorTags.Count > 0) AuthorTags.RemoveAt(AuthorTags.Count - 1);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Ghost), nameof(Ghost.Damage))]
    internal static class P_GhostDamage
    {
        static void Postfix(Ghost __instance)
        {
            Stats.Sec.ImmuneHits++; Stats.Battle.ImmuneHits++;
            if (P_StalemateTick.InTick)
            {
                P_StalemateTick.Targets++;
                P_StalemateTick.Immune++;
                if (__instance.IsEnemy) P_StalemateTick.TargetsE++; else P_StalemateTick.TargetsA++;
                string k = (__instance.IsEnemy ? "E:" : "A:") + "Ghost";
                P_StalemateTick.NoChangeByClass.TryGetValue(k, out int n);
                P_StalemateTick.NoChangeByClass[k] = n + 1;
            }
        }
    }

    [HarmonyPatch(typeof(Sporeling), nameof(Sporeling.Damage))]
    internal static class P_SporelingDamage
    {
        static void Postfix(Sporeling __instance)
        {
            Stats.Sec.ImmuneHits++; Stats.Battle.ImmuneHits++;
            if (P_StalemateTick.InTick)
            {
                P_StalemateTick.Targets++;
                P_StalemateTick.Immune++;
                if (__instance.IsEnemy) P_StalemateTick.TargetsE++; else P_StalemateTick.TargetsA++;
            }
        }
    }

    /// <summary>Every death, with whether it lowered the alive counter.</summary>
    [HarmonyPatch(typeof(Wave), nameof(Wave.DiedEntity))]
    internal static class P_DiedEntity
    {
        static void Prefix(Troop troop, out int __state)
        {
            __state = troop != null && troop.IsEnemy ? Wave.EnemiesAlive : Wave.AlliesAlive;
        }

        static void Postfix(Troop troop, int __state)
        {
            if (troop == null || Wave.Data == null || Wave.Data.IsMultiplayer) return;
            try
            {
                var f = Snapshot.SafeFlags(troop);
                int after = troop.IsEnemy ? Wave.EnemiesAlive : Wave.AlliesAlive;
                bool counted = after != __state;
                Stats.Sec.Deaths++; Stats.Battle.Deaths++;
                if (!counted) { Stats.Sec.DeathsUncounted++; Stats.Battle.DeathsUncounted++; }
                string cls = (troop.IsEnemy ? "E:" : "A:") + troop.GetType().Name;
                Stats.Battle.KillsByClass.TryGetValue(cls, out long n);
                Stats.Battle.KillsByClass[cls] = n + 1;
                // Who killed it: the author of the hit in progress, else the call path into DiedEntity.
                bool posFinite = Snapshot.Finite(troop.Position);
                var authors = P_EntityDamage.Authors;
                bool viaHit = authors.Count > 0;
                Entity a = viaHit ? authors[authors.Count - 1] : null;
                string killer = null, kCard = null, kPlot = null, path = null;
                bool kReactor = false, kFinite = true;
                if (a != null)
                {
                    kReactor = Battle.IsReactorTroop(a as Troop);
                    string tag = P_EntityDamage.AuthorTags.Count > 0 ? P_EntityDamage.AuthorTags[P_EntityDamage.AuthorTags.Count - 1] : null;
                    killer = tag != null ? a.GetType().Name + "(" + tag + ")"
                        : ReferenceEquals(a, troop) ? "self-destruct:" + a.GetType().Name : a.GetType().Name + (kReactor ? "(reactor)" : "");
                    kCard = a.CardScriptable != null ? a.CardScriptable.name : null;
                    kPlot = Snapshot.AreaName(a);
                    kFinite = Snapshot.Finite(a.Position);
                }
                else
                {
                    path = CallPath();
                    string tag = P_EntityDamage.AuthorTags.Count > 0 ? P_EntityDamage.AuthorTags[P_EntityDamage.AuthorTags.Count - 1] : null;
                    killer = viaHit ? (tag == "venom" || tag == "freeze" ? tag + " tick" : tag != null ? tag + ":unknown-author" : "hit:no-author") : "path:" + path;
                }
                if (troop.IsEnemy)
                {
                    string key = killer ?? "?";
                    Stats.Battle.EnemyKillers.TryGetValue(key, out long kc);
                    Stats.Battle.EnemyKillers[key] = kc + 1;
                    if (!posFinite)
                    {
                        Stats.Battle.NonFiniteEnemyKillers.TryGetValue(key, out long kn);
                        Stats.Battle.NonFiniteEnemyKillers[key] = kn + 1;
                    }
                }
                // Log every enemy death, and ally deaths individually only when few (reactor troops can be thousands).
                if (troop.IsEnemy || Stats.Battle.Deaths < 2000 || !counted)
                {
                    new J("death").I("battle", Battle.Id).D("battleT", Time.time - Battle.StartTime).I("id", Snapshot.Id(troop))
                        .S("cls", troop.GetType().Name).S("card", troop.CardScriptable != null ? troop.CardScriptable.name : null)
                        .B("enemy", troop.IsEnemy).B("reactorTroop", Battle.IsReactorTroop(troop)).I("cluster", troop.clusterSize)
                        .S("flags", Snapshot.Flags(f)).I("aliveBefore", __state).I("aliveAfter", after).B("counted", counted)
                        .V("pos", troop.Position).B("posFinite", posFinite)
                        .B("viaHit", viaHit).S("killer", killer).S("killerCard", kCard).S("killerPlot", kPlot)
                        .B("killerReactorTroop", kReactor).B("killerPosFinite", kFinite).S("path", path).Write();
                }
            }
            catch (Exception e) { Plugin.Once("died", e); }
        }

        static readonly System.Collections.Generic.Dictionary<string, string> PathCache = new System.Collections.Generic.Dictionary<string, string>();

        /// <summary>The game methods above DiedEntity (Troop.OnDeath, Entity.Die, ...), first five, skipping this plugin and Harmony.</summary>
        static string CallPath()
        {
            try
            {
                var frames = new System.Diagnostics.StackTrace(2, false).GetFrames();
                var sb = new System.Text.StringBuilder();
                int n = 0;
                if (frames != null)
                    foreach (var fr in frames)
                    {
                        var m = fr.GetMethod();
                        if (m == null) continue;
                        string t = m.DeclaringType != null ? m.DeclaringType.Name : "?";
                        string ns = m.DeclaringType != null ? m.DeclaringType.Namespace ?? "" : "";
                        if (ns.StartsWith("NineKingsCombatLog") || ns.StartsWith("HarmonyLib") || t == "Wave" && m.Name.Contains("DiedEntity")) continue;
                        string name = m.Name;
                        int i = name.IndexOf("DMD<"); // patched methods: "DMD<Type::Method>"
                        if (i >= 0) { name = name.Substring(i + 4).TrimEnd('>'); t = ""; }
                        if (sb.Length > 0) sb.Append('<');
                        sb.Append(t.Length > 0 ? t + "." + name : name);
                        if (++n >= 8) break;
                    }
                string key = sb.ToString();
                if (!PathCache.TryGetValue(key, out var cached)) { PathCache[key] = key; cached = key; }
                return cached;
            }
            catch { return "?"; }
        }
    }

    [HarmonyPatch(typeof(Reactor), "Attack")]
    internal static class P_ReactorAttack
    {
        public static bool InAttack;
        public static readonly List<Troop> Spawned = new List<Troop>();

        static void Prefix(Reactor __instance, out int __state)
        {
            __state = Reactor.SpawnedTroops;
            InAttack = true;
            Spawned.Clear();
        }

        static void Postfix(Reactor __instance, int __state)
        {
            InAttack = false;
            try
            {
                long rays = __instance.GetProjectiles();
                int spawned = Spawned.Count;
                var s = Stats.Sec; var b = Stats.Battle;
                s.ReactorAttacks++; b.ReactorAttacks++;
                if (spawned > 0 || rays > 0)
                {
                    s.ReactorRays += rays; b.ReactorRays += rays;
                    s.ReactorSpawned += spawned; b.ReactorSpawned += spawned;
                    long skipped = Math.Max(0, rays - spawned);
                    s.ReactorSkippedAtCap += skipped; b.ReactorSkippedAtCap += skipped;
                }
                if (Reactor.SpawnedTroops > Battle.MaxReactorSpawned) Battle.MaxReactorSpawned = Reactor.SpawnedTroops;
                foreach (var t in Spawned) Battle.MarkReactorTroop(t);

                if (!Battle.ReactorSampleLogged && spawned > 0)
                {
                    Battle.ReactorSampleLogged = true;
                    var t = Spawned[0];
                    var pd = t.PlayData;
                    double jobSpeed = t._data.speed;
                    try { jobSpeed = t.Data.speed; } catch { }
                    new J("reactor_troop_sample").I("battle", Battle.Id).I("id", Snapshot.Id(t)).S("cls", t.GetType().Name)
                        .B("enemy", t.IsEnemy).S("flags", Snapshot.Flags(Snapshot.SafeFlags(t)))
                        .D("hp", t.CurrentHP).D("maxHp", pd?.maxHP ?? double.NaN).D("walk", pd?.walkSpeed ?? double.NaN)
                        .D("jobSpeed", jobSpeed).B("speedAboveFloatMax", jobSpeed > Snapshot.FloatMax)
                        .D("atkDelay", pd?.attackDelay ?? double.NaN).D("atk", pd?.attackStrength ?? double.NaN)
                        .I("coat", pd?.steelCoatPower ?? -1).I("carnage", pd?.explosionPower ?? -1)
                        .V("pos", t.Position).I("spawnedBefore", __state).I("spawnedAfter", Reactor.SpawnedTroops).I("rays", rays)
                        .Write();
                }
            }
            catch (Exception e) { Plugin.Once("reactor", e); }
        }

        static Exception Finalizer(Exception __exception)
        {
            InAttack = false;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Troop), nameof(Troop.SpawnInBattle))]
    internal static class P_SpawnInBattle
    {
        static void Postfix(Troop __result)
        {
            if (P_ReactorAttack.InAttack && __result != null) P_ReactorAttack.Spawned.Add(__result);
        }
    }

    [HarmonyPatch(typeof(Hourglass), "Attack")]
    internal static class P_HourglassAttack
    {
        static void Prefix(Entity __instance)
        {
            Stats.Sec.HourglassPulses++; Stats.Battle.HourglassPulses++;
            AttackSource.Push(__instance); // its blast hits carry no author
        }
        static Exception Finalizer(Exception __exception) { AttackSource.Pop(); return __exception; }
    }

    [HarmonyPatch(typeof(CastleBase), nameof(CastleBase.StartCastleAttack))]
    internal static class P_CastleAttack
    {
        static void Prefix(CastleBase __instance)
        {
            Stats.Sec.CastleFires++; Stats.Battle.CastleFires++;
            AttackSource.Push(__instance); // castle shots carry no author
        }
        static Exception Finalizer(Exception __exception) { AttackSource.Pop(); return __exception; }
    }

    [HarmonyPatch(typeof(WarlordManager), "Attack")]
    internal static class P_WarlordAttack
    {
        static void Prefix()
        {
            Stats.Sec.WarlordFires++; Stats.Battle.WarlordFires++;
        }
    }

    /// <summary>Which attack holds a base's single attack slot this wave.</summary>
    [HarmonyPatch(typeof(PlayerBase), nameof(PlayerBase.SetupAttack))]
    internal static class P_SetupAttack
    {
        static void Postfix(PlayerBase __instance, double attackDelay, Action<Vector3> attackFunction)
        {
            try
            {
                bool mpEnemyBase = Traverse.Create(__instance).Field("_multiplayerEnemyBase").GetValue<bool>();
                new J("base_setup_attack").I("battle", Battle.Id).B("mpEnemyBase", mpEnemyBase)
                    .S("fn", attackFunction?.Method != null ? attackFunction.Method.DeclaringType?.Name + "." + attackFunction.Method.Name : null)
                    .S("target", attackFunction?.Target?.GetType().Name).D("delay", attackDelay).Write();
            }
            catch (Exception e) { Plugin.Once("setupAttack", e); }
        }
    }

    [HarmonyPatch(typeof(PlayerBase), nameof(PlayerBase.ReceivedLethalDamage))]
    internal static class P_LethalDamage
    {
        static void Prefix()
        {
            var j = new J("base_lethal_damage");
            Battle.WriteContext(j);
            j.Write();
        }
    }

    [HarmonyPatch(typeof(Wave), nameof(Wave.CompleteWave))]
    internal static class P_CompleteWave
    {
        static void Prefix()
        {
            if (Wave.Data == null || Wave.Data.IsMultiplayer || !Battle.Active) return;
            var j = new J("complete_wave");
            Battle.WriteContext(j);
            j.Write();
        }
    }

    [HarmonyPatch(typeof(Game), nameof(Game.UpdateSpeed))]
    internal static class P_UpdateSpeed
    {
        static float _last = -1f;

        static void Postfix()
        {
            if (Mathf.Approximately(Time.timeScale, _last)) return;
            _last = Time.timeScale;
            new J("time_scale").I("battle", Battle.Id).D("timeScale", Time.timeScale).Write();
        }
    }

    [HarmonyPatch(typeof(Gameplay.GameplayManager), nameof(Gameplay.GameplayManager.ApplySettings))]
    internal static class P_ApplySettings
    {
        static void Postfix()
        {
            var j = new J("settings");
            Battle.WriteSettings(j);
            j.Write();
        }
    }
}
