# Findings

Class, method and field names, and formulas only. No decompiled code.

## A. From the Steam Mac 1.0.5 code (static reading)

**Build.** Steam Mac 1.0.5 is Unity 6000.3.8f1 with the **Mono** scripting backend (managed `Assembly-CSharp.dll`), a universal x86_64 + arm64 binary. The Android 1.1.1 analysis in `zmunro/9kings` was of an IL2CPP build. Class and method names match.

### Same as the Android 1.1.1 findings
- **Stalemate** (`StalemateSystem.StalemateManager.Update`):
  - It starts once `_combatActivatedSeconds + (IsMultiplayer ? StalemateStartMultiplayer : StalemateStart) ≤ Time.time`.
  - It turns off for the rest of the battle on a tick-eligible frame where `Wave.AlliesAlive ≤ 0 || Wave.EnemiesAlive == 0`.
  - Each tick calls `Damage(CurrentHP × StalemateDamagePercentage)` on every non-disposed troop in `Wave.Entities`.
  - `IsHealingBlocked = IsMultiplayer && StalemateActive`.
- **Reactor** (`Core.Entities.Reactor.Attack`):
  - Rays = `JackOfRainbowCardsUsed × RaysPerRainbowCard`. Every ray is drawn.
  - A troop spawns only while the static `SpawnedTroops < MaxTroops`.
  - The spawn point is random inside the "BacklineCollider" (own Reactor) or the "FrontlineCollider" (multiplayer ghost Reactor).
  - Troops spawned after `EnemiesStartedGoingToCastle` are flagged `IgnoredByEnemies` and are display-only.
  - `ApplyReactorStats` builds the troop's `EntityData` from the Reactor's displayed `StatsSnapshot` with `disableCaps: true`. That includes **walk speed**.

### Answers relevant to the single-player stall
1. **The rainbow units are the player's own Reactor troops.**
   - `Reactor.Attack` gives every spawned troop `Wave.RainbowArmyMaterial` with a white colour override.
   - The only other unit with that material is an enemy in a wave whose `WaveKing` is Jack of Rainbows (`Wave.SetupEnemy`).
   - In a Greed or Chaos wave, rainbow units are therefore Reactor troops. Each one's `TargetPosition` and `TargetBattlePoint` are set to its spawn point.
2. **A single-player battle ends only through the counter.**
   - `Wave.FixedUpdate` ends a single-player Battle or Merchant wave only when the static `Wave.EnemiesAlive ≤ 0`. It also needs no enemies spawning and no boss death animation playing.
   - There is no other win path, no timeout and no draw.
3. **How `EnemiesAlive` is kept.**
   - At combat start it is set to the number of `Wave.Enemies` that are not `Sporeling`, flags ignored.
   - Spawns add to it: `Troop.SpawnInBattle` → `RegisterTroop` adds 1 for an enemy even when the troop is kept off `Wave.Enemies`, because `ignoreFromAddingToEntitiesList` is set. Warper, Blood boss and Skeleton paths also add.
   - `Wave.DiedEntity` subtracts 1 only if the dying troop is **not** flagged `IgnoredByEnemies` or `InvisibleForEnemies`.
4. **Targeting.**
   - A troop can be chosen as a target only if `indexInTroopsList != −1` and its flags are `IsAlive` without `IgnoredByEnemies`, `InvisibleForEnemies` or `Disposed` (`GetNearestHelper_Search.FillCandidates`).
   - The choice is the minimum of `dx² + 4·dy² + noise²`. **There is no range limit.**
5. **Movement** (`TroopMovementJob.TargetPositionUpdate`).
   - A troop without an attack target stands still.
   - Enemy troops start walking to the castle only when `AlliesAlive ≤ 0`.
   - Player troops never walk to a base in single player.
   - `Entity.UpdateEntity` skips the target search for allies when `EnemiesAlive == 0`, and for enemies when `AlliesAlive == 0`.
