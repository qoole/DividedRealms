# Torst and Hurika, Tuscaran Glacier

Torst and Hurika are two level 85 griffons in Tuscaran Glacier, the Midgard epic dungeon of the Shrouded Isles expansion. They fly high above the hall of Issorden. What makes them special is the pull: someone climbs the ice wall to the top perch, shoots a griffon as it passes, and jumps down. The griffon follows and is fought on the ground.

Grades used below: **Official** (Mythic text), **Period** (player report up to 2006), **Late live** (live game after 2006), **Freeshard** (private server), **Script** (emulator code, not evidence).

## The original fight

1. **They fly.** The German wiki of 2006 says griffons fly at the very top of the skeleton room, Hurika and Torst among them. Period [S3]. A radar survey agrees: it saw Hurika at 6 and Torst at 7 different places, all of them high up (see Numbers). Period, undated [S6] [S7].
2. **The climb.** A puller climbs the wall left of the entrance to Fornfrusenen's room, up to the highest perch. Period [S13] [S3] [S4], copied by [S1] and [S2]. A skeleton sometimes jumps out of the wall, so he may need helpers. Period [S3].
3. **The shot.** He waits until a griffon comes close, then uses something with a long range: a bolt, a healer's amnesia, a runemaster's nearsight or a bow. Period [S13] [S2] [S3] [S4].
4. **The jump.** He jumps clear of the ledge and lands at the bottom with 1 hit point. A healer heals him. Period [S13] [S3].
5. **The descent.** The griffon glides down slowly. It can already look as if it were on the ground when it is still out of reach. After about 30 seconds it can be fought at the bottom. Period [S3].
6. **The start.** The guide of March 2003 says the griffon kills the puller's group first, and then the raid can attack it. Period [S13].
7. **Hurika** is a long fight with low damage. The French guide says she does not hit very hard. Period [S2] [S4]. Two players disagree about her escape: one says she flies off at about 20 percent health, the other killed her several times and never saw it. Period, 2006 [S5].
8. **Torst** is the odd one:
   - His aggro is strange. He often changes target at random, and pulling him with a pet is very hard because he ignores the pet. Period [S3].
   - His beating wings make area winds ("AE-Winde"). Period [S3].
   - He goes for healers very easily and casts an area mesmerize. Period, one guide [S4].
   - He comes with an ice griffon as an add. The French guide calls him the hardest of the four bosses in this wing for that reason. Period, one guide [S4].

## How raids beat it

- The common advice was to skip them, because of the time and the poor loot. Period [S13] [S5b].
- With 60 people: 45 minutes or more. Period [S13] [S5b]. Good damage adds and styles could cut that to 5 minutes. Period [S2].
- Against Torst, the French author ignored him and killed only the ice griffon that came along, let himself be killed, and pulled again after being raised. Period [S4].
- Two groups could kill Hurika by tanking with pets for an hour or two. Period [S5b].
- One spiritmaster with 2 or 3 healers did it in the early Shrouded Isles days. Period, recalled in 2006 [S8].
- A raid of about 60 on Excalibur killed Hurika on 6 June 2003 with a runemaster's bolt pull and a jump. Period [S9].

## Numbers

| Value | Figure | Grade | Source |
|---|---|---|---|
| Level, both | 85 | Period | [S1] [S2] [S3] [S10] |
| Hurika's height (z) in the radar survey | 17,239 to 18,912 (6 sightings) | Period, undated | [S6] |
| Torst's height (z) in the radar survey | 17,261 to 19,116 (7 sightings) | Period, undated | [S7] |
| Issorden's height (z) in the same survey | 11,435 | Period, undated | [S11] |
| So the griffons flew above Issorden's floor by | about 5,800 to 7,700 units | Calculated from the three rows above | |
| Time to glide down after the pull | about 30 seconds | Period | [S3] |
| Raid size said to be realistic | 2 to 3 groups | Period | [S3] |

## Changes over the years

- **1.64 (12 August 2003):** the class chest pieces moved from Issorden, Suttung and Hjalmar to Hurika, Torst, Jailer Vifil and Fornfrusenen. Official [S12].
- **1.101 (24 February 2010):** Hurika is named among the secondary bosses that drop breastplates much more often. Official [S14].
- No patch note found changes how either griffon fights.

## Where sources disagree or stop

- S1 and S2 are two editions of one guide. Its griffon text is copied from Dabokel's thread S13, as the guide itself says (S1, lines 185-188). S13 and S1 count as one witness. The nearsight pull and the damage advice are new in S2.
- Hurika's flight at low health is disputed (step 7).
- The winds are described in one short sentence. Nobody says whether they were creatures, how they moved, or how many there were.
- The ice griffon that joins Torst is in one source only. It could also be an ordinary griffon icewing that came along (Inferred).
- No saved source mentions Hurika throwing people into the air.
- Not saved, so not used as evidence. The pages are blocked or gone, and only search engine extracts were seen:
  - A 2016 copy of the German wiki (archiv.kalandaha.de) explains Torst's aggro by his root: rooted tanks lose him, and healers are next.
  - A Gaheris forum thread (gaheris.net, topic 1708) advises fighting at ground level because of a knockback.

## Original compared with the scripts

