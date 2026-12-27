using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.PacketHandler;
using DOL.GS.PropertyCalc;
using DOL.Logging;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// A test world for the boss scripts of Caer Sidi: region 60, listed in WorldMgr so that the scripts find each other by
    /// region, and a game clock the test sets. No world tick, combat or real pathing runs.
    /// </summary>
    public abstract class UT_BossCaerSidiFixture
    {
        protected const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        protected const ushort CaerSidi = 60;

        protected Region _region;
        private EpicTestServerScope _server;
        private long _clock;

        /// <summary>A gamebot that only counts its teleports.</summary>
        public class Bot : GameBot
        {
            protected Bot() : base((OfflineWorldBotRecord)null) { }
            public bool Dead;
            public int Moves;
            public override bool IsAlive => !Dead;
            public override eRealm Realm { get => eRealm.Albion; set { } }
            public override bool IsCasting => false;
            public override void StopMoving() { }
            public override bool MoveInRegion(ushort regionID, int x, int y, int z, ushort heading)
            {
                Moves++;
                X = x; Y = y; Z = z;
                return true;
            }
        }

        public sealed class Player : GamePlayer
        {
            private Player() : base(null, null) { }
            public int Moves;
            public Vector3 MovedTo;
            public override bool IsAlive => true;
            public override bool MoveTo(ushort regionID, int x, int y, int z, ushort heading)
            {
                Moves++;
                MovedTo = new(x, y, z);
                return true;
            }
        }

        public class Mob : GameNPC
        {
            public bool Dead;
            public override bool IsAlive => !Dead;
            public override void StartAttack(GameObject target) { }
        }

        /// <summary>Records every line a real player's client is sent.</summary>
        public class Recorder : DispatchProxy
        {
            public readonly List<string> Messages = [];
            protected override object Invoke(MethodInfo method, object[] args)
            {
                if (method.Name == nameof(IPacketLib.SendMessage) && args.Length > 0 && args[0] is string text)
                    Messages.Add(text);
                return method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;
            }
        }

        [OneTimeSetUp]
        public void InitializeLogging() => LoggerManager.InitializeWithExplicitLibrary(null, LogLibrary.None);

        [SetUp]
        public void SetUpWorld()
        {
            _server = new EpicTestServerScope();
            typeof(GameServer).GetProperty(nameof(GameServer.NpcManager))!.SetValue(GameServer.Instance, NoAmbientTexts());
            _clock = GameLoop.GameLoopTime;
            Now = 1_000_000;
            _region = new Region(new RegionData { Id = CaerSidi, Name = "Caer Sidi test", Description = "Caer Sidi test", Mobs = [] });
            _region.Zones.Add(new Zone(_region, CaerSidi, "Caer Sidi test", 0, 0, 65536, 65536, CaerSidi, false, 0, false, 0, 0, 0, 0, 0));
            Assert.That(WorldMgr.Regions.ContainsKey(CaerSidi), Is.False, "another test left its region behind");
            WorldMgr.Regions[CaerSidi] = _region;
            EpicEncounterMechanics.ResetPerEncounter();
            EncounterDisplacementRecovery.ForgetAll();
        }

        [TearDown]
        public void TearDownWorld()
        {
            WorldMgr.Regions.Remove(CaerSidi);
            EpicEncounterMechanics.ResetPerEncounter();
            EncounterDisplacementRecovery.ForgetAll();
            PathfindingProvider.SetPathfindingMgr(null);
            Now = _clock;
            _server.Dispose();
        }

        /// <summary>What a spawn asks for its idle chatter; the real one reads the database.</summary>
        private static NpcManager NoAmbientTexts()
        {
            var texts = (MobAmbientBehaviourManager)RuntimeHelpers.GetUninitializedObject(typeof(MobAmbientBehaviourManager));
            typeof(MobAmbientBehaviourManager).GetField("<AmbientBehaviour>k__BackingField", Hidden)!
                .SetValue(texts, new Dictionary<string, DbMobXAmbientBehavior[]>());
            var manager = (NpcManager)RuntimeHelpers.GetUninitializedObject(typeof(NpcManager));
            typeof(NpcManager).GetField("<AmbientBehaviour>k__BackingField", Hidden)!.SetValue(manager, texts);
            return manager;
        }

        protected static long Now
        {
            get => GameLoop.GameLoopTime;
            set => typeof(GameLoop).GetProperty(nameof(GameLoop.GameLoopTime))!.SetValue(null, value);
        }

        protected T Npc<T>(int x, int y, int z) where T : GameNPC
        {
            T npc = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
            typeof(GameNPC).GetField("m_brains", Hidden)!.SetValue(npc, new ArrayList());
            typeof(GameNPC).GetField("m_spells", Hidden)!.SetValue(npc, new List<Spell>());
            typeof(GameLiving).GetField("<TempProperties>k__BackingField", Hidden)!.SetValue(npc, new PropertyCollection());
            npc.effectListComponent = EffectListComponent.Create(npc);
            npc.attackComponent = new AttackComponent(npc);
            npc.styleComponent = StyleComponent.Create(npc);
            ((GameLiving)npc).castingComponent = npc.castingComponent = (NpcCastingComponent)CastingComponent.Create(npc);
            npc.CurrentRegion = _region;
            npc.movementComponent = new NpcMovementComponent(npc);
            ((GameLiving)npc).movementComponent = npc.movementComponent;
            npc.X = x; npc.Y = y; npc.Z = z;
            npc.movementComponent.ForceUpdatePosition();
            npc.SpawnPoint = new Point3D(x, y, z);
            npc.Name = typeof(T).Name;
            Enter(npc);
            return npc;
        }

        protected Player Human(int x, int y, int z, out Recorder heard)
        {
            var player = (Player)RuntimeHelpers.GetUninitializedObject(typeof(Player));
            var packets = DispatchProxy.Create<IPacketLib, Recorder>();
            heard = (Recorder)(object)packets;
            typeof(GamePlayer).GetField("m_client", Hidden)!.SetValue(player, new BotDummyClient { Out = packets });
            typeof(GameLiving).GetField("<TempProperties>k__BackingField", Hidden)!.SetValue(player, new PropertyCollection());
            player.effectListComponent = EffectListComponent.Create(player);
            player.CurrentRegion = _region;
            player.X = x; player.Y = y; player.Z = z;
            Enter(player);
            return player;
        }

        /// <summary>Files an actor in the region and its subzone (what the zone service does on a tick).</summary>
        private void Enter(GameObject obj)
        {
            typeof(Region).GetMethod("AddObject", Hidden)!.Invoke(_region, [obj]);
            obj.ObjectState = GameObject.eObjectState.Active;
            obj.SubZoneObject = new SubZoneObject(obj);
            Zone zone = _region.Zones[0];
            Assert.That(zone.AddObject(obj), Is.True);
            SubZoneObject sub = obj.SubZoneObject;
            sub.DestinationSubZone.AddObject(sub.Node);
            zone.OnObjectAddedToZone();
            sub.OnSubZoneRelocation();
        }

        /// <summary>For NPCs a script puts in the world itself: a stand-in for each property calculator the server would have
        /// loaded. Dispose it to take them out again.</summary>
        protected static IDisposable PropertyCalculators() => new Calculators();

        public class ZeroCalculator : DispatchProxy
        {
            protected override object Invoke(MethodInfo method, object[] args) =>
                method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;
        }

        private sealed class Calculators : IDisposable
        {
            private readonly IPropertyCalculator[] _table = (IPropertyCalculator[])typeof(GameLiving)
                .GetField("m_propertyCalc", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
            private readonly List<int> _added = [];

            public Calculators()
            {
                for (int i = 0; i < _table!.Length; i++)
                {
                    if (_table[i] != null) continue;
                    _table[i] = DispatchProxy.Create<IPropertyCalculator, ZeroCalculator>();
                    _added.Add(i);
                }
            }

            public void Dispose() => _added.ForEach(i => _table[i] = null);
        }

        protected static TBrain Brain<TBrain>(GameNPC body) where TBrain : StandardMobBrain, new()
        {
            var brain = new TBrain { Body = body };
            typeof(GameNPC).GetField("m_ownBrain", Hidden)!.SetValue(body, brain);
            return brain;
        }

        /// <summary>Puts the pet of <paramref name="owner"/> in the world.</summary>
        protected Mob Pet(GameLiving owner, int x, int y, int z)
        {
            Mob pet = Npc<Mob>(x, y, z);
            var brain = (ControlledMobBrain)RuntimeHelpers.GetUninitializedObject(typeof(ControlledMobBrain));
            typeof(ControlledMobBrain).GetField("m_owner", Hidden)!.SetValue(brain, owner);
            typeof(GameNPC).GetField("m_ownBrain", Hidden)!.SetValue(pet, brain);
            brain.Body = pet;
            return pet;
        }
    }
}
