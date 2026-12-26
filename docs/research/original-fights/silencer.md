# Silencer, Caer Sidi

Silencer is the fifth of the ten key bosses in Caer Sidi, Albion's epic dungeon in the Shrouded Isles expansion. He is level 81 [S10], a giant green ooze. He becomes immune to the damage type that hits him, one type at a time, and teleports anyone who then hits him with that type into a pool below. He is slow to kill rather than dangerous.

## The original fight

1. **Order.** Raids killed boss 6, the Bane of Hope, first. The way to him runs through the pool where Silencer drops people, so the pool is clear before the Silencer fight starts (Period) [S4, 243-249] [S5, 348-349].
2. **He stays put.** He cannot be pulled out of his room and does not move from his spot (Period) [S2, 98] [S5, 371] [S6, 372]. Raiders in trouble step back out of reach. The floor changes from tiles to cave ground there, and casters must stand near that line to reach him (Period) [S6, 373].
3. **He adapts.** When damage of one type hits him, he answers with a message to everyone near: "In response to %t's attack, the Silencer's body mass changes subtly, adapting itself to further slashing attacks" (Period) [S2, 100] [S3, 162]. The message names the type. One guide says his colour also changes (Period) [S5, 367-370]. A German guide of July 2004 describes the same sequence from its own raids (Period) [S8, 53].
4. **A short warning.** An early guide says about three seconds pass between the message and the real change (Period) [S2, 101]. The next edition of the same guide leaves this line out [S3].
5. **The teleport.** While he is immune to a type, a player who hits him with it is teleported to the pool in the caverns (Period) [S1] [S2, 99] [S4, 257-260] [S5, 368] [S6, 374]. The player climbs the ladder and runs back.
6. **The next change.** He keeps an immunity for a time and then adapts again. More attackers make the change come faster (Period) [S3, 163] [S6, 374]. The French guide explains why the timer exists: without it he would be impossible to kill, because he would change at once every time.
7. **Pets.** Pets are not teleported (Period) [S6, 376]. A guide of the later game confirms it from its own raids (Late live) [S13, 429].

## How raids beat it

- Clear his room from outside, then the corridor, the ladder and the pool.
- Read the message. Everyone who does the named damage type stops until the next message (Period) [S6, 375].
- Bring several damage types.
- Theurgist pets, a cabalist pet or a necromancer servant can do the work, because pets are not teleported. The French guide calls this the fastest way for one or two groups (Period) [S6, 376]. The 2009 edition of the German guide also reports a kill with one cabalist pet (Late live) [S14, 103]. A Vault wiki guide says that three theurgists, buffed pets and the melee fighters kill him in about a minute (Late live) [S13, 429].
- His own attacks are weak. A small raid takes long, but at worst it is a stalemate (Period) [S1] [S4, 260-261].

## Numbers

| Value | Figure | Grade | Source |
|---|---|---|---|
| Level | 81 | Official guide book, player database | [S9, 6544] [S10] |
| Delay from the message to the immunity | about 3 seconds | Period, one author, dropped in his next edition | [S2, 101] |
| Time between two changes | no figure found; shorter with more attackers | Period | [S3, 163] [S6, 374] |
| Raid size | 4 to 5 groups | Period | [S1] |
| Small raid | 1 or 2 groups with pets | Period | [S6, 376] |
| Length of the fight | about 1 minute with 3 theurgists and buffed pets | Late live | [S13, 429] |

## Changes over the years

- **Version 1.98, 6 May 2009.** All doors in Caer Sidi but one were unlocked, and bosses no longer call local monsters for help (Official) [S11, 314-315]. No patch note found changes the immunity.

## Where sources disagree or stop

- **Time between changes.** No source gives seconds. Two guides say only that more attackers make it shorter. The French author may have read the American guide, so these may not be two independent reports.
- **The three-second delay.** It stands in both spring 2003 editions of the Silver Daggers guide (43042be5 and 8672fc3a) and is missing in the June 2003 edition. TUNI repeats it, but as a copy. The sources do not say whether it was wrong or only cut.
- **Who is teleported.** Most guides say the player who hits with the wrong type. One says "all those people using it" [S4, 257-260].
- **Faults.** The German guide adds that the teleport was a little buggy: some players were moved and some were not, and nobody knew how the timing of a hit decided it (Period) [S8, 53].
- **What does not appear anywhere.** No source mentions a phase in which he resists every damage type at once.
- **A lead that could not be read.** A French thread, "Caer Sidi pour les nuls" (JeuxOnLine topic 210553), refused the page request. A search result suggests that it discusses a warning of about five seconds. This is not checked and is not used here.
- The French TUNI guide [S12] repeats the American guides, as its author says. It does not count as separate evidence. The same is true of lines 422 to 428 of the Vault wiki guide [S13]; lines 429 to 431 are its author's own.

## Original compared with the scripts

