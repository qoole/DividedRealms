# Codebase notes: what the trail graph does not tell you

Written for AI and developer sessions working in this repo. These 130 notes supplement the trail (graft) graph
in `.trail/cache`. The graph answers "where is X" and "what does this file do". This file holds what crosses files:
run order, ownership and threading rules, IDs that must change together, dead code that looks live, recipes, stale
docs and suspected bugs.

- **State described:** `main` at 67280e9b (DR-dev-0.1p), studied 2026-12-24. Line numbers drift, so search for the symbol.
- **How sure:** each note was written from source by one session and checked against source by another. Section 2
  was measured. Nothing here was seen in a running game, so by the rules in [AGENTS.md](../AGENTS.md) nothing here
  proves that a feature works.
- **How to read it:** the file is long. Read sections 1 and 2, then list the titles with
  `grep -n "^##" docs/CODEBASE-NOTES.md` and open the ones for your task.
- **Paths:** in the `Refs:` lines, `GS/` means `source/server/GameServer/`.
- **Upkeep:** when a note turns out wrong or is fixed, correct or delete it in the same commit.

## 1. Read this first

1. **Off the game loop, always `Post`.** Starting a timer or touching a brain from a Task, timer thread or socket is a
   rare race that throws. See `off-loop-code-must-post`.
2. **"The bot or boss vanished" usually means an exception.** An uncaught exception in a tick removes its owner from the
   world, or kicks the player. Search the log for `Critical error encountered in`. See `service-exception-side-effects`.
3. **Bots are not `GamePlayer`.** `is GamePlayer` skips every bot, and an account companion also carries
   `IsTemporaryGroupHelper`. See `bot-kind-predicates` and `is-gameplayer-checks-miss-bots`.
4. **`BotBrain.Think` and the world controller are ordered ladders of early returns.** New behaviour that never fires
   is nearly always starved by an earlier gate. `/bots why` names the gate. See `think-is-a-gate-chain`.
5. **Strings are APIs.** Bot activity text, camp ID prefixes, `rvr-` group IDs and boss class names are all compared as
   text. Renaming one compiles and breaks behaviour. See `activity-text-is-control-flow`, `id-prefixes-are-an-api`,
   `encounter-lookup-by-class-name`.
6. **The database decides which realm ability class runs**, and most `AtlasOF_*` classes no longer do.
   See `live-vs-dead-realm-abilities`.
7. **Darkness Falls is all or nothing.** One moved audited mob closes it to every gamebot, with a single log warning.
   See `df-certificate-closes-on-world-edits`.
8. **The server never reads `offline_population_settings` or `offline_local_options`**, whatever AGENTS.md suggests.
   Server settings are `ServerProperty` rows. See `offline-settings-tables-not-read-by-server`.
9. **The server drops indexes, and sometimes columns, that no C# class declares.** See `schema-sync-drops-undeclared`.
10. **A release ships the test install's own settings to every player.** Compare `ServerProperty` before a build.
    See `server-properties-ship`.
11. **"Legacy" tools are imported by the current release chain.** Do not delete `*_037.py`, `make_patch.py` or
    `OfflineDaoc.Patcher`. See `legacy-tools-are-live-dependencies`.
12. **`source/server/CLAUDE.md` and `source/server/AGENTS.md` are wrong for this fork**, yet load automatically there.
    See `server-claude-md-stale`.

## 2. Baseline: what builds and passes today

Measured on Windows 11 with .NET SDK 10 and Python 3.14, on a scratch copy of 67280e9b with no installed game.
Compare your own failures with this table before blaming your change.

| Check | Result |
|---|---|
| `dotnet build "source/server/Dawn of Light.sln" -c Release` | 0 errors, 676 warnings, about 1 minute |
| Server tests with CI's exclusion filter | 9,985 passed, 0 failed, 3 skipped (plus explicit probes not run), 3 min 10 s |
| `OfflineDaoc.Launcher` build | succeeds; its test suite was not run |
| `OfflineDaoc.Playtester.Tests` | 40 passed (fails 1 if built with `--artifacts-path`: it finds the repo from the output folder) |
| `OfflineDaoc.ProgressImport.Tests` | 4 passed |
| `OfflineDaoc.Passport.Tests` | **does not compile** |
| `source/tools`: `python -m unittest discover -s . -p "test_*.py"` | 160 run, 42 skipped, 0 failed |
| `source/tools/tests` | **125 run, 20 failures, 27 errors**, 7 skipped |
| `tools/release/tests`, `tools/claude-version/tests`, `tools/perf/tests` | 41, 34 and 12 run, all pass |
| `build_corpus.py --verify`, `check_runtime_names.py` | pass |
| `tools/release/check_versions.py` | **fails** |
| `source/tools/epic_encounter_catalog.py --check` | **fails** |

Why the red ones are red:

- **`OfflineDaoc.Passport.Tests`:** merge c8ddfa87 kept this repo's passport code on purpose but took Living Server's
  tests. They call members that exist only there (`SetVisitorsWelcome`, `PassportDecision`, `PassportTables.Decisions`).
  No CI workflow builds this project, so nothing reported it. The passport moves player characters, and its own test project
  currently guards nothing.
- **Encounter catalog (the 20 failures and `--check`):** the committed catalog and its test are Living Server's versions,
  while the boss scripts are this repo's or combined ones. The merge message says the catalog tests already failed before
  it. Five encounters changed since their hand check: hibcuuldurach, midgjalpinulva, albgolestandt, krackenschtein and
  glaciergiant. Re-read those five before regenerating (`boss-script-catalog-coupling`).
- **The 27 errors:** those tests open the modern test install's database without a guard. They need that install.
- **`check_versions.py`:** it still expects Living Server's "**Beta X is out.**" sentence, which the Divided Realms
  README no longer has. Retarget or retire it.

The last three make CI's `versions` and `encounter-catalog` jobs fail on any branch cut from here.

## 3. Suspected bugs

Read from code by one session and checked by a second one that tried to refute it. None was reproduced in a running game. Reproduce with a test before fixing.

### Setting atlas_api=true makes GameServer.Start() hang and breaks the launcher's stop
`api-host-blocks-start` (bug?)

The ApiHost constructor ends with `api.Run()`, which blocks until the web host stops, and GameServer.Start constructs it inline on the main thread. With `atlas_api` on and a `wwwroot/docs` folder under the working directory, Start never returns: PassportDesk, BotWatch, CombatNumbers and the patch notes never start, and ConsoleStart never reaches its stdin loop. The game is playable because the loop and sockets already run, but the launcher's `exit` is never read, so the only launcher stop is a force-close without a save. If `wwwroot/docs` is missing, the constructor throws first (PhysicalFileProvider): Start logs "Failed to start the server" and returns false, the game keeps running and stdin works, but those four services still never start. The property defaults to false, so this is dormant. Fix it by running the host on its own thread or with RunAsync before anyone enables it. The API shutdown route also needs a non-empty `api_password`. This comes from reading the code; it was not run.

Refs: GS/GameServer.cs:591-602; GS/API/ApiHost.cs:14-222; GS/serverproperty/ServerProperties.cs:3124

### One UDP socket error ends UDP receiving until the server restarts
`udp-receive-loop-dies` (bug?, medium confidence)

The UDP receive task only continues after a successful receive. Any SocketException is logged at debug level and then falls through to `return`, ending the loop for good. Two triggers are plausible on Windows: a datagram larger than the 64-byte receive chunk (WSAEMSGSIZE), and a connection-reset error after the server sent UDP to a client port that had just closed; the socket is never configured to ignore that reset. The effect is silent: UDP pings are no longer seen, UdpConfirm drops after 70 seconds, and UDP packets go out over TCP instead. If positions feel laggy after a client crash, suspect this. Read from the code, not reproduced.

Refs: source/server/CoreBase/Network/BaseServer.cs:221-275,28-29; GS/ECS-Services/ClientService.cs:97-99; GS/packets/Server/PacketProcessor.cs:258-277

### Item spells of type AfHitsBuff, Conversion, EffectivenessBuff and DmgReductionAndPowerReturn appear to do nothing
`legacy-effect-callbacks-not-called` (bug?)

A normal duration cast calls CreateECSEffect, and the base version returns a plain ECSGameSpellEffect. Only GameSpellEffect or LegacySpellECSEffect call a handler's OnEffectStart/OnEffectExpires, so a handler that keeps all its logic there gives the target an icon and nothing else. These four handlers (and MagicConversion, which derives from Conversion) do that and have no CreateECSEffect override, nor does their Master Level base class. The item-spell edit files create rows of these types, for example 'Boon Of Kings' 803371, 'Scepter's Boon' 806972 and the Conversion spell 'Inversion' 808716. Failing scenario: use such an item, the buff icon shows, but no AF/health, conversion or absorb is applied. Likely fix: override CreateECSEffect to return LegacySpellECSEffect, as WaterBreathingSpellHandler does, then check start/stop symmetry. For Conversion that is not enough: its attack hook uses Spell.Damage as the percentage, but row 808716 has Damage 0 and Value 50, and the hook only lowers the damage taken when the converted amount passes a very large threshold (100000), so the handler's arithmetic needs review too. This was found by reading, not by a test.

Refs: GS/ECS-Effects/LegacySpellECSEffect.cs:5; GS/spells/SpellHandler.cs:318; GS/effects/GameSpellEffect.cs:296; GS/spells/AfHitsBuff.cs:14; GS/spells/Conversion.cs:22,54-70

### Necromancer pet health still uses the old 5-rank Augmented Constitution table
`necro-pet-augcon-old-table` (bug?)

MaxHealthCalculator converts the owner's Augmented Constitution rank with AtlasRAHelpers.GetStatEnhancerAmountForLevel, which returns 6/12/18/24/30 and stops at 30. The live ability is ModernAugCon with 9 ranks worth 4/8/12/17/22/28/34/41/48. Scenario: an owner with rank 9 gives the pet 30 Constitution of health instead of 48, and rank 1 gives 6 instead of 4. Use ModernRealmRanks.Stats(rank) there, and check other callers of the AtlasRAHelpers amount functions for the same mismatch.

Refs: GS/propertycalc/MaxHealthCalculator.cs:112; GS/realmabilities_atlasOF/AtlasOF_RAHelpers.cs:8,108; GS/realmabilities/handlers/ModernRealmPassives.cs:13

### Pets with the Charge ability probably never charge
`pet-charge-type-mismatch` (bug?, medium confidence)

Two pet brains react to the ability key 'Charge' and then call Body.GetAbility<ChargeAbility>(). The realm ability migration binds that key to ModernCharge, which derives from TimedRealmAbility and not from ChargeAbility, so the lookup returns null and the branch silently does nothing. Scenario: a Bonedancer melee pet or other controlled pet whose template grants 'Charge' never uses it on a target more than 500 units away. Which pet templates grant the ability was not checked. A fix should look the ability up by key or by a shared base type.

Refs: GS/ai/brain/ControlledMob/ControlledMobBrain.cs:500; GS/ai/brain/Bonedancer/BdMeleeBrain.cs:23; GS/gameutils/SkillConstants.cs:200; source/tools/modern_realm_abilities.py:20; GS/realmabilities/handlers/ModernRecoveryRealmAbilities.cs:122

### Suspected: a tank companion already fighting ignores a new ordered target until that monster attacks the group
`tank-loses-ordered-pull-in-aggro` (bug?, medium confidence)

Scenario: a tank companion is in AGGRO on monster A and the player orders /pull on, or attacks, idle monster B. AssistPlayerAttack calls OrderPull, which adds B to the aggro list and then calls SetCurrentState(AGGRO). The AGGRO state's Exit wipes that list, so AttackMostWanted on the next line does not see B. If A hit the tank in the last five seconds the tank goes back to A; otherwise it finds no target. Damage companions recover because LeaderFocusTarget falls back to the leader's target or ActiveOrderedPullTarget and re-adds it, but it returns null for tanks unless there is an explicit focus or assist order. The live ordered pull keeps the bot in AGGRO, and because HasAggro is false the next player attack event, or the next Think while the player is attacking, repeats the wipe and stops the tank's swing again. The tank recovers once B targets a group member (FindProtectionTarget), which normally happens soon after the player hits B, so the visible case is mainly a /pull on a monster nobody has hit yet while the tank is still in its last fight's AGGRO state. A pull from IDLE or FOLLOW works. The likely fix is to switch state before AddToAggroList, or to skip the switch when already in AGGRO. This comes from reading the code only; it was not run.

Refs: GS/bots/BotBrain.cs:798-804,3546,829,1613-1619,4336,3575,4575; GS/bots/BotBrain.LeaderFocus.cs:26

### BotManager.ActiveBots never contains /spawn or account companions, so guild refresh and the companions_out invite check do nothing
`activebots-registry-empty-for-live-companions` (bug?)

ActiveBots is filled only by CreateBot and by the legacy login respawn. The live summon paths never register there, so GetBotsForOwner(player) is empty for today's companions. Concrete case: summon a companion, then join or leave a guild or change its emblem. PresentCompanions loops over nothing, so the companion keeps showing the old guild until it next enters the world. BotLedGroups' HasCompanions is also always false, although Grouped usually masks that because companions put the player in a group. Fix both by enumerating the player's group for GameBots whose Owner is that player, as Group.ReleaseCompanionsOf does. Do not use GetBotsForOwner in new companion code.

Refs: GS/bots/BotManager.cs:15,65,187,146; GS/bots/autonomous/AutonomousBotGuilds.cs:255; GS/gameutils/Guild.cs:724; GS/bots/autonomous/BotLedGroups.cs:737; GS/gameutils/Group.cs:463

### Deleting a monster in a release can leave it in played worlds
`world-step-deletes-miss-rerolled-mobs` (bug?, medium confidence)

Deletes still match the whole row (all columns except LastTimeRowUpdated), while updates were moved to field matching because the running server re-rolls monster size, level, stats and model. Scenario: a release removes a Mob row, the player's server has already rewritten that mob's Size or Level, the DELETE matches nothing, and the mob stays while the step is logged as applied. A fresh install does not have the mob, so the bug never shows there, and the build check applies the step only to a clean world. So far 0.38-dev9, DR-dev-0.1d and DR-dev-0.1h delete Mob rows (2, 10 and 5). When a release must remove mobs, add a repair that deletes by Mob_ID.

Refs: source/tools/OfflineDaoc.Patcher/WorldUpdate.cs:105; source/tools/make_patch.py:197; source/tools/modern_world_updates.py:46; source/tools/release-baselines/README.md; source/tools/release-baselines/modern/world-updates/world-DR-dev-0.1d.json:1

### Changing an already shipped gamedata.mpk row never reaches existing players
`client-patch-changed-row-never-ships` (bug?)

gamedata.mpk is the one AnyBuild entry: rows are merged by ID into whatever archive the player has. If one of our IDs already holds a different row, Adapt returns the input unchanged, and IsCurrent then treats the file as up to date. Scenario: release A ships objects.csv row 4929, release B edits row 4929 and adds a new row. A client copy patched by A gets neither the edit nor the new row, no error appears, and REPAIR CLIENT skips the file too because it uses the same IsCurrent test. Only a fresh client copy gets release B's rows. Treat shipped catalog rows as immutable: give changed art a new ID and repoint the items. A real fix would recognise our own older rows, or rebuild from the remembered source client.

Refs: source/tools/OfflineDaoc.Launcher/ModernClientSetup.cs:62,256,276,170; source/tools/make_client_patch.py:597

### The modern package builder can ship the owner's host password hash
`modern-package-keeps-host-password` (bug?)

server_config() resets IP, UdpIP, UPnP and PublicIP but not HostPasswordHash, and check_package() does not look for it. The 0.37 builder has clear_hosting and check_not_hosting for exactly this, and the modern builder calls neither. Running server_config on a sample config left <HostPasswordHash>abc</HostPasswordHash> in place. Scenario: the owner packages while Host for Friends has a password set. Players then receive that fixed-salt SHA-256, and when one of them hosts, friends cannot create accounts because the server demands a password nobody knows (loopback logins are exempt, so solo play hides it). Turning hosting off first clears the hash. The fix is to call release.clear_hosting and release.check_shipped_configs in the modern build.

Refs: source/tools/build_modern_test_package.py:221,242; source/tools/build_release_037.py:313; GS/packets/Client/168/HostPassword.cs:22; source/tools/OfflineDaoc.Launcher/HostForFriends.cs:87

### loot-rules.json is a player setting the updater does not protect
`loot-rules-overwritten-by-update` (bug?, medium confidence)

The launcher's loot drop rate and bonus line choices live in runtime/server/loot-rules.json. PlayerFiles.Settings protects bot-goals.json, serverconfig.xml, overlay.json and others, but not this file. keep_runtime() also lets the owner's own loot-rules.json into the package. Scenario: a player picks 5x loot, installs the next release in-app, and the file is replaced by the package's copy whenever the owner's install has one. That also makes the owner's loot tuning the public default. No package or test install was available, so whether the file ships today is inferred from the code and from the comment about an 'installed file'. Fix both ends: add it to PlayerFiles.Settings and decide on purpose what the package ships. Any new launcher settings file needs the same two decisions.

Refs: source/tools/OfflineDaoc.Launcher/LootSettings.cs:29; source/tools/OfflineDaoc.Launcher/Updates/UpdateInstaller.cs:32,109; source/tools/build_modern_test_package.py:66; source/tools/build_release_037.py:58

### The CI exclusion list drops about 90 ordinary unit tests along with the installed-file probes
`ci-exclusion-hides-pure-tests` (bug?)

CI turns each line of ci-excluded-tests.txt into FullyQualifiedName!~.<name>, so the whole class is excluded. Most of the 47 classes are [Explicit] probes, but six mix or contain only pure tests: UT_RealmRaidRecruitment (about 36 non-explicit cases), UT_FrontierSupplyMerchants (about 31), UT_DragonEncounterAdds (9), UT_RealmEventRecords (6), UT_DragonRallyRoute (5) and UT_Classic165SpawnRestoration (1). UT_RealmEventRecords has no Explicit test and reads no installed file. Raid recruitment or realm-event-record regressions therefore pass CI green, so run those classes locally after touching that code. The filter is a substring match: a new class whose name starts with an excluded name is dropped too. The file must hold bare names only, because a comment line would become a filter term.

Refs: .github/ci-excluded-tests.txt:29; .github/workflows/build-and-test.yml:98; source/server/Tests/UnitTests/UT_RealmEventRecords.cs:10; source/server/Tests/UnitTests/UT_RealmRaidRecruitment.cs:104; source/server/Tests/UnitTests/UT_FrontierSupplyMerchants.cs:142

### Account companion XP is added without a lock, although deaths are processed in parallel
`companion-xp-award-not-locked` (bug?, medium confidence)

The reaper runs deaths through GameLoop.ExecuteForEach, so two monsters that die in one tick can pay the same character on two threads. Players are protected by AwardLock. Autonomous gamebots got _experienceLock after a real crash, in which two kills levelled one bot at once and SortSpells threw. GainExperience sends account companions to GainAccountCompanionExperience before that lock, and AwardBotOnNpcKill takes none either. Scenario: a player's group kills two monsters with one area spell while a companion is close to a level. The two threads can lose one XP award, apply level growth twice, or rebuild the spell lists at the same time; an exception there would hit the reaper's handler. The likely fix is to take _experienceLock around the companion path too. This comes from reading the code; it was not reproduced. That handler would remove the dead monster at once, so the rest of its ProcessDeath (quest credit, respawn) would be skipped. A tick with a single death runs inline and is safe.

Refs: GS/ECS-Services/ReaperService.cs:41; GS/serverrules/AbstractServerRules.cs:1120,1143-1148; GS/bots/GameBot.cs:2170-2176,2218-2246; GS/bots/AccountCompanions/GameBot.AccountCompanion.cs:450-471

