Bellum Civile Coop Compat (Community Edition) 1.18.4
For Bellum Civile 1.5.10, Bannerlord 1.5.7 and Bannerlord Coop 0.1.9.
Unofficial port of Bellum Civile Coop Compat 1.17.2 by PlueRyvius (https://github.com/PlueRyvius/ModderLords).
ModderLords is not needed.

With this, the server runs Bellum's politics for everyone, and players' PCs show them.
Up to 1.18.3 no world loaded on a server with ButterLib installed. 1.18.4 fixes that cause. It has passed automated tests, but
hasn't run on a real server yet, so use a copy of your save. If a world still doesn't load, turn it off and please send
BellumLoadErrors.log and BellumCoopCompat.log from this module's folder on the server, before you start it again.

INSTALL
1. Stop the server. Copy its save to a safe place. This matters: there is no clean way back without that copy.
2. Copy the folder BellumCivile.CoopCompat.Community into the server's engine\Modules folder AND into the game's
   Modules folder on every player's PC.
3. Turn it on everywhere, below Coop and Bellum Civile. Bellum Civile, Harmony, Mod Configuration Menu and
   UIExtenderEx stay on, on the server too. Leave Bellum's own files as they are, also if your server tool says
   "Client code only".
4. Turn off and delete the original BellumCivile.CoopCompat if you have it.
5. Copy your Bellum settings to the server: see README.txt in the Settings folder.

CHECK THAT IT WORKS
Open BellumCoopCompat.log in this module's folder on the server after the start. It should say
  "Bellum Civile v1.5.10 runs on this server" and, once the world is loaded, "Bellum Civile joined the campaign".
If it says "does NOT run", the reason stands behind it, and players won't be able to join.

FIRST START WITH A WORLD YOU ALREADY PLAY
Bellum starts on the server as if it had just been added: titles, councils, court factions and laws are made from the
world as it is that day. What each PC showed before was only on that PC and is gone. Changes that Bellum on the PCs
already sent to the server, such as kingdom votes, stay.

OFF IN CO-OP
- Stepping aside for an heir and continuing as another branch of your dynasty (new in Bellum 1.5.10).
  If you die, you choose an heir or a regent as before.
- Persuading a house to change its court faction (new in 1.5.10).
- Bellum's own peace screen, betrothals of children, marshal campaigns, orders to armies, council tasks.

REMOVE
Go back to the save from before. If a save holds Bellum's data and Bellum can't start, the server doesn't open it, because
the next save would lose that data. New worlds and worlds without Bellum always open. To go on without Bellum for good,
turn this module off.

More: README.md in the repository. Licence: PolyForm Noncommercial 1.0.0, see LICENSE.txt. Not for commercial use.
Required Notice: Copyright PlueRyvius (https://github.com/PlueRyvius/ModderLords)
The changes of this edition were written with Claude.
