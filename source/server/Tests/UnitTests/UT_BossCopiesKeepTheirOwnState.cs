using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.Movement;
using DOL.GS.PropertyCalc;
using DOL.GS.ServerProperties;
using DOL.Logging;
using NUnit.Framework;
using T = DOL.GS.EpicEncounterTactics;

namespace DOL.UnitTests
{
    /// <summary>
    /// Two copies of a boss, or the same boss after a respawn, must not share flags, picked targets or adds. The bosses
    /// are spawned in a test region; no world tick runs, so the tests call the scripts' timer callbacks themselves.
    /// State is read by name because the old scripts kept it in static members: the tests also run against those.
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossCopiesKeepTheirOwnState
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic |
                                         BindingFlags.FlattenHierarchy;
        private const ushort Galladoria = 191;

        private sealed class Server : GameServer
        {
            protected override DOL.GS.ServerRules.IServerRules ServerRulesImpl => new DOL.GS.ServerRules.NormalServerRules();
            public void SetUpNpcs()
            {
                m_database = DispatchProxy.Create<IObjectDatabase, EmptyDatabase>();
                NpcManager = new NpcManager(this);
            }
        }

        /// <summary>Finds nothing and keeps nothing: a boss saves itself when it spawns.</summary>
        public class EmptyDatabase : UT_UnobservedConcentration.EmptyReads
        {
            protected override object Invoke(MethodInfo method, object[] args) =>
                method.Name is nameof(IObjectDatabase.AddObject) or nameof(IObjectDatabase.SaveObject) ? true : base.Invoke(method, args);
        }

        public sealed class Bot : GameBot
        {
            private Bot() : base((OfflineWorldBotRecord)null) { }
            public bool Dead;
            public override bool IsAlive => !Dead;
            public override byte Level { get => 50; set { } }
            public override eRealm Realm { get => eRealm.Hibernia; set { } }
            public override ICharacterClass CharacterClass => new DOL.GS.PlayerClass.ClassWarrior();
            public override bool IsCasting => false;
            public override void StopMoving() { }
            public override void TakeDamage(AttackData ad) { }
        }

        private static readonly IPropertyCalculator[] Calculators =
            (IPropertyCalculator[])typeof(GameLiving).GetField("m_propertyCalc", Any)!.GetValue(null);

        private GameServer _previousServer;
        private IPropertyCalculator[] _previousCalculators;
        private short _previousCon;
        private bool _previousFlight, _previousHeal;
        private Dictionary<ushort, Region> _previousRegions;
        private Region _region;
        private Zone _zone;
        private ushort _nextId;

        [OneTimeSetUp]
        public void InitializeLogging() => LoggerManager.InitializeWithExplicitLibrary(null, LogLibrary.None);

        [SetUp]
        public void SetUp()
        {
            _previousServer = GameServer.Instance;
            var server = (Server)RuntimeHelpers.GetUninitializedObject(typeof(Server));
            GameServer.LoadTestDouble(server);
            server.SetUpNpcs();
            _previousCalculators = (IPropertyCalculator[])Calculators.Clone();
            _previousCon = Properties.MOB_AUTOSET_CON_BASE;
            _previousFlight = EpicEncounterMechanics.AllowFairyFlight;
            _previousHeal = EpicEncounterMechanics.AllowBeathaHealsXaga;
            for (int i = 0; i < Calculators.Length; i++)
                Calculators[i] ??= new PropertyCalculator(); // a missing one writes an error, and the log may not be there in a test run
            Calculators[(int)eProperty.MaxHealth] = new MaxHealthCalculator();
            Calculators[(int)eProperty.MaxSpeed] = new MaxSpeedCalculator();
            Properties.MOB_AUTOSET_CON_BASE = 30;
            _previousRegions = WorldMgr.Regions.ToDictionary(r => r.Key, r => r.Value);
            _nextId = 30_000;
            UseRegion(Galladoria);
            EpicEncounterMechanics.ResetPerEncounter();
            EncounterSignals.ClearAll();
        }

