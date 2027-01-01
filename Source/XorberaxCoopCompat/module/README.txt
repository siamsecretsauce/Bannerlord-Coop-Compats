Xorberax Coop Compat 1.0.1
For Bannerlord 1.5.7, Bannerlord Coop 0.1.9 and Xorberax's Legacy 1.0.8.8.

Makes the banks, scholars, troop training and honest work of Xorberax's Legacy work in co-op.
It has passed automated tests but has not been played in a real session yet. Back up the server's save first.
1.0.1 fixes "could not be loaded due to a missing or conflicting dependency" at the start.

INSTALL
1. Stop the server and close the game.
2. Copy XorberaxCoopCompat into the server's engine\Modules folder AND into the game's Modules
   folder on every player's PC. Turn it on everywhere, below Coop and Xorberax's Legacy.
   Leave Xorberax's Legacy in the server's mod list as it is. The server skips its code, which is right.
3. On every PC, turn the four features back on in the mod's settings and restart the game.

SETTINGS
The server's settings count for everybody. Copy
  Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Global\XorberaxLegacy\XorberaxLegacy.json
from your PC into a new folder named Settings inside this module's folder on the server. Without it the mod's defaults
are used. A feature that is off in that file is off for everyone.

If something doesn't work, look at XorberaxCoopCompat.log in this folder, on the server and on the PC.

Before removing the module, withdraw your money and repay your loans. The save keeps working without it.

Unofficial. Contains nothing from Xorberax's Legacy, Bannerlord Coop or the game. Written with Claude. GPL-3.0 licence.
