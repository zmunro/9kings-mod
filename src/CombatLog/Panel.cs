using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Core;
using UnityEngine;

namespace NineKingsCombatLog
{
    /// <summary>
    /// In-game panel showing what the logger is collecting. The text is rebuilt once per real second
    /// (from the same numbers as the "sec" line) and at battle end, so drawing it costs almost nothing.
    /// </summary>
    internal static class Panel
    {
        public struct Sample
        {
            public float Fps;
            public int LiveA, LiveE, IdleA, IdleE;
            public int ReactorAlive, ReactorIdle;
            public int NonFiniteA, NonFiniteE, NonFiniteReactor, LockedOnNonFinite, ThiefElf, SpeedAboveFloatMax;
        }

        public static string Body => Battle.Active && _live.Length > 0 ? _live.TrimEnd('\n') : (_last.Length > 0 ? _last.TrimEnd('\n') : "No battle logged yet.");
        private static string _live = "";
        private static string _last = "";
        private static GUIStyle _style;
        private static int _styleSize;
        private static Texture2D _bg;

        public static string N(double v)
        {
            if (double.IsNaN(v)) return "NaN";
            if (double.IsInfinity(v)) return v > 0 ? "Inf" : "-Inf";
            double a = System.Math.Abs(v);
            if (a != 0 && (a >= 1e6 || a < 0.01)) return v.ToString("0.##E+0", CultureInfo.InvariantCulture);
            return v.ToString(a >= 100 ? "0" : "0.##", CultureInfo.InvariantCulture);
        }

        static string Top<T>(Dictionary<string, T> d, int n, System.Func<T, double> val, System.Func<T, string> fmt)
        {
            if (d == null || d.Count == 0) return "none yet";
            return string.Join(", ", d.OrderByDescending(kv => val(kv.Value)).Take(n).Select(kv => kv.Key + " " + fmt(kv.Value)));
        }

        static string Head()
        {
            var d = Wave.Data;
            if (d == null) return "Battle " + Battle.Id;
            return "Battle " + Battle.Id + " | Year " + d.Wave + " " + Battle.WaveTypeName() + " vs " + Battle.KingName(Wave.WaveKing);
        }

        /// <summary>Called once per real second during a battle.</summary>
        public static void Update(Sample s) { _sample = s; _hasSample = true; _live = Build(s, null); }

        private static Sample _sample;
        private static bool _hasSample;

