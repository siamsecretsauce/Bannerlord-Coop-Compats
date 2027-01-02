# Coop Settings Sync

Gives every player the host's mod settings while they play on a Bannerlord Coop dedicated server. It works with the game's
own launcher.

| | |
|---|---|
| Version | 1.1.1 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Settings it can set | everything in Mod Options (Mod Configuration Menu v5), and Useful Companions 0.5.5 |
| Needed on | the dedicated server and every player's PC |

This is an unofficial module. It contains no code or files from Bannerlord Coop, Mod Configuration Menu, NoHarmony or any
other mod, and it does not change theirs.

## Install

1. Unzip `CoopSettingsSync.zip` from this repository's [Downloads](../../Downloads) folder into the server's
   `engine\Modules` folder and into the `Modules` folder of every player's game.
2. Turn it on everywhere, below Coop.
3. On the server, copy the settings files you want to enforce into `CoopSettingsSync\Settings`. They are in
   `Documents\Mount and Blade II Bannerlord\Configs\ModSettings` on the PC where you chose the settings:
   - **Most mods:** the mod's `.json` file, such as `Global\HoK\HealOnKill_v1.json`. Keep the file's name.
   - **Useful Companions:** the whole `UsefulCompanions` folder with its `config.xml`.
4. Start the server. `CoopSettingsSync.log` in the module's folder lists the files and how many settings it found.

Only the files you put there are enforced, and only the rules in them. Matters of taste stay each player's own: cameras, messages, sounds, effects and
graphics. `Settings\PersonalSettings.txt` lists them. Add or delete names there as you like. For a mod that isn't in the list, everything in
its file is the same for everyone until you add a line for it.

**Updating?** Copy the new files over the old ones. If you delete the server's folder first, your settings files go with it, and then nothing is
enforced. Players are told in the world when a server has no settings files.

## What players notice

- A joining player gets the settings before the world is loaded, so nobody has to copy files or restart.
- A message in the world names the mods whose settings come from the server.
- A rule changed in Mod Options jumps back within two seconds.
- After leaving, every player has their own settings again. Their files are not replaced.
- When the host saves a file on the server, everyone gets the new values within a few seconds.

## Limits

- **It doesn't make a mod run on the server.** Anything the server decides, such as daily events, still needs a mod or patch
  that works there. From 1.0.1 on, mods that do run there use the same files, and not the settings saved on the hosting PC.
- Xorberax Coop Compat (from 1.0.3), Coop Server Mod Runner (1.0.1), Bellum Civile Coop Compat (1.18.3) and Useful Companions
  Coop Compat read this folder themselves, so one copy of each file is enough. They need a server restart after a change.
  Players get the rules of banks, scholars, training and work from Xorberax Coop Compat. From 1.0.2 on the battle settings in the
  same file, such as Deadly Combat and Cut Through, are sent from here.
- A few mods only read a setting when the game starts. The log names settings whose author marks them that way.
- Mods with their own settings files, such as RTS Camera, are not covered.
- It keeps honest players in line. It is no protection against a modified game.

## How it works

`src/Core/Server.cs` reads the files, looks for changes every five seconds and answers the first message of every joining
player. `src/Core/Client.cs` remembers the player's own values, puts the server's in, checks them every two seconds and puts
the player's own back when the session ends. `src/Core/Targets.cs` finds the settings of Mod Configuration Menu and NoHarmony
mods by name. Only settings that a mod on that PC really has are changed, and the server can't send files or code.

Useful Companions decides when the game starts which parts of it are active. Before the world is loaded the module lets it
decide again, so its on/off settings count without a restart.

`src/Loader` is the small DLL that the game reads first. It needs nothing of Coop and loads the rest once Coop is there.

## Testing so far

50 automated checks pass with the real Heal on Kill, ForgeMaster, Useful Companions, Mod Configuration Menu and Coop files,
plus a test that starts the module in the game's own order on .NET and Mono. The connection and the campaign are simulated.
In real sessions a changed rule jumped back and the player was told why, while personal settings (1.1.0) could be changed and saved.

**Fixed in 1.1.1:** while a player joins there is a campaign but no character yet, and the game throws when it is asked for one. Every version up to
1.1.0 asked, and switched itself off after 20 errors, which takes about five seconds. The server's values were in place by then, but changes were
no longer undone. The same is now tested with the game's own code.

This was found by reading the code, not seen in a real session. A session in which no rule was enforced had another cause: the settings files were
missing after the server's folder had been replaced in an update. From 1.1.1 on players are told when that is the case.

## Build

On Windows, using the C# compiler that comes with it:

```powershell
.\build.ps1 -GameBin "D:\...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Modules\Coop\bin\Win64_Shipping_Client"
```

The released DLLs were built from this source with Roslyn on Linux. `build.ps1` itself hasn't been tried on a Windows PC yet.

## Run the tests

This needs the .NET 10 SDK and your own copies of the game and the mods:

```powershell
$env:GAME_BIN    = "...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client"
$env:COOP_BIN    = "...\Modules\Coop\bin\Win64_Shipping_Client"
$env:MODULES_DIR = "...\folder that holds the HealOnKill, ForgeMaster, UsefulCompanions and Bannerlord.MBOptionScreen folders"
$env:MODULE_DLL  = "...\CoopSettingsSync\bin\Win64_Shipping_Client\CoopSettingsSync.dll"
dotnet run --project tests\Tests.csproj -c Release
dotnet run --project tests\loading\LoadingTests.csproj -c Release
```

## Credits and licence

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE). Bannerlord Coop, the other mods and Mount & Blade
II: Bannerlord belong to their own authors.