6. **Open question 12 answered** (alive counts):
   - `InvisibleForEnemies` is set only on the player's ranged troops (the Invisibility decree, `Entity.RefreshInvisibilityStatus`, which requires `!IsEnemy`). Single-player enemies are never invisible.
   - Allies flagged invisible are left out of `AlliesAlive` at combat start (`Wave.StartCombat`).
   - `Ghost`-class troops are counted like any other troop. `Ghost.Damage` always returns −1, so an enemy Ghost can never die from damage. It would hold `EnemiesAlive ≥ 1` forever.

### New hypothesis H1: Reactor troops thrown to infinity
- `EntityJobData.speed` is a `double`, copied from the Reactor troop's uncapped walk speed.
- `TroopMovementJob.Execute` steps `position + DeltaTime × (float)speed × direction`.
- If the walk speed is above float max (~3.4e38), `(float)speed` is +∞. The direction's z component is 0, so the z step is ∞ × 0 = **NaN**.
- The "would I overshoot" test then compares against NaN and fails, so the troop's position becomes (±∞, ±∞, NaN) on the first frame it walks toward a target.
- Such a troop stays alive, keeps `AlliesAlive ≥ 1`, and is never the nearest candidate for anyone. So:
  - Reactor troops that never need to walk stay visibly clustered at their spawn points.
  - Enemies with no reachable target idle, and they don't march on the castle, because `AlliesAlive > 0`.
  - Only the stalemate ticks wear the ≤ 1e9-HP enemies down, 2% of current HP per second. That takes ~15 min of game time after the stalemate starts.
  - This matches "only far-right units flash".
- The logger tests this directly: `reactor.dispWalk`, `reactor_troop_sample.jobSpeed`, and `sec.nonFinitePos` / `speedAboveFloatMax`.

### Other candidates the logger checks
- An enemy that counts in `EnemiesAlive` but can't be targeted (flags, or `indexInTroopsList == −1`).
- An enemy Ghost-class troop.
- Counter drift: the counter and the number of live enemies disagree.
- Frame-rate starvation.

### Follow-up checks (Greed Rebellion stall, Year 89: bar "6 | +999", Leech army idle)
- **The bar.** `GameplayUI_BattleBar.UpdateBars_Internal` shows `EnemiesAlive | TotalEnemies`. Either number is prefixed with "+" when it equals `WaveOptions.MaxUnits`. So "6 | +999" means 6 enemies are still counted alive, out of a wave capped at 999 enemies. It has nothing to do with Reactor troops.
- **Leech** (`Core.Entities.Leech`) is an ordinary troop in battle:
  - It targets with `GetNearestEnemy(..., randomizer 7)` → melee priority, and moves with the standard movement job.
  - Its only special code is `WaveBeginOnceEffect`. At wave start it takes `min(1, StealPercentagePerLevel × level)` of each adjacent plot's displayed HP and damage, through area boosts. It adds that amount to its own plot as a flat boost, and clears a non-castle neighbour whose HP drops below 1.
  - Plot troops keep their walk speed capped (`EntityData.walkSpeed` is clamped to `WaveOptions.WalkSpeedCap` unless `disableCaps`) and their HP capped at 1e9. The Leech's popup "Move Speed 1E+300" is display only, so Leeches can't be thrown to NaN themselves.
  - Like every player troop in single player, a Leech with no target stands still.
