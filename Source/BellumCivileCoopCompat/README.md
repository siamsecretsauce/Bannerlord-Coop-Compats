# Bellum Civile Coop Compat (Community Edition)

Makes [Bellum Civile](https://www.nexusmods.com/mountandblade2bannerlord/mods/10609) work in Bannerlord Coop with a dedicated server.

| | Version |
|---|---|
| This module | 1.18.4 |
| Bellum Civile | 1.5.10 only |
| Bannerlord | 1.5.7 |
| Bannerlord Coop | 0.1.9 |

This is an unofficial port of **Bellum Civile Coop Compat 1.17.2 by [PlueRyvius](https://github.com/PlueRyvius/ModderLords)**, who designed and wrote nearly all of it. That version was made for Bellum 1.5.9. This one is for 1.5.10 and doesn't need ModderLords. [CHANGES.md](CHANGES.md) lists what was changed. The changes were written with Claude.

**Not confirmed on a live server yet.** Up to 1.18.3 no world loaded on a server with ButterLib installed. The cause is found and fixed in 1.18.4, and a test now opens a session in the same way with the real mod, game, ButterLib and Coop files. Try it on a copy of your world first.

## What it does

Without this, every PC runs its own Bellum politics and nobody sees the same realm. With it, the server runs Bellum for everyone.

- Civil wars, court factions, titles, councils, feuds, treaties and successions happen on the server. All players see the same ones.
- Bellum's own buttons and conversations work. The server carries them out as you, with Bellum's checks and costs.
- When Bellum would ask you something, the server asks you. Bellum's AI doesn't decide for players.
- New in 1.5.10 and working: persuading a house to join your rebel faction, or as ruler to leave one.

The original [README](docs/README-1.17.2-original.txt) has the full list and what happens when a question isn't answered.

### Off in co-op

- Stepping aside for an heir, and continuing as another branch of your dynasty (new in 1.5.10). After your death you choose an heir or a regent as before.
- Persuading a house to change its court faction (new in 1.5.10).
- Bellum's own peace screen, betrothals of children, marshal campaigns, orders to armies and council tasks.
- After a civil war a player's house gets its reward at once. Bellum 1.5.10 would ask first.

## Install

1. Stop the server and **copy its save to a safe place**. Without that copy there is no clean way back.
2. Unzip `BellumCivileCoopCompat.zip` from this repository's [Downloads](../../Downloads) folder. Copy `BellumCivile.CoopCompat.Community` into the server's `engine\Modules` folder and into the game's `Modules` folder on every PC.
3. Turn it on everywhere, below Coop and Bellum Civile. Keep Bellum Civile, Harmony, Mod Configuration Menu and UIExtenderEx turned on, on the server too.
4. Turn off and delete the original `BellumCivile.CoopCompat` if you have it.
5. Copy `BellumCivileSettings_v1.json` from `Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Global\BellumCivile` on a PC into the module's `Settings` folder on the server. Without it the server uses Bellum's defaults.

Don't change Bellum's own files. Server tools may show it as "client code only". That is fine, because this module starts it.

### Check the server

Open `BellumCoopCompat.log` in the module's folder on the server. Look for:

```
Server: Bellum Civile v1.5.10 runs on this server, started from ...
Server: Bellum Civile joined the campaign (81 behaviours, ...)
```

If it says `does NOT run`, the reason is in the same line. Players can't join until that is solved: Coop then tells them that the kingdom decision types don't match.

## First start with a world you already play

- Bellum starts as if it had just been added. It makes titles, councils, court factions and laws from the world as it is that day.
- What each PC showed before was only on that PC. It is gone.
- Changes that Bellum on the PCs already sent to the server, such as kingdom votes, stay in the world.
- Bellum's quiet period at the start only counts for new worlds, so rebellions can begin soon.

## What to test first

Use a copy of your world.

1. Start the server, let a few days pass, save, restart and load. Titles and factions should still be there.
2. Join with two players in the same realm. Compare the Hierarchy and Factions tabs.
3. Found a faction, and persuade or pay a lord to join it. Both players should see him in it.
4. Hold a kingdom vote, and let one of Bellum's questions come up.
5. Let a civil war start and end.

When something goes wrong, keep `BellumCoopCompat.log` from the server and the PC, and Bellum's own log in `Documents\Mount and Blade II Bannerlord\Configs\ModLogs`.

## Limits

- All players need the same versions of everything.
- The server's Bellum settings decide. Use the same settings on the PCs, or some numbers on screen will be different.
- Texts the server writes are in the server's language.
- A player's PC reports whether a persuasion worked, and the server believes it. Only play with people you trust.

## Remove

Go back to the save from before the first start. A world that has run with Bellum loses all of Bellum's data at the first save without it. Realms and houses that Bellum founded stay, and nobody has tested how such a world goes on.

If a save holds Bellum's data and Bellum can't start, the server doesn't open it, because the next save would lose that data. New worlds and worlds without Bellum always open. To go on without Bellum for good, turn this module off.

## Build and test

`build.ps1` builds the module on Windows from your own game and Coop files. It needs the .NET SDK and downloads nothing. The game loads the small DLL from `src/Loader`, which then loads the rest. `run-tests.ps1` runs the tests with your own copies of the mods, and needs the .NET 10 SDK. Both scripts have an example at the top. They were written on Linux and haven't been run on Windows yet.

This folder contains no files from the game, Bannerlord Coop, Harmony, Mod Configuration Menu or Bellum Civile.

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE), as the original. The GPL-3.0 licence of the rest of this repository doesn't apply to this patch. You may use, change and share it for noncommercial purposes if the licence and this notice go with it:

> Required Notice: Copyright PlueRyvius (https://github.com/PlueRyvius/ModderLords)

Bellum Civile belongs to its author and has its own licence (CC BY-NC-SA 4.0). Nothing of it is included here.
