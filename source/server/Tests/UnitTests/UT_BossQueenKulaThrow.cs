using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>Queen Kula throws only a raider who is with her at that moment, and goes on throwing all through the fight.</summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossQueenKulaThrow : MidgardBossFixture
    {
        // The shipped switches go by the name of the script: Kula may throw bots.
        private sealed class QueenKula : Boss { }

        private QueenKulaBrain _brain;
        private Bot _tank, _first, _second;

        [SetUp]
        public void PutHerInTheWorld()
        {
            QueenKula body = Put<QueenKula>(Glacier, 34_128, 56_095, 11_898);
            _tank = Raider(Glacier, 34_328, 56_095, 11_898);
            _first = Raider(Glacier, 34_528, 56_095, 11_898);
            _second = Raider(Glacier, 34_628, 56_095, 11_898);
            _brain = Give(body, new QueenKulaBrain());
            Fight(_brain, _tank);
        }

        // One throw leaves the other raider on her list, whoever of the two she picked.
        private (Bot Thrown, Bot Waiting) ThrowOne()
        {
            _brain.IsTargetPicked = true;
            Timer(_brain, "PickPlayer");
            Assert.That(_first.Moves + _second.Moves, Is.EqualTo(1), "one raider is thrown");
            Assert.That(_tank.Moves, Is.Zero, "never the one she fights");
            return _first.Moves == 1 ? (_first, _second) : (_second, _first);
        }

        [TestCase(true, TestName = "Kula: the raider on her list died")]
        [TestCase(false, TestName = "Kula: the raider on her list left the dungeon")]
        public void ALostRaiderIsNotThrownAndDoesNotEndTheThrows(bool died)
        {
            var (thrown, lost) = ThrowOne();
            if (died) lost.Dead = true;
            else
            {
                lost.SubZoneObject.CurrentSubZone.RemoveObject(lost.SubZoneObject.Node);
                lost.CurrentRegion = Elsewhere;
            }

            for (int i = 2; i <= 20; i++) // she picks at random: often enough to meet the lost one
            {
                _brain.IsTargetPicked = true;
                Timer(_brain, "PickPlayer");
                Assert.That(_brain.IsTargetPicked, Is.False, "ready for the next throw");
                Assert.That(lost.Moves, Is.Zero);
                Assert.That(thrown.Moves, Is.EqualTo(i));
            }
        }

        [Test]
        public void WhoHasBecomeHerTargetIsNotThrown()
        {
            var (_, waiting) = ThrowOne();
            _brain.Body.TargetObject = waiting;
            for (int i = 0; i < 20; i++)
                Timer(_brain, "PickPlayer");
            Assert.That(waiting.Moves, Is.Zero);
        }
    }

    /// <summary>Aroon's last Scaith says that Aroon controls him once the one before him, the Scaith of matter, is dead.</summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossLastScaithMessage : MidgardBossFixture
    {
        [Test]
        public void HeSpeaksAfterTheEighthNotAfterTheSeventh()
        {
            ScorScaith last = Put<ScorScaith>(Elsewhere, 20_000, 20_000, 1_000);
            last.Owner = (Aroon)RuntimeHelpers.GetUninitializedObject(typeof(Aroon));
            var brain = Give(last, new ScorScaithBrain());

            last.Owner.Aroon_heat = true;
            brain.Think();
            Assert.That(brain.Message9, Is.False, "the Scaith of matter still stands");

            last.Owner.Aroon_matter = true;
            brain.Think();
            Assert.That(brain.Message9, Is.True);
        }
    }
}
