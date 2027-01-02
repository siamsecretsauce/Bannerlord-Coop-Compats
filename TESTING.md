# Testing list

What still has to be tried in a real co-op session, and what already works. Everything here passes its automated tests; this list is about real games.

Last updated: 2 January 2027. Bannerlord 1.5.7, Bannerlord Coop 0.1.9.

- `[ ]` still to test
- `[x]` works in a real session
- **Problem** = tried, something is wrong

## Now

### Dismemberment Coop Compat 1.1.0 (with Cleave Dismemberment)

- [x] No stalls or crashes on the server and on the player's PC: 5 battles with one player, up to about 1000 men and horses
- [x] Gore shows on your own screen: blood, death animations and split heads, in a custom battle and on the server
- [x] Large battles run smoothly with the "Realistic" preset, together with Raise your Banner: about 400 and more than 1000 soldiers. With "Test mode: every cut happens" a large battle got slow
- [ ] Two players see the same limb come off the same man
- [x] The mod's settings come from the server (`CleaveDismemberment_v1.json` in Coop Settings Sync)

### Raise your Banner Coop Compat 1.1.1

- [x] Field battles with about 400 and more than 1000 soldiers run without problems or slowdowns, together with Cleave Dismemberment (one player)
- [x] The server starts. The `Assets` folder of Raise your Banner had to be deleted on the server (not on the PCs)
- [ ] Bearers move, follow orders and can be killed, by you and by others
- [ ] Two players see the same bearers with the same banners
- [ ] Reinforcements bring bearers who hold their banner up
- [ ] The battle ends normally, and the party's troop count is right afterwards
- [ ] A siege
- [ ] Somebody joins late or leaves during the battle
- [ ] The settings come from the server (`RaiseYourBanner_MCM.json` in Coop Settings Sync)

### Bellum Civile Coop Compat 1.18.4

