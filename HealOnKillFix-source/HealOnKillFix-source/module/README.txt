Heal on Kill Fix v1.0.0
For Heal on Kill 1.0.2.2 on Bannerlord 1.5.7. Works in single player and in Bannerlord Coop 0.1.9.

Heal on Kill's life leech (healing by a percentage of the damage you do) doesn't work on this game version, because the
game changed the function it relies on. Healing per kill still works. This small module passes each hit on to the mod,
which then uses your own settings. It contains nothing from Heal on Kill and does not change its files.

INSTALL (each player who wants it; the server doesn't need it)
1. Close the game and copy DedicatedServer.HealOnKillFix into the game's Modules folder.
2. Turn it on below Heal on Kill.

TEST
Set Player Life Leech to 50% and every per kill amount to 0, get hurt, then hit an enemy without killing them. With
"Log Player Healing to Chat" on, the mod reports the healing.

Keep the mod's AI healing options off in co-op.

REMOVE
Turn it off and delete its folder. It adds nothing to the save.
