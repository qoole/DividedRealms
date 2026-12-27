using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.Movement;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>Torst and Hurika: they stand at their spawn as shipped, fly one smooth loop with the switch on, and Torst's
    /// eddies go round walls.</summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossGriffons : MidgardBossFixture
    {
        // The switches go by class name.
        public sealed class Torst : DOL.GS.Torst
        {
            public bool Fighting;
            public override bool IsAlive => true;
            public override bool InCombat => Fighting;
            public override bool InCombatInLast(int milliseconds) => Fighting;
        }

        public sealed class Hurika : DOL.GS.Hurika
        {
            public override bool IsAlive => true;
            public override bool InCombat => false;
            public override bool InCombatInLast(int milliseconds) => false;
        }

        private const string Switch = "AllowGlacierGriffonPatrol";

        private (GameNPC Griffon, StandardMobBrain Brain) Griffon(string name, Region region)
        {
            GameNPC griffon = name == "Torst" ? Put<Torst>(region, 50_778, 35_997, 16_154) : Put<Hurika>(region, 50_839, 35_892, 16_154);
            StandardMobBrain brain = Give(griffon, name == "Torst" ? new TorstBrain() : (StandardMobBrain)new HurikaBrain());
            brain.AggroLevel = 0; // nobody comes near
            return (griffon, brain);
        }

        private static eFSMStateType State(StandardMobBrain brain) => brain.FSM.GetCurrentState().StateType;

        private static bool Flies(GameNPC npc) => (npc.Flags & GameNPC.eFlags.FLYING) != 0;

        private static void Think(StandardMobBrain brain, int turns)
        {
            for (int i = 0; i < turns; i++)
                brain.Think();
        }

        [TestCase("Torst")]
        [TestCase("Hurika")]
        public void AsShippedTheyStandAtTheirSpawnAndWalkBackToIt(string name)
        {
            var (griffon, brain) = Griffon(name, Glacier);
            Think(brain, 4);
            Assert.That(griffon.ScriptedPath, Is.Null);
            Assert.That(Flies(griffon), Is.False);
            Assert.That(griffon.IsMovingOnPath, Is.False);

            griffon.X += 1_000;
            griffon.movementComponent.ForceUpdatePosition();
            Think(brain, 1);
            Assert.That(State(brain), Is.EqualTo(eFSMStateType.RETURN_TO_SPAWN));
            Assert.That(griffon.IsReturningToSpawnPoint, Is.True);
        }

        [TestCase("Torst")]
        [TestCase("Hurika")]
        public void WithTheSwitchOnTheyFlyALoopWithoutStops(string name)
        {
            EpicEncounterMechanics.SetFor(Switch, name, true);
            var (griffon, brain) = Griffon(name, Glacier);
            Think(brain, 4);
            Assert.That(Flies(griffon), Is.True);
            Assert.That(State(brain), Is.EqualTo(eFSMStateType.PATROLLING), "the reset does not break off the flight");
            Assert.That(griffon.IsMovingOnPath, Is.True);

            List<PathPoint> loop = [];
            for (PathPoint p = griffon.ScriptedPath; p != null; p = p.Next)
                loop.Add(p);
            Assert.That(loop.Select(p => p.Type), Is.All.EqualTo(EPathType.Loop));
            Assert.That(loop.Select(p => p.WaitTime), Is.All.Zero);
            Assert.That(loop.Select(p => p.MaxSpeed), Is.All.EqualTo((short)200));
            // The raid's pull waits under the same points (Torst's loop also passes his spawn).
            var plan = EpicEncounterTactics.PatrolOf(griffon);
            Assert.That(loop.Select(p => new Vector3(p.X, p.Y, p.Z)).Skip(name == "Torst" ? 1 : 0), Is.EqualTo(plan.Loop));
        }

        [Test]
        public void SwitchedOffAgainHeGoesHomeAndSwitchedOnHeFliesAgain()
        {
            EpicEncounterMechanics.SetFor(Switch, "Torst", true);
            var (torst, brain) = Griffon("Torst", Glacier);
            Think(brain, 4);
            torst.X += 1_000;
            torst.movementComponent.ForceUpdatePosition();
            EpicEncounterMechanics.SetFor(Switch, "Torst", false);
            Think(brain, 1);
            Assert.That(torst.ScriptedPath, Is.Null);
            Assert.That(Flies(torst), Is.False);
            Assert.That(torst.IsMovingOnPath, Is.False);
            Assert.That(torst.IsReturningToSpawnPoint, Is.True);

            torst.X -= 1_000;
            torst.movementComponent.ForceUpdatePosition();
            EpicEncounterMechanics.SetFor(Switch, "Torst", true);
            Think(brain, 4);
            Assert.That(torst.IsMovingOnPath, Is.True);
        }

        [Test]
        public void HurikaFliesHerLoopOnlyInTheGlacier()
        {
            EpicEncounterMechanics.SetFor(Switch, "Hurika", true);
            var (hurika, brain) = Griffon("Hurika", Elsewhere);
            Think(brain, 4);
            Assert.That(hurika.ScriptedPath, Is.Null);
            Assert.That(hurika.IsMovingOnPath, Is.False);
        }

        public sealed class Player : GamePlayer
        {
            private Player() : base(null, null) { }
            public int Moves;
            public override bool IsAlive => true;
            public override bool MoveTo(ushort regionID, int x, int y, int z, ushort heading) => ++Moves > 0;
        }

        // A real player: a bot in another region is never moved anyway (EncounterDisplacement.MoveBot).
        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void HurikaThrowsOnlyARaiderStillInTheDungeon(bool stayed, int moves)
        {
            EpicEncounterMechanics.SetFor("AllowDisplacement", "Hurika", true);
            var (_, brain) = Griffon("Hurika", Glacier);
            var thrown = (Player)RuntimeHelpers.GetUninitializedObject(typeof(Player));
            typeof(GameLiving).GetField("<TempProperties>k__BackingField", Any)!.SetValue(thrown, new PropertyCollection());
            thrown.CurrentRegion = stayed ? Glacier : Elsewhere;
            Fight(brain, Raider(Glacier, 50_800, 35_900, 16_154));
            Write(brain, "RandomTarget", thrown);
            Timer(brain, "TeleportPlayer");
            Assert.That(thrown.Moves, Is.EqualTo(moves));
        }

        // ---- Torst's eddies --------------------------------------------------------------------------------------------

        private static readonly Vector3 Corner = new(51_500, 36_500, 16_154);

        private TorstEddies Eddy(Region region)
        {
            TorstEddies eddy = Put<TorstEddies>(region, 51_400, 36_000, 16_154);
            eddy.Flags = (GameNPC.eFlags)44;
            eddy.MaxSpeedBase = 300;
            Give(eddy, new TorstEddiesBrain()).AggroLevel = 0;
            return eddy;
        }

        private static Vector3 NextStep(GameNPC npc)
        {
            Think((StandardMobBrain)npc.Brain, 2); // Waking up ends with a halt.
            typeof(NpcMovementComponent).GetMethod("TickInternal", Any)!.Invoke(npc.movementComponent, null);
            return npc.movementComponent.Destination;
        }

        [Test]
        public void EddiesGoRoundAWall()
        {
            Griffon("Torst", Glacier);
            Nav.Way = to => [Corner, to];
            TorstEddies eddy = Eddy(Glacier);
            Assert.That(NextStep(eddy), Is.EqualTo(Corner), "round the corner, not straight through the wall");
            Assert.That(Flies(eddy), Is.False);
            Assert.That((eddy.Flags & GameNPC.eFlags.CANTTARGET) != 0, Is.True, "still nothing to target");
        }

        [Test]
        public void EddiesFlyStraightWhileTorstFlies()
        {
            var (torst, _) = Griffon("Torst", Glacier);
            torst.Flags = GameNPC.eFlags.FLYING;
            Nav.Way = to => [Corner, to];
            TorstEddies eddy = Eddy(Glacier);
            Vector3 next = NextStep(eddy);
            Assert.That(Flies(eddy), Is.True);
            Assert.That(Vector2.Distance(new(next.X, next.Y), new(torst.X, torst.Y)), Is.LessThan(300), "to a spot beside him");
        }

        [Test]
        public void EachTorstHasHisOwnEddies()
        {
            GameNPC first = Griffon("Torst", Glacier).Griffon, second = Griffon("Torst", Elsewhere).Griffon;
            TorstEddies one = Eddy(Glacier), two = Eddy(Elsewhere);
            one.Brain.Think();
            two.Brain.Think();
            Assert.That(Read(one.Brain, "TrostNpc"), Is.SameAs(first));
            Assert.That(Read(two.Brain, "TrostNpc"), Is.SameAs(second));
        }
    }
}
