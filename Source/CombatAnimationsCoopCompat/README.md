# Combat Animations Coop Compat

Makes **Artem's Cinematic Combat** (with ArtemCore) or **HEMA Combat Animation Overhaul** usable in Bannerlord Coop with a dedicated
server. Use one of the two, not both.

| | |
|---|---|
| Version | 1.0.0 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Mods | Artem's Cinematic Combat 0.0.1, ArtemCore 1.0.6, Combat Animation Overhaul 1.1.18 |
| Needed on | the dedicated server **and** every player's PC |

This is an unofficial module. It contains no code or files from these mods, Bannerlord Coop or the game.

## Status

It passes its automated tests. **It hasn't been tried in a real game yet.** Back up your world first.

## What it does

On the **server**:

- It keeps the animation lists of Artem's Cinematic Combat, Combat Animation Overhaul and Cleave Dismemberment away from the engine.
  A dedicated server can't load these mods' animations. Its engine warns about each missing one, and a warning can write a crash dump.
- It tells the engine not to write a crash dump for a warning. Real crashes still write one.
- ArtemCore's calendar no longer listens to the campaign on the server. It asks for the player's hero, and a server has none. What the
  save holds of the calendar stays in the save.

On **players' PCs**, only while connected through Coop:

- Each PC only moves the soldiers that it runs itself. Artem's dodges, taunts and poses, and the swings that Combat Animation Overhaul
  picks, were also made for other players' soldiers.
- Kill moves, matched combat, master strikes and mercy kills need two soldiers that the same PC runs.
- Artem's moves are shown to the other players.
- No slow motion before a master strike, because it slows down your soldiers for everyone.
- A victim whose kill move was interrupted can be hit again.

Single player is left alone.

## What doesn't work

- Against an enemy that another player's PC runs, there are no kill moves, matched combat or master strikes. In most battles one PC runs
  the enemy, so the other players see few of their own.
- The sounds of Artem's moves are only heard on the PC that runs them.
- Notes in ArtemCore's calendar stay on your PC and are gone after you leave.

## Install

1. Stop the server, close the game and **back up the server's save**.
2. Copy `CombatAnimationsCoopCompat` into the server's `engine\Modules` folder and into the game's `Modules` folder on every PC.
3. Turn it on everywhere, below Coop and the combat mods. Keep the combat mod in the server's list too, because Coop compares the lists.
4. Every player needs the combat mods in the **same order**: Coop sends animations as numbers, and the order decides the numbers. Each
   PC writes a check number to the log at the first battle. It has to be the same for everyone.
5. Combat Animation Overhaul goes below Realistic Combat Adjustments.

## Settings

`Settings\CombatAnimationsCoopCompat.ini` explains each line. `[Server]` is read on the server, `[Battles]` on each player's own PC.

## Build and test

`build.ps1` builds both DLLs with the compiler that comes with Windows. `tests/run.sh` runs the mods', Coop's and the game's real DLLs
with a stand-in for the engine, each test also without the module. The mods' `project.mbproj` files and the game's own action lists were
not available; `tests/stage.py` makes stand-ins for them.

GPL-3.0.
