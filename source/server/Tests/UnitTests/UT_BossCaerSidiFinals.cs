using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.PropertyCalc;
using DOL.GS.ServerRules;
using DOL.UnitTests.QuestHarness;
using NUnit.Framework;
using T = DOL.GS.EpicEncounterTactics;

namespace DOL.UnitTests
{
    /// <summary>
    /// The Four Horsemen, Apocalypse and the Soul Reckoner (Caer Sidi): what counts is who really lives, one Rain of Fire after a
    /// reset, and two copies of an encounter do not share their state. Runs the scripts' own turns and timers in a test region.
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossCaerSidiFinals
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags HiddenStatic = BindingFlags.Static | BindingFlags.NonPublic;
        private const ushort CaerSidi = 60;
        private GameServer _serverBefore;
        private LogCapture _log;
        private Region _region, _previous;
        private IPropertyCalculator[] _calculators, _calculatorsBefore;

        /// <summary>Stands in for the property calculators a running server loads.</summary>
        private sealed class Thousand : PropertyCalculator
        {
            public override int CalcValue(GameLiving living, eProperty property) => 1_000;
        }

        public sealed class TestApocalypse : Apocalypse
        {
            public int QuietFor;
            public int Percent = 100;
            public override bool IsAlive => true;
            public override byte HealthPercent => (byte)Percent;
            public override int Health { get => MaxHealth * Percent / 100; set { } }
            public override bool InCombat => QuietFor < 10_000;
            public override bool InCombatInLast(int milliseconds) => QuietFor < milliseconds;
            public override void ReturnToSpawnPoint(short speed) { }
        }

        public sealed class TestMorbus : Morbus
        {
            public bool Fighting = true;
            public override bool IsAlive => true;
            public override int Health { get => 50_000; set { } }
            public override bool InCombat => Fighting;
            public override bool InCombatInLast(int milliseconds) => Fighting;
            public override void ReturnToSpawnPoint(short speed) { }
        }

        public sealed class TestReckoner : SoulReckoner
        {
            public override void SaveIntoDatabase() { }
        }

        public sealed class Raider : GameBot
        {
            private Raider() : base((OfflineWorldBotRecord)null) { }
            public override bool IsAlive => true;
        }

        /// <summary>An empty database, and the manager a monster asks for its lines when it enters the world.</summary>
        private sealed class Server : GameServer
        {
            protected override IServerRules ServerRulesImpl => new NormalServerRules();
            public void SetUpNpcs()
            {
                m_database = DispatchProxy.Create<IObjectDatabase, UT_UnobservedConcentration.EmptyReads>();
                NpcManager = new NpcManager(this);
            }
        }