| Topic | Original | Ours | Core | Closer |
|---|---|---|---|---|
| Choice 30: flying patrol | They fly high up until pulled, then come down and fight on the ground | Stand at their spawn point, which seems to be high above the hall floor (see below). The flight is a switch, off as shipped | Always fly a loop until pulled. They land once their target is in reach | **Core** |
| Choice 19: how the eddies move | Only "area winds" from his wings. Their movement is not described | Straight line (`WalkTo`) | Round obstacles (`PathTo`) | No evidence either way |
| Eddies exist at all | Winds: yes. That they are separate creatures: not known | Creatures, made once per fight | Same | Both, roughly |
| Torst changes target | Yes, often and seemingly at random | Leaves a rooted target for a random one | Same, but bots are never picked | Both |
| Pull by climbing, shooting and jumping | Yes | Not needed, they stand on the ground | Possible | Core |
| Torst's level | 85 | 80 | 80 | Neither |
| Hurika's throw | Not found | Throws a raider 500 to 700 units up | Same, but bots are never picked | Neither confirmed |
| Ice griffon add with Torst | One source says so | No | No | Neither |

**Choice 30, advice:** the original clearly flew, so Core's patrol is the faithful one. It does not make the griffons unreachable in melee: in both scripts they land when the fight starts. The real problem is the pull, because someone must hit them with a ranged attack first. Our raid AI has a plan for that pull, but it has not been seen working in the game. A safe order is: take Core's smoother patrol, keep our switch, and turn the switch on once bots have been seen pulling a flying griffon.

The height also differs. Core's loop for Hurika runs at z 16,268 to 18,279, and the survey saw her at 17,239 to 18,912. Inferred: the loop covers the same area, because the survey's coordinates plus 8,192 fall inside or close to it.

Inferred: the spawn points in both scripts are not on the floor of Issorden's hall. They lie at z 16,659 (Torst) and 16,164 (Hurika), and the survey saw Issorden at 11,435. That is a difference of about 4,700 to 5,200 units. With the flight off, our griffons would then stand on a high ledge or in the air, and nobody walks up to them from the hall without climbing. This was not checked in the game. It is a second reason to test the flight and the pull.

**Choice 19, advice:** take Core's movement. It is the more correct behaviour, and nothing in the original speaks against it.

## Sources

| ID | What it is | Grade | Address | Saved copy |
|---|---|---|---|---|
| S1 | Tuscaran Glacier map and hunting guide, Carne DelMuerto, PDF made 22 July 2003. Lines 126-130 | Period, copy of S13 | https://camelot.allakhazam.com/Maps/Tuscaran_Glacier_Carne.pdf | ce062f2a |
| S2 | Later edition of S1, "Updated January 2004". Lines 157-165 | Period | https://camelot.allakhazam.com/Maps/Midgard/dungeon/tuscarenglacier/Tuscaran_Glacier_Carne.pdf | 43d95049 |
| S3 | DAoCpedia (German wiki), "Gletscherhöhlen", as archived 20 April 2006. Lines 121-139 | Period | http://www.daocpedia.de/index.php/Gletscherh%C3%B6hlen | 316fcda9 |
| S4 | JeuxOnLine, "Le Glacier Tuscaran décortiqué", Fugo, July 2005. Lines 203-210 | Period | http://forums.jeuxonline.info/showthread.php?t=548012 | f2fedf4f |
| S5 | FreddysHouse, "about the Tuscaran Glacier...", page 2, July 2006. Lines 76, 88 and 113 | Period | https://forums.freddyshouse.com/threads/about-the-tuscaran-glacier.198622/page-2 | 3fc03c4f |
| S5b | FreddysHouse, "TG raids again", page 3, July 2003. Line 162 | Period | https://forums.freddyshouse.com/threads/tg-raids-again.134596/page-3 | e028dc38 |
| S6 | CapnBry's radar survey, Hurika. Undated | Period (undated) | http://capnbry.net/daoc/mobs.php?f=xml&m=3048 (map: ?m=3048&z=160) | b64d9f7e, e8ef4a6c |
| S7 | CapnBry's radar survey, Torst. Undated | Period (undated) | http://capnbry.net/daoc/mobs.php?f=xml&m=3049 (map: ?z=160&m=3049) | 7a469376, f71454d7 |
| S8 | FreddysHouse, "Summ SM questions", Varg_exc, 24 August 2006. Lines 96-97 | Period | https://forums.freddyshouse.com/threads/summ-sm-questions.202684/ | 27e762b5 |
| S9 | Allakhazam, Hurika, comments of 5 and 6 June 2003 (archived 13 May 2005). Lines 158-176 | Period | https://camelot.allakhazam.com/db/search.html?cmob=6059 | 89ed7ef1 |
| S10 | Allakhazam zone list, and Torst's page (archived 7 March 2006) | Period database | https://camelot.allakhazam.com/db/search.html?cmzone=76 ; ?cmob=6076 | 0114249d, 1d11528b |
| S11 | CapnBry's radar survey, Issorden. Undated | Period (undated) | http://capnbry.net/daoc/mobs.php?f=xml&m=3047 | bdb9a0be |
| S12 | Patch notes 1.64, 12 August 2003. Line 217 | Official (copy) | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.64 | 26ac3ecd |
| S13 | VN Boards, Realm of Midgard, "Glacier Hunting Guide // Tips and Tricks // Cheat Sheet": Dabokel (Bors), 3 March 2003, line 93; Gothis on amnesia, 5 March 2003, line 336 (archived 30 January 2005) | Period | http://vnboards.ign.com/message.asp?topic=46131774 | 60242c14 |
| S14 | Patch notes 1.101, 24 February 2010. Line 283 | Official (copy) | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.101 | adc73840 |
