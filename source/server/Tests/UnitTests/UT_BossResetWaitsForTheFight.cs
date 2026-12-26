using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.Movement;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// A boss whose hate list is empty for a moment must not go back to full health while the raid still fights it
    /// (EpicEncounterMechanics.FightIsOver). Runs one Think of each brain with nobody on its hate list.
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossResetWaitsForTheFight
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private EpicTestServerScope _server;
        private Region _region;

        public sealed class Boss : GameNPC
        {
            public bool Fighting;
            public int Heals;
            public override bool IsAlive => true;
            public override int MaxHealth => 1000;
            public override int Health { get => 300; set { if (value == MaxHealth) Heals++; } }
            public override bool InCombat => Fighting;
            public override bool InCombatInLast(int milliseconds) => Fighting;
            public override bool IsCasting => false;
            public override void ReturnToSpawnPoint(short speed) { }
        }

        [SetUp]
        public void SetUp()
        {
            _server = new EpicTestServerScope();
            _region = new Region(new RegionData { Id = 62, Name = "Reset test", Description = "Reset test", Mobs = [] });
            _region.Zones.Add(new Zone(_region, 62, "Reset test", 0, 0, 65536, 65536, 62, false, 0, false, 0, 0, 0, 0, 0));
        }

        [TearDown]
        public void TearDown() => _server.Dispose();

        [TestCase(typeof(AidonTheArchwizardBrain))]
        [TestCase(typeof(BalorBrain))]
        [TestCase(typeof(BechardBrain))]
        [TestCase(typeof(BoligarBrain))]
        [TestCase(typeof(GlacierGiantBrain))]
        [TestCase(typeof(IarnvidiurBrain))]
        [TestCase(typeof(KrackenschteinBrain))]
        [TestCase(typeof(MistressRunesBrain))]
        [TestCase(typeof(MorgusUrgalorgBrain))]
        [TestCase(typeof(MortufoghusBrain))]
        [TestCase(typeof(MyrddraxisBrain))]
        [TestCase(typeof(MyrddraxisSecondHeadBrain))]
        [TestCase(typeof(MyrddraxisThirdHeadBrain))]
        [TestCase(typeof(MyrddraxisFourthHeadBrain))]
        [TestCase(typeof(MyrddraxisFifthHeadBrain))]
        [TestCase(typeof(NosdodenBrain))]
        [TestCase(typeof(OrshomBrain))]
        [TestCase(typeof(OrylleBrain))]
        [TestCase(typeof(ScurceolHyrdeBrain))]
        [TestCase(typeof(SilchardeBrain))]
        [TestCase(typeof(SpiritmasterArosBrain))]
        [TestCase(typeof(SyssroRuthlessBrain))]
        [TestCase(typeof(XanxicarBrain))]
        public void HealsOnlyOnceTheFightIsOver(Type brainType)
        {
            Assert.Multiple(() =>
            {
                Assert.That(HealsInOneThink(brainType, fighting: true), Is.Zero, "still being fought");
                Assert.That(HealsInOneThink(brainType, fighting: false), Is.Positive, "the raid is gone");
            });
        }

        private int HealsInOneThink(Type brainType, bool fighting)
        {
            Boss boss = (Boss)RuntimeHelpers.GetUninitializedObject(typeof(Boss));
            typeof(GameNPC).GetField("m_brains", Hidden)!.SetValue(boss, new ArrayList());
            typeof(GameLiving).GetField("<TempProperties>k__BackingField", Hidden)!.SetValue(boss, new PropertyCollection());
            boss.effectListComponent = EffectListComponent.Create(boss);
            boss.CurrentRegion = _region;
            boss.movementComponent = new NpcMovementComponent(boss);
            ((GameLiving)boss).movementComponent = boss.movementComponent;
            boss.SpawnPoint = new Point3D(1000, 1000, 0);
            typeof(GameNPC).GetField("m_spells", Hidden)!.SetValue(boss, new List<Spell>());
            boss.Fighting = fighting;
            StandardMobBrain brain = (StandardMobBrain)Activator.CreateInstance(brainType)!;
            brain.AggroLevel = 0; // nobody comes near
            brain.Body = boss;
            brain.Think();
            return boss.Heals;
        }
    }
}
