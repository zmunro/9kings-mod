using System.Collections.Generic;

namespace NineKingsCombatLog
{
    /// <summary>Event counts, kept per second and per battle.</summary>
    internal sealed class Counters
    {
        public long Hits, HitsOnAllies, HitsOnEnemies, HitsCapped, HitsCoatBlocked, HitsNoHpChange, Kills, NonFiniteHpAfterHit;
        public long ImmuneHits; // Ghost.Damage (-1) and Sporeling.Damage (0) overrides
        public double HpRemovedAllies, HpRemovedEnemies;
        public long ReactorAttacks, ReactorRays, ReactorSpawned, ReactorSkippedAtCap;
        public long HourglassPulses, CastleFires, WarlordFires;
        public long StalemateTicks, Deaths, DeathsUncounted;
        public long CastleHits, CastleHitsByEnemies; public double CastleDamage, CastleDamageByEnemies;
        public readonly Dictionary<string, long> KillsByClass = new Dictionary<string, long>();
        public readonly Dictionary<string, long> EnemyKillers = new Dictionary<string, long>();
        public readonly Dictionary<string, long> NonFiniteEnemyKillers = new Dictionary<string, long>();
        public readonly Dictionary<string, long> CastleHitsBy = new Dictionary<string, long>();
        public readonly Dictionary<string, double> CastleDamageBy = new Dictionary<string, double>();

        public void Reset()
        {
            Hits = HitsOnAllies = HitsOnEnemies = HitsCapped = HitsCoatBlocked = HitsNoHpChange = Kills = NonFiniteHpAfterHit = 0;
            ImmuneHits = 0;
            HpRemovedAllies = HpRemovedEnemies = 0;
            ReactorAttacks = ReactorRays = ReactorSpawned = ReactorSkippedAtCap = 0;
            HourglassPulses = CastleFires = WarlordFires = 0;
            StalemateTicks = Deaths = DeathsUncounted = 0;
            CastleHits = CastleHitsByEnemies = 0; CastleDamage = CastleDamageByEnemies = 0;
            CastleHitsBy.Clear(); CastleDamageBy.Clear();
            KillsByClass.Clear();
            EnemyKillers.Clear();
            NonFiniteEnemyKillers.Clear();
        }

        public void WriteTo(J j)
        {
            j.I("hits", Hits).I("hitsA", HitsOnAllies).I("hitsE", HitsOnEnemies).I("capped", HitsCapped)
             .I("coat", HitsCoatBlocked).I("noHp", HitsNoHpChange).I("kills", Kills).I("nonFiniteHp", NonFiniteHpAfterHit)
             .I("immune", ImmuneHits).D("hpA", HpRemovedAllies).D("hpE", HpRemovedEnemies)
             .I("rxAtk", ReactorAttacks).I("rxRays", ReactorRays).I("rxSpawn", ReactorSpawned).I("rxSkip", ReactorSkippedAtCap)
             .I("hgPulse", HourglassPulses).I("castle", CastleFires).I("warlord", WarlordFires)
             .I("smTicks", StalemateTicks).I("deaths", Deaths).I("deathsUncounted", DeathsUncounted)
             .I("castleHits", CastleHits).D("castleDmg", CastleDamage);
        }
    }

    internal static class Stats
    {
        public static readonly Counters Sec = new Counters();
        public static readonly Counters Battle = new Counters();
    }
}
