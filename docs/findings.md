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

## B. From captured logs

*(Filled in after the first stalled-fight capture.)*
