using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.ServerRules;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>Movement fixes taken over from OpenDAoC-Core's pathfinder, on our own pathfinder.</summary>
    [TestFixture, NonParallelizable]
    public class UT_PathfinderCoreFixes
    {
        private const EDtPolyFlags Walk = EDtPolyFlags.Walk;
        private const EDtPolyFlags Jump = EDtPolyFlags.Walk | EDtPolyFlags.Jump;

        private sealed class Monster : GameNPC
        {
            public Monster() : base((DOL.AI.ABrain) null) { }
            public override int X { get; set; }
            public override int Y { get; set; }
            public override int Z { get; set; }
            public override ushort Heading { get; set; }
        }

        private sealed class Companion : GameBot
        {
            public Companion() : base((OfflineWorldBotRecord) null) { }
            public override int X { get; set; }
            public override int Y { get; set; }
            public override int Z { get; set; }
        }

        private sealed class Mesh : PathfindingMgrBase
        {
            public int Queries;
            public bool NoDetour;
            public bool Fails;
            public Func<Zone, Vector3, Vector3?> Closest = (_, position) => position;

            public override Vector3? GetClosestPoint(Zone zone, Vector3 position, float xRange, float yRange, float zRange, EDtPolyFlags[] filters) =>
                Closest(zone, position);
            public Func<Zone, Vector3, Vector3, WrappedPathfindingNode[]> Route;
            public override bool IsAvailable => true;
            public override bool HasNavmesh(Zone zone) => true;
            public override bool HasLineOfSight(Zone zone, Vector3 from, Vector3 to, EDtPolyFlags[] filters) => true;

            public override PathfindingResult GetPathStraight(Zone zone, Vector3 from, Vector3 to, EDtPolyFlags[] filters,
                Span<WrappedPathfindingNode> nodes)
            {
                Queries++;
                if (Fails)
                    return new(PathfindingStatus.NoPathFound, 0);
                nodes[0] = new(from, Walk);
                if (NoDetour && filters == BlockingDoorAvoidanceFilters)
                    return new(PathfindingStatus.PartialPathFound, 1);
                WrappedPathfindingNode[] route = Route?.Invoke(zone, from, to) ?? [new(to, Walk)];
                route.CopyTo(nodes[1..]);
                return new(PathfindingStatus.PathFound, route.Length + 1);
            }
        }

        private sealed class Server : GameServer
        {
            protected override IServerRules ServerRulesImpl => new NormalServerRules();
            protected override IObjectDatabase DataBaseImpl => Empty;
        }

        private static readonly IObjectDatabase Empty = DispatchProxy.Create<IObjectDatabase, UT_UnobservedConcentration.EmptyReads>();
        private GameServer _previousServer;
        private PetTestLanguageScope _language;
        private IPathfindingMgr _previous;
        private Mesh _mesh;

        [SetUp]
        public void Setup()
        {
            _previousServer = GameServer.Instance;
            _language = new PetTestLanguageScope();
            GameServer.LoadTestDouble((Server) RuntimeHelpers.GetUninitializedObject(typeof(Server)));
            _previous = PathfindingProvider.Instance;
            PathfindingProvider.SetPathfindingMgr(_mesh = new());
        }

        [TearDown]
        public void Cleanup()
        {
            PathfindingProvider.SetPathfindingMgr(_previous);
            GameServer.LoadTestDouble(_previousServer);
            _language.Dispose();
        }

        private static T Npc<T>(Region region = null) where T : GameNPC
        {
            T npc = (T) RuntimeHelpers.GetUninitializedObject(typeof(T));
            typeof(GameLiving).GetField("<TempProperties>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(npc, new PropertyCollection());
            typeof(GameNPC).GetField("m_brains", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(npc, new ArrayList());
            typeof(GameNPC).GetField("m_ownBrain", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(npc, new BlankBrain());
            npc.CurrentRegion = region;
            npc.movementComponent = new NpcMovementComponent(npc);
            return npc;
        }

        private static Region NewRegion() => new(new RegionData { Id = 999, Name = "test", Description = "test", Mobs = [] });

        private static Zone NewZone(ushort id = 2, Region region = null, int x = 0)
        {
            Zone zone = new(region, id, "test", x, 0, 65536, 65536, id, false, 0, false, 0, 0, 0, 0, 0) { IsPathfindingEnabled = true };
            region?.Zones.Add(zone);
            return zone;
        }

        private static Vector3 Next(Pathfinder path, Zone zone, Vector3 position, Vector3 target)
        {
            Assert.That(path.TryGetNextNode(zone, position, target, out Vector3? next), Is.True);
            return next.Value;
        }

        [Test]
        public void MonstersVisitEveryNode_BotsCutToOneInSight()
        {
            Vector3 corner = new(100, 0, 0), after = new(140, 40, 0), goal = new(500, 400, 0);
            _mesh.Route = (_, _, _) => [new(corner, Walk), new(after, Walk), new(goal, Walk)];
            Vector3 nearCorner = new(90, 0, 0);

            Pathfinder monster = new(Npc<Monster>()), companion = new(Npc<Companion>());
            foreach (Pathfinder path in new[] { monster, companion })
                Assert.That(Next(path, NewZone(), Vector3.Zero, goal), Is.EqualTo(corner));

            Assert.That(Next(monster, NewZone(), nearCorner, goal), Is.EqualTo(corner));
            Assert.That(Next(companion, NewZone(), nearCorner, goal), Is.EqualTo(after));
            Assert.That(Next(monster, NewZone(), corner, goal), Is.EqualTo(after));
        }

        [Test]
        public void NodeDistance_UsesTheExactPosition()
        {
            Vector3 node = new(100, 0, 0), goal = new(500, 0, 0);
            _mesh.Route = (_, _, _) => [new(node, Walk), new(goal, Walk)];
            Monster npc = Npc<Monster>();
            npc.X = 100; // The whole-number position is on the node; the exact one passed in is not.
            Pathfinder path = new(npc);
            Assert.That(Next(path, NewZone(), new(97.4f, 0, 0), goal), Is.EqualTo(node));
            Assert.That(Next(path, NewZone(), new(98.1f, 0, 0), goal), Is.EqualTo(goal));
        }

        private static readonly Vector3 LadderFoot = new(100, 0, 0), LadderTop = new(100, 0, 200), HalfWay = new(100, 0, 100);

        private Pathfinder ClimbHalfWay(GameNPC npc, Zone zone, Vector3 goal)
        {
            _mesh.Route = (_, from, to) => from.Z < 50 ? [new(LadderFoot, Jump), new(LadderTop, Walk), new(to, Walk)] : [new(to, Walk)];
            Pathfinder path = new(npc);
            Assert.That(Next(path, zone, Vector3.Zero, goal), Is.EqualTo(LadderFoot));
            Assert.That(path.IsJumping, Is.False);
            Assert.That(Next(path, zone, LadderFoot, goal), Is.EqualTo(LadderTop));
            return path;
        }

        [TestCase(false)] [TestCase(true)]
        public void NewOrderOnALadder_WaitsForTheTop(bool companion)
        {
            Zone zone = NewZone();
            Vector3 goal = new(500, 0, 200), newGoal = new(100, 900, 200);
            Pathfinder path = ClimbHalfWay(companion ? Npc<Companion>() : Npc<Monster>(), zone, goal);
            Assert.That(path.IsJumping, Is.True);

            int queries = _mesh.Queries;
            Assert.That(Next(path, zone, HalfWay, newGoal), Is.EqualTo(LadderTop));
            path.ForceReplot = true;
            Assert.That(Next(path, zone, HalfWay, newGoal), Is.EqualTo(LadderTop));
            Assert.That(_mesh.Queries, Is.EqualTo(queries), "no new plan in mid-climb");

            Assert.That(Next(path, zone, LadderTop, newGoal), Is.EqualTo(newGoal));
            Assert.That(_mesh.Queries, Is.EqualTo(queries + 1));
            Assert.That(path.IsJumping, Is.False);
        }

        [Test]
        public void AutonomousGamebot_KeepsItsOwnClimbRules()
        {
            Companion bot = Npc<Companion>();
            typeof(GameBot).GetProperty(nameof(GameBot.IsAutonomousWorldBot)).SetValue(bot, true);
            Zone zone = NewZone();
            Pathfinder path = ClimbHalfWay(bot, zone, new(500, 0, 200));
            Assert.That(path.IsJumping, Is.False);
            Assert.That(Next(path, zone, HalfWay, new(100, 900, 200)), Is.EqualTo(new Vector3(100, 900, 200)));
        }

        [Test]
        public void NpcTeleportedOffALadder_PlansANewPath()
        {
            Zone zone = NewZone();
            Vector3 goal = new(500, 0, 200), elsewhere = new(3000, 0, 100);
            Pathfinder path = ClimbHalfWay(Npc<Monster>(), zone, goal);
            path.LeaveLink();
            Assert.That(path.IsJumping, Is.False);
            Assert.That(Next(path, zone, elsewhere, goal), Is.EqualTo(goal));
        }

        [Test]
        public void ClientDrawsAClimbingNpcFlying()
        {
            Monster npc = Npc<Monster>();
            var mover = (NpcMovementComponent) npc.movementComponent;
            var path = (Pathfinder) typeof(NpcMovementComponent).GetField("_pathfinder", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mover);
            Assert.That(mover.ShouldForceFlyingFlag, Is.False);
            _mesh.Route = (_, _, to) => [new(LadderFoot, Jump), new(LadderTop, Walk), new(to, Walk)];
            Next(path, NewZone(), LadderFoot, new(500, 0, 200));
            Next(path, NewZone(), LadderFoot, new(500, 0, 200));
            Assert.That(mover.ShouldForceFlyingFlag, Is.True);
            mover.ForceUpdatePosition();
            Assert.That(mover.ShouldForceFlyingFlag, Is.False);
        }

        private sealed class Door : GameDoorBase
        {
            public override eDoorState State { get; set; }
        }

        private static readonly Vector3 Doorway = new(400, 0, 0), Yard = new(800, 0, 0);

        private Door PutDoorOnPath(Pathfinder path, Zone zone, Vector3? target = null)
        {
            _mesh.NoDetour = true;
            _mesh.Route = (_, _, to) => [new(Doorway, Walk | EDtPolyFlags.BlockingDoor), new(to, Walk)];
            Assert.That(Next(path, zone, Vector3.Zero, target ?? Yard), Is.EqualTo(Doorway));
            Door door = (Door) RuntimeHelpers.GetUninitializedObject(typeof(Door));
            door.State = eDoorState.Closed;
            object buffer = typeof(Pathfinder).GetField("_activePath", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(path);
            var doors = (Dictionary<WrappedPathfindingNode, List<GameDoorBase>>) buffer.GetType().GetProperty("Doors").GetValue(buffer);
            Assert.That(doors, Has.Count.EqualTo(1));
            foreach (List<GameDoorBase> list in doors.Values)
                list.Add(door);
            return door;
        }

        [Test]
        public void Monster_WalksToAClosedDoor_WaitsAndGoesOnWhenItOpens()
        {
            Region region = NewRegion();
            Zone zone = NewZone(region: region);
            Pathfinder path = new(Npc<Monster>(region));
            Door door = PutDoorOnPath(path, zone);

            Assert.That(Next(path, zone, new(200, 0, 0), Yard), Is.EqualTo(Doorway));
            Assert.That(path.IsWaitingAtDoor, Is.False);

            Assert.That(path.TryGetNextNode(zone, new(390, 0, 0), Yard, out _), Is.False);
            Assert.That(path.IsWaitingAtDoor, Is.True);
            Assert.That(path.PathfindingStatus, Is.EqualTo(PathfindingStatus.PathFound), "a closed door is not an unreachable target");
            Assert.That(path.TryGetNextNode(zone, new(390, 0, 0), Yard, out _), Is.False, "still waiting");

            door.State = eDoorState.Open;
            Assert.That(Next(path, zone, Doorway, Yard), Is.EqualTo(Yard));
            Assert.That(path.IsWaitingAtDoor, Is.False);
        }

        [Test]
        public void Bot_HoldsAtAClosedDoorAsBefore()
        {
            Region region = NewRegion();
            Zone zone = NewZone(region: region);
            Pathfinder path = new(Npc<Companion>(region));
            PutDoorOnPath(path, zone);
            Assert.That(path.TryGetNextNode(zone, new(200, 0, 0), Yard, out _), Is.False);
            Assert.That(path.IsWaitingAtDoor, Is.False);
            Assert.That(path.PathfindingStatus, Is.EqualTo(PathfindingStatus.NoPathFound));
        }

        [Test]
        public void MonsterAtAClosedDoor_StandsStillInsteadOfJumping()
        {
            Region region = NewRegion();
            NewZone(region: region);
            Monster npc = Npc<Monster>(region);
            var mover = (NpcMovementComponent) npc.movementComponent;
            var path = (Pathfinder) typeof(NpcMovementComponent).GetField("_pathfinder", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mover);
            FieldInfo position = typeof(MovementComponent).GetField("_ownerPosition", BindingFlags.NonPublic | BindingFlags.Instance);
            PutDoorOnPath(path, region.Zones[0]);
            position.SetValue(mover, new Vector3(390, 0, 0));
            typeof(NpcMovementComponent).GetMethod("PathToInternal", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(mover, [Yard, (short) 200, true]);
            Assert.That(position.GetValue(mover), Is.EqualTo(new Vector3(390, 0, 0)));
            Assert.That(mover.IsMoving, Is.False);
            Assert.That(path.IsWaitingAtDoor, Is.True);
        }

        private const int Border = 65536;

        [TestCase("monster")] [TestCase("companion")] [TestCase("autonomous")]
        public void TargetInTheNextZone_IsReachedOverTheBorder(string kind)
        {
            Region region = NewRegion();
            Zone west = NewZone(2, region), east = NewZone(3, region, Border);
            GameNPC npc = kind == "monster" ? Npc<Monster>(region) : Npc<Companion>(region);
            if (kind == "autonomous")
                typeof(GameBot).GetProperty(nameof(GameBot.IsAutonomousWorldBot)).SetValue(npc, true);
            Vector3 aroundTheWall = new(Border - 500, 900, 0), target = new(Border + 1000, 1000, 0);
            _mesh.Route = (zone, _, to) => zone == west ? [new(aroundTheWall, Walk), new(to, Walk)] : [new(to, Walk)];
            Pathfinder path = new(npc);

            Assert.That(Next(path, west, new(Border - 1000, 1000, 0), target), Is.EqualTo(aroundTheWall));
            Vector3 exit = Next(path, west, aroundTheWall, target);
            Assert.That(exit.X, Is.EqualTo(Border - 8).Within(1));
            Assert.That(exit.Y, Is.EqualTo(1000).Within(1));

            Vector3 entry = Next(path, west, exit, target);
            Assert.That(entry.X, Is.EqualTo(Border + 8).Within(1));
            Assert.That(Next(path, east, entry, target), Is.EqualTo(target));
            Assert.That(path.IsCrossingZones, Is.False);
        }

        [Test]
        public void MovingTargetBeyondTheBorder_KeepsTheExitUntilItIsFarAway()
        {
            Region region = NewRegion();
            Zone west = NewZone(2, region);
            NewZone(3, region, Border);
            Pathfinder path = new(Npc<Monster>(region));
            Vector3 position = new(Border - 1000, 5000, 0), target = new(Border + 1000, 5000, 0);
            Vector3 exit = Next(path, west, position, target);
            Assert.That(Next(path, west, position, target + new Vector3(0, 500, 0)), Is.EqualTo(exit));
            Assert.That(_mesh.Queries, Is.EqualTo(1));
            Assert.That(Next(path, west, position, target + new Vector3(0, 4000, 0)), Is.Not.EqualTo(exit));
            Assert.That(Next(path, west, position, new(1000, 5000, 0)), Is.EqualTo(new Vector3(1000, 5000, 0)), "the target came back");
        }

        [TestCase("no mesh")] [TestCase("far point on this side")] [TestCase("zone off")] [TestCase("no zone")]
        public void NoWayOverTheBorder_IsReportedAsNoMesh(string reason)
        {
            Region region = NewRegion();
            Zone west = NewZone(2, region), east = reason == "no zone" ? null : NewZone(3, region, Border);
            if (reason == "zone off")
                east.IsPathfindingEnabled = false;
            if (reason != "zone off")
                _mesh.Closest = (zone, point) => zone == west ? point : reason == "no mesh" ? null : new Vector3(Border - 20, point.Y, 0);
            Pathfinder path = new(Npc<Monster>(region));
            Assert.That(path.TryGetNextNode(west, new(Border - 1000, 1000, 0), new(Border + 1000, 1000, 0), out _), Is.False);
            Assert.That(path.PathfindingStatus, Is.EqualTo(PathfindingStatus.NavmeshUnavailable));
            Assert.That(path.IsCrossingZones, Is.False);
        }

        [Test]
        public void NpcCarriedAwayFromTheBorder_PlansAgain()
        {
            Region region = NewRegion();
            Zone west = NewZone(2, region);
            NewZone(3, region, Border);
            Pathfinder path = new(Npc<Monster>(region));
            Vector3 target = new(Border + 1000, 1000, 0);
            Vector3 exit = Next(path, west, new(Border - 1000, 1000, 0), target);
            Assert.That(Next(path, west, exit, target).X, Is.GreaterThan(Border));
            Assert.That(Next(path, west, new(Border - 5000, 1000, 0), target).X, Is.LessThan(Border));
        }

        [Test]
        public void MonsterAtADoor_GoesOnByItselfAfterASingleOrder()
        {
            Region region = NewRegion();
            NewZone(region: region);
            Monster npc = Npc<Monster>(region);
            var mover = (NpcMovementComponent) npc.movementComponent;
            var path = (Pathfinder) typeof(NpcMovementComponent).GetField("_pathfinder", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mover);
            PutDoorOnPath(path, region.Zones[0]);
            typeof(MovementComponent).GetField("_ownerPosition", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(mover, new Vector3(390, 0, 0));
            typeof(NpcMovementComponent).GetMethod("PathToInternal", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(mover, [Yard, (short) 200, true]);
            string State() => typeof(NpcMovementComponent).GetField("_movementState", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mover).ToString();
            Assert.That(State(), Is.EqualTo("AtDoor"), "the mover looks at the door again");
            mover.StopMoving();
            Assert.That(State(), Is.EqualTo("None"));
        }

        [Test]
        public void CompanionBoundForTheNextZone_DoesNotWalkThroughAClosedDoor()
        {
            Region region = NewRegion();
            Zone west = NewZone(2, region);
            NewZone(3, region, Border);
            Companion npc = Npc<Companion>(region);
            var mover = (NpcMovementComponent) npc.movementComponent;
            var path = (Pathfinder) typeof(NpcMovementComponent).GetField("_pathfinder", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mover);
            Vector3 target = new(Border + 1000, 0, 0), position = new(200, 0, 0);
            PutDoorOnPath(path, west, target);
            typeof(MovementComponent).GetField("_ownerPosition", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(mover, position);
            Assert.That(path.TryGetNextNode(west, position, target, out _), Is.False);
            Assert.That(path.IsCrossingZones, Is.True);
            Assert.That(path.IsBlockedByDoor, Is.True);
        }

        [Test]
        public void UnreachableExit_IsNotPlannedAgainOnEveryStep()
        {
            Region region = NewRegion();
            Zone west = NewZone(2, region);
            NewZone(3, region, Border);
            _mesh.Fails = true;
            Pathfinder path = new(Npc<Monster>(region));
            for (int i = 0; i < 5; i++)
                Assert.That(path.TryGetNextNode(west, new(1000, 1000, 0), new(Border + 1000, 1000, 0), out _), Is.False);
            Assert.That(_mesh.Queries, Is.EqualTo(1));
        }

        [Test]
        public void NpcWalkedOffALadder_IsNoLongerClimbing()
        {
            Zone zone = NewZone();
            Vector3 goal = new(900, 0, 200);
            Pathfinder path = ClimbHalfWay(Npc<Monster>(), zone, goal);
            Assert.That(Next(path, zone, new(600, 0, 100), goal), Is.EqualTo(goal));
            Assert.That(path.IsJumping, Is.False);
        }
    }
}
