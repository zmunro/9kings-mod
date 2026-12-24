using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace NineKingsCombatLog
{
    /// <summary>Builds one JSON object per line. Non-finite doubles are written as strings ("NaN", "Infinity").</summary>
    internal sealed class J
    {
        private readonly StringBuilder _sb = new StringBuilder(256);
        private bool _first = true;

        public J(string ev)
        {
            _sb.Append('{');
            S("ev", ev);
            D("t", Time.time);
            D("rt", Time.realtimeSinceStartup);
            I("f", Time.frameCount);
        }

        private J Key(string k)
        {
            if (!_first) _sb.Append(',');
            _first = false;
            _sb.Append('"').Append(k).Append("\":");
            return this;
        }

        public J S(string k, string v)
        {
            Key(k);
            if (v == null) { _sb.Append("null"); return this; }
            Esc(_sb, v);
            return this;
        }

        public J D(string k, double v)
        {
            Key(k);
            Num(_sb, v);
            return this;
        }

        public J I(string k, long v)
        {
            Key(k);
            _sb.Append(v.ToString(CultureInfo.InvariantCulture));
            return this;
        }

        public J B(string k, bool v)
        {
            Key(k);
            _sb.Append(v ? "true" : "false");
            return this;
        }

        public J V(string k, Vector3 v)
        {
            Key(k);
            _sb.Append('[');
            Num(_sb, v.x); _sb.Append(',');
            Num(_sb, v.y); _sb.Append(',');
            Num(_sb, v.z);
            _sb.Append(']');
            return this;
        }

        /// <summary>Raw JSON value (already serialized).</summary>
        public J R(string k, string rawJson)
        {
            Key(k);
            _sb.Append(rawJson ?? "null");
            return this;
        }

        public override string ToString() => _sb.ToString() + "}";

        public void Write() => Log.Line(ToString());

        internal static void Num(StringBuilder sb, double v)
        {
            if (double.IsNaN(v)) sb.Append("\"NaN\"");
            else if (double.IsPositiveInfinity(v)) sb.Append("\"Infinity\"");
            else if (double.IsNegativeInfinity(v)) sb.Append("\"-Infinity\"");
            else sb.Append(v.ToString("R", CultureInfo.InvariantCulture));
        }

        internal static void Esc(StringBuilder sb, string v)
        {
            sb.Append('"');
            foreach (char c in v)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }

    /// <summary>Appends JSONL to BepInEx/NineKingsCombatLog/combat-&lt;timestamp&gt;.jsonl. Main thread only.</summary>
    internal static class Log
    {
        private static StreamWriter _w;
        private static long _lines;
        public static string FilePath { get; private set; }
        public static long Lines => _lines;
        public static bool Enabled = true;

        public static void Open(string dir)
        {
            Directory.CreateDirectory(dir);
            FilePath = Path.Combine(dir, "combat-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".jsonl");
            _w = new StreamWriter(new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read), new UTF8Encoding(false), 1 << 16);
            _w.AutoFlush = false;
        }

        public static void Line(string json)
        {
            if (!Enabled || _w == null) return;
            try
            {
                _w.WriteLine(json);
                _lines++;
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError("write failed: " + e.Message);
                Enabled = false;
            }
        }

        public static void Flush()
        {
            try { _w?.Flush(); } catch { }
        }

        public static void Close()
        {
            try { _w?.Flush(); _w?.Dispose(); } catch { }
            _w = null;
        }
    }
}
