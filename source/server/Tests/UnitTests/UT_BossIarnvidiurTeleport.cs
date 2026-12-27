using DOL.AI.Brain;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>Iarnvidiur's teleport below half health: it works after every respawn and all through a fight, on bots too.</summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossIarnvidiurTeleport : MidgardBossFixture
    {
        private const string Preparing = "IsTargetTeleported";
        private Boss _body;
        private Bot _tank, _raider;

        private IarnvidiurBrain Spawn()
        {
            _body.Health = 300;
            var brain = Give(_body, new IarnvidiurBrain());
            Fight(brain, _tank);
            return brain;
        }

        [SetUp]
        public void PutHerInTheWorld()
        {
            _body = Put<Boss>(Elsewhere, 20_000, 20_000, 1_000);
            _tank = Raider(Elsewhere, 20_200, 20_000, 1_000);
            _raider = Raider(Elsewhere, 20_400, 20_000, 1_000);
        }

        [Test]
        public void SheTeleportsAgainAfterShedDiedWhilePreparingOne()
        {
            var killed = Spawn();
            killed.Think();
            Assert.That(Read(killed, Preparing), Is.True, "below half health she prepares a teleport");
            _body.Dead = true;
            Timer(killed, "PickTeleportPlayer"); // the wait ends on a corpse

            _body.Dead = false;
            var respawned = Spawn();
            Assert.That(Read(respawned, Preparing), Is.False);
            respawned.Think();
            Assert.That(Read(respawned, Preparing), Is.True, "the respawned one prepares her own");
            Timer(respawned, "PickTeleportPlayer");
            Timer(respawned, "TeleportPlayer");
            Assert.Multiple(() =>
            {
                Assert.That(_raider.Moves, Is.EqualTo(1), "a bot is teleported");
                Assert.That(_tank.Moves, Is.Zero, "never the one she fights");
                Assert.That(Read(respawned, Preparing), Is.False, "ready for the next one");
            });
        }
    }
}