## 4. Flows that cross areas

### One kill, four kinds of participant: how damage becomes XP, loot and credit
`npc-kill-reward-flow` (architecture)

The XP, loot, realm points and bounty points of a monster kill go through AbstractServerRules.OnNpcKilled. Quest kill credit does not: GameLiving.ProcessDeath gives it separately through QuestKillCredit, and some boss scripts award kill points themselves. A dead autonomous gamebot that is an eligible victim is paid as a realm-point kill and the method returns early, so it never gives NPC XP or loot. Pet damage is first credited to the root owner. Players, account companions and autonomous gamebots then count as participants. A /spawn helper earns nothing: ResolveNpcKillRewardOwner folds its damage into its owner before participants are counted. The owner then counts as one participant even if only the helper did damage, and the owner's grey check applies. If one non-helper participant sees the monster as grey, or is a guard, the whole kill pays no XP, loot or points to anyone (quest credit is separate). Players and bots then use separate award methods (AwardPlayerOnNpcKill and AwardBotOnNpcKill), so a change to the XP formula must be made in both, and account companions use the player's rate (xp_rate), not bot_xp_rate. Loot owners are ordered by damage, unless a realm raid replaces them with the expedition's bots near the monster.

Refs: GS/serverrules/AbstractServerRules.cs:1070-1080,1241-1254,1269-1300,1864-1874,1414,1181-1207; GS/bots/AccountCompanions/GameBot.AccountCompanion.cs:432-440; GS/gameobjects/GameLiving.cs:2111-2128

### hybrid_coop_pvp swaps the whole rule set; know which mode the world is in before judging any PvP or grouping behaviour
`hybrid-coop-rules-model` (architecture)

When the server property hybrid_coop_pvp is on, ScriptMgr.CreateServerRules returns HybridCoopRules whatever ServerType says. The code default is off, and the rules object is created once, so a change needs a restart. In co-op mode all realms are friendly and can group outside coop_war_zones. Inside them, realms fight as normal, but a group or battle group always stays one team. Old Frontiers are co-op land in this mode. The same switch also changes Darkness Falls entry, the teleporter catalogue, keep hostility, realm-point eligibility and which zones gamebots treat as frontier, so a report about any of these needs the mode first. docs/COOP-GUILD-WARFARE.md describes an older design: it lists Old Frontiers as war zones and says unrelated players of one realm are enemies there. The code treats the same realm as friends, so trust the code. The committed world steps do not contain hybrid_coop_pvp: read the ServerProperty row of the install in question. Do not switch hybrid_coop_pvp with /serverproperties refresh: the cached rules object stays, but every direct HybridCoopRules.Enabled check flips, so the server runs half in each mode. coop_war_zones is different and is re-parsed whenever its value changes.

Refs: GS/gameutils/ScriptMgr.cs:1046; GS/GameServer.cs:161-182; GS/serverrules/HybridCoopRules.cs:22-29,113-125,159-199; GS/serverrules/DFEnterJumpPoint.cs:20-23; GS/scripts/teleporters/TravelCatalogue.cs:86; GS/bots/autonomous/AutonomousWorldBotController.cs:6841-6846; docs/COOP-GUILD-WARFARE.md:98-117

### Two hard-coded 'RvR zone' lists and the coop_war_zones setting disagree
`three-rvr-definitions` (gotcha)

Region.IsRvR and Zone.IsRvR are fixed switch lists from the base game, while HybridCoopRules.IsWarLocation reads the coop_war_zones setting. They do not match. The Old Frontiers zones are still IsRvR, although they are co-op land in hybrid mode. Labyrinth (245) is a default war zone, but it is in neither IsRvR list. Changing coop_war_zones therefore moves who may fight, but not what IsRvR drives: the rvr_zones_xp_rate multiplier for players, companions and gamebots, the mob loot rate, Hasteners, /who hiding, mounts and several bot chat rules. When you add or move a war area, edit both lists or decide on purpose which rules should follow. In new code use IsWarLocation for 'can realms fight here', and do not assume that IsRvR means the same. The two lists also differ from each other: Old Frontiers are only in the Zone list, and New Frontiers (163) only in the Region list.

Refs: GS/world/Region.cs:306-331; GS/world/Zone.cs:126-159; GS/serverrules/HybridCoopRules.cs:29,75-93; GS/gameobjects/GamePlayer.cs:4532; GS/bots/GameBot.cs:2202-2203; GS/Managers/RandomObjectGeneration/AtlasMobLoot.cs:287-301

### When a changed setting takes effect, and which setting hides another
`setting-change-when-it-applies` (recipe)

Most settings are ServerProperty rows that are copied into static fields at server start. The launcher refuses to save them while the server runs. An admin can reload them all with /serverproperties refresh, but anything chosen once at start stays as it was, for example the rule set selected by hybrid_coop_pvp. Exceptions: population_enabled and startup_ramp_minutes are re-read from the database by the population poll every 8 to 30 seconds, and loot-rules.json is reread live, while bot-goals.json is read once at start. A row whose value cannot be converted logs 'Exception in ServerProperties Load'. On a refresh the field keeps its old value; at server start it keeps its C# initial value, which is 0 or false for most settings (XP_RATE becomes 0), not the property's default. The two XP rates on the Game tab have an override: xp_rate_by_level and bot_xp_rate_by_level (Living Server tab) replace them inside every listed level range. If a rate change 'does nothing', check those rows first.

Refs: source/tools/OfflineDaoc.Launcher/MainForm.cs:2079-2089,2306-2336; source/tools/OfflineDaoc.Launcher/ServerSettings.cs:25-28; GS/commands/admincommands/serverproperties.cs:28-34; GS/serverproperty/ServerProperties.cs:3303-3348; GS/bots/autonomous/AutonomousPopulationController.cs:409-426; GS/gameutils/LevelRangeXpRates.cs:10-13,47-70; GS/GameServer.cs:322

### From the launcher's '+ Lv.' button to a gamebot in the world
`launcher-roster-to-live-bot` (architecture)

The launcher inserts offline_world_bots rows itself, in one transaction that also sets population_enabled to true and active_target to the row count. This works while the server runs: the population controller rereads the roster every 8 to 30 seconds and logs bots in through the ramp. It aims for the whole non-retired roster, or for the scheduled part when Living Server schedules are on; active_target plays no role in that number. Because every create or delete rewrites population_enabled, a value set by hand does not last, and deleting the last bot turns the population off. At login the server may move the bot away from its saved spot: to the realm entrance in Darkness Falls, to the capital if it was saved beside a boss, or to a bind point if it logged out dead. A database position that differs from the live one is therefore normal just after a restart. If bots never appear, check population_enabled, the IsRetired flag, then the log for 'Autonomous population poll failed' or 'Could not load autonomous bot'.

Refs: source/tools/OfflineDaoc.Launcher/MainForm.cs:2849-2943,3319-3345; GS/bots/autonomous/AutonomousPopulationController.cs:87-179,200-316,409-430

### A class across client patch, creation checks, launcher and level-50 kit
`class-end-to-end-checklist` (recipe)

The other class notes cover the server and launcher tables; these are the steps between them. Client: turn one of the realm's Reserved slots (68-73) into the class in patch_class_slots.py; the server has no such class until eCharacterClass gets it. native_custom_class_slots with a client of 1.125 or later makes the server treat 60-62 as real Maulers instead of translating them to the Sovereigns. It does not gate new class IDs by itself: only the Tuatha Sovereign is refused without it. Creation: CreateCharacter refuses a class because of its enable switch, realm, disabled_classes, disabled_races or EligibleRaces, and sends the player no reason. The switch refusals log nothing, and the disabled-class ones log only at Debug. Launcher: '+ Lv.50' copies offline_level50_loadouts rows for the class and throws if fewer than 15 are inserted, which cancels the whole batch. This happened when the modern classes were added. Extend KITS in source/server/tools/provision_level50_modern_classes.py and make sure the new rows reach a release world step. The tool edits a stopped database directly, so treat it as an owner-approved exception to the World Workshop rule.

Refs: source/tools/classslots/patch_class_slots.py:12-14,30-34; GS/gameutils/CustomClassSlots.cs:12-16; GS/packets/Client/168/CharacterCreateRequestHandler.cs:416-427,469-502,997-1005; source/tools/OfflineDaoc.Launcher/MainForm.cs:2923-2937; source/server/tools/provision_level50_modern_classes.py:1-34

### Choosing a live test: Playtester, TestClient or the real client, and why a GM account misleads
`proving-a-change-in-game` (recipe)

Playtester starts its own server from a copy of a server folder and accepts only a world made by make_test_world.py, so it cannot touch a played world. Its default port is 10300, and it covers login, save, chat, groups and a few quests. TestClient connects to a server that is already running and acts in that real world, so ask the owner first. Both speak protocol 1.127. TestClient's README says it cannot check graphics, 1.130-only behaviour or line of sight, so those need the owner's client. Do not test combat on a GM account. The launcher's 'Make Me a GM' sets PrivLevel 2, and the server then refuses every attack on that player. GM accounts also skip the class and race bans, the zone-point realm filter and the battleground level limits. When a player reports 'monsters ignore me' or 'it works for me', ask whether that switch is on. Playtester and TestClient results count only as tests: AGENTS.md calls a feature working only once it is seen in one of the owner's PC logs.

Refs: docs/PLAYTESTER.md:6-27,95-107; source/tools/OfflineDaoc.Playtester/TestWorld.cs:18,42-48; source/tools/OfflineDaoc.TestClient/README.md:9,50-52,59-63,72-79; source/tools/OfflineDaoc.Launcher/MainForm.cs:2242-2251; GS/gameobjects/GamePlayer.cs:293; GS/serverrules/AbstractServerRules.cs:405-407; GS/packets/Client/168/RegionChangeRequestHandler.cs:43-47,95-98

### Which log holds what, and how long it lasts
`log-file-map` (recipe)

Server logs are in runtime/server/logs. server.log has Debug and above and keeps 3 days. warn.log holds only the Warn level (3 days) and error.log only the Error level (7 days), so a warning is not in error.log. Routine bot lines go only to detail.log, for 2 days, and never reach server.log: AUTONOMOUS_GOAL_ATTEMPT, AUTONOMOUS_ROUTE_THREAT, AUTONOMOUS_TOWN_TELEPORT, AUTONOMOUS_STABLE_ROUTE_, DUTY_LEASE, BOT_AREA_SPELL, RVR_FRONTIER_DEPARTURE and a few more. The Info lines of PacketProcessor, ObjectDatabase, the database handlers and Zone are dropped, so log at Warn there if you need to see something. The launcher copies the console to runtime/logs/server-console.log, which is the place to look when startup fails. The shipped logconfig.xml replaces an install's copy only when the marker text differs, so raise LogConfigMarker together with the file or existing installs keep the old rules. A new high-volume bot line should be added to the detail filter. Fatal lines are in neither warn.log nor error.log, only in server.log and the console.

Refs: GS/config/logconfig.xml:19-58,107-128,130-155; GS/GameServer.cs:259-300; source/tools/OfflineDaoc.Launcher/MainForm.cs:3460-3462

### Realm Exchange listings are Inventory rows, and coin belongs to account plus realm
`exchange-and-wallet-storage` (invariant)

An exchange item is a normal Inventory row with an OwnerLot of 65001, 65002 or 65003 (Albion, Midgard, Hibernia); it is for sale only when SellPrice is above 0. MarketCache holds all listings in memory from startup, so change a listing through MarketCache and the broker, never by SQL on a running server. Gamebot listings expire after 24 hours; player listings never do. The offline_auction_* tables are not used by the GameServer; only the launcher, Setup, the world editor and a cleanup tool mention them. A player's coin is loaded from and saved to AccountXMoney, one row per account and realm, so all characters of that account in the realm share it, and the money columns on the character row only seed a missing wallet. A purchase takes locks in this order: TransactionLock, the AutonomousBotEconomy type lock, then DatabaseWriteLock. It commits the item, the buyer's wallet and the seller's payment together; a player seller's payment is held as proceeds to claim. Code that already holds DatabaseWriteLock must not call into the exchange, or it can deadlock with a purchase.

Refs: GS/gameobjects/CustomNPC/RealmExchangeBroker.cs:18-20,252-263,306-365; GS/gameutils/MarketCache.cs:15-50; GS/gameobjects/CustomNPC/RealmExchangeExpiry.cs:11-24; GS/gameobjects/CustomNPC/RealmExchangeTransactions.cs:80-102; GS/gameobjects/GamePlayer.cs:10319,10850-10876; source/tools/OfflineDaoc.Launcher/MainForm.cs:3273-3278

### On the 1.130 client a bot is an NPC on the server but a player on the wire
`bots-are-drawn-as-players` (invariant)

With bot_show_as_players on (the default), a 1.130 client gets player create and position packets for every GameBot, while all server rules still treat it as a GameNPC. The client keys players by session ID, so each shown bot holds one from 256 to 1400, unique per region and released when it leaves the world. When a region has none left, further bots appear as plain NPCs. Position goes out every 300 ms while moving and every second while standing; at the slower NPC rate standing bots faded in and out. So a change to NPC create, position or removal packets may not affect bots at all: look for the BotPlayerPresentation branch in PacketLib168, PacketLib1124 and ClientService. A new packet that names a bot by session must use TryGetSession. The 1.127 test clients and the legacy new client get the NPC packets, so they cannot show these bugs.

Refs: GS/bots/BotPlayerPresentation.cs:7-24,35-93; GS/serverproperty/ServerProperties.cs:2822-2826; GS/packets/Server/PacketLib1124.cs:134; GS/packets/Server/PacketLib168.cs:773,922-937,995; GS/ECS-Services/ClientService.cs:858-874; GS/packets/Client/168/PlayerCreationRequestHandler.cs:15-16

### A ZonePoint row behaves differently for a player and for a gamebot
`zone-point-player-vs-bot` (gotcha)

A player triggers a zone point by the ID the client sends. The server looks the row up at that moment, filters by realm, checks battleground level and runs the ClassType jump handler, which may refuse. The row's source position is not needed. Gamebots build a region graph from the same table instead: they load it once per process and use only rows whose SourceRegion and TargetRegion are both set and different. They apply their own realm and access policies and then call MoveTo directly, without the jump handler. Darkness Falls is the exception in effect: the bot policy calls the same DFEnterJumpPoint.CanRealmEnter rule. A new entrance can therefore work for players while no bot ever uses it, because the source is empty or the server was not restarted. A new refusal rule in a jump handler also has to be repeated in the bot policies. When a player uses a row with no SourceRegion, the server saves the player's position into it. In the test install that write becomes part of the next release diff, so fill in the source fields in the World Workshop edit.

Refs: GS/packets/Client/168/RegionChangeRequestHandler.cs:23-56,93-136,146-161,163-180; GS/bots/autonomous/AutonomousWorldBotController.cs:6931-6989,6993-7010,1103-1104,6696-6697; GS/bots/autonomous/AutonomousZonePointArrival.cs:14-41

## 5. Server core

The process is CoreServer's ConsoleStart (`--start`). It loads serverconfig.xml, then `GameServer.CreateInstance` opens the database and registers every [DataTable] type by reflection. That step also creates or rebuilds tables, all before `Start()` runs. `GameServer.Start()` is one long ordered list: scripts, server properties, integrity check, commands, IDatabaseUpdater classes, WorldMgr.EarlyInit (regions, zones, mob rows), rules, skills and event attributes, houses, guilds, keeps, doors, WorldMgr.Init (spawns), quests, ScriptEvent.Loaded, GameServerEvent.Started, sockets, and finally GameLoop.Init. The status becomes Open after that. Before GameLoop.Init, GameLoopTime is 0 and there is no game-loop thread pool; nearly everything runs on the main thread, except table registration and keep component loading, which use PLINQ. The main thread then reads console commands from stdin, and the launcher stops the server by writing `exit` there.

At runtime one GameLoop thread (30 ticks/s by default) runs a fixed service list: GameLoop, Timer, Client.Begin (receive and handle packets), Npc (brains), Attack, Casting, Effect, EffectList, Movement, Crafting, Reaper (deaths), Zone, Client.End (world updates and send), then the quest services. Services run one after another. Inside one service, items are spread over ProcessorCount threads with a barrier at the end. Objects enter and leave a service through ServiceObjectStore, and changes apply at that service's next tick. Threads outside the loop (save timer, bot status flush timer, Task.Run planners, sockets) must hand work back with `XService.Instance.Post`. Packets are received, parsed and handled on the loop. Outgoing packets are queued per client and flushed in Client.EndTick.

Persistence is the DOL ORM over SQLite: WAL, pooled connections and one in-process writer lock. Three save paths matter: direct SaveObject calls from game code, the 10-minute world save on a ThreadPool timer, and AutonomousBotStatusPersistence (16 bots per second, fully drained only at shutdown). Start reading with GameServer.Start/Stop, GameLoop.BuildTickSequence, GameServiceBase.Post, ServiceObjectStore, GameClient plus PacketProcessor, then SqliteObjectDatabase.AlterTable.

### Table registration deletes indexes, and sometimes columns, that the C# class does not declare
`schema-sync-drops-undeclared` (invariant)

On every start RegisterDataObject compares each table with its DataObject class. Any named index whose name is not one the class generates (`I_<table>_<col>` or `U_<table>_<col>`) is dropped, even when nothing else changed. If any declared column differs in type text or nullability, or is missing, the whole table is renamed, recreated and copied using only the declared columns, so extra columns and their data are lost. An extra column alone is harmless until some later class change triggers the rebuild. OfflineDaoc.Setup still creates `IX_offline_world_bots_*` and `IX_offline_bot_commands_pending`, which the server removes at its next start. Declare every column and index on the DataObject; never rely on one added only by a Python or launcher tool.

Refs: source/server/CoreDatabase/Handlers/SqliteObjectDatabase.cs:371,291,505; source/server/CoreDatabase/DataTableHandler.cs:148; source/tools/OfflineDaoc.Setup/Program.cs:199; GS/bots/autonomous/AutonomousBotEconomy.cs:1238

### Code outside the game loop must Post; starting a timer or adding a service object there can throw
`off-loop-code-must-post` (invariant)

ServiceObjectStore's add/remove buffers are DrainArrays created without `deferAddsDuringDrain`, so an Add or Remove that lands during that service's drain throws InvalidOperationException. ECSGameTimer.Start/Stop, brains, attack, casting, effect, movement and zone changes all go through this store. The failure is a rare race, so it will not show in tests. From Task.Run, System.Threading.Timer, socket callbacks or API endpoints, use `NpcService.Instance.Post(...)`, `ClientService.Instance.Post(...)` or `GameLoopService.Instance.Post(...)` and do the work in the callback. The per-client packet queues are the exception: they pass `deferAddsDuringDrain: true` and only delay the packet to the next send.

Refs: GS/Managers/ServiceObject/ServiceObjectStore.cs:67; GS/gameutils/Collections/DrainArray.cs:42-45; GS/ECS-Services/TimerService.cs:110-122; GS/ECS-Services/GameServiceBase.cs:27; GS/packets/Server/PacketProcessor.cs:30; GS/bots/autonomous/AutonomousPopulationController.cs:179

### An uncaught exception in a tick removes the owner from the world or kicks the player
`service-exception-side-effects` (gotcha)

