# Dismemberment Coop Compat

Lets all players in a Bannerlord Coop battle see the same limb come off with Cleave Dismemberment.

| | |
|---|---|
| Version | 1.1.0 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Cleave Dismemberment | 2.0.0 |
| Needed on | the dedicated server and every player's PC |

This is an unofficial module. It contains no code or files from Cleave Dismemberment, Bannerlord Coop or the game.

## Status

It passes its automated tests. It has not been played in a real session yet, and the server part has not run on a real server.

## Cause

In a Coop battle each soldier is run by one PC. Only that PC gets the whole blow, so only there the mod can work out a cut. The
others are just told that the man died. So:

- A limb came off for one player only, usually the host, even if another player struck the blow.
- If that player's camera was far away, nothing came off for anyone.
- On the other PCs every dead man fell as if hit on the head.
- The mod's slow motion, on by default, slowed down one PC with all the soldiers it runs.
- Axes and arrows of other players never took a limb.

The server skips the mod's code but still reads its list of animations, which it doesn't have. That very likely causes the
repeated dumps. It is not proven.

## What the module does

- **The PC that runs the soldier decides, once.** It sends the finished cut to the others, and they make the same one. That covers limbs, heads,
  half cuts, crushed and split heads, spilt guts, wounds and bent armour.
- **Cameras count for everyone.** A cut is made for each player who is near enough, by that player's own distance setting.
- **"Only you" means any player** in the mod's "who can cut" settings.
- **Slow motion is off** in co-op. So are living amputations, unless you allow them.
- **The server leaves out** the mod's two animation files. Players keep them.
- It changes no damage and no health. It patches only Cleave Dismemberment, never the game or Coop. In single player it does nothing.

## Install

Unzip `DismembermentCoopCompat.zip` into the server's `engine\Modules` folder and into `Modules` on every PC. Turn it on everywhere, with Cleave
Dismemberment, below Coop and that mod. Coop compares both, so the server has to list both too.

## Settings

`DismembermentCoopCompat.ini`, read when the game starts:

- `LivingAmputations` (off): allows the mod's "Soldiers who live on". The others see the limb gone, but not the limp.
- `WoundsAndDents` (on): share wounds and bent armour too.

- `ShowCuts` and `ShowWounds` (on): off hides them on your own screen only. The PC still decides them for the others. Spilt guts of soldiers that your PC
  runs are then hidden for everyone.

The mod's own settings count on the PC that runs the soldier. For the same chances everywhere, share its settings file with
Coop Settings Sync 1.1.0 or later: it leaves effects and graphics to each player.

## Known limits

- Eyes and teeth that fall out with a crushed head, and blood, can differ.
- The dead fall and lie differently on each PC. That is Coop's way.
- Arrow wounds by other players are not shown. Their arrows do count towards taking a limb.
- Somebody who joins later doesn't see earlier cuts. Coop doesn't send the dead to them either.
- A deadly hit of Xorberax's Deadly Combat on a soldier of the same PC kills him without a cut.

## Automated tests

`tests/run.sh` shows the calls. Three PCs run as three processes that only exchange the bytes Coop would send. Real are Cleave
Dismemberment's rules and geometry, the game's blow code, and Coop's damage, death and message code. Made up are the engine, the
connection and the making of the meshes. Every fault above is first shown without the module. `tests/loading` starts the module in
the game's order on .NET and Mono.

They need the .NET 10 SDK and these environment variables: `MODULE_DLL` (the built loader DLL), `GAME_BIN`, `COOP_BIN`,
`CLEAVE_BIN` and `HARMONY_BIN` (a folder with a .NET build of 0Harmony.dll, such as the server's).

## Build

```powershell
.\build.ps1 -GameBin "D:\...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Modules\Coop\bin\Win64_Shipping_Client"
```

The released DLLs were built from this source with Roslyn on Linux. `build.ps1` has not been tried on a Windows PC yet.

## Credits and licence

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE). Cleave Dismemberment, Bannerlord Coop and Mount &
Blade II: Bannerlord belong to their own authors.
