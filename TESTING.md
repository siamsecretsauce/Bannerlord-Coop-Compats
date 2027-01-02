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

### Combat Animations Coop Compat 1.0.0

Use Artem's Cinematic Combat **or** HEMA Combat Animation Overhaul, not both.

- [ ] The server runs without stalls and new crash dumps
- [ ] The check number in the log is the same on every PC
- [ ] Artem's: other players see the kill moves
- [ ] HEMA: other players see the same swings. It goes below Realistic Combat Adjustments
- [ ] With Realistic Combat Adjustments: the grip of two-handed axes looks right, and the follow-up swings of a combo aren't too fast

### Coop Milestone Fix 1.0.0

- [ ] A child's 16th birthday. It had the same fault as the 2nd

### Bellum Civile Coop Compat 1.18.4

1.18.3 stopped every world: it gave Coop an old library of ButterLib. Found with the logs of 2 January and fixed in 1.18.4.

- [ ] The world loads with it, a new one and a **copy** of the running one. If not, send these three from the server, before it is started again:
  - `BellumLoadErrors.log` and `BellumCoopCompat.log` from `engine\Modules\BellumCivile.CoopCompat.Community`
  - the newest `rgl_log_<number>.txt` from `C:\ProgramData\Mount and Blade II Bannerlord\logs`
- [ ] Every player's clan can be voted for when a fief is given away
- [ ] Taking a lordship away doesn't break the dialogue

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
