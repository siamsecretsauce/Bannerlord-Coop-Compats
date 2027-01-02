# Useful Companions Coop Compat

Makes the quartermaster of Useful Companions buy food on a Bannerlord Coop dedicated server, and brings back most of what the
mod does by itself.

| | |
|---|---|
| Version | 1.0.2 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Useful Companions | 0.5.5 (module id `UsefullCompanions`) |
| Needed on | the dedicated server and every player's PC |

This is an unofficial module. It contains no code or files from Useful Companions, NoHarmony, Bannerlord Coop or any other
mod, and it does not change theirs.

## Install

1. Back up the server's save.
2. Unzip `UsefulCompanionsCoopCompat.zip` from this repository's [Downloads](../../Downloads) folder into the server's
   `engine\Modules` folder and into the `Modules` folder of every player's game.
3. Turn it on everywhere, below Coop and Useful Companions. Leave Useful Companions in the server's mod list as it is. The
   server skips its code, which is right.
4. Start the server. `UsefulCompanionsCoopCompat.log` in the module's folder should say "server ready".

## The quartermaster

Without this module the quartermaster never buys anything in co-op. The mod waits for the player's party to leave a place, and
that event only happens on the server, where the mod doesn't run.

Now the server does the shopping:

- It happens when your party **leaves** a town or village, with your own orders from the mod's dialogue. Each player has their
  own. They are kept in the world's save and are back after a restart or rejoin.
- The quartermaster tops the food up to the chosen 7, 14, 21 or 28 days and spends at most the chosen part of your gold per
  stop.
- "Try to maximize party morale" evens out the different foods. No food counts for more than 2/7 of the supply, so a party with
  plenty of grain still gets other foods. "Always buy the cheapest" starts with the cheapest food.
- A message says what was bought, or what is missing: funds, room or food on sale. No message means that you had enough.
- Nothing is bought without a companion as quartermaster in your party, in a raided or hostile village, at a besieged place, or
  while you are offline.

## What works in co-op

| Part of the mod | In co-op |
|---|---|
| Quartermaster buys food | fixed, on the server |
| Daily experience for scouts, quartermasters, surgeons, caravan leaders and governors | fixed, for all players' clans |
| Quartermaster talks prisoners round | fixed, works so far in a real session |
| Caravans hire guards | fixed. Without this module the guards appeared on single PCs only |
| 500 denars when a companion wins a tournament | fixed |
| "Focus on different skills" | fixed, the server gives the points back |
| Larger prisoner and caravan limits, governor control, clan limits | fixed, for all players' clans |
| "Let me inspect your inventory" | works, now only for your own clan's parties and not for another player in your clan |
| New wanderer types, swapping companions in the party screen, sneaking into towns | left as they are |
| Luring bandits out of a hideout | greyed out, it would change one PC only |
| Healing after battles | the mod's copy is stopped on PCs, because the server already heals |
| Extra wanderers every week, notables supporting the clan, selling a town's prisoners, trade towns of castle villages | not brought back, see Limits |

## Settings

Only the server's copy counts. `Settings\UsefulCompanionsCoopCompat.ini` switches each part on or off. The mod's own
settings are in `Documents\Mount and Blade II Bannerlord\Configs\ModSettings\UsefulCompanions\config.xml`:

- **With [Coop Settings Sync](../CoopSettingsSync):** put the `UsefulCompanions` folder into `CoopSettingsSync\Settings` on the
  server. That gives every player the same settings, and it comes first.
- **Without it:** copy `config.xml` into this module's `Settings` folder on the server. `SETTINGS.txt` in there has the details.

## Limits

- Coop's server already runs the game's own versions of spawning wanderers, notable support, prisoner sales and trade towns.
  A second version of these could work against it, so the mod's is left out.
- A few mistakes of the mod are not copied. Steward experience for the quartermaster went to the scout, and the talks with
  prisoners changed the wrong prisoners.
- The mod's quartermaster keeps buying after the companion has left. Here it stops and tells you.
- Every player needs the module. Without it a player's quartermaster buys nothing.

## How it works

`src/Core/Client.cs` runs on a player's PC. It sends what the player chose in the mod's dialogue, puts the server's answer back
into the dialogue and shows the reports. `src/Core/Patches.cs` stops what the mod would change on one PC only. Outside of co-op
both do nothing.

`src/Core/Server.cs` keeps the orders, takes requests and buys. `src/Core/Shopping.cs` decides what to buy.
`src/Core/Work.cs` has the daily work, `src/Core/Models.cs` the limits. The server takes the player from the connection, never
from the message, and checks every request. `src/Core/OrdersBehavior.cs` saves the orders as one string, so the save also loads
without the module.

`src/Loader` is the small DLL that the game reads first. It needs nothing of Coop and loads the rest once Coop is there.

## Testing so far

145 automated checks pass with the real Useful Companions and Coop files. They cover the shopping rules, 20,000 random
markets, two players, repeated and forged requests, errors halfway, saving and rejoining, and the mod in single player. More
tests start the module in the game's own order on .NET and Mono, also with a missing DLL and a Coop version that doesn't fit.
The connection and the campaign are simulated. On a real server the quartermaster buys food for several players. The other features are not confirmed yet.

## Build

On Windows, using the C# compiler that comes with it:

```powershell
.\build.ps1 -GameBin "D:\...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Modules\Coop\bin\Win64_Shipping_Client"
```

The released DLLs were built from this source with Roslyn on Linux. `build.ps1` itself hasn't been tried on a Windows PC yet.

## Run the tests

This needs the .NET 10 SDK, a Harmony 2 build for .NET (not the one in Coop's client folder) and your own copies of the game
and the mods:

```powershell
$env:GAME_BIN      = "...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client"
$env:COOP_BIN      = "...\Modules\Coop\bin\Win64_Shipping_Client"
$env:UC_BIN        = "...\Modules\UsefulCompanions\bin\Win64_Shipping_Client"
$env:HARMONY_BIN   = "...\folder with 0Harmony.dll"
$env:MODULE_SOURCE = "...\UsefulCompanionsCoopCompat\module"
$env:MODULE_DLL    = "...\UsefulCompanionsCoopCompat\bin\Win64_Shipping_Server\UsefulCompanionsCoopCompat.dll"
dotnet run --project tests\Tests.csproj -c Release
dotnet run --project tests\Tests.csproj -c Release -- nocoop
dotnet run --project tests\Tests.csproj -c Release -- othercoop
dotnet run --project tests\loading\LoadingTests.csproj -c Release
```

## Credits and licence

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE). Useful Companions, Bannerlord Coop and Mount &
Blade II: Bannerlord belong to their own authors.
