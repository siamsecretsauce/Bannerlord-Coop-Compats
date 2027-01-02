Raise your Banner Coop Compat 1.1.1
For Bannerlord 1.5.7, Bannerlord Coop 0.1.9 and Raise your Banner 17.1.1.

Makes Raise your Banner work in co-op battles. All players see the same bearers with the same banners, and nobody gets stuck.
It has passed automated tests and runs well with one player on a live server so far. Several players are still to be tested.

INSTALL
1. Stop the server and close the game.
2. Copy RaiseYourBannerCoopCompat into the server's engine\Modules folder AND into the game's Modules folder on every player's PC.
3. Turn it on everywhere, together with Raise your Banner. Put it below Coop and Raise your Banner.
4. If the server stops while starting and its rgl_log ends after "Loading packages ... RaiseYourBanner/Assets", delete the folder
   Assets in RaiseYourBanner ON THE SERVER ONLY. Every player's PC needs it.

IN A CO-OP BATTLE
- "Spawn Banner Bearers" on (the mod's default): extra bearers come when the battle starts. They are not part of your party and are gone
  after it. They can be killed.
- "Spawn Banner Bearers" off: some of your soldiers become bearers. They fight with a sword.
- The ratios are chances. With 1 in 17, a group of 17 can have none or two.
- "Banner Drop Percentage" does nothing. A fallen bearer drops his banner.
- No torches from Raise your Torch.

SETTINGS FROM THE SERVER
This module has none. It follows the mod's own. For the same rules for everyone, put RaiseYourBanner_MCM.json into the Settings folder of
Coop Settings Sync on the server. It is in Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Global\RaiseYourBanner.

Single player and custom battles are as without this module.

If something doesn't work, send RaiseYourBannerCoopCompat.log from this folder, from two players of the same battle.

Unofficial. Contains nothing from Raise your Banner, Bannerlord Coop or the game. Written with Claude. GPL-3.0 licence.
