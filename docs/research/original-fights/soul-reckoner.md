# Soul Reckoner, Caer Sidi

The Soul Reckoner is the ninth of the ten key bosses in Caer Sidi, Albion's epic dungeon in the Shrouded Isles expansion. He is a level 81 undead ghost [S7]. He opens the way to the last part of the dungeon. Two things make the fight special: he cannot be hurt while the souls around him live, and players reported that he gains life when he kills someone.

## The original fight

1. **Clearing first.** The hall is full of other monsters. If he is attacked early he calls them all in, but pulling them does not call him (Period) [S1]. German and French guides give the same order: clear the area, then take him last (Period) [S5] [S9].
2. **The souls.** He stands among floating "Reckoned Souls", level 75 [S8], which look like greenish lights. Guides count 5 or 6 (Period) [S3], then 6 (Period) [S4] [S5].
3. **The shield.** No damage reaches him until every soul is dead (Period) [S1] [S2] [S4] [S5]. An attack during this time gives the message that he "brushes off" the attack [S1, 291].
4. **The shield drops.** The message "the Soul Reckoner flickers briefly" appears [S1, 299] [S4, 191]. There can be a short delay between the message and the first damage (Period) [S4] [S5].
5. **His room.** He cannot leave his room. At its edge he cannot be damaged and must be drawn back to the middle (Period) [S1] [S4] [S5].
6. **The body.** He hits for spirit damage and also uses a life drain (Period) [S6]. Cold magic works well on him (Period) [S4] [S5].
7. **Healing on a kill.** Vacca wrote, by 21 April 2003, that he "will regain a significant amount of life when he kills someone, like legion" [S1, 288]. Jion wrote in 2006 that he gains life at each person's death [S5, 414]. No guide gives an amount or a percentage. Two authors were unsure (see below).

## How raids beat it

- Clear the wing, including the antitheses near the entrance [S5] [S6].
- Shoot the souls from outside the room, then rush him [S4].
- Kill the souls one at a time by assisting, then turn on him in the middle of the room [S1] [S6].
- Keep everybody alive so that he cannot heal [S1] [S5]. A large raid can handle everything at once. Healers may stay outside the room to avoid his attention [S5].
- If he stays immune with the souls dead, make sure everything nearby is dead, back off and try again [S1].

Guides call him easy once the souls and the area are cleared: "an easy key to take down" [S6, 423].

## Numbers

| Value | Figure | Grade | Source |
|---|---|---|---|
| Level | 81 | Official guide book, player database | S11, S7 |
| Level of a Reckoned Soul | 75 | Official guide book, player database | S11, S8 |
| Number of souls | 5-6 (spring 2003); 6 (2003); about 6 (2006, from memory) | Period | S3, S4, S5 |
| Heal per kill | "significant", no figure | Period | S1 |
| Return of the dungeon's monsters | 8-12 hours, or 8-10 hours from the first key boss | Period | S1, S6 |

## Changes over the years

- **Version 1.98, 6 May 2009 (Official):** "Bosses in Caer Sidi will no longer call on the aid of local minions for assistance." [S10, 315]. All but one door in the dungeon was also unlocked. The note does not say whether his own souls count as minions.
- **June 2012 (Late live):** a player still reports that the souls must die first and that "they all attack at once" [S7, 132].

## Where sources disagree or stop

- **The heal is not fully proven.** Salaris (February 2003) wrote that he seems to gain life on kills "or he simply has a high regeneration rate" [S2, 168]. The Essentials guide repeats this and adds that it is "not been 100% verified" [S4, 193]. Vacca and Jion state it as a fact. The life drain that Gwaeni and Niysa report [S6] could explain part of what people saw.
- **No amount.** No source gives the size of the heal. Three guides compare it with Legion's, but no figure for Legion was found in the saved pages either. This cannot decide between 5% and 20%.
- **More souls during the fight.** No source mentions souls that come back while the fight goes on.
- The Essentials guide credits Salaris and Vacca, so it is only partly independent. Vacca, Jion, and Gwaeni and Niysa read as independent accounts.
- A German page on DAoCpedia also covers him (search excerpt only). The page asked for a bot check, so it was not opened or used.

