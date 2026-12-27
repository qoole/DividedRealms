using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using DOL.AI.Brain;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// Easmarach's panic (EasmarachBrain): at 30% health he circles the lake for about 15 s, fights at his spawn for about
    /// 15 s, and does it again. The clock, his thinking, his lap and his movement are stepped by hand in an empty test region.
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossEasmarachPanic
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly PropertyInfo Clock = typeof(GameLoop).GetProperty(nameof(GameLoop.GameLoopTime));
        private static readonly Point3D Spawn = new(37918, 50523, 9865);
        private static readonly Array Calculators = (Array)typeof(GameLiving).GetField("m_propertyCalc", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
        private Array _oldCalculators;
        private EpicTestServerScope _server;
        private PetTestLanguageScope _language;
        private Region _region;
        private long _oldTime;

        public sealed class TestEasmarach : Easmarach
        {
            public bool Stuck;
            public Vector3? MovedTo;
            public override void StartAttack(GameObject target) { }
            public override void WalkTo(Vector3 target, short speed) { if (!Stuck) base.WalkTo(target, speed); }
            public override void PathTo(Vector3 target, short speed) { if (!Stuck) base.PathTo(target, speed); }
            public override bool MoveInRegion(ushort regionID, int x, int y, int z, ushort heading)
            {
                MovedTo = new Vector3(x, y, z);
                X = x; Y = y; Z = z;
                movementComponent.ForceUpdatePosition();
                return true;
            }
        }
        public sealed class Raider : GameNPC
        {
            public override eRealm Realm { get => eRealm.Albion; set { } }
            // Stands for a raider: a monster fights another plain NPC only when one of them is confused.
            public Raider() => IsConfused = true;
        }

        [SetUp]
        public void SetUp()
        {
            DOL.Logging.LoggerManager.InitializeWithExplicitLibrary(null, DOL.Logging.LogLibrary.None);
            _oldTime = GameLoop.GameLoopTime;
            _oldCalculators = (Array)Calculators!.Clone();
            GameLiving.LoadCalculators();
            _server = new EpicTestServerScope();
            _language = new PetTestLanguageScope();
            _region = new Region(new RegionData { Id = 62, Name = "Lake test", Description = "Lake test", Mobs = [] });
            _region.Zones.Add(new Zone(_region, 62, "Lake test", 0, 0, 65536, 65536, 62, false, 0, false, 0, 0, 0, 0, 0));
            Clock.SetValue(null, 1_000_000L);
        }

        [TearDown]
        public void TearDown()
        {
            Clock.SetValue(null, _oldTime);
            Array.Copy(_oldCalculators, Calculators!, _oldCalculators.Length);
            _language.Dispose();
            _server.Dispose();
        }

        private T Npc<T>(int x, int y, int z) where T : GameNPC, new()
        {
            var npc = new T { X = x, Y = y, Z = z, CurrentRegion = _region, Level = 81, MaxSpeedBase = 280 };
            npc.movementComponent.ForceUpdatePosition();
            npc.SpawnPoint = new Point3D(Spawn.X, Spawn.Y, Spawn.Z);
            npc.ObjectState = GameObject.eObjectState.Active;
            npc.Health = npc.MaxHealth;
            return npc;
        }

        private (TestEasmarach Boss, EasmarachBrain Brain) Fight(int healthPercent, int x = 37918, int y = 50523)
        {
            var boss = Npc<TestEasmarach>(x, y, 9865);
            var brain = new EasmarachBrain { AggroLevel = 0 };
            boss.SetOwnBrain(brain);
            boss.Health = boss.MaxHealth * healthPercent / 100;
            brain.AddToAggroList(Npc<Raider>(37_900, 50_400, 9_865), 100);
            return (boss, brain);
        }

        private static void Step(TestEasmarach boss, EasmarachBrain brain, int milliseconds, Action each = null)
        {
            var lap = typeof(EasmarachBrain).GetMethod("CircleTheLake", Hidden)!;
            for (int ms = 0; ms < milliseconds; ms += 50)
            {
                if (ms % 250 == 0) lap.Invoke(brain, [null]);
                boss.movementComponent.Tick();
                Clock.SetValue(null, GameLoop.GameLoopTime + 50);
                each?.Invoke();
            }
        }

        private static void Hit(EasmarachBrain brain, TestEasmarach boss, GameNPC raider) => brain.AddToAggroList(raider, 100);

        [Test]
        public void AtThirtyPercentHeCirclesTheLakeAndIsBackAtHisSpawnAboutFifteenSecondsLater()
        {
            var (boss, brain) = Fight(31);
            brain.Think();
            Assert.That(brain.IsCircling, Is.False);
            boss.Health = boss.MaxHealth * 20 / 100; // a wounded monster is slow: not on his lap
            int health = boss.Health;
            brain.Think();
            Assert.That((brain.IsCircling, brain.HasAggro, boss.TargetObject), Is.EqualTo((true, false, (GameObject)null)));

            double farthest = 0;
            int swimming = 0;
            long began = GameLoop.GameLoopTime;
            for (int s = 0; s < 40 && brain.IsCircling; s++)
                Step(boss, brain, 1_000, () =>
                {
                    farthest = Math.Max(farthest, boss.GetDistanceTo(Spawn));
                    if (brain.IsCircling && boss.IsMoving) swimming++;
                });
            Assert.That(brain.IsCircling, Is.False);
            Assert.That(GameLoop.GameLoopTime - began, Is.InRange(12_000, 18_000));
            Assert.That(swimming * 50, Is.GreaterThan(12_000), "he does not stop on the way");
            Assert.That(farthest, Is.InRange(1_200, 1_350), "right across the lake, never out of a caster's reach from his spawn");
            Assert.That(boss.GetDistanceTo(Spawn), Is.LessThan(100));
            Assert.That(boss.Health, Is.EqualTo(health), "his script heals nothing");
            Assert.That(boss.MovedTo, Is.Null, "he swam");
        }

        [Test]
        public void HeFightsFifteenSecondsThenPanicsAgain()
        {
            var (boss, brain) = Fight(30);
            var raider = Npc<Raider>(37_900, 50_400, 9_865);
            brain.Think();
            for (int s = 0; s < 40 && brain.IsCircling; s++) Step(boss, brain, 1_000);
            Hit(brain, boss, raider);
            brain.Think();
            Assert.That((brain.IsCircling, brain.HasAggro), Is.EqualTo((false, true)), "he fights again");
            Clock.SetValue(null, GameLoop.GameLoopTime + 13_000);
            brain.Think();
            Assert.That(brain.IsCircling, Is.False);
            Clock.SetValue(null, GameLoop.GameLoopTime + 2_000);
            Hit(brain, boss, raider);
            brain.Think();
            Assert.That(brain.IsCircling, Is.True, "again and again");
        }

        [Test]
        public void WhateverHoldsHimUpHeEndsAtHisSpawn()
        {
            var (boss, brain) = Fight(30, 39_000, 50_523);
            boss.Stuck = true;
            brain.Think();
            Step(boss, brain, 39_000);
            Assert.That(brain.IsCircling, Is.True);
            Step(boss, brain, 2_000);
            Assert.That((brain.IsCircling, boss.MovedTo), Is.EqualTo((false, (Vector3?)new Vector3(Spawn.X, Spawn.Y, Spawn.Z))));
        }

        [Test]
        public void ALapEndsWhenHeIsRemovedOrComesBackWithANewBrain()
        {
            var lap = typeof(EasmarachBrain).GetMethod("CircleTheLake", Hidden)!;
            var (boss, brain) = Fight(30);
            brain.Think();
            Assert.That(lap.Invoke(brain, [null]), Is.Positive);
            boss.ObjectState = GameObject.eObjectState.Inactive;
            Assert.That(lap.Invoke(brain, [null]), Is.Zero);
            boss.ObjectState = GameObject.eObjectState.Active;
            boss.SetOwnBrain(new EasmarachBrain());
            Assert.That(lap.Invoke(brain, [null]), Is.Zero);
        }

        [Test]
        public void HisPanicIsHisOwnAndNeedsAFight()
        {
            var (_, brain) = Fight(30);
            var (_, other) = Fight(100);
            brain.Think();
            other.Think();
            Assert.That((brain.IsCircling, other.IsCircling), Is.EqualTo((true, false)));
            var (_, alone) = Fight(30);
            alone.ClearAggroList();
            alone.Think();
            Assert.That(alone.IsCircling, Is.False, "the raid is gone");
        }
    }
}
