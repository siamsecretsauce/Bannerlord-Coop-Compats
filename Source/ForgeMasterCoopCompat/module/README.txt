ForgeMaster Coop Compat 1.2.0 - for Bannerlord 1.5.7, Bannerlord Coop 0.1.9 and ForgeMaster 1.8.1

In co-op, an item made in ForgeMaster's own Forge tab exists on one PC only: after a relog it is gone and the materials are back.
With this module the server makes the item, so it stays. Melting down in that tab too.
Since 1.1.0 ForgeMaster's endless stamina and stamina cost also count in the game's own tabs (Smelt, Refine, Craft),
and since 1.2.0 its four experience settings do too.
It has passed automated tests, but has not been played in a real session yet.

INSTALL
1. Stop the server, close the game and back up the server's save.
2. Copy ForgeMasterCoopCompat into the server's engine\Modules folder AND into the game's Modules folder on every PC.
3. Turn it on everywhere, below Coop and ForgeMaster.

GOOD TO KNOW
- An order for many items is made one by one, so 50 items take a few seconds.
- Costs and qualities come from ForgeMaster's settings on your PC. Share them with Coop Settings Sync, so they are the same for all.
- Endless stamina has two switches in ForgeMaster: one for the player and one for companions.
- Experience from crafting orders: the setting multiplies the whole reward. In single player it is only a small part of it.
- How fast stamina comes back is a setting of Coop's server, not of ForgeMaster.
- If something doesn't work, send ForgeMasterCoopCompat.log from this folder, from the server and from your PC.

Unofficial. Contains nothing from ForgeMaster, Bannerlord Coop or the game. Written with Claude. GPL-3.0.
