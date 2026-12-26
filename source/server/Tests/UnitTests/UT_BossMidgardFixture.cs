using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.PlayerClass;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// What the tests of Midgard's boss scripts share: two test regions (the numbers of Tuscaran Glacier and Iarnvidiur's Lair), bosses,
    /// raid bots, and a navmesh that answers what the test says. No world tick runs: the tests call the scripts' own methods.
    /// </summary>
    public abstract class MidgardBossFixture
    {
        protected const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        protected const ushort GlacierId = 160, ElsewhereId = 161;

        private readonly List<GameNPC> _spawned = [];
        private EpicTestServerScope _server;
        private PetTestLanguageScope _language;
        private IPathfindingMgr _previousMesh;
        private ushort _nextId;
        protected Region Glacier { get; private set; }
        protected Region Elsewhere { get; private set; }
        protected Mesh Nav { get; private set; }

        /// <summary>The body of any boss brain. Remembers whom it cast at.</summary>
        public class Boss : GameEpicBoss
        {
            public bool Dead;
            public bool Fighting = true;
            public readonly List<GameObject> CastAt = [];
            public override bool IsAlive => !Dead;
            public override bool InCombat => Fighting;
            public override bool InCombatInLast(int milliseconds) => Fighting;
            public override bool IsCasting => false;
            public override int MaxHealth => 1000;
            public override void StartAttack(GameObject target) { }
            public override bool CastSpell(Spell spell, SpellLine line, bool checkLos) => Cast();
            public override bool CastSpell(Spell spell, SpellLine line, ISpellCastingAbilityHandler handler = null, bool checkLos = true) => Cast();
            private bool Cast()
            {
                CastAt.Add(TargetObject);
                return true;
            }
        }

        public sealed class Bot : GameBot
        {
            private Bot() : base((OfflineWorldBotRecord)null) { }
            public bool Dead;
            public int Moves;
            public override bool IsAlive => !Dead;
            public override eRealm Realm { get => eRealm.Midgard; set { } }
            public override ICharacterClass CharacterClass => new ClassWarrior();
            public override bool MoveTo(ushort regionID, int x, int y, int z, ushort heading) => Moved();
            public override bool MoveInRegion(ushort regionID, int x, int y, int z, ushort heading) => Moved();
            public override void StopMoving() { }
            public override bool IsCasting => false;
            private bool Moved()
            {
                Moves++;
                return true;
            }
        }

        public sealed class Mesh : PathfindingMgrBase
        {
            /// <summary>The way to a target: the points after the start.</summary>
            public Func<Vector3, Vector3[]> Way = to => [to];
            public override bool IsAvailable => true;
            public override bool HasNavmesh(Zone zone) => true;
            public override bool HasLineOfSight(Zone zone, Vector3 from, Vector3 to, EDtPolyFlags[] filters) => true;
            public override Vector3? GetClosestPoint(Zone zone, Vector3 position, float xRange, float yRange, float zRange, EDtPolyFlags[] filters) => position;
            public override PathfindingResult GetPathStraight(Zone zone, Vector3 from, Vector3 to, EDtPolyFlags[] filters, Span<WrappedPathfindingNode> nodes)
            {
                Vector3[] way = Way(to);
                nodes[0] = new(from, EDtPolyFlags.Walk);
                for (int i = 0; i < way.Length; i++)
                    nodes[i + 1] = new(way[i], EDtPolyFlags.Walk);
                return new(PathfindingStatus.PathFound, way.Length + 1);
            }
        }

        [SetUp]
        public void SetUpWorld()
        {
            _server = new EpicTestServerScope();
            // What a script's own adds ask for when they enter the world.
            typeof(GameServer).GetField("m_database", Any)!.SetValue(GameServer.Instance, GameServer.Database);
            typeof(GameServer).GetProperty(nameof(GameServer.NpcManager))!.SetValue(GameServer.Instance, new NpcManager(GameServer.Instance));
            _language = new PetTestLanguageScope();
            _nextId = 700;
            Glacier = NewRegion(GlacierId);
            Elsewhere = NewRegion(ElsewhereId);
            _previousMesh = PathfindingProvider.Instance;
            PathfindingProvider.SetPathfindingMgr(Nav = new Mesh());
            EpicEncounterMechanics.ResetPerEncounter();
            EpicEncounterMechanics.SetFor("AllowBotDisplacement", nameof(Boss), true);
            EncounterDisplacementRecovery.ForgetAll();
        }

        [TearDown]
        public void TearDownWorld()
        {
            foreach (GameNPC npc in _spawned)
                npc.Brain?.Stop();
            foreach (Region region in new[] { Glacier, Elsewhere })
                foreach (GameNPC npc in Spawned<GameNPC>(region))
                    npc.Brain?.Stop();
            _spawned.Clear();
            WorldMgr.Regions.Remove(GlacierId);
            WorldMgr.Regions.Remove(ElsewhereId);
            PathfindingProvider.SetPathfindingMgr(_previousMesh);
            EpicEncounterMechanics.ResetPerEncounter();
            EncounterDisplacementRecovery.ForgetAll();
            _language.Dispose();
            _server.Dispose();
        }

        private static Region NewRegion(ushort id)
        {
            Region region = new(new RegionData { Id = id, Name = "Boss test", Description = "Boss test", Mobs = [] });
            region.Zones.Add(new Zone(region, id, "Boss test", 0, 0, 65536, 65536, id, false, 0, false, 0, 0, 0, 0, 0) { IsPathfindingEnabled = true });
            WorldMgr.Regions[id] = region;
            return region;
        }

        protected T Put<T>(Region region, int x, int y, int z) where T : GameNPC, new() => Place(new T(), region, x, y, z);

        protected Bot Raider(Region region, int x, int y, int z)
        {
            Bot bot = (Bot)RuntimeHelpers.GetUninitializedObject(typeof(Bot));
            typeof(GameNPC).GetField("m_brains", Any)!.SetValue(bot, new ArrayList());
            typeof(GameLiving).GetField("<TempProperties>k__BackingField", Any)!.SetValue(bot, new PropertyCollection());
            bot.effectListComponent = EffectListComponent.Create(bot);
            bot.movementComponent = new NpcMovementComponent(bot);
            ((GameLiving)bot).movementComponent = bot.movementComponent;
            return Place(bot, region, x, y, z);
        }

        /// <summary>In the world as after AddToWorld, without the script's database work, and filed where the scripts look.</summary>
        private T Place<T>(T npc, Region region, int x, int y, int z) where T : GameNPC
        {
            npc.movementComponent.FixedSpeed = true; // The speed calculators are not loaded in the tests.
            npc.CurrentRegion = region;
            npc.X = x;
            npc.Y = y;
            npc.Z = z;
            npc.movementComponent.ForceUpdatePosition();
            npc.SpawnPoint = new Point3D(x, y, z);
            npc.ObjectID = 0;
            Assert.That(typeof(Region).GetMethod("AddObject", Any)!.Invoke(region, [npc]), Is.True);
            npc.ObjectState = GameObject.eObjectState.Active;
            npc.SubZoneObject = new SubZoneObject(npc);
            Assert.That(region.Zones[0].AddObject(npc), Is.True);
            SubZoneObject sub = npc.SubZoneObject;
            sub.DestinationSubZone.AddObject(sub.Node);
            region.Zones[0].OnObjectAddedToZone();
            sub.OnSubZoneRelocation();
            _spawned.Add(npc);
            return npc;
        }

        protected static T Give<T>(GameNPC body, T brain) where T : StandardMobBrain
        {
            brain.Body = body;
            typeof(GameNPC).GetField("m_ownBrain", Any)!.SetValue(body, brain);
            brain.FSM.SetCurrentState(eFSMStateType.WAKING_UP);
            return brain;
        }

        /// <summary>The boss hates the raider and faces him.</summary>
        protected static void Fight(StandardMobBrain brain, GameLiving raider)
        {
            brain.AddToAggroList(raider, 100);
            brain.Body.TargetObject = raider;
        }

        protected static List<T> Spawned<T>(Region region) where T : GameNPC
        {
            List<T> found = [];
            foreach (GameNPC npc in WorldMgr.GetNPCsFromRegion(region.ID))
                if (npc is T wanted)
                    found.Add(wanted);
            return found;
        }

        // By name, so that a member can be read whether it belongs to the brain or is shared.
        protected static object Read(object from, string member) =>
            from.GetType().GetField(member, Any) is FieldInfo field ? field.GetValue(from) : from.GetType().GetProperty(member, Any)!.GetValue(from);

        protected static void Write(object to, string member, object value)
        {
            if (to.GetType().GetField(member, Any) is FieldInfo field) field.SetValue(to, value);
            else to.GetType().GetProperty(member, Any)!.SetValue(to, value);
        }

        protected static object Call(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, Any)!.Invoke(target, args);

        protected static object Timer(object brain, string callback) => Call(brain, callback, new object[] { null });
    }
}
