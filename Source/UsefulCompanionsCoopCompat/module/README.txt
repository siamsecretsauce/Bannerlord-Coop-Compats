Useful Companions Coop Compat 1.0.2
For Bannerlord 1.5.7, Bannerlord Coop 0.1.9 and Useful Companions 0.5.5.

NEW IN 1.0.2
A world that took long to load while you joined could switch this module off on your PC until the game was restarted. Fixed.

Makes the quartermaster of Useful Companions buy food in co-op, and brings back most of what the mod does every day.
It has passed automated tests and loads on a real server. Its features are not confirmed in a real session yet. Back up the server's save first.

INSTALL
1. Stop the server and close the game.
2. Copy UsefulCompanionsCoopCompat into the server's engine\Modules folder AND into the game's Modules folder on every
   player's PC. Turn it on everywhere, below Coop and Useful Companions.
   Leave Useful Companions in the server's mod list as it is. The server skips its code, which is right.

THE QUARTERMASTER
Make a companion quartermaster of your party, talk to them and choose what they should do. They buy when your party LEAVES
a town or village, up to the chosen days of food and the chosen part of your gold. A message says what was bought, or why
nothing could be bought. No message means that you had enough food.

SETTINGS
Settings\SETTINGS.txt says how the host can switch parts off. Only the server's copy counts. With Coop Settings Sync, the mod's own
config.xml belongs into CoopSettingsSync\Settings\UsefulCompanions instead.

NOT IN CO-OP
Luring bandits out of a hideout is greyed out.

If something doesn't work, look at UsefulCompanionsCoopCompat.log in this folder, on the server and on the PC. The server's
log has a line for every shopping trip.

You can remove the module at any time. The save keeps working without it.

Unofficial. Contains nothing from Useful Companions, Bannerlord Coop or the game. Written with Claude. GPL-3.0 licence.
Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats
