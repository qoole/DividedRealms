# Iarnvidiur, Iarnvidiur's Lair

Iarnvidiur is the giantess at the end of Iarnvidiur's Lair, a Midgard dungeon in Iarnwood from the Shrouded Isles expansion. She stands across a bridge in the last round room, behind the dogs Hati and Skoll. Databases give her level as 65. What makes the fight special is that she teleports: she moves herself, and she drops random raiders into the water under the bridge.

Grades used below: **Official** (Mythic text), **Period** (player report up to 2006), **Late live** (live game after 2006), **Freeshard** (private server), **Script** (emulator code, not evidence).

## The original fight

1. **The way in.** The last tunnel leads past Delegalt into a round room cut by a channel of water with one bridge. Hati and Skoll stand on the near side and Iarnvidiur on the far side. Period [S1] [S2].
2. **She regenerates.** About 30 people failed in July 2003 "because she regenerated her hp faster than we did damage". Period [S1].
3. **She moves by teleport.** "She can teleport around which is really annoying as a tank to hit her". Period [S1].
4. **She teleports raiders.** "She teleports people randomly into the water under the bridge." They can climb back up at the pillars, but aggressive monsters that con red to level 50 live down there. Period [S1].

Private servers show the same mechanic. On Eden in 2022 and 2023 she teleported players into the water during several raids, cast damage over time at regular intervals, and glared at a target before moving it. Freeshard [S3] [S4].

## How raids beat it

- A guild on Avalon (Europe) killed her on 23 April 2006. The report gives only the loot. Period [S5].
- A player of the guild Elysium (Gaheris, the co-operative server) killed the other bosses of the lair with 7 characters in April 2004. He advised against the last three bosses, Hati, Skoll and Iarnvidiur, without a battlegroup, "as they are very, very tough". Period [S8].
- No saved period source describes a full winning plan. See the unsaved French thread below.

## Numbers

| Value | Figure | Grade | Source |
|---|---|---|---|
| Level | 65 | Period database | [S1] [S5] |
| Level, a raider's estimate | "80+" | Period, a guess | [S1] |
| Hati, Skoll | 65 and 60. The same raider guessed 75 | Period | [S1] |
| Raid that failed | about 30 people | Period | [S1] |

No figure was found for the time between teleports or the health at which they start.

## Changes over the years

- **1.61 (1 April 2003):** "Iarnvidiur should now take slightly more damage from attacks." Official [S6]. The failed raid above came after this patch.
- **1.62:** Hurjavelen, another monster of the lair, no longer brings its neighbours along. Official [S7].

## Where sources disagree or stop

- Level 65 in the databases, over 80 in the raider's report. The 2003 map lists her as "1 - 50", which is a placeholder [S2].
- Nobody describes the timing of the teleport, how many people it takes at once, or whether it happens for the whole fight.
- No source speaks of the teleport stopping for good after a kill.
- An earlier project note called her a boss for 1 or 2 groups because of her level 65. The failure with about 30 people and the advice to bring a battlegroup [S8] speak against that.
- Not saved, so not used as evidence. The site refuses automated requests and has no archive copy; only a search engine extract was seen:
  - JeuxOnLine topic 268030, "Iarnvidiur ?" (https://forums.jeuxonline.info/sujet/268030/iarnvidiur). The extract tells of kills on Brocéliande and Ys with about 4 to 8 groups. It speaks of a 90 minute fight at the bottom of the crevasse, so that the teleport did not matter, and of a disease or damage over time that covered the room.
  - A Tom's Hardware thread (168029) seems to repeat the July 2003 Allakhazam comment. The page answers with a bot check.

## Original compared with the scripts

| Topic | Original | Ours | Core | Closer |
|---|---|---|---|---|
| Choice 2: teleport after a kill | Listed as her normal ability by one raid of 2003 [S1], and seen in several raids on Eden (Freeshard) [S3] [S4]. No source speaks of a respawn, and none says it ever ran out | If she dies while a teleport is being prepared, it never works again until a restart | Works again after each respawn | **Core** |
| Who is teleported | Random people | A random raider, never her current target. Bots included | A random player, never her current target. No bots | Ours, for a raid with bots |
| When | Not known | Only below half health, every 25 to 45 seconds | Same | Not known |
| Where to | Into the water under the bridge | Four fixed spots. Whether they are in the water was not checked | Same four spots | Not checked |
| She teleports herself | Yes | No | No | Neither |
| Strong regeneration | Yes | Nothing special in the script | Same | Neither |
| Disease and damage over time | On Eden (Freeshard) for the damage over time | Both | Both | Both |

**Choice 2, advice:** take Core's version of the flag. Inferred: an ability that players describe as hers belongs in every kill, not only in those before an unlucky one. Keep our target lists, so that bots are still included.

## Sources

| ID | What it is | Grade | Address | Saved copy |
|---|---|---|---|---|
| S1 | Allakhazam, Iarnvidiur's Lair, zone page. Comment "Information from our Iarn Raid", 28 July 2003, lines 215-221. Levels from line 148 | Period | https://camelot.allakhazam.com/db/search.html?cmzone=93 | 8e556598 |
| S2 | Map of the lair, Carne DelMuerto (Midgard/Gawaine), "Updated October 2003" | Period | http://camelot.allakhazam.com/Maps/Midgard/dungeon/iarnvidiurslair/Iarnvidiurs_Lair_Carne.jpg | d077b9c0 |
| S3 | Eden forum, "Iarnvidiur", 30 December 2022 | Freeshard | https://eden-daoc.net/viewtopic.php?t=1881 | c5fabdcb |
| S4 | Eden forum, "Midgard Iarnvildur", January and February 2023 | Freeshard | https://eden-daoc.net/viewtopic.php?t=2486 | db316155 |
| S5 | Allakhazam, Iarnvidiur, comment of 23 April 2006 | Period | https://camelot.allakhazam.com/db/search.html?cmob=4673 | 603cda1f |
| S6 | Patch notes 1.61, 1 April 2003. Line 197 | Official (copy) | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.61 | 1f61ad05 |
| S7 | Patch notes 1.62. Line 450 | Official (copy) | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.62 | f8febce4 |
| S8 | Allakhazam, Iarnvidiur's Lair, zone page. Comment "Boss Mobs", Gladefall (Gaheris), 3 April 2004, lines 194-200 | Period | https://camelot.allakhazam.com/db/search.html?cmzone=93 | 8e556598 |
