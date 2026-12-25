# 9 Kings Combat Logger

A read-only data-logging mod for the **Steam Mac** version of 9 Kings (1.0.5). It records what the game's combat code actually does during single-player battles, to answer open questions from [zmunro/9kings](https://github.com/zmunro/9kings) (`docs/combat-caps-technical.md`) and to explain battles that stall with 1–2 enemies left.

- **Observes only.** It uses Harmony hooks that read game state. It never changes damage, HP, targets or anything else in a battle.
- **Single player only.** While the mod is installed, multiplayer can't start and no run can be submitted to the server. You get an on-screen notice if you try. Uninstall the mod to play multiplayer again.
- **No game files in this repo.** No game DLLs, decompiled code or assets are committed. The build compiles against the copy of the game on your own Mac.

## What it logs

One JSON object per line (JSONL) in `<game folder>/BepInEx/NineKingsCombatLog/combat-<date>-<time>.jsonl`. A new file is started each time the game launches.

| Event | When | What's in it |
|---|---|---|
| `plugin_loaded` | game start | mod version, game version, CPU architecture, how many hooks loaded, any that failed |
| `battle_start` / `battle_end` | combat on / off | year, wave type, wave king, your king, game speed, in-game options, window and VSync settings, the stalemate settings, caps; at the end: how it ended, game and real duration, when the stalemate started and stopped, totals |
| `sec` | every real second of a battle | fps, longest frame, game speed, window focus, `AlliesAlive`/`EnemiesAlive` counters vs units actually alive, idle units per side, Reactor troops alive, units with impossible (NaN/infinite) positions, units with a walk speed too big for the movement code, x-range of each army, and per-second counts of hits, kills, Steel Coat blocks, Reactor rays/spawns, Hourglass pulses and castle shots |
| `stalemate_start` / `stalemate_stop` | stalemate begins / ends | battle time and counters |
| `stalemate_tick` | every tick | how many units the tick hit per side, how many were immune, coat-blocked or unchanged (and their unit classes), HP removed, kills |
| `death` | each death | unit class, card, side, flags, whether it lowered the alive counter, whether its position was finite; the killer (hit author's class, card, plot, finite position) or, with no hit, the game call path that killed it. Hourglass blasts, castle shots and Exploder explosions pass no author, so the logger credits the attack in progress; an Exploder killed by its own blast shows as `self-destruct:Exploder`. Combustion bursts (a dying unit hitting its own side) are credited to whoever applied the combustion, as `Hourglass(combustion)` and so on. Poison and freeze ticks record no applier, so they show as `venom tick` and `freeze tick` |
| `hg_attack` | each Hourglass attack (first 200 per battle) | plot, battle time, time since its previous attack, attack delay, how late it fired, attackCount (missed attacks caught up, which multiplies the damage), time until its next attack, frame time, game speed, fps, hits and kills it caused |
| `castle_hit` | first 200 hits on a castle per battle, and the killing blow | raw damage, crit, HP before/after, max HP, attacker class, card, plot, side and finite position |
| `reactor`, `reactor_troop_sample` | battle start, first Reactor spawn | each Reactor's displayed stats (which its troops copy) and the first troop's real combat stats |
| `base_setup_attack` | wave start | which attack holds each base's single attack slot (castle or Warlord) |
| `snap_begin` / `ent` / `snap_end` | **F8**, stalemate start, every 60 s of stalemate | one line per unit: class, card, side, flags, alive, HP, max HP, bundle size, Steel Coat stacks, walk speed, position, target, whether it's on `Wave.Entities` / `Wave.Allies` / `Wave.Enemies`, whether its death would be counted, immunity (Ghost, Sporeling, invisible), Reactor troop or not |
| `focus`, `time_scale`, `settings` | when they change | |
| `blocked_multiplayer` | you try multiplayer | what was blocked |

Files are usually a few MB per battle; a long stall with periodic snapshots can reach tens of MB.

### In-game panel

A styled panel shows what is being collected, updated once per real second during a battle. Drag its title bar to move it anywhere (the position is saved, config `Display.PanelX` / `Display.PanelY`); the default sits below the gold counter. Click the **–** button or press **F9** to collapse it to the title bar (config `Display.ShowPanel`, key `Keys.PanelKey`). It shows:

- battle number, year, wave type and enemy king; game time; seconds until stalemate mode, or how long it has run and its tick count
- the counted alive numbers (`AlliesAlive`, `EnemiesAlive`), and a warning when enemies march on the castle
- idle units (no target) per side
- units with broken (NaN) positions per side and among Reactor troops; units locked on a broken target; Thieves and Elves; units faster than float max
- Reactor troops alive, idle, spawned and skipped at the cap
- this battle's kills, deaths, hits and Steel Coat blocks, and the last second's hits, kills and castle shots
- hits and damage taken by the castle, with the top attackers
- enemy kills by killer, and separately for enemies at broken positions

When a battle ends, the full stats stay on screen as "Last battle", with how and when it ended, until the next battle's first update.

### Real stats card (replaces the plot popup)

Hovering a plot shows a redesigned card instead of the game's popup, with the numbers combat actually uses. **F10** switches back to the game's popup (config `Display.RealPopupStats`, key `Keys.RealStatsKey`); hover again to refresh. While you drag a card onto a plot, the game's own popup (with its next-level preview) is shown instead. Display only: nothing in the game changes.

Layout: a header in the king's colour with the card icon, name, unit count and type; the description; a stats table showing each value combat actually uses, with "(MAX)" when it is at its limit; enchantments (icon, name and stack count, one per row); the level; and a footer with the frame rate, game speed and unit count used for the estimates.

The rules come from the [combat caps write-up](https://github.com/zmunro/9kings/blob/main/docs/combat-caps-technical.md):

- **HP / unit:** capped at 1e9 for the whole bundle (so a bundle of k shows at most 1e9/k per unit). Reactor troops have no cap. Not shown for buildings, which never lose HP.
- **Damage / hit:** capped at 1e9 by the receiver. Troop bundles hit as one. Infinity skips the cap. **Crit hit** is shown when crits are possible.
- **Hits / sec:** an estimate per game second. It uses the type's rate cap (31/s troops, 51/s buildings, 9/s Hourglass, none for Reactor troops), the double advance (about 1 hit per 2.2 attack delays), and your current frame rate, game speed and unit count (one attack per update; troops update every ceil(units / 700) frames). Castle shots use their own single-advance schedule. The double advance comes from the code and hasn't been measured in play yet.
- **Move speed:** capped at the game's walk-speed cap. Reactor troops above float max (~3.4e38) show "BROKEN", because their positions become NaN.
- **Reactor:** rays per attack, and troops alive out of the shared 999 cap.
- **Crit chance**, **Stacks**, **Projectiles** and **Attack type** (melee or ranged) where they apply.

## Requirements

- A Mac with 9 Kings from Steam (tested target: 1.0.5, Apple Silicon; Intel works too).
- The .NET SDK 8 or newer, to build. User-local install, no admin password: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` (installs to `~/.dotnet`).

## Install

From a clone of this repo, with the game closed:

```bash
sh scripts/fetch-bepinex.sh
```

```bash
sh scripts/build.sh
```

```bash
sh scripts/install.sh
```

1. `fetch-bepinex.sh` downloads the official [BepInEx 5.4.23.6 macOS universal](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) zip into `vendor/` and checks its SHA-256.
2. `build.sh` builds `build/NineKingsCombatLog.dll` against your installed game.
3. `install.sh` copies into the game folder (`~/Library/Application Support/Steam/steamapps/common/9 Kings`): `BepInEx/core`, `libdoorstop.dylib`, the plugin in `BepInEx/plugins/NineKingsCombatLog/`, and the launcher `combatlog-run.sh` + `CombatLog.app`. It doesn't touch `9Kings.app`. If your game is elsewhere, pass the folder that contains `9Kings.app` as an argument.
4. In Steam: right-click **9 Kings → Properties → General → Launch Options** and paste the line the installer printed (it's also on the clipboard):

   ```
   "/Users/<you>/Library/Application Support/Steam/steamapps/common/9 Kings/CombatLog.app" %command%
   ```

5. Start the game from Steam. A panel titled "Combat logger 0.7.7" appears on the left, below the gold counter. `BepInEx/LogOutput.log` should contain `9 Kings Combat Logger 0.7.7 loaded`.

**Why a launcher app?** Steam on Apple Silicon runs a shell-script launch option under Rosetta (x86_64). Steam opens an app bundle natively, so `CombatLog.app` starts the game as arm64 with BepInEx's Doorstop loader attached. Running natively matters here, because frame rate changes how combat plays out. The approach comes from [rashadnaqeeb/9kings-access](https://github.com/rashadnaqeeb/9kings-access) (MIT).

## Uninstall

With the game closed:

```bash
sh scripts/uninstall.sh
```

Then clear the Launch Options box in Steam. The script removes the plugin and the launcher. It also removes BepInEx if this installer put it there. Your logs in `BepInEx/NineKingsCombatLog/` are kept; add `--delete-logs` to remove them too. To be certain the game is back to stock, run Steam's **Properties → Installed Files → Verify integrity of game files**.

## How to capture a stalled fight

1. Play single player as usual. You don't need to do anything special. Every battle is logged.
2. When a fight stalls (enemies-left bar stuck at 1–2, nothing moving):
   - Press **F8** once. The top-left line confirms "Snapshot written".
   - Note roughly what you see: where the rainbow units are, which units flash when "STALEMATE" ticks, and the enemies-left number.
   - Wait 30–60 s and press **F8** again, so there are two snapshots to compare.
   - If you like, test the focus effect: switch to another app for ~30 s, come back, and press **F8**. The log records focus changes and frame rates.
3. Let the battle finish, or quit the game. Don't forfeit if you can avoid it.
4. Send the newest file from `~/Library/Application Support/Steam/steamapps/common/9 Kings/BepInEx/NineKingsCombatLog/`, plus `BepInEx/LogOutput.log`. To open the folder in Finder:

   ```bash
   open "$HOME/Library/Application Support/Steam/steamapps/common/9 Kings/BepInEx/NineKingsCombatLog"
   ```

The log contains only game state (unit stats, positions, counters, settings). It holds no account or personal data, apart from the screen size and the file's own timestamps.

## Quick analysis

```bash
python3 tools/summarize.py "<path to combat-....jsonl>"
```

This prints one block per battle (duration, how it ended, stalemate times, alive counters versus units actually alive), plus the latest snapshot's suspicious units: unreachable positions, uncounted or untargetable enemies, and immune units.

## Building notes

- Target `net472`, BepInEx 5.4.23.6, HarmonyX. References come from the game's `Contents/Resources/Data/Managed` and `vendor/bepinex/BepInEx/core`. Override paths with `-p:GameDir=...`.
- `decompiled/` is git-ignored. To read the game code locally, use `ilspycmd -p -o decompiled/acs "<Managed>/Assembly-CSharp.dll"`. Never commit its output.

## License

MIT for the code in this repo. BepInEx and Doorstop are LGPL-2.1 and are downloaded from their official release, not redistributed here. 9 Kings belongs to its developers. This project is unofficial.
