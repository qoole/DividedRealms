using System;
using System.Linq;
using DOL.AI.Brain;
using DOL.GS;
using DOL.GS.ServerProperties;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>The eight Hosts of Caer Sidi: who joins a pull, and when the next eight come.</summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossHost : UT_BossCaerSidiFixture
    {
        public sealed class TestHost : Host
        {
            public bool Dead, Fighting;
            public int Killed;
            private int _health;
            public override bool IsAlive => !Dead;
            public override int MaxHealth => 1000;
            public override int Health { get => _health; set => _health = value; }
            public override bool InCombat => Fighting;
            public override bool InCombatInLast(int milliseconds) => Fighting;
            public override void StartAttack(GameObject target) { }
            public override void Die(GameObject killer) { Killed++; Dead = true; }
        }

        private TestHost NewHost(int x)
        {
            TestHost host = Npc<TestHost>(x, 29733, 17871);
            Brain<HostBrain>(host);
            host.Health = 300;
            return host;
        }

        private static HostBrain BrainOf(TestHost host) => (HostBrain)host.Brain;

        private static void Pull(TestHost host, params GameLiving[] raiders)
        {
            foreach (GameLiving raider in raiders)
                BrainOf(host).AddToAggroList(raider, 100);
            host.TargetObject = raiders[0];
            host.Fighting = true;
            BrainOf(host).Think();
        }

        [Test]
        public void APullBringsEveryHostAndLinkedMobOnEveryAttacker()
        {
            TestHost[] hosts = [NewHost(20000), NewHost(30000), NewHost(40000)];
            Mob linked = Npc<Mob>(45000, 29733, 15120), stranger = Npc<Mob>(20100, 29733, 17871);
            linked.PackageID = "HostBaf";
            Brain<StandardMobBrain>(linked);
            Brain<StandardMobBrain>(stranger);
            GameLiving tank = Npc<Bot>(20050, 29733, 17871), healer = Npc<Bot>(20300, 29733, 17871);
            GameLiving player = Human(20060, 29733, 17871, out _);

            Pull(hosts[0], tank, healer, player);

            Assert.Multiple(() =>
            {
                foreach (StandardMobBrain friend in new[] { BrainOf(hosts[1]), BrainOf(hosts[2]), (StandardMobBrain)linked.Brain })
                    Assert.That(friend.GetUnorderedAggroList(), Is.EquivalentTo(new[] { tank, healer, player }), friend.Body.Name);
                Assert.That(((StandardMobBrain)stranger.Brain).HasAggro, Is.False, "a mob that is not linked to him");
            });
        }

        [Test]
        public void AHostThatAlreadyFightsStillGetsTheOtherAttackers()
        {
            TestHost first = NewHost(20000), second = NewHost(40000);
            GameLiving a = Npc<Bot>(20050, 29733, 17871), b = Npc<Bot>(20060, 29733, 17871), own = Npc<Bot>(40050, 29733, 17871);
            BrainOf(second).AddToAggroList(own, 100);
            Pull(first, a, b);
            Assert.That(BrainOf(second).GetUnorderedAggroList(), Is.EquivalentTo(new[] { a, b, own }));
        }

        [Test]
        public void EachHostRemembersOnlyItsOwnPull()
        {
            TestHost first = NewHost(20000), second = NewHost(30000), third = NewHost(40000);
            GameLiving a = Npc<Bot>(20050, 29733, 17871), b = Npc<Bot>(30050, 29733, 17871);
            Pull(first, a);
            Assert.That(BrainOf(third).HasAggroOn(a), Is.True);

            // Another Host's pull is his own, though the first one has called everybody already.
            Pull(second, b);
            Assert.That(BrainOf(third).HasAggroOn(b), Is.True, "the second pull");

            // In the same fight he does not call again, also when a third Host goes back to rest in between.
            BrainOf(third).ClearAggroList();
            third.Fighting = false;
            BrainOf(third).AggroLevel = 0;
            BrainOf(third).Think();
            BrainOf(first).Think();
            Assert.That(BrainOf(third).HasAggro, Is.False, "one call a pull");
        }

        [Test]
        public void AHostIsReadyToCallAgainAfterHisFightIsOver()
        {
            TestHost first = NewHost(20000), other = NewHost(40000);
            GameLiving a = Npc<Bot>(20050, 29733, 17871), late = Npc<Bot>(20060, 29733, 17871);
            Pull(first, a);
            foreach (TestHost host in new[] { first, other })
            {
                BrainOf(host).ClearAggroList();
                BrainOf(host).AggroLevel = 0;
            }

            BrainOf(first).Think();
            Assert.That(first.Health, Is.EqualTo(300), "his list is empty for a moment, the raid still fights him");
            first.Fighting = false;
            BrainOf(first).Think();
            Assert.That(first.Health, Is.EqualTo(first.MaxHealth), "the raid is gone");

            Pull(first, late);
            Assert.That(BrainOf(other).GetUnorderedAggroList(), Is.EquivalentTo(new[] { late }));
        }

        [Test]
        public void EightComeOneOfThemRealAndTheNextEightOnlyWhenNoneIsLeft()
        {
            int minutes = Properties.SET_SI_EPIC_ENCOUNTER_RESPAWNINTERVAL;
            Properties.SET_SI_EPIC_ENCOUNTER_RESPAWNINTERVAL = 10;
            using IDisposable calculators = PropertyCalculators();
            try
            {
                var keeper = Npc<HostInitializator>(26995, 29733, 17871);
                typeof(HostInitializator).GetField("_hosts", Hidden)!.SetValue(keeper, Array.Empty<Host>());
                Host[] Living() => WorldMgr.GetNPCsFromRegion(CaerSidi).OfType<Host>().Where(h => h.IsAlive).ToArray();

                keeper.DoStuff();
                Host[] first = Living();
                Assert.That(first, Has.Length.EqualTo(HostInitializator.HOST_COUNT));
                Assert.That(first.Count(h => h.IsRealHost), Is.EqualTo(1));
                Assert.That(first.Single(h => h.IsRealHost).PackageID, Is.EqualTo(EpicEncounterTactics.HostRealPackage), "the raid's mark");
                Assert.That(first.Where(h => !h.IsRealHost).Select(h => h.PackageID), Is.All.EqualTo("HostCopy"));

                // One leaves the world without dying: a counter of deaths would wait for him for ever.
                first[0].RemoveFromWorld();
                foreach (Host host in first.Skip(2)) host.Health = 0;
                keeper.DoStuff();
                Now += 11 * 60_000;
                keeper.DoStuff();
                Assert.That(Living(), Is.EqualTo(new[] { first[1] }), "one still lives: no new ones");

                first[1].Health = 0;
                keeper.DoStuff();
                Now += 9 * 60_000;
                keeper.DoStuff();
                Assert.That(Living(), Is.Empty, "the respawn time is not over");
                Now += 2 * 60_000;
                keeper.DoStuff();
                Assert.That(Living(), Has.Length.EqualTo(HostInitializator.HOST_COUNT));
            }
            finally { Properties.SET_SI_EPIC_ENCOUNTER_RESPAWNINTERVAL = minutes; }
        }

        [Test]
        public void OnlyTheRealHostsDeathKillsTheOthers()
        {
            TestHost real = NewHost(20000), copy = NewHost(30000), dead = NewHost(40000);
            dead.Dead = true;
            foreach (TestHost host in new[] { real, copy, dead }) host.Siblings = [real, copy, dead];
            real.IsRealHost = true;
            Kill(copy);
            Assert.That(real.Killed + dead.Killed, Is.Zero, "a copy dies alone");
            Kill(real);
            Assert.That((real.Killed, copy.Killed, dead.Killed), Is.EqualTo((0, 1, 0)));
        }

        /// <summary>Runs the script's part of a death; what the server does after it (loot, experience) needs a whole world.</summary>
        private static void Kill(TestHost host)
        {
            try { host.ProcessDeath(null); }
            catch (NullReferenceException) { }
        }
    }
}
