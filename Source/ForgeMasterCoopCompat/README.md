# ForgeMaster Coop Compat

Makes the Forge tab of ForgeMaster (armour, shields, bows, and melting them down) work in Bannerlord Coop with a
dedicated server, and ForgeMaster's stamina and experience settings in the game's own smithing tabs.

| | |
|---|---|
| Version | 1.2.0 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| ForgeMaster | 1.8.1 |
| Needed on | the dedicated server and every player's PC |

This is an unofficial module. It contains no code or files from ForgeMaster, Bannerlord Coop or the game.

## Status

It passes its automated tests. In a real session infinite stamina, forging, crafting, refining and smelting worked, a forged item
was still there after a relog, and every player had the experience multipliers set on the server.

## Cause

ForgeMaster changes the baggage, the stamina and the experience on the player's own PC. In co-op the server decides about those, and it never hears
of it. So after a relog the item is gone and the materials are back. An item that was put on before counts as real, and the materials come back as well.

In the game's own tabs (Smelt, Refine, Craft) Coop's server does the work and counts the stamina. ForgeMaster doesn't run there. So a player with
"Infinite stamina" on sees a full bar, but the server still takes stamina and refuses everything at 10 or less. This was reported from a real
session and fixed in 1.1.0. The server also gives the experience there, so ForgeMaster's experience settings did nothing until 1.2.0.

## What the module does

- The Forge tab asks the server, and the server makes the item or melts it down. Coop passes the new baggage and stamina on.
- The server checks that the smith is in the player's own party, that the party is in a town, and that materials and stamina are enough.
- An order for many items is made one by one.
- If the server refuses or doesn't answer, nothing is changed and the player is told why.
- Every time the smithy opens, the PC tells the server ForgeMaster's stamina settings (infinite for the player, infinite for companions, cost) and its
  experience multipliers (free-build crafting, crafting orders, smelting, refining). The server uses them for that player's own smiths while Coop does
  its work (`src/Core/SmithRules.cs`).
- For a crafting order the multiplier counts for the whole reward. In single player ForgeMaster only multiplies the part that comes from the
  weapon, and not the part that comes from the order.
- The rest of the normal smithing tabs is left to Coop. Single player is left alone.

## Limits

- ForgeMaster doesn't run on a server, so the recipe, its cost and the quality come from the player's PC. Share ForgeMaster's settings with Coop Settings
  Sync, so they are the same for everyone. This is no protection against a modified game.
- ForgeMaster's other settings, such as free crafting and its own smelting results, count in its Forge tab but not in the
  normal tabs. Melting a weapon in the normal Smelt tab gives the game's usual materials, which can differ from what ForgeMaster shows there.
- How fast stamina comes back is set on Coop's server (`SmithingStaminaRecoveryMultiplier` and `SmithingStaminaRecoveryOutsideSettlements`).

## Install

Unzip `ForgeMasterCoopCompat.zip` into the server's `engine\Modules` folder and into `Modules` on every PC. Turn it on everywhere, below Coop and ForgeMaster.

## Automated tests

75 checks with the real ForgeMaster, Coop and game DLLs: a server and a player's PC that only exchange the bytes Coop would send. The fault is first
shown without the module. Made up are the connection, the smithy's stamina and the screens. `tests/loading` starts the module in the game's order
on .NET and Mono. They need the .NET SDK and the environment variables that `tests/Boot.cs` and `tests/Tests.csproj` name.

## Build

`build.ps1 -GameBin ... -CoopBin ...` uses the compiler that comes with Windows.

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE).