        static string Build(Sample s, string endedWhy)
        {
            bool ended = endedWhy != null;
            var d = Wave.Data;
            var b = Stats.Battle;
            var sec = Stats.Sec;
            float t = Battle.StartTime >= 0 ? Time.time - Battle.StartTime : 0;
            var sb = new StringBuilder();
            sb.Append("<b>").Append(ended ? "Last battle: " : "").Append(Head()).Append("</b>\n");

            string stal;
            if (ended)
            {
                stal = "<color=#F2B84D>Ended (" + endedWhy + ") after " + N(t) + " game s</color>";
                if (Battle.StalemateStart >= 0) stal += ", stalemate from " + N(Battle.StalemateStart - Battle.StartTime) + " s, " + b.StalemateTicks + " ticks";
            }
            else if (d != null && d.StalemateActive)
                stal = "<color=#ff6060>STALEMATE</color> for " + N(Battle.StalemateStart >= 0 ? Time.time - Battle.StalemateStart : 0) + " s, " + b.StalemateTicks + " ticks";
            else
            {
                double start = Wave.Options != null ? Wave.Options.StalemateStart : 0;
                stal = "stalemate mode in " + N(System.Math.Max(0, start - t)) + " s";
            }
            if (ended) sb.Append(stal).Append('\n');
            else sb.Append("Game time ").Append(N(t)).Append(" s | ").Append(stal).Append(" | fps ").Append(N(s.Fps)).Append('\n');

            bool toCastle = d != null && d.EnemiesStartedGoingToCastle;
            sb.Append(ended ? "Left alive: allies " : "Counted alive: allies ").Append(Wave.AlliesAlive).Append(", enemies ").Append(Wave.EnemiesAlive)
              .Append(toCastle && !ended ? " | <color=#ff6060>enemies marching on castle</color>" : "").Append('\n');
            if (ended && !_hasSample) sb.Append("(battle ended before the first per-second sample)\n");
            sb.Append(ended ? "Idle at last sample: allies " : "Idle (no target): allies ").Append(s.IdleA).Append("/").Append(s.LiveA)
              .Append(", enemies ").Append(s.IdleE).Append("/").Append(s.LiveE).Append('\n');

            string nf = "Broken (NaN) positions: allies " + s.NonFiniteA + " (Reactor " + s.NonFiniteReactor + "), enemies " + s.NonFiniteE;
            if (s.NonFiniteA + s.NonFiniteE > 0) nf = "<color=#ffb040>" + nf + "</color>";
            sb.Append(nf).Append('\n');
            sb.Append("Locked on a broken target ").Append(s.LockedOnNonFinite).Append(" | Thieves/Elves ").Append(s.ThiefElf)
              .Append(" | speed > float max ").Append(s.SpeedAboveFloatMax).Append('\n');

            sb.Append("Reactor: ").Append(s.ReactorAlive).Append(" alive (").Append(s.ReactorIdle).Append(" idle), spawned ")
              .Append(b.ReactorSpawned).Append(", skipped at cap ").Append(b.ReactorSkippedAtCap).Append('\n');

            sb.Append("This battle: kills ").Append(b.Kills).Append(", deaths ").Append(b.Deaths).Append(" (uncounted ").Append(b.DeathsUncounted)
              .Append("), hits ").Append(b.Hits).Append(", Steel Coat blocks ").Append(b.HitsCoatBlocked).Append('\n');
            if (!ended) sb.Append("Last second: hits ").Append(sec.Hits).Append(", kills ").Append(sec.Kills).Append(", castle shots ").Append(sec.CastleFires).Append('\n');

            sb.Append("Castle: ").Append(b.CastleHits).Append(" hits taken, ").Append(N(b.CastleDamage)).Append(" damage");
            if (b.CastleHits > 0) sb.Append(" | top: ").Append(Top(b.CastleDamageBy, 2, v => v, N));
            sb.Append('\n');
            sb.Append("Enemy kills by: ").Append(Top(b.EnemyKillers, 3, v => v, v => v.ToString())).Append('\n');
            if (b.NonFiniteEnemyKillers.Count > 0)
                sb.Append("  ...of broken enemies: ").Append(Top(b.NonFiniteEnemyKillers, 3, v => v, v => v.ToString())).Append('\n');
            return sb.ToString();
        }

        /// <summary>Called when a battle ends.</summary>
        public static void BattleEnded(string why)
        {
            // Keep the full stats on screen until the next battle starts.
            _last = Build(_hasSample ? _sample : default(Sample), why);
            _live = "";
            _hasSample = false;
        }

        public static void Draw(string statusLine)
        {
            int size = Mathf.Clamp(Screen.height / 70, 11, 22);
            if (_style == null || _styleSize != size)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = size, richText = true, wordWrap = false };
                _style.normal.textColor = Color.white;
                _styleSize = size;
            }
            if (_bg == null)
            {
                _bg = new Texture2D(1, 1);
                _bg.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.6f));
                _bg.Apply();
            }
            string body = Battle.Active && _live.Length > 0 ? _live : (_last.Length > 0 ? _last : "No battle logged yet.\n");
            string text = statusLine + "\n" + body.TrimEnd('\n');
            var content = new GUIContent(text);
            Vector2 sz = _style.CalcSize(content);
            var r = new Rect(6, 4, sz.x + 12, sz.y + 6);
            GUI.DrawTexture(r, _bg);
            GUI.Label(new Rect(r.x + 6, r.y + 3, sz.x, sz.y), content, _style);
        }
    }
}
