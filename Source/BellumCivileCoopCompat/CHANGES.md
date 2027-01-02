# Changes in the Community Edition

Base: Bellum Civile Coop Compat 1.17.2 by PlueRyvius (folder `coop-compat` of https://github.com/PlueRyvius/ModderLords), made for Bellum Civile 1.5.9.

## 1.18.4

- **Worlds load again.** .NET asks a server's modules for every DLL it misses, and the first answer counts for good. This module answered for Coop too, out of ButterLib's folder, before the server's own module had started. Coop got ButterLib's Serilog 2.0 instead of its own 4.2, and its generated code didn't compile ("uses 'Serilog, Version=4.2.0.0' which has a higher version than referenced assembly"). Now only Mod Configuration Menu and UIExtenderEx are looked up, and Serilog only in Coop's folder.
- New test `server-session`: the folders and the order of a real server, up to Coop's generated code.

## 1.18.3

- Known problem: on a live server no world loads with this module. New `LoadWatch.cs` writes every error while a world loads to `BellumLoadErrors.log`, to find the cause.
- The server also reads `BellumCivileSettings_v1.json` from the folder of Coop Settings Sync. That one comes first.

## 1.18.2

- **A server could refuse every world, new ones too.** 1.18.1 left a file behind once Bellum had run on a server. If Bellum couldn't start later, no world was opened any more, whether it had Bellum or not. The save itself is now checked for Bellum's data, and only such a world is refused. An old `bellum-runs-on-this-server.txt` is ignored and can be deleted.
- A missing Core or Net DLL is an error in the log that names the file and mentions antivirus programs.
- Coop's own copy of Harmony is used before one next to the server's program.
- `BellumCivileSettings_v1.json` in the module's `Settings` folder now also counts when Mod Configuration Menu runs on the server.
- An error in the module's regular work no longer reaches the game.

## 1.18.1

- The module didn't load on a server: "Could not load file or assembly '0Harmony'". The game reads all types of a module before Harmony can be found there. The game now loads a small DLL that needs only the game (`src/Loader`), and that one loads the rest, now called `BellumCivile.CoopCompat.Community.Core.dll`.
- The network part could switch itself off for a whole session when Coop hadn't loaded all of its DLLs yet. They are now found in Coop's folder.
- `tests/loading` checks this in the game's own order.

## 1.18.0, for Bellum Civile 1.5.10

**Runs without ModderLords**
- New `ServerHost.cs`: on a dedicated server, which skips Bellum's code, this module loads the installed Bellum DLL and passes the game's calls to it. It does nothing if the server already runs Bellum.
- New `ServerSettings.cs`: reads Bellum's settings file on the server, where Mod Configuration Menu doesn't run.
- New `VoteDeadline.cs`: a treaty vote the player ruler lets run out is decided by the realm's council, and players are told what became of a treaty. Before, only ModderLords did this.
- The network part is loaded before a session can start.

**Fixed for Bellum 1.5.10**
- `Bribes.cs`: houses can now be won for or from a rebel faction by persuasion. That happened on the player's PC only. The server now makes the deal. It also pays gold only when Bellum says the deal is made. Before, the gold would have been gone when Bellum refused.
- `PlayerActions.cs`: the four arguments of that persuasion were hidden, which left the conversation stuck.
- `Regencies.cs`: after a player's death, the choice of an heir would have done nothing in some cases.
- New `CoopLimits.cs`: rewards offered after a civil war are kept apart for each player.

**Off in co-op**
- `CoopLimits.cs` turns off Dynastic Continuity: stepping aside for an heir, and continuing as another branch of the dynasty. Both change who the player is, and in co-op only the server can do that.
- Persuading a house to change its court faction stays hidden.

**Safety**
- New `Installed.cs`: warns in the log and in the game when another Bellum version is installed, and stays off next to the original module.
- The server doesn't start a Bellum version other than 1.5.10, and doesn't open a world that had Bellum when Bellum can't start.
- New `LogFile.cs`: everything is also written to `BellumCoopCompat.log` in the module's folder.

**Names**
- Module id `BellumCivile.CoopCompat.Community`, DLLs `BellumCivile.CoopCompat.Community.dll` and `.Net.dll`. Namespaces and network message names are unchanged.

Files changed by this edition say so in their first line. All others are as PlueRyvius wrote them.