- **The cloud session's theory holds in the Mac 1.0.5 code.**
  1. `Reactor.ApplyReactorStats` passes the displayed `WalkSpeed` with `disableCaps: true`. The walk-speed cap becomes `double.MaxValue`, so the speed is limited only by SafeMath's 1e300.
  2. `EntityJobData.speed` is a double. `TroopMovementJob.Execute` multiplies `DeltaTime × (float)speed × direction`. (float)1e300 = +∞, and +∞ × the zero z component = NaN.
     - The overshoot test `num <= lengthsq(step)` is then false, so the position becomes non-finite on the first walking frame.
     - The troop stays alive and counted. It never dies, so it holds one of the 999 `Reactor.SpawnedTroops` slots for good.
  3. The nearest-target search (`GetNearestHelper_Search`) keeps a candidate only when `distance < best`. A NaN distance never passes, so NaN troops are never picked by nearest searches.
     - `GetNearestHelper.GetRandomEnemy`, through `GetNearestHelper_Random.IsEligible`, checks only flags and the job index, not position.
     - **Thief** and **Elf** use `GetRandomEnemy(!IsEnemy, EntityRange.Range)`, so they can lock onto a NaN troop.
     - Thief's teleport test (`magnitude <= teleportDistance`) is false with NaN. The Thief then walks toward a NaN target position and becomes non-finite itself.
     - `IsEnemyOnAttackRange` (`dx² + dy² <= stopDistance²`) is false with NaN, so it never attacks. A target is dropped only when it dies or is disposed, so the lock is permanent.
  4. Those enemies stay counted in `EnemiesAlive` but can't be reached. Player troops with no target stand still, and enemies don't march on the castle while `AlliesAlive > 0`. Only the stalemate ticks end the battle, about 882 s of game time after the stalemate starts, for ≤ 1e9-HP enemies.
  5. Correction to point 5 of the theory: "+999" is the enemy total at the MaxUnits cap, not allied Reactor troops.
