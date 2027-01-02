# Coop Milestone Fix

Makes the dedicated server of Bannerlord Coop accept the milestone (education) choices that players make for their children.

| | |
|---|---|
| Version | 1.0.0 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Needed on | the dedicated server only |

This is an unofficial module. It contains no code or files from Bannerlord Coop or the game.

## Status

It passes its automated tests. In a real session, a milestone that the server kept refusing was accepted with it.

## The problem

A player chooses a milestone for a child, the server answers that the choices weren't accepted, and after the next reconnect it asks for the same
milestone again. The server's log says `Education stage for key (..., 2) sent choices the stage doesn't allow`. It goes on until the child reaches the
next milestone. Then Coop fills in the missed one at random.

## The cause

This is a fault in Coop. It happens with or without other mods, Bellum Civile included.

- The last page of a milestone depends on random numbers. So that the player's PC and the server get the same page, Coop makes the seed from the child's
  id and the *name* of the milestone in the game's list.
- In that list two milestones have two names each: the first is `Year2` and `First`, the last is `Year16` and `Last`.
- Which of the two a program gets depends on its .NET version. The older .NET on the players' PCs says `First` and `Last`. The newer one on the server
  says `Year2` and `Year16`.
- So both sides use different seeds, and the server doesn't know the last page that the player saw. In the tests Coop refuses 38 of 40 correct choices
  at 2 and 32 of 40 at 16. The four milestones in between have one name and are never refused.

The fault can be fixed in Coop by using the number of the milestone instead of its name.

## What the module does

When choices arrive that Coop is about to refuse, from the player it has asked:

1. It lets the game build the same milestone with the other name. If the choices fit, Coop gets this one to check, and applies exactly what the player chose.
2. If they still don't fit, it keeps every choice that the server offers and takes the server's own option on the other pages. The log then says what
   differed: the page, the options, both parents' attributes and their order.

Coop's own check still runs afterwards, and Coop itself applies the result. Choices from anyone else, or for a milestone that wasn't asked for, are
refused by Coop as before. Choices that Coop accepts are left alone.

Bellum Civile can change the milestone ages. That works, no matter which of the two starts first.

## Limits

- Milestones that were already filled in at random stay as they are.
- It uses inner parts of Coop 0.1.9 and the game, found by name. If a version doesn't have them, the module changes nothing and says so in its log.

## Install

Unzip `CoopMilestoneFix.zip` into the server's `engine\Modules` folder and turn it on below Coop. Players don't need it, and because its id starts with
`DedicatedServer.` they can join without it.

## Automated tests

44 checks of the milestones and 40 of loading. One program plays the PC and runs on Mono, which names the milestones as the players' .NET does. It builds
them with the game's code and Coop's seed patch and writes down its choices. The second one is the server, runs on a new .NET and feeds these choices to
Coop's own education service. Made up are the campaign around them, the network and the screen: the PC program asks the game for each page as the education
screen does, but the screen itself doesn't run. `tests/loading` starts the module in the game's order on .NET and Mono.

`tests/run.sh` runs them all against the zip in `Downloads`. It needs the .NET SDK, Mono and three variables: `GAME`, `COOP_BIN` and `HARMONY_BIN`. It says
what each one is if it is missing.

## Build

`build.ps1 -GameBin ... -CoopBin ...` uses the compiler that comes with Windows.

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE).