        [TearDown]
        public void TearDown()
        {
            WorldMgr.Regions.Clear();
            foreach (var (id, region) in _previousRegions)
                WorldMgr.Regions.Add(id, region);
            _previousCalculators.CopyTo(Calculators, 0);
            Properties.MOB_AUTOSET_CON_BASE = _previousCon;
            EpicEncounterMechanics.AllowFairyFlight = _previousFlight;
            EpicEncounterMechanics.AllowBeathaHealsXaga = _previousHeal;
            EpicEncounterMechanics.ResetPerEncounter();
            EncounterSignals.ClearAll();
            GameServer.LoadTestDouble(_previousServer);
        }

        // ---- helpers -------------------------------------------------------------------------------------------------

        private void UseRegion(ushort id)
        {
            _region = new Region(new RegionData { Id = id, Name = "Copies test", Description = "Copies test", Mobs = [] });
            _zone = new Zone(_region, id, "Copies test", 0, 0, 65536, 65536, id, false, 0, false, 0, 0, 0, 0, 0);
            _region.Zones.Add(_zone);
            WorldMgr.Regions.Clear();
            WorldMgr.Regions.Add(id, _region);
        }

        private TNpc Spawn<TNpc>(int x, int y, int z) where TNpc : GameNPC, new()
        {
            var npc = new TNpc { Name = typeof(TNpc).Name, Level = 70, CurrentRegion = _region, X = x, Y = y, Z = z };
            Assert.That(npc.AddToWorld(), Is.True, typeof(TNpc).Name + " spawns");
            FileAll();
            return npc;
        }

        /// <summary>Files new actors in their subzones (what ZoneService does on a tick), so that radius searches find them.</summary>
        private void FileAll()
        {
            foreach (GameNPC npc in Live<GameNPC>())
                if (npc.SubZoneObject.DestinationSubZone != null && npc.SubZoneObject.CurrentSubZone == null)
                    File(npc);
        }

        private void File(GameObject obj)
        {
            SubZoneObject sub = obj.SubZoneObject;
            sub.DestinationSubZone.AddObject(sub.Node);
            _zone.OnObjectAddedToZone();
            sub.OnSubZoneRelocation();
        }

        private Bot Raider(int x, int y, int z)
        {
            var bot = (Bot)RuntimeHelpers.GetUninitializedObject(typeof(Bot));
            typeof(GameNPC).GetField("m_brains", Any)!.SetValue(bot, new System.Collections.ArrayList());
            typeof(GameLiving).GetField("<TempProperties>k__BackingField", Any)!.SetValue(bot, new PropertyCollection());
            bot.effectListComponent = EffectListComponent.Create(bot);
            bot.CurrentRegion = _region;
            bot.movementComponent = new NpcMovementComponent(bot);
            ((GameLiving)bot).movementComponent = bot.movementComponent;
            bot.X = x; bot.Y = y; bot.Z = z;
            bot.movementComponent.ForceUpdatePosition();
            bot.SpawnPoint = new Point3D(x, y, z);
            bot.ObjectID = _nextId++;
            bot.ObjectState = GameObject.eObjectState.Active;
            typeof(GameBot).GetField("<IsAutonomousWorldBot>k__BackingField", Any)!.SetValue(bot, true);
            bot.Group = new Group(bot); // a grouped level 50 raider: what the scripts count (EpicEncounterActors.CanTrigger)
            bot.SubZoneObject = new SubZoneObject(bot);
            Assert.That(_zone.AddObject(bot), Is.True);
            File(bot);
            return bot;
        }

        private List<TNpc> Live<TNpc>() where TNpc : GameNPC =>
            _region.Objects.OfType<TNpc>().Where(n => n.ObjectState == GameObject.eObjectState.Active && n.IsAlive).ToList();

        /// <summary>What <paramref name="spawn"/> put into the world, by type.</summary>
        private List<GameNPC> New(Action spawn)
        {
            var before = Live<GameNPC>();
            spawn();
            FileAll();
            return Live<GameNPC>().Except(before).ToList();
        }

        private static object Get(object of, string member) =>
            of.GetType().GetField(member, Any) is { } field ? field.GetValue(of) : of.GetType().GetProperty(member, Any)!.GetValue(of);

