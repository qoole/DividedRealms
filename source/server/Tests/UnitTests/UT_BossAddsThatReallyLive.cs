using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.PlayerClass;
using DOL.GS.PropertyCalc;
using DOL.GS.ServerProperties;
using DOL.GS.ServerRules;
using DOL.Logging;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// Albion's bosses look at their adds that really live, start afresh on every spawn and share nothing with another copy:
    /// Orylle and Orshom, Scurceol Hyrde, Sys'sro, Aidon, Xanxicar, Summoners Cunovinda and Roesia, Morgus Urgalorg.
    /// The bosses and their adds enter a test region through the scripts' own AddToWorld. No world tick, combat, spell or
    /// timer runs, and nothing here was played in the game.
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossAddsThatReallyLive
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.FlattenHierarchy;
        private readonly List<Region> _regions = [];
        private Region _region;
        private GameServer _previousServer;
        private IPropertyCalculator[] _calculators;
        private short _con;
        private ushort _nextId = 40_000;

        private static IPropertyCalculator[] Calculators => (IPropertyCalculator[])typeof(GameLiving).GetField("m_propertyCalc", Any)!.GetValue(null);

        private sealed class NoValue : PropertyCalculator { }

        private sealed class Server : GameServer
        {
            protected override IServerRules ServerRulesImpl => new NormalServerRules();

            public void SetUpNpcs()
            {
                m_database = DispatchProxy.Create<IObjectDatabase, UT_UnobservedConcentration.EmptyReads>();
                NpcManager = new NpcManager(this);
            }
        }

        public sealed class Bot : GameBot
        {
            private Bot() : base((OfflineWorldBotRecord)null) { }
            public override bool IsAlive => true;
            public override eRealm Realm { get => eRealm.Albion; set { } }
            public override ICharacterClass CharacterClass => new ClassArmsman();
            public override bool MoveInRegion(ushort regionID, int x, int y, int z, ushort heading) => true;
        }

        public sealed class TestOrylle : Orylle
        {
            public override void SaveIntoDatabase() { }
            public override bool InCombatInLast(int milliseconds) => false;
        }
        public sealed class TestOrshom : Orshom { public override void SaveIntoDatabase() { } }
        public sealed class TestHyrde : ScurceolHyrde { public override void SaveIntoDatabase() { } }
        public sealed class TestSyssro : SyssroRuthless { public override void SaveIntoDatabase() { } }
        public sealed class TestAidon : AidonTheArchwizard
        {
            public override void SaveIntoDatabase() { }
            public override bool InCombatInLast(int milliseconds) => false;
        }
        public sealed class TestXanxicar : Xanxicar
        {
            public override void SaveIntoDatabase() { }
            public override bool InCombat => true;
            public override byte HealthPercent => 50;
        }
        public sealed class TestCunovinda : SummonerCunovinda { public override void SaveIntoDatabase() { } }
        public sealed class TestRoesia : SummonerRoesia { public override void SaveIntoDatabase() { } }
        public sealed class TestMorgus : MorgusUrgalorg { public override void SaveIntoDatabase() { } }

        [OneTimeSetUp]
        public void InitializeLogging() => LoggerManager.InitializeWithExplicitLibrary(null, LogLibrary.None);

        [SetUp]
        public void SetUp()
        {
            _previousServer = GameServer.Instance;
            var server = (Server)RuntimeHelpers.GetUninitializedObject(typeof(Server));
            GameServer.LoadTestDouble(server);
            server.SetUpNpcs();
            // A property without a calculator is logged, and that log may have been made before logging was set up.
            _calculators = [.. Calculators];
            for (int i = 0; i < Calculators.Length; i++)
                Calculators[i] ??= new NoValue();
            _con = Properties.MOB_AUTOSET_CON_BASE;
            Calculators[(int)eProperty.MaxHealth] = new MaxHealthCalculator();
            Calculators[(int)eProperty.MaxSpeed] = new MaxSpeedCalculator();
            Properties.MOB_AUTOSET_CON_BASE = 30;
            EpicEncounterMechanics.ResetPerEncounter();
            EncounterTargets.BotsCanBeDisplaced = false;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Region region in _regions)
            {
                foreach (GameNPC npc in region.Objects.OfType<GameNPC>().ToArray())
                    if (npc is not GameBot && npc.ObjectState == GameObject.eObjectState.Active)
                        npc.RemoveFromWorld();
                WorldMgr.Regions.Remove(region.ID);
            }
            _regions.Clear();
            EpicEncounterMechanics.ResetPerEncounter();
            EncounterTargets.BotsCanBeDisplaced = false;
            _calculators.CopyTo(Calculators, 0);
            Properties.MOB_AUTOSET_CON_BASE = _con;
            GameServer.LoadTestDouble(_previousServer);
        }

        private void UseRegion(ushort id)
        {
            _region = new Region(new RegionData { Id = id, Name = "Living adds", Description = "Living adds", Mobs = [] });
            ushort zoneId = (ushort)(id * 10);
            foreach (int y in new[] { 0, 65536 })
                _region.Zones.Add(new Zone(_region, zoneId++, "Living adds", 0, y, 65536, 65536, zoneId, false, 0, false, 0, 0, 0, 0, 0));
            WorldMgr.Regions.Add(id, _region);
            _regions.Add(_region);
        }

        /// <summary>Puts a boss in the region as the server does, with a brain that keeps the script's Think but never acts.</summary>
        private T Spawn<T>(int x, int y, int z) where T : GameNPC, new()
        {
            var boss = new T { CurrentRegion = _region, X = x, Y = y, Z = z };
            Spawn(boss);
            return boss;
        }

        private void Spawn(GameNPC boss)
        {
            boss.AddToWorld();
            Assert.That(boss.ObjectState, Is.EqualTo(GameObject.eObjectState.Active));
            ((StandardMobBrain)boss.Brain).FSM.ClearStates();
            ((StandardMobBrain)boss.Brain).AggroLevel = 0; // only who the test puts on the list
            Settle();
        }

        /// <summary>The same boss comes back: a new brain, and no idle moment of the old one first.</summary>
        private void Respawn(GameNPC boss)
        {
            Assert.That(boss.RemoveFromWorld(), Is.True);
            Settle();
            Spawn(boss);
        }

        /// <summary>Files what came and takes out what went, as the zone service does on its tick, so radius searches agree.</summary>
        private void Settle()
        {
            foreach (GameNPC npc in _region.Objects.OfType<GameNPC>())
            {
                SubZoneObject sub = npc.SubZoneObject;
                if (sub?.DestinationSubZone == null || sub.CurrentSubZone == sub.DestinationSubZone)
                    continue;
                sub.DestinationSubZone.AddObject(sub.Node);
                npc.CurrentZone.OnObjectAddedToZone();
                sub.OnSubZoneRelocation();
            }
        }

        private Bot Raider(int x, int y, int z)
        {
            var bot = (Bot)RuntimeHelpers.GetUninitializedObject(typeof(Bot));
            typeof(GameNPC).GetField("m_brains", Any)!.SetValue(bot, new ArrayList());
            typeof(GameLiving).GetField("<TempProperties>k__BackingField", Any)!.SetValue(bot, new PropertyCollection());
            bot.effectListComponent = EffectListComponent.Create(bot);
            bot.CurrentRegion = _region;
            bot.movementComponent = new NpcMovementComponent(bot);
            ((GameLiving)bot).movementComponent = bot.movementComponent;
            bot.X = x; bot.Y = y; bot.Z = z;
            bot.movementComponent.ForceUpdatePosition();
            bot.ObjectID = _nextId++;
            bot.ObjectState = GameObject.eObjectState.Active;
            bot.SubZoneObject = new SubZoneObject(bot);
            Zone zone = _region.GetZone(x, y);
            Assert.That(zone.AddObject(bot), Is.True);
            bot.SubZoneObject.DestinationSubZone.AddObject(bot.SubZoneObject.Node);
            zone.OnObjectAddedToZone();
            bot.SubZoneObject.OnSubZoneRelocation();
            return bot;
        }

        private List<T> Living<T>() where T : GameNPC => _region.Objects.OfType<T>().Where(n => n.IsAlive).ToList();

        private static void Fight(GameNPC boss, GameLiving raider)
        {
            var brain = (StandardMobBrain)boss.Brain;
            brain.AddToAggroList(raider, 100);
            boss.TargetObject = raider;
            brain.Think();
        }

        private static void Leave(GameNPC boss)
        {
            var brain = (StandardMobBrain)boss.Brain;
            brain.ClearAggroList();
            boss.TargetObject = null;
            brain.Think();
        }

        private static bool Fights(GameNPC npc) => ((StandardMobBrain)npc.Brain).HasAggro;

        private static object Call(object target, string method, params object[] args)
        {
            try { return target.GetType().GetMethod(method, Any)!.Invoke(target, args); }
            catch (TargetInvocationException e) { throw e.InnerException!; }
        }

        private static T Read<T>(object target, string member) =>
            (T)(target.GetType().GetField(member, Any)?.GetValue(target) ?? target.GetType().GetProperty(member, Any)?.GetValue(target));

        // ---- Orylle and Orshom ------------------------------------------------------------------------------------------

        [Test]
        public void OryllePullsOrshomInEveryFight()
        {
            UseRegion(61);
            var orylle = Spawn<TestOrylle>(31413, 70773, 15765);
            var orshom = Spawn<TestOrshom>(31600, 70773, 15765);
            Bot raider = Raider(31500, 70800, 15765);
            for (int pull = 1; pull <= 3; pull++)
            {
                Fight(orylle, raider);
                Assert.That(Fights(orshom), Is.True, $"pull {pull}");
                ((StandardMobBrain)orshom.Brain).ClearAggroList();
                Leave(orylle);
                Assert.That(Fights(orshom), Is.False, $"she reset after pull {pull}");
            }
        }

        [Test]
        public void OrylleThrowsOnlyWhileARealFireBurns()
        {
            UseRegion(61);
            var orylle = Spawn<TestOrylle>(31413, 70773, 15765);
            var orshom = Spawn<TestOrshom>(31600, 70773, 15765);
            Bot raider = Raider(31500, 70800, 15765);
            Fight(orylle, raider);
            Assert.That(Read<bool>(orylle.Brain, "IsTargetPicked"), Is.False, "no fire yet");

            ((OrshomBrain)orshom.Brain).SpawnFire();
            Settle();
            Fight(orylle, raider);
            Assert.That(Read<bool>(orylle.Brain, "IsTargetPicked"), Is.True, "it burns: the throw is on its way");

            Living<OrshomFire>().Single().RemoveFromWorld(); // gone without a death
            ((OrylleBrain)orylle.Brain).ThrowPlayer(null);
            Fight(orylle, raider);
            Assert.That(Read<bool>(orylle.Brain, "IsTargetPicked"), Is.False, "nothing burns: no throw");
        }

        // ---- Scurceol Hyrde ---------------------------------------------------------------------------------------------

        private static int DamageOf(ScurceolHyrde hyrde, GameLiving raider)
        {
            int before = hyrde.Health;
            hyrde.TakeDamage(raider, eDamageType.Slash, 500, 0);
            return before - hyrde.Health;
        }

        [Test]
        public void ScurceolIsImmuneOnlyWhileARealOrbLives()
        {
            UseRegion(61);
            var hyrde = Spawn<TestHyrde>(51900, 20000, 16964);
            Bot raider = Raider(51950, 20000, 16964);
            Assert.That(Living<GameEpicNPC>().Select(o => o.GetType()), Is.EquivalentTo(new[]
                { typeof(LyftMihtOne), typeof(LyftMihtTwo), typeof(LyftMihtThree), typeof(LyftMihtFour) }));
            foreach (GameEpicNPC orb in Living<GameEpicNPC>())
            {
                Assert.That(DamageOf(hyrde, raider), Is.Zero, "an orb lives");
                Fight(hyrde, raider);
                Assert.That(hyrde.Strength, Is.EqualTo(320));
                orb.RemoveFromWorld(); // gone without a death, so nobody could ever kill it
            }
            Assert.That(DamageOf(hyrde, raider), Is.Positive, "no orb left");
            Fight(hyrde, raider);
            Assert.That(hyrde.Strength, Is.EqualTo(260));
        }

        [Test]
        public void ScurceolCallsBackOnlyTheOrbsThatAreGoneWhenHeRespawns()
        {
            UseRegion(61);
            var hyrde = Spawn<TestHyrde>(51900, 20000, 16964);
            Living<LyftMihtTwo>().Single().RemoveFromWorld();
            Living<LyftMihtFour>().Single().RemoveFromWorld();
            Respawn(hyrde);
            Assert.That(Living<GameEpicNPC>().Select(o => o.GetType()), Is.EquivalentTo(new[]
                { typeof(LyftMihtOne), typeof(LyftMihtTwo), typeof(LyftMihtThree), typeof(LyftMihtFour) }));
        }

        [Test]
        public void AnotherScurceolsOrbsDoNotProtectHim()
        {
            UseRegion(61);
            var first = Spawn<TestHyrde>(51900, 20000, 16964);
            var his = Living<GameEpicNPC>();
            var second = Spawn<TestHyrde>(51900, 20100, 16964);
            Assert.That(Living<GameEpicNPC>(), Has.Count.EqualTo(8), "each calls his own four");
            Bot raider = Raider(51950, 20000, 16964);
            foreach (GameEpicNPC orb in his)
                orb.RemoveFromWorld();
            Assert.That(DamageOf(first, raider), Is.Positive);
            Assert.That(DamageOf(second, raider), Is.Zero);
        }

        [Test]
        public void EachOrbMarksItsOwnRaider()
        {
            UseRegion(61);
            EncounterTargets.BotsCanBeDisplaced = true;
            Spawn<TestHyrde>(51900, 20000, 16964);
            var ours = Living<LyftMihtOne>().Single();
            Spawn<TestHyrde>(51900, 20100, 16964);
            var other = Living<LyftMihtOne>().Single(o => o != ours);
            Bot a = Raider(51950, 20000, 16964), b = Raider(51960, 20000, 16964);
            foreach (var (orb, raider) in new[] { (ours, a), (other, b) })
            {
                ((StandardMobBrain)orb.Brain).FSM.ClearStates();
                for (int i = 0; i < 200; i++) // 25% a hit
                    orb.Brain.GetType().GetMethod("OnAttackedByEnemy")!.Invoke(orb.Brain, [new AttackData { Attacker = raider, Target = orb, Damage = 100 }]);
            }
            Assert.That(Read<GameLiving>(ours.Brain, "RandomTarget"), Is.SameAs(a));
            Assert.That(Read<GameLiving>(other.Brain, "RandomTarget"), Is.SameAs(b));
        }

        // ---- Sys'sro ----------------------------------------------------------------------------------------------------

        [Test]
        public void SyssrosPitFillsAgainAfterAPitMonsterVanished()
        {
            UseRegion(50);
            var syssro = Spawn<TestSyssro>(41505, 39496, 8040);
            var pit = Living<PitMonster>();
            Assert.That(pit, Has.Count.EqualTo(15));
            var spots = pit.Select(m => (m.X, m.Y, m.Z, m.Heading)).ToList();
            pit[0].RemoveFromWorld(); // gone without a death
            foreach (PitMonster monster in pit.Skip(1))
                monster.ProcessDeath(null);
            Respawn(syssro);
            Assert.That(Living<PitMonster>().Select(m => (m.X, m.Y, m.Z, m.Heading)), Is.EquivalentTo(spots));
        }

        [Test]
        public void SyssroCallsNoSecondPitWhileOneOfHisMonstersLives()
        {
            UseRegion(50);
            var syssro = Spawn<TestSyssro>(41505, 39496, 8040);
            foreach (PitMonster monster in Living<PitMonster>().Skip(1))
                monster.ProcessDeath(null);
            Respawn(syssro);
            Assert.That(Living<PitMonster>(), Has.Count.EqualTo(1));
        }

        [Test]
        public void SyssroRespawningIntoARaidCallsHisHelpersAndThrows()
        {
            UseRegion(50);
            var syssro = Spawn<TestSyssro>(41505, 39496, 8040);
            var archer = new GameNPC(new StandardMobBrain()) { Name = "archer", Level = 50, PackageID = "SyssroBaf", CurrentRegion = _region, X = 41700, Y = 39496, Z = 8040 };
            archer.AddToWorld();
            Bot raider = Raider(41550, 39496, 8040);
            Fight(syssro, raider);
            Assert.That(Fights(archer), Is.True);

            ((StandardMobBrain)archer.Brain).ClearAggroList();
            Respawn(syssro);
            Assert.That(Read<bool>(syssro.Brain, "IsTargetPicked"), Is.False, "this life has thrown nobody yet");
            Fight(syssro, raider);
            Assert.That(Fights(archer), Is.True, "his helpers come again");
            Assert.That(Read<bool>(syssro.Brain, "IsTargetPicked"), Is.True, "the throw is on its way");
        }

        // ---- Aidon ------------------------------------------------------------------------------------------------------

        private List<GameNPC> Illusions() => Living<GameNPC>().Where(AidonTheArchwizardBrain.IsIllusion).ToList();

        private static readonly Type[] OneOfEach = [typeof(AidonCopyFire), typeof(AidonCopyIce), typeof(AidonCopyAir), typeof(AidonCopyEarth)];

        private static void Hit(GameNPC boss, GameLiving raider)
        {
            var brain = (AidonTheArchwizardBrain)boss.Brain;
            brain.OnAttackedByEnemy(new AttackData { Attacker = raider, Target = boss, Damage = 100 });
        }

        private TestAidon Aidon(out Bot raider)
        {
            UseRegion(277);
            var aidon = Spawn<TestAidon>(31353, 37634, 14873);
            raider = Raider(31400, 37634, 14873);
            return aidon;
        }

        [Test]
        public void AidonCallsAllFourAtEveryPullAndNeverMore()
        {
            TestAidon aidon = Aidon(out Bot raider);
            for (int pull = 1; pull <= 3; pull++)
            {
                Hit(aidon, raider);
                Hit(aidon, raider);
                Assert.That(Illusions().Select(i => i.GetType()), Is.EquivalentTo(OneOfEach), $"pull {pull}");
                GameNPC dying = Illusions()[pull];
                Leave(aidon);
                Assert.That(Illusions(), Is.Empty, $"they leave at reset {pull}");
                dying.ProcessDeath(null); // its death is worked off after his reset
            }
        }

        [Test]
        public void AidonRespawningIntoARaidCallsHisIllusions()
        {
            TestAidon aidon = Aidon(out Bot raider);
            Hit(aidon, raider);
            Illusions().ForEach(i => i.RemoveFromWorld());
            Respawn(aidon);
            Hit(aidon, raider);
            Assert.That(Illusions().Select(i => i.GetType()), Is.EquivalentTo(OneOfEach));
        }

        [Test]
        public void AidonCallsOnlyTheKindsOfWhichNoneLives()
        {
            TestAidon aidon = Aidon(out Bot raider);
            Hit(aidon, raider);
            GameNPC ice = Illusions().Single(i => i is AidonCopyIce);
            ice.RemoveFromWorld();
            Respawn(aidon); // three of the last fight still stand
            Hit(aidon, raider);
            Assert.That(Illusions().Select(i => i.GetType()), Is.EquivalentTo(OneOfEach));
        }

        [Test]
        public void AidonsNextIllusionComesOnlyWhenAllAreGone()
        {
            TestAidon aidon = Aidon(out Bot raider);
            ((StandardMobBrain)aidon.Brain).AddToAggroList(raider, 100);
            Hit(aidon, raider);
            foreach (GameNPC illusion in Illusions().Skip(1))
                illusion.RemoveFromWorld();
            Call(aidon.Brain, "SpawnMoreCopies", new object[] { null });
            Assert.That(Illusions(), Has.Count.EqualTo(1), "one still lives");
            Illusions().Single().RemoveFromWorld();
            for (int i = 0; i < 5; i++)
                Call(aidon.Brain, "SpawnMoreCopies", new object[] { null });
            Assert.That(Illusions(), Has.Count.EqualTo(1), "a new one, and no other while it lives");
        }

        // ---- nobody to pick ---------------------------------------------------------------------------------------------

        [Test]
        public void ThrowsAndGlaresGoOnAfterAMomentWithNobodyToPick()
        {
            UseRegion(62);
            var xanxicar = Spawn<TestXanxicar>(32338, 32387, 16539);
            var syssro = Spawn<TestSyssro>(41505, 39496, 8040);
            foreach (var (boss, flag, timer) in new (GameNPC, string, string)[]
                { (xanxicar, "IsTargetPicked2", "GlarePlayer"), (xanxicar, "CheckForSingleAdd", "SpawnMoreAdds"), (syssro, "IsTargetPicked", "ThrowPlayer") })
            {
                boss.Brain.GetType().GetField(flag, Any)!.SetValue(boss.Brain, true); // as Think does when it starts the timer
                Call(boss.Brain, timer, new object[] { null });
                Assert.That(Read<bool>(boss.Brain, flag), Is.False, $"{timer}: the next Think starts it again");
            }
        }

        [Test]
        public void ARaiderWhoLeftTheRegionIsNoLongerPicked()
        {
            UseRegion(61);
            EncounterTargets.BotsCanBeDisplaced = true;
            Region here = _region;
            GameNPC[] bosses = [Spawn<TestXanxicar>(32338, 32387, 16539), Spawn<TestSyssro>(32500, 32387, 16539),
                Spawn<TestOrylle>(32600, 32387, 16539), Spawn<TestCunovinda>(32700, 32387, 16539)];
            Bot raider = Raider(60000, 60000, 16539);
            UseRegion(62);
            Region elsewhere = _region;
            foreach (var (boss, list, pick) in new[] { (bosses[0], "Port_Enemys", "ThrowPlayer"), (bosses[0], "DD_Enemys", "GlarePlayer"),
                (bosses[1], "Port_Enemys", "ThrowPlayer"), (bosses[2], "Port_Enemys", "ThrowPlayer"), (bosses[3], "Enemys_To_DD", "PickRandomTarget") })
            {
                raider.CurrentRegion = here;
                var marked = Read<List<GameLiving>>(boss.Brain, list);
                marked.Add(raider);
                raider.CurrentRegion = elsewhere;
                Call(boss.Brain, pick, pick == "PickRandomTarget" ? [] : new object[] { null });
                Assert.That(marked, Does.Not.Contain(raider), $"{boss.Name} {pick}");
                Assert.That(Read<GameLiving>(boss.Brain, "RandomTarget"), Is.Null);
            }
            raider.CurrentRegion = here;
        }

        // ---- two copies share nothing -----------------------------------------------------------------------------------

        [Test]
        public void EachXanxicarCallsAndCountsHisOwnChampions()
        {
            UseRegion(62);
            var first = Spawn<TestXanxicar>(32338, 32387, 16539);
            var second = Spawn<TestXanxicar>(34000, 32387, 16539);
            Bot raider = Raider(32400, 32387, 16539);
            Fight(first, raider);
            var champions = Living<XanxicarianChampion>();
            Assert.That(champions, Has.Count.EqualTo(5));
            Fight(second, raider);
            Assert.That(Living<XanxicarianChampion>(), Has.Count.EqualTo(10));

            ((XanxicarBrain)first.Brain).SpawnMoreAdds(null);
            Assert.That(Living<XanxicarianChampion>(), Has.Count.EqualTo(10), "his five live");
            champions.ForEach(c => c.RemoveFromWorld()); // gone without a death
            ((XanxicarBrain)first.Brain).SpawnMoreAdds(null);
            Assert.That(Living<XanxicarianChampion>(), Has.Count.EqualTo(6), "one more for the first, whatever the second has");
        }

        [Test]
        public void ABossesPickIsNotAnothersPick()
        {
            UseRegion(248);
            EncounterTargets.BotsCanBeDisplaced = true;
            Raider(26100, 36132, 15998);
            PicksAlone(Spawn<TestCunovinda>(26023, 36132, 15998), Spawn<TestCunovinda>(26200, 36132, 15998));
            PicksAlone(Spawn<TestRoesia>(26023, 36132, 15998), Spawn<TestRoesia>(26200, 36132, 15998));
            PicksAlone(Spawn<TestMorgus>(26023, 36132, 15998), Spawn<TestMorgus>(26200, 36132, 15998));
        }

        private static void PicksAlone(GameNPC picker, GameNPC other)
        {
            Call(picker.Brain, "PickRandomTarget");
            Assert.That((Read<bool>(picker.Brain, "CanCast"), Read<GameLiving>(picker.Brain, "RandomTarget") != null), Is.EqualTo((true, true)), picker.Name);
            Assert.That((Read<bool>(other.Brain, "CanCast"), Read<GameLiving>(other.Brain, "RandomTarget") != null), Is.EqualTo((false, false)),
                $"{other.Name}: the other one has picked nobody");
        }
    }
}
