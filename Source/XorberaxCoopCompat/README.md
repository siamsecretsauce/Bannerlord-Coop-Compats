# Xorberax Coop Compat

Makes the campaign features of Xorberax's Legacy
work in Bannerlord Coop with a dedicated server: **banks, scholars, troop training at the arena and honest work**.
Without it, deposited money comes back with the next daily income while the bank keeps it too, and accounts are gone
after a relog.

| | |
|---|---|
| Version | 1.0.5 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Xorberax's Legacy | 1.0.8.8 |
| Needed on | the dedicated server **and** every player's PC |

This is an unofficial module. It contains no code or files from Xorberax's Legacy, Bannerlord Coop or the game.
The mod's combat features (Deadly Combat, Cut Through Everyone, Friendly Fire, shoulder camera) are not touched.

## Status

It passes its automated tests. On a real dedicated server, banks, scholars, training and honest work worked, also after a
restart and after logging in again. Loans, their penalties and the
interest are confirmed too. Deadly Combat worked in two battles of about 1000 soldiers
with 5 players. Soldiers sometimes slid or died a moment later on another screen, but none was dead on one and fighting on another. Back up your world first.

**1.0.0 doesn't start.** The game stops with "could not be loaded due to a missing or conflicting dependency", on PCs and on the
server. 1.0.1 fixes that.

**1.0.4** fixes two battle parts of the mod (`src/Core/Battles.cs`). In Coop every soldier is run by one PC and only shown on the others:

- **Deadly Combat** called `Agent.Die` on soldiers that were only shown here. They died on that screen and fought on for everybody
  else. Now a prefix on `Agent.RegisterBlow`, before Coop's own, gives such a hit enough damage to kill, and the mod's own
  kill is skipped for them. Coop sends the hit to the soldier's PC, which does the rest. Bleeding still only starts from hits
  by soldiers of the same PC as the victim.
- **The shoulder camera** threw an error for a death whose killer had died already. The victim then stayed standing without health.

**1.0.3** also reads `XorberaxLegacy.json` from `CoopSettingsSync\Settings` on the server, and that file comes first.

**1.0.2** keeps the accounts in the world's save when the server's part can't start (1.0.1 would have lost them at the next
save), and fixes a crash and a wrong price when the scholar's menu is open past midnight.

## Cause

In Coop the server decides the campaign. On a player's PC, gold changes are only local and are overwritten by the next
update, the game's daily and hourly events don't run, and joining loads the server's save, which never had the mod's data.
The mod itself only runs on the players' PCs.

## What the module does

- **The server owns everything.** It keeps the accounts, checks every request, moves the gold with the game's own action
  (which Coop sends to everyone) and stores the accounts in the world's save.
- **Players keep the mod's own menus.** The methods behind them that change money or experience are replaced by requests.
  The menus show what the server says.
- **If the server doesn't answer, the bank is closed** and says why. It never falls back to the mod's local money.
- **In single player the mod is left alone.**

Good to know:

- Who is asking is taken from the connection, never from the message. The party has to be at that place, and the amount has
  to fit the gold, the balance, the highest balance and what a hero can carry.
- A balance changes by exactly the gold that really moved.
- Every request names the state of the account it was made for. A request that arrives twice, or after the account has
  changed, is refused. A request without an answer is never sent again; the true balance is asked for instead.

## Install

1. Stop the server, close the game and **back up the server's save**.
2. Unzip `XorberaxCoopCompat.zip` from this repository's [Downloads](../../Downloads) folder. Copy `XorberaxCoopCompat` into the server's `engine\Modules` folder and into the game's `Modules`
   folder on every PC.
3. Turn it on everywhere, below Coop and Xorberax's Legacy. Keep Xorberax's Legacy in the server's mod list as well, because Coop
   compares the lists, but its code must not run there: it crashes a server. Its own `DedicatedServerType` tag makes the
   server skip it, so don't remove that.
4. On every PC, turn the features you want back on in the mod's settings (Banks of Calradia, Scholars, Training Field,
   Honest Work) and restart the game.

Coop compares this module like any other mod: the server and every player need it turned on in the same version, or the
player can't join.

## Settings

The server's settings count for everybody. It looks for `XorberaxLegacy.json` here, and uses the mod's defaults otherwise:

1. `engine\Modules\CoopSettingsSync\Settings`, if you use [Coop Settings Sync](../CoopSettingsSync)
2. `engine\Modules\XorberaxCoopCompat\Settings\XorberaxLegacy.json`
3. `Documents\Mount and Blade II Bannerlord\Configs\ModSettings\Global\XorberaxLegacy\XorberaxLegacy.json` of the Windows
   user that runs the server

Use the file from your own PC (the second path), copy it to the first path and restart the server. If a feature is
switched off in that file, it is off for everyone. During a session, the mod's settings page shows the server's numbers;
don't save it then, or they become your own.

`XorberaxCoopCompat.log` in the module's folder says what was read and what is switched on.

## Differences from the mod in single player

- **Loan quest:** there is none. It would be a quest that only exists on one PC, and its type would end up in the save. The
  bank's menu shows the loan and its last day, and you get a message when two days or less are left.
- **Late loans:** the mod punishes once (renown and crime rating). Its weekly late fee never starts because of a bug, and as
  written it would multiply the debt by several hundred. Here, each late week adds crime rating up to the setting's limit
  and a fee of town prosperity x the late fee setting (750 at prosperity 5000).
- **Offline players:** interest and the last day of a loan go on, but nobody is punished while offline.
- **Interest:** the amount is fixed when the last interest was paid, as in the mod. After a withdrawal it drops to what the
  rest earns, so money that was taken out earns nothing.
