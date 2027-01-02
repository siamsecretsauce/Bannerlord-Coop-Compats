Coop Server Mod Runner v1.0.2
For Bannerlord 1.5.7 and Bannerlord Coop 0.1.9, with Auto Resolve Rebalanced 1.57.0 and Cultural Integration 1.0.2.

Both mods tell a dedicated server to skip their code. In Coop the server works out auto-resolved battles and daily
changes, so they then do nothing. This module starts the copies already installed on the server. It contains nothing
from either mod and does not change their files.

It has been tested outside the game with the real mods and game files, but not yet on a running server.

INSTALL (server only, players don't need it)
1. Stop the server and back up its save.
2. Copy the folder DedicatedServer.ServerModRunner into the server's engine\Modules folder.
3. Turn it on, at the bottom of the load order. Leave both mods, Mod Configuration Menu and UIExtenderEx turned on.

SETTINGS
The server can't open the mod options menu, so this reads the saved files. It looks in this order:
1. the folder CoopSettingsSync\Settings on the server, if you use Coop Settings Sync
2. Settings\AutoResolveRebalanced.json and Settings\CulturalIntegration_v1.json in this module's folder
3. Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Global on the server's PC
If the server runs on another PC, copy those two files into this module's Settings folder. Without them the mods use
their default settings. Restart the server after a change.

CHECK THAT IT WORKS
Open CoopServerModRunner.log in this module's folder after the server starts. Each mod should have a line with
"running on the server".

GOOD TO KNOW
- Cultural Integration counts the realm of every player. The first time it runs in a world, towns and castles that
  players already hold count as fully integrated. That is how the mod itself treats an existing world.
- "Adopt Your Culture at Full Integration" (off by default) changes the world for good. Players only see the new
  culture after they join again.
- The numbers in a player's tooltips come from their own PC and can be a little behind the server.

REMOVE
Turn it off and delete its folder. Cultural Integration's progress stays in the save unused.
