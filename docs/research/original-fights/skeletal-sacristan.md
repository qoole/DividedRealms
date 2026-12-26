# Skeletal Sacristan, Caer Sidi

The Skeletal Sacristan is the first of the ten key bosses in Caer Sidi, Albion's epic dungeon in the Shrouded Isles expansion. He is a level 77 undead [S8]. He does not fight. He screams for help and runs around the first floor until the raid catches him. His death starts the clock for the reset of the whole dungeon.

## The original fight

1. **Before the pull.** He stays in a small storage alcove on the first floor with several other monsters (Period) [S3, 131]. The French guide also speaks of attacking him "dans sa salle", in his room (Period) [S6, 341].
2. **The pull.** The message is "The Skeletal Sacristan looks at %t and screams!", where %t is his target (Period) [S2, 76] [S5, 313-315]. Every monster still alive on the floor comes (Period) [S3, 132] [S4, 220-223] [S6, 339].
3. **The chase.** He runs away and keeps running for the whole fight (Period) [S6, 339]. A German guide of July 2004 says the same (Period) [S12, 43]. He mostly uses the rectangular corridor and the cellar, rarely the staircase room, and has been seen behind doors 2 and 3 (Period) [S3, 138] [S6, 339].
4. **He turns back.** He flees from players. If they stand in a doorway he sees them and goes the other way (Period) [S6, 341]. Salaris advises holding him between two groups so that he keeps turning and gets stuck (Period) [S1].
5. **He does not attack** (Period) [S3, 137] [S4, 220-221] [S8, 153]. One raid report says he "rarely hit" [S7, 41].
6. **Walls.** He sometimes runs into a wall. Stepping back brings him out (Period) [S6, 340] [S8, 154].
7. **The kill.** It opens the first door and starts the timer: 8 to 10 hours until the dungeon resets (Period) [S1] [S2, 48] [S3, 47].

## How raids beat it

- Clear the whole floor first.
- Use /stick and hit him while running (Period) [S2, 78].
- Stun him. Slam works and lets the raid catch up (Period) [S3, 135]. The French guide advises chain stuns (Period) [S6, 340]. One player landed slam only a few times (Period) [S8, 154].
- Put casters along his route so that they hit him as he passes (Period) [S8, 154].
- Small raid: block the way out of his room so that he stays inside (Period) [S6, 341].

## Numbers

| Value | Figure | Grade | Source |
|---|---|---|---|
| Level | 77 | Official guide book, player database | [S9, 6546] [S8] |
| Speed, by two guides | "normal run speed (non-sprint)" | Period | [S3, 136], also [S6, 339] |
| Speed, by three other reports | "high speed", "sprint", like Speed of Sound | Period | [S1] [S8, 153] [S8, 144] |
| Dungeon reset after his death | 8 to 10 hours. One guide says 8 to 12, and the French guide gives both | Period | [S1] [S3, 47], [S4, 206], [S6, 195 and 344] |
| Raid size | 2 groups or more; very fast with 4 or 5 | Period | [S1] [S6, 341] |

## Changes over the years

- **Version 1.98, 6 May 2009.** Bosses in Caer Sidi no longer call local monsters for help (Official) [S10, 315]. Inferred: his scream was harmless from then on. All doors but one were also unlocked [S10, 314].

## Where sources disagree or stop

- **Speed is not settled.** Three reports say fast: Salaris writes "high speed" (February 2003) [S1], an Allakhazam comment of 13 April 2003 says he "will sprint all around the corridors" [S8, 153], and another of 1 December 2004 says he runs as if with a permanent Speed of Sound [S8, 144]. Two say normal: the June 2003 Silver Daggers guide, which states that most of its content was checked in raids [S3, 136], and the French guide of 2006 [S6, 339]. The two are the more detailed and were written by people who led or studied many raids, but they are outnumbered. No source gives a measured speed.
- **Encumbering items.** The same Allakhazam comment says he may drop items into bags, and adds that this was not tested. That is boss 2, the Spectral Provisioner [S4, 224-230].
- **Reset.** Early guides say the whole dungeon returns at once [S1] [S2]. Later ones say level by level [S3, 47] [S6, 195].
- **Pauses.** No source says that he stops at corners or changes speed between them.
- **A patrol before the pull.** No source describes one.
- The Vault wiki guide [S11] repeats S3 on speed and on not attacking. It adds one point: he runs only while he is in combat, so pets should keep hitting him [S11, 388]. It also says that with three or more groups he does not get out of the main hall [S11, 389].