        private static void Set(object of, string member, object value)
        {
            if (of.GetType().GetField(member, Any) is { } field)
                field.SetValue(of, value);
            else
                of.GetType().GetProperty(member, Any)!.SetValue(of, value);
        }

        private static object Call(object of, string method) =>
            of.GetType().GetMethod(method, Any)!.Invoke(of, of.GetType().GetMethod(method, Any)!.GetParameters().Length == 0 ? [] : [null]);

        // ---- every script's flags and targets ------------------------------------------------------------------------

        [TestCase(typeof(SpindlerBroodmotherBrain), "Spawn_Splinders", "CanCast", "StartCastMezz", "IsTargetTeleported", "RandomTarget", "TeleportTarget")]
        [TestCase(typeof(MyrddraxisBrain), "IsPulled", "CanCast", "CanCast2", "CanCastStun1", "CanCastStun2", "CanCastStun3", "CanCastStun4",
            "CanCastPBAOE1", "CanCastPBAOE2", "CanCastPBAOE3", "StartCastDD", "StartCastDOT", "RandomTarget", "RandomTarget2")]
        [TestCase(typeof(MyrddraxisSecondHeadBrain), "IsPulled1")]
        [TestCase(typeof(MyrddraxisThirdHeadBrain), "IsPulled2")]
        [TestCase(typeof(MyrddraxisFourthHeadBrain), "IsPulled3")]
        [TestCase(typeof(MyrddraxisFifthHeadBrain), "IsPulled4")]
        [TestCase(typeof(BalorEyeBrain), "PickTarget", "Cancast", "RandomTarget")]
        [TestCase(typeof(AroonBrain), "spawn_guardians")]
        [TestCase(typeof(CorpScaithBrain), "switch_target", "Message1")]
        [TestCase(typeof(SpioradScaithBrain), "switch_target", "Message2")]
        [TestCase(typeof(RopadhScaithBrain), "switch_target", "Message3")]
        [TestCase(typeof(DamhnaScaithBrain), "switch_target", "Message4")]
        [TestCase(typeof(FuinneamgScaithBrain), "switch_target", "Message5")]
        [TestCase(typeof(BruScaithBrain), "switch_target", "Message6")]
        [TestCase(typeof(FuarScaithBrain), "switch_target", "Message7")]
        [TestCase(typeof(TaesScaithBrain), "switch_target", "Message8")]
        [TestCase(typeof(ScorScaithBrain), "switch_target", "Message9")]
        [TestCase(typeof(BoligarBrain), "IsTargetTeleported", "TeleportTarget")]
        [TestCase(typeof(MortufoghusBrain), "IsTargetPicked", "RandomTarget")]
        [TestCase(typeof(KrackenschteinBrain), "CanCast", "CanPort", "RandomTarget", "TeleportTarget")]
        [TestCase(typeof(OlcasarGeomancerBrain), "spawnadds", "CanCast2", "StartCastRoot", "CanCastAoeSnare", "RandomTarget2")]
        [TestCase(typeof(OrganicEnergyMechanismBrain), "CanCast", "StartCastDOT", "SpawnFeeder", "RandomTarget")]
        [TestCase(typeof(EyesWatchingYouInitBrain), "RandomTarget")]
        public void WhatOneFightLeavesOnIsNotOnForAnotherCopy(Type brainType, params string[] members)
        {
            object fighting = Activator.CreateInstance(brainType)!, fresh = Activator.CreateInstance(brainType)!;
            Bot raider = Raider(20_000, 20_000, 10_000);
            Assert.Multiple(() =>
            {
                foreach (string member in members)
                {
                    object on = member.Contains("target", StringComparison.OrdinalIgnoreCase) && Get(fighting, member) is not bool ? raider : true;
                    object off = Get(fresh, member);
                    Set(fighting, member, on);
                    try
                    {
                        Assert.That(Get(fighting, member), Is.EqualTo(on), member);
                        Assert.That(Get(fresh, member), Is.EqualTo(off), member + " of the other copy");
                    }
                    finally
                    {
                        Set(fighting, member, off);
                    }
                }
            });
        }

        // ---- the raider a boss picks to move --------------------------------------------------------------------------

