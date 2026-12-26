using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.PlayerClass;
using DOL.GS.Spells;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// A realm buff lands as OpenDAoC-Core does it (4d486cd32): a single-target buff on its target alone, also when that is
    /// the caster, and a buff with a radius on every friend in the radius. Bots buff their group one member at a time, so
    /// a point-blank buff that missed a member would be recast without end (2026-11-02 overnight run).
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_RealmBuffTargets
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private Region _region;
        private Zone _zone;
        private ushort _nextId = 700;
        private EpicTestServerScope _server;

        public sealed class Bot : GameBot
        {
            private Bot() : base((OfflineWorldBotRecord)null) { }
            public override bool IsAlive => true;
            public override eRealm Realm { get => eRealm.Midgard; set { } }
            public override ICharacterClass CharacterClass => new ClassWarrior();
        }

        public sealed class Orb : GameNPC
        {
            public override bool IsAlive => true;
        }

        [SetUp]
        public void SetUp()
        {
            _server = new EpicTestServerScope();
            _region = new Region(new RegionData { Id = 62, Name = "Buff test", Description = "Buff test", Mobs = [] });
            _zone = new Zone(_region, 62, "Buff test", 0, 0, 65536, 65536, 62, false, 0, false, 0, 0, 0, 0, 0);
            _region.Zones.Add(_zone);
        }

        [TearDown]
        public void TearDown() => _server.Dispose();

        private T Npc<T>(int x, int y, int z) where T : GameNPC
        {
            T npc = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
            typeof(GameNPC).GetField("m_brains", Hidden)!.SetValue(npc, new ArrayList());
            typeof(GameLiving).GetField("<TempProperties>k__BackingField", Hidden)!.SetValue(npc, new PropertyCollection());
            npc.effectListComponent = EffectListComponent.Create(npc);
            npc.CurrentRegion = _region;
            npc.movementComponent = new NpcMovementComponent(npc);
            ((GameLiving)npc).movementComponent = npc.movementComponent;
            npc.X = x; npc.Y = y; npc.Z = z;
            npc.movementComponent.ForceUpdatePosition();
            npc.SpawnPoint = new Point3D(x, y, z);
            npc.ObjectID = _nextId++;
            npc.ObjectState = GameObject.eObjectState.Active;
            npc.SubZoneObject = new SubZoneObject(npc);
            File(npc);
            return npc;
        }

        /// <summary>Files an actor in its subzone (what ZoneService does on a tick), so GetNPCsInRadius finds it.</summary>
        private void File(GameObject obj)
        {
            Assert.That(_zone.AddObject(obj), Is.True);
            SubZoneObject sub = obj.SubZoneObject;
            sub.DestinationSubZone.AddObject(sub.Node);
            _zone.OnObjectAddedToZone();
            sub.OnSubZoneRelocation();
        }

        private sealed class Handler(GameLiving caster, Spell spell) : SpellHandler(caster, spell, new SpellLine("Buffs", "Buffs", "Buffs", true))
        {
            public readonly List<GameLiving> Reached = new();
            public override void ApplyEffectOnTarget(GameLiving target) => Reached.Add(target);
            protected override bool CheckSpellResist(GameLiving target) => false;
        }

        private static Spell Buff(int range, int radius) => new(new DbSpell
        {
            Type = eSpellType.StrengthConstitutionBuff.ToString(), Target = "Realm", Range = range, Radius = radius, Value = 50, Duration = 1200
        }, 50);

        [Test]
        public void ASingleTargetBuffOnTheCasterStaysOnTheCaster()
        {
            var caster = Npc<Bot>(10_000, 10_000, 1_000);
            var member = Npc<Bot>(10_100, 10_000, 1_000);
            var group = new Group(caster);
            typeof(Group).GetField("_groupMembers", Hidden)!.SetValue(group, new List<GameLiving> { caster, member });
            caster.Group = member.Group = group;

            var onSelf = new Handler(caster, Buff(1500, 0));
            onSelf.StartSpell(caster);
            var onMember = new Handler(caster, Buff(1500, 0));
            onMember.StartSpell(member);

            Assert.Multiple(() =>
            {
                Assert.That(onSelf.Reached, Is.EqualTo(new GameLiving[] { caster }));
                Assert.That(onMember.Reached, Is.EqualTo(new GameLiving[] { member }));
            });
        }

        [Test]
        public void APointBlankBuffReachesEveryFriendInItsRadius()
        {
            // Archangel's Allotment (75007): realm target, no range, radius 1,000.
            var caster = Npc<Bot>(10_000, 10_000, 1_000);
            var near = Npc<Bot>(10_900, 10_000, 1_000);
            var far = Npc<Bot>(11_200, 10_000, 1_000);
            var monster = Npc<Orb>(10_100, 10_000, 1_000);

            var handler = new Handler(caster, Buff(0, 1000));
            handler.StartSpell(caster);

            Assert.That(handler.Reached, Is.EquivalentTo(new GameLiving[] { caster, near }), "neither the friend out of reach nor the monster");
        }
    }
}
