# Raise your Banner Coop Compat

Makes the mod Raise your Banner work in Bannerlord Coop battles: every player sees the same bearers with the same banners, and nobody
gets stuck. Both ways of the mod work: extra banner bearers, or soldiers who carry the banners themselves.

| | |
|---|---|
| Version | 1.1.1 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Raise your Banner | 17.1.1 |
| Needed on | the dedicated server and every player's PC (the server has nothing to do) |

This is an unofficial module. It contains no code or files from Raise your Banner, Bannerlord Coop or the game.

## Status

It passes its automated tests. On a live server it has run well with one player so far. Several players are still to be tested.

## Cause

In a Coop battle each soldier is run by one PC. The others show a copy. Raise your Banner doesn't know that. In the tests, with the real
DLLs of both mods:

- **"Spawn Banner Bearers" on (default): every PC adds its own extra bearers**, also next to the copies. Coop passes most of them on, so with more players
  there are more of them. Coop notes their weapons before the mod gives them the banner. The copies then hold something else than
  the man himself, and Coop holds back every move of such a copy.
- **Bearers added for reinforcements are known to one PC only.** The mod adds them while Coop builds a copy, and Coop doesn't look
  then. That PC's AI runs them. Coop drops their blows against other PCs' soldiers.
- **"Spawn Banner Bearers" off: each PC picks other men** and takes the weapons from copies too. Those copies can't make their moves either.

Extra bearers count as soldiers of their side when Coop checks whether a side is beaten, but not as casualties.

That probably explains soldiers who seem stuck or ignore orders. It is not proven in a real game.

## What the module does

- In a co-op battle it takes the mod's battle code out and stands in for it. It uses the mod's settings, banner lists and way to equip a bearer.
- **The PC that runs a soldier gives him the banner while he is being built.** Coop reads his weapons right after that and sends them to
  the others, also to players who join later. So the copies arrive with the banner, and no messages of this module are needed.
- **"Spawn Banner Bearers" on:** when the battle starts, and with every reinforcement, each PC adds bearers next to its own soldiers
  only, never next to copies. Such a bearer has his banner before Coop looks at him. So Coop knows him, and the others get one copy of him.
  He has his soldier's party, so he has its colours and leaves with it. His number is one that no soldier on the server has, so he is
  never counted as one of the party's soldiers, neither dead nor alive.
- **"Spawn Banner Bearers" off:** some soldiers become bearers. They keep their shield and get a sword and the banner.
- **Who becomes one** is worked out from the number the server gave the soldier and his troop type. It doesn't depend on order or luck.
- **Banners on spears** only change how a spear looks. Coop doesn't send looks, so every PC works them out by the same rule.
- It patches nothing. Outside co-op battles it does nothing at all.
- If a name it needs is missing in another version of Coop or the mod, it writes one line to the log and the mod does nothing in co-op battles.

## Install

Unzip `RaiseYourBannerCoopCompat.zip` into the server's `engine\Modules` folder and into `Modules` on every PC. Turn it on everywhere, with
Raise your Banner, below Coop and that mod. Coop compares module lists, so the server has to list both too.

If the server stops while starting and its `rgl_log_<number>.txt` ends after "Loading packages … RaiseYourBanner/Assets", delete the folder
`Assets` in `RaiseYourBanner` on the server. Only there: every PC needs it to draw the banners.

## Settings: from the server

The module has no settings. It only repairs the mod and follows the mod's own settings, read at the start of each battle. **Let the server
decide them**, so that the same rules count for everyone. Coop Settings Sync does that:

1. On the server, put `RaiseYourBanner_MCM.json` into `CoopSettingsSync\Settings`. It is in
   `Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Global\RaiseYourBanner` on the PC where you chose the settings.
   [RaiseYourBanner_MCM.json](RaiseYourBanner_MCM.json) has the mod's defaults.
2. Every player gets them when joining. A change in Mod Options jumps back. After leaving, everyone has his own again.

This was tested with the mod's real settings and Coop Settings Sync 1.1.1. Without it, each PC uses its own settings for the soldiers it runs.
That breaks nothing, but the sides then follow different rules.

| Setting | In `RaiseYourBanner_MCM.json` | |
|---|---|---|
| Spawn Banner Bearers | `RYBMode` | on: extra bearers. Off: soldiers carry the banners, and nobody is added |
| Spawned Banner Bearers Do Not Attack | `SpawnedBearerNoAttack` | also after another PC has taken over a bearer |
| Banner Drop Percentage | `DropPercentage` | does nothing in co-op |

## Known limits

- The ratios are chances. A small group can have no banner or more than its share.
- "Banner Drop Percentage" does nothing in co-op. A fallen bearer drops the banner he holds, as the game does it. Raise your Banner's
  "fallen banner" item is not used.
- Extra bearers count as soldiers when Coop checks whether a side is beaten. A side is beaten when they are dead or gone too.
- When an extra bearer dies, the server's log says `Casualty for ... ryb_banner_bearer ... dropped`. That is right: he was nobody's soldier.
- Near the largest number of soldiers that the game can take, soldiers carry the banners themselves, as in the mod.
- No torches from Raise your Torch, and no bandits with torches. At night the normal banner ratios count.
- With "Spawn Banner Bearers" off, bearers have their banner already while you deploy. The game prefers such a man when it picks a formation's own banner bearer.
- The mod's link to PocColor is used but not tested.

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