- **Training:** troops get the experience and the injury risk from the settings once. The mod counts an injury twice. Only
  town arenas work, not the tutorial's training field.
- **Lectures** follow from the day, so all players see the same ones. Chances, prices and experience are the mod's.
- Work, training and lectures need the party to stay. Only one at a time.

## Who owns an account

An account belongs to a hero.

- **Death or retirement with an heir:** the heir takes over balances and debts.
- **Without an heir:** the accounts stay in the save, untouched. The player's new character starts without them.

## Known limits

- Accounts that existed only on a player's PC can't be brought over.
- The bank's opening hours are only checked by the menu, not by the server.
- Messages from the server are in English.
- If the server stops without saving, accounts go back to the last save, together with the gold.

## How to test

1. Open an account and deposit. Gold goes down, the balance goes up, and nothing comes back on the next day.
2. Relog, then restart the server after a save. The balance is still there.
3. Let two players use the same bank at the same time. Each sees only their own account.
4. Wait for the interest (7 days by default), then withdraw and close the account.
5. Take out a loan, repay one in time, and let a small one run out.
6. Attend a lecture, train at an arena and work a shift in a village by day. Leave one of each early.

## Removal

Withdraw everything and repay your loans first, save, then delete the module on the server and the PCs. The save holds one
line of text from this module, which the game ignores. Turn the mod's four features off again at the same time.

## Interest adds up

The mod pays 8.75% of the balance every 7 days by default, and a year in the game has only 84 days. 10,000 denars become about
25 million in eight years. That is the mod's own rule, not an error, but a co-op world gets old enough to notice. To slow it
down, lower `InterestRatePerSettlementProsperityFactor` (0.01 at least), raise `InterestAccrualRateInDays` (30 at most) or lower
`MaxBankBalance` in the server's `XorberaxLegacy.json`, then restart the server.

## Two DLLs

The game reads every type of every module before it starts the first one, when Coop's DLLs can't be found yet. So
`XorberaxCoopCompat.dll` (`src/Loader`) uses only the game's DLLs, and loads `XorberaxCoopCompat.Core.dll` (`src/Core`) once
Coop is there. Without Coop the second DLL is never loaded.

## Automated tests

189 checks, plus 8 for a missing or different Coop version. They run this module's packaged DLL.

- **Real:** the game's heroes, towns, rosters, gold, crime, renown and war code and its save system; Harmony; Xorberax's
  Legacy; Coop's player registry, crime service, message broker, serializer, packet handler, and its patches on gold,
  renown, crime and troop rosters.
- **Stand-ins:** the network socket (bytes are handed over directly), Coop's object registry, the menus on screen, the
  campaign around the heroes, and the last step of skill experience, relations and crime modifiers.
- **Not covered:** .NET Framework 4.7.2, which players' PCs use (the tests run on .NET 10), and Coop's automatic syncing of
  gold and troops to the PCs.

They need the .NET 10 SDK and your own copies of the files:

```powershell
$env:MODULE_DLL   = "...\XorberaxCoopCompat\bin\Win64_Shipping_Server\XorberaxCoopCompat.dll"
$env:GAME_BIN     = "...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client"
$env:COOP_BIN     = "...\Modules\Coop\bin\Win64_Shipping_Client"
$env:XORBERAX_BIN = "...\Modules\XorberaxLegacy\bin\Win64_Shipping_Client"
$env:MCM_BIN      = "...\Modules\Bannerlord.MBOptionScreen\bin\Win64_Shipping_Client"
$env:HARMONY_BIN  = "...\folder with a .NET build of 0Harmony.dll 2.4.2, such as the dedicated server's bin folder"
dotnet run --project tests\Tests.csproj -c Release
```

`MODULE_DLL` has to be the copy in `Win64_Shipping_Server`, in a folder where files may be written. Add `-- nocoop` or
`-- othercoop` for the two extra runs, with `MODULE_DLL` set to the copy in `Win64_Shipping_Client`. `othercoop` with the
server's copy checks that the accounts are kept.

`tests\loading` starts the module in the game's own order, without Coop's DLLs at first. Run it with
`dotnet run --project tests\loading\LoadingTests.csproj -c Release`. It also passes on Mono with the files for players' PCs.

## Build

On Windows, using the C# compiler that comes with it:

```powershell
.\build.ps1 -GameBin "D:\...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Modules\Coop\bin\Win64_Shipping_Client"
```

The same DLL is used for the client and the server. The released DLL was built from this source with Roslyn on Linux;
`build.ps1` itself hasn't been tried on a Windows PC yet.

## For other modders: messages in Coop 0.1.9

- A class with `[ProtoContract]` that implements `Common.Messaging.ICommand` is enough. Coop's `SerializableTypeMapper`
  derives its number from a hash of the full type name, so both sides agree without registration.
- Get `INetwork` from `GameInterface.ContainerProvider.TryResolve`. Players use `SendAll(message)`, the server
  `Send(peer, message)`.
- `MessageBroker.Instance.Subscribe` keeps only a weak reference. Hold the subscriber yourself.
- On the server, `payload.Who` is the `NetPeer`. `IPlayerManager.TryGetSenderHero` gives the hero it controls. Handlers run
  on the network thread, so continue with `GameThread.RunSafe`.

## Credits and licence

The code was written with Claude (Anthropic's AI model). [GPL-3.0](LICENSE). Xorberax's Legacy, Bannerlord Coop and Mount & Blade
II: Bannerlord belong to their own authors.
