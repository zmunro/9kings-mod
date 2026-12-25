using System;
using Core;
using Core.Entities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NineKingsCombatLog
{
    /// <summary>Per-frame driver: snapshot hotkey, one sample line per real second during battles, focus events, overlay.</summary>
    internal sealed class Runner : MonoBehaviour
    {
        private float _nextSample;
        private int _frames;
        private float _maxDt, _maxUnscaledDt;
        private bool _legacyInputBroken;
        private Key _key = Key.F8;
        private Key _panelKey = Key.F9;
        private Key _realKey = Key.F10;
        private string _status = "";
        private float _statusUntil;

        private void Start()
        {
            if (Enum.TryParse(Plugin.SnapshotKey.Value.ToString(), out Key k)) _key = k;
            if (Enum.TryParse(Plugin.PanelKey.Value.ToString(), out Key pk)) _panelKey = pk;
            if (Enum.TryParse(Plugin.RealStatsKey.Value.ToString(), out Key rk)) _realKey = rk;
        }

        private bool SnapshotPressed() => Pressed(_key, Plugin.SnapshotKey.Value);

        private bool Pressed(Key key, KeyCode legacy)
        {
            try
            {
                var kb = Keyboard.current;
                if (kb != null) return kb[key].wasPressedThisFrame;
            }
            catch { }
            if (_legacyInputBroken) return false;
            try { return UnityEngine.Input.GetKeyDown(legacy); }
            catch { _legacyInputBroken = true; return false; }
        }

        private void Update()
        {
            try
            {
                _frames++;
                if (Time.deltaTime > _maxDt) _maxDt = Time.deltaTime;
                if (Time.unscaledDeltaTime > _maxUnscaledDt) _maxUnscaledDt = Time.unscaledDeltaTime;

                if (Time.unscaledDeltaTime > 0) TruePopup.Fps = Mathf.Lerp(TruePopup.Fps, 1f / Time.unscaledDeltaTime, 0.05f);

                if (Pressed(_realKey, Plugin.RealStatsKey.Value))
                {
                    Plugin.RealPopupStats.Value = !Plugin.RealPopupStats.Value;
                    Flash(Plugin.RealPopupStats.Value ? "Popups: real stats (hover again to refresh)" : "Popups: game's numbers (hover again to refresh)");
                }

                if (Pressed(_panelKey, Plugin.PanelKey.Value))
                {
                    Plugin.ShowPanel.Value = !Plugin.ShowPanel.Value;
                }

                if (SnapshotPressed())
                {
                    Snapshot.Take("hotkey");
                    Flash("Snapshot written (" + Log.Lines + " lines)");
                }

                if (Wave.Data != null && Wave.Data.IsMultiplayer)
                {
                    // Should be impossible with the start blocked; refuse to log anything if it happens.
                    if (Log.Enabled)
                    {
                        new J("multiplayer_detected").Write();
                        Log.Flush();
                        Log.Enabled = false;
                        Plugin.Logger.LogWarning("Multiplayer run detected: combat logging stopped.");
                    }
                    return;
                }

                float now = Time.realtimeSinceStartup;
                if (now >= _nextSample)
                {
                    float span = now - (_nextSample - 1f);
                    _nextSample = now + 1f;
                    if (Battle.Active) Sample(span);
                    _frames = 0;
                    _maxDt = _maxUnscaledDt = 0f;
                    Stats.Sec.Reset();
                    Log.Flush();
                }

                if (Battle.Active && Wave.Data != null && Wave.Data.StalemateActive && Plugin.StalemateSnapshotEvery.Value > 0f
                    && Battle.LastStalemateSnapshot >= 0f && Time.time - Battle.LastStalemateSnapshot >= Plugin.StalemateSnapshotEvery.Value)
                {
                    Battle.LastStalemateSnapshot = Time.time;
                    Snapshot.Take("stalemate_periodic");
                }
            }
            catch (Exception e) { Plugin.Once("runner", e); }
        }

        private void Sample(float span)
        {
            int liveA = 0, liveE = 0, idleA = 0, idleE = 0, nonFinite = 0, hugeSpeed = 0, reactorAlive = 0, reactorIdle = 0, notInJob = 0;
            int nonFiniteA = 0, nonFiniteE = 0, nonFiniteReactor = 0, randomPickers = 0, lockedOnNonFinite = 0;
            float minXA = float.PositiveInfinity, maxXA = float.NegativeInfinity, minXE = float.PositiveInfinity, maxXE = float.NegativeInfinity;
            var list = Wave.Entities;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    if (t == null) continue;
                    var f = Snapshot.SafeFlags(t);
                    if ((f & (TroopJobFlags.IsAlive | TroopJobFlags.Disposed)) != TroopJobFlags.IsAlive) continue;
                    if (t is Sporeling) continue; // never counted in AlliesAlive/EnemiesAlive
                    bool idle = (f & TroopJobFlags.HasAttackEntity) == 0;
                    var p = t.Position;
                    bool finite = Snapshot.Finite(p);
                    if (!finite) { nonFinite++; if (t.IsEnemy) nonFiniteE++; else { nonFiniteA++; if (Battle.IsReactorTroop(t)) nonFiniteReactor++; } }
                    if (t is Thief || t is Elf) randomPickers++;
                    var tgt = t.m_AttackEntity;
                    if (tgt != null && !Snapshot.Finite(tgt.Position)) lockedOnNonFinite++;
                    if (t.indexInTroopsList < 0) notInJob++;
                    double sp = t._data.speed;
                    try { sp = t.Data.speed; } catch { }
                    if (sp > Snapshot.FloatMax) hugeSpeed++;
                    if (t.IsEnemy)
                    {
                        liveE++; if (idle) idleE++;
                        if (finite) { if (p.x < minXE) minXE = p.x; if (p.x > maxXE) maxXE = p.x; }
                    }
                    else
                    {
                        liveA++; if (idle) idleA++;
                        if (finite) { if (p.x < minXA) minXA = p.x; if (p.x > maxXA) maxXA = p.x; }
                        if (Battle.IsReactorTroop(t)) { reactorAlive++; if (idle) reactorIdle++; }
                    }
                }
            }

            var j = new J("sec");
            Battle.WriteContext(j);
            j.D("fps", span > 0 ? _frames / span : 0).D("maxDt", _maxDt).D("maxUnscaledDt", _maxUnscaledDt).B("focused", Application.isFocused)
             .I("nEntities", list?.Count ?? -1).I("nAllies", Wave.Allies?.Count ?? -1).I("nEnemies", Wave.Enemies?.Count ?? -1)
             .I("nValid", Wave.ValidTroops?.Count ?? -1)
             .I("liveA", liveA).I("liveE", liveE).I("idleA", idleA).I("idleE", idleE)
             .I("reactorAlive", reactorAlive).I("reactorIdle", reactorIdle).I("reactorSpawnedStatic", Reactor.SpawnedTroops)
             .I("nonFinitePos", nonFinite).I("nonFiniteA", nonFiniteA).I("nonFiniteE", nonFiniteE).I("nonFiniteReactor", nonFiniteReactor)
             .I("thiefElf", randomPickers).I("lockedOnNonFiniteTarget", lockedOnNonFinite)
             .I("speedAboveFloatMax", hugeSpeed).I("notInJob", notInJob)
             .D("minXA", minXA).D("maxXA", maxXA).D("minXE", minXE).D("maxXE", maxXE);
            Stats.Sec.WriteTo(j);
            j.Write();

            Panel.Update(new Panel.Sample
            {
                Fps = span > 0 ? _frames / span : 0,
                LiveA = liveA, LiveE = liveE, IdleA = idleA, IdleE = idleE,
                ReactorAlive = reactorAlive, ReactorIdle = reactorIdle,
                NonFiniteA = nonFiniteA, NonFiniteE = nonFiniteE, NonFiniteReactor = nonFiniteReactor,
                LockedOnNonFinite = lockedOnNonFinite, ThiefElf = randomPickers, SpeedAboveFloatMax = hugeSpeed
            });
        }

        private void OnApplicationFocus(bool focus)
        {
            new J("focus").B("focused", focus).I("battle", Battle.Id).B("battleActive", Battle.Active).Write();
            Log.Flush();
        }

        private void OnApplicationPause(bool pause)
        {
            new J("pause").B("paused", pause).I("battle", Battle.Id).Write();
            Log.Flush();
        }

        private void OnApplicationQuit()
        {
            if (Battle.Active) Battle.End("quit");
            new J("quit").Write();
            Log.Close();
        }

        private void Flash(string s)
        {
            _status = s;
            _statusUntil = Time.realtimeSinceStartup + 3f;
        }

        private string StatusText()
        {
            string st = "";
            if (Time.realtimeSinceStartup - Blocked.LastTime < 10f) st = "Multiplayer is disabled while the combat logger is installed";
            else if (Time.realtimeSinceStartup < _statusUntil) st = _status;
            if (Plugin.PatchFailures.Count > 0) st = (st.Length > 0 ? st + " | " : "") + Plugin.PatchFailures.Count + " hook(s) failed";
            return st;
        }

        private void LateUpdate()
        {
            LogPanel.Status = StatusText();
            LogPanel.Hints = Plugin.SnapshotKey.Value + ": snapshot   " + Plugin.PanelKey.Value + ": collapse   " + Plugin.RealStatsKey.Value + ": popups " + (Plugin.RealPopupStats.Value ? "real" : "game") + "   drag the title bar to move   multiplayer blocked";
        }

        private void OnGUI()
        {
            if (!Plugin.ShowOverlay.Value || LogPanel.Ready) return;
            // Fallback until a game font is loaded.
            string text = "Combat logger " + Plugin.Version + " | " + Plugin.SnapshotKey.Value + ": snapshot | multiplayer blocked";
            string st = StatusText();
            if (st.Length > 0) text += " | " + st;
            GUI.Label(new Rect(8, Screen.height - 26, 1200, 22), text);
        }
    }
}
