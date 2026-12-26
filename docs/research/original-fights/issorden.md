# Issorden, Tuscaran Glacier

Issorden is a large level 78 skeleton in Tuscaran Glacier, the Midgard epic dungeon of the Shrouded Isles expansion. He stands in the middle of the skeleton hall, below an ice bridge. He was seen as the easiest boss of his wing: the work is clearing the skeletons around him. He himself roots everyone nearby and throws bolts at random people.

Grades used below: **Official** (Mythic text), **Period** (player report up to 2006), **Late live** (live game after 2006), **Freeshard** (private server), **Script** (emulator code, not evidence).

## The original fight

1. **The way down.** An ice bridge crosses the hall above him. Raids either send a puller down the slide first (2003) or all jump off the bridge at full health, a fall that takes 99 percent (2004). Period [S8] [S2].
2. **Shots at the bridge.** He could shoot people who crossed the bridge above him. The French guide warns that it hurts a lot. The German wiki says he shoots an icicle up and then stays stuck in his attack stance, and that the player who was hit has to log in again. Period [S3] [S4].
3. **The skeletons.** About 10 icebound skeletons guard him. They all attack when a puller is about half way to Issorden. They freeze when he steps back past an invisible line, and come on again when he steps forward. A skeleton can only be hit from Issorden's side of it. Period [S8], copied by [S1] and [S2]. The German wiki explains the misses as a line of sight problem, and advises fighting on the small ice ridges. Period [S3].
4. **Issorden himself.** He does not move. Period [S4]. He casts an area root, so everyone must get up to him at once. Period [S8] [S3].
5. **Bolts.** He bolts people in the raid's groups at random. Period [S4].

Two independent sources call him only a little harder than one of his skeletons. Period [S8] [S3].

## How raids beat it

- Clear the whole hall first. Period [S8] [S3]. Use the invisible line to bring a few skeletons at a time. Period [S8].
- Rest for 60 seconds, then rush him so that the root catches everyone within melee reach. Period [S8].

## Numbers

| Value | Figure | Grade | Source |
|---|---|---|---|
| Level | 78 | Period | [S3] [S5] |
| Fall from the bridge | 99 percent of health | Period | [S2] |

No figure was found for the range, damage or timing of his bolt, or for the size of his root.

## Changes over the years

- **1.64 (12 August 2003):** he no longer drops class chest pieces. Official [S6].
- **1.82 (16 February 2006):** "Issorden in Tuscaran Glacier has had its aggression radius lowered to help players get to the encounter easier." Official [S7]. No number is given. The page header says 2005, but the same notes were posted on Allakhazam on 16 February 2006 [S7b].

## Where sources disagree or stop

- S1 and S2 are two editions of one guide. Its text about Issorden is copied from Dabokel's thread S8, as the guide itself says (S1, lines 185-188). S8 and S1 count as one witness. The jump off the bridge is new in S2.
- The wiki says he can do nothing except the area root. The French guide says he also bolts. The same wiki page mentions the icicle he shoots at the bridge, so the bolt has two witnesses.
- One respawn rule is reported: if only Issorden is killed, he does not come back until the frost skeleton at the tunnel entrance is killed too. Period [S3]. The guide describes a separate clock for this wing of 8 to 10 hours [S1] [S2]. A player of July 2006 "never quite figured out" what triggers the respawn and suspected some ordinary monster in the area. Period [S9].
- Nobody says how far his bolt reached. Inferred: it reached a fair distance, since it could hit people on the bridge.

## Original compared with the scripts

| Topic | Original | Ours | Core | Closer |
|---|---|---|---|---|
| Choice 31: who the Frost Sphere can pick | Random people of the raid. No range known | Random raider within 1,800, which is also the spell's range | Random player within 2,500, but the spell only reaches 1,800, so some casts fail | No evidence for either number |
| Random bolt exists | Yes | Yes, every 25 to 35 seconds | Yes, but only at players, not bots | Both |
| Dead or departed players picked | No sign of it | No, the list is made fresh each time | Yes, the list is never emptied | Ours |
| Area root | Yes | Yes, radius 1,500 | Same | Both |
| Skeletons join him | About 10 around him | 7 linked skeletons join | Same | Both, roughly |
| Stands still | Yes | Not set in the script. His NPC template was not checked | Same | Not checked |
| Aggro range | Lowered in 1.82, no number | 600 | 600 | Both |

**Choice 31, advice:** keep ours. The original supports a bolt at random raiders, and ours delivers one each time. Picking someone the spell cannot reach only loses the bolt.

## Sources

| ID | What it is | Grade | Address | Saved copy |
|---|---|---|---|---|
| S1 | Tuscaran Glacier map and hunting guide, Carne DelMuerto, PDF made 22 July 2003. Lines 107-119 | Period, copy of S8 except the respawn clock | https://camelot.allakhazam.com/Maps/Tuscaran_Glacier_Carne.pdf | ce062f2a |
| S2 | Later edition of S1, "Updated January 2004". Lines 137-147 | Period | https://camelot.allakhazam.com/Maps/Midgard/dungeon/tuscarenglacier/Tuscaran_Glacier_Carne.pdf | 43d95049 |
| S3 | DAoCpedia (German wiki), "Gletscherhöhlen", as archived 20 April 2006. Lines 94-107 | Period | http://www.daocpedia.de/index.php/Gletscherh%C3%B6hlen | 316fcda9 |
| S4 | JeuxOnLine, "Le Glacier Tuscaran décortiqué", Fugo, July 2005. Lines 198-199 | Period | http://forums.jeuxonline.info/showthread.php?t=548012 | f2fedf4f |
| S5 | Allakhazam: zone list and Issorden's page | Period database | https://camelot.allakhazam.com/db/search.html?cmzone=76 ; ?cmob=6070 | 0114249d, c755026f |
| S6 | Patch notes 1.64, 12 August 2003. Line 217 | Official (copy) | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.64 | 26ac3ecd |
| S7 | Patch notes 1.82. Line 500 | Official (copy) | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.82 | 237eb0d8 |
| S7b | Allakhazam news, "Up At Noon - 1.82", 16 February 2006. Line 441 | Official (copy) | https://camelot.allakhazam.com/story.html?story=6978 | c039ad33 |
| S8 | VN Boards, Realm of Midgard, "Glacier Hunting Guide // Tips and Tricks // Cheat Sheet": Dabokel (Bors), 3 March 2003 (archived 30 January 2005). Line 91 | Period | http://vnboards.ign.com/message.asp?topic=46131774 | 60242c14 |
| S9 | FreddysHouse, "about the Tuscaran Glacier...", Danord_durin, 1 July 2006. Lines 365-367 | Period | https://forums.freddyshouse.com/threads/about-the-tuscaran-glacier.198622/ | 9f7b1c87 |