- **The logger now records it directly:**
  - per unit: `posFinite`, `atkPosFinite`, `targetable` (the game's picker rule), `randomPicker` (Thief/Elf), `plot`, walk and job speed, target id and class;
  - per second: `nonFiniteA/E/Reactor`, `thiefElf`, `lockedOnNonFiniteTarget`;
  - per snapshot: `enemiesUnreachable`;
  - per battle: the Reactor's displayed walk speed (`reactor.dispWalk`).

## B. From captured logs

### Capture 1: Year 162 (endless cycle 12), King of Greed vs King of Nomads, logger 0.1.0

Setup: three Mercenary plots, one Reactor (217 rainbow cards, troops at the 999 cap, displayed walk speed 1e300), the Palace castle. **Auto Attack off and no clicking**, so the castle never fired. Two F8 snapshots, at 25.7 and 75.6 game seconds.

What happened:

- 0–25 s: normal fighting. Enemies fell from 999 to 392. The Mercenaries all died.
- By ~9 s every Reactor troop had a non-finite position. From 25.7 s both snapshots show the same state:
  - **Allies:** 999 alive, all Reactor troops (Replicator 150, Dwarf 133, Scapegoat 124, Leech 123, Ogre 122, Golem 120, Slime 115, Hound 112). All had position NaN, HP 1e300, `IsAlive` without Ignored/Invisible, so they were counted (`AlliesAlive = 999`).
  - **Enemies:** 392 alive (Archer "Warlord_Enemy" 229, Soldier 102, Mob 61), HP 1e9, all at finite positions, all targetable, all counted, and **all idle**: flags `IsAlive|ReachedTarget|IsEnemy`, no `HasTarget` or `HasAttackEntity`.
  - `enemiesToCastle` stayed false.
- 26–200 s: zero hits, zero kills, `EnemiesAlive` fixed at 392. Kills resumed at ~220 s, probably from the player's castle (not confirmed).
- The game's stalemate mode had not started by 232 s. In this build `StalemateStart` is 300 game seconds after combat start (logged option; the asset default is 90). After that each tick removes `StalemateDamagePercentage` = 2% of every unit's current HP.

Stalemate phase (same battle; 14 snapshots in all: 4 from F8, 10 automatic):

- `stalemate_start` at 300.1 game seconds, as `StalemateStart = 300` predicts. Castle clicks earlier in the fight didn't delay it. Ticks then came about once per game second.
- **Enemies:** each tick removed 2% of current HP. Max enemy HP fell from 1e9 to about 194,000 by 748 s, and 343 enemies were still alive then.
- **Reactor troops lost nothing.** Every tick recorded "no HP change" for all 999. Tick damage is 2% of 1e300, which `Entity.Damage` clamps to `StrengthCap` (1e9), and 1e300 − 1e9 rounds back to 1e300 in double precision. Under stalemate they are effectively immortal.
- Ending: `Entity.Damage` deals at least 1 per hit (`Math.Max(damage × receivedDamageMultiplier, 1) × WaveDamageMultiplier`). So a 1e9-HP enemy loses 2% per tick until about 50 HP, then 1 per tick: roughly 880 ticks after stalemate start, about 1,180 game seconds into the battle. Not observed to the end; the player finished it by hand (32 enemies left at 841 s).

Why it stalls, matching H1 in the code:

1. Reactor troops get walk speed above float max, so `TroopMovementJob` makes their positions NaN.
2. A NaN position makes every distance comparison in the nearest pickers false, so no enemy ever selects one as a target.
3. The NaN troops are still alive and counted, so `AlliesAlive > 0` and enemies never switch to marching on the castle.
4. With no target and no march order, enemies stand still. The NaN troops can't reach anything either (`IsEnemyOnAttackRange` is false with NaN).
5. Only the castle can break it: every castle fires an area blast at the nearest or a random enemy, with no range limit. It fires on its own only with Auto Attack on (or Mothership's forced auto-attack). Otherwise the stall lasts until stalemate ticks wear down enemy HP.

Side findings from the same session:

- If no allies are alive when the Reactor fires (`EnemiesStartedGoingToCastle`), its troops spawn display-only: `IgnoredByEnemies`, not counted. Enemies then walk to the castle (Year 134 and 135 losses after ~2.5 s). Plot troops alive at the first Reactor volley (Mercenaries, Demons) prevent this.
- Up to 888 enemies per battle also got NaN positions in earlier fights, and were still killed. Logger 0.2.0+ records the killer to explain how.

### Capture 2: Year 165, King of Greed vs King of Stone, castle = Stronghold (after Randomify), logger 0.1.0

A castle-proof stall: the remaining enemies themselves had non-finite positions.

- In stalemate at 457 s: 140 enemies alive, **all 140 at NaN positions**, all `HasAttackEntity`, locked on Reactor troops (Dwarf, Leech) that are also NaN. `enemiesUnreachable` = 140. 999 Reactor allies, all NaN.
- All 140 were "Ballista_Enemy" (class `Balista`) at about 1.04e8 HP, falling 2% per stalemate tick. Kills: none from units or the castle.
- How enemies catch it: `GetNearestHelper_Search` (Burst, strict `<`) can't select a target that is already NaN. But a Ballista can pick a Reactor troop in the first frames, while it is still finite, and keep it as `m_AttackEntity`. The target then goes NaN, and the Ballista moving toward it goes NaN too.
- No castle can end this. Stronghold towers (`StrongholdTower.SetAttackEntity` → `GetNearestEnemy`) skip NaN units. The Palace's area blast would land at a NaN point and `OverlapCollider` hits nothing. Only stalemate ticks finish it: from 1.04e8 HP, about 770 more ticks.

## Hourglass attack timing (measured, logger 0.7.5)

From `hg_attack` lines in one run (battles 7–12, mostly 3x speed, attack delay 7.1–9.5 s, about 28 fps):

- **Gap between attacks:** 14 gaps measured, 2.04–2.33 times the attack delay (mean about 2.16). This matches the scheduler's two advances per attack, each of delay plus 0–20% random (expected mean 2.2, range 2.0–2.4). Hits per game second ≈ 1 / (2.2 × delay).
- **First attack:** fires on the first update of the battle (0.1–0.15 s in) because the scheduled time is left over from the previous battle. In every battle it hit nothing; the first useful blast is the second, about 2.2 delays later.
- **Catch-up:** attackCount was always 1 (no frames missed at these delays).
- **Late game, previous run:** whole waves died in one frame 0.27–0.35 s in, which fits a first attack at about 0.1 s plus 2.2 × (1/9 s) ≈ 0.24 s at the 9-per-second floor. Not yet measured directly at the floor.

## Hourglass at the 1/9 s floor, and Reactor troop attack delay (logger 0.7.6)

Run of 2026-12-25 (battles 27–104, mostly 3x speed, Hourglass at attack delay 0.1111 s):

- **Attack delay floor:** every logged Hourglass attack at the floor had `delay` = 0.1111 s (1/9), confirming the cap.
- **Schedule:** after each attack the next one was scheduled 0.22–0.27 s ahead (2.0–2.4 delays), as the double advance predicts.
- **Late-game battles:** the first attack fires on the battle's first update (about 0.05–0.1 s) and hits nothing. The second clears the wave. Its gap after the first was 0.25 s when frames were smooth. Battle start often brings one long frame (65–85 ms real, 0.2–0.25 game s at 3x). That pushed the clearing blast to 0.3–0.5 s, and when it fired more than one delay late, `attackCount` was 2, so that blast did double damage.
- **Reactor troops:** all 199 sampled troops at full Reactor stats had attack delay 0.0100001 s = 1 / 99.999. The Reactor's displayed attack speed is 99.999, and its troops take 1 / that, so in practice they are limited to about 100 attacks per second. This contradicts "no attack-rate floor" in the caps write-up: there is no type floor, but the displayed speed they copy is capped at 99.999.

## Capture 3: Hourglass build stalls at 1x (battle 116, Year 98, logger 0.7.6, two F8 snapshots)

Setup: King of Time, endless. Hourglass at its 1/9 s floor, Reactor with 46 rays (46 Jack of Rainbows cards), 367 Piercing Demons (added three battles earlier), Bastion castle, Auto Attack off.

- **Battles 104–115 at 3x:** each ended in about 1.3 s. The Hourglass's second attack (about 0.25 s in) cleared the wave. In battles 113–115 most kills came from combustion bursts after that blast.
- **Battle 116 at 1x:** by the first sample (0.33 game s), all 999 enemies and all 367 Piercing Demons had NaN positions, plus 55 Reactor troops (all 131 Scapegoats by the snapshot). The Hourglass attacked once (its usual wasted first attack) and never again: it targets the nearest enemy, and the nearest-enemy search skips NaN units. With no target it can't attack.
- **Stall:** for 26 game seconds nothing was hit. 830 of the 999 Reactor troops were finite but idle (no reachable enemy), and every unit on both sides was locked onto a NaN target (1,535). Enemies couldn't reach the castle.
- **End:** two manual castle shots (Bastion rifts) at 26.4 s killed all 999 NaN enemies at once. Castle attacks reach NaN units.
- **Why 1x and not 3x (inference):** both the Hourglass schedule and NaN spreading are measured in game time, but spreading happens per update. At 1x there are three times as many frames per game second, so targets lock and positions break three times as fast relative to the Hourglass's fixed 0.25 s. At 3x the blast won the race; at 1x the contagion did.
- **Spread chain:** Reactor troops break (walk speed above float max) → enemies locked onto them go NaN → Piercing Demons locked onto those enemies go NaN. The Demons have normal stats (walk 16, HP capped at 1e9); they broke only through their targets.
- **Battle 117 (Year 99 vs Jack of Chaos, also 1x):** the same thing happened. The Hourglass attacked once, the battle stalled for 23.8 s, and one manual castle shot killed all 1,024 NaN enemies. So far: every 1x battle with this board stalled (2 of 2) and every 3x battle won in about 1.3 s (3 of 3). That supports the speed explanation but doesn't prove it, since the battles weren't alternated.
