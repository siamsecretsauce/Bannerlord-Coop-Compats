# Coop Server Mod Runner

Makes Auto Resolve Rebalanced and Cultural Integration take effect on a Bannerlord Coop dedicated server.

| | |
|---|---|
| Version | 1.0.1 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Auto Resolve Rebalanced | 1.57.0 |
| Cultural Integration | 1.0.2 |
| Needed on | the dedicated server only |

This is an unofficial module. It contains no code or files from either mod, Bannerlord Coop or the game, and it does not
change theirs.

## Cause

Both mods carry the tag `DedicatedServerType` = `none`, so a dedicated server loads them but skips their code. In Coop the
server works out auto-resolved battles and daily changes. The mods therefore run only where they can't do anything.

## What the module does

It finds the copies of the two mods already installed on the server and starts their code there, with the settings saved
in their option files. Cultural Integration is made to count the realm of every player instead of one.

## Install

1. Stop the server and back up its save.
2. Unzip `CoopServerModRunner.zip` from this repository's [Downloads](../../Downloads) folder into the server's
   `engine\Modules` folder. Keep the folder name `DedicatedServer.ServerModRunner`.
3. Turn it on at the bottom of the load order. Leave both mods, Mod Configuration Menu and UIExtenderEx turned on.
4. If the server runs on another PC than the one you set the options on, copy `AutoResolveRebalanced.json` and
   `CulturalIntegration_v1.json` from `Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Global` (look in its
   subfolders too) into this module's `Settings` folder, or into `CoopSettingsSync\Settings`, which comes first.
5. Start the server and open `CoopServerModRunner.log` in the module's folder. Each mod should have a line with "running
   on the server".

The id starts with `DedicatedServer.` because Coop's join check skips such modules, so players can join without it. The
prefix doesn't stop the server from running it. That would take the tag described above, which this module doesn't have.

## Good to know

- The first time Cultural Integration runs in a world, towns and castles that players already hold count as fully
  integrated. That is how the mod itself treats an existing world.
- "Adopt Your Culture at Full Integration" (off by default) changes the world for good. Players see the new culture only
  after they join again.
- The numbers in a player's tooltips come from their own PC and can be a little behind the server.
- To remove it, turn it off and delete its folder. Cultural Integration's progress stays in the save unused.

## Testing so far

12 automated checks pass with the real mods and game files on a simulated server. On a real server both mods
run, according to the log, and Cultural Integration's loyalty drift and integration modifiers show up in the towns'
calculations. Simulated battles are still being watched.

## Build

On Windows, using the C# compiler that comes with it:

```powershell
.\build.ps1 -GameBin "D:\...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Modules\Coop\bin\Win64_Shipping_Client" -McmBin "D:\...\Modules\Bannerlord.MBOptionScreen\bin\Win64_Shipping_Client"
```

The result is in `build\`. The released DLLs were built from this source with Roslyn on Linux. `build.ps1` itself hasn't
been tried on a Windows PC yet.

## Run the tests

This needs the .NET 10 SDK and your own copies of the game and mod files. Put the built module in a `Modules` folder next
to `AutoResolveRebalanced`, `CulturalIntegration`, `Bannerlord.MBOptionScreen` and `Bannerlord.UIExtenderEx`, copy the two
files from `tests\Settings` into its `Settings` folder, then:

```powershell
$env:GAME_BIN    = "...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client"
$env:SANDBOX_BIN = "...\Modules\SandBox\bin\Win64_Shipping_Client"
$env:HARMONY_BIN = "...\folder with a .NET build of 0Harmony.dll 2.4.2, such as the dedicated server's bin folder"
dotnet run --project tests\Tests.csproj -c Release -- "...\Modules\DedicatedServer.ServerModRunner\bin\Win64_Shipping_Server\CoopServerModRunner.dll"
```

## Credits and licence

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE). Auto Resolve Rebalanced, Cultural Integration,
Bannerlord Coop and Mount & Blade II: Bannerlord belong to their own authors.