Service tick wrappers send exceptions to GameServiceUtils.HandleServiceException. It removes the failing timer, brain or component from its service, then acts on the owner: a GamePlayer is kicked to the character screen and saved, and any other GameObject gets RemoveFromWorld(). A null reference in a small timer callback owned by a bot or mob therefore makes that actor vanish. When an actor disappears without a death, search the log for `Critical error encountered in <Service>`. Posted actions are different: their exceptions are logged and swallowed, with no effect on any owner. An exception that escapes an ExecuteForEach action entirely reaches GameLoop.Run, which calls GameServer.Stop() and ends the process.

Refs: GS/ECS-Services/GameServiceUtils.cs:25-72; GS/ECS-Services/TimerService.cs:64-67; GS/ECS-Services/GameServiceBase.cs:66-83; GS/Managers/GameLoop/GameLoopThreadPoolMultiThreaded.cs:163-174; GS/Managers/GameLoop/GameLoop.cs:95-101

### Services are serial, items inside a service are parallel, and one lone item hides races
`tick-order-and-parallelism` (architecture)

The tick order is GameLoop, Timer, Client.BeginTick, Npc, Attack, Casting, Effect, EffectList Begin/End, Movement, Crafting, Reaper, Zone, Client.EndTick, Daily/Weekly/Monthly quests. A death requested in Attack is handled by Reaper later in the same tick, and object updates reach clients in Client.EndTick. Two brains, two timers or two clients can run at the same moment on different threads, so shared state needs locks even though it is all on the game loop. When a batch has exactly one item it runs inline on the loop thread, so with one human player the client stages are effectively single-threaded; packet-handler races appear only when a friend joins. NpcService also runs four serial bot planning steps before the parallel brains, and their cost stalls the whole tick.

Refs: GS/Managers/GameLoop/GameLoop.cs:149-165; GS/Managers/GameLoop/GameLoopThreadPoolMultiThreaded.cs:125-133; GS/ECS-Services/NpcService.cs:29-48; GS/ECS-Services/ReaperService.cs:75; GS/ECS-Services/ClientService.cs:59

### Never call GameLoop.ExecuteForEach from inside a parallel item, or before the loop is running
`executeforeach-not-reentrant` (gotcha)

The pool has one shared WorkState, CountdownEvent and work-processor slot, so a nested call from a brain, timer or packet handler would overwrite the running batch. A nested call with one item appears to work because it takes the inline path, but its `finally` still calls Clear() on the current processor when the element type matches. Only call it from the serial part of a service Tick, as AutonomousCampPlanningPipeline does. The pool is created on the loop thread in Run(), so any call during GameServer.Start (load code, Started handlers) hits a null `_threadPool`.

Refs: GS/Managers/GameLoop/GameLoopThreadPoolMultiThreaded.cs:39-43; GS/Managers/GameLoop/GameLoop.cs:63-66; GS/GameServer.cs:548-555; GS/bots/autonomous/AutonomousCampPlanningPipeline.cs:88

### Lists from GetListForTick, GetPlayers and GetClients are valid only for the current tick
`tick-pooled-lists` (invariant)

GameLoop.GetListForTick<T> returns a scratch list from a thread-static pool, and the pool is reset when that thread first works in a new tick. ClientService.GetPlayers/GetClients return such lists. Do not store one in a field, capture it in a Post, timer or Task closure, or keep it across an `await`; copy it with ToArray first. Only the eleven types in TickListPoolManager are allowed; any other type throws ArgumentException on loop threads. Off the loop, or before it starts, callers silently get a plain new List, so misuse can pass in unit tests. source/server/CLAUDE.md describes this method as the way to get entities for processing, which is wrong: that is ServiceObjectStore.UpdateAndGetAll.

Refs: GS/Managers/GameLoop/GameLoopThreadPool.cs:10-12; GS/Managers/GameLoop/TickListPoolManager.cs:10-24; GS/ECS-Services/ClientService.cs:290; source/server/CLAUDE.md:55

### An ECSGameTimer callback's return value wins over a Start() made inside that callback
`ecs-timer-semantics` (gotcha)

Tick sets Interval to the callback's return value, and a value of 0 or less calls Stop(). A callback that does `timer.Start(5000); return 0;` is therefore stopped: Start's Add is refused because the timer is already registered, and Stop then removes it. Return the next interval instead. NextTick advances by adding the interval rather than from the current time, so a timer that fell behind fires on consecutive ticks until it catches up, and an interval shorter than one tick fires every tick and never catches up. All times are GameLoopTime, not wall clock: when ticks overrun, the clock advances by the real time lost, but by at most `game_loop_max_tick_advance` (default 500 ms) per tick. A cap at or below one tick length gives a fixed-step clock that runs slow.

Refs: GS/ECS-Services/TimerService.cs:110-137; GS/Managers/ServiceObject/ServiceObjectStore.cs:34-36; GS/Managers/GameLoop/GameLoopTickPacer.cs:99-129; GS/serverproperty/ServerProperties.cs:365

### What Stop() does, in order, and what it does not do
`shutdown-order` (architecture)

Stop() closes logins, joins and disposes the game loop, fires ScriptEvent.Unloaded and GameServerEvent.Stopped, removes all handlers, runs WorldMgr.Exit, performs a final world save, drains the whole bot status queue, checkpoints the WAL, closes sockets and calls Environment.Exit(0). Stopped handlers run after the loop is gone, so Post() calls and ECS timers started there never execute; write to the database directly. RegionStop is raised after RemoveAllHandlers, so WeatherManager.OnRegionStop never runs at shutdown. Players are saved where they stand but never go through Player.Quit. The final save runs only if the save timer already exists, which is from just after region managers start. New persistent state needs a synchronous Stopped handler or a line in SaveTimerProc.

Refs: GS/GameServer.cs:1042-1075,1079-1095,469; GS/world/WorldMgr.cs:536-548; GS/Managers/worldmanager/WeatherManager.cs:82

### Three save paths with different loss windows; a crash loses more than one autosave of bot state
`save-paths-and-loss-window` (architecture)

The world save runs every 10 minutes by default on a ThreadPool timer at Lowest priority, concurrent with the live game loop. It saves players, keep doors, guilds, boats, factions, crafting and appeals directly, but for autonomous bots it only queues them. The queue writes 16 bots per second, so with thousands of bots a full sweep takes minutes, and killing the process loses whatever is still queued. All stages share one try block, so an exception in one skips the later ones, bots included; players are safe because SaveIntoDatabase catches its own errors. The `DBAutosave` setting is parsed but nothing reads it: autosave cannot be turned off, only its interval (`DBAutosaveInterval`) changes.

Refs: GS/GameServer.cs:1297-1353; GS/GameServerConfiguration.cs:399; GS/bots/autonomous/AutonomousBotRegistry.cs:156-173; GS/bots/autonomous/AutonomousBotStatusPersistence.cs:21-22; GS/gameobjects/GamePlayer.cs:10850-10929

### Only the launcher instance that started the server can stop it cleanly
`clean-stop-only-via-stdin` (gotcha)

A clean stop is the text `exit` on the server's stdin, or the in-game admin shutdown command. If the launcher was closed and reopened, it no longer owns the process and its Stop button, after a warning, calls Kill(true): no final save and no bot queue drain. When the launcher does own the process it waits without limit and offers FORCE CLOSE after 60 seconds, so the comment in SqliteSafety.Checkpoint that the launcher gives the server 10 seconds is out of date. If stdin closes, the server keeps running and polls once a second. After a kill the WAL keeps the file consistent, but recent state is gone.

Refs: source/server/CoreServer/Actions/ConsoleStart.cs:97-113; source/tools/OfflineDaoc.Launcher/MainForm.cs:3546-3553,159; source/server/CoreDatabase/SqliteSafety.cs:163

### Server console commands run with a stand-in character; new staff commands may need a rule
`console-stand-in-character` (trap)

A command typed in the server window runs as the admin account "Console" with a `ConsolePlayer`: `client.Player` is not null, but it has no DBCharacter, no region and is not in ClientService. Ask `ConsoleCommandClient.IsConsole(client)`, never `client.Player == null`. A handler that saves something at the player's place would write a row for region 0 instead of failing, so list such a staff command in `ConsoleCommandRules.StaffCommandsThatNeedACharacter`. Player commands are refused unless listed there as working.

Refs: GS/gameutils/ConsoleCommandClient.cs; GS/gameutils/ConsoleCommandRules.cs; GS/gameutils/ScriptMgr.cs (ExecuteCommand, RunCommandHandler); source/server/Tests/UnitTests/UT_ServerConsole.cs

### 1.130 is served by inherited older writers plus version checks inside the v168 handlers
`packet-version-model` (architecture)

Outbound: PacketLib1130 has no overrides and neither does 1129. The newest real overrides are in 1128 (crypt key reply), 1127 (login granted, messages, hook point store), 1126, 1125 and 1124, and anything else comes from further down the chain. Inbound: PacketProcessor always loads handlers for the hard-coded version `v168`, so a handler is found only if its namespace ends in `v168`, whatever the client version. Differences are `client.Version >= Version112x` branches inside each handler, and only the first PacketHandler attribute on a class is used. The version comes from the first TCP packet, and an unregistered one such as 1131 is disconnected.

Refs: GS/packets/Server/PacketLib1130.cs:3-9; GS/packets/Server/PacketLib1128.cs:3; GS/packets/Server/PacketProcessor.cs:74; GS/GameClient.cs:284-344; source/server/Tests/UnitTests/UT_ModernClientPacketRegistration.cs:12-38

### Recipe: change or add a packet for the 1.130 client
`recipe-packet-change` (recipe)

To change an outgoing packet, find the highest PacketLib that overrides the method, then override it in PacketLib1130 so older versions keep their format. Other IPacketLib implementations (BotDummyPacketLib, ConsolePacketLib) must still compile if you add an interface method. To handle an incoming packet, add a PacketHandler class in packets/Client/168 with namespace `...Client.v168`, its eClientPackets code and the right eClientStatus; a missing handler logs `UNHANDLED_CLIENT_PACKET` once per code with a hex dump. In an `async` handler read everything from the packet before the first await, because it is pooled and released as soon as the handler returns. Packets over 2048 bytes are discarded. Run UT_ModernClientPacketRegistration and the packet tests, then check in a real client.

Refs: GS/packets/Server/PacketProcessor.cs:187-198; GS/GameClient.cs:388-403; GS/packets/Client/168/WorldInitRequestHandler.cs:184; GS/packets/Client/168/LoginRequestHandler.cs:60-176; source/server/CoreServer/Actions/ConsoleStart.cs:126

### ORM saves need Dirty=true, SelectAll on pre-cached tables returns shared objects, and registration errors are only logged
`orm-dirty-and-cache` (invariant)

SaveObject skips rows whose Dirty is false and still returns true. Many offline_* records use plain auto-properties that never set Dirty, so set `record.Dirty = true` yourself before saving. ItemTemplate, Minotaurrelic and MobXAmbientBehaviour are pre-cached: FindObjectByKey and SelectAllObjects return the live shared instance, so mutating it changes the item for everyone, and an outside database edit is invisible until UpdateInCache or a restart. If a table fails to register, the error is logged and startup goes on; the first query on it later throws `is not registered`. Check the log for `Error While Registering Table` after a schema change.

Refs: source/server/CoreDatabase/ObjectDatabase.cs:193; source/server/CoreDatabase/SqlObjectDatabase.cs:173-177; source/server/CoreDatabase/Tables/DbItemTemplate.cs:7; GS/bots/AccountCompanions/AccountCompanionManager.cs:152; GS/commands/gmcommands/item.cs:1889

### Two write locks: take DatabaseWriteLock outside, and expect writes on the loop to wait
`db-write-locks` (invariant)

SqliteObjectDatabase serializes every insert, update and non-query behind a private WriteSerializationLock, while pooled WAL reads run without it. Bot code adds a second, wider lock, AutonomousBotStatusPersistence.DatabaseWriteLock, to group several writes such as status, inventory and exchange. The order is always DatabaseWriteLock first, then the ORM's lock inside it. A SaveObject call on a game-loop thread can block behind a bot batch, which is why batches are 16 rows. SaveObject commits per table, not per call list; use SaveObjectsAtomically when money and items must commit together, and note that it ignores relations and refuses unpersisted rows. PrepareAutonomousStateSnapshot returns the live PersistentRecord, not a copy, so do not treat it as an isolated snapshot. A Realm Exchange purchase takes two locks before it: TransactionLock, then the AutonomousBotEconomy type lock, then DatabaseWriteLock.

Refs: source/server/CoreDatabase/Handlers/SqliteObjectDatabase.cs:570-595; GS/bots/autonomous/AutonomousBotStatusPersistence.cs:17-21; source/server/CoreDatabase/SqlObjectDatabase.cs:43-54; GS/bots/GameBot.cs:4152-4180

### A save made of several writes needs InterruptGate.Protect around all of them
`interrupt-gate-saves` (rule)

With the server property `game_loop_freeze_interrupt_seconds` on, `TickFreezeMonitor` may interrupt one waiting tick worker. A single database write is protected, and so is everything under `AiProfile.Lock(DatabaseWriteLock, AiSystem.LockDatabaseWrite)`; a plain `lock` on it is not. Any other save made of several writes that can run in a game loop turn needs `using InterruptGate.Protection notInterrupted = InterruptGate.Protect();` around all of them. Quests, guilds, housing and character creation are protected write by write only.

Refs: source/server/CoreBase/Threading/InterruptGate.cs; GS/Managers/TickExecution/TickFreezeMonitor.cs; GS/Managers/GameLoop/AiProfile.cs; source/server/Tests/UnitTests/UT_InterruptGate.cs

### Recipe: add a server property or change its default so existing worlds get it
`server-property-defaults` (recipe)

Put [ServerProperty(category, key, description, default)] on any public static field in any loaded assembly; InitProperties finds it by reflection and writes a row on first start. From then on the stored row wins, so editing the default in code changes nothing in an existing world. To move untouched worlds, add a Change line to LivingServerSettingsUpgrade.Changes and set Version to the highest Since value. It only touches rows whose Value and DefaultValue both equal the old default; rows written by the launcher have an empty DefaultValue and are left alone. The field gets its database value only after script compilation, so static initializers that read it earlier see the C# initial value. If the launcher shows the setting, update its catalog too; a test checks they agree.

Refs: GS/serverproperty/ServerProperties.cs:24-37; GS/serverproperty/LivingServerSettingsUpgrade.cs:29-53; GS/GameServer.cs:352-358; source/server/Tests/UnitTests/UT_TalkingUpdate.cs

### The server does not read offline_population_settings or offline_local_options
`offline-settings-tables-not-read-by-server` (stale doc)

AGENTS.md says offline-specific settings live in `offline_population_settings` and `offline_local_options`. No C# file under GameServer mentions either name; only the launcher and the Setup, progress-import and Python tools use them. The server reads the ServerProperty table, for example `population_enabled` and `startup_ramp_minutes` (`active_target` has no reader), and the launcher writes both places when it changes the population. Editing only `offline_population_settings` therefore has no effect on the server. `offline_local_options` matters only through the launcher: at START SERVER it reads the LeanServerMemory option and sets the .NET garbage collector environment variables for the server process, and its GM switch (MakeMeGM) also writes Account.PrivLevel, which is what the server checks. `active_target` and `hard_active_cap` are themselves described in code as legacy mirror values. Live offline_* tables the server does own are the DataObject ones, such as offline_world_bots and offline_bot_commands. bot-goals.json, which AGENTS.md names in the same line, is read by the server (BotGoalSettings).

Refs: source/tools/OfflineDaoc.Launcher/LeanServerMemory.cs; source/tools/OfflineDaoc.Launcher/GmAccess.cs:14-30; source/tools/OfflineDaoc.Launcher/MainForm.cs:3332; GS/bots/autonomous/AutonomousPopulationController.cs:613-614; GS/bots/autonomous/AutonomousPopulationProperties.cs:11-18; GS/bots/autonomous/BotGoalSettings.cs:74

### A failed startup exits with code 0, or leaves a closed server running
`startup-failure-exit-behaviour` (gotcha)

InitComponent calls Stop() when a step fails, and Stop ends in Environment.Exit(0). A failed start therefore looks like a clean exit, and ConsoleStart's `-crashonfail` check is never reached. Two failures behave differently: UpdateDatabase returning false, and an exception caught by Start's outer try. Both return false without Stop, so without `-crashonfail` the process stays alive with status Closed, waiting on stdin. Judge a start by the log line `GameServer startup completed in`, not by the exit code or by the process being alive. The integrity check is wrapped in InitComponent too, but it always returns true and only logs.

Refs: GS/GameServer.cs:980-995,371-372; source/server/CoreServer/Actions/ConsoleStart.cs:87-97; GS/gameutils/WorldDatabaseSafety.cs:121-155

### source/server/CLAUDE.md and source/server/AGENTS.md describe the upstream bot fork, not this server
`server-claude-md-stale` (stale doc)

Both date from the first import (2026-09-15) and load automatically when an assistant works under source/server, so they mislead. Wrong in them: .NET 9.0 (projects target net10.0), log4net (the code uses DOL.Logging.LoggerManager over NLog), a docker/MariaDB setup (this fork runs SQLite), a BotAI/BotMeleeAI/BotTankAI class family (now BotBrain plus policy classes and bots/autonomous), /bot as the player command (not registered; see /spawn, /companion, /order), a Tests/IntegrationTests folder, and GameServer/GamePlayer.cs (it is gameobjects/GamePlayer.cs). Neither mentions autonomous gamebots or the owner's gameplay rules. Follow the root AGENTS.md. GameServer/scripts is ordinary code compiled into GameServer.dll; the runtime `scripts` directory is a separate, optional set of .cs files compiled at start.

Refs: source/server/CLAUDE.md:7; GS/GameServer.csproj:18; source/server/CoreBase/CoreBase.csproj:38; source/server/AGENTS.md:42; GS/GameServer.cs:694-723

## 6. Combat, classes and content

Combat runs on one ordered ECS tick: Timer, Npc, Attack, Casting, Effect, EffectListComponent.BeginTick, EndTick, Movement and so on (Managers/GameLoop/GameLoop.cs:149-165). Paths in this area are under source/server/GameServer. A cast is a queued request on CastingComponent. SpellHandler.Tick then drives it: CheckBeginCast, CheckDuringCast, CheckEndCast, FinishSpellCast, StartSpell, SelectTargets, ApplyEffectOnTarget. After that it goes either to OnDirectEffect or to OnDurationEffectApply, which calls CreateECSEffect. EffectListComponent decides stacking immediately under a lock and runs the effect's OnStartEffect/OnStopEffect later, in BeginTick, outside the lock. Item procs and charges, style procs, most custom-class abilities and Master Levels end up in the same SpellHandler/ECS effect machinery. Mez/stun-break abilities skip the cast pipeline.

Content is split between data and code. Rows (Spell.Type string, Ability.Implementation class name, ClassXSpecialization, LineXSpell, LootGenerator, DataQuest) come from the world database and are changed only through World Workshop edits plus the release world-update chain. Behaviour comes from C# handlers found by attribute or reflection. The Sovereign classes (Stormforged 64, Pendragon 65, Tuatha 67), Champion Levels and Master Levels use a third pattern: one spell type dispatches on spell ID into static C# tables, so the ID ranges are a contract between the Python edit generators and the code. The Master Level Trials are fully in C# with no DB rows. The classic quests are a JSON file next to the server, layered over DataQuest rows.

The area carries several generations of code. OnEffectStart/OnEffectExpires callbacks, AtlasOF_* realm abilities, per-path Master Level handlers and the relics/ folder all compile and look live, but mostly are not. Before trusting a class, check what the DB row names and which CreateECSEffect the handler returns. Players, companion bots and autonomous bots also take different branches (GamePlayer vs IGamePlayer), so most combat rules exist twice.

