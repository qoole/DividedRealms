# Easmarach, Galladoria

Easmarach is a level 81 giant manta ray in the lake under the second waterfall of Galladoria, the Hibernian epic dungeon of Shrouded Isles (December 2002). He guards the way to the last room. He is known for one thing: when he is hurt he panics, stops fighting and flies all over the lake, comes back, and does it again. Early posts also spell him Earsmamach or Earmamach.

## The original fight

1. **He waits in the waterfall.** In the first week raids saw him under the falls and could not target him there (Period, 10 December 2002, [S12] lines 325 and 442). A raid of January 2003 fought "the named stingray who is behind the waterfall" and had to stand almost in the water to hit him (Period, [S13] line 602).
2. **The way past him is closed.** Whoever swims past him to the final tunnel gets the message "The strong current of the waterfall pulls you back in" and is teleported under him (Period, December 2002, [S1] line 95). The Prima guide lists an invisible "Current of the Falls" in the dungeon ([S2]). In 2008 the last room still could not be reached before his death (Late live, [S3] line 130). The German wiki says the current sometimes still pushed people away after his death, which its writers took for a fault (Late live, [S6] line 274).
3. **Small rays first.** Level 77 lurkers swim around him ([S2]). Raids killed as many as they could first (Period, [S4] line 503). Three to six more come with him when he is pulled (Period, April 2003, [S5] line 254). The German wiki counts seven, each with an 11 second stun, and warns that a stunned raid then dies one by one (Late live, [S6] lines 225-227).
4. **The pull.** One player with speed or defensive abilities, or an archer, brings him to the raid on the shore (Period, [S7] line 118; Late live, [S6] line 227).
5. **He stays on the water.** He does not come up on the land (Period, [S5] line 255). In 2008 he could not leave the lake (Late live, [S3] line 252).
6. **Panic.** Below a certain health he flies around the room. December 2002: "He flies around for 15 seconds or so, the settles back down to meleed for 15 seconds then he takes off again" (Period, [S1] line 94). So the flight repeats. This is the only source that says so outright; the others speak of one phase of flying and coming back.
7. **Health during the panic.** The French notes of April 2003 say he flees in all directions at half health, and that whoever waits patiently, without hitting him as he passes, gets him back at full health (Period, [S5] lines 256-257). The 2008 guide gives the reason: while he flees he is often out of combat, so he regenerates, and someone should follow him and keep casting on him to prevent it (Late live, [S3] line 251).
8. **The end.** "Eventually he'll stop flying around and come back to us and we'll get the kill" (Period, May 2003, [S4] line 506).

No saved source describes a fixed heal, a message about a retreat, or a rest on top of the waterfall for Easmarach. A retreat into a waterfall with a message and healing is described for another monster of the same dungeon, the Corrupt Primal of Water ([S6] lines 286-290, see olcasgean.md). Inferred: the emulator scripts may have mixed the two up.

## How raids beat it

- Stand together on the strip of land or at the edge of the water and hit him each time he comes by ([S4] lines 503-506, [S7] line 118).
- Do not use /stick, which drags you into the lake ([S4]). The French notes offer the opposite as a second choice: follow him around the lake ([S5] line 259).
- Keep him in combat during the flight, with somebody who can follow and cast ([S3]).
- Avoid ranged attacks at the very end, so that he does not die in the middle of the lake where the loot is lost ([S4] lines 507-508). In 2009 a raid still lost its loot under water (Late live, [S8] line 136).
- People who die in the water could not be resurrected ([S1] line 94).

## Numbers

| Value | Figure | Grade | Source |
|---|---|---|---|
| Level | 81 | Official guide book | [S2] line 18038 |
| Lurkers, level | 77 | Official guide book | [S2] |
| Panic starts at | 50% health | Period (12 Dec 2002) | [S1] line 94 |
| Panic starts at | half health | Period (April 2003) | [S5] line 256 |
| Panic starts at | 10% health | Period (May 2003) | [S4] line 503 |
| Panic starts at | about 30%, "super variable" | Late live (April 2008) | [S3] line 251 |
| Panic starts at | about 15% health | Late live (2010) | [S6] line 227 |
| Flight and pause | about 15 s each, repeating | Period (12 Dec 2002) | [S1] line 94 |
| Damage from one caster's nukes | all resisted, one full power bar | Period (5 Jan 2003) | [S13] line 602 |
| Raid size | 4 to 5 groups | Period (April 2003) | [S9] line 98 |
| Small group | enchanter, druid and one caster; slow | Late live (2008) | [S3] lines 247-252 |

## Changes over the years

- **1.64 (August 2003):** he drops Easmarach's Remains as intended (Official, [S10] line 291).
- **1.83 (19 April 2006):** "Modified the Galladoria monster Easmarach's path when in panic mode so it so that it ends up below the water" (Official, [S11] line 396). So the panic followed a set path, and from 2006 that path ended under water. Inferred: before 1.83 it could end above the water.
- **1.87:** because of a bug, spells no longer reached a target in the lake (Late live, player report, [S3] line 251).

