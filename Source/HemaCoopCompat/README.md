# HEMA Coop Compat

Makes **HEMA Combat Animation Overhaul** usable in Bannerlord Coop with a dedicated server. For Artem's Cinematic Combat there is
[its own patch](../ArtemCoopCompat). Use one of the two mods, not both.

| | |
|---|---|
| Version | 1.0.0 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Mod | Combat Animation Overhaul 1.1.18 |
| Needed on | the dedicated server **and** every player's PC |

This is an unofficial module. It contains no code or files from this mod, Bannerlord Coop or the game.

## Status

It passes its automated tests. **It hasn't been tried in a real game yet.** Back up your world first.

Until January 2027 it was one patch with the one for Artem's Cinematic Combat, called Combat Animations Coop Compat. Delete that folder
(`CombatAnimationsCoopCompat`) everywhere. The fixes are the same.

## What it does

On the **server**:

- It keeps the mod's animation lists away from the engine. A dedicated server can't load these animations (1689 of them). Its engine warns
  about each missing one, and a warning can write a crash dump.
- It tells the engine not to write a crash dump for a warning. Real crashes still write one.

On **players' PCs**, only while connected through Coop:

- The mod picks the next swing of every soldier itself. It also did that for soldiers that another player's PC runs, and replaced the swing
  they really made. Now each PC only picks for its own soldiers, and Coop sends the rest.

Single player is left alone.

## Install

1. Stop the server, close the game and **back up the server's save**.
2. Copy `HemaCoopCompat` into the server's `engine\Modules` folder and into the game's `Modules` folder on every PC.
3. Turn it on everywhere, below Coop and Combat Animation Overhaul. Keep the mod in the server's list too, because Coop compares the lists.
4. Combat Animation Overhaul goes below Realistic Combat Adjustments.
5. Every player needs the combat mods in the **same order**: Coop sends animations as numbers, and the order decides the numbers. Each
   PC writes a check number to the log at the first battle. It has to be the same for everyone.

## Settings

`Settings\HemaCoopCompat.ini` has two lines for the server. Nothing needs to be set on a player's PC.

## Build and test

`build.ps1` builds both DLLs with the compiler that comes with Windows. `tests/run.sh` runs the mod's, Coop's and the game's real DLLs
with a stand-in for the engine, each test also without the module. The mods' `project.mbproj` files and the game's own action lists were
not available; `tests/stage.py` makes stand-ins for them, and reads the animation lists of other combat mods for that.

GPL-3.0. The code was written with Claude (Anthropic's AI model).