Has [its own list](#bellum-civile-full-checklist) at the end, because it covers so much.

### Coop Banner Colour Fix 1.2.1

- [ ] Joining a kingdom with `KeepOwnColoursInKingdom = true` keeps your own colours. The server has to be restarted after the change, and players who were already recoloured edit their banner once

### Coop Reinforcements 1.0.1

- [x] Nearby parties of the AI join a battle that players are fighting, also while it is in progress
- [x] They arrive on the right side, and the battle ends normally (first battle)
- [ ] The same in several more battles: always the right side
- [ ] The parties' troop counts are right afterwards. Since 1.0.1 `CoopReinforcements.log` on the server has both answers: the side and the men before and after

### Useful Companions Coop Compat 1.0.2

- [ ] Daily experience for scouts, surgeons and quartermasters
- [ ] Daily experience for governors
- [ ] Caravans hire guards, and everybody sees them

## Later

### Artem's Cinematic Combat Coop Compat 1.0.0

Not together with HEMA. Delete the old folder `CombatAnimationsCoopCompat` first.

- [ ] The server runs without stalls and new crash dumps
- [ ] The check number in `ArtemCoopCompat.log` is the same on every PC
- [ ] Other players see your kill moves, dodges and taunts
- [ ] Nobody stays unhittable after an interrupted kill move
- [ ] With Realistic Combat Adjustments the moves look right

### HEMA Coop Compat 1.0.0

Not together with Artem's. Delete the old folder `CombatAnimationsCoopCompat` first. The mod goes below Realistic Combat Adjustments.

- [ ] The server runs without stalls and new crash dumps
- [ ] The check number in `HemaCoopCompat.log` is the same on every PC
- [ ] Other players see the same swings as you
- [ ] With Realistic Combat Adjustments: the grip of two-handed axes looks right, and the follow-up swings of a combo aren't too fast

### Coop Milestone Fix 1.0.0

- [ ] A child's 16th birthday. It had the same fault as the 2nd

## Keep an eye on

Works so far, but not long or often enough to be sure.

- Simulated battles (Auto Resolve Rebalanced)
- Useful Companions: the quartermaster talks prisoners round
- Deadly Combat in very large battles: some sliding and late deaths with 5 players and about 1000 soldiers, probably lag
- Cultural Integration, if a player leaves the kingdom of the campaign's first character. From its code, his towns would lose the bonus

## Done

- [x] **Coop Banner Colour Fix:** relog, restart, new kingdom, a ruler's edit, leaving a kingdom, joining running battles
- [x] **Coop Settings Sync:** the server's rules count, changes jump back, personal options stay
- [x] **Xorberax Coop Compat:** banks, loans, interest, scholars, training, honest work, Deadly Combat
- [x] **Coop Server Mod Runner:** Cultural Integration's drift and integration
- [x] **ForgeMaster Coop Compat:** infinite stamina, forging, crafting, refining, smelting, experience settings, relog
- [x] **Useful Companions Coop Compat:** the quartermaster buys food, also after a restart
- [x] **Heal on Kill Fix:** fixed HP and percentage
- [x] **Coop Milestone Fix:** a child's 2nd birthday

## Not planned

- **Delirium:** off, because it crashed in co-op. It was not tested alone, so it isn't proven to be the cause
- **Realistic Battle Mod:** maybe later, instead of Realistic Combat Mod. The two don't go together

## Bellum Civile: full checklist

For Bellum Civile Coop Compat 1.18.4. Up to 1.18.3 no world loaded, because Coop got an old library of ButterLib. 1.18.4 fixes that. **Use a copy of the save**: Bellum writes its
data into the world from the first start, and only the copy from before brings you back.

If something goes wrong, keep these before the server is started again. The first two are emptied at every start:

- server: `BellumLoadErrors.log` and `BellumCoopCompat.log` from `engine\Modules\BellumCivile.CoopCompat.Community`
- server: the newest `rgl_log_<number>.txt` from `C:\ProgramData\Mount and Blade II Bannerlord\logs`
- your PC: `BellumCoopCompat.log` from the same module in the game's folder, and Bellum's own log from `Documents\Mount and Blade II Bannerlord\Configs\ModLogs`

### 1. Start (one player is enough)

- [ ] The patch is on in the server's mod list and on your PC, both 1.18.4. If the join says "Server does not support module", it is off on the server
- [ ] `BellumCoopCompat.log` on the server says "runs on this server"
- [ ] A new world loads, and the log says "joined the campaign (81 behaviours"
- [ ] A copy of the running world loads
- [ ] You can join, leave and join again
- [ ] Time runs for a few game days without stalls or crash dumps
- [ ] Save, restart the server, load: titles, councils and factions are still there
- [ ] Bellum's settings come from the server (`BellumCivileSettings_v1.json` in Coop Settings Sync)
- [ ] Your clan, fiefs, money, party and troops are as before
- [ ] The other patches still work: banners, smithing, companions, banks, reinforcements

### 2. Screens and everyday politics (one player)

- [ ] The Hierarchy and Factions tabs and the title screens open and aren't empty
- [ ] They are up to date a game day after something changed, and right after your own actions
- [ ] Your titles show in your name
- [ ] Give a village, captaincy or estate to a companion or vassal, and take it back. The dialogue doesn't get stuck (this broke without the patch)
- [ ] A companion without an estate or indenture can't lead a party, and the clan screen says why. With an indenture he can
- [ ] The dialogues offer no choices that lead nowhere
- [ ] Loyalty of your towns moves as expected together with Cultural Integration
- [ ] Bellum's AI spends none of your gold, gives none of your villages away and marries off nobody of your family

### 3. Votes and the realm (better with two players in one kingdom)

- [ ] A fief your realm takes is deliberated for some days before the vote
- [ ] Every player's clan can be chosen in that vote, not only the ruler or yourself (this was wrong without the patch)
- [ ] Each player's own vote counts, and the result is the same for everyone
- [ ] The choice of a player who rules isn't overturned by the AI clans
- [ ] Bellum's own decisions come up as votes: a defensive pact, a voluntary pact, a mandate reform, a council appointment, a prisoner exchange
- [ ] Council: appoint and dismiss a councillor, and set his work
- [ ] Lobby or bribe a lord for a vote. The gold is gone once, and his vote changes
- [ ] Court faction: sponsor or lead one
- [ ] Propose a non-aggression pact or a defensive pact

### 4. Two players

- [ ] Both see the same titles, councils, factions and wars
- [ ] One founds a faction or persuades a lord to join, and the other sees it
- [ ] A question of Bellum goes only to the player it is meant for
- [ ] A question left alone for 10 minutes ends as it should, and the game goes on
- [ ] A player who joins late sees the current state
- [ ] One player demands the other's title. The other is asked

### 5. War and peace

- [ ] Civil war: it begins, both sides fight, and it ends. No empty kingdoms are left over
- [ ] Join a rebellion, and leave a faction
- [ ] As ruler, answer an ultimatum
- [ ] Offer or demand terms in your own civil war
- [ ] Judge the defeated houses after you win
- [ ] A peace your kingdom votes for holds, and the vote doesn't come back
- [ ] A treaty of Bellum comes up as a vote with its tribute. If it fails, you aren't asked again about that war for 14 days
- [ ] A claim feud: you are asked before you are put on a side, and it ends

### 6. Rare things: tick them when they happen

- [ ] A ruler dies. The crown changes once, to the right heir
- [ ] Your realm elects its ruler, and each player votes. An elected player gets the crown
- [ ] Your character dies, and you go on as the heir
- [ ] The same with a child as the heir: you choose a regent, and are asked when the heir is of age
- [ ] A marriage offer from a lord's house, and one that you make
- [ ] Abdicate, give a fief back, or leave a realm with your lands
- [ ] You are accused of treason, and can submit or refuse
- [ ] A hostage you hold: release or execute
- [ ] Buy a captured member of your house free
- [ ] A lord agrees to join your army, and does
- [ ] A companion founds a house of his own under you
- [ ] As ruler, release a client kingdom

### Off in co-op, not a fault

Bellum's own peace screen, stepping aside for an heir, going on as another branch of the dynasty, persuading a house to change its court faction, betrothing children, a marshal's campaigns and orders to armies, council tasks, offering your realm as a client kingdom, and the dialogues of spymasters, exiles and mercenary bands.
