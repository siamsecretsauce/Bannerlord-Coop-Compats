Coop Banner Colour Fix v1.2.1
For Bannerlord 1.5.7 and Bannerlord Coop 0.1.9. Made for use with Banner Editor (Nexus 4944).

This is a separate, unofficial module. It contains nothing from Banner Editor or Coop and does not change
their files. Testers used it on a dedicated server with several players and confirmed
that version 1.1 works. Keep a copy of your server's save before
you first use it.

NEW IN 1.2.1
When a ruler edits the kingdom's banner, the other players' clans in that kingdom keep their own banners. Before, Coop
gave every clan in the kingdom the ruler's new colours. Was your banner changed that way? Edit it once more. Computer
clans still get the kingdom's new colours.

NEW IN 1.2.0
When your clan leaves a kingdom, your banner gets its own colours back. The game gave it just two colours. In a
kingdom it still shows the kingdom's colours. If you edit your banner while you are in a kingdom, it stays as you made
it when you leave. Did you join your kingdom before 1.2.0? Then your colours aren't known: edit your banner once
more, now or after you leave.
New option for the host: player clans can keep their own colours in a kingdom too. See CoopBannerColourFix.ini in the
Settings folder, on the server.

NEW IN 1.1.1
The module is now called CoopBannerColourFix, so managers no longer show it as server only. Nothing else changed.

NEW IN 1.1.0
Kingdoms founded by players keep their banner colours, both when the kingdom is founded and after its ruler
edits the banner. Before, the server kept only two colours.

WHAT IT DOES
1. Sends your edit. Coop only sends a banner when the game's own banner screen closes. Banner Editor has its
   own screen, so Coop misses the edit. When you come back to the map and your clan's banner has changed,
   this module passes it to Coop, which sends it to the server and the other players.
2. Keeps the colours on loading. Every time a world loads, the game repaints all clan banners with two stored
   colours. This module puts a player clan's saved colours back. It is needed on the server and on every
   player's PC, because each player loads the server's world when joining.
3. Keeps the colours of player kingdoms. When you found a kingdom, the game repaints your banner with two
   colours. This module undoes that and keeps the kingdom's banner separate from your clan's.

INSTALL (the server and every player)
1. Close the game and stop the server. Back up the server's save.
2. Copy the folder CoopBannerColourFix into the Modules folder:
   - on each player's PC, the game's Modules folder;
   - on the server, the Modules folder the server loads its mods from.
3. If Windows marks the files as downloaded, right-click the DLL in both bin folders, choose Properties and
   tick Unblock.
4. Turn the module on, below Coop and Banner Editor in the load order.
Coop compares this module like any other mod: the server and every player need it turned on, in the same version, or
the player can't join.
UPDATING FROM 1.0.0 OR 1.1.0: delete the old folder DedicatedServer.CoopBannerColourFix on the server and every PC.
Don't run both.

KINGDOMS FROM BEFORE 1.1.0
A ruler whose kingdom banner already lost its colours has to edit it once more.

FIRST USE
Each clan leader edits the banner once more (or pastes the code again) and confirms. Colours the server never
received cannot be brought back.

HOW TO TEST
1. With two players in different clans online, one edits a banner, confirms and returns to the map.
2. The other player should see the new banner. If not, the edit did not reach the server.
3. The first player leaves and joins again. Then restart the server and have both players join.
4. For a player kingdom: the ruler edits the banner with several colours and returns to the map. Another player
   checks it, leaves, joins again and checks it again. Then restart the server and check once more. If you
   can, also found a new kingdom with a clan that has a banner with several colours.
The module writes CoopBannerColourFix.log in its own folder. It starts afresh with each start.
- "v1.2.1 ready"                             the module is running
- "edit: ... sent to the server"             your edit was passed to Coop (player's log)
- "load: ... repainted ... and put back"     the repaint happened and was undone
- "load: ... shared one banner ..."          an older player kingdom was repaired (server's log, first start)
- "left a kingdom: ..."                        your banner got its own colours back, or stayed as it was
- "kingdom: its ruler changed the banner..."  your clan kept its banner (server's log)
- "founding: ... put back"                   a new kingdom kept its banner's colours
- "load: ... unchanged"                      no repaint was needed
Each "load" line ends with the saved banner code. If the server's log shows the old code after a restart, the
edit never reached it. If it shows the new code but a player sees other colours, check that player's log.

KNOWN LIMITS
- Joining someone else's kingdom shows your banner in the kingdom's colours, as in the normal game. You can edit it
  again after joining.
- When a ruler edits the kingdom's banner, computer clans in that kingdom get its colours. Player clans don't.
- Only the clan leader's edits are sent. That is Coop's rule.
- It covers clans that Coop created for joining players. Computer clans are left as they are.
- Changing the banner without leaving the map screen is not noticed.

REMOVE
Turn it off and delete its folder on the server and on each PC. From 1.2.0 on it saves the remembered colours with the
world. Without the module the game drops them at the next save, and nothing else changes.