        private TBoss BossWithAFighter<TBoss>(out Bot other, int away = 300) where TBoss : GameNPC, new()
        {
            UseRegion(Galladoria); // one boss at a time
            EpicEncounterMechanics.SetFor("AllowDisplacement", typeof(TBoss).Name, true);
            EpicEncounterMechanics.SetFor("AllowBotDisplacement", typeof(TBoss).Name, true);
            var boss = Spawn<TBoss>(20_000, 20_000, 10_000);
            Bot tank = Raider(20_100, 20_000, 10_000);
            other = Raider(20_000 + away, 20_000, 10_000);
            ((StandardMobBrain)boss.Brain).AddToAggroList(tank, 100);
            boss.TargetObject = tank;
            return boss;
        }

        [Test]
        public void ARaiderWhoLeftIsNotPickedForATeleport()
        {
            Assert.Multiple(() =>
            {
                NotPicked(BossWithAFighter<Boligar>(out Bot one, 20_000), "PickTeleportPlayer", one);
                NotPicked(BossWithAFighter<SpindlerBroodmother>(out Bot two, 20_000), "PickTeleportPlayer", two);
                NotPicked(BossWithAFighter<Mortufoghus>(out Bot three, 20_000), "ThrowPlayer", three);
            });

            void NotPicked(GameNPC boss, string pick, Bot left)
            {
                var picked = (List<GameLiving>)Get(boss.Brain, "Port_Enemys");
                picked.Add(left); // from an earlier pick
                Call(boss.Brain, pick);
                Assert.That(picked, Does.Not.Contain(left), boss.Name);
            }
        }

        [Test]
        public void ATargetThatDiesBeforeTheTeleportDoesNotStopTheNextOne()
        {
            Assert.Multiple(() =>
            {
                StillTeleports(BossWithAFighter<Boligar>(out Bot one), one);
                StillTeleports(BossWithAFighter<SpindlerBroodmother>(out Bot two), two);
            });

            void StillTeleports(GameNPC boss, Bot victim)
            {
                Set(boss.Brain, "IsTargetTeleported", true); // his turn started the timer
                Call(boss.Brain, "PickTeleportPlayer");
                Assert.That(Get(boss.Brain, "TeleportTarget"), Is.SameAs(victim), boss.Name);
                victim.Dead = true;
                Call(boss.Brain, "TeleportPlayer");
                Assert.That(Get(boss.Brain, "IsTargetTeleported"), Is.False, boss.Name);
                Assert.That(Get(boss.Brain, "TeleportTarget"), Is.Null, boss.Name);
            }
        }

        // ---- Spindler Broodmother ------------------------------------------------------------------------------------

        [Test]
        public void TwoBroodmothersEachPickTheirOwnSleeper()
        {
            var first = Spawn<SpindlerBroodmother>(10_000, 10_000, 10_000);
            var second = Spawn<SpindlerBroodmother>(30_000, 30_000, 10_000);
            Bot hers = Raider(10_300, 10_000, 10_000), others = Raider(30_300, 30_000, 10_000);
            ((StandardMobBrain)first.Brain).AddToAggroList(hers, 100);
            ((StandardMobBrain)second.Brain).AddToAggroList(others, 100);
            Call(first.Brain, "PickRandomTarget");
            Call(second.Brain, "PickRandomTarget");
            Assert.Multiple(() =>
            {
                Assert.That(Get(first.Brain, "RandomTarget"), Is.SameAs(hers));
                Assert.That(Get(second.Brain, "RandomTarget"), Is.SameAs(others), "the first one's cast doesn't block hers");
            });
        }

        [Test]
        public void ABroodmotherKilledInTheMiddleOfAFightStartsFreshWhenSheRespawns()
        {
            var boss = Spawn<SpindlerBroodmother>(10_000, 10_000, 10_000);
            foreach (string flag in new[] { "Spawn_Splinders", "CanCast", "StartCastMezz", "IsTargetTeleported" })
                Set(boss.Brain, flag, true);
            Assert.That(boss.RemoveFromWorld(), Is.True);
            Assert.That(boss.AddToWorld(), Is.True);
            Assert.Multiple(() =>
            {
                foreach (string flag in new[] { "Spawn_Splinders", "CanCast", "StartCastMezz", "IsTargetTeleported" })
                    Assert.That(Get(boss.Brain, flag), Is.False, flag);
            });
        }

