using System.Linq;
using DOL.AI.Brain;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>Guthlac makes an Ice Spike whenever none of his own stands, whatever became of the one before.</summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossIceSpike : MidgardBossFixture
    {
        private GuthlacBrain Guthlac(Region region)
        {
            var brain = Give(Put<Boss>(region, 20_000, 20_000, 1_000), new GuthlacBrain());
            Fight(brain, Raider(region, 20_200, 20_000, 1_000));
            return brain;
        }

        private static int Spikes(Region region) => Spawned<FrozenBomb>(region).Count(s => s.ObjectState is GameObject.eObjectState.Active);

        [Test]
        public void OneSpikeAtATime()
        {
            var brain = Guthlac(Glacier);
            Timer(brain, "SpawnBombTimer");
            Timer(brain, "SpawnBombTimer");
            Assert.That(Spikes(Glacier), Is.EqualTo(1));
        }

        [Test]
        public void ASpikeThatWasRemovedIsFollowedByAnother()
        {
            var brain = Guthlac(Glacier);
            Timer(brain, "SpawnBombTimer");
            Assert.That(Spawned<FrozenBomb>(Glacier).Single().RemoveFromWorld(), Is.True);
            Timer(brain, "SpawnBombTimer");
            Assert.That(Spikes(Glacier), Is.EqualTo(1));
        }

        [Test]
        public void ASpikeThatNeverAppearedIsFollowedByAnother()
        {
            var brain = Guthlac(Glacier);
            Bot raider = Raider(Glacier, 21_000, 20_000, 1_000);
            raider.X = 90_000; // outside every zone, so the spike cannot be put there
            Write(brain, "RandomTarget", raider);
            Timer(brain, "SpawnBombTimer");
            Assert.That(Spikes(Glacier), Is.Zero);
            Timer(brain, "ResetBomb");
            Timer(brain, "SpawnBombTimer");
            Assert.That(Spikes(Glacier), Is.EqualTo(1));
        }

        [TestCase(true, TestName = "No spike from a dead Guthlac")]
        [TestCase(false, TestName = "No spike once the fight is over")]
        public void NoSpikeAfterTheFight(bool died)
        {
            var brain = Guthlac(Glacier);
            if (died) ((Boss)brain.Body).Dead = true;
            else brain.ClearAggroList();
            Timer(brain, "SpawnBombTimer");
            Assert.That(Spikes(Glacier), Is.Zero);
        }

        public sealed class Spike : FrozenBomb
        {
            public int Casts, Deaths;
            public override bool IsAlive => Deaths == 0;
            public override bool CastSpell(Spell spell, SpellLine line, bool checkLos) => ++Casts > 0;
            public override void Die(GameObject killer) => Deaths++;
        }

        [Test]
        public void ASpikeWithNobodyNearGoesAwayWithoutABlast()
        {
            var spike = Put<Spike>(Glacier, 20_000, 20_000, 1_000);
            Timer(spike, "Explode");
            Assert.That((spike.Casts, spike.Deaths), Is.EqualTo((0, 1)));

            var other = Put<Spike>(Glacier, 21_000, 20_000, 1_000);
            other.TargetObject = Raider(Glacier, 21_100, 20_000, 1_000);
            Timer(other, "Explode");
            Assert.That((other.Casts, other.Deaths), Is.EqualTo((1, 0)), "the blast, and a second later its end");
        }

        [Test]
        public void ARaiderInAnotherRegionGetsNoSpikeAtHisPlaceHere()
        {
            var brain = Guthlac(Glacier);
            Write(brain, "RandomTarget", Raider(Elsewhere, 40_000, 40_000, 1_000));
            Timer(brain, "SpawnBombTimer");
            Assert.That(Spawned<FrozenBomb>(Glacier).Single().X, Is.EqualTo(brain.Body.X));
        }

        [Test]
        public void AnotherGuthlacsSpikeIsNotHis()
        {
            Timer(Guthlac(Elsewhere), "SpawnBombTimer");
            Timer(Guthlac(Glacier), "SpawnBombTimer");
            Assert.That(Spikes(Glacier), Is.EqualTo(1));
        }
    }
}