### Adding or changing a spell handler: the four things the base class does not do for you
`add-spell-handler-recipe` (recipe)

1) Put gameplay in an ECS effect (override CreateECSEffect) or in OnDirectEffect, not in OnEffectStart. 2) Charge power yourself: SpellHandler checks PowerCost, but its only Mana deduction is for pulses, so each handler does `m_caster.Mana -= PowerCost(target)` in FinishSpellCast. Leave it out and a DB row with Power > 0 is free. 3) Add the enum member to eSpellType, the [SpellHandler(eSpellType.X)] attribute, and, for buffs/debuffs, the mapping in EffectHelper (GetEffectFromSpell and GetPropertiesFromEffect). Without that mapping the effect type is Unknown and StatBuffECSEffect applies no property. 4) Create the Spell and LineXSpell rows through World Workshop edits, because no code creates them.

Refs: GS/spells/SpellHandler.cs:266,843; GS/spells/DirectDamageSpellHandler.cs:16; GS/spells/PropertyChangingSpell.cs:63; GS/gameutils/EffectHelper.cs:38,454; GS/gameutils/ScriptMgr.cs:945

### StatBuffECSEffect ignores a handler's Property1/2 and BonusCategory2/3
`statbuff-uses-only-category1` (gotcha)

PropertyChangingSpell subclasses declare Property1, Property2 and several bonus categories, which look like the source of truth. For effects that run through StatBuffECSEffect, only BonusCategory1 is used, and the properties come from EffectHelper.GetPropertiesFromEffect(EffectType). Changing Property1 in such a handler does not change the bonus. To add or move a stat, change the EffectHelper mapping. If a second bonus category is needed, write a dedicated ECS effect. Check which ECS effect the handler creates before relying on this: SavageBuffECSEffect applies the handler's own Property1/2/3, and one RR5 ability (ModernRr5Abilities) reads Property1 from the debuff handler, so there the field is live.

Refs: GS/ECS-Effects/StatBuffECSEffect.cs:22,45; GS/gameutils/EffectHelper.cs:454; GS/ECS-Effects/SavageBuffECSEffect.cs:30; GS/realmabilities/handlers/ModernRr5Abilities.cs:139

### Effect stacking: list change is immediate, callbacks are deferred, weaker buffs are disabled rather than removed
`effect-stacking-rules` (invariant)

EffectListComponent changes its list at once under _effectsLock, but OnStartEffect/OnStopEffect run later from _pendingEffects in BeginTick, outside the lock. The effect can be in the list before its bonus exists. The same Spell ID normally refreshes, but a concentration effect or a player-immunity effect with the same ID is refused instead. A different ID conflicts if either spell has an EffectGroup and the groups match, otherwise if the SpellType matches. The better one (Value or Damage times effectiveness) stays active. Two conflicting helpful buffs can coexist when they are not both concentration buffs and they come from different casters or a potion line; the weaker one is then disabled and re-enabled when the stronger ends. Take _effectsLock before _concentrationEffectsLock, and never take the list lock while holding an effect's state lock. Graph correction: the fallback comparison in the base is SpellType, not Spell.Duration.

Refs: GS/ECS-Components/EffectListComponent.cs:28,47,607,857-871; GS/spells/SpellHandler.cs:2441

### The database decides which realm ability tree is live: AtlasOF_ keys now point at Modern* classes
`live-vs-dead-realm-abilities` (architecture)

Ability.Implementation in the DB names the C# class, not the key or the folder. modern_realm_abilities.py keeps the AtlasOF_* key names but sets Implementation to DOL.GS.RealmAbilities.Modern*, and it remaps plain keys such as 'Charge' too. Live behaviour is therefore mostly in realmabilities/handlers/Modern*.cs plus SovereignRealmAbilities.cs, while many realmabilities_atlasOF classes survive only as base classes. The class table is still named ClassXRealmAbility_Atlas. Before editing a realm ability, look its key up in that script; editing the AtlasOF active of the same name usually changes nothing. If an Implementation class is missing, the server falls back to a plain Ability with one log line and drops it from the class list.

Refs: source/tools/modern_realm_abilities.py:14,197; GS/realmabilities/handlers/ModernRealmPassives.cs:42; GS/realmabilities/handlers/ModernRecoveryRealmAbilities.cs:122; GS/gameutils/SkillBase.cs:3125

### Spell ID ranges for Sovereign classes, Master Levels and Champion Levels are a contract with the code
`sovereign-id-ranges` (invariant)

Midgard royal spells are 62400-62655 (eight ranks of up to 32; key = (id - 62400) % 32), plus 62700-62734 and 62960 (RR5). The Albion copy is +1600 (64000-64572) and the Hibernia copy +10600 (73000-73572). Master Levels are 63000-63079 (path * 10 + ML - 1) and Champion Levels 63100-63144 (63100 + realm * 15 + CL - 1). Storm remake style IDs are 63500-63560, Storm spells 63600-63727 and regalia effects sit between 63740 and 63763. Tuatha styles start at 63800, Pendragon styles at 63900, Tuatha spells at 65600, Pendragon spells (and the Valor icons) at 65800, and Warlock is 66000-66399. A new range must be added to StormSovereignAbilities.Owns as well as to its table, or the handler will not find it, and also to the hard-coded ID lists in PacketLib1110 (own tooltips and stock effects) and SpellHandler (around line 1372). The index in the *_remake_styles.json files is the offset used by both the C# tables and the Python edit generators, so never reorder those lists.

Refs: GS/gameutils/PendragonRules.cs:8-35; GS/spells/Stormforged/StormSovereignAbilities.cs:14-29; GS/spells/Masterlevel/MasterLevelAbilities.cs:479; GS/packets/Server/PacketLib1110.cs:67-75; GS/spells/SpellHandler.cs:1372

### Changing a Sovereign, Champion Level or Master Level ability
`change-sovereign-ability-recipe` (recipe, medium confidence)

Range, radius, duration, damage and recast live in the Spell row; bonus sizes and special behaviour live in the C# table entry for that spell ID. Edit the entry (spells/Stormforged/* or spells/Masterlevel/MasterLevelAbilities.cs, ChampionAbilities.cs), then change row values through the generators in source/tools/sovereign (*_remake_edits.py) and World Workshop plan/apply. The change reaches players only when the release's world-update step is built. Banelord.cs, Battlemaster.cs and the other old per-path files in spells/Masterlevel are not used by the Master Level lines, but do not delete them: item spells still use some of their spell types, for example EffectivenessBuff in Warlord.cs. Stormlord.cs is live. Run UT_StormRemake, UT_PendragonRemake, UT_TuathaRemake and UT_Stormforged. Owner rule: fix correctness on Sovereign classes, never propose nerfs.

Refs: GS/spells/Masterlevel/MasterLevelAbilities.cs:13-19,477,489; source/tools/modern_world_updates.py:1; AGENTS.md:77

### Class wiring checklist: IDs, enable flags, starting table, items, bots
`add-custom-class-wiring` (recipe)

IDs are Mauler 60-62, retired Sluaghbinder 63 (refused at creation), Stormforged 64, Pendragon 65, Death Knight 66 and Tuatha 67. A class needs the [CharacterClass] attribute, eCharacterClass, GlobalConstants.STARTING_CLASSES_DICT, a trainer, ClassItemRules/ExpansionClassLoot for usable loot, and DB rows for specs and spell lines. The switches named ENABLE_*_TEST default to false but are the real on/off gate for the seven returned classes: each class's EligibleRaces is empty while its switch is off. The Sovereigns have their own switches, enable_stormforged, enable_pendragon and enable_tuatha, also false by default. The same gates are duplicated in AutonomousBotIdentityGenerator.IsClassAvailable, which mob loot uses too. Autonomous bots roll the three Sovereign classes only when bots_use_custom_classes is also on (default false); /spawn helpers skip that extra check because the player picks the class. The CustomClassSlots comment says native slots are 63-65, which is out of date because 66 and 67 are native too.

Refs: GS/Enums/eCharacterClass.cs:99; GS/packets/Client/168/CharacterCreateRequestHandler.cs:461; GS/serverproperty/ServerProperties.cs:73-93; GS/playerclasses/albion/ClassHeretic.cs:46; GS/GlobalConstants.cs:939; GS/gameutils/ClassItemRules.cs:11; GS/bots/autonomous/AutonomousBotIdentityGenerator.cs:103-132; GS/gameutils/CustomClassSlots.cs:8

### Combat rules exist twice: GamePlayer-only branches leave bots out
`bots-miss-gameplayer-only-combat-hooks` (gotcha, medium confidence)

GameBot implements IGamePlayer but is a GameNPC, so `is GamePlayer` checks and GamePlayer overrides skip it. StatCalculator writes class rules once for each type. AttackComponent has separate GamePlayer and IGamePlayer entry points, although both end in the same core damage calculation. Concrete gap: the Sovereign passive health steal runs only from GamePlayer.DealDamage, and there is no bot override or call, so a bot of a Sovereign class does not get it. That affects /spawn helpers and account companions of those classes; autonomous gamebots roll them only when bots_use_custom_classes is on, which is off by default. The Sovereign hooks in GamePlayer.OnAttackedByEnemy (Tempest on block or parry, Valor, Tuatha marks) are also player only. When you change a combat rule, search for both types and decide on purpose whether bots should get it.

Refs: GS/gameobjects/GamePlayer.cs:5349,5357; GS/bots/GameBot.cs:3769; GS/spells/Stormforged/StormSovereignAbilities.cs:50; GS/bots/autonomous/AutonomousBotIdentityGenerator.cs:118-125; GS/propertycalc/StatCalculator.cs:40-51; GS/ECS-Components/AttackComponent.cs:423

### Scripted monsters' casts can be silently refused
`npc-cast-queue-guard` (invariant)

CastingComponent drops an NPC's request if it already has 16 pending, if the same spell and target is already queued, or if the same instant spell was cast on the same target within 1000 ms. It returns false with no message. This was added after a boss script casting from OnAttackEnemy grew the queue until the server used 35 GB, because every target hit by an area spell also reports an attack. GameBots are exempt but hold only one pending request. If a boss 'sometimes does not cast', check this before the script, and do not cast area spells from OnAttackEnemy without your own cooldown.

Refs: GS/ECS-Components/CastingComponent.cs:26,33,40,142

### Startup handlers run before the game loop: radius searches find nothing
`startup-order-and-world-queries` (architecture)

GameServer starts script components (skills loaded, [ScriptLoadedEvent] and similar handlers registered), then calculators, regions, keeps, relics and quests. It then raises ScriptEvent.Loaded and GameServerEvent.Started, and only afterwards opens the port and calls GameLoop.Init. World mobs belong to their region by then but are not yet in the zone subzones, so GetNPCsInRadius-style searches return nothing in these handlers. Use WorldMgr.GetNPCsFromRegion and measure distance yourself, as TrialManager does (DR-025). RelicMgr.Init runs twice: once directly and once from its own [ScriptLoadedEvent].

Refs: GS/GameServer.cs:424,506,555; GS/gameutils/Trials/TrialManager.cs:98; GS/keeps/Managers/RelicMgr.cs:258

### Master Level Trials are C# content; OnHit runs on the attacker's thread
`trials-threading-and-scope` (invariant, medium confidence)

Trials are defined in gameutils/Trials/Content/MlN.cs with no DB rows. At startup TrialManager removes imported monsters by name and clears aggressive ones around each anchor, in memory only. So a monster missing near a trial spot is not a world-data bug. TrialRun changes state only from its own 1-second timer; deaths and clicks are queued to it. A definition's OnHit callback runs on the attacker's thread and must not touch run state. To add content, extend MlN.Trials() and run the trial tests, because TrialCatalog.Validate only logs warnings.

Refs: GS/gameutils/Trials/TrialDefinition.cs:74-78; GS/gameutils/Trials/TrialRun.cs:96; GS/gameutils/Trials/TrialManager.cs:49,94

### Loot: one exclusive generator replaces all others, and loot-rules.json overrides code defaults live
`loot-exclusive-and-hot-rules` (gotcha)

LootMgr collects global, name, guild, region and faction generators. If any has ExclusivePriority > 0, only the highest-priority one is used, so a single DB row can switch off every other drop for a monster. Random item rates come from LootRules, whose in-code defaults are the owner's tuned values (ChanceMultiplier 0.35, NamedChanceMultiplier 2.0, BaseChance 14). runtime/server/loot-rules.json overrides them and is reread while the server runs. A misspelled setting makes the file invalid and the last good rules stay in use. LootRules.Legacy means the old drop rates, not old code.

Refs: GS/gameutils/LootMgr.cs:497,99; GS/gameutils/LootRules.cs:23,73,91

### The relics/ folder is dead; live relic code is under keeps/
`relics-folder-dead` (graph fix)