| Topic | Original | Ours | Core | Closer |
|---|---|---|---|---|
| Choice 22, how he resists | Immune to one damage type at a time, the last one that hit him. The others still work. More attackers mean faster changes | 99% resist to every type for 20 seconds. The chance grows with every 10 attackers and is zero below 10 | The same 99% to every type. The count grows with each hit, so any group size triggers it | Neither. Ours has one true part: the number of people attacking matters |
| Choice 5, attackers carried over | No source. The changes depend on the people attacking him in this fight | The list from the last kill can remain | The list is emptied when he spawns | No evidence. Inferred: Core fits better |
| Teleport to the pool | Yes, for players who hit with the immune type | None | None | Neither |
| Message | Names the attacker and the damage type | "becomes almost immune to any damage for short time" | The same | Neither |
| Where he fights | Does not leave his spot | No rule in the script (his database template was not checked) | The same | Not known |

Suggested rebuild, based on the sources: one immune type at a time, the message above, about three seconds of warning, then the immunity. Wrong hits teleport players to the pool, never pets. The time between changes gets shorter with more attackers. Its length must be chosen, because no source gives it. For small groups it should be long enough for everyone to swap. Our bot raid plan now keeps to nine attackers so that the script never triggers, and it would need a new plan: stop hitting when your own type is named.

## Sources

| ID | What it is | Grade | Address | Saved copy |
|---|---|---|---|---|
| S1 | "Salaris' Guide to Albion Epic Encounters", version 0.1, VN Boards, 26 February 2003. He led a team testing Albion encounters. The same text was posted at FreddysHouse on 27 February 2003 (2db14fe1) | Period | http://vnboards.ign.com/message.asp?topic=45888307 | 6dbbc4ee |
| S2 | "Caer Sidi Guidebook, The Essentials" v2.0 by Norwood Black, Silver Daggers (Palomides), file dated 17 March 2003. The web version (43042be5) has the same text | Period | http://www.silverdaggers.net/daoc/sidiguide/Caer%20Sidi%20Essentials%20v2.doc | 8672fc3a |
| S3 | The same guide, v3.0, file dated 3 June 2003. Says most of it was now checked in raids | Period | http://www.silverdaggers.net/daoc/sidiguide/Caer%20Sidi%20Essentials%20v3.doc | 18789d58 |
| S4 | "Mad Cow's guide to Caer Sidi" by Vacca Delira, Camelot Vault, page dated 27 May 2003. The same text was already on the author's own site on 21 April 2003 (92085c30) | Period | http://camelotvault.ign.com/thegame/guides/epicraid/caersidi.shtml | cc3640a6 |
| S5 | "Caer Sidi Guide" by Gwaeni and Niysa, Camelot Vault, page dated 23 September 2003 | Period | http://camelotvault.ign.com/thegame/guides/epicraid/gwaenicaersidi.shtml | cd106c55 |
| S6 | "Guide Caer Sidi" by Jion (French), JeuxOnLine, 17 June 2006 | Period | http://forums.jeuxonline.info/showthread.php?t=682888 | 9ad5ab0d |
| S7 | "Caer Sidi Raid - Sunday 20th July", FreddysHouse. Pin, 17 July 2003, writes of "Silencer porting half your force down the pit" | Period | https://forums.freddyshouse.com/threads/caer-sidi-raid-sunday-20th-july.135873/ | aadaa222 |
| S8 | "Cear SIDI Guide" by nigogin (German), forum of www.daoc-ootf.de, 9 July 2004. He says it rests on his own raids | Period | https://www.iphpbb.com/foren-archiv/1/46400/46240/cear-sidi-guide-28152296-2754-7.html | 18862a6a |
| S9 | Prima official guide to Shrouded Isles, monster list | Official guide book | archive.org, Dark_Age_of_Camelot_Shrouded_Isles_Prima_Official_eGuide | 6d0c9b20 |
| S10 | Allakhazam bestiary, Silencer. The comments are only about loot | Period, updated later | https://camelot.allakhazam.com/db/mob/5747 | f2a90289 |
| S11 | Patch notes, version 1.98, 6 May 2009 | Official | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.98 | aa316347 |
| S12 | TUNI Vade Mecum (French, undated), built on S1, S2 and S4 | Period, copy | http://tarbande.free.fr/fichiers/tuni.pdf | a7ebc5f0 |
| S13 | "Caer Sidi Guide: ToA" by Edenslams of Iseult, Camelot Vault wiki, last changed 22 April 2009. The Silencer part is copied from S3, except lines 429 to 431 | Late live, partly a copy | http://camelotvault.ign.com/wiki/index.php/Caer_Sidi_Raid_Guide | ca1815d0 |
| S14 | "Caer Sidi Guide", Red Fist guild (German), posted 22 July 2009. A longer edition of S8 | Late live | https://www.redfist.de/RF-Online/viewtopic.php?f=85&t=4053 | 8b6d7dd2 |
