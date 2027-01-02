# Raise your Banner Coop Compat

Makes the mod Raise your Banner work in Bannerlord Coop battles: every player sees the same soldiers with the same banners, and no
extra soldiers appear.

| | |
|---|---|
| Version | 1.0.0 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Raise your Banner | 17.1.1 |
| Needed on | the dedicated server and every player's PC (the server has nothing to do) |

This is an unofficial module. It contains no code or files from Raise your Banner, Bannerlord Coop or the game.

## Status

It passes its automated tests. It has not been played in a real session yet.

## Cause

In a Coop battle each soldier is run by one PC. The others show a copy. Raise your Banner doesn't know that. In the tests, with the real
DLLs of both mods:

- **RYB Mode on (default): every PC adds its own extra bearers**, also next to the copies. Coop passes most of them on, so with more players
  there are more of them. Coop notes their weapons before the mod gives them the banner. The copies then hold something else than
  the man himself, and Coop holds back every move of such a copy.
- **Bearers added for reinforcements are known to one PC only.** The mod adds them while Coop builds a copy, and Coop doesn't look
  then. That PC's AI runs them. Coop drops their blows against other PCs' soldiers.
- **RYB Mode off: each PC picks other men** and takes the weapons from copies too. Those copies can't make their moves either.

Extra bearers count as soldiers of their side when Coop checks whether a side is beaten, but not as casualties.

That probably explains soldiers who seem stuck or ignore orders. It is not proven in a real game.

## What the module does

- In a co-op battle it takes the mod's battle code out and stands in for it. It uses the mod's settings, banner lists and way to equip a bearer.
- **The PC that runs a soldier gives him the banner while he is being built.** Coop reads his weapons right after that and sends them to
  the others, also to players who join later. So the copies arrive with the banner, and no messages of this module are needed.
- **Nobody is added.** Soldiers become bearers, as with RYB Mode off. They keep their shield and get a sword and the banner.
- **Who becomes one** is worked out from the number the server gave the soldier and his troop type. It doesn't depend on order or luck.
- **Banners on spears** only change how a spear looks. Coop doesn't send looks, so every PC works them out by the same rule.
- It patches nothing. Outside co-op battles it does nothing at all.
- If a name it needs is missing in another version of Coop or the mod, it writes one line to the log and the mod does nothing in co-op battles.

## Install

Unzip `RaiseYourBannerCoopCompat.zip` into the server's `engine\Modules` folder and into `Modules` on every PC. Turn it on everywhere, with
Raise your Banner, below Coop and that mod. Coop compares module lists, so the server has to list both too.

## Settings

The module has none. The mod's own settings count, from Mod Options or `config.xml`, read at the start of each battle:

- **Each player's settings count for the soldiers his PC runs.** That is his own party. The host's PC also runs the enemy and the lords.
- **Different settings don't break a battle.** Everybody still sees the same weapons and banners. Only spears can look different.
- For the same rules everywhere, set the same values on every PC. Coop Settings Sync can do that for Mod Options. Each log shows the
  settings its PC used.
- RYB Mode only decides whose banners are used, as in the mod: on, those of the kingdom; off, those of the soldier's own people.

## Known limits

- The ratios are chances. A small group can have no banner or more than its share.
- "Spawned bearers don't attack" and "Banner Drop Percentage" do nothing in co-op. A fallen bearer drops the banner he holds, as the
  game does it. Raise your Banner's "fallen banner" item is not used.
- No torches from Raise your Torch, and no bandits with torches. At night the normal banner ratios count.
- Bearers have their banner already while you deploy. The game prefers such a man when it picks a formation's own banner bearer.
- The mod's link to PocColor is used but not tested, and neither are settings from Mod Options. The tests read `config.xml`.

## Automated tests

`tests/run.sh` tests the packaged zip. Up to three PCs run as processes that only exchange the bytes Coop would send. Real are Raise
your Banner with its data, and Coop's spawn capture, spawn records, copies, agent registry, damage router and death code. Made up are
the engine, the connection and the making of an agent. The faults above are shown first without the module. `tests/loading` starts the
module in the game's order on .NET and Mono, also with names missing.

They need the .NET 10 SDK and Mono. `MODULE_DLL` is set by `run.sh`. Set these for other machines: `GAME_BIN`, `SANDBOX_BIN` (the
folder with SandBox.dll), `COOP_BIN`, `RYB_MODULE` (the mod's folder), `HARMONY_BIN` (a folder with a .NET build of 0Harmony.dll, such as
the server's) and `REFS` (a folder with netstandard.dll and mscorlib.dll to compile against).

## Build

```powershell
.\build.ps1 -GameBin "D:\...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client"
```

The released DLLs were built from this source with Roslyn on Linux. `build.ps1` has not been tried on a Windows PC yet.

## Credits and licence

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE). Raise your Banner, Bannerlord Coop and Mount & Blade II:
Bannerlord belong to their own authors.
