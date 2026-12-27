# How the original boss fights worked

Written on 26 December 2026, before choosing what our boss scripts take from OpenDAoC-Core. Each file describes one
original fight: its steps, how raids beat it, numbers, changes over the years, open questions and how the original
compares with both scripts. The facts come from guides, raid reports, player comments and patch notes, mostly from
2002 to 2010.

A second reader checked every file against the saved pages and corrected it. The scripts were read, not run: nothing
here has been seen in the game.

The "Ours" columns describe our scripts as they were on that day. What was chosen, and what the scripts do now, is in
[UPSTREAM-SYNC.md](../../UPSTREAM-SYNC.md#boss-scripts).

## Fights

| Dungeon | Files |
|---|---|
| Caer Sidi (Albion) | [skeletal-sacristan](skeletal-sacristan.md), [silencer](silencer.md), [soul-reckoner](soul-reckoner.md), [host](host.md), [four-horsemen](four-horsemen.md), [apocalypse](apocalypse.md) |
| Krondon (Albion) | [scurceol-hyrde](scurceol-hyrde.md), [orylle-and-orshom](orylle-and-orshom.md) |
| Avalon City (Albion) | [syssro](syssro.md) |
| Hall of the Corrupt, Summoner's Hall (Albion) | [aidon](aidon.md), [govannon](govannon.md) |
| Galladoria (Hibernia) | [spindler-broodmother](spindler-broodmother.md), [easmarach](easmarach.md), [xaga](xaga.md), [olcasgean](olcasgean.md) |
| Fomor, Tur Suil (Hibernia) | [myrddraxis](myrddraxis.md), [balor](balor.md) |
| Tuscaran Glacier (Midgard) | [torst-and-hurika](torst-and-hurika.md), [issorden](issorden.md), [birghir-and-guthlac](birghir-and-guthlac.md) |
| Iarnvidiur's Lair (Midgard) | [iarnvidiur](iarnvidiur.md) |

The accounts of Balor, Iarnvidiur, and Birghir and Guthlac are thin.

## Which script is closer to the original

The files refer to these numbers as "Choice 1" to "Choice 31". "Ours" is this repository's script and "Core" is
OpenDAoC-Core's. The word in brackets is the strength of the evidence. Totals: Core 12, ours 1,
neither 6, not settled 12.

| Choice | Fight | Question | Closer to the original |
|---|---|---|---|
| 1 | [orylle-and-orshom](orylle-and-orshom.md) | Does Orshom join every fight? | Core (strong) |
| 2 | [iarnvidiur](iarnvidiur.md) | Teleport after a kill and respawn | Core (fair) |
| 3 | [host](host.md) | The Hosts' shared pull memory | Not settled |
| 4 | [apocalypse](apocalypse.md) | Copies of Rain of Fire after a reset | Neither (fair) |
| 5 | [silencer](silencer.md) | Attackers carried over from the last fight | Not settled |
| 6 | [four-horsemen](four-horsemen.md) | Morbus stuck in bug form | Core (strong) |
| 7 | [host](host.md) | Respawn when a Host vanishes | Not settled |
| 8 | [syssro](syssro.md) | Throws, helpers and the pit monsters after a respawn | Core (fair) |
| 9 | [spindler-broodmother](spindler-broodmother.md) | Newborns, throw and mesmerize after a respawn | Core (fair) |
| 10 | [myrddraxis](myrddraxis.md) | Missing heads, stuns and breaths after a respawn | Core (fair) |
| 11 | [aidon](aidon.md) | Illusions after a respawn | Core (fair) |
| 12 | [birghir-and-guthlac](birghir-and-guthlac.md) | Ice Spike that never comes back | Not settled |
| 13 | [scurceol-hyrde](scurceol-hyrde.md) | Immunity with no orb left | Core (strong) |
| 14 | [balor](balor.md) | Eye beam that never comes back | Core (fair) |
| 15 | [xaga](xaga.md) | Xaga without his lights | Core (fair) |
| 16 | [skeletal-sacristan](skeletal-sacristan.md) | The Sacristan's run | Neither (fair) |
| 17 | [olcasgean](olcasgean.md) | Air and Fire primal patrol | Core (strong) |
| 18 | [olcasgean](olcasgean.md) | The Water primal's retreat | Neither (fair) |
| 19 | [torst-and-hurika](torst-and-hurika.md) | How Torst's winds move | Not settled |
| 20 | [xaga](xaga.md) | Route of Xaga's lights and range of the heal | Not settled |
| 21 | [host](host.md) | What the other Hosts learn from a pull | Neither (weak) |
| 22 | [silencer](silencer.md) | How Silencer resists | Neither (strong) |
| 23 | [olcasgean](olcasgean.md) | The Earth primal's root | Not settled |
| 24 | [olcasgean](olcasgean.md) | How far the Earthmenders look for a wounded ally | Not settled |
| 25 | [olcasgean](olcasgean.md) | Damage and radius of the fire patches | Ours (weak) |
| 26 | [soul-reckoner](soul-reckoner.md) | Heal when a raider dies: 5% or 20% | Not settled |
| 27 | [easmarach](easmarach.md) | Retreat and heal at the waterfall | Neither (strong) |
| 28 | [govannon](govannon.md) | Health: 200,000 or 300,000 | Not settled |
| 29 | [govannon](govannon.md) | Heal at the demon change: 75% or 100% | Not settled |
| 30 | [torst-and-hurika](torst-and-hurika.md) | Do the griffons fly? | Core (strong) |
| 31 | [issorden](issorden.md) | Target radius of the Frost Sphere | Not settled |

Choices 1 to 15 are mostly script faults, such as a helper that vanishes without being killed. No player ever described
such a fault, so for those the sources only show what the fight should look like.

## Grades

| Grade | Meaning |
|---|---|
| Official | Mythic's own text, mostly patch notes |
| Period | Player reports up to 2006 |
| Late live | Player reports of the live game after 2006 |
| Freeshard | Private servers |
| Script | Emulator code. Shows what a script does, not what the original did |

Many guides copy one another, so several matching guides can be one source. The files say so where it was found.

## Saved copies

Every cited page has a key such as `18789d58`. It names a local copy: the original file, its text, and a PDF for web
pages. The copies are kept outside this repository, because it is public and the pages belong to their authors. The
source table in each file gives the web address too.

## Corrections to the older notes in [raid-sources](../raid-sources/README.md)

- `web-midgard-hibernia.md` and `wayback-corpus.md` say Xaga runs off for help halfway through the fight. The post is
  about a monkey on the other branch of the dungeon, most likely the Uaimh Lairmaster.
- `web-albion-df.md` and `web-midgard-hibernia.md` date patch 1.98 to 5 June 2009. The patch notes say 6 May 2009.

## Still to find

JeuxOnLine threads from 2003 to 2005 refuse automated readers and have no Wayback copy. They would have to be opened
and saved by hand. The most useful are topic 210553 (Caer Sidi, perhaps with a time for Silencer) and topic 268030
(Iarnvidiur).
