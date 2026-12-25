#!/usr/bin/env python3
"""Summarise a 9 Kings Combat Logger JSONL file: one block per battle, then the latest snapshot's odd units."""
import json
import math
import sys
from collections import Counter, defaultdict


def num(v):
    if isinstance(v, str):
        return {"NaN": math.nan, "Infinity": math.inf, "-Infinity": -math.inf}.get(v, math.nan)
    return v if v is not None else math.nan


def fmt(v):
    v = num(v)
    if isinstance(v, float) and (math.isnan(v) or math.isinf(v)):
        return str(v)
    if isinstance(v, float) and (abs(v) >= 1e6 or (v != 0 and abs(v) < 1e-3)):
        return f"{v:.3g}"
    if isinstance(v, float):
        return f"{v:.2f}"
    return str(v)


def main(path):
    battles = defaultdict(lambda: {"sec": [], "ticks": [], "deaths": []})
    snaps = defaultdict(list)
    snap_meta = {}
    misc = []
    with open(path, encoding="utf-8") as fh:
        for line in fh:
            line = line.strip()
            if not line:
                continue
            try:
                e = json.loads(line)
            except json.JSONDecodeError:
                continue
            ev = e.get("ev")
            b = e.get("battle")
            if ev in ("battle_start", "battle_end", "stalemate_start", "stalemate_stop", "reactor_troop_sample", "complete_wave", "base_lethal_damage"):
                battles[b][ev] = e
            elif ev == "sec":
                battles[b]["sec"].append(e)
            elif ev == "stalemate_tick":
                battles[b]["ticks"].append(e)
            elif ev == "death":
                battles[b]["deaths"].append(e)
            elif ev == "ent":
                snaps[e["snap"]].append(e)
            elif ev in ("snap_begin", "snap_end"):
                snap_meta.setdefault(e["snap"], {})[ev] = e
            elif ev in ("plugin_loaded", "blocked_multiplayer", "hook_error", "focus", "reactor"):
                misc.append(e)

    for e in misc:
        if e["ev"] in ("plugin_loaded", "hook_error", "blocked_multiplayer"):
            print(json.dumps(e))
    print()

    for b, d in sorted(battles.items(), key=lambda kv: (kv[0] is None, kv[0] or 0)):
        if b is None:
            continue
        s, en = d.get("battle_start", {}), d.get("battle_end", {})
        print(f"=== battle {b}: year {s.get('wave')} {s.get('waveType')} vs {s.get('waveKing')} (you: {s.get('playerKing')}), rainbow cards {s.get('rainbowCards')}")
        print(f"  start: allies {s.get('AlliesAlive')} enemies {s.get('EnemiesAlive')} entities {s.get('nEntities')} speed {s.get('timeScale')} vsync {s.get('vSync')} {s.get('screenW')}x{s.get('screenH')} fullscreen {s.get('fullScreen')}")
        if en:
            print(f"  end: {en.get('why')} status {en.get('status')} after {fmt(en.get('durationGame'))} game s / {fmt(en.get('durationReal'))} real s; "
                  f"stalemate start {fmt(en.get('stalemateStart'))} stop {fmt(en.get('stalemateStop'))}; counters A {en.get('AlliesAlive')} E {en.get('EnemiesAlive')}")
            print(f"  totals: kills {en.get('kills')} deaths {en.get('deaths')} uncounted {en.get('deathsUncounted')} immune hits {en.get('immune')} "
                  f"coat blocks {en.get('coat')} reactor rays {en.get('rxRays')} spawned {en.get('rxSpawn')} skipped@cap {en.get('rxSkip')} maxSpawned {en.get('maxReactorSpawned')} "
                  f"hourglass pulses {en.get('hgPulse')} castle {en.get('castle')} warlord {en.get('warlord')}")
            if en.get("castleHits"):
                cd = en.get("castleDamageBy") or {}
                top = sorted(cd.items(), key=lambda kv: -(num(kv[1]) or 0))[:6]
                print(f"  castle: {en.get('castleHits')} hits, {fmt(en.get('castleDmg'))} damage; by attacker: " + ", ".join(f"{k} {fmt(v)} ({(en.get('castleHitsBy') or {}).get(k)} hits)" for k, v in top))
            for key, label in (("enemyKillers", "enemy kills by killer"), ("nonFiniteEnemyKillers", "  of which at NaN/Inf position")):
                kk = en.get(key)
                if kk:
                    top = sorted(kk.items(), key=lambda kv: -kv[1])[:6]
                    print(f"  {label}: " + ", ".join(f"{k} {v}" for k, v in top))
        rs = d.get("reactor_troop_sample")
        if rs:
            print(f"  reactor troop: hp {fmt(rs.get('hp'))} walk {fmt(rs.get('walk'))} jobSpeed {fmt(rs.get('jobSpeed'))} aboveFloatMax {rs.get('speedAboveFloatMax')} coat {rs.get('coat')} atkDelay {fmt(rs.get('atkDelay'))}")
        secs = d["sec"]
        if secs:
            fps = [num(x.get("fps")) for x in secs]
            print(f"  fps min/median/max {fmt(min(fps))}/{fmt(sorted(fps)[len(fps)//2])}/{fmt(max(fps))}; unfocused seconds {sum(1 for x in secs if not x.get('focused'))}")
            last = secs[-1]
            print(f"  last sec: counters A {last.get('AlliesAlive')} E {last.get('EnemiesAlive')} | live A {last.get('liveA')} E {last.get('liveE')} | idle A {last.get('idleA')} E {last.get('idleE')} | "
                  f"reactor alive {last.get('reactorAlive')} idle {last.get('reactorIdle')} | nonFinitePos {last.get('nonFinitePos')} speed>floatMax {last.get('speedAboveFloatMax')} | "
                  f"x A [{fmt(last.get('minXA'))},{fmt(last.get('maxXA'))}] E [{fmt(last.get('minXE'))},{fmt(last.get('maxXE'))}]")
            mism = [x for x in secs if x.get("EnemiesAlive", 0) != x.get("liveE", 0)]
            if mism:
                x = mism[-1]
                print(f"  ! EnemiesAlive counter != live enemies in {len(mism)} samples (last: counter {x.get('EnemiesAlive')} vs live {x.get('liveE')} at battleT {fmt(x.get('battleT'))})")
        if d["ticks"]:
            t = d["ticks"][-1]
            print(f"  stalemate ticks {len(d['ticks'])}; last: targets A {t.get('targetsA')} E {t.get('targetsE')} immune {t.get('immune')} coat {t.get('coat')} unchanged {t.get('noChange')} {t.get('noChangeByClass')}")
        unc = [x for x in d["deaths"] if not x.get("counted")]
        if unc:
            print(f"  ! {len(unc)} deaths did not lower the alive counter: {Counter((x['cls'], x.get('enemy')) for x in unc).most_common(5)}")
        print()

    if snaps:
        sid = max(snaps)
        ents = snaps[sid]
        meta = snap_meta.get(sid, {})
        print(f"=== latest snapshot {sid} ({meta.get('snap_begin', {}).get('reason')}), battle {meta.get('snap_begin', {}).get('battle')}")
        print("  ", json.dumps(meta.get("snap_end", {})))
        alive = [e for e in ents if e.get("alive")]
        enemies = [e for e in alive if e.get("enemy")]
        print(f"  live enemies: {len(enemies)}")
        for e in enemies[:20]:
            print(f"    E id {e['id']} {e['cls']}/{e.get('card')} hp {fmt(e.get('hp'))}/{fmt(e.get('maxHp'))} coat {e.get('coat')} pos {[fmt(v) for v in e.get('pos', [])]} "
                  f"flags {e.get('flags')} onEnemies {e.get('onEnemies')} idx {e.get('idx')} counted {e.get('countedOnDeath')} immune {e.get('immune')} target {e.get('atkCls')}")
        odd = [e for e in alive if any(isinstance(v, str) for v in e.get("pos", [])) or (num(e.get("jobSpeed")) > 3.4e38)]
        print(f"  live units with non-finite position or speed > float max: {len(odd)} {Counter((e['cls'], e.get('enemy'), e.get('reactorTroop')) for e in odd).most_common(5)}")
        allies = [e for e in alive if not e.get("enemy")]
        print(f"  live allies: {len(allies)}; reactor troops {sum(1 for e in allies if e.get('reactorTroop'))}; idle {sum(1 for e in allies if 'HasAttackEntity' not in (e.get('flags') or ''))}")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("usage: summarize.py <combat-....jsonl>")
    main(sys.argv[1])