source/server/GameServer/relics contains 213 lines in namespace DOL.GS.Relics, including an empty RelicMgr class with the same name as the real one. The live manager is keeps/Managers/RelicMgr.cs with keeps/Relics/*. Check the namespace when a symbol search returns two RelicMgr hits. In the live code a realm gets the relic bonus only while it also holds its own original relic of that type.

Refs: GS/relics/RelicMgr.cs:24; GS/keeps/Managers/RelicMgr.cs:258; GS/GameServer.cs:506

### Keep, tower and door IDs are bit-packed and the client relies on it
`keep-tower-id-encoding` (invariant)

A tower's KeepID is the owner keep's ID plus towerNumber * 256: the low byte is the owner keep and the value shifted right by 8 is the tower number. Door IDs are built from the owner keep ID and tower number, and the client sends that form. A tower row loaded as a plain keep got a door ID the client never sends, so its doors did not work (DR-473). Keep new keep/tower rows inside this scheme, and keep plain keep IDs below 256.

Refs: GS/keeps/KeepManager.cs:89,96; GS/keeps/Gameobjects/GameKeepDoor.cs:522

### Raid boss mechanics are gated per encounter, not only by the boss script
`epic-encounter-switches` (architecture)

Many boss scripts ask EpicEncounterMechanics.AllowXFor(Body) before throwing, jailing, shielding or calling adds. The global switches are off unless set, and values can be set per encounter in code or by the server property epic_encounter_switches (Switch@Boss=True). Restored original mechanics have their own epic_* properties, with pure rules in EpicEncounterRestores.cs. If a boss 'does not do' something its script contains, check the switch first. The Prima encounters in scripts/periodencounters start only when a Mob row names their class or brain. Report a raid mechanic as working only after it was seen in the owner's game.

Refs: GS/scripts/namedmobs/EpicEncounterMechanics.cs:12,60; GS/scripts/namedmobs/EpicEncounterRestores.cs:7; GS/serverproperty/ServerProperties.cs:1517; GS/scripts/periodencounters/README.md:8

### Empower: the Necromancer servant's own buff needs world rows
`necro-empower` (rule)

The greater necroservant (template 205) and the abomination (206) cast a strength and a dexterity buff on themselves when summoned and when their owner whispers "empower" (patch 1.87). The spells come from the line "Necro Pet Insta Spells", which is empty until `pending-fixes/necro-servant-empower-2026-12-27.edits.json` is applied; without it nothing happens. The line counts at full value (`SingleStatBuff`). The other whispers (taunt, poison, disease, weapons) stay off. Bots still order a stronger servant buff over it (`AutonomousPetSupport.IsStrongerThanEmpower`).

Refs: GS/gameobjects/Necromancer/NecromancerPet.cs (Empower, ReceiveEmpowerWord); GS/spells/Necromancer/SummonNecromancerPet.cs; Tests/UnitTests/UT_NecromancerEmpower.cs

### A Necromancer order is paid by the shade and closed once: cast, lost or replaced
`necro-order-refund` (rule)

The shade pays when its PetSpell finishes; the servant casts the payload later. NecromancerPetBrain keeps every paid order in `_openOrders`, keyed by the ordered Spell object. SpellHandler.Tick closes it when the spell goes off (OnOrderFired); LoseOrder closes it without a refund, ReplaceOrder (a newer order pushed it out, patch 1.79) gives the power and the reuse timer back; both send one message (none for bots). Only a replaced order is refunded, as in the original game (owner, 2026-12-27). Each servant think closes every order that is in no queue and that NpcCastingComponent.IsHandling no longer knows, so a new way to lose a cast needs no extra code. A new place where an ordered spell can wait must be added to IsHandling, or the order is reported as lost and still cast. Never close an order on a false from CastSpell: with a line of sight question open it can be false for a spell that still goes off. Code that takes orders out of the servant's queues and puts them back must hold `_queueLock`. The order also carries the skills whose reuse timer it started; ReplaceOrder clears those, so the timer must start before the order is given. OnRelease also empties the servant's casting component first: the servant lives until the end of the tick and would otherwise cast an order that was just reported as lost.

Refs: GS/ai/brain/Necromancer/NecromancerPetBrain.cs (region Orders); GS/ECS-Components/NpcCastingComponent.cs (IsHandling); GS/spells/Necromancer/PetSpellHandler.cs; Tests/UnitTests/UT_NecromancerOrderRefund.cs

### Merged spell lines: the client's line index and level are not the server's
`spell-line-slot-caches` (gotcha, medium confidence)

The client addresses a list spell by line index plus level. Sovereign lines show only the highest rank, lines with '(Live)' or '(1.130)' suffixes are merged for display, and a plain line that holds two spells on one level also gets client levels of its own, so the visible slot can differ from the DB row's level. Client-facing code must map back through the merge/spellbook helpers. Their slot tables are static, built on first use and never rebuilt by the server: SkillBase.ReloadSpellLines does not clear them, and SpellLineMerge.Reset is called only by its tests. Reloading spell lines at runtime can therefore leave wrong slots until a restart. Symptom to look for: clicking one spell casts or describes another.

Refs: GS/gameutils/SpellLineMerge.cs:9-16; GS/gameutils/PendragonSpellbook.cs:19; GS/gameutils/StormforgedRules.cs:59; GS/gameutils/SkillBase.cs:338

## 7. Companions and bot combat AI

Every bot is a GameBot, which is a GameNPC that implements IGamePlayer. It is never a GamePlayer. Real players, /spawn helpers, account companions, legacy saved /bot bots, autonomous gamebots, Epic Special Forces and player-event army bots are told apart only by flags and by the Owner. The AI is one large partial class, BotBrain (BotBrain.cs plus about 20 BotBrain.*.cs files). NpcService first runs serial planning phases (brain preparation, RvR, coordinator, camps), then runs all brains in parallel. BotBrain.Think is a long chain of early returns ("gates"). The finite state machine (IDLE, FOLLOW, AGGRO, PASSIVE) is the last gate, so most "why is the bot standing there" answers come before the FSM. Once a bot is fighting, AttackMostWanted picks the target (protection, leader focus, party main assist, direct attacker, pet's target, highest aggro). Tether and epic-encounter tactics can then override it, and only after that do movement, spells and melee run. GameBot.CastSpell and GameBot.StartAttack are the last bot-specific vetoes; the ordinary engine checks still follow.

The player's side is layered. /order and camp rules come first, then CompanionEngagementMode (defensive or aggressive stance), then standing CompanionOrders and the PlayerLedPullCoordinator. /spawn helpers live in memory only. Account companions are the player's other saved characters: they are built through the same temporary-helper path, so they also carry IsTemporaryGroupHelper, and they are written back to their own character row and inventory. The old /bot command is compiled but not registered; BotManager still respawns active bot_profiles rows at login, and live companions use a few of its helpers.

Realm raids are separate and are for autonomous gamebots only. The player's own /raid 40 and /raid 80 companion raids (CompanionRaidCommand.cs, CompanionRaidSiege.cs) use none of this code. AutonomousBotGroupCoordinator calls AutonomousRealmRaid.Pulse, which does its work every 10 s: hub, staging, start, then RealmRaidDungeonRoute (sweep, target choice, muster, attempt, wipe, regroup) or RealmRaidDragonFight. EpicEncounterTactics decides per bot, per turn, how one raider plays the boss. It uses a generated catalog, code-only [DungeonRules], and signals raised by the boss scripts. Start reading at BotBrain.Think, then AttackMostWanted, then the kind flags at the top of GameBot.cs.

### Exact predicates for the seven kinds of 'player'; IsTemporaryGroupHelper and IsAutonomousWorldBot each cover more than their name says
`bot-kind-predicates` (invariant)

A real player is only `is GamePlayer`. A /spawn helper has an Owner and IsTemporaryGroupHelper. An account companion ALSO sets IsTemporaryGroupHelper, so any code that discards, regenerates or suppresses things for 'temporary' bots must test IsAccountCompanion first or it can damage a saved character. A legacy /bot bot has an Owner but neither flag, so IsPlayerCompanion is false for it. An autonomous gamebot has no Owner and has IsAutonomousWorldBot. Epic Special Forces and player-event army bots are built through the same record constructor, so IsAutonomousWorldBot is true for them too, although they are never saved. For 'ordinary gamebot only', copy the OrdinaryBot predicate in BotPartyMainAssist. For 'steered by the world controller', also require !IsPlayerLedGroup, because a gamebot recruited by a player stays autonomous but stops ticking its controller.

Refs: GS/bots/GameBot.cs:33,44,58,80,2942; GS/bots/AccountCompanions/GameBot.AccountCompanion.cs:51; GS/bots/PlayerEvents/PlayerEventArmy.cs:75,108; GS/bots/BotPartyMainAssist.cs:22; GS/bots/BotBrain.cs:1556

### BotBrain.Think is about 40 ordered early returns; the FSM runs last, and /bots why names the gate that won
`think-is-a-gate-chain` (architecture)

Rough order: linkdead and displaced checks, encounter errand and boss blast, stuck watchdog, retreat, rides, PvP and siege jobs, event army, companion resurrection and crowd control, defensive pull hold, return to leader, waiting for pull, leader-target assist, resting, songs, dungeon pull, buff upkeep, pet upkeep, merchant, world goal, then fsm. A new behavior placed in a state's Think is starved by any gate above it, and a new gate placed too early blocks healing. Every early return must call Gate("name"). That name feeds LastGate, the fight record and CompanionWhy, so an unnamed return makes the diagnosis show the wrong reason. To debug an idle companion, use /bots why before reading code.

Refs: GS/bots/BotBrain.cs:1457,1613,1648; GS/bots/BotBrain.DecisionTrace.cs:8,24

### FSM.SetCurrentState always runs Exit and Enter, even for the same state; re-entering AGGRO wipes aggro and target
`setcurrentstate-same-state-wipes-aggro` (gotcha)

There is no same-state guard. BotState_Aggro.Exit stops the attack, sets TargetObject to null and clears the aggro list. Calling SetCurrentState(AGGRO) on a bot already in AGGRO therefore throws away its fight, including a target added on the line before. EnterOwnedPetCombatState and EnterAggroFromIncomingFire guard against this. Attack, OrderPull, TryAssistAutonomousPveCombat and TryResurrectGroupMember do not. In new code, check the current state first, or add aggro after the switch. An unknown state type also silently becomes a null state that never thinks.

Refs: GS/ai/FSM/FSM.cs:29; GS/bots/BotBrain.cs:3546,1837,39,803,4570

### /bot is not a registered command; the graph's 'only player-facing command surface' is dead code
`bot-command-is-dead` (graph fix)

BotCommand has no CmdAttribute, and a unit test asserts that it registers no commands. The graph nodes for BotCommand and the companion system describe it as the live entry point, which is wrong. The live commands are /spawn, /classes and /pull (TemporaryGroupCommands), /bots, /order, /companion, /raid, and /defensive and /aggressive. CreateBot, bot_settings and the Passive stance with its PASSIVE state are reached only from this dead handler, or from old bot_profiles rows still marked active, which BotManager respawns at login. BotManager itself is not all dead: GetClassNameById and the follow distances are still used.

Refs: GS/bots/BotCommand.cs:10; source/server/Tests/UnitTests/UT_PlayerCommandAvailability.cs:22; GS/bots/BotManager.cs:20,200; GS/commands/playercommands/TemporaryGroupCommands.cs:179; GS/commands/playercommands/PlayerBotOrdersCommand.cs:197

### BotBrain implements IControlledBrain, so 'Brain is IControlledBrain' is true for every bot, not only for pets
`botbrain-is-icontrolledbrain` (gotcha)

Engine code that uses this test to mean 'is a pet' misclassifies bots. For a companion, GetPlayerOwner resolves to the human owner. For an autonomous gamebot it is null, and GetNPCOwner is always null. To mean a real pet, test ControlledMobBrain or exclude GameBot explicitly, as IsTankLiving and PetMustNotHit do. When walking pet to owner to human, a Bonedancer or other companion's pet needs more than one hop; CompanionOrders.CompanionOf already does this. A bot's own AI is Brain, while GameBot.ControlledBrain is reserved for its class pet.

Refs: GS/bots/BotBrain.cs:22,113,559; GS/bots/PlayerLedPullCoordinator.cs:171; GS/bots/autonomous/EpicEncounterTactics.cs:563; GS/bots/autonomous/EpicEncounterTactics.DungeonRules.cs:370; GS/bots/CompanionOrders.cs:293

### 'is GamePlayer' and the group helpers silently skip bots; pick the player-like helper that fits
`is-gameplayer-checks-miss-bots` (gotcha)

GamePlayer-only code excludes every bot. Group.GetPlayersInTheGroup returns humans only, while GetMembersInTheGroup includes bots; group.Leader is human-only, while LivingLeader is not. For PvP crowd control use BotPvpCrowdControl.PlayerLike, for item bonuses ModernItemBonusRules.IsPlayerLike, and for mob aggro StandardMobBrain.IsPlayerLikeNaturalAggroTarget. EncounterTargets.IsPlayer in the boss scripts deliberately means GamePlayer only. IGamePlayer's Client and Out on a bot are dummies, so sending packets through them does nothing. CharacterClass.Init is not called for bots because it expects a GamePlayer. When you add a player rule, decide for each of the kinds whether bots should get it.

Refs: GS/bots/GameBot.cs:193,222; GS/bots/BotPvpCrowdControl.cs:25; GS/propertycalc/ModernItemBonusRules.cs:19; GS/ai/brain/StandardMob/StandardMobBrain.cs:846; GS/scripts/namedmobs/EncounterTargets.cs:164

### Brains think in parallel: read Group and target once into locals, and do not set NextThinkTick inside your own Think
`brains-run-in-parallel` (invariant)

NpcService runs serial preparation phases (brain, RvR, coordinator, camp planning) and then all brains through GameLoop.ExecuteForEach. Another brain can disband your group, or kill or clear your target, between two reads. An unhandled exception in Think removes the bot from the world; a comment in the resurrection code records a Cleric lost that way. So copy Group, TargetObject and Owner to locals before using them. After each Think the service overwrites NextThinkTick with now + ThinkInterval, so to change your own cadence set ThinkInterval. Setting NextThinkTick works only on another bot's brain or from outside its Think. Cross-bot planning belongs in one of the serial phases.

Refs: GS/ECS-Services/NpcService.cs:25,108; GS/bots/BotBrain.cs:6767,216,833; GS/bots/BotBrain.IncomingFire.cs:68

### A new attack or cast path must repeat the encounter vetoes; casts and attacks can also be refused silently in GameBot
`attack-and-cast-veto-points` (invariant)

EpicEncounterTactics movement and retargeting is for autonomous gamebots outside player-led groups. Its prohibitions apply to every bot, companions included: ForbidsSpell, ForbidsStyle, MustNotHit, FightsAtRange, and PetMustNotHit for bots' pets. They are checked separately in instant offense, normal offense, StartAttack, archery shots and weapon choice, so a new damage path that skips them can heal a boss (Kvasir's cold, Funus). GameBot.CastSpell is the last gate for all bot casts and returns false without a message for recast blocks, wasted effects, stealth, line of sight, concentration or power. StartAttack refuses while the companion is resting. If a spell choice looks right in BotBrain but nothing happens, look there.

Refs: GS/bots/BotBrain.cs:5200,5229,4391; GS/bots/GameBot.cs:3468,3520,3289; GS/bots/autonomous/EpicEncounterTactics.DungeonRules.cs:459; GS/bots/autonomous/EpicEncounterTactics.cs:1589

### How a player order reaches a companion: four layers, and AddToAggroList can refuse without telling you
`companion-order-layers` (architecture)

A target passes PlayerGroupOrders and PartyCamp (MayFight), then the let-through rules, then the defensive or aggressive stance in CompanionEngagementMode.Allows. The aggro list also filters untargetable, ignored-siege and shielded-lord targets, so AddToAggroList can do nothing. Check the list afterwards if you depend on it. Then AttackMostWanted chooses: protection, leader focus, party main assist, direct attacker, pet's target, highest aggro. /order needs bot.Owner == player and so never commands a recruited gamebot; /pull goes through BotHumanBinding.Commands, which does cover them. CompanionOrders are keyed by leader InternalID and bot name in memory; only account companions persist them, in account_companions.Orders.

Refs: GS/bots/CompanionEngagementMode.cs:42; GS/bots/PlayerGroupOrders.cs:28; GS/bots/BotHumanBinding.cs:28; GS/bots/BotBrain.cs:240,3737; GS/bots/CompanionOrders.cs:54,169; GS/bots/PartyCamp.cs:16

### Removing a companion from its group deletes it; an account companion is saved only on that path or by autosave
`companion-group-removal-deletes` (gotcha)

Group.RemoveMember and DisbandGroup call Delete on temporary helpers, and GameBot.Delete re-enters RemoveMember, so group code cannot take a companion out temporarily. Account companions follow the same path, and FinishAccountCompanion saves them inside Delete. Nothing is saved before MarkCompanionJoined, and an autosave runs every 120 s. Keep Summon's order: construct, restore orders, register as active, place, AddToWorld, join the group, mark joined, follow, train, save. Moving a bot between regions is RemoveFromWorld plus AddToWorld: ObjectID changes and aggro is cleared, and the intentional-move counter is what stops that being treated as a logout.

Refs: GS/gameutils/Group.cs:382,490; GS/bots/GameBot.cs:3694,152,3547; GS/bots/AccountCompanions/AccountCompanionManager.cs:160; GS/bots/AccountCompanions/GameBot.AccountCompanion.cs:604

### An account companion's inventory owner is the character ObjectId, not its InternalID, and saves go into the account's cached character row
`account-companion-save-target` (invariant)

InternalID is 'companion:{characterId}', but inventory rows use the plain character ObjectId as OwnerID. Using InternalID as an inventory owner would orphan the character's items. SaveAccountCompanion writes into the DbCoreCharacter cached on the owner's Account.Characters, so the character list is not stale, and it runs under the shared DatabaseWriteLock. Realm points and master or champion levels are only ever raised, never lowered. If you add a progress field, add it to ApplyCompanionStateTo and to the constructor that loads it. Account companions must never have worn gear replaced automatically; the equipment code checks for this.

Refs: GS/bots/AccountCompanions/AccountCompanionManager.cs:22; GS/bots/AccountCompanions/GameBot.AccountCompanion.cs:98,617,664,744; GS/bots/BotInventory.cs:84

### Recipe: add or change a raid tactic
`add-epic-encounter-rule` (recipe)

First choose the layer. A generic rule (required adds, spread, hazards, leash) goes in docs/encounters/hand-notes.json under aiTactics; then run `python source/tools/epic_encounter_catalog.py`, and never edit EpicEncounterTactics.Catalog.cs. A mechanic announced by the boss script goes through EncounterSignals.Raise and Signals.cs. Anything else is a DungeonRule returned from a static parameterless method marked [DungeonRules] in that dungeon's partial file; reflection finds it, so there is no list to update. Precedence in Decide is break-off, then signals and close-range rules, then dungeon rules, then hazards and the catalog. The first dungeon rule that returns any advice, even action None, suppresses the catalog. The Python --check runs in CI and also fails when a boss script changed since its hand check, so editing a script under namedmobs may require re-verifying that entry. Test with the UT_EpicEncounterTactics, UT_EpicDungeonRules and UT_EpicWave* fixtures.

Refs: GS/bots/autonomous/EpicEncounterTactics.Catalog.cs:2; source/tools/epic_encounter_catalog.py:16,2389; .github/workflows/build-and-test.yml:36; GS/bots/autonomous/EpicEncounterTactics.DungeonRules.cs:151,25; GS/bots/autonomous/EpicEncounterTactics.cs:752

### Raids and tactics find bosses by exact C# class name as a string; a rename or subclass breaks them without a compile error
`encounter-lookup-by-class-name` (gotcha)

The tactic catalog, leashes, required adds, attack rules and raid definitions all compare GetType().Name to strings. Renaming a boss script class compiles, but its tactic is lost, and a raid definition whose BossType no longer matches never finds its boss. Subclasses are not matched by the catalog; only DungeonRule targets also look at base classes. Some raid definitions use a trigger class rather than the visible boss: Caer Sidi's BossType is ApocInitializator while its final type is Apocalypse. After a rename, search the old name in hand-notes.json, AutonomousRealmRaid, Signals.cs and the dungeon rule files.

Refs: GS/bots/autonomous/EpicEncounterTactics.cs:185,195; GS/bots/autonomous/EpicEncounterTactics.DungeonRules.cs:189; GS/bots/autonomous/AutonomousRealmRaid.cs:518,489,38

### Raid lifecycle in one place: 10 s pulse, one lock, then the route's muster and attempt loop
`realm-raid-lifecycle` (architecture)

The group coordinator calls AutonomousRealmRaid.Pulse, which does work at most every 10 s under one static Sync lock: hub, departure, staging, Started, then the dungeon route or the dragon fight, wipes, and End. A party is dropped as soon as one member is ineligible, changes group or leaves the registry. A bot's claim is a duty lease, raid_reserved before its party forms and raid_party after; IsReserved is true only for the first stage. In a dungeon, MusterForFinal holds the raid at a point outside aggro range until enough are present, treats an unplanned pull as Commit, Disengage or Hold, and calls the attempt over when the boss leaves combat. A started raid has no time limit; it ends by completion, defeat, a blocked route or the stall rule. Trace a run by its REALM_RAID_* and REALM_EXPEDITION_* log lines.

Refs: GS/bots/autonomous/AutonomousBotGroupCoordinator.cs:234; GS/bots/autonomous/AutonomousRealmRaid.cs:503,541,641,272; GS/bots/autonomous/RealmRaidDungeonRoute.cs:1116,1196

### To move a bot out of melee, also stop its follow, its cast and its pet; StopAttack alone walks it back
`stopattack-does-not-stop-follow` (gotcha)

A melee follow survives StopAttack and pulls the bot back to its target. This is recorded in the code as the cause of raiders dying next to Xanxicar after a 30 s warning. The working pattern in ThinkBlast and TryHandle is: stop a harmful cast, StopAttack, StopFollowing, clear or replace the target, Disengage the pet, then PathTo. If the bot must stay away for more than one turn, also call HoldStandOff, because the world controller asks StandOffHold before moving a raider and will otherwise walk it back.

Refs: GS/bots/autonomous/EpicEncounterTactics.cs:1455,1617,1321,1333

### Recipe: add or change a class build, and what silently breaks saved gamebot plans
`add-or-change-bot-class-spec` (recipe)

Update together: the class spec file, BotSpec.GetSpec, GetSpecializationChoices, eSpecType (append only), BotManager.GetClassNameById (its default is 'Fighter'), BotPartyRoles, and the class lists behind /spawn. Bonedancer and Savage bypass GetSpec in the constructors, so change them there. ChoosePersistentSpecialization hashes the bot id modulo the number of choices, so adding or reordering choices re-rolls bots without a saved plan. BotLifetimeBuild stores BotSpec's public fields as JSON, so renaming a field or renumbering an enum invalidates saved plans. After any runtime change of level or spec, run RefreshSpecDependantSkills, SetBotSpells, SortStyles and SortSpells in that order; the refresh only adds skills, so the caches must be rebuilt.

Refs: GS/bots/specs/BotSpec.cs:28,91,169; GS/bots/BotLifetimeBuild.cs:10; GS/bots/GameBot.cs:2983,4893; GS/bots/BotManager.cs:71; GS/bots/BotPartyRoles.cs:9

### Which bots get generated gear: companions and Special Forces do, autonomous gamebots must earn it
`equipment-by-bot-kind` (architecture)

GameBot.EquipBot generates a full kit for /spawn helpers, Epic Special Forces and player-event army bots. Ordinary autonomous gamebots never go through it, and account companions keep their character's own items. A gamebot made at level 1 gets starter weapons, starts without armour and earns the rest from real loot, which is an owner rule. A gamebot the launcher makes above level 1 arrives trained and gets plain merchant armour, weapon and shield for its empty slots once (AutonomousStarterGear, marked in SerializedAbilities), also by the owner's decision. Do not call EquipBot to fix a badly geared gamebot. EquipBot temporarily changes the bot's Level inside try/finally so the generators see the gear level, so code called from it may see the wrong level. The endgame kit applies only at exactly level 50. A BotInventory built without an owner id is never saved. Adding an item to an occupied slot fails, and equipping a companion weapon throws if the item cannot be added. A level 50 made in the launcher already wears a full kit from offline_level50_loadouts, and starter gear is skipped for a bot that wears any armour, so in practice this merchant gear is for the launcher's level 25 bots.

Refs: GS/bots/GameBot.cs:4825,3049-3066; GS/bots/autonomous/AutonomousStarterGear.cs:10-22; GS/bots/TemporaryCompanionBalance.cs:8; GS/bots/BotEquipment.cs:196; GS/bots/BotInventory.cs:24

### CheckHeals runs once per turn, reserves its patient, and returns false after a successful instant heal
`healing-turn-rules` (gotcha)

The AlreadyCheckedHeals flag is reset at the start of Think and again in the IDLE and AGGRO states' Think, so a second call between resets is skipped. Order: resurrections; triage of the group, its pets and raid-shared patients; special patients (raiders an encounter displaced or marked); a cure mezz for the player who leads the party; emergency heals (someone under 40%); cures for mezz, disease and poison; then ordinary heals, with a raid-wide cure mezz placed before them. So a cure waits while anyone is under 40%, apart from the leader's mezz. A chosen patient is reserved through BotGroupSupport.ReserveHeal; if the cast fails you must call CancelHeal, or other healers skip that patient while the reservation lasts. A successful instant heal still returns false so the bot can act further, so do not read false as 'nobody needed healing'. BotPartyRole.Support means only Cleric, Druid and Healer; Shaman, Bard, Warden and Friar count as Damage, and IsHealingClass is a different, wider set.

Refs: GS/bots/BotBrain.cs:6248,1496,6445-6525,6645-6687; GS/bots/BotPartyRoles.cs:9

## 8. Autonomous gamebots

Autonomous gamebots are database characters (table offline_world_bots) that run as GameBot NPCs with a BotBrain. AutonomousPopulationController logs them in from a timer thread, at most 16 per one-second poll, and posts each spawn to the game loop. Each server tick NpcService first runs a serial phase on the game loop: registry snapshot, RvR planning view, the group coordinator's population-wide pulse, and camp-catalog projection. Only then does it think all brains in parallel. BotBrain.Think runs a long chain of named gates (stuck watchdog, stable ride, raid and siege jobs, rest, buffs, merchant). If none claims the turn, AutonomousWorldBotController.Tick runs; false from Tick means ordinary FSM combat AI runs instead.

Ownership is split. AutonomousObjectiveAssignments decides what kind of objective a bot has (SoloPve, GroupPve, RvR, Battleground), for how long, and issues the assignment ID that tells the controller to drop its old route. AutonomousBotGroupCoordinator owns in-memory party sessions and the shared camp. AutonomousRvrEventLayer owns in-memory sieges, relic campaigns and carriers, but not the bots' tenure. BotDutyLeases records who has the strongest claim on a bot. The controller turns all of that into travel, pulling and services. AutonomousStuckWatchdog sits outside it and rescues bots by observing outcomes. AutonomousBotStatusPersistence and separate 5-second flushers (guilds, Living Server) write back under one shared database write lock; events, sessions and leases are never persisted.

Much of the behaviour depends on strings: camp ID prefixes, the rvr- group ID, and Activity text read by the watchdog. It also depends on embedded data tied to exact world rows, above all the Darkness Falls certificate. Start with NpcService, then the coordinator's PrepareCoordinatorTick, the BotBrain gates, the controller Tick, and ObjectiveAssignments.

### Almost any Darkness Falls world edit silently shuts DF for every gamebot
`df-certificate-closes-on-world-edits` (gotcha)

Bots use Darkness Falls (region 249) only while an all-or-nothing certificate holds. It requires exactly 2460 audited combat rows (85 raid-event rows with exact name, class, level and position, plus 2375 ordinary rows), matching realm exits in the ZonePoint table, and a zone249.nav whose SHA-256 equals the one in darkness_falls_navigation_proofs.json. If any check fails, the only signal is one warning, DF_CERTIFICATE_CLOSED with the reason, and gamebots get no DF goals or routes. This already happened when DR-485 added Lilith; it went unnoticed from 2026-11-20 to 2026-12-04. When adding DF spawns, give them their own PackageID, add that package to AddedEventPackages (comparison is case-sensitive) and extend UT_DarknessFallsAddedSpawns. Moving an audited mob, editing a DF exit or rebuilding the zone 249 mesh needs a new audit and proof file. After any such change, search the server log for DF_CERTIFICATE_CLOSED.

Refs: GS/bots/autonomous/AutonomousDarknessFallsGoalScope.cs:66,84; GS/bots/autonomous/AutonomousDarknessFallsNavigation.cs:306,331; source/server/Tests/UnitTests/UT_DarknessFallsAddedSpawns.cs:10

### The group coordinator's tick drives far more than groups, and one exception starves everything after it
`coordinator-is-the-hidden-pulse` (architecture)

PrepareCoordinatorTick is the pulse for realm event notices, the Living Server, realm raids, Epic Special Forces, player event armies, RvR defense, warband support and objective reconciliation; only then does it form parties. The calls run in a fixed order inside one try block. An exception that escapes any of them skips all later steps and pauses the whole pass for 5 seconds, so a fault that repeats early in the list can stop raids, defense and party formation together. AutonomousLivingServer.Pulse catches its own errors; new pulses should do the same. If groups or raids stop server-wide, look for a coordinator exception in the log before debugging the group logic.

Refs: GS/bots/autonomous/AutonomousBotGroupCoordinator.cs:213,285; GS/bots/autonomous/AutonomousLivingServer.cs:213

### Controller behaviour is decided by statement order, behind a second ladder in BotBrain
`controller-tick-is-a-precedence-ladder` (architecture)

AutonomousWorldBotController.Tick is one ordered ladder: recovery and releases, group pulse, assignment change, stable travel, relic and siege jobs, combat, dungeon entry, RvR force, regroup, objective branch, between-task services, quests, camp selection, travel, and finally camp work. The first branch to return true consumes the turn; false lets the ordinary FSM run. BotBrain.Think (starts at line 1457) has its own chain of named gates before that (released-unstick, linkdead, beggar, encounter displacement/errand/blast, then the stuck watchdog and the rest), and it calls the controller only for autonomous world bots that are not in a player-led group: first TryEngageFrontierThreat, much later Tick. If new behaviour never fires, first find which earlier gate or branch returned. If it interrupts something it should not, it is placed too high.

Refs: GS/bots/BotBrain.cs:1457,1515,1556,1798; GS/bots/autonomous/AutonomousWorldBotController.cs:354

### IssuePath returning true means the turn is handled, and any route step can clear the camp
`issuepath-true-is-not-arrival` (gotcha)

IssuePath returns true when the bot is walking, has arrived, is still waiting on a path search, or is recovering. It returns false when the goal was rejected or abandoned. Callers that treat true as arrival act in the wrong place. A route step can also call AbandonCamp, which sets _camp to null in the middle of a Tick; the code records a run with 73 null-reference errors from this. Re-check _camp after every travel or path call before using it. Crossing a zone inside a region also needs a validated seam step. After three seam reversals the bot gives up that route (capital transit or pocket escape, else its camp is abandoned) and reports the crossing; a crossing is quarantined only when three different bots have reported it.

Refs: GS/bots/autonomous/AutonomousWorldBotController.cs:5556,5772,5848,958,135

### Bot status text is read back as state by the stuck watchdog
`activity-text-is-control-flow` (invariant)

The watchdog recognises legitimate waiting by comparing the bot's Activity string with literals such as "Formed up at rendezvous", "Holding group formation", "Staging outside dungeon" and the prefix "Mustering at ". It detects a stalled party from "Traveling in group formation" and the prefix "Traveling to ". Rewording a status message can therefore make the watchdog rescue bots that are waiting correctly, or stop it seeing a stalled party, with no compile error. Search AutonomousStuckWatchdog.cs before changing any status text. A new waiting state must be added to those checks or must report progress.

Refs: GS/bots/autonomous/AutonomousStuckWatchdog.cs:465,497; GS/bots/autonomous/AutonomousObjectiveAssignments.cs:737

### The watchdog has separate movement and outcome clocks, and fighting alone does not count as movement progress
`watchdog-measures-outcomes` (invariant)

There is a 15-minute movement clock, a 45-minute goal-outcome clock, and a 5-minute party travel stall that ends the party without teleporting it. Combat alone never refreshes the movement clock (it does refresh the goal clock); gained experience, realm points or coin refresh both. Changing the goal text is not progress either; only a new assignment ID is. RvR roamers are exempt from the 45-minute clock. Of the duty leases only the player-held kinds exempt a bot by themselves; raiders, RvR event participants, group holds and town idle are protected by their own activity checks. Any long activity that yields no experience, coin or movement must call MarkProgress with a kind that refreshes the right clock: SiegeParticipation and Recovery refresh both, DefensivePostHold only the movement clock, Combat only the goal clock, and Objective neither. Otherwise its bots will be rescued out of it.

Refs: GS/bots/autonomous/AutonomousStuckWatchdog.cs:39,183,199,255,402,422; GS/bots/autonomous/BotDutyLease.cs:183

### Camp, objective and force ID prefixes are parsed far from where they are created
`id-prefixes-are-an-api` (invariant)

Camp IDs carry their source in a prefix: audited-live:, classic165-restored:, battleground-live:, atlantis-live:, capnbry-source-empty:, starter-live:, df-live: and dungeon-live:. Camp dedupe ranks camps by prefix. RvR target IDs use rvr-keep-<KeepID>, and the relic campaign code parses the keep number out of that text. A solo RvR force uses rvr-<bot DatabaseID> as its group ID, and other code reads a group ID starting with rvr- as solo. Never give a real party session an ID starting with rvr-. When adding or renaming a prefix, search the whole bots folder and update the dedupe ranking.

Refs: GS/bots/autonomous/AutonomousWorldBotController.cs:4459; GS/bots/autonomous/AutonomousDungeonGoalCatalog.cs:245; GS/bots/autonomous/AutonomousCampDedupe.cs:25; GS/bots/autonomous/AutonomousRvrEventLayer.cs:161,251,1578

### bot-goals.json is parsed strictly, and the level 20-49 RvR share is not applied as written
`goal-settings-strict-and-scaled` (gotcha)

Each row must sum to 100, levels 1-19 must have 0 RvR, level 50 must have 0 Battlegrounds, and unknown fields are rejected. The policy is read once, early in GameServer.Start, and an invalid file throws there, so a hand edit can stop the server from starting. For levels 20-49 the RvR share is scaled by level: none below 40, 50% of the setting at 40, 95% at 49, and the full share at 50. Whether the file exists at all also switches ObjectiveAssignments between two behaviour modes. BotGoalSettings.cs is linked into the launcher, so a format change must be built and shipped in both programs.

Refs: GS/bots/autonomous/BotGoalSettings.cs:87,105; GS/bots/autonomous/AutonomousBotGoalPolicy.cs:14,29; GS/GameServer.cs:322; GS/bots/autonomous/AutonomousObjectiveAssignments.cs:171

### Most autonomous population safety properties are not enforced by any code
`population-properties-mostly-dead` (graph fix)

The graph presents ALLOW_CHARACTER_DELETION, ACTIVE_ONLY and WORLD_ACTOR_ONLY as safety gates. A search found no C# reader for them, nor for ACTIVE_TARGET, HARD_ACTIVE_CAP and INITIAL_COHORT_SIZE; their descriptions still read like working gates (only hard_active_cap, active_target and ai_budget_ms say they are legacy or not enforced). AI_BUDGET_MS is mentioned only in comments. The launcher's Delete command removes a bot whatever allow_character_deletion says. population_enabled and startup_ramp_minutes do work, but only because the population controller reads their ServerProperty rows itself on each roster refresh, not through the static fields. ai_profile in the same file is live. Do not rely on these properties to protect characters, and do not try to cap the population with them.

Refs: GS/bots/autonomous/AutonomousPopulationProperties.cs:1; GS/bots/autonomous/AutonomousPopulationController.cs:421,545; GS/bots/autonomous/AutonomousAiBudget.cs:22

### The camp catalog is a background-built generation, and monsters with capitals in their name never become ordinary camps
`camp-catalog-generations` (architecture)

Live spawns are captured on the game loop, grouped by a background worker without live NPC references, projected 128 cells per tick, and published as one whole generation; the next capture comes about 40 seconds later. An exception during projection discards the whole new generation, keeps the old one and retries after 5 seconds, so one bad cell can leave bots on stale camps indefinitely. The capture skips every monster whose name is not entirely lowercase, on the convention that capitals mean a named monster, and skips regions outside Classic, Shrouded Isles and allowed Atlantis. Starter camps in a zone that has a stable master also need a walkable corridor from one, and a failure there is remembered until restart (or until that zone's navmesh revision changes). When new spawns get no bots, check the name's case, region expansion, peace flags and level before looking at camp scoring.

Refs: GS/bots/autonomous/AutonomousCampPlanningPipeline.cs:83,90,133,142,219

### What must change together before bots will use a new region or dungeon
`adding-a-region-or-spawn-recipe` (recipe)

First, place navmesh/zoneNNN.nav; a missing mesh is reported only at Debug level. Second, add the region to the hard-coded realm lists in ProtectedRealm, because an unlisted region counts as neutral, and check IsBotRegion for its expansion. Third, for dungeons, extend AutonomousDungeonPolicy and generate dungeon_navigation_points.json with the Explicit test UT_DungeonProofGenerator, which takes its paths and region from OFFLINE_DAOC_* environment variables. The proofs are tied to exact database spawns, so moved spawns fail closed and need regenerating. Fourth, rebuild the server, because the data files are embedded resources, and restart it, because zone points are cached once per process. Darkness Falls has its own, stricter procedure.

Refs: GS/world/Pathfinding/LocalPathfindingMgr.cs:279; GS/bots/autonomous/AutonomousWorldBotController.cs:6824,6676,6993; source/server/Tests/UnitTests/UT_DungeonProofGenerator.cs:13; GS/GameServer.csproj:70

### RvR sieges live only in memory, and each force holds one sticky reservation under per-side caps
`rvr-event-layer-commitment` (architecture)

AutonomousRvrEventLayer keeps events, relic campaigns and cooldowns in static dictionaries under one lock, so a restart forgets every siege. ChooseOrJoin runs in this order: cleanup, existing commitment, roaming reserve, relic carrier, joining an event, then opening a new one. A committed force stays through deaths and regrouping, and accepting another plan removes it from every other event. Automatic openings need a level 50 force of at least 4 that can supply a siege, allow one attack per realm, and depend on a once-a-minute roll per realm. ForceStart (player or test) ignores those scheduling limits but still respects a running event or cooldown on the target. A relic keep with more than 2 sentinels left is redirected to a feeder keep first; that is a campaign step, not a wrong target.

Refs: GS/bots/autonomous/AutonomousRvrEventLayer.cs:113,172,452,478,494,721

### A free duty lease does not prove a bot is idle
`duty-lease-gaps` (invariant)

Priorities are PlayerGroup 100, BotLedGroupWithPlayer 90, RealmRaid 40, RvrEvent and BattlegroundWave 30, and BotGroupSession 10. The enum's order is not the priority. Leases are in memory, expire lazily when read, and two different kinds of equal priority cannot take a bot from each other. Solo RvR forces that joined through the planner hold no lease, and siege jobs, relic carriers, stable rides and Special Forces use their own flags. Recruiting code must check those as well as the lease. IsPlayerLedGroup is also not the same as held by a player, because a bot-led party hosting a player is not player-led.

Refs: GS/bots/autonomous/BotDutyLease.cs:106; GS/bots/autonomous/BotDutyLeases.cs:66,165; docs/DUTY-LEASE.md:1; GS/bots/autonomous/BotLedGroups.cs:22

### Changing a bot's assignment ID is what makes the controller drop its route and camp
`assignment-id-is-the-reset-signal` (invariant)

The persistent record's ObjectiveKind and AssignmentId are the source of truth. The controller wipes route and camp state when the ID changes, and also when the bot joins or leaves an autonomous party; changing the objective in place leaves the bot walking its old route. There is an exception: an ungrouped bot keeps its camp when it gets its first PvE assignment, or when one ordinary PvE assignment follows another before it has arrived, as long as CurrentCampId still names that camp. Callers that want a fresh destination must therefore also clear CurrentCampId. ID text carries meaning: between-pve-services- plus the letters T, C, I and D marks pending training, crafting, inventory and downtime work, and realm-raid assignments (forced or automatic) contain -raid-. The allocator must not take its lock from inside the coordinator's lock. Comments describing a seven-minute allocator are out of date; it rebalances every 60 seconds with tenures of 45 to 120 minutes.

Refs: GS/bots/autonomous/AutonomousObjectiveAssignments.cs:9,676; GS/bots/autonomous/AutonomousWorldBotController.cs:402,452

### How to add a bot field that really gets saved
`persistence-needs-queue` (recipe)

Add the property (with [DataElement]) to OfflineWorldBotRecord. If the live value is kept on GameBot, copy it in GameBot.PrepareAutonomousStateSnapshot; if code writes PersistentRecord directly, no copy is needed. Then call AutonomousBotStatusPersistence.Queue when it changes; MarkAutonomousStateDirty alone does not save. Saves go out in small batches of about 16 records a second under one shared DatabaseWriteLock, and remaining work is flushed at shutdown. New tables should use the same lock, as the guild and Living Server writers do, and should write copies rather than live rows. Epic Special Forces bots are never saved. Killing the process skips the final flush, so recent changes can be lost.

Refs: GS/bots/GameBot.cs:4152,4122

### AutonomousBotGuilds and AutonomousBotRealmGuilds are different systems with different tables
`two-bot-guild-systems` (gotcha)

AutonomousBotRealmGuilds manages guilds run by gamebots and stores offline_bot_guilds and offline_bot_guild_members. AutonomousBotGuilds is the base game's code for gamebots in your guild and stores offline_world_bot_guild. The first was renamed from AutonomousBotGuilds in the 0.37 merge, so older notes using that name may mean the other class. Both are live, and RealmGuilds skips bots that already have a membership in AutonomousBotGuilds. Any question about which guild a bot is in must consider both stores.

Refs: GS/bots/autonomous/AutonomousBotRealmGuilds.cs:16,42,318; GS/bots/autonomous/AutonomousBotGuilds.cs:408

### Shopping decisions are cached per bot and only exist during the between-task inventory window
`economy-cached-service-decision` (invariant)

GetNeededService returns nothing unless ObjectiveAssignments says the bot is in its between-task inventory phase; that is how the owner's rule of selling only at natural breaks is enforced. Otherwise it returns a cached answer until the bot's revision changes or a refresh of 5 to 6.5 minutes passes. Code that changes a bot's inventory, equipment or coin must call MarkInventoryChanged or MarkEconomyChanged, or the bot acts on an old decision for minutes. The order is fixed: list one valuable item, sell trash, clear a full backpack, buy an exchange upgrade, shop for missing gear, then spend seals. Items are real Inventory rows owned by offlinebot:<id>.

Refs: GS/bots/autonomous/AutonomousBotEconomy.cs:43,380,387,404,21

### Editing bot chat: change the .lines files, rebuild corpus.json, then rebuild the server
`chat-corpus-build-chain` (recipe)

The data/chat/*.lines files are source only and are not embedded. tools/bot-voices/build_corpus.py compiles them into corpus.json, which is embedded in GameServer.dll with voices.json, places.json and chat-budget.json. Never edit corpus.json by hand. CI runs the builder's --verify mode (corpus.json must be what the sources build) and check_runtime_names.py; run --check yourself while editing. A new line kind must also be added to KINDS in the builder. chat-budget.json can be overridden by a file of that name in the server folder, but it is read once, and a malformed copy falls back to the built-in values with no log line. If a local budget appears to do nothing, validate its JSON and restart.

Refs: GS/GameServer.csproj:70; tools/bot-voices/build_corpus.py:1; .github/workflows/build-and-test.yml:67; GS/bots/autonomous/AutonomousBotVoiceCorpus.cs:209; GS/bots/autonomous/AutonomousChatBudget.cs:52

### The AutonomousLivingServer class comment says every part is off by default; it is not
`stale-server-docs` (stale doc)

Memory, grats, beggars, deeds, storylines, tale raids and rumours now default to true. Trust ServerProperties.cs over the class comment.

Refs: GS/bots/autonomous/AutonomousLivingServer.cs:19; GS/serverproperty/ServerProperties.cs:2863

### There are two diverged Detour wrapper sources, and the solution builds neither
`native-detour-two-copies` (gotcha, medium confidence)

source/server/Pathing/Detour and source/development-tools/OpenDAoC-Core/Pathing/Detour have different DetourInterface files. The server loads lib/Detour through P/Invoke, but the native library is not in Git and Dawn of Light.sln does not build it; it needs a separate CMake build. The navmesh builder uses the development-tools copy. The copies are not interchangeable: only the server copy exports MoveAlongSurfaceGrounded, which the server imports (Pathing/Detour.Managed/DetourGroundedMove.cs) and the bots use for ground steps (AutonomousNavigationSurface), so a Detour.dll built from the development-tools copy, or from OpenDAoC-Core's, lacks an entry point the server calls. Build the server's lib/Detour from source/server/Pathing/Detour. The Detour README says meshes go in a pathing folder; the server looks in navmesh first and uses pathing only as a fallback.

### Bots think less often far from humans; choose the right log before judging behaviour
`cadence-and-observability` (recipe)

Base think intervals run from 250 ms in combat to 2500 ms when planning. In combat only distance from a human matters (250, 350 or 500 ms). Other modes are multiplied by up to 2.6 when no human is in the zone, and travel, planning and resting are stretched further by population pressure between 300 and 1500 bots (planning is capped at 12 seconds), so an unwatched bot reacting slowly is by design. MaximumDecisionsThisTick is called only by tests and limits nothing. Detailed per-bot log lines are off unless a file named bot-diagnostics.on exists in the server root; it is polled every 5 seconds, so no restart is needed. Run telemetry is separate and on by default, writing logs/run-telemetry/run-YYYYMMDD.jsonl for source/tools/run_telemetry_report.py and keeping 7 days. For CPU questions use the ai_profile setting described in docs/PERFORMANCE.md.

Refs: GS/bots/autonomous/AutonomousAiBudget.cs:22; GS/bots/autonomous/AutonomousFidelityPolicy.cs:18; GS/bots/autonomous/BotDiagnostics.cs:15; GS/bots/RunTelemetry.cs:18,45

## 9. Tools, launcher, client and release

CURRENT PRODUCT PATH. One chain matters: the modern test install (artifacts/modern-client-test, not in Git) is both the owner's game and the raw material of every release. Code reaches it as built DLLs. World fixes reach it through World Workshop (source/tools/world_editor/cli.py plan, then apply). source/tools/build_modern_test_package.py copies its server folder, cleans a copy of its database, and diffs that clean world against the previous release's clean world. The diff becomes one step in source/tools/release-baselines/modern/world-updates. The script then swaps in the repo's Release DLLs, launcher and World Workshop, rebuilds client-patch.json from a pristine 1.130 client, and writes RELEASE.txt and PACKAGE MANIFEST.sha256. On the player's PC the launcher (OfflineDaoc.Launcher) creates data/opendaoc.sqlite3.db from data/world-clean.sqlite3.db, applies pending steps (offline_patch_log), copies and patches the player's own client, starts CoreServer.exe and launches game.dll through connect-local1130.exe. Its updater replaces files from the GitHub release zip but never the played database.

LEGACY BUT LOAD-BEARING. The 0.3x tools (*_035/_036/_037.py, OfflineDaoc.Patcher, package-files*, Get-OfflineDAoC.ps1, GET-*.cmd, the Godot client) make nothing for Divided Realms, but the modern chain imports build_release_037 and make_patch, the launcher compiles Patcher/WorldUpdate.cs, and World Workshop and the test client use source/new-client code. Living Server tooling (tools/installer, tools/release, release.yml, publish-release.yml) is a third product line that shares this repo and does not publish DR-dev builds.

LAUNCHER TO SERVER. The launcher uses no control API (the server still has the old, default-off Atlas web API). The launcher owns the server through a child process (stdin "exit" to stop), a port probe, direct SQLite writes (including the offline_bot_commands queue for live bot delete and teleport) and small request/result files in runtime/server. The only HTTP it uses is the loopback combat feed on login port + 30. Start reading at build_modern_test_package.py build(), then modern_world_updates.py, Patcher/WorldUpdate.cs, the launcher's WorldUpdates.cs, MainForm.StartServer/LaunchClient and ModernClientSetup.cs.

### "Legacy, reference only" tools are load-bearing for the current release and launcher
`legacy-tools-are-live-dependencies` (stale doc)

AGENTS.md calls *_037.py, make_patch.py and OfflineDaoc.Patcher legacy tools kept for reference. The modern package builder imports build_release_037 for copy filters, clean_world and verify_clean. modern_world_updates imports make_patch for the diff, the apply and the check. The launcher compiles Patcher/WorldUpdate.cs and ProgressImport/ImportEngine.cs into itself. source/new-client is also needed: World Workshop imports its pipeline (daoc_mpk) and OfflineDaoc.TestClient compiles its DaocClient.cs. Do not delete or freely refactor these. A change to clean_world, include() or world_update() changes the next DR release.

Refs: AGENTS.md; source/tools/build_modern_test_package.py:48; source/tools/modern_world_updates.py:37; source/tools/OfflineDaoc.Launcher/OfflineDaoc.Launcher.csproj:32,34; source/tools/world_editor/editor.py:48; source/tools/OfflineDaoc.TestClient/OfflineDaoc.TestClient.csproj:15

### Exact order of a Divided Realms release, and what blocks it
`dr-release-chain-order` (recipe)

Before running: commit; build the server solution and the launcher in Release with PathMap and SourceLink off (docstring); run world_editor/build_package.py; stop the 10330 server. Then run build_modern_test_package.py with --install, --pristine, --classic, --repo, --out and --label, plus --zip. The label's first word is the version. The output folder must be named DividedRealms-<version>-<name>, or the launcher will not offer the update (the script only prints a warning). In order it checks inputs, rebuilds the client patch and compares it with the install's GameSha256, copies the runtime, cleans the world, refuses items on private models, adds the world step, installs DLLs, bundles .NET, runs check_package, saves the new baseline and writes the manifest. Afterwards commit the new world-<version>.json and world-updates.json with the release. The zip needs a SHA-256 on GitHub (asset digest or a .zip.sha256 file), or the updater refuses it.

Refs: source/tools/build_modern_test_package.py:29,278,302,335,386; source/tools/OfflineDaoc.Launcher/Updates/ReleaseInfo.cs:36; source/tools/OfflineDaoc.Launcher/Updates/ReleaseFeed.cs:49

### How a world fix travels from an edits file to a player
`world-fix-travel` (architecture)

An edits file in pending-fixes is planned into a patch, then applied to the modern test install's played database. Nothing reads pending-fixes at release time. The release copies that database, cleans it and diffs it against the previous release's clean world, so a fix ships only if it is present in the install's database at build time. The launcher applies the resulting step on the player's PC in its constructor and again before START SERVER, after a backup in runtime/backups/world-update-*. A committed edits or patch file is therefore no proof that a fix shipped. Check the step JSON for the row instead.

Refs: source/tools/world_editor/cli.py:192; source/tools/world_editor/editor.py:1026; source/tools/build_modern_test_package.py:312,335; source/tools/OfflineDaoc.Launcher/MainForm.cs:182,3446

### The owner's own server rules in the test install become everybody's defaults
`server-properties-ship` (gotcha)

clean_world resets only a few ServerProperty rows: xp_rate, bot_xp_rate, automatic accounts and the Sluaghbinder switch. It also turns GM off and resets the population target and ramp, but only in offline_population_settings, a table the server never reads. Every other ServerProperty row, population_enabled and active_target included, ships with whatever value the test install holds, and the diff pushes it to existing players whose value is still the released one. The committed steps show this happening: 0.38-dev5 carries population_enabled true to false and active_target 3000 to 0, and DR-dev-0.1o carries mana_regen_amount_modifier 1 to 2 and keep_doors_base_health 200 to 50. Whether each of those was intended was not checked. Before a build, compare ServerProperty with the previous baseline and revert test-only values. After a build, read the ServerProperty entries in the new step file.

Refs: source/tools/build_release_037.py:153,157; source/tools/make_patch.py:89; source/tools/release-baselines/modern/world-updates/world-DR-dev-0.1o.json:1; source/tools/release-baselines/modern/world-updates/world-0.38-dev5.json:1

### A shipped world update is all-or-nothing per row, and silent when it misses
`world-step-matching-rules` (invariant)

Tables with a primary key get field updates: the row changes only if every field in Set still has its old released value. If a fix changes Region and Level together and the game has rewritten Level, the whole row is skipped, including the Region. That is how DR-483 left Old Frontier keeps behind. Skipped rows are only counted in the note stored in offline_patch_log, and the step is then marked done and never retried. The cure is a SQL repair in repairs.json that matches only broken rows; every later step carries all repairs. When a change touches a field the server or player rewrites (keep Level or Realm, monster Level, Size or Model), plan a repair and run modern_world_updates.py check with its played-world check.

Refs: source/tools/OfflineDaoc.Patcher/WorldUpdate.cs:82,109,126; source/tools/modern_world_updates.py:16,201

### Release labels are permanent keys: never rebuild a published one
`never-reuse-a-version-label` (invariant)

offline_patch_log stores the version label, and a world that has it skips that step for good. Rebuilding the same label replaces the last step in the chain, which is fine before publishing. After publishing, players who already ran it never get the difference, and later diffs start from a baseline they do not match. Labels must also parse as DR-dev-<numbers>[one letter] for the updater, so after DR-dev-0.1z the next one is DR-dev-0.2, not 0.1aa. add_step writes the chain in the repo before check_package runs, so a failed build leaves modified chain files in the worktree. Rebuild the same label or restore those files.

Refs: source/tools/OfflineDaoc.Launcher/WorldUpdates.cs:46; source/tools/modern_world_updates.py:76; source/tools/build_modern_test_package.py:335; source/tools/OfflineDaoc.Launcher/Updates/ReleaseVersion.cs

### What a fresh clone cannot do
`fresh-clone-limits` (gotcha)

It can build the server (after copying serverconfig.example.xml to serverconfig.xml), the launcher and the Python tests. It has no artifacts/modern-client-test, so cli.py, START WORLD EDITOR.cmd and any deploy have nothing to open. It cannot build a release: that needs the install, a pristine 1.130 client, a classic client, connect-local1130.exe with its pinned hash, and the previous clean world in ../release-baselines/modern (outside Git, one level above the repo). Modules archery.py, class_lines.py, dot_timing.py, spell_drift.py and audit_corrections.py import *_data.py files that are kept local on purpose. Some pending-fixes generators import a private 'drkit' package or a 'detour_probe' module that are not in the repo. stage_modern_client_test.py needs a sibling Classic/runtime. Treat committed generators as records, not runnable scripts.

Refs: source/tools/modern_world_updates.py:41,86; source/tools/build_modern_test_package.py:54; source/tools/world_editor/cli.py:57; source/tools/stage_modern_client_test.py:9; AGENTS.md

### World Workshop patches and undos are tied to the exact client zones folder
`workshop-patches-bound-to-client-world` (gotcha)

Every patch stores clientWorld, a digest over the client's zones, newtowns and frontiers files, and apply refuses any other value. Undo replays the saved patch through the same check. So after the client's world files change (a client patch that touches zone archives, or a world overlay), older undo ids stop working with 'Patch uses a different client world'. The committed patches carry four different digests, so most cannot be applied to a current install. To replay an old fix, run plan again on its edits file. To reverse one after a client change, write a new edits file, or copy values from world-before.db in the backup folder. Undo first, then change the client.

Refs: source/tools/world_editor/editor.py:317,1006,1070; source/tools/modern_world_overlay.py; source/tools/make_client_patch.py:80

### Planning rules that surprise: file name decides new keys, and plan.json guards apply
`workshop-plan-semantics` (gotcha)

New row keys are derived from the edits file name and the edit's position, so planning the same file twice gives the same patch. Renaming or reordering a file after it was applied produces new keys, and applying it again duplicates rows instead of reporting a conflict. Every edit sees existing rows as they were before the file; later edits also see rows added earlier in it and no longer see rows deleted earlier, but not changes to existing rows. A patch holds at most 20,000 row edits, and larger plans split into .partN files to apply in order. apply checks the sibling .plan.json when there is one, so a hand-edited or stale patch is refused. The editor lists only tables in DATA_TABLES that have a usable single-column key; save tables are never editable.

Refs: source/tools/world_editor/edits.py:44,331,57; source/tools/world_editor/cli.py:285; source/tools/world_editor/editor.py:71

### World edits the release silently drops or refuses
`edits-that-do-not-ship` (gotcha)

Some rows editable in World Workshop never reach players. Zones.Experience, Realmpoints, Bountypoints and Coin are live columns and are left out of every update. Keep Realm, Level and claim, and door Health and State, are reset from release-world-defaults.json. Adding or removing a Keep or Door row makes verify_clean fail until that JSON lists the same set. mount_67 is removed from merchants because its art is not in the client patch. An ItemTemplate model above the stock objects.csv range stops the build unless make_client_patch.py adds the row, or it is listed in LATER_LIVE_OBJECTS or PRIVATE_MODELS. Darkness Falls raid mob positions must also match the raid manifest, and zone249.nav must be the certified mesh.

Refs: source/tools/make_patch.py:40; source/tools/build_release_037.py:144,218,235; source/tools/build_modern_test_package.py:80,256

### How the launcher controls and talks to the server
`launcher-server-contract` (architecture)

The launcher uses no control API. It starts CoreServer.exe as a child, and a clean stop is the word exit on its stdin. A server started by anything else can only be force-killed. Readiness is a probe of the TCP port from modern-client.json (10330, or 10300 without a profile), and ownership is the exact CoreServer.exe path. Live bot data uses bot-world.request and bot-world.json in runtime/server; realm events use realm-events.request.json and realm-events.result.json. Bot commands (delete, teleport to a bot) are rows the launcher inserts in the SQLite table offline_bot_commands while the server is running. Most settings are direct SQLite writes made while the server is stopped; loot rules and bot goals are JSON files in runtime/server. Side ports are offsets from the login port: +10 Passport Desk, +20 Bot Watch, +30 combat numbers (the overlay's loopback HTTP feed). The old Atlas web API (API/ApiHost.cs) still exists: GameServer starts it only when the server property atlas_api is on, which is off by default. The launcher does not use it, and it includes a password-protected shutdown route, so do not switch it on casually.

Refs: source/tools/OfflineDaoc.Launcher/MainForm.cs:3463,3568,3809,2339,3161; source/tools/OfflineDaoc.Launcher/RealmEventsPanel.cs:252; GS/gameutils/CombatNumbers.cs:30; GS/GameServer.cs:591; GS/serverproperty/ServerProperties.cs:3124; GS/API/ApiHost.cs:206

### What must agree before the 1.130 client starts
`client-launch-guards` (invariant)

modern-client.json is the switch: without it the launcher falls back to the classic client on 10300. With it, the config must have IP 127.0.0.1 or 0.0.0.0, the profile's port, DBType SQLITE and this install's own database, or the launcher constructor throws and the program does not open. Each launch re-hashes game.dll and the connector against the profile. So a changed class-slot patch needs three things together: the patched game.dll in client-modern/app, GameSha256 in the install's modern-client.json, and a rebuilt client-patch.json. Add the old output hash to KNOWN_NATIVE_CLIENTS too. The release build stops if the hash differs from the install's. Credentials come from runtime/account.txt, which is generated once; the server creates the account on first login.

Refs: source/tools/OfflineDaoc.Launcher/ModernClientProfile.cs:19,66; source/tools/OfflineDaoc.Launcher/MainForm.cs:176; source/tools/classslots/patch_class_slots.py:45; source/tools/build_modern_test_package.py:302; source/tools/OfflineDaoc.Launcher/PortableCredentials.cs:21

### DEVELOPMENT.md's release section, release.yml and publish-release.yml are for another product
`living-server-release-tooling-not-for-dr` (stale doc)

The 'Releasing Living Server' steps, tools/installer, tools/release and both release workflows handle v<version>-beta tags and OfflineDAoC-LivingServer packages, not DR-dev builds. release.yml runs on every published release, so a DR-dev release starts it and its plan step stops with 'not a Living Server release tag'. That red run is harmless. No doc describes the DR-dev publishing steps in one place; the closest is the docstring of build_modern_test_package.py. AGENTS.md also says CI skips main, but the workflow runs on every push, main included. build-and-test.yml also packages 'LivingServer-1.2-beta', so a green 'server' job is not a tested DR package.

Refs: docs/DEVELOPMENT.md:150; .github/workflows/release.yml:13; tools/release/publish_setup.py:36; tools/release/check_versions.py:1; .github/workflows/build-and-test.yml:6

### Launcher class tables that must follow the server
`adding-or-changing-a-class-in-the-launcher` (recipe)

BotCharacterGenerator.ModernChoices is a hand copy of AutonomousBotIdentityGenerator.ModernChoices, with the same race lists and class switches. When you change a class, edit both, plus CustomClassSwitches if it is a player-only royal class. MainForm.ClassInfo is a third table and knows only the classic classes, so a companion in bot_profiles with class 33, 34, 39, 58-62 or 64-67 is listed as realm Unknown and 'Class N'. A new class also needs a client slot: IDs 68-73 are Reserved slots already in the patched client, two per realm. Client names differ from server names: 64 is Storm Sovereign in the client and Stormforged on the server.

Refs: source/tools/OfflineDaoc.Launcher/BotCharacterGenerator.cs:78; GS/bots/autonomous/AutonomousBotIdentityGenerator.cs:76; source/tools/OfflineDaoc.Launcher/MainForm.cs:3904,2502; source/tools/classslots/patch_class_slots.py:12

### Server files compiled into the launcher must stay free of server types
`launcher-shares-server-source` (invariant)

The launcher links server source files directly: BotGoalSettings, RealmEventRecordStore, BotAiDelayReport, LevelRangeXpRates.Parsing, UpnpNat, EraBotNames and its words, LoreChannelData and LoreHerald, and it embeds the lore JSON. Using any GameServer type in one of them breaks the launcher build, not the server build. A behaviour change in one needs both programs shipped together, or the launcher and server disagree. Build and test OfflineDaoc.Launcher.Tests after touching any of them. A server-only deploy (GameServer.dll to three folders) is not enough for such a change.

Refs: source/tools/OfflineDaoc.Launcher/OfflineDaoc.Launcher.csproj:16,20,38

### Tools with similar names: which one is current
`similar-tools-which-one` (gotcha)

Client patch: make_client_patch.py with classslots/patch_class_slots.py is current. bundle_modern_client.py applies the older stormforged/patch_modern_client.py, so do not use it to refresh the test client. Launcher: OfflineDaoc.Launcher is current; ModernClientLauncher is an early harness that just starts runtime/OfflineDAoC.exe when it exists. OfflineDaoc.Setup is not a player installer: by default it builds the original Classic and Shrouded Isles 1.65 world database from SQL files (schema, world import, rules, account and credentials), and with --apply-classic165-spawns it only migrates the spawns of an existing database after a backup. It is not part of the Divided Realms chain. The Living Server installer is tools/installer. Test clients: OfflineDaoc.TestClient drives a running server as MCP tools or JSON scenarios, while Playtester runs scripted regression scenarios against a world from make_test_world.py. TestClient announces 1.127, so it relocates characters whose start rows need 1130. The deploy_*.ps1 scripts in source/server/tools hold another PC's paths.

Refs: source/tools/bundle_modern_client.py; source/tools/make_client_patch.py:60; source/tools/OfflineDaoc.ModernClientLauncher/Program.cs; source/tools/OfflineDaoc.Setup/Program.cs:24; source/tools/OfflineDaoc.TestClient/README.md; source/tools/OfflineDaoc.TestClient/TestConfig.cs:198

## 10. Tests, CI, docs and history

The server test project (source/server/Tests, 813 .cs files, about 10,000 [Test]/[TestCase] attributes, NUnit 4.5) has no bootstrap. There is no SetUpFixture, no assembly-level attribute, no database, no server start and no client. Each fixture builds its own small world. It installs an uninitialized GameServer subclass with GameServer.LoadTestDouble, whose DataBaseImpl is a DispatchProxy returning empty lists. It makes bots and players with RuntimeHelpers.GetUninitializedObject, pokes private fields by name, and restores the statics in TearDown. Tests run one after another in one process, so the typical failure is order dependence (a type initializer or logger created by an earlier fixture), not a race. Navmesh and world-database probes live in the same project, marked [Explicit] and driven by environment variables. Python tests are separate: source/tools/test_*.py, source/tools/tests, tools/release/tests, tools/claude-version/tests, tools/perf/tests, plus some folders CI never runs.

CI (.github/workflows/build-and-test.yml) was inherited from a merged fork called Living Server, together with most release tooling, KNOWN-ISSUES, RELEASE-TRAIN and CHANGELOG-LIVING-SERVER. The actual product is Divided Realms, released as DR-dev-0.1 to DR-dev-0.1p. So three version schemes coexist: DR-dev tags (the real one, stamped in RELEASE.txt and the world-update chain), ForkBuildInfo.BuildName "1.2-beta" (Living Server) and MainForm.DisplayVersion "0.37" (Offline DAoC).

For the current state trust, in this order: code, git log, world-updates.json, then docs. Most docs are dated records from October and November 2026, while code work continued to 2026-12-12. This clone has only main, no tags, none of the owner's local excludes and no installed game under artifacts/ or runtime/.

### Touching GameObject without a server double poisons the whole test process
`gameobject-static-ctor-needs-db` (invariant)

GameObject's static constructor calls FillDataQuestCache, which reads GameServer.Database, and that property dereferences the static m_instance with no null check. If the first test to touch any GameObject, GameNPC, GameBot or GamePlayer has no server double, the type initializer throws, and .NET then rethrows TypeInitializationException for that type for the rest of the process. The reverse also happens: a fixture without a double passes in a full run because an earlier fixture initialized the type, then fails alone. Any new test that creates a game object should inherit DutyLeaseFixture or RvrBotFixture, or open an EpicTestServerScope, before the first object. Run the new fixture alone with --filter as well as in the full suite.

Refs: GS/gameobjects/GameObject.cs:736,1151; GS/GameServer.cs:217,253; source/server/Tests/UnitTests/EpicTestServerScope.cs:9

### Loggers created before LoggerManager is initialized throw on unguarded Log calls
`logger-null-queue-in-isolated-tests` (gotcha)

LoggerManager.Create returns new NullLogger(null) until the manager is initialized, and static Log fields keep that instance for ever. Guarded calls (if Log.IsInfoEnabled) are harmless, but an unguarded Log.Info or Log.Warn enqueues through the null queue and throws NullReferenceException. This makes a test pass or fail depending on which fixture first loaded the class. The house fix is [OneTimeSetUp] LoggerManager.InitializeWithExplicitLibrary(null, LogLibrary.None), used in 22 test files. That does not repair a Log field created earlier in the run, so UT_TrialStarterPopulation also swaps the private _queueProcessor by reflection. Several of the 2026-12-12 commits are exactly this repair.

Refs: source/server/CoreBase/Logging/Logger/LoggerManager.cs:93; source/server/CoreBase/Logging/Logger/Logger.cs:196; source/server/Tests/UnitTests/UT_TrialStarterPopulation.cs:21,50; source/server/Tests/UnitTests/QuestHarness/QuestHarness.cs:746

### Recipe: write a server unit test that survives both isolated and full runs
`new-server-test-recipe` (recipe)

1) Mark the fixture [NonParallelizable] and inherit DutyLeaseFixture, or use EpicTestServerScope, so an empty database is in place. The shared EmptyReads proxy returns empty lists or null for Select*/Find* and throws on anything else, so code that saves needs its own double. 2) If the code reaches spells or SkillBase names, also open a PetTestLanguageScope. 3) If it logs without a guard, initialize LoggerManager with LogLibrary.None in OneTimeSetUp. 4) Set time by reflection on GameLoop.GameLoopTime (private setter) and restore it. 5) Save and restore every ServerProperties value and static collection you touch; for RvR events call RvrEventTestState.Clear, which also switches StagedAssault and SiegeScheduling off. 6) For SQLite files use TemporarySqlite, which clears pools and retries deletes. 7) Run the fixture alone, then the full suite.