## Where sources disagree or stop

- The health at which the panic starts: 50%, 50%, 10%, about 30%, about 15%. It may have changed, or it may vary. The 30% of both scripts matches one player's estimate of 2008, no more.
- Whether he comes back healed. Thredh ([S4]) does not mention any healing. The two French sources do; the later one explains it by his being out of combat.
- **A lead that belongs to another monster.** An earlier version of this file took the fragment "Wenn er dies schafft despawnt er und respawnt im Wasserfall" (if he manages this, he despawns and respawns in the waterfall) for a text about Easmarach. The saved German page shows the full passage: it is about the Corrupt Primal of Water ([S6] line 288). It is no evidence for Easmarach.
- Whether he resists spells: one caster of January 2003 had a whole power bar of nukes resisted ([S13] line 602). In 2008 one caster was enough for a slow kill, together with an enchanter's pet ([S3] lines 247-252).

## Original compared with the scripts

| Topic | Original | Ours | Core | Closer |
|---|---|---|---|---|
| **Choice 27**: how often does he leave? | Again and again, about 15 s away and 15 s back | Once per fight | Every time he is at 30% or less | Core |
| **Choice 27**: does he come back down? | Yes, he returns to the raid each time | Yes, after 50-80 s | May stay at the top | Ours |
| **Choice 27**: healing | No fixed heal. He regenerates when nobody keeps him in combat, up to full health | A fixed eighth of his health, once; full health after about 65 seconds out of combat | A fixed eighth of his health, each time; full health after about 65 seconds out of combat | Neither |
| Where he goes | Circles over the lake; ends under water from 1.83 | To the top of the waterfall | To the top of the waterfall | Neither |
| Can players prevent the healing? | Yes, by following and hitting him | No | No | Neither |
| Current at the waterfall | Pulls swimmers back under him | Pushes them back | Pushes them back | Both |

## Sources

| ID | What it is | Grade | Address | Saved copy key |
|---|---|---|---|---|
| S1 | VN Boards "Galladoria Notes" page 2, post by Vogar-of-BT (Gawaine), 12 Dec 2002 | Period | http://vnboards.ign.com/message.asp?topic=41447313&page=2 | 470c456b |
| S2 | Prima official Shrouded Isles guide, monster table of Galladoria, text scan | Official guide book | https://archive.org/stream/Dark_Age_of_Camelot_Shrouded_Isles_Prima_Official_eGuide/Dark_Age_of_Camelot_Shrouded_Isles_Prima_Official_eGuide_djvu.txt | 6d0c9b20 |
| S3 | "Le Petit Sporite illustré, ou Galladoria en comité réduit" by Galadh, JeuxOnline, 23 April 2008 | Late live | https://forums.jeuxonline.info/showthread.php?t=887101 | 8b4f1801 |
| S4 | Galladoria guide by Thredh (Guinevere), Camelot Vault, May 2003 | Period | http://camelotvault.ign.com/thegame/guides/may03/galladoria.shtml | b7b2f366 |
| S5 | "Galladoria, dongeon epique (notes)" by -Valedryian-, JeuxOnline, April 2003 (first reply 25 April 2003) | Period | https://forums.jeuxonline.info/showthread.php?t=186963 | 21cb8033 |
| S6 | DAoCpedia (German wiki), Galladoria, last changed 1 July 2010 | Late live | http://daocpedia.eu/dindex.php/Galladoria | c63218a5 |
| S7 | VN Boards "Galladoria Notes" page 5, post by Unoid (Gawaine), 11 Jan 2003 | Period | http://vnboards.ign.com/message.asp?topic=41447313&page=5 | 98636e3b |
| S8 | Allakhazam bestiary, Easmarach, comment of 4 Jan 2009 | Late live | https://camelot.allakhazam.com/db/search.html?cmob=4685 | 51464619 |
| S9 | FreddysHouse "Galladoria drops, Large weapons", April 2003 | Period | https://forums.freddyshouse.com/threads/galladoria-drops-large-weapons.120474/ | 8402af7d |
| S10 | Patch notes 1.64, August 2003 | Official (wiki copy) | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.64 | 26ac3ecd |
| S11 | Patch notes 1.83, 19 April 2006 | Official (wiki copy) | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.83 | 772a0854 |
| S12 | VN Boards "Galladoria Notes" page 1, posts by Vogar-of-BT and mjan, 10 Dec 2002 | Period | http://vnboards.ign.com/message.asp?topic=41447313&page=1 | f7aceb43 |
| S13 | VN Boards "Galladoria Notes" page 3, post by VN_Galadyn, 5 Jan 2003 | Period | http://vnboards.ign.com/message.asp?topic=41447313&page=3 | 3cfba2fe |

The German page nexusboard.de (key 5141e711) and the Italian page valmerwolf.com (key 8b27ff62) copy S4 and add nothing about this fight.
