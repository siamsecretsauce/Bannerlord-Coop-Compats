# Heal on Kill Fix

Makes the life leech in Heal on Kill (healing by a percentage of the damage you do) work again on Bannerlord 1.5.7.

| | |
|---|---|
| Version | 1.0.0 |
| Game | 1.5.7 |
| Heal on Kill | 1.0.2.2 |
| Bannerlord Coop | 0.1.9, also works in single player |
| Needed on | only the PCs of players who want it |

This is an unofficial module. It contains no code or files from Heal on Kill or the game, and it does not change theirs.

## Cause

Heal on Kill overrides a `MissionBehavior.OnRegisterBlow` that takes a `GameEntity`. The game now calls one that takes a
`WeakGameEntity`, so the mod's method never runs. This happens in single player too. Healing per kill uses another
method and still works.

## What the module does

`src/HealOnKillFix.cs` adds a small mission behaviour that receives each hit from the game and passes it on to the
mod's own method. The mod then does the healing with your own settings.

## Install

1. Close the game.
2. Unzip `HealOnKillFix.zip` from this repository's [Downloads](../../Downloads) folder into the game's `Modules` folder.
   Keep the folder name `DedicatedServer.HealOnKillFix`.
3. Turn it on below Heal on Kill.

If you have an older copy in a folder called `HealOnKillFix`, delete that one first.

The id starts with `DedicatedServer.` because Coop's join check skips such modules. That way each player can choose
whether to use it, and the server doesn't need it. Don't remove the prefix.

To test it, set Player Life Leech to 50% and every per kill amount to 0, get hurt, then hit an enemy without killing them.
Keep the mod's AI healing options off in co-op.

## Testing so far

8 automated checks pass with the real mod and game files. Healing by fixed HP and by percentage is confirmed in game.

## Build

With the .NET SDK, which downloads the netstandard reference files the first time:

```powershell
dotnet build HealOnKillFix.csproj -c Release -p:GameBin="D:\...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client"
```

Put the DLL in `bin\Win64_Shipping_Client` next to the two files in `module`. The released DLL was built from this source
with Roslyn on Linux. This project file has not been tried yet.

## Run the tests

This needs the .NET 10 SDK and your own copies of the game and the mod:

```powershell
$env:GAME_BIN    = "...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client"
$env:SANDBOX_BIN = "...\Modules\SandBox\bin\Win64_Shipping_Client"
$env:MODULES_DIR = "...\folder that holds the Heal on Kill, MCM and other module folders"
$env:HARMONY_BIN = "...\folder with a .NET build of 0Harmony.dll 2.4.2, such as the dedicated server's bin folder"
$env:MODULE_DLL  = "...\HealOnKillFix.dll"
dotnet run --project tests\Tests.csproj -c Release
```

## Credits and licence

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE). Heal on Kill, Bannerlord Coop and Mount & Blade
II: Bannerlord belong to their own authors.