Refs: source/server/Tests/UnitTests/DutyLeaseTestKit.cs:17; source/server/Tests/UnitTests/UT_UnobservedConcentration.cs:49; source/server/Tests/UnitTests/PetTestLanguageScope.cs:10; source/server/Tests/UnitTests/RvrEventTestState.cs:10; source/server/Tests/UnitTests/TemporarySqlite.cs:16; GS/Managers/GameLoop/GameLoop.cs:24

### Some tests assert literal lines of production source and break on harmless refactors
`source-text-tests` (gotcha)

Several fixtures read .cs files from the checkout and check exact text, including argument names and even line breaks. Known targets are RealmRaidDungeonRoute.cs, GameBot.cs, AutonomousWorldBotDarknessFallsRoutes.cs, NpcMovementComponent.cs, EncounterDisplacementRecovery.cs, EpicEncounterTactics.Signals.cs, Legion.cs, OFGreenKnight.cs, QanrisDuros.cs, Durval.cs, LegendaryAfanc.cs and the launcher's MainForm.cs. BotBrain.cs is scanned for Gate("...") names, and each must have a sentence in CompanionWhy. Renaming a local, reformatting a call or extracting a method there fails a test with no behaviour change. Before editing one of these files, grep Tests for its file name. When a check fails, confirm the guarded call is still wired in, then update the string. Most scans skip silently when the source is not found above the test output folder, so a different output path hides them; UT_SeaFloorChase uses a fixed relative path and errors instead.