        // ---- Myrddraxis ----------------------------------------------------------------------------------------------

        private static bool IsHead(GameNPC npc) => npc is MyrddraxisSecondHead or MyrddraxisThirdHead or MyrddraxisFourthHead or MyrddraxisFifthHead;

        [Test]
        public void MyrddraxisGrowsBackOnlyTheHeadThatIsGone()
        {
            var boss = Spawn<Myrddraxis>(32_302, 32_221, 15_635);
            var heads = Live<GameNPC>().Where(IsHead).ToList();
            Assert.That(heads.Select(h => h.GetType()), Is.Unique.And.Exactly(4).Items);
            GameNPC lost = heads.Single(h => h is MyrddraxisThirdHead);
            lost.RemoveFromWorld(); // gone without a death: no count goes down
            ((StandardMobBrain)boss.Brain).AggroLevel = 0;
            boss.Brain.Think(); // nobody fights her: she resets
            var after = Live<GameNPC>().Where(IsHead).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(after.Select(h => h.GetType()), Is.Unique.And.Exactly(4).Items, "four heads again, no double");
                Assert.That(after.Intersect(heads).Count(), Is.EqualTo(3), "the living ones stay");
            });
        }

        [Test]
        public void MyrddraxisHasFourHeadsAfterSheIsTakenOutAndPutBack()
        {
            var boss = Spawn<Myrddraxis>(32_302, 32_221, 15_635);
            boss.RemoveFromWorld();
            Assert.That(boss.AddToWorld(), Is.True);
            Assert.That(Live<GameNPC>().Count(IsHead), Is.EqualTo(4), "her living heads are not doubled");
        }

        // ---- Balor ---------------------------------------------------------------------------------------------------

        [Test]
        public void BalorSpawnsANewEyeOnceTheOldOneIsReallyGone()
        {
            UseRegion(190);
            var balor = Spawn<Balor>(32_032, 31_048, 15_984);
            GameNPC eye = New(() => Call(balor.Brain, "SpawnEyeOfBalor")).Single();
            Assert.That(New(() => Call(balor.Brain, "SpawnEyeOfBalor")), Is.Empty, "one eye at a time");
            eye.RemoveFromWorld(); // gone without a death: the old count never went down
            Assert.That(New(() => Call(balor.Brain, "SpawnEyeOfBalor")).Single(), Is.InstanceOf<BalorEye>());
        }

        [Test]
        public void EachBalorHasHisEyeAndItsRaiderRunsFromTheRightOne()
        {
            UseRegion(190);
            var near = Spawn<Balor>(10_000, 10_000, 10_000);
            var far = Spawn<Balor>(30_000, 30_000, 10_000);
            Bot nearRaider = Raider(10_300, 10_000, 10_000), farRaider = Raider(30_300, 30_000, 10_000);
            GameNPC nearEye = New(() => Call(near.Brain, "SpawnEyeOfBalor")).Single();
            var spawned = New(() => Call(far.Brain, "SpawnEyeOfBalor"));
            Assert.That(spawned, Has.Count.EqualTo(1), "the other Balor's eye doesn't stop his");
            GameNPC farEye = spawned[0];
            Call(nearEye.Brain, "PickRandomTarget");
            Call(farEye.Brain, "PickRandomTarget");
            Assert.That(Get(nearEye.Brain, "RandomTarget"), Is.SameAs(nearRaider), "the second eye's pick doesn't replace the first one's");

            var live = new List<GameNPC> { far, farEye, near, nearEye };
            var advice = T.DungeonAdvice(new(nearRaider, near, live, 0, false, 1_000, (int)eCharacterClass.Warrior));
            Assert.That(advice?.Action, Is.EqualTo(T.BotAction.Reposition));
            Assert.That(nearEye.GetDistanceTo(new Point3D((int)advice.Value.StandAt.Value.X, (int)advice.Value.StandAt.Value.Y, nearEye.Z)),
                Is.EqualTo(T.BalorEyeOutrun).Within(5), "away from the eye that looks at it");
            Assert.That(T.DungeonAdvice(new(farRaider, far, new List<GameNPC> { far, near, nearEye }, 0, false, 1_000, (int)eCharacterClass.Warrior)),
                Is.Null, "an eye that looks at somebody else is no reason to run");
        }

        // ---- Aroon ---------------------------------------------------------------------------------------------------

        [Test]
        public void AScaithsDeathOpensOnlyItsOwnAroon()
        {
            var first = Spawn<Aroon>(10_000, 10_000, 10_000);
            var second = Spawn<Aroon>(11_000, 10_000, 10_000);
            var firsts = New(() => Call(first.Brain, "SpawnGuardians"));
            var seconds = New(() => Call(second.Brain, "SpawnGuardians"));
            Assert.That(firsts, Has.Count.EqualTo(9));
            Assert.That(seconds, Has.Count.EqualTo(9));

            for (int i = 0; i < 9; i++)
            {
                GameNPC scaith = firsts.Single(s => s.GetType() == ScaithOrder[i]);
                scaith.ProcessDeath(null);
                Assert.That(Get(first, "DeadInOrder"), Is.EqualTo(Enumerable.Range(0, 9).Select(n => n <= i)), ScaithOrder[i].Name);
                Assert.That(Get(second, "DeadInOrder"), Is.All.False, ScaithOrder[i].Name + " of the first Aroon");
            }
        }

        private static readonly Type[] ScaithOrder =
        [
            typeof(CorpScaith), typeof(SpioradScaith), typeof(RopadhScaith), typeof(DamhnaScaith), typeof(FuinneamgScaith),
            typeof(BruScaith), typeof(FuarScaith), typeof(TaesScaith), typeof(ScorScaith)
        ];

        // ---- Boligar -------------------------------------------------------------------------------------------------

        [Test]
        public void BoligarsThrowWithNobodyPickedDoesNothing()
        {
            var boss = Spawn<Boligar>(10_000, 10_000, 10_000);
            Set(boss.Brain, "TeleportTarget", null); // a reset within the 3 seconds after the pick
            Assert.That(() => Call(boss.Brain, "TeleportPlayer"), Throws.Nothing, "an exception in a timer removes him from the world");
        }

        // ---- Xaga and her fairies ------------------------------------------------------------------------------------

        private (Xaga Xaga, GameNPC Tine, GameNPC Beatha) SpawnXaga(int x)
        {
            Xaga xaga = null;
            var spawned = New(() => xaga = Spawn<Xaga>(x, 54_975, 12_949));
            Assert.That(spawned, Has.Count.EqualTo(3), "she brings both her fairies");
            return (xaga, spawned.Single(n => n is Tine), spawned.Single(n => n is Beatha));
        }

        [Test]
        public void EachXagaHasHerOwnFairiesAndTakesOnlyThoseWithHer()
        {
            var first = SpawnXaga(27_397);
            var second = SpawnXaga(28_397);
            Bot raider = Raider(27_500, 54_975, 12_949);
            ((StandardMobBrain)first.Xaga.Brain).AddToAggroList(raider, 100);
            first.Xaga.Brain.OnAttacked(raider);
            Assert.Multiple(() =>
            {
                Assert.That(HasAggro(first.Tine) && HasAggro(first.Beatha), Is.True, "her fairies come along");
                Assert.That(HasAggro(second.Tine) || HasAggro(second.Beatha), Is.False, "the other Xaga's stay");
            });
            first.Xaga.ProcessDeath(null);
            Assert.Multiple(() =>
            {
                Assert.That(first.Tine.IsAlive || first.Beatha.IsAlive, Is.False);
                Assert.That(second.Tine.IsAlive && second.Beatha.IsAlive, Is.True);
            });
        }

        private static bool HasAggro(GameNPC npc) => ((StandardMobBrain)npc.Brain).HasAggro;

        [Test]
        public void AFairyThatIsGoneComesBackWithHerXaga()
        {
            var room = SpawnXaga(27_397);
            room.Tine.RemoveFromWorld(); // gone without a death
            room.Xaga.RemoveFromWorld();
            var spawned = New(() => room.Xaga.AddToWorld()).Where(n => n != room.Xaga).ToList();
            Assert.That(spawned.Single(), Is.InstanceOf<Tine>(), "Tine is new; Beatha was still there");
        }

        [Test]
        public void BeathaHealsHerOwnXagaAtAnyDistance()
        {
            EpicEncounterMechanics.AllowBeathaHealsXaga = true;
            var first = SpawnXaga(27_397);
            var second = SpawnXaga(50_000); // her fairies start in the first one's room
            Bot raider = Raider(27_400, 54_900, 12_949);
            first.Xaga.Health = second.Xaga.Health = 10_000;
            second.Beatha.DealDamage(new AttackData { Attacker = second.Beatha, Target = raider, Damage = 100 });
            Assert.Multiple(() =>
            {
                Assert.That(second.Xaga.Health, Is.EqualTo(10_200), "her own, 22,000 away");
                Assert.That(first.Xaga.Health, Is.EqualTo(10_000), "not the one beside her");
            });
            EpicEncounterMechanics.AllowBeathaHealsXaga = false;
            second.Beatha.DealDamage(new AttackData { Attacker = second.Beatha, Target = raider, Damage = 100 });
            Assert.That(second.Xaga.Health, Is.EqualTo(10_200), "switched off");
        }

        [Test]
        public void TheFairiesFlyALowLoopAndHoldStillInAFight()
        {
            EpicEncounterMechanics.AllowFairyFlight = false;
            var room = SpawnXaga(27_397);
            Check(room.Tine, [(27168, 54598, 13023), (27597, 54579, 13008), (27606, 55086, 13055), (27208, 55133, 13067)]);
            Check(room.Beatha, [(27572, 54473, 12991), (27183, 54530, 13017), (27213, 55106, 13052), (27581, 55079, 13041)]);

            void Check(GameNPC fairy, (int, int, int)[] corners)
            {
                PathPoint point = MovementMgr.FindFirstPathPoint(fairy.CurrentPathPoint);
                Assert.That(point.Type, Is.EqualTo(EPathType.Loop));
                var points = new List<(int, int, int)>();
                for (; point != null; point = point.Next)
                    points.Add((point.X, point.Y, point.Z));
                Assert.That(points, Is.EqualTo(corners));

                for (int i = 0; i < 3; i++)
                    fairy.Brain.Think();
                Assert.That(fairy.IsMovingOnPath, Is.True, "nobody fights: she flies her round");
                Bot raider = Raider(27_400, 54_900, 12_949);
                ((StandardMobBrain)fairy.Brain).AddToAggroList(raider, 100);
                fairy.Brain.Think();
                fairy.Brain.Think();
                Assert.That(fairy.IsMoving, Is.False, "in a fight she holds still for the melee");
                EpicEncounterMechanics.AllowFairyFlight = true;
                fairy.Brain.Think();
                Assert.That(fairy.IsMovingOnPath, Is.True, "the original: she circles even while fought");
                EpicEncounterMechanics.AllowFairyFlight = false;
                raider.ObjectState = GameObject.eObjectState.Deleted;
                ((StandardMobBrain)fairy.Brain).ClearAggroList();
            }
        }

        [Test]
        public void AFairySummonedAloneIsHarmlessToRun()
        {
            EpicEncounterMechanics.AllowBeathaHealsXaga = true;
            var beatha = Spawn<Beatha>(27_614, 54_866, 13_018);
            Bot raider = Raider(27_700, 54_866, 13_018);
            Assert.That(() =>
            {
                beatha.Brain.OnAttacked(raider);
                beatha.DealDamage(new AttackData { Attacker = beatha, Target = raider, Damage = 100 });
            }, Throws.Nothing);
        }
    }

    internal static class BossBrainTestCalls
    {
        /// <summary>The hit that makes a boss call her friends.</summary>
        public static void OnAttacked(this DOL.AI.ABrain brain, GameLiving attacker) =>
            ((StandardMobBrain)brain).OnAttackedByEnemy(new AttackData { Attacker = attacker, Target = brain.Body, Damage = 100, AttackResult = eAttackResult.HitUnstyled });
    }
}