## Original compared with the scripts

| Topic | Original | Ours | Core | Closer |
|---|---|---|---|---|
| Choice 16, how he moves | Runs without reported stops, only after he is attacked. Normal player speed by two guides, faster by three other reports | Always on his loop, 195 to 250, a new speed for each leg, and a stop at each corner. With the patrol setting off he walks at 130 to 160 and stands still while hit | Always on his loop at a steady 220, no stops | Core for the steady run. Neither for the start. The speed cannot be decided |
| Route | Flees from players, turns when blocked, mostly round the rectangular corridor | Fixed loop round the corridor | The same loop | Both in part |
| Before the pull | In his alcove | Already on the loop | Already on the loop | Neither |
| Scream for help | Yes, until version 1.98 | None | None | Both fit only the game after 1.98 |
| Attacks | None | None | None | Both |
| Stun | Works, sometimes | Immune | Immune | Neither |

Note on speed: both scripts are faster than an unbuffed player in this server's code (191). That makes one way to beat him, run with him and hit him, impossible without speed songs. Raids of the time often had speed songs, so this does not prove that he ran at 191. Our bots wait at points along the loop instead. That plan resembles the casters along the route in [S8] and would still work at 191.

## Sources

| ID | What it is | Grade | Address | Saved copy |
|---|---|---|---|---|
| S1 | "Salaris' Guide to Albion Epic Encounters", version 0.1, VN Boards, 26 February 2003 (line 164 in the saved text) | Period | http://vnboards.ign.com/message.asp?topic=45888307 | 6dbbc4ee |
| S2 | "Caer Sidi Guidebook, The Essentials" v2.0 by Norwood Black, Silver Daggers (Palomides), file dated 17 March 2003 | Period | http://www.silverdaggers.net/daoc/sidiguide/Caer%20Sidi%20Essentials%20v2.doc | 8672fc3a |
| S3 | The same guide, v3.0, file dated 3 June 2003 | Period | http://www.silverdaggers.net/daoc/sidiguide/Caer%20Sidi%20Essentials%20v3.doc | 18789d58 |
| S4 | "Mad Cow's guide to Caer Sidi" by Vacca Delira, Camelot Vault, page dated 27 May 2003. The same text was on the author's own site on 21 April 2003 (92085c30) | Period | http://camelotvault.ign.com/thegame/guides/epicraid/caersidi.shtml | cc3640a6 |
| S5 | "Caer Sidi Guide" by Gwaeni and Niysa, Camelot Vault, page dated 23 September 2003 | Period | http://camelotvault.ign.com/thegame/guides/epicraid/gwaenicaersidi.shtml | cd106c55 |
| S6 | "Guide Caer Sidi" by Jion (French), JeuxOnLine, 17 June 2006 | Period | http://forums.jeuxonline.info/showthread.php?t=682888 | 9ad5ab0d |
| S7 | "The Daggers to go Caer Sidi", raid report by the Silver Daggers guild, captured 18 September 2003 | Period | http://silverdaggers.net/daoc/caersidi.html | 0a687bd9 |
| S8 | Allakhazam bestiary, Skeletal Sacristan, with comments of 13 April 2003 and 1 December 2004 | Period | https://camelot.allakhazam.com/db/search.html?cmob=5748 | ecc6b0ef |
| S9 | Prima official guide to Shrouded Isles, monster list | Official guide book | archive.org, Dark_Age_of_Camelot_Shrouded_Isles_Prima_Official_eGuide | 6d0c9b20 |
| S10 | Patch notes, version 1.98, 6 May 2009 | Official | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.98 | aa316347 |
| S11 | "Caer Sidi Guide: ToA" by Edenslams of Iseult, Camelot Vault wiki, last changed 22 April 2009. Mostly copied from S3 | Late live, copy | http://camelotvault.ign.com/wiki/index.php/Caer_Sidi_Raid_Guide | ca1815d0 |
| S12 | "Cear SIDI Guide" by nigogin (German), forum of www.daoc-ootf.de, 9 July 2004 | Period | https://www.iphpbb.com/foren-archiv/1/46400/46240/cear-sidi-guide-28152296-2754-7.html | 18862a6a |
