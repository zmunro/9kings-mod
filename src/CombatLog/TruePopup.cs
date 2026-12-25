using System;
using System.Collections.Generic;
using Core;
using Core.Entities;
using Core.Kingdoms;
using Core.Popups;
using HarmonyLib;
using UnityEngine;

namespace NineKingsCombatLog
{
    /// <summary>
    /// Display only. Works out the stats combat actually uses for the hovered plot and hands them to StatCard,
    /// which draws a replacement popup. Rules (see the 9kings docs, combat-caps-technical.md):
    ///  - every hit is clamped to StrengthCap (1e9) by the receiver, unless it is +Infinity;
    ///  - combat max HP is clamped to HPCap (1e9) per unit or bundle, except Reactor troops (caps disabled);
    ///  - attack delay floors: 1/31 s troops, 1/51 s buildings, 1/9 s Hourglass; Reactor troops have none;
    ///  - the scheduler advances twice per attack (about 1/(2.2 d) hits per game second),
    ///    at most one attack per update; troops update every ceil(N / EntityUpdatesPerFrame) frames;
    ///  - castle (base) attacks use a single-advance scheduler, one shot per frame at most;
    ///  - walk speed is clamped to WalkSpeedCap, except Reactor troops; above float max the position becomes NaN.
    /// Nothing here changes game state.
    /// </summary>
    internal static class TruePopup
    {
        public static KingdomArea LastArea;
        public static float Fps = 60f;

        public sealed class Row
        {
            public string Label, Value, Cap;
            public bool Warn;
            public Row(string label, string value, string cap = null, bool warn = false) { Label = label; Value = value; Cap = cap; Warn = warn; }
        }

        public sealed class Ench { public Sprite Icon; public string Name; public int Stacks; }

        public sealed class Model
        {
            public string Title, TypeLabel, Description, Level, Footer;
            public long Count = -1;
            public Sprite Icon;
            public Color Theme, Highlight;
            public readonly List<Row> Rows = new List<Row>();
            public readonly List<Ench> Enchantments = new List<Ench>();
        }

        static double Opt(string name, double fallback)
        {
            try
            {
                var o = Wave.Options;
                if (o == null) return fallback;
                var f = Traverse.Create(o).Field(name);
                if (!f.FieldExists()) return fallback;
                var v = f.GetValue();
                return v == null ? fallback : Convert.ToDouble(v);
            }
            catch { return fallback; }
        }

