# Coop Reinforcements

Lets parties on the campaign map join a field battle of players while it is being fought, in Bannerlord Coop with a dedicated server. A co-op
replacement for the Reinforcement System mod, written from scratch.

| | |
|---|---|
| Version | 1.0.1 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Needed on | the dedicated server only |

This is an unofficial module. It contains no code or files from Reinforcement System, Bannerlord Coop or the game.

## Status

It passes its automated tests. In real battles so far, parties arrive on the right side, also while a battle is in progress. The troop counts
afterwards are still being checked.

## Why

**Reinforcement System** adds parties on one player's PC only. The server doesn't know about them.

**Bannerlord Coop** has its own reinforcements, which work well but rarely happen:

- A party has to be within 3 map units of the battle.
- It may only join during the first 6 hours on the map. At normal speed that is about 20 seconds. When every player is busy, time stands still and
  Coop doesn't look for more parties at all.

## What the module does

- When a field battle with a player has begun, the server looks for parties within 50 map units, and again every minute.
- The game's own rule decides the side: at peace with everyone on one side, at war with everyone on the other.
- Half of them come. Parties of the player's own clan always do.
- Each arrives after the time its way would take, in real seconds: 10 map units at speed 5 take about two minutes.
- It joins through the same call as Coop's own reinforcements. From there on Coop does everything: it sends the soldiers to the PC that runs the
  battle, shares loot and losses, and sends the party home when the last player leaves.
- The players in that battle read who has arrived.
- At most 5 parties join each side. Nobody joins a hopeless side, or a battle that is already won.

## Settings

`Settings\CoopReinforcements.ini` on the server explains each line. A change counts from the next battle.

## Log

`CoopReinforcements.log` in the module's folder on the server says who fights, who sets out, who joins which side or why not, and how many
healthy men, wounded men and prisoners each of them had before and after. Since 1.0.1 it is kept when the server restarts. When it gets
bigger than 1 MB it becomes `CoopReinforcements.old.log`.

## Limits

- Field battles on land only. Sieges, raids, hideouts, quest battles and sea battles are left as they are.
- New soldiers appear when the battle has room for them.
- If a party arrives in the same moment as the last enemy falls, it can still be counted in, as with Coop's own reinforcements.
- It uses an inner part of Coop 0.1.9 (the join window). If another version doesn't have it, the module stays off and says so in its log.

## Install

Turn Reinforcement System off everywhere. Unzip `CoopReinforcements.zip` into the server's `engine\Modules` folder and turn it on below Coop. Players don't
need it, and because its id starts with `DedicatedServer.` they can join without it.

## Automated tests

51 checks with the game's own battle and party code and Coop's own rules for joining. Made up are the map, the clock and the engine. That Coop then brings the
soldiers in on the players' PCs is Coop's work and isn't part of these tests. They need the .NET SDK and the environment variables that
`tests/Boot.cs` and `tests/Tests.cs` name. `tests/loading` starts the module in the game's order on .NET and Mono.

## Build

`build.ps1 -GameBin ... -CoopBin ...` uses the compiler that comes with Windows.

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE).
