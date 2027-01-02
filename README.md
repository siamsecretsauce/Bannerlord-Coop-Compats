# Bannerlord Coop Compats

This is a dump for some of my slop, please feel free to make your own forks. I'm a monkey with a keyboard.

Small patches that make other people's mods behave in [Bannerlord Coop](https://github.com/Bannerlord-Coop-Team/BannerlordCoop/releases)
with a dedicated server. Made for **Bannerlord 1.5.7** and **Bannerlord Coop 0.1.9**. Other versions are untested.

## The patches

| Patch | What it fixes | Install on | Tested in game? |
|---|---|---|---|
| **Coop Banner Colour Fix** 1.2.1<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/CoopBannerColourFix.zip) · [Source](Source/CoopBannerColourFix) | Banners made with [Banner Editor](https://www.nexusmods.com/mountandblade2bannerlord/mods/4944) are lost or lose their colours after a relog or restart, or change when the kingdom's ruler edits theirs | Server **and** every player | Yes, also with 5 players in several kingdoms, for kingdom rulers, for a new kingdom, after a ruler's edit and after leaving a kingdom |
| **Xorberax Coop Compat** 1.0.5<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/XorberaxCoopCompat.zip) · [Source](Source/XorberaxCoopCompat) | Xorberax's Legacy: duplicated money and wiped accounts in the banks, plus scholars, troop training, honest work, and Deadly Combat in battles | Server **and** every player | Yes: banks, scholars, training and honest work, loans, penalties and interest, also after a server restart. Deadly Combat too, in two battles of about 1000 soldiers with 5 players |
| **Heal on Kill Fix** 1.0.0<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/HealOnKillFix.zip) · [Source](Source/HealOnKillFix) | Heal on Kill: healing by a percentage of damage does nothing. Also fixes it in single player | Only players who want it | Yes: healing by fixed HP and by percentage |
| **Coop Server Mod Runner** 1.0.2<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/CoopServerModRunner.zip) · [Source](Source/ServerModRunner) | Auto Resolve Rebalanced and Cultural Integration do nothing on a dedicated server | Server only | Yes: both mods run on the server, and Cultural Integration's loyalty drift and integration show up in the towns' numbers. Simulated battles look right so far |
| **Bellum Civile Coop Compat** 1.18.4<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/BellumCivileCoopCompat.zip) · [Source](Source/BellumCivileCoopCompat) | Bellum Civile 1.5.10: every PC ran its own politics. Now the server runs them for everyone. Port of [PlueRyvius's patch](https://github.com/PlueRyvius/ModderLords), no ModderLords needed. [Read this first](Source/BellumCivileCoopCompat/README.md): there is no clean way to remove it from a world later | Server **and** every player | **Not yet.** Up to 1.18.3 no world loaded on a live server. 1.18.4 fixes the cause, but hasn't run on one yet |
| **Coop Settings Sync** 1.1.1<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/CoopSettingsSync.zip) · [Source](Source/CoopSettingsSync) | Every player has their own mod settings. This gives everyone the host's rules, for mods in Mod Options and for Useful Companions. Cameras, messages and effects stay each player's own. Works with the game's own launcher | Server **and** every player | Yes: a changed rule jumps back and the player is told why, while personal settings can be changed and saved. Not yet: the fix of 1.1.1, for worlds that load slowly |
| **Useful Companions Coop Compat** 1.0.2<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/UsefulCompanionsCoopCompat.zip) · [Source](Source/UsefulCompanionsCoopCompat) | Useful Companions: the quartermaster never buys food, and daily companion and governor experience, prisoner recruiting and caravan guards don't work | Server **and** every player | Yes: the quartermaster buys food, also after a restart, and talking prisoners round works so far. The other features are not confirmed yet |
| **Artem's Cinematic Combat Coop Compat** 1.0.0<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/ArtemCoopCompat.zip) · [Source](Source/ArtemCoopCompat) | Artem's Cinematic Combat: the server stutters and keeps writing crash dumps, and in battles each PC also moves the soldiers of other players. Don't use the mod together with HEMA | Server **and** every player | **Not yet** |
| **HEMA Coop Compat** 1.0.0<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/HemaCoopCompat.zip) · [Source](Source/HemaCoopCompat) | HEMA Combat Animation Overhaul: the same two problems. Don't use the mod together with Artem's | Server **and** every player | **Not yet** |
| **Dismemberment Coop Compat** 1.1.0<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/DismembermentCoopCompat.zip) · [Source](Source/DismembermentCoopCompat) | Cleave Dismemberment: the server stutters and keeps writing crash dumps, and only one player sees a limb come off | Server **and** every player | Partly: gore shows and the server stays stable. Not yet with several players |
| **ForgeMaster Coop Compat** 1.2.0<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/ForgeMasterCoopCompat.zip) · [Source](Source/ForgeMasterCoopCompat) | ForgeMaster's own Forge tab: items are gone after a relog and the materials are back. Infinite stamina shows a full bar but still runs out, and the experience settings do nothing | Server **and** every player | Yes: forged items stay after a relog, and infinite stamina, the experience settings, forging, crafting, refining and smelting work |
| **Coop Reinforcements** 1.0.1<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/CoopReinforcements.zip) · [Source](Source/CoopReinforcements) | Replaces Reinforcement System, which doesn't work in co-op: nearby parties join a field battle of players while it is being fought | Server only | Partly: parties join on the right side, also battles in progress. Not yet: troop counts afterwards |
| **Coop Milestone Fix** 1.0.0<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/CoopMilestoneFix.zip) · [Source](Source/CoopMilestoneFix) | Not a mod's fault but Coop's: the server refuses the milestone choices for a child's 2nd and 16th birthday and asks again after every rejoin | Server only | Yes: a milestone that kept coming back is accepted |
| **Raise your Banner Coop Compat** 1.1.1<br>[Download](https://github.com/siamsecretsauce/Bannerlord-Coop-Compats/raw/main/Downloads/RaiseYourBannerCoopCompat.zip) · [Source](Source/RaiseYourBannerCoopCompat) | Raise your Banner: every PC adds its own extra banner bearers, and soldiers get stuck or ignore orders | Server **and** every player | Partly: fine so far with one player. Not yet with several |

All fourteen pass their automated tests. What has been tried in real games is in the [testing list](TESTING.md). You still need the original mods. The patches contain nothing from them and don't
change their files.

## Install

1. Stop the server, close the game and **back up the server's save**.
2. Download the zip and unzip it. Inside is one module folder. Keep its name.
3. Copy that folder to the places in the table:
   - Server: `DedicatedServer\engine\Modules`
   - Game: `Steam\steamapps\common\Mount & Blade II Bannerlord\Modules`
4. Turn it on, below Coop and below the mod it patches.
5. Read the `README.txt` inside. Some patches have one more step, such as turning a setting on.

If a patch goes on the server and every player, they all need the same version or Coop won't let the player join.

**Updating Coop Settings Sync on the server?** Copy the new files over the old ones. Your own settings files are in its `Settings` folder,
so don't delete the folder first.

**Updating the banner fix from 1.0.0 or 1.1.0?** Delete the old folder on the server and every PC first. It was called
`CoopBannerColourFix` or `DedicatedServer.CoopBannerColourFix`. Don't run both versions.

**Error at the start with Xorberax Coop Compat 1.0.0 or Bellum Civile Coop Compat 1.18.0?** Those versions don't load. Replace
the whole folder with the new version, on the server and on every PC.

**"Server does not support module …" when joining?** That patch is off in the server's mod list, or its folder is missing there. Turn it on,
save the list and restart the server.

**No world loads on a server with Bellum Civile Coop Compat?** Use 1.18.4 or newer, on the server and on every PC. If it still
happens, turn the patch off and the world loads again. To help, please send `BellumLoadErrors.log` and `BellumCoopCompat.log` from
the module's folder on the server, before you start it again.

**The server stops while starting with Raise your Banner?** If its log (`rgl_log_<number>.txt`) ends after "Loading packages …
RaiseYourBanner/Assets", delete the folder `Assets` in `RaiseYourBanner` **on the server only**. The server draws nothing and doesn't
need it. Every player's PC keeps it.

**Got Heal on Kill Fix from this page before?** Its folder was called `HealOnKillFix` then. Delete that one first.

## Do I need a new world?

No, all of them are made to be added to a world you already play. Back up the save first, and expect this:

- **Coop Banner Colour Fix:** clan leaders, and rulers whose kingdom banner lost its colours, edit their banner once more.
- **Xorberax Coop Compat:** bank accounts start empty. Accounts that were only on a player's PC can't be brought over.
- **Heal on Kill Fix:** nothing changes in the save.
- **Coop Settings Sync:** nothing changes in the save.
- **Useful Companions Coop Compat:** each player tells their quartermaster once more to buy food. Companions, governors and
  caravans start gaining experience they didn't get before.
- **ForgeMaster Coop Compat**, **Coop Reinforcements** and **Raise your Banner Coop Compat:** nothing changes in the save.
- **Coop Milestone Fix:** the open milestone is asked once more, and then the choice counts. Milestones that Coop already filled in at random stay.
- **The three animation patches** (Artem's, HEMA, Dismemberment): nothing changes in the save. ArtemCore, which Artem's Cinematic Combat needs, adds its own data to it.
- **Coop Server Mod Runner:** towns and castles that players already hold count as fully integrated.
- **Bellum Civile Coop Compat:** titles, councils, factions and laws are made from the world as it is that day. Rebellions
  can start soon, because Bellum's quiet period is only for new worlds. Going back means restoring the backup.

## The three animation patches

These are the patches for Artem's Cinematic Combat, HEMA and Cleave Dismemberment.

**Got Combat Animations Coop Compat before?** It is now two patches, one for Artem's and one for HEMA. Delete the folder
`CombatAnimationsCoopCompat` on the server and every PC, and take the one you need.

The ones for Artem's and HEMA are untested in a real game, so back up first. The server part rests on a likely cause, not a proven one: the server has none of
these mods' animations, warns about each and writes a dump for it. **If the server still writes dumps,** please send its newest
`rgl_log_*.txt` from `C:\ProgramData\Mount and Blade II Bannerlord\logs`. All players need the combat mods in the same order, because Coop sends
animations as numbers.

## Why do some of them start with `DedicatedServer.`?

Coop's join check skips modules whose id starts with that, so players can join without them. That suits a patch that is
optional or only for the server. The prefix doesn't decide where the code runs, so please leave those names as they are.

## What's in here

- `Downloads`: zips that are ready to install
- `Source`: the code of each patch, with its own README, build file and tests, for the curious

## Found a problem?

Open an issue with your game and Coop versions, what you did, and the patch's `.log` file if its module folder has one.

## Credits and licence

Unofficial, and written with Claude (Anthropic's AI model), except the Bellum Civile patch: that one is almost entirely by
[PlueRyvius](https://github.com/PlueRyvius/ModderLords), and Claude ported it to Bellum 1.5.10. Bannerlord Coop, the patched mods and Mount & Blade II:
Bannerlord belong to their own authors, so please get the mods from their own pages.

**Everything except the Bellum Civile patch:** [GPL-3.0](LICENSE): use it, change it and share it. If you share your own version, keep it under the same licence and
include the source.

**Bellum Civile Coop Compat** (`Source/BellumCivileCoopCompat` and `Downloads/BellumCivileCoopCompat.zip`) is not GPL. It is
based on PlueRyvius's work and keeps its licence, [PolyForm Noncommercial 1.0.0](Source/BellumCivileCoopCompat/LICENSE): use,
change and share it for noncommercial purposes, and keep the licence and this notice with it.

> Required Notice: Copyright PlueRyvius (https://github.com/PlueRyvius/ModderLords)
