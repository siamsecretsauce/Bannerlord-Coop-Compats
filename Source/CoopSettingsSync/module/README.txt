Coop Settings Sync 1.1.1 - for Bannerlord 1.5.7 and Bannerlord Coop 0.1.9

Gives every player the host's mod settings while they are on the server. Works with the game's own launcher.

INSTALL
1. Copy the folder CoopSettingsSync into the Modules folder of the server (engine\Modules) and of every player's game.
2. Turn it on everywhere, below Coop.
3. On the server, put the settings files you want to enforce into this module's Settings folder. SETTINGS.txt in there
   says which ones.

Rules are the same for everyone. Matters of taste stay each player's own: cameras, messages, sounds, effects and graphics.
Settings\PersonalSettings.txt on the server lists them, and you can change that list.

Players can still open Mod Options, but a changed rule jumps back to the server's. After they leave the server they
have their own settings again.

The server uses the same files for mods that run on it, and not the settings saved on the PC it runs on. Xorberax Coop
Compat, Bellum Civile Coop Compat 1.18.3, Coop Server Mod Runner 1.0.1 and Useful Companions Coop Compat read them
from this folder too, so one copy is enough. They need a server restart after a change.
It doesn't make a mod run on the server.

UPDATING FROM 1.1.0 OR OLDER
Update the server and every PC. When a world took more than a few seconds to load, older versions stopped enforcing the
rules on that PC until the game was restarted. Copy the new files over the old ones. Don't delete the server's folder first, because your
settings files are in it.

CoopSettingsSync.log in this folder says what was read and sent. Unofficial, GPL-3.0.
Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats
