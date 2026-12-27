# Tracking OpenDAoC-Core

`source/server` descends from [OpenDAoC-Core](https://github.com/OpenDAoC/OpenDAoC-Core). Its history was not carried
over, so the shared base was recorded once with an `ours` merge. From then on, upstream comes in as ordinary merges.
Git remembers what is already in, and our changes stay as ordinary commits: there are no patch files to maintain.

| | Core commit | Date |
|---|---|---|
| Recorded base | `6970e04e44` | 2026-03-11 |
| Last merged | `a416317c5` | 2026-12-27 |

## Setup, once per clone

```bash
git remote add opendaoc https://github.com/OpenDAoC/OpenDAoC-Core.git
git remote set-url --push opendaoc DISABLED
git config remote.opendaoc.tagOpt --no-tags
git fetch opendaoc
```

## Taking upstream changes

1. Pick a stopping point: `git log --oneline <last merged>..opendaoc/master`. Take a few weeks at a time, and stop after a
   revert, not between a change and its revert.
2. Merge without committing:

   ```bash
   git -c merge.conflictStyle=diff3 merge --no-commit --no-ff -Xsubtree=source/server -Xignore-space-at-eol <commit>
   ```

   Without `-Xignore-space-at-eol`, files with mixed line endings conflict from top to bottom.
3. Resolve the conflicts. Then read what merged cleanly too: `git diff --cached HEAD --ignore-space-at-eol`. A skipped
   change can come in through a second file that did not conflict.
4. Keep each file's line endings. `git diff --cached HEAD --shortstat` should be about the same with and without
   `--ignore-space-at-eol`.
5. Delete `source/server/build/Tests` when package versions changed, or the test run fails to load `Tests.dll`.
6. Build, run the server tests and the launcher tests, which compare the launcher's setting defaults with the server's.
7. If a script under `namedmobs` changed, run `python source/tools/epic_encounter_catalog.py` and read the difference.
8. Run `python source/tools/world_class_names.py <clean world .db>`. Core renames monster classes and changes its own world to
   match; ours keeps the old names, and such a monster then stands there without its script. No unit test sees that.
9. Commit, and update the tables here.

After the merge to `3eca66d34`, 415 of the encounter catalog's 876 rules wait for a new hand check, because Core edited the
boss scripts. The rules the bots use (`EpicEncounterTactics.Catalog.cs`) came out the same. Hand notes for Aros, Mistress
of Runes, Hamar, Caithor, Oreye'yed Oghamist and Eyes Watching You still point at old lines, so the catalog check fails.

Never squash or rebase these merges: that loses the record of what is already merged.

Core aims for 1.65 and this server runs 1.130 classes, so balance changes are decided one by one. Undo an unwanted
change inside the merge and list it below. Git will not offer it again.

## Changes we did not take

| Core commit | What it does | Why not |
|---|---|---|
| `276df9bf0`, `8fa721ada`, `a82613f2c` | One semaphore wakes the game loop's worker threads instead of one event each, and the calling thread finishes what an interrupted worker left. `ParallelTickExecutor.cs` is our old thread pool under Core's new name | Ours is the default. Core's way is a choice: `SharedSemaphoreTickExecutor.cs` is Core's `ParallelTickExecutor.cs`, kept close to its text, behind the server property `game_loop_shared_worker_semaphore`. Merge later Core changes to that file there. Our differences: an item's error is rethrown by the main thread after all workers are done, and nothing in it is interrupted, because an interrupted waiter can cost the next batch its wake-up. In a synthetic benchmark on 32 logical cores Core's way showed no clear gain, and its slowest batches with 32 threads were worse. In a running world (2026-12-27, copy of 0.1q, 600 new gamebots, no player, 32 logical cores, two runs of 7 minutes each) the median tick took 1.6 ms with ours and 5.7 ms with Core's way; p99 was 27 and 35 ms. `main` measured the same as ours. Keep ours |
| `eb06c09aa` | Stealthed group members are no longer always visible | Core drops it because it came in 1.93; this server runs 1.130 |
| `c874f75da` | `SkillBase.GetSpellLine` returns the shared spell line, or nothing when the line is unknown | Taken (owner, 2026-12-27). Ours handed out a stand-in for a missing line. With Core's version most callers would fail, so `build_modern_test_package.py` refuses a world that lacks a line the code asks for by name (`world_spell_lines.py`). The world of 0.1q has them all |
| `9a8ea3f82` | Items with a reuse timer are no longer saved every time | Our saving stays, because it writes the right time. The timer was lost at login in both versions: `LoadInventory` restores it on the database row and then builds a new item from it. Fixed here for the player, an account companion and the vaults (`UT_RecallStoneWait`). Only the Personal Bind Recall Stone uses this timer |
| `4198e9bc4`, `b49257e7f` | Saves of one row without a transaction, and failed batches | We already had both, with stricter bookkeeping. Ours stays |
| `7cd8b8f12` | The Necromancer servant takes a spell off its queue before casting it, so a failed line of sight check no longer leaves it stuck | Taken in our own form, for the instant spell queue too, which Core still only peeks. An order that can't be cast is dropped and the player reads why. Its power is lost, as in the original game; only an order pushed out by a newer one is refunded (`UT_NecromancerOrderRefund`). A bot doesn't think its servant idle during the check: `HasPendingBotCommand` counts open line of sight checks |
| `e679aa32e` | Moves every project and package to .NET 11 | Our build and the .NET that the release package carries are version 10, supported as long as .NET 11 (until 14 November 2028). The rest of the merge builds on .NET 10. A pull request to Core needs the .NET 11 SDK. Decided on 2026-12-27: we move after the next release, as a change on its own |
| `5b09dfac9` | The watchdog keeps interrupting a slow game loop worker until it exits, then starts another | Ours warns after 7.5 s and waits, because an interrupt can cut a save in half, and the services catch it first and kick the player or remove the monster or bot they were handling. `TickFreezeMonitor` adds a report after 30 s and every minute. With `game_loop_freeze_interrupt_seconds` (off by default) it also interrupts one waiting thread, once per freeze and never inside a save. Core's tests for this were changed to match |
| `31f930e88` | Keeps the part of a path that fits when the buffer is too small | Part of the pathfinding files. It can't happen in ours: a path has at most 256 points and the buffer holds 512 |
| `fe6d46dde` | Removes `Pathfinder.IsStraightLineHeightSafe` | Part of the pathfinding files, which are still ours |
| part of `ab90dbf12`, `9c161ae20` | Evade and parry against several attackers | Core's plain NPC rules are in for monsters. Players and gamebots keep our rules, with Core's evade formula: see [Balance rules](#balance-rules) |

Files still on our version, to be merged by hand:

| Files | What Core did | Why it waits |
|---|---|---|
| `world/Pathfinding/Pathfinder.cs` | Rewrote how paths are searched | Our door, raid and Darkness Falls handling for bots is written against the old code. Core's fixes were ported onto ours one by one: see [Pathfinding](#pathfinding) |
| Defensive spell targets in `BdBufferBrain.cs`, `BdHealerBrain.cs` | One shared list of targets by priority (`cc0595ec6`) | Ours covers the companions' group and the Bonedancer's whole pet tree, and Stormforged pets have their own rules. Other pets use Core's list: see [Balance rules](#balance-rules) |
| `CoreServer/ConsolePacketLib.cs`, `CoreServer/Actions/ConsoleStart.cs`, `GameServer/gameutils/ConsoleCommandClient.cs`, `ConsoleCommandRules.cs` | Console commands run as a mock player | Taken, adapted. Ours is a `ConsolePlayer` that can't enter the world, move, save or quit. Commands that would save something at region 0 or change the stand-in are refused before they run. Replies are printed in plain text. Core's `ConsoleStart.cs` creates the client itself; ours is in GameServer so that `ScriptMgr` and the play test can ask `IsConsole` |

Taken, but these change how the game plays and nobody has seen them in the game yet:

| Core commit | What changes |
|---|---|
| `7ca97273d` | Power pool: much smaller at low level (level 1 about 10, was about 55), slightly larger at 50 with high acuity. Bots follow the same formula |
| `068076224` | Hand to Hand extra swings use a new formula |
| `c03822a01` | Instant debuffs interrupt |
| `16fa2c467` | Heal procs no longer vary |
| `dadcf6ba1`, `43924def4` | Out of combat speed default, hasteners |
| `5429dbd62` | Chat types and colours follow newer clients; system messages use type 0x12 instead of 0x00 |
| `50027c4f7`, `34519baf5` | Evade, block and guard cover 120 degrees in front. Block and Guard share one code path, so Guard now benefits from Engage. Bots follow the player's shield rules |
| `410f1d9bb` | Reflex Attack counters only hits from the front. Our 1.130 classes keep countering any swing |
| `44ae62e96` | A mob in combat that cannot reach its target becomes immune and heals 5% a second. Gamebots never get this, but bot casters fighting a badly placed mob could stall |
| `0303b890a`, `14cbf9299`, `f7a04dac3`, `9f3d5c6da` | NPC movement reworked: patrol paths, arrival by distance, unreachable targets. Merged by hand with our falls, seams, formations, pet recovery and scripted paths |
| `195c4adb9`, `7e04423df` | A brain thinks at once when its state changes, and setting the current state again does nothing. A repeated AGGRO no longer clears the aggro list |
| `489b9dcfd`, `deaf5beaf` | Every effect is cancelled by its own tooltip ID instead of its icon. This replaces our mapping for private tooltips |
| `21737045a` | A mob checks at most 5 line of sight requests per think and takes turns between candidates. Without a line of sight check it now adds every player in range, not just the first |
| `862405034` | The Necromancer servant thinks every `PET_THINK_INTERVAL` (600 ms), was 500 ms |
| `2b5be8f33`, `2c6865d95` | NPC archers keep checking line of sight after they lose a target |
| `4b4efda29` to `7391dfd16` | Players' dice: the card decks avoid streaks more strongly, each style chain stage has its own deck, and offhand swings use plain random numbers. Bots and mobs already used plain random numbers and still do |
| `43b1274a0` | Range, view and target are checked before the dice are rolled, so an invalid swing no longer uses up a card |
| `763dfd1dc` | Health, power, endurance and concentration percentages are stored, not worked out on each read, and players get one status packet per tick. A class that overrides `Health`, `Mana` or `Endurance` without calling the base setter must also override the percentage. To raise maximum health, override `MaxHealthScalingFactor`, not `MaxHealth` |
| `f3943156a` to `e3fe8dea1` | Group window: health, icons and map positions are separate packets, and positions go out every 2.5 seconds. Ours also sends the positions of bots |
| `970282fba` | Pets no longer inherit their owner's speed bonus |
| `cbe604ce1`, `978b991fc` | Once a mob or pet has started a cast or drawn its bow, it lands at any range and without a line of sight check. Server properties `check_range_at_npc_*_end` and `check_los_during_npc_*` bring the checks back. Bots keep the player's rules: range and sight count until the end |
| `678b8f16f`, `bf85d0c11`, `096ad8e23` | A mob archer out of range or sight finishes its draw, then walks closer instead of switching to melee. Guards and immobile casters pick another target. A bot still draws its melee weapon when it loses sight, and its brain still decides where a casting bot stands |
| `ca9effdf6` | Quickness counts from 50 instead of 60, so players and bots swing and shoot slightly faster at the same quickness (about 2%) |
| `cd2308ada` | Aggressive mobs keep separate line of sight check budgets for players and for other NPCs, so many players nearby no longer stop them from noticing NPCs |
| `b6317804f` | Armor factor on the character sheet is worked out differently |
| `2e791235f`, `d73447af2` | Login immunity covers PvP only: an immune player can attack mobs, and takes fall damage. Here a gamebot counts as a player for it, in both directions, with its pets and siege engines, so `AbstractServerRules.IsAllowedToAttack` resolves both sides with `HybridCoopRules.Controller`. Keep that when merging (`UT_GamebotPvpImmunity`) |
| `90855fd37`, `73beca262`, `2da06dcb8` | A mob archer or caster asks any player nearby to check its line of sight, and another one when the first stops answering. With no player near it shoots anyway, unlike Core, where it would wait forever. Bots only ask the player they attack |
| `c2c8dd498` | After a melee swing a player cannot cast until the swing interval has passed, was a fixed 3 seconds |
| `e9cfdbf01` | An immobile archer can be interrupted by anyone, not just by its target in melee range. Keep lords keep the old rule |
| `02d1bf44e` | A mob returns to its exact spawn point and heading, was within 25 units |
| `21eda0f90` | A spell caster that is interrupted keeps casting until halfway. If the interrupt still runs then, the cast fails and 2.2 seconds of lockout start. `hard_interrupt_on_attacked` brings the old rule back. Damage on players and bots still only pushes their cast back by default (`SpellCastPushback`), so this mostly changes monsters and pets. With `spell_damage_pushback` off, players and bots get this rule too, except that missed arrows, missed bolts, resisted spells and damage-over-time ticks don't interrupt them |
| `79bba259b`, `da099207f` | Bows follow the same idea: anyone can always draw, the shot fails if an interrupt runs at half the draw time, and a held shot (fully drawn) is interrupted at once. Before, a hit stopped the draw at any time |
| `2ffc5c0ff` | Each level of difference changes the chance to interrupt by 5%, was 3% |
| `bab3c45ed` | Every NPC keeps its speed over the ground on slopes, as our travelling bots already did, so mobs and pets are faster on hills. Merged onto our own calculation, because Core's can overflow the vertical speed in the packet on steep ground |
| `d774cacf9` | The Necromancer servant's instant spells need line of sight |
| `72bf0389b` | A queued spell of an NPC is checked for line of sight again. Runs through the same code as the Necromancer servant |
| `f815b1253` | Area effects lose duration toward the edge only on players and guards, not on pets or mobs |
| `0837f95e1`, `7eadab9a2` | Parthanan farms rewritten, and day and night spawns get their brain when they are created |
| `e2893f92e`, `8f90af69e` | The aggro list of mobs and pets is now `AggroTable` with a threat strategy per kind of brain. Aggro falls off more gently with distance (a third at 1,500 units). Our rules were moved onto it: stealth, leashing, defensive companions, forgetting departed livings, turret reach. Boss scripts add raiders with `AddNewToAggroList`. `BotBrain` keeps its own list |
| `098878c01` | A mob out of combat with an empty aggro list regenerates 10% of its health per tick, was 12.5% |
| `5302c79e9` | Salvaging a siege weapon takes 10 seconds and can be interrupted. Salvaged material that does not fit in the bags drops on the ground instead of being lost. Our yield rules (`GetCalculatedYield`, magic items counted as cloth) are kept |
| `08c896ac0` | Who interrupted a living, and until when, is kept by `AttackerTracker`. Replaces our port |
| `f1327630d` | A pet without a target goes back to following or its last spot in one place (`ResumeWalkState`), and no longer stops an attack from `FollowOwner` |
| `d53eceb0c` | A mob starts walking home at once instead of finishing its current movement first |
| `ff62648be` | A monster that can't path back to its spawn point is teleported there, unless it was charmed in the last minute. Never a gamebot |
| `fee63f01e` | A monster with a double attack but no second weapon no longer attacks faster than intended |
| `9e07c9dcc` | Dual wield speed is the average of both weapons before the minimum is applied. Bots keep the player's 1.5 second minimum |
| `f3484bb5a` | Spells and bolts no longer lose damage because the target is hard to hit. Our own fix to that rule for archery is gone with it |
| `9dd36371d` | A Nightshade's power pool comes from Strength plus Augmented Acuity, was Dexterity. Bots follow the same rule |
| `4c2ed9bd2` | Snares and roots replace each other by effect group instead of always. We have not checked the groups in our world |
| `0e81760a2` | Proc buffs are compared by the spell they trigger. Core throws when that spell is missing, ours doesn't |
| `3eca66d34` | Heal messages show the critical part first, then what was really restored. This replaces our own fix |
| `658afe6be` | A pet that can't reach its owner is moved to them from any distance, was 1,024 |
| `783eb61a5` | The character is read from the database again when it enters the world |
| `49711a476` | An Animist can aim in the air. The turret is planted on walkable ground within 16 units of the ground target, or the cast is refused. Our mobile pets still appear beside the caster |
| `2fdd85b27` | The Bladeturn from Woodspirit effects covers only the nearest allies, up to the number in the spell's value |
| `f6e1650b1`, `face2ba1a`, `fdee2b391`, `732ed6ac7` | Brains, effects and timers sleep until they are due instead of being checked every tick, and effects that never expire or pulse are not tracked at all. A sleeping brain is registered but not running, so our stuck-bot watchdog and the wake-up of monsters near bots now ask `IsRegistered` |
| `a981b22f7` | UDP packets are received through a fixed set of buffers. Our router mapping, Passport Desk port and exposure warning are kept |
| `b9b32cf03` | Cure spells list real effects instead of names. This replaces our own fix for cures stripping Bladeturn. Bolstering Roar still removes snares |
| `27bc0293f`, `6258566a3`, `a7468c046` | Attack speed is worked out once per hand, and a bow draw keeps the speed it started with. Bows use casting speed under the new archery rules, plus our item archery speed |
| `2e607ddeb` | Weapon and armor procs were rewritten. The old code only let players' weapons proc, so gamebots' and monsters' weapons can now proc too |
| `b80cd6635` | Core's own support for encrypted 1.130 clients, off by default (`client_enable_encryption_rsa`). Our launcher's client does not encrypt |
| `e4b9e02b1` | `/rent` and `/bountyrent` were rewritten |
| `2fecd64f0` | Border keep doors no longer open and close at once |
| `dda75528c`, `3fa9934e4`, `5200f9e00`, `99e18b6b2` | Melee, archery and casting speed use one calculator. Buffs, realm abilities and item bonuses multiply instead of adding up, and item bonuses now count for archery |
| `8274b06c1` | Melee, ranged and style damage bonuses raise the damage cap too |
| `1713a0e8f`, `2fe6ae6ad` | Savage self buffs are separate effects instead of one shared kind. The fixed +15% evade of Kelgor's Claw and +25% parry of Tribal Wrath are gone, because Core gives them through the style's own effect. Whether our world's styles 380 and 381 have that effect is not checked |
| `8721f20a1`, `b0fd5c055`, `9c161ae20`, `7539cebb9` | Monsters no longer defend like players: they block without a shield, and get no player bonuses to parry, evade, two-handed or slow weapon damage. Gamebots keep the player rules |
| `8457ac5d3`, `25a5f6cad` | An interrupted pet waits 2.5 seconds longer before it casts again, like a monster. Necromancer servants and companion bots are left out. Autonomous gamebots already had the longer wait before this merge |
| `0abde7b61`, `02a03913f` | Archers and caster guards commit to a target when they draw, and move when they lose sight of it |
| `5b60e16ab` | Siege weapons fire again after being moved, and ground targeting changed |
| `c3067e84d`, `6ef9a089f`, `58bc5cdff`, `738f82fa1` | Monsters gain nothing from specialization armor buffs or the Paladin's armor chant, and slightly less from constitution and dexterity |
| `8ad486e27` | Attacks made while strafing can miss monsters |
| `c92f7407c` | Pets may cast on rooted targets |
| `324780db2` | Speed of Sound sets the speed itself and ignores every other speed change, instead of switching them off and on. No speed gain while stealthed |
| `ff5449555` | Only one movement speed buff at a time. A weaker speed song no longer waits in reserve: it returns with its next pulse |
| `6e709adae`, `a89bfef81`, `27ec0ed7a` | Animist turrets that fire on their own pick a random target and prefer very close ones. Enemy players and gamebots always count as close |
| `cc0595ec6`, `771b54919` | A pet's queued spell is dropped when its target no longer needs it or is out of range. Necromancer servants are left out |
| `20bb3fee0` | `MoveInRegion` no longer refuses to move an NPC in combat, so a bot's pet is also moved while fighting |
| `7a8ae3661` | Distraction lasts longer and ignores pets and NPCs that are fighting |
| `ecaf945d0`, `dee9ee086` | How well an attacker gets past block, parry and evade depends more on class: light tanks and casters less, heavy tanks more. Monsters below level 10 hit softer (level 1 about 20%), above level 20 almost the same. Needs two settings changed in existing worlds, see below. Bots follow the player rule |
| `87be7afe1` | The cache of objects near an object is gone (memory leak). Core measured the loss at 3 to 4%; not measured with hundreds of gamebots |
| `99c97fbd9` | Guards ignore stealthed and mounted players when looking for a target |
| `5372dff9c` | The "DOL respec" credit is gone. Nothing gave it out |
| `22c7e9de8` | Spell descriptions show how often and how long an effect works |
| `0f828e193`, `a416317c5` | Seeing stealthed enemies: no 1,900 limit any more, and See Hidden goes by the level difference, so it reaches 900 units against a maxed stealther at every level (it was 1,440 at level 35). The same for stealthed gamebots, which have their own method (`CanDetectStealthedBot`). Stealth above 50 counts too, which only matters to a viewer above level 50. Ours still hides a player under Vanish and applies the Stormforged veil |

Kept inside `43b1274a0`: Selective Blindness still hides its caster, a second swing stops when the first one killed the
target, and a Reflex Attack counter still needs a living enemy in range. Core dropped all three.

To check: `CalculateHthSwingChances` adds the Dualist's Reflexes bonus as a fraction (`* 0.01`) to what looks like a
percentage (`spec * 0.5`), which would make it nearly useless for Hand to Hand.

`73a3cbc18` (range check on pet spells) is in, except for spells with range 0: one item buff has no range.

## Pathfinding

`Pathfinder.cs` is ours; these Core fixes were ported onto it (owner's decisions of 2026-12-26):

| Core commits | What | Who | Different from Core |
|---|---|---|---|
| `23a41f784` | Distances to path points from the exact position; every point is visited | Exact distances for all. Every point only for monsters, guards and pets: bots still skip points in sight within 80 units | |
| `9071ad689`, `c2ab4a2e6`, `b693fee89`, `f01e9fc33` | A new order waits until the NPC is off a ladder or jump, and it is drawn flying there | All but autonomous gamebots | Also for a path that starts at the ladder's foot. A teleport, or walking away, ends the climb |
| (in the rewrite) | Wait at a closed door instead of being placed past it | Monsters, guards, pets | The detour around a door is searched every 5 s, not on every step. The mover looks at the door again every second. A pet still rejoins an owner who went through |
| `799b4f507`, `152b87aec` | Paths across zone borders | Everyone. Gamebots keep their checked seams for planned trips | Without a mesh point on both sides, NPCs walk straight as before and gamebots stop. The exit is planned again once the target is 1,000 units away. No crossing into a realm closed to a gamebot |

`LocalPathfindingMgr.cs` calls Detour through Core's `Pathing/Detour.Managed` project (`8476af40f`). Still ours there: the pool of
native queries (Core keeps one per thread and zone and never frees it, which leaked about 250 MB an hour here), the mesh
file check, merging of path points in the same place, the second line-of-sight try, and the query timing.
`DetourGroundedMove.cs` is our only file in Core's project. The native `Detour.dll` also stays ours: it searches 16,384 nodes
instead of 4,096 and exports `MoveAlongSurfaceGrounded`.

An install needs the whole build folder, not only `GameServer.dll`: .NET does not find `Detour.Managed.dll` unless
`CoreServer.deps.json` lists it, and the merge also brings newer libraries and language texts. With only our own assemblies replaced, the
server of 0.1q stopped at the start. The release script now copies the whole build (`install_server_build`), and 0.1q with that build
started on its own `Detour.dll` (2026-12-27). To put this version in an existing install by hand, copy everything in
`source/server/Release` except `config`.

## Balance rules

Decided on 2026-12-26. Tests only: none of it has been seen in the game.

| Rule | Core commit | What ours does |
|---|---|---|
| Realm buff cast on yourself | `4d486cd32` | As Core: a single-target buff lands on its target alone, and one with a radius on every friend in the radius |
| Evade against several attackers | `a36db6f43` | Core's formula, only when monsters or pets attack a player or bot. Call of a Thousand Storms takes its extra attackers off the count |
| Rewards for a monster | `ff0b76e76`, `6ac049c6e` | Core's `NpcKillRewardProcessor`, with our mithril, lord points and outpost bonus. Bots are still paid in `AbstractServerRules`, but share the group rule |
| Whom a pet buffs, cures and heals | `cc0595ec6` | Core's order, plus bots in the group. Heals go to the lowest health |

## Boss scripts

Decided on 2026-12-26 after comparing each script side by side and reading up on the
[original fights](research/original-fights/README.md). Tests only: none of it has been seen in the game.

Core cleaned up 44 boss scripts (`0537768ea`, `cadc7b8c0`, `9b86b7401`, `dfad601d2`, `fca5900d7`, `66dbe4220`). Ours are
changed for bot raids, so the files stay ours and Core's fixes were written into them. A later merge will conflict in
these files again: keep ours and port what is new.

| Boss | What ours does now | Follows |
|---|---|---|
| All bosses changed below | Their fight state belongs to the boss or its brain, not to static fields, and they look at the adds that really live instead of counting | Core |
| Host | Each Host remembers its own pull and brings the others on every attacker | Core |
| Silencer | Immune to one damage type at a time. Whoever uses it is teleported to the slime pool. He changes every `epic_silencer_change_seconds` (20), faster in a big raid | The original |
| Skeletal Sacristan | Stands until he is attacked, then runs his loop at 191 without stopping | The original |
| Apocalypse, Morbus | One Rain of Fire after a reset; Morbus's shield follows his own living swarm | Core |
| Soul Reckoner | Heals a fifth of his health for each kill (was a twentieth since 2026-10-15) | Core |
| Olcasgean's primals | Air and Fire walk a smooth loop, the Earth primal's root is one of its spells, the Earthmenders heal within 1,000 | Core |
| Water primal | At 10% health it prepares to flee for 5 seconds. A stun stops that for the fight; otherwise it heals 5% every 2 seconds in the waterfall until someone hits it | The original |
| Easmarach | From 30% health he circles his lake for about 15 seconds, fights for 15, and panics again. He no longer heals on the falls | The original |
| Xaga | Owns her two fairies, who fly a looped path at our lower height | Core, our height |
| Spindler Broodmother, Balor, Aidon | Core's state handling with our mesmerize pick, our targeting and our clean-up of illusions at every reset | Mixed |
| Myrddraxis, Orylle, Scurceol, Sys'sro, Guthlac, Iarnvidiur | Bring back exactly the heads, helpers or attacks that are missing | Core |
| Torst and Hurika | Torst's eddies go round obstacles. Core's smooth flight is behind `AllowGlacierGriffonPatrol`, which stays off | Mixed |
| Grand Summoner Govannon, the Fire primal's patches, Issorden's bolts | Unchanged | Ours |

The files: `AidonTheArchwizard.cs`, `ApocalypseAnd4Horsemans .cs`, `Aroon.cs`, `Balor.cs`, `Boligar.cs`, `Easmarach.cs`, `ElderCouncilBirghirAndGuthlac.cs`, `ElderIcelordHjalmarAndSuttung.cs`, `EyesWatchingYou.cs`, `GlacierGiant.cs`, `GrandSummonerGovannon.cs`, `Host.cs`, `Iarnvidiur.cs`, `IcelordSteinvorAndSkuf .cs`, `Issorden.cs`, `JailerVifil.cs`, `KingTuscarAndQueenKula.cs`, `Krackenschtein.cs`, `Legion.cs`, `LordSanguis.cs`, `MinstressofRunes.cs`, `MorganaBechardSilcharde.cs`, `MorgusUrgalorg .cs`, `Mortufoghus.cs`, `Myrddraxis.cs`, `Nosdoden.cs`, `OFGreenKnight.cs`, `Olcasar Geomancer.cs`, `OlcasgeanAndPrimals.cs`, `Organic-EnergyMechanism.cs`, `OrylleAndOrshom.cs`, `ScurceolHyrde.cs`, `Silencer.cs`, `SkeletalSacristan.cs`, `SoulReckoner.cs`, `SpindlerBroodmother.cs`, `SpiritmasterAros.cs`, `SummonerCunovinda.cs`, `SummonerLossren.cs`, `SummonerRoesia.cs`, `SyssroTheRuthless.cs`, `TorstAndHurika.cs`, `Xaga.cs`, `Xanxicar.cs`.

## World data to change with the merge

Core made the three Parthanan farm controllers one class. Our world keeps its names (`ParthananFarmController1` to `3`), and
`ParthananFarmWorldNames.cs` leads them to Core's class, so no world change is needed.

A setting is stored in the world the first time a server starts, so a changed default does not reach an existing world.

| Setting | Old | New | Why |
|---|---|---|---|
| `pve_mob_damage_f1` | 3.2 | 2.5 | `dee9ee086`. With the old values monsters hit too softly |
| `pve_mob_damage_f2` | 150 | 120 | Same |

The edits file is `source/tools/world_editor/pending-fixes/mob-damage-factors-2026-12-27.edits.json`. It has not been planned against or
applied to a played world; the clean world of release 0.1q still holds the old values (3.2 and 150), which it matches. It changes a value only while it is still the old default, so a host's own value stays. It belongs with the
release that ships the merge: on an older server the new values make monsters hit harder than intended.

## Core bugs found while merging

These were found by reading the code or by our own tests, are still on Core's master `3eca66d34`, and have not been reported or reproduced there.

- `RealmAbilityStaticItemBase.RemoveFromWorld` calls the global `GameEventMgr.RemoveHandler` for a handler that was added
  on the caster, so the handler is never removed.
- A dying NPC sets `CurrentPathPoint = null`, which also drops its path ID, so a patrolling mob would stop patrolling after
  its first death. Fixed here in `Path.WithPathPoint`.
- `AggroTable.GetOrdered` computes `skip + take`, which overflows when `take` is left at `int.MaxValue`, so any skip gives an
  empty list. Legion's throw is the only caller that skips: on Core he never throws anyone. Fixed here.
- `GameLiving.TryEvade`, `TryParry` and `TryBlock` test `player != null && ad.Target is GamePlayer` before applying the RvR
  caps. Both describe the defender, so the caps also apply against monsters. Here both sides must be players or gamebots.
- `AttackSpeedPercentCalculator` reads a Necromancer servant's speed debuffs from its owner, so slowing the servant does
  nothing. Here they are read from the servant.
- `GameLoopTickPacer.Stop` returns when the pacer was running, because its check is inverted, so its thread is never stopped.
  Fixed here.
- Since `c874f75da`, `SpellLineAbstractAbility.SpellLine` sets `Level` on the shared spell line, so two players with
  different levels of the same ability change each other's. The same now holds here. No ability in our world uses that class, so it has no effect in play.

### In the boss scripts

Found by reading the code and present in Core's scripts too. First left alone, then fixed here on 2026-12-27. Tests only: none of
it has been seen in the game.

- `OlcasgeanAndPrimals.cs`: `TakeDamage` copied the killing blow's 0 health to the other body, so `ProcessDeath` skipped it. Killing the second body left the main one stuck with no loot and no respawn; killing the main body left a dead second one. The Water primal also kept raiders on its list who had died or left.
- `Boligar.cs`: `TeleportPlayer` read `TeleportTarget.IsAlive` before its null check, so a reset within 3 seconds of a teleport removed him from the world.
- `Boligar.cs`, `SpindlerBroodmother.cs`, `Iarnvidiur.cs`: the teleports stopped for the rest of the fight if the picked raider died before being moved.
- `ElderCouncilBirghirAndGuthlac.cs`, `Iarnvidiur.cs`, `IcelordSteinvorAndSkuf .cs`, `SyssroTheRuthless.cs`, `Xanxicar.cs`: a timed attack stopped for the rest of the fight if nobody could be picked when its timer ran.
- `ElderCouncilBirghirAndGuthlac.cs`: Guthlac's Ice Spike could appear after his death, and one with nobody near never went away.
- `Boligar.cs`, `Mortufoghus.cs`, `SpindlerBroodmother.cs`, `Iarnvidiur.cs`, `TorstAndHurika.cs`, `SyssroTheRuthless.cs`, `Xanxicar.cs`, `OrylleAndOrshom.cs`, `ScurceolHyrde.cs`, `SummonerCunovinda.cs`: a teleport could bring back a raider who had left the region.
- `KingTuscarAndQueenKula.cs`: Kula's throw list kept raiders who had died, left or become her target since. Picking a dead one stopped her throws for the rest of the fight.
- `Aroon.cs`: the last Scaith's message tested `Aroon_heat` instead of `Aroon_matter`, so he spoke one Scaith too early.

## Sending a fix to OpenDAoC-Core

Never send the merge branch or a branch made from `main`: both carry this repository's whole history. Start from Core:

```bash
git worktree add --no-track -b upstream/<fix> ../core-<fix> opendaoc/master
```

The paths there have no `source/server` prefix. Make the fix against Core's own code, without bots, `GameBot` or
1.130 classes, then build and test it there. To carry a commit over from here, use
`git cherry-pick -Xsubtree=source/server <commit>` and trim it to what Core needs.

Push the branch to a fork of OpenDAoC-Core. This repository is in another GitHub fork network, so a pull request to
Core cannot be opened from it. Once Core accepts the fix, the next merge brings it back; keep whichever version is better.
