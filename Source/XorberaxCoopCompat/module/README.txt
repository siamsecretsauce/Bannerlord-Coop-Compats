Xorberax Coop Compat 1.0.5
For Bannerlord 1.5.7, Bannerlord Coop 0.1.9 and Xorberax's Legacy 1.0.8.8.

NEW IN 1.0.5
A world that took long to load while you joined could switch this module off on your PC until the game was restarted. Fixed.

Makes the banks, scholars, troop training and honest work of Xorberax's Legacy work in co-op.
Since 1.0.4 it also fixes two bugs of its battle parts, see BATTLES below.
Banks, loans, interest, scholars, training and honest work are confirmed on a real server. The battle fixes aren't yet. Back up the server's save first.

INSTALL
1. Stop the server and close the game.
2. Copy XorberaxCoopCompat into the server's engine\Modules folder AND into the game's Modules
   folder on every player's PC. Turn it on everywhere, below Coop and Xorberax's Legacy.
   Leave Xorberax's Legacy in the server's mod list as it is. The server skips its code, which is right.
3. On every PC, turn the four features back on in the mod's settings and restart the game.

BATTLES (new in 1.0.4)
- Deadly Combat killed other players' soldiers only on your own screen. On their PC, or the battle host's, they fought on.
  Now the PC that runs the soldier does the killing, so everybody sees the same.
- The shoulder camera could leave a dead soldier standing, unkillable, until the end of the battle. Fixed.
- Bleeding only starts from hits by soldiers of the same PC as the victim.

SETTINGS
The server's settings count for everybody. Copy
  Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Global\XorberaxLegacy\XorberaxLegacy.json
from your PC into CoopSettingsSync\Settings on the server if you use Coop Settings Sync, or else into the Settings folder
inside this module's folder there. If both are there, the one in CoopSettingsSync counts. Turn the four features on in the
mod's settings first. Without the copy, the server uses the same file of the Windows user that runs it, and the mod's
defaults if there is none. A feature that is off in that file is off for everyone.

If something doesn't work, look at XorberaxCoopCompat.log in this folder, on the server and on the PC.

Before removing the module, withdraw your money and repay your loans. The save keeps working without it.

Unofficial. Contains nothing from Xorberax's Legacy, Bannerlord Coop or the game. Written with Claude. GPL-3.0 licence.
