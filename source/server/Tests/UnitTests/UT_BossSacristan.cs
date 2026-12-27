using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using DOL.AI.Brain;
using DOL.GS;
using DOL.GS.Scripts;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// The Skeletal Sacristan's fight: he stands until he is attacked, then runs his loop. The tests run his real brain and
    /// movement, without a navmesh, so he moves in straight lines from corner to corner.
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossSacristan : UT_BossCaerSidiFixture
    {
        public sealed class TestSacristan : SkeletalSacristan
        {
            public long LastHit;
            private int _health;
            public override bool IsAlive => true;
            public override int Health { get => _health; set => _health = value; }
            public override bool InCombatInLast(int milliseconds) => LastHit > 0 && Now - LastHit < milliseconds;
            public override bool InCombat => InCombatInLast(10_000);
            public override void StartAttack(GameObject target) { }
        }

        private const int Tick = 100, Think = 1_500;
        private static readonly Vector3 Spawn = new(32158, 35804, 16750);
        private TestSacristan _sacristan;
        private bool _patrol;

        [SetUp]
        public void SetUpSacristan()
        {
            _patrol = EpicEncounterMechanics.AllowSacristanPatrol;
            EpicEncounterMechanics.AllowSacristanPatrol = true;
            _sacristan = Npc<TestSacristan>((int)Spawn.X, (int)Spawn.Y, (int)Spawn.Z);
            _sacristan.FixedSpeed = true; // his speed without the property calculators, which need a whole server
            _sacristan.MaxSpeedBase = 200;
            _sacristan.Health = 50_000;
            Brain<SkeletalSacristanBrain>(_sacristan).AggroLevel = 0; // nobody near is aggroed by himself: the raid must hit him
        }

        [TearDown]
        public void TearDownSacristan() => EpicEncounterMechanics.AllowSacristanPatrol = _patrol;

        private void Hit()
        {
            var raider = Npc<Bot>((int)Spawn.X, (int)Spawn.Y + 200, (int)Spawn.Z);
            _sacristan.LastHit = Now;
            ((StandardMobBrain)_sacristan.Brain).AddToAggroList(raider, 100);
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Y), new(b.X, b.Y));
        private Vector3 Position => new(_sacristan.X, _sacristan.Y, _sacristan.Z);
        private static Vector3 Corner(int i) => new(SkeletalSacristan.PatrolPoints[i].X, SkeletalSacristan.PatrolPoints[i].Y, SkeletalSacristan.PatrolPoints[i].Z);

        /// <summary>Lets the time pass and returns his path, one position a tick.</summary>
        private List<Vector3> Run(double seconds, bool hits)
        {
            var path = new List<Vector3>();
            for (int i = 0; i < seconds * 1000 / Tick; i++)
            {
                if (hits) _sacristan.LastHit = Now;
                if (i * Tick % Think == 0) _sacristan.Brain.Think();
                _sacristan.movementComponent.Tick();
                Now += Tick;
                path.Add(Position);
            }
            return path;
        }

        /// <summary>The corners he passed, in order.</summary>
        private static int[] Corners(List<Vector3> path)
        {
            var seen = new List<int>();
            foreach (Vector3 at in path)
                for (int i = 0; i < SkeletalSacristan.PatrolPoints.Length; i++)
                    if (Flat(at, Corner(i)) < 25 && (seen.Count == 0 || seen[^1] != i))
                        seen.Add(i);
            return [.. seen];
        }

        [Test]
        public void HeStandsAtHisSpawnUntilSomebodyAttacksHim()
        {
            Npc<Bot>((int)Spawn.X, (int)Spawn.Y + 100, (int)Spawn.Z);
            Assert.That(Run(120, hits: false), Is.All.EqualTo(Spawn));
        }

        [Test]
        public void HitOnceHeRunsHisLoopAtAPlayersSpeedWithoutAStop()
        {
            Run(5, hits: false);
            Hit();
            List<Vector3> path = Run(200, hits: true);
            Assert.That(Corners(path), Is.EqualTo(new[] { 5, 6, 0, 1, 2, 3, 4, 5, 6, 0, 1, 2, 3, 4, 5 }).Or.EqualTo(new[] { 5, 6, 0, 1, 2, 3, 4, 5, 6, 0, 1, 2, 3, 4 }));

            // Second by second he covers a player's run, but for a step at a corner (a stop there would cost a second and more).
            for (int i = 5; i + 10 < path.Count; i += 10)
            {
                float run = 0;
                for (int j = i; j < i + 10; j++) run += Vector3.Distance(path[j], path[j + 1]);
                Assert.That(run, Is.EqualTo(SkeletalSacristan.PATROL_SPEED).Within(45), $"second {i / 10} at {path[i]}");
            }
        }

        [Test]
        public void StoppedOnTheWayHeGoesOnToTheSameCorner()
        {
            Hit();
            Run(20, hits: true); // on the leg from the sixth corner to the seventh
            Vector3 at = Position;
            Assert.That(Flat(at, Corner(6)), Is.GreaterThan(300));
            _sacristan.StopMoving();
            List<Vector3> path = Run(30, hits: true);
            Assert.That(Corners(path)[0], Is.EqualTo(6), "never back to the corner he came from");
            Assert.That(path.Take(20).Select(p => Flat(p, Corner(6))), Is.Ordered.Descending.And.All.LessThanOrEqualTo(Flat(at, Corner(6))), "on he goes");
        }

        [Test]
        public void WhenTheFightIsOverHeHealsGoesHomeAndStandsThere()
        {
            Hit();
            Run(30, hits: true);
            Run(58, hits: false);
            Assert.That(_sacristan.IsMovingOnPath, Is.True, "a minute without a blow, not less");
            Assert.That(_sacristan.Health, Is.EqualTo(50_000));
            Run(90, hits: false);
            Assert.That(_sacristan.Health, Is.EqualTo(_sacristan.MaxHealth));
            Assert.That(((StandardMobBrain)_sacristan.Brain).HasAggro, Is.False);
            Assert.That(Flat(Position, Spawn), Is.LessThan(20));
            Vector3 home = Position;
            Assert.That(Run(60, hits: false), Is.All.EqualTo(home));
            Hit();
            Assert.That(Flat(Run(10, hits: true)[^1], home), Is.GreaterThan(1_500), "a new pull starts him again");
        }

        [Test]
        public void WithTheSwitchOffHeWalksSlowlyAndStandsWhileHeIsHit()
        {
            Assert.That(_sacristan.GetResist(eDamageType.Heat), Is.EqualTo(70));
            EpicEncounterMechanics.AllowSacristanPatrol = false;
            Assert.That(_sacristan.GetResist(eDamageType.Heat), Is.EqualTo(55));
            List<Vector3> path = Run(20, hits: false);
            Assert.That(Flat(path[^1], Spawn) / 20, Is.InRange(110, 170), "his slow walk, without a fight");
            Hit();
            Run(2, hits: true);
            Vector3 at = Position;
            Assert.That(Run(20, hits: true), Is.All.EqualTo(at));
            Assert.That(Flat(Run(25, hits: false)[^1], at), Is.GreaterThan(1_000), "ten seconds after the last blow he walks on");
        }

        [Test]
        public void TakenAwayWhileHeRanHeComesBackStanding()
        {
            Hit();
            Run(10, hits: true);
            Assert.That(_sacristan.CurrentPathPoint, Is.Not.Null);
            _sacristan.ObjectState = GameObject.eObjectState.Inactive; // all a removal changes here
            try { _sacristan.AddToWorld(); }
            catch (Exception) when (_sacristan.CurrentPathPoint == null) { } // the rest of a spawn needs a whole world
            Assert.That(_sacristan.CurrentPathPoint, Is.Null, "or he would run his loop with nobody near");
        }

        [Test]
        public void TurnedOffInTheMiddleOfAFightHeStopsRunning()
        {
            Hit();
            Run(10, hits: true);
            EpicEncounterMechanics.AllowSacristanPatrol = false;
            Run(3, hits: true);
            Vector3 at = Position;
            Assert.That(Run(10, hits: true), Is.All.EqualTo(at));
        }
    }
}