        [SetUp]
        public void SetUp()
        {
            _serverBefore = GameServer.Instance;
            var server = (Server)RuntimeHelpers.GetUninitializedObject(typeof(Server));
            GameServer.LoadTestDouble(server);
            server.SetUpNpcs();
            _log = new LogCapture();
            _calculators = (IPropertyCalculator[])typeof(GameLiving).GetField("m_propertyCalc", HiddenStatic)!.GetValue(null)!;
            _calculatorsBefore = [.. _calculators];
            Array.Fill(_calculators, new Thousand());
            _region = new Region(new RegionData { Id = CaerSidi, Name = "Caer Sidi test", Description = "Caer Sidi test", Mobs = [] });
            _region.Zones.Add(new Zone(_region, 600, "Caer Sidi test", 0, 0, 65536, 65536, 600, false, 0, false, 0, 0, 0, 0, 0));
            WorldMgr.Regions.TryGetValue(CaerSidi, out _previous);
            WorldMgr.Regions[CaerSidi] = _region;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameNPC npc in WorldMgr.GetNPCsFromRegion(CaerSidi))
                npc.Brain?.Stop();
            if (_previous == null) WorldMgr.Regions.Remove(CaerSidi);
            else WorldMgr.Regions[CaerSidi] = _previous;
            _calculatorsBefore.CopyTo(_calculators, 0);
            _log.Dispose();
            GameServer.LoadTestDouble(_serverBefore);
        }

        /// <summary>Puts a boss in the region without its own AddToWorld (templates, sounds, messages).</summary>
        private TNpc Place<TNpc, TBrain>(int x = 29467, int y = 25235, int z = 19490)
            where TNpc : GameNPC, new() where TBrain : StandardMobBrain, new()
        {
            var npc = new TNpc { CurrentRegion = _region, X = x, Y = y, Z = z, SpawnPoint = new Point3D(x, y, z) };
            npc.movementComponent.ForceUpdatePosition();
            Assert.That(typeof(Region).GetMethod("AddObject", Hidden)!.Invoke(_region, [npc]), Is.True);
            npc.ObjectState = GameObject.eObjectState.Active;
            typeof(GameNPC).GetField("m_ownBrain", Hidden)!.SetValue(npc, new TBrain { Body = npc, AggroLevel = 0 });
            return npc;
        }

        private ApocInitializator Encounter() => Place<ApocInitializator, ApocIniBrain>();
        private static TNpc[] Live<TNpc>() where TNpc : GameNPC =>
            WorldMgr.GetNPCsFromRegion(CaerSidi).OfType<TNpc>().Where(n => n.ObjectState == GameObject.eObjectState.Active).ToArray();
        private static object Call(object target, string method) =>
            target.GetType().GetMethod(method, Hidden | BindingFlags.Public)!.Invoke(target, [null]);
        private static Raider ARaider()
        {
            var bot = (Raider)RuntimeHelpers.GetUninitializedObject(typeof(Raider));
            typeof(GameNPC).GetField("m_brains", Hidden)!.SetValue(bot, new ArrayList());
            return bot;
        }

        // ---- Apocalypse -----------------------------------------------------------------------------------------------

        [Test]
        public void AResetLeavesOneRainOfFire()
        {
            var apoc = Place<TestApocalypse, ApocalypseBrain>();
            var brain = (ApocalypseBrain)apoc.Brain;
            apoc.QuietFor = 61_000;
            for (int turn = 0; turn < 3; turn++)
                brain.Think(); // the reset holds for several of his 2-second turns
            Assert.That(Live<RainOfFire>(), Has.Length.EqualTo(1));
        }

        [Test]
        public void AResetTakesHisRainAndHarbingersAwayAtAnyDistance()
        {
            var apoc = Place<TestApocalypse, ApocalypseBrain>();
            var brain = (ApocalypseBrain)apoc.Brain;
            apoc.KilledEnemys = 5;
            brain.SpawnRainOfFire();
            brain.SpawnHarbringers(null);
            RainOfFire old = Live<RainOfFire>().Single();
            old.X += 6_000;
            foreach (HarbringerOfFate harbinger in Live<HarbringerOfFate>()) harbinger.X += 6_000;
            apoc.QuietFor = 61_000;
            brain.Think();
            Assert.That(Live<HarbringerOfFate>(), Is.Empty);
            Assert.That(Live<RainOfFire>(), Has.Length.EqualTo(1));
            Assert.That(Live<RainOfFire>().Single(), Is.Not.SameAs(old), "the new fight's own");
        }

        [Test]
        public void HisDeathTakesHisRainAndHarbingersAwayAtAnyDistance()
        {
            var apoc = Place<TestApocalypse, ApocalypseBrain>();
            var brain = (ApocalypseBrain)apoc.Brain;
            apoc.KilledEnemys = 5;
            brain.SpawnRainOfFire();
            brain.SpawnHarbringers(null);
            foreach (GameNPC add in Live<GameNPC>().Where(n => n != apoc)) add.X += 6_000;
            apoc.ProcessDeath(null);
            Assert.That(Live<HarbringerOfFate>(), Is.Empty);
            Assert.That(Live<RainOfFire>(), Is.Empty);
        }

        [Test]
        public void ARemovedRainOfFireCastsNoMore()
        {
            var apoc = Place<TestApocalypse, ApocalypseBrain>();
            ((ApocalypseBrain)apoc.Brain).SpawnRainOfFire();
            RainOfFire rain = Live<RainOfFire>().Single();
            var brain = (RainOfFireBrain)rain.Brain;
            brain.DD_Target = apoc;
            rain.RemoveFromWorld();
            Call(brain, "CastDD");
            Assert.That(brain.reset_cast, Is.False, "it did not get as far as its cast");
        }

        [Test]
        public void TheSecondHarbingersComeOnceTheFirstAreGoneHoweverTheyLeft()
        {
            var apoc = Place<TestApocalypse, ApocalypseBrain>();
            var brain = (ApocalypseBrain)apoc.Brain;
            for (int i = 0; i < 5; i++) apoc.EnemyKilled(ARaider());
            brain.SpawnHarbringers(null);
            HarbringerOfFate[] first = Live<HarbringerOfFate>();
            Assert.That(first, Has.Length.EqualTo(2));
            Assert.That(first.Select(h => h.Apoc), Is.All.SameAs(apoc));
            Assert.That(brain.HarbringersAlive(), Is.True);
            first[0].Health = 0;
            Assert.That(brain.HarbringersAlive(), Is.True, "one is left");
            first[1].RemoveFromWorld();
            Assert.That(brain.HarbringersAlive(), Is.False, "one dead, one removed without dying");
            apoc.Percent = 50;
            brain.SpawnHarbringers(null);
            Assert.That(Live<HarbringerOfFate>().Except(first).Count(), Is.EqualTo(2), "the 50% pair");
            Assert.That(brain.HarbringersAlive(), Is.True);
        }

        [Test]
        public void TwoApocalypsesKeepTheirOwnKillsFlightAndEncounter()
        {
            ApocInitializator one = Encounter(), two = Encounter();
            var a = Place<TestApocalypse, ApocalypseBrain>();
            var b = Place<TestApocalypse, ApocalypseBrain>();
            a.Initializator = one;
            b.Initializator = two;
            ((ApocalypseBrain)a.Brain).SpawnRainOfFire();
            Live<RainOfFire>().Single().EnemyKilled(ARaider());
            a.EnemyKilled(ARaider());
            Assert.That((a.KilledEnemys, b.KilledEnemys), Is.EqualTo((2, 0)), "his own kills and his Rain of Fire's");

            ((ApocalypseBrain)a.Brain).IsInFlyPhase = true;
            Assert.That(T.ApocalypseFlying(a), Is.True);
            Assert.That(T.ApocalypseFlying(b), Is.False);
            Assert.That(T.ApocalypseFlying(new HarbringerOfFate { Apoc = a }), Is.True, "a Harbinger's raiders leave the rain too");
            Assert.That(T.ApocalypseFlying(new HarbringerOfFate { Apoc = b }), Is.False);
            Assert.That(T.ApocalypseFlying(one), Is.False);
            Assert.That(T.ApocalypseFlying(null), Is.False);

            a.Brain.Think();
            Assert.That((one.StartedApoc, two.StartedApoc), Is.EqualTo((true, false)));
        }

        // ---- the encounter's starter ------------------------------------------------------------------------------------

        [Test]
        public void OneEncountersRespawnDoesNotWaitForAnother()
        {
            ApocInitializator one = Encounter(), two = Encounter();
            one.FamesIsUp = one.BellumUP = one.MorbusUP = one.FunusUp = one.ApocUP = false;
            one.StartRespawnEncounter();
            two.StartRespawnEncounter();
            Assert.That(one.start_respawn_check, Is.True);
            Assert.That(two.start_respawn_check, Is.False, "its horsemen are still to be fought");
        }

        [Test]
        public void AHorsemanWithoutAStarterFindsTheOneInItsRegion()
        {
            var morbus = Place<TestMorbus, MorbusBrain>();
            Assert.That(morbus.Initializator, Is.Null);
            Assert.DoesNotThrow(() => morbus.Brain.Think(), "no encounter to report to");
            ApocInitializator encounter = Encounter();
            morbus.Brain.Think();
            Assert.That(encounter.StartedMorbus, Is.True);
        }

        [Test]
        public void TheHoldLogReadsTheLivingEncounter()
        {
            Assert.That(ApocInitializator.DescribeState(), Does.Contain("initializer=none"));
            ApocInitializator encounter = Encounter();
            encounter.Name = "Apoc Initializator";
            encounter.PickedTarget = true;
            encounter.BellumUP = false;
            Assert.That(ApocInitializator.DescribeState(), Does.Contain("picked=True").And.Contain("up=True/False/True/True/True"));
        }

        [Test]
        public void TheRaidEventAsksTheLivingEncounter()
        {
            const string raid = "epic-albion";
            var bosses = (Dictionary<string, GameNPC>)typeof(AutonomousRealmRaid).GetField("Bosses", HiddenStatic)!.GetValue(null)!;
            MethodInfo available = typeof(AutonomousRealmRaid).GetMethod("Available", HiddenStatic)!;
            bosses.TryGetValue(raid, out GameNPC before);
            try
            {
                ApocInitializator encounter = Encounter();
                encounter.Health = encounter.MaxHealth;
                bosses[raid] = encounter;
                Assert.That(available.Invoke(null, [raid]), Is.True, "nobody woke the horsemen");
                encounter.PickedTarget = true;
                Assert.That(available.Invoke(null, [raid]), Is.True, "a raid failed: a horseman still stands");
                encounter.FamesIsUp = encounter.BellumUP = encounter.MorbusUP = encounter.FunusUp = encounter.ApocUP = false;
                Assert.That(available.Invoke(null, [raid]), Is.False, "Apocalypse is dead");
            }
            finally
            {
                if (before == null) bosses.Remove(raid);
                else bosses[raid] = before;
            }
        }

        // ---- Bellum -----------------------------------------------------------------------------------------------------

        [Test]
        public void EachWeaponCallsFourCopiesOnceAndACopyNone()
        {
            var weapon = new WarIncarnateCrush { CurrentRegion = _region, X = 29467, Y = 25235, Z = 19490 };
            weapon.AddToWorld();
            for (int turn = 0; turn < 3; turn++)
                foreach (WarIncarnateCrush each in Live<WarIncarnateCrush>())
                    each.Brain.Think();
            Assert.That(Live<WarIncarnateCrush>(), Has.Length.EqualTo(5));
        }

        // ---- Morbus -----------------------------------------------------------------------------------------------------

        [Test]
        public void MorbusFightsAgainOnceHisSwarmIsGoneWithoutDying()
        {
            var morbus = Place<TestMorbus, MorbusBrain>();
            var brain = (MorbusBrain)morbus.Brain;
            brain.SpawnSwarm(null);
            Assert.That(Live<MorbusSwarm>(), Has.Length.GreaterThanOrEqualTo(6));
            brain.Think();
            Assert.That(brain.IsBug, Is.True);
            foreach (MorbusSwarm bug in Live<MorbusSwarm>()) bug.RemoveFromWorld();
            brain.Think();
            Assert.That(brain.IsBug, Is.False);
            Assert.That(brain.spawn_swarm, Is.True, "and his next swarm is on its way");
        }

        [Test]
        public void MorbussResetTakesHisSwarmAwayAtAnyDistance()
        {
            var morbus = Place<TestMorbus, MorbusBrain>();
            var brain = (MorbusBrain)morbus.Brain;
            brain.SpawnSwarm(null);
            Live<MorbusSwarm>()[0].X += 6_000;
            morbus.Fighting = false;
            brain.Think();
            Assert.That(Live<MorbusSwarm>(), Is.Empty);
            Assert.That(morbus.SwarmAlive(), Is.False);
        }

        [Test]
        public void ASwarmStillDueAtAWipeDoesNotCome()
        {
            var morbus = Place<TestMorbus, MorbusBrain>();
            var brain = (MorbusBrain)morbus.Brain;
            brain.Think();
            Assert.That(brain.spawn_swarm, Is.True, "the timer runs");
            morbus.Fighting = false;
            brain.Think();
            brain.SpawnSwarm(null); // the timer ends after the reset
            Assert.That(Live<MorbusSwarm>(), Is.Empty);
            Assert.That(brain.spawn_swarm, Is.False, "the next fight starts its own timer");
        }

        [Test]
        public void OneMorbussSwarmDoesNotTurnAnotherIntoABug()
        {
            var one = Place<TestMorbus, MorbusBrain>();
            var two = Place<TestMorbus, MorbusBrain>();
            ((MorbusBrain)one.Brain).SpawnSwarm(null);
            one.Brain.Think();
            two.Brain.Think();
            Assert.That(((MorbusBrain)one.Brain).IsBug, Is.True);
            Assert.That(((MorbusBrain)two.Brain).IsBug, Is.False);
            Assert.That(two.SwarmAlive(), Is.False);
        }

        // ---- Soul Reckoner ----------------------------------------------------------------------------------------------

        [Test]
        public void TheSoulReckonerHealsAFifthForAKill()
        {
            var reckoner = Place<TestReckoner, SoulReckonerBrain>();
            reckoner.Health = 50_000;
            reckoner.EnemyKilled(ARaider());
            Assert.That(reckoner.Health, Is.EqualTo(70_000));
            reckoner.EnemyKilled(ARaider());
            reckoner.EnemyKilled(ARaider());
            Assert.That(reckoner.Health, Is.EqualTo(100_000), "never above his full health");
        }

        [Test]
        public void ADeadSoulReckonerDoesNotHealForALateKill()
        {
            var reckoner = Place<TestReckoner, SoulReckonerBrain>();
            reckoner.Health = 0;
            reckoner.EnemyKilled(ARaider());
            Assert.That(reckoner.Health, Is.Zero);
        }

        [Test]
        public void EverySoulReckonerComesWithHisOwnSouls()
        {
            foreach (int expected in new[] { 1, 2 })
            {
                var reckoner = new TestReckoner { CurrentRegion = _region, X = 28472, Y = 35857, Z = 15370 };
                int before = Live<ReckonedSoul>().Length;
                Assert.That(reckoner.AddToWorld(), Is.True);
                Assert.That(Live<ReckonedSoul>().Length - before, Is.GreaterThanOrEqualTo(4), $"reckoner {expected}");
            }
        }

        [Test]
        public void OneSoulReckonerOutOfHisRoomLeavesAnotherVulnerable()
        {
            var inside = Place<TestReckoner, SoulReckonerBrain>(28472, 35857, 15370);
            var outside = Place<TestReckoner, SoulReckonerBrain>(28472 + 3_000, 35857, 15370);
            foreach (var reckoner in new[] { inside, outside })
            {
                reckoner.Health = 50_000;
                ((SoulReckonerBrain)reckoner.Brain).AwayFromRoom();
            }
            foreach (var reckoner in new[] { inside, outside })
                reckoner.TakeDamage(ARaider(), eDamageType.Slash, 100, 0);
            Assert.That(inside.Health, Is.EqualTo(49_900));
            Assert.That(outside.Health, Is.EqualTo(50_000));
        }
    }
}
