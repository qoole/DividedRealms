using System;
using DOL.AI.Brain;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// Midgard's bosses keep their pull, their picks and their timers to themselves: a second copy fights its own fight, and a
    /// respawned one starts fresh. As shared state, the first copy's pick was the second one's target too.
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossOwnState : MidgardBossFixture
    {
        private T Fighting<T>(Region region, out Bot raider, out Bot other) where T : StandardMobBrain =>
            (T)Fighting(typeof(T), region, out raider, out other);

        /// <summary>A boss with this brain in a fight with <paramref name="raider"/>; <paramref name="other"/> stands by.</summary>
        private StandardMobBrain Fighting(Type brainType, Region region, out Bot raider, out Bot other)
        {
            StandardMobBrain brain = Give(Put<Boss>(region, 20_000, 20_000, 1_000), (StandardMobBrain)Activator.CreateInstance(brainType)!);
            raider = Raider(region, 20_200, 20_000, 1_000);
            other = Raider(region, 20_400, 20_000, 1_000);
            Fight(brain, raider);
            return brain;
        }

        [TestCase(typeof(GuthlacBrain), "PickRandomTarget", "RandomTarget2", "CastRoot")]
        [TestCase(typeof(NosdodenBrain), "PickRandomTarget", "RandomTarget", "CastDD")]
        [TestCase(typeof(NosdodenBrain), "PickRandomTarget2", "RandomTarget2", "CastDOT")]
        [TestCase(typeof(MistressRunesBrain), "PickRandomTarget", "RandomTarget", null)]
        [TestCase(typeof(SpiritmasterArosBrain), "PickDebuffTarget", "DebuffTarget", null)]
        [TestCase(typeof(IarnvidiurBrain), "PickTeleportPlayer", "TeleportTarget", null)]
        [TestCase(typeof(IarnvidiurBrain), "PickPlayerToDD", "RandomTarget", null)]
        [TestCase(typeof(SteinvorBrain), "PickPlayer", "RandomTarget", null)]
        public void TwoCopiesEachPickARaiderOfTheirOwnFight(Type brainType, string pick, string target, string cast)
        {
            var first = Fighting(brainType, Glacier, out _, out _);
            var second = Fighting(brainType, Elsewhere, out _, out _);

            Timer(first, pick);
            Timer(second, pick);

            Assert.Multiple(() =>
            {
                Assert.That(((GameLiving)Read(first, target))?.CurrentRegion, Is.SameAs(Glacier), "the first one's raider");
                Assert.That(((GameLiving)Read(second, target))?.CurrentRegion, Is.SameAs(Elsewhere), "the second one's raider");
            });

            if (cast == null) return;
            Boss body = (Boss)second.Body;
            body.CastAt.Clear();
            Timer(second, cast);
            Assert.That(body.CastAt, Is.Not.Empty.And.All.SameAs(Read(second, target)));
        }

        [TestCase(typeof(BirghirBrain), typeof(GuthlacBrain))]
        [TestCase(typeof(GuthlacBrain), typeof(BirghirBrain))]
        [TestCase(typeof(SteinvorBrain), typeof(SkufBrain))]
        [TestCase(typeof(SkufBrain), typeof(SteinvorBrain))]
        public void EveryPullBringsTheOtherOneOfThePair(Type pulled, Type partner)
        {
            foreach (Region region in new[] { Glacier, Elsewhere })
            {
                var brain = Fighting(pulled, region, out Bot raider, out _);
                var helper = Give(Put<Boss>(region, 21_000, 20_000, 1_000), (StandardMobBrain)Activator.CreateInstance(partner)!);
                brain.OnAttackedByEnemy(new AttackData { Attacker = raider, Target = brain.Body });
                Assert.That(helper.HasAggro, Is.True, $"region {region.ID}");
            }
        }

        [Test]
        public void EveryIssordenCallsTheMonstersOfHisOwnRegion()
        {
            foreach (Region region in new[] { Glacier, Elsewhere })
            {
                var issorden = Fighting<IssordenBrain>(region, out _, out _);
                Boss skeleton = Put<Boss>(region, 40_000, 40_000, 1_000);
                skeleton.PackageID = "IssordenBaf";
                var linked = Give(skeleton, new StandardMobBrain());
                issorden.Think();
                Assert.That(linked.HasAggro, Is.True, $"region {region.ID}");
            }
        }

        [TestCase(typeof(GlacierGiantBrain), "TeleportPlayer", "Clear_List")]
        [TestCase(typeof(JailerBrain), "Think", "spam_teleport")]
        [TestCase(typeof(IssordenBrain), "Think", "PrepareBolt")]
        [TestCase(typeof(BirghirBrain), "Think", "IsTargetPicked")]
        [TestCase(typeof(SteinvorBrain), "Think", "PickedTarget")]
        [TestCase(typeof(HurikaBrain), "Think", "IsTargetPicked")]
        [TestCase(typeof(NosdodenBrain), "Think", "StartCastDD")]
        [TestCase(typeof(MistressRunesBrain), "Think", "StartCastNS")]
        public void OneCopysRunningTimerDoesNotHoldBackTheNext(Type brainType, string act, string running)
        {
            var first = Fighting(brainType, Glacier, out _, out _);
            Call(first, act);
            Assert.That(Read(first, running), Is.True, "the first one has started it");

            var second = Fighting(brainType, Elsewhere, out _, out _);
            Assert.That(Read(second, running), Is.False, "the second one has not");
            Call(second, act);
            Assert.That(Read(second, running), Is.True, "and starts its own");
        }

        /// <summary>The raider in front of him is all there is, or nobody can be seen: the boss must try again, not wait for a pick
        /// that never came until the fight is over.</summary>
        [TestCase(typeof(BirghirBrain), "PickPlayer", "IsTargetPicked")]
        [TestCase(typeof(IarnvidiurBrain), "PickPlayerToDD", "IsTargetPicked")]
        [TestCase(typeof(SteinvorBrain), "PickPlayer", "PickedTarget")]
        [TestCase(typeof(GuthlacBrain), "PickRandomTarget", "StartCastRoot")]
        public void APickThatFindsNobodyIsTriedAgain(Type brainType, string pick, string waiting)
        {
            StandardMobBrain brain = Give(Put<Boss>(Glacier, 20_000, 20_000, 1_000), (StandardMobBrain)Activator.CreateInstance(brainType)!);
            if (brainType == typeof(GuthlacBrain)) Fight(brain, Raider(Glacier, 20_200, 20_000, 1_000));
            Write(brain, waiting, true);
            Timer(brain, pick);
            Assert.That(Read(brain, waiting), Is.False);
        }

        [Test]
        public void NosdodenForgetsTheSpiritAndTheRaiderOfAnEarlierFight()
        {
            var brain = Fighting<NosdodenBrain>(Glacier, out Bot raider, out _);
            GameNPC ghost = Put<Boss>(Glacier, 20_100, 20_000, 1_000);
            Write(brain, "SpiritMob", ghost);
            Write(brain, "PlayerRezzed", raider);
            brain.ClearAggroList();
            brain.AggroLevel = 0;
            ((Boss)brain.Body).Fighting = false;
            brain.Think();
            Assert.Multiple(() =>
            {
                Assert.That(Read(brain, "SpiritMob"), Is.Null);
                Assert.That(Read(brain, "PlayerRezzed"), Is.Null);
            });
        }
    }
}