## Original compared with the scripts

| Topic | Original | Ours | Core | Closer |
|---|---|---|---|---|
| **Choice 26**: heal when a raider dies | He gains life on a kill, "significant" by one account; amount unknown | 5% of his health | 20% of his health | Both have the rule. The amount cannot be decided |
| Damage while a soul lives | None | None by default (setting `epic_soul_reckoner_full_shield`); a quarter if switched off | None | Both |
| Souls at the start | 5-6 | 4-6 | 4-6 | Both |
| Souls during the fight | Not described | 1 or 2 new souls about every 70-85 seconds | Same | Neither has support |
| Room limit | Immune outside his room | Immune outside a set radius (900 or 1,500 units, by a setting) | Same, always 900 | Both |
| Life drain | Reported | Yes; it heals him | Yes; it heals him | Both |

The new souls matter for choice 26. With a full shield and returning souls, each kill also costs the raid more time than in the original. That supports the lower heal for this server, but it is a balance argument and not a source.

## Sources

| ID | What it is | Grade | Address | Saved copy |
|---|---|---|---|---|
| S1 | "Caer Sidi Guide" by Vacca, Camelot Vault, 27 May 2003. The same text is "Mad Cow's guide to Caer Sidi" on oc.edu, saved on 21 April 2003 (key 92085c30) and 5 June 2003 (key 8162fd63) | Period | http://camelotvault.ign.com/thegame/guides/epicraid/caersidi.shtml | cc3640a6 |
| S2 | "Salaris' Guide to Albion Epic Encounters" v0.1, VN Boards, 26 February 2003. Copied on FreddysHouse on 27 February 2003 (key 2db14fe1) | Period | http://vnboards.ign.com/message.asp?topic=45888307&replies=0 | da4365da |
| S3 | "Caer Sidi Essentials", Silver Daggers guild, first web version, captured 14 April 2003 | Period | http://www.silverdaggers.net/daoc/sidiguide/CaerSidiGuide.html | 43042be5 |
| S4 | "Caer Sidi Guidebook, The Essentials" v3.0 by Norwood Black (Palomides), 2003. Compiled from forums; credits Vacca and Salaris | Period | http://www.silverdaggers.net/daoc/sidiguide/Caer%20Sidi%20Essentials%20v3.doc | 0701b0d8 |
| S5 | "Guide Caer Sidi" by Jion (Broceliande, French), JeuxOnLine, 17 June 2006 | Period | http://forums.jeuxonline.info/showthread.php?t=682888 | 9ad5ab0d |
| S6 | "Caer Sidi Guide" by Gwaeni and Niysa, Camelot Vault, 23 September 2003 | Period | http://camelotvault.ign.com/thegame/guides/epicraid/gwaenicaersidi.shtml | cd106c55 |
| S7 | Allakhazam bestiary, Soul Reckoner, with a comment of 27 June 2012 | Late live | https://camelot.allakhazam.com/db/search.html?cmob=4231 | 183a5d4c |
| S8 | Allakhazam bestiary, list of Caer Sidi monsters | Period database, updated later | https://camelot.allakhazam.com/db/search.html?cmzone=84 | e022ea6f |
| S9 | "Cear SIDI Guide" by nigogin (German), forum of www.daoc-ootf.de, 9 July 2004 (lines 60-61). The Red Fist guild posted a longer edition in 2009 (8b6d7dd2) | Period | https://www.iphpbb.com/foren-archiv/1/46400/46240/cear-sidi-guide-28152296-2754-7.html | 18862a6a |
| S10 | Patch notes, version 1.98, 6 May 2009 | Official | https://camelotherald.fandom.com/wiki/Patch_Notes:_Version_1.98 | aa316347 |
| S11 | Prima official guide to Shrouded Isles, monster list (lines 6540 and 6548) | Official guide book | archive.org, Dark_Age_of_Camelot_Shrouded_Isles_Prima_Official_eGuide | 6d0c9b20 |