        public static string N(double v)
        {
            if (double.IsPositiveInfinity(v)) return "Infinity";
            if (double.IsNaN(v)) return "NaN";
            double a = Math.Abs(v);
            if (a >= 1e6) return v.ToString("0.##E+0", System.Globalization.CultureInfo.InvariantCulture);
            if (a >= 100) return v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        enum Kind { Troop, Reactor, Hourglass, Building, Castle }

        static bool Shown(TerrainPopup popup, string field)
        {
            try
            {
                var c = Traverse.Create(popup).Field(field).GetValue<Component>();
                return c != null && c.gameObject.activeSelf;
            }
            catch { return true; }
        }

        public static Model Build(TerrainPopup popup, TerrainPopup.CreationArgs args, KingdomArea area)
        {
            if (area == null || area.Placed == null || (object)args.cardType != (object)area.Placed) return null;

            Entity first = null;
            try { first = area.GetFirstAlive(); } catch { }
            Kind kind;
            if (first is Reactor) kind = Kind.Reactor;
            else if (first is Hourglass) kind = Kind.Hourglass;
            else if (area.IsCastle || first is CastleBase) kind = Kind.Castle;
            else if (first is Building || (first == null && !area.IsTroop)) kind = Kind.Building;
            else kind = Kind.Troop;

            double strengthCap = Opt("StrengthCap", 1e9);
            double hpCap = Opt("HPCap", 1e9);
            double walkCap = Opt("WalkSpeedCap", double.MaxValue);
            double upf = Math.Max(1, Opt("EntityUpdatesPerFrame", 700));
            int bundle = 1;
            try { if (first is Troop t0) bundle = t0.clusterSize + 1; } catch { }

            var m = new Model
            {
                Title = args.cardName,
                Icon = args.cardIcon,
                Theme = args.themeColor,
                Highlight = args.tooltipHighlightColor,
                Description = args.cardDescription,
                TypeLabel = kind == Kind.Troop ? "Troop" : kind == Kind.Reactor ? "Reactor" : kind == Kind.Castle ? "Castle" : "Building",
                Count = kind == Kind.Troop ? args.entityCount : -1,
                Level = "Level " + args.level + (args.regressionCount != 0 ? "  (" + (args.regressionCount > 0 ? "+" : "") + args.regressionCount + ")" : "")
            };

            // Health: per unit, after the cap (shared by the bundle). Buildings never lose HP.
            if (Shown(popup, "m_Health") && kind != Kind.Building && kind != Kind.Castle)
            {
                double shown = args.health;
                if (kind == Kind.Reactor) m.Rows.Add(new Row("HP / troop", N(Math.Min(Sat(shown), 1e300)), "no cap"));
                else
                {
                    bool capped = shown * bundle >= hpCap;
                    m.Rows.Add(new Row(bundle > 1 ? "HP / unit (x" + bundle + ")" : "HP / unit", N(Math.Min(shown * bundle, hpCap) / bundle), N(hpCap / bundle), capped));
                }
            }

            // Damage per hit, after the receiver's cap. Troop bundles hit as one.
            double rawHit = 0;
            if (Shown(popup, "m_Attack"))
            {
                double shown = args.attackStrength;
                if (double.IsPositiveInfinity(shown)) m.Rows.Add(new Row("Damage / hit", "Infinity", "skips cap"));
                else
                {
                    rawHit = shown * (kind == Kind.Troop ? bundle : 1);
                    m.Rows.Add(new Row("Damage / hit", N(Math.Min(rawHit, strengthCap)), N(strengthCap), rawHit >= strengthCap));
                }
            }

            // Hits per game second.
            float ts = Mathf.Max(Time.timeScale, 0.01f);
            int units = 0;
            try { units = Wave.Entities?.Count ?? 0; } catch { }
            if (Shown(popup, "m_AttackSpeed") && args.attackSpeed > 0)
            {
                double shown = args.attackSpeed;
                double cap = kind == Kind.Troop ? 31 : kind == Kind.Hourglass ? 9 : kind == Kind.Reactor ? double.PositiveInfinity : 51;
                double nominal = Math.Min(shown, cap);
                double perFrameGame = Math.Max(Fps, 1) / ts;
                double eff, limit;
                if (kind == Kind.Castle)
                {
                    limit = Math.Min(cap, perFrameGame);
                    eff = Math.Min(nominal, perFrameGame);
                }
                else
                {
                    bool troopUpdates = kind == Kind.Troop || kind == Kind.Reactor;
                    double every = troopUpdates ? Math.Max(1, Math.Ceiling(units / upf)) : 1;
                    double updates = perFrameGame / every;
                    limit = Math.Min(cap / 2.2, updates);
                    eff = Math.Min(nominal / 2.2, updates);
                }
                m.Rows.Add(new Row("Hits / sec", N(eff), N(limit), eff >= limit * 0.999));
            }

            // Move speed after the walk cap. Reactor troops: no cap; above float max their positions break.
            if (Shown(popup, "m_MoveSpeed") && args.moveSpeed > 0)
            {
                double shown = args.moveSpeed;
                if (kind == Kind.Reactor)
                    m.Rows.Add(shown > 3.4028234663852886E+38 ? new Row("Move speed", "BROKEN", "NaN position", true) : new Row("Move speed", N(shown), "no cap"));
                else if (kind == Kind.Troop)
                    m.Rows.Add(new Row("Move speed", N(Math.Min(shown, walkCap)), N(walkCap), shown >= walkCap));
            }

            // Crit chance and crit hit.
            if (Shown(popup, "m_CriticalChance") && args.critChance01 > 0)
            {
                double cc = Math.Min(args.critChance01, 1);
                m.Rows.Add(new Row("Crit chance", N(cc * 100) + "%", "100%", cc >= 1));
                double mult = args.CriticalDamageMultiplier;
                if (rawHit > 0 && mult > 1 && !double.IsInfinity(rawHit))
                    m.Rows.Add(new Row("Crit hit", N(Math.Min(rawHit * mult, strengthCap)), N(strengthCap), rawHit * mult >= strengthCap));
            }

            // Reactor rays and the shared 999-troop cap.
            if (kind == Kind.Reactor)
            {
                int alive = 0;
                try { alive = Reactor.SpawnedTroops; } catch { }
                m.Rows.Add(new Row("Rays / attack", args.projectiles.ToString()));
                m.Rows.Add(new Row("Troops alive", alive.ToString(), "999", alive >= 999));
            }
            else if (Shown(popup, "m_Projectiles") && args.projectiles > 0)
                m.Rows.Add(new Row("Projectiles", args.projectiles.ToString()));

            if (Shown(popup, "m_EffectStacks") && args.effectStacks > 0)
                m.Rows.Add(new Row("Stacks", args.effectStacks.ToString()));

            if (first != null && (kind == Kind.Troop))
            {
                string range = first.Range == EntityRange.Melee ? "Melee" : first.Range == EntityRange.Range ? "Ranged" : "Support";
                m.Rows.Add(new Row("Attack type", range));
            }

            try
            {
                if (args.cards != null)
                    foreach (var kv in args.cards.GetValues())
                        if (kv.Key != null && kv.Value > 0 && kv.Key.ShowTerrainPopup)
                        {
                            string name = null;
                            try { name = kv.Key.ItemName; } catch { }
                            if (string.IsNullOrEmpty(name)) name = kv.Key.ItemNameString ?? kv.Key.name;
                            m.Enchantments.Add(new Ench { Icon = kv.Key.ItemSprite, Name = name, Stacks = kv.Value });
                        }
            }
            catch { }

            m.Footer = N(Fps) + " fps  ·  x" + N(ts) + " speed  ·  " + units + " units";
            return m;
        }

        static double Sat(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 1e300 : v;
    }

    [HarmonyPatch(typeof(KingdomArea), nameof(KingdomArea.TryGetPopupData))]
    internal static class P_TryGetPopupData
    {
        static void Prefix(KingdomArea __instance) => TruePopup.LastArea = __instance;
    }

    [HarmonyPatch(typeof(TerrainPopup), nameof(TerrainPopup.Rebuild))]
    internal static class P_PopupRebuild
    {
        static void Postfix(TerrainPopup __instance, TerrainPopup.CreationArgs args)
        {
            try { StatCard.OnRebuild(__instance, args); }
            catch (Exception e) { Plugin.Once("statCard", e); }
        }
    }
}
