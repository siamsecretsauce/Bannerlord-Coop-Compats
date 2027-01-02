Coop Milestone Fix 1.0.0 - for Bannerlord 1.5.7 and Bannerlord Coop 0.1.9

Coop's server refuses most milestone choices for a child's 2nd birthday and for the last milestone (16), and asks for the same one
again after every reconnect. This module makes the server accept them. It is a fault in Coop itself, so the module is needed with
or without Bellum Civile, and it works with Bellum's milestone ages.
It has passed automated tests, but has not been played in a real session yet.

INSTALL (server only, players don't need it)
1. Stop the server and back up its save.
2. Copy the folder DedicatedServer.CoopMilestoneFix into the server's engine\Modules folder.
3. Turn it on there, below Coop.

GOOD TO KNOW
- After the restart the server asks for the open milestone once more. That choice then counts.
- A milestone that Coop has already filled in at random when the child reached the next one stays as it is.
- CoopMilestoneFix.log in this folder says "ready" and has a line for every set of choices that was saved this way.
- If a line says "repaired", the choices didn't fit for another reason. Then please send that line to the author.

Unofficial. Contains nothing from Bannerlord Coop or the game. Written with Claude. GPL-3.0.
