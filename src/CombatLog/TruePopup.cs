using System;
using System.Text.RegularExpressions;
using Core;
using Core.Entities;
using Core.Kingdoms;
using Core.Popups;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NineKingsCombatLog
{
    /// <summary>
    /// Display only: rewrites the plot popup's stat numbers to what combat actually uses.
    /// Rules (see the 9kings docs, combat-caps-technical.md):
    ///  - every hit is clamped to StrengthCap (1e9) by the receiver, unless it is +Infinity;
    ///  - combat max HP is clamped to HPCap (1e9) per unit or bundle, except Reactor troops (caps disabled);
    ///  - buildings never lose HP;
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

        static readonly Regex FirstValue = new Regex("<color=#[0-9A-Fa-f]{6,8}>.*?</color>", RegexOptions.Singleline);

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

        static string N(double v)
        {
            if (double.IsPositiveInfinity(v)) return "Infinity";
            if (double.IsNaN(v)) return "NaN";
            double a = Math.Abs(v);
            if (a >= 1e6) return v.ToString("0.##E+0", System.Globalization.CultureInfo.InvariantCulture);
            if (a >= 100) return v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        static void Set(TMP_Text t, string hex, string real, string tag = null)
        {
            if (t == null) return;
            string val = "<color=#" + hex + ">" + real + (string.IsNullOrEmpty(tag) ? "" : " (" + tag + ")") + "</color>";
            string text = t.text ?? "";
            t.text = FirstValue.IsMatch(text) ? FirstValue.Replace(text, val.Replace("$", "$$"), 1) : text + " " + val;
        }

        enum Kind { Troop, Reactor, Hourglass, Building, Castle }

        public static void Apply(TerrainPopup popup, TerrainPopup.CreationArgs args)
        {
            var area = LastArea;
            if (area == null || area.Placed == null || (object)args.cardType != (object)area.Placed) return;

            Entity first = null;
            try { first = area.GetFirstAlive(); } catch { }
            Kind kind;
            if (first is Reactor) kind = Kind.Reactor;
            else if (first is Hourglass) kind = Kind.Hourglass;
            else if (area.IsCastle || first is CastleBase) kind = Kind.Castle;
            else if (first is Building || (first == null && !area.IsTroop)) kind = Kind.Building;
            else kind = Kind.Troop;

            var tr = Traverse.Create(popup);
            string hex = ColorUtility.ToHtmlStringRGB(args.tooltipHighlightColor);
            double strengthCap = Opt("StrengthCap", 1e9);
            double hpCap = Opt("HPCap", 1e9);
            double walkCap = Opt("WalkSpeedCap", double.MaxValue);
            double upf = Math.Max(1, Opt("EntityUpdatesPerFrame", 700));
            int bundle = 1;
            try { if (first is Troop t0) bundle = t0.clusterSize + 1; } catch { }

            // Health: per unit, after the cap (bundle cap shared by the bundle). Reactor troops: no cap.
            var hpText = tr.Field("m_Health").GetValue<TMP_Text>();
            if (hpText != null)
            {
                double shown = args.health;
                if (kind == Kind.Reactor) Set(hpText, hex, N(Math.Min(SafeSat(shown), 1e300)));
                else if (kind == Kind.Troop)
                {
                    bool capped = shown * bundle > hpCap;
                    Set(hpText, hex, N(Math.Min(shown * bundle, hpCap) / bundle), capped ? "MAX" : null);
                }
            }

            // Damage per hit, after the receiver's cap. Troop bundles hit as one.
            var atkText = tr.Field("m_Attack").GetValue<TMP_Text>();
            if (atkText != null)
            {
                double shown = args.attackStrength;
                if (double.IsPositiveInfinity(shown)) Set(atkText, hex, "Infinity");
                else
                {
                    double raw = shown * (kind == Kind.Troop ? bundle : 1);
                    Set(atkText, hex, N(Math.Min(raw, strengthCap)), raw >= strengthCap ? "MAX" : null);
                }
            }

            // Hits per game second: type cap, double advance, frame rate, game speed, troop update budget.
            var spdText = tr.Field("m_AttackSpeed").GetValue<TMP_Text>();
            if (spdText != null && args.attackSpeed > 0)
            {
                double shown = args.attackSpeed;
                double cap = kind == Kind.Troop ? 31 : kind == Kind.Hourglass ? 9 : kind == Kind.Reactor ? double.PositiveInfinity : 51;
                double nominal = Math.Min(shown, cap);
                float ts = Mathf.Max(Time.timeScale, 0.01f);
                double perFrameGame = Math.Max(Fps, 1) / ts;
                int n = 0;
                try { n = Wave.Entities?.Count ?? 0; } catch { }
                double eff;
                if (kind == Kind.Castle) eff = Math.Min(nominal, perFrameGame);
                else
                {
                    bool troopUpdates = kind == Kind.Troop || kind == Kind.Reactor;
                    double every = troopUpdates ? Math.Max(1, Math.Ceiling(n / upf)) : 1;
                    eff = Math.Min(nominal / 2.2, perFrameGame / every);
                }
                Set(spdText, hex, N(eff));
            }

            // Move speed after the walk cap. Reactor troops: no cap; above float max their positions break.
            var mvText = tr.Field("m_MoveSpeed").GetValue<TMP_Text>();
            if (mvText != null && args.moveSpeed > 0)
            {
                double shown = args.moveSpeed;
                if (kind == Kind.Reactor && shown > 3.4028234663852886E+38) Set(mvText, "FF6060", "NaN", "BROKEN");
                else if (kind == Kind.Troop) Set(mvText, hex, N(Math.Min(shown, walkCap)), shown > walkCap ? "MAX" : null);
            }

            // Reactor rays: troops alive are capped at 999, shared by every Reactor.
            var prText = tr.Field("m_Projectiles").GetValue<TMP_Text>();
            if (prText != null && kind == Kind.Reactor)
            {
                int alive = 0;
                try { alive = Reactor.SpawnedTroops; } catch { }
                Set(prText, hex, args.projectiles.ToString(), alive + "/999 alive");
            }
        }

        static double SafeSat(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 1e300 : v;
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
            if (!Plugin.RealPopupStats.Value) return;
            try { TruePopup.Apply(__instance, args); }
            catch (Exception e) { Plugin.Once("truePopup", e); }
        }
    }
}