Refs: source/server/Tests/UnitTests/UT_DarknessFallsRaid.cs:122,347; source/server/Tests/UnitTests/UT_EpicWave3.cs:570; source/server/Tests/UnitTests/UT_EpicLegion12.cs:261; source/server/Tests/UnitTests/UT_SeaFloorChase.cs:59; source/server/Tests/UnitTests/UT_CompanionWhy.cs:25; source/server/Tests/UnitTests/UT_StarterGearForTrainedArrivals.cs:78

### Three version numbers coexist and only the DR-dev tag identifies a release
`three-version-schemes` (architecture)

The real release id is DR-dev-0.1 plus a letter; the newest here is 0.1p (2026-12-13). It lives in the world-update chain and in the package's RELEASE.txt, which the launcher's updater reads. ForkBuildInfo.BuildName is '1.2-beta' (Living Server's line), so the server's FORK_BUILD log line never names the DR release; use its commit field instead. MainForm.DisplayVersion is '0.37' and a launcher test pins that value, although AGENTS.md calls it the in-game version label. ReleaseVersion accepts one letter a to z, compares numbers first and returns null for anything else, so a tag such as 'DR-dev-0.1p-hotfix' is invisible to the updater. After 0.1z the numbers must move. So the modern window title reads 'Divided Realms 0.37' in every DR-dev build: ask players for RELEASE.txt or the text under Options > Update and repair.

Refs: source/tools/release-baselines/modern/world-updates/world-updates.json:155; GS/gameutils/ForkBuildInfo.cs:18,67; source/tools/OfflineDaoc.Launcher/MainForm.cs:11; source/tools/OfflineDaoc.Launcher.Tests/LauncherPresentationTests.cs:85; source/tools/OfflineDaoc.Launcher/Updates/ReleaseVersion.cs:14; source/tools/build_modern_test_package.py:189

### AGENTS.md statements that do not match the code or this clone
`agents-md-stale-statements` (stale doc)

AGENTS.md says CI runs on pushes to any branch except main; the workflow triggers on every push, main included, and on pull requests. It says .git/info/exclude keeps the daoc.gg class data out of Git, but this clone's exclude file holds only Git's default comments, so a copied archery_data.py or similar would show as untracked and could be committed by accident. It names feature/bot-ai-trips as the integration branch and says old tags are kept, but this clone has only main and no tags. Four files matching *_data.py are tracked on purpose (expansion_test, mauler_test, warlock_test, live_spell_art), so do not treat every *_data.py as private. Add the exclude patterns before copying the local-only data here.

Refs: AGENTS.md:55,53,13; .github/workflows/build-and-test.yml:5; source/tools/test_archery.py:10

### docs/DEVELOPMENT.md describes the 0.36/0.37 and Living Server releases, not Divided Realms
`development-md-is-legacy` (stale doc)

AGENTS.md tells every session to read DEVELOPMENT.md second, but it never mentions DR-dev builds, build_modern_test_package.py, World Workshop or the modern test install. Its package sections cover the 0.36/0.37 builders, its release section covers Living Server's vX-beta flow, its port is 10300, and its test count is from 0.37. It also says the server property ENABLE_SLUAGHBINDER is on by default; no such identifier or key exists in GameServer any more. Only the build and test commands and the three-folder DLL deploy step are still useful. For releases use build_modern_test_package.py's docstring and AGENTS.md. docs/LLM-QUICKSTART.md has the same problem: it points to the 0.36 downloads and suggests changing world data by script, against the World Workshop rule.

Refs: docs/DEVELOPMENT.md:48,66,91; docs/LLM-QUICKSTART.md:12; AGENTS.md:3

### Which docs are current, which are dated records, and which belong to Living Server
`doc-authority-map` (stale doc)

Living Server documents: KNOWN-ISSUES (headed Beta 1.1.3, yet linked from the DR README as the bug list), RELEASE-TRAIN (its plan of record), RELEASE-PLAN and LIVING-SERVER-BACKLOG (both marked as dated records), PLAYED-CHECK-1.2, RELEASE-NOTES-1.x and UPSTREAM-RELEASES. RELEASE-TRAIN keeps superseded plans inline, so search for 'superseded' before quoting it. LOG-ERROR-BACKLOG was last edited 2026-10-27 and its 'fixed in code, not yet deployed' lines were never closed; the BotBrain double-read and /tc fixes are in the code. NAVMESH_HOTSPOTS reports another fork's measurements, as it says itself. CHANGELOG.md stops at DR-dev-0.1e, so for 0.1f to 0.1p use git log and the world-DR-dev-*.json files. DUTY-LEASE (priorities) and PERFORMANCE (ai_budget_ms read by nothing) matched the code where checked.

Refs: docs/KNOWN-ISSUES.md:1; README.md:114; docs/RELEASE-TRAIN.md:9; docs/RELEASE-PLAN.md:3; docs/LOG-ERROR-BACKLOG.md:23; CHANGELOG.md:6; GS/bots/autonomous/AutonomousPopulationProperties.cs:35

### Python tests: one folder skips politely without the world, the other errors
`python-tests-skip-or-error` (gotcha)

In a clean clone, 'unittest discover -s . -p test_*.py' from source/tools passed (160 tests, 42 skipped), because those files raise SkipTest when the local-only *_data.py or the modern test world is missing. The files in source/tools/tests (expansion trainers, modern realm abilities, tireless, valkyrie completion) open artifacts/modern-client-test/runtime/data/opendaoc.sqlite3.db with no guard, so they error rather than skip. A green source/tools run therefore proves little about class data: read the skip count. When adding a world-reading test, copy the setUpClass guard from test_class_lines.py. Running the source/tools suite also creates artifacts/world-editor-tests in the checkout, which Git ignores. conftest.py is a leftover: it guards test_portable_import.py, which is not in the repo.

Refs: source/tools/test_class_lines.py:12; source/tools/tests/test_modern_tireless.py:10; source/tools/tests/test_expansion_trainers.py:15; source/tools/world_editor/test_editor.py:35; source/tools/conftest.py:6

### Running the installed-file probes: variable names, working directory, silent skips
`installed-probes-env` (recipe)

Navmesh and world probes are [Explicit], so select one with a name filter. OFFLINE_DAOC_NAV_ROOT is the folder holding navmesh/ and lib/Detour.dll; the fixtures change the process's current directory to it and restore it afterwards. The database variable has two spellings: OFFLINE_DAOC_DB_PATH in the older route and catalog tests, OFFLINE_DAOC_DB in the newer probe tools. Set both to a copy of the world. A few probes ignore both and open ../data/opendaoc.sqlite3.db beside the nav root (UT_KeepDoorNavmeshProbe). Tools that write results need OFFLINE_DAOC_PROOF_OUT, and many need extra variables of their own, listed in the fixture's comment. The output tools mostly use Assume.That, so a missing variable gives an inconclusive result rather than a failure; other probes assert the variable and fail. Read the output file before claiming a route was proved. OFFLINE_DAOC_TEST_DETOUR loads another native Detour through a resolver that can be set only once per process.

Refs: source/server/Tests/UnitTests/UT_PathProbe.cs:14; source/server/Tests/UnitTests/UT_AnimistInstalledCatalog.cs:16; source/server/Tests/UnitTests/UT_DungeonProofGenerator.cs:33; source/server/Tests/UnitTests/UT_KeepDoorNavmeshProbe.cs:30

### Editing a boss script means regenerating the encounter catalog and re-checking it by hand
`boss-script-catalog-coupling` (invariant)

epic_encounter_catalog.py parses the namedmobs scripts and writes three files: docs/encounters/epic-encounters.json, EPIC-ENCOUNTERS.md and the C# file EpicEncounterTactics.Catalog.cs. Each rule stores a line number and each script a hash, so even a comment added above a rule makes the catalog stale. The C# output feeds live raid behaviour, not just docs, and hand notes marked verified go stale when the script hash changes. After a boss change: run the generator, read the C# diff, re-check the affected encounters, then use its stamping option for the ones you really read. Do not stamp in bulk to silence CI. Server lore tests also read epic-encounters.json, so an id change can fail UT_LoreBible. The hash normalises line endings, so Windows and Linux agree.

Refs: source/tools/epic_encounter_catalog.py:104,2334,2397; source/server/Tests/UnitTests/UT_LoreBible.cs:66; .github/workflows/build-and-test.yml:30

### No useful .gitattributes, mixed line endings, and hashes over raw file bytes
`line-endings-and-hashed-files` (invariant)

The only .gitattributes is source/server/.gitattributes, and it covers *.sh alone. Under source/server the index holds 2,845 CRLF files, 2,361 LF files and 98 mixed ones, and neighbours differ: BotBrain.cs and GameBot.cs are LF, AutonomousBotGroupCoordinator.cs is CRLF. Tools that rewrite line endings produce whole-file diffs and false merge conflicts, which RELEASE-PLAN.md records from the 0.36 merge. Check 'git ls-files --eol <file>' before scripted edits. World-update steps are verified by SHA-256 over raw bytes. They survive a Windows checkout with core.autocrlf=true only because each step file is a single line with no newline. Never pretty-print or hand-edit a world-*.json step.

Refs: source/tools/modern_world_updates.py:53,182; source/tools/release-baselines/modern/world-updates/world-DR-dev-0.1p.json:1; docs/RELEASE-PLAN.md:18; source/server/Tests/UnitTests/UT_DarknessFallsRaid.cs:346

### Where the churn is, and what the repeated fixes teach
`git-hotspots` (architecture)

By non-merge commits the most changed code files are BotBrain.cs (157), AutonomousWorldBotController.cs and GameBot.cs (122 each), ServerProperties.cs (89), AutonomousRealmRaid.cs (72), AutonomousBotChatCoordinator.cs (71), GamePlayer.cs (69), AutonomousBotGroupCoordinator.cs (64), MainForm.cs (62) and RealmRaidDungeonRoute.cs (59). Since 2026-11-15 BotBrain.cs (32) and GameBot.cs (22) still lead. Raids are the most repeated topic: RealmRaidDungeonRoute.cs was fixed almost daily from 2026-11-07 to 11-15 (what counts as a wipe, when to pull, where to regroup, what to clear), and a raid-code freeze was then declared in PLAYED-CHECK-1.2. Before changing muster, wipe or regroup rules, run git log on that file, because earlier commits explain why each threshold exists.

Refs: GS/bots/BotBrain.cs:197; GS/bots/autonomous/RealmRaidDungeonRoute.cs:1; docs/PLAYED-CHECK-1.2.md:1

### Fixes are ported from several forks; two correct fixes together have caused bugs
`porting-from-forks-double-fix` (gotcha, medium confidence)

History mixes rambodolphin13, shadowofze, chris4aker (Living Server), zomboden, stefanrows and HearthDAoC ports, often citing foreign commit hashes in the subject. Commit 81eff5a0 reverts a True165 chant hand-over because an earlier HearthDAoC port already handled it; together they removed the wrong buff amount and broke 9 UT_StackedBuffBonus tests. Commit e794329b dropped a duplicate fix for the same reason. Before porting, search the code and git log for the symptom, not only the foreign hash, and run the area's tests with and without the port. Commit 8b07239e also shows feature leakage: gear shopping arrived with an armor fix and had to be removed because it belongs to another mode.

Refs: GS/ECS-Components/EffectListComponent.cs:1; GS/bots/autonomous/BotDutyLease.cs:1; docs/NAVMESH_HOTSPOTS.md:3

### What a green CI run does not cover
`ci-coverage-gaps` (gotcha, medium confidence)

The full launcher test job is continue-on-error, so launcher failures do not turn the run red; only the Living Server tab, Herald page and Updates tests are enforced in the server job. No workflow runs OfflineDaoc.Passport.Tests or OfflineDaoc.ProgressImport.Tests, which guard moving and importing player characters. Playtester tests run in their own workflow (nightly, on demand, and on pull requests touching it). Python tests under source/tools/classslots (the game.dll class-slot patch), sovereign, stormforged and OfflineDaoc.TestClient/tests are not run by any workflow: no step names them, and unittest discovery from source/tools does not enter them because only world_editor has an __init__.py. Run the matching suite by hand after touching save import, passport or the client patch.

Refs: .github/workflows/build-and-test.yml:245,165,82; .github/workflows/playtester.yml:37; source/tools/classslots/test_class_slots.py; source/tools/world_editor/__init__.py:1

### [NonParallelizable] is documentation here: nothing in the suite runs in parallel
`parallel-attributes-are-documentation` (graph fix)

286 test files carry [NonParallelizable], and graph nodes describe serialized fixtures as if the attribute did the work. No file has an assembly-level attribute, a LevelOfParallelism setting or a plain [Parallelizable], and NUnit runs tests sequentially unless something opts in. Shared statics therefore leak between fixtures in order, but do not race. Keep adding the attribute to fixtures that touch statics. Do not switch on assembly parallelism to speed up the suite: about 180 files use reflection with BindingFlags, mostly on private members, and GameServer.Instance, GameLoopTime, ServerProperties, LanguageMgr and RvR event state are all process-wide.

Refs: source/server/Tests/Tests.csproj:1; source/server/Tests/UnitTests/DutyLeaseTestKit.cs:16; source/server/Tests/UnitTests/RvrEventTestState.cs:7

### Some docs are test inputs, so moving or editing them changes test results
`docs-and-data-read-by-tests` (invariant)

docs/LIVING-SERVER.md must contain eight bot_living and schedule setting keys. docs/loot-rules.example.json is parsed by the loot tests, and docs/encounters/epic-encounters.json is parsed by the lore and polish tests. These tests find the repo by walking up from the test output folder. If a file is moved, most call Assert.Ignore or Assume.That instead of failing, so coverage disappears without a red result. UT_ClassicQuestSpawnModels looks for runtime/server/classic-quests.json, which is ignored by Git, so it is always skipped in a clone. When you reorganise docs, grep Tests for the file name and compare the skipped count before and after.

Refs: source/server/Tests/UnitTests/UT_AutonomousLivingServer.cs:411; source/server/Tests/UnitTests/UT_LootPhase2.cs:67; source/server/Tests/UnitTests/UT_LoreBible.cs:20; source/server/Tests/UnitTests/UT_ClassicQuestSpawnModels.cs:28

## 11. Not covered

Nobody read these for this file, so absence of a note means nothing:

- Housing, crafting, `behaviour/`, `DataQuest` internals, individual quest scripts and trainers.
- The insides of the attack, casting, effect and movement components, most v168 packet handlers and packet layouts.
- RvR muster, march, battle and cleanup code, player event armies, companion raids, most per-dungeon tactic files, and
  the chat runtime.
- Player death, release and experience loss for each kind of player and bot.
- The Passport and ProgressImport engines, Host for Friends beyond the login check, UPnP, Bot Watch and combat numbers.
- The art pipelines (`tools/pet-art`, `tools/sovereign-art`), the legacy Godot client, `tools/installer` and the navmesh
  rebuild recipe.
- Anything that needs an installed game: the real values of `hybrid_coop_pvp`, `coop_war_zones` and the class switches in
  the modern test world, and which spells, items and pets really have rows there.
