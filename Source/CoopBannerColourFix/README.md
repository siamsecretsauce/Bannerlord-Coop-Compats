# Coop Banner Colour Fix

Keeps player banner colours in Bannerlord Coop when players use another banner editor, such as
[Banner Editor](https://www.nexusmods.com/mountandblade2bannerlord/mods/4944). Without it, an edited banner goes back
to the one from character creation after a relog or a server restart, or keeps its layers but loses its colours.

| | |
|---|---|
| Version | 1.2.1 |
| Game | 1.5.7 |
| Bannerlord Coop | 0.1.9 |
| Banner Editor | 1.1.1.0 |
| Needed on | the dedicated server and every player's PC |

This is an unofficial module. It contains no code or files from Banner Editor, Bannerlord Coop or the game, and it
does not change theirs.

## Cause

There are four separate problems.

**1. The edit never reaches the server.** Coop publishes `PlayerBannerChanged` from one place for player edits:
`BannerEditorDonePatch`, a postfix on the game's `GauntletBannerEditorScreen.OnDone`. Banner Editor puts its own screen
in front of the game's, so that method doesn't run. The edit stays on the player's PC and the server keeps the old
banner.

**2. Loading repaints the banner.** `Clan.PreAfterLoad` always ends with `UpdateBannerColorsAccordingToKingdom`:

- A clan without a kingdom is repainted from `BannerBackgroundColorPrimary`, `BannerBackgroundColorSecondary` and
  `BannerIconColor`. The game only updates those when its own banner screens are confirmed.
- A clan in a kingdom is repainted from the kingdom's two banner colours.
- `Banner.ChangeIconColors` gives every layer above the background the same colour. So correct stored colours are not
  enough for a banner with several icon colours.

This happens on the server when it loads its save, and on each client when it loads the server's save on joining.

**3. Player-founded kingdoms lose the banner's colours.** This was missed in 1.0.0.

- `KingdomManager.CreateKingdom` gives the kingdom the founder clan's own `Banner` object, not a copy. The clan then
  enters the kingdom, and `Clan.SetKingdomInternal` repaints that banner with two colours. Coop's
  `ClanKingdomBannerPatch` sends the repainted banner to everyone.
- After a ruler's edit, `PlayerBannerHandler` gives the clan's own banner (`ClanOriginalBanner`) two colours. For a
  founded kingdom that is still the kingdom's banner too, so the server loses the colours it just received. Players
  who were online see the right banner until they rejoin.
- The game's own kingdoms have a banner object of their own, so they are not affected.

**4. A ruler's edit repaints the whole kingdom.** After a ruler's edit, `PlayerBannerHandler.UpdateKingdomBannerColors` runs
`UpdateBannerColorsAccordingToKingdom` for every other clan in the kingdom and sends the results to everyone. 1.2.0 left that alone.

Problems 2, 3 and 4 and Coop's side of problem 1 were read from the game and Coop code. Banner Editor's side is inferred from its
public metadata (type names and Harmony attributes), because its method bodies can't be read. The in-game results
fit it.

## What the module does

- **`src/EditWatch.cs`, players only.** When the player returns to the map from another screen and their clan's banner
  has changed, it sets the clan's stored colours as the game's own screen does and publishes Coop's
  `PlayerBannerChanged`. Coop's own handler sends it, and the server still checks that the sender leads the clan. No
  editor is named, so it should work with other banner editors too.
- **`src/LoadGuard.cs`, server and players.** It remembers the layer colours of player clans before
  `Clan.PreAfterLoad` and puts them back afterwards. Its prefix runs last, after Coop's `ClanBannerLoadRepairPatch`.
  Player clans are recognised by the `Player` id prefix that Coop gives to joined players. If a kingdom still shares
  its banner object with a player's clan, it gets a copy here, which repairs worlds made before 1.1.0.
- **`src/FoundingGuard.cs`, server and players.** When a player's clan enters a kingdom it already rules, which is how
  founding one works, it puts the banner's colours back, gives the kingdom its own copy of the banner, and sets the
  kingdom's two banner colours to match.

- **`src/KingdomColours.cs` and `src/ColourMemory.cs`, server and players.** When the game paints a player clan's banner in a
  kingdom's two colours, the banner's own colours are remembered and saved with the world. When the clan leaves, they are
  put back before Coop's `ClanKingdomBannerPatch` sends the banner. A banner that was edited in the kingdom stays as it is.
  With `KeepOwnColoursInKingdom = true` in the server's `Settings\CoopBannerColourFix.ini`, player clans aren't repainted in someone
  else's kingdom at all.
  Since 1.2.1 a player clan is only painted while a world loads and when the clan changes kingdom, as the game does it. Any other
  repaint comes from a ruler's edit: the clan keeps the banner it has, whether it shows its own colours or the kingdom's.

Game and Coop members are looked up by name. If one is missing, the module logs one line and leaves that part alone.

## Install

1. Stop the server, close the game and back up the server's save.
2. Download `CoopBannerColourFix.zip` from this repository's [Downloads](../../Downloads) folder, unzip it and copy `CoopBannerColourFix` into the game's `Modules` folder on
   every PC, and into the server's `engine\Modules` folder.
3. Turn it on, below Coop and Banner Editor in the load order.
4. Each clan leader edits or pastes their banner once more and returns to the map. Colours the server never received
   can't be recovered.

Coop's join check compares this module like any other mod, so the server and every player need the same version turned on,
or the player can't join.

**Updating from 1.0.0 or 1.1.0:** the module was called `DedicatedServer.CoopBannerColourFix` then, which made some
managers show it as server only. Delete that folder on the server and every PC, and don't run both.

The module writes `CoopBannerColourFix.log` in its own folder.

## Kingdoms from before 1.1.0

Kingdom colours are only kept if the server has 1.1.0 or later. A ruler
whose kingdom banner already lost its colours has to edit it once more.

## Clans that joined a kingdom before 1.2.0

Their own colours aren't known, so leaving still gives them the game's two colours. Editing the banner once more, in the kingdom or
after leaving it, fixes that.

## Testing so far

**In game, version 1.0.0:** one dedicated server with several players. An edit showed up for the other players, and it
survived a relog and a server restart. Testers then reported that player kingdoms didn't keep theirs.

**In game, version 1.1:** testers confirmed that it works. 1.1.1 only changed the module's name. Later a tester who
rules a kingdom in an existing world had no problems, also when other players changed their banners.

**In game, version 1.1.1:** a player who left a kingdom lost the banner's colours. That is what 1.2.0 fixes.

**In game, before 1.2.1:** a ruler edited the banner of a player kingdom, and everyone else's colours changed. That is what 1.2.1 fixes.

**In game, version 1.2.1:** the ruler's edit no longer changes the other players' banners, also after a relog and a server restart. A player who
left a kingdom had their own banner again.

**Automated:** 140 checks, plus 2 for missing game or Coop parts. They run the game's clan, kingdom and banner code,
Harmony, and Coop's message broker, `PlayerBannerHandler`, leader check, empty banner repair and
`ClanKingdomBannerPatch`. Of the 44 kingdom checks, 30 fail with 1.0.0. The network, player lookup, save file and map
screen are stand-ins. Founding runs the game's kingdom setup and clan code, but not the whole `CreateKingdom` call, and
Coop's AutoSync patches aren't running.

**Coop development branch:** at `ed965a9e7` (30 December 2026) the types this module looks up still have the same names,
and causes 1 and 2 are still in the code. The module has not been run against it.

## Known limits

- **A detailed banner can look broken in a kingdom, as if its layers had changed size.** They haven't: the game paints every layer above the
  background in one colour. Layers that were the background's colour, to cut out details or hide parts, then show up and cover the rest. The
  game and Coop do this without this module too. `KeepOwnColoursInKingdom = true` avoids it.
- Joining someone else's kingdom still repaints the clan's banner, as in the normal game. It can be edited again after that.
- When a ruler edits their banner, computer clans in that kingdom still get its two colours, as Coop does it.
- A player clan that wears the kingdom's old colours keeps those when the ruler picks new ones, until its leader edits the banner. If it
  joined before 1.2.0, it also keeps them when it leaves.
- A ruler's own clan banner, shown again after losing the throne, gets one icon colour when the kingdom's banner is
  edited.
- Editing a kingdom's banner doesn't change the kingdom's map and troop colours (`Kingdom.Color` and `Color2`).
- Changing a banner without leaving the map screen isn't noticed.

## Notes for the Coop team

If you'd rather fix this in Coop, these are the places:

1. Publish `PlayerBannerChanged` when the player's clan banner has changed on returning to the map, instead of only from
   `GauntletBannerEditorScreen.OnDone`. Set `Color`, `Color2` and the three stored banner colours first, because the
   handler sends the first two and the next load paints from the stored ones.
2. Keep the layer colours of joined players' clans across `Clan.PreAfterLoad`, next to `ClanBannerLoadRepairPatch`.
3. Give a founded kingdom a copy of the clan's banner (`kingdom.Banner = new Banner(clan.ClanOriginalBanner)`) and keep
   its layer colours across `SetKingdomInternal`, before `ClanKingdomBannerPatch` sends it. Existing saves need the
   copy as well, for example when they load.
4. In `UpdateKingdomBannerColors`, skip the clans of joined players, or only repaint clans that still wear the kingdom's old
   colours.

## Build

On Windows, using the C# compiler that comes with it:

```powershell
.\build.ps1 -GameBin "D:\...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Modules\Coop\bin\Win64_Shipping_Client"
```

The result is in `build\`. The same DLL is used for the client and the server. The released DLL was built from this
source with Roslyn on Linux, and `build.ps1` itself hasn't been tried on a Windows PC yet.

## Run the tests

This needs the .NET 10 SDK and your own copies of the game and Coop files. Set four folders first:

```powershell
$env:GAME_BIN    = "...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client"
$env:SANDBOX_BIN = "...\Modules\SandBox\bin\Win64_Shipping_Client"
$env:COOP_BIN    = "...\Modules\Coop\bin\Win64_Shipping_Client"
$env:HARMONY_BIN = "...\folder with a .NET build of 0Harmony.dll 2.4.2, such as the dedicated server's bin folder"
dotnet run --project tests\Tests.csproj -c Release -- "path\to\CoopBannerColourFix.dll"
```

Add `nomethod` or `nocoop` at the end to run one of the two missing part checks.

## Credits and licence

The code was written with Claude (Anthropic's AI model). It was tested in game on a player-run server.

[GPL-3.0](LICENSE). Bannerlord Coop, Banner Editor and Mount & Blade II: Bannerlord belong to their own authors. Banner Editor is by
BlocTheWorker. Get it from its Nexus page.
