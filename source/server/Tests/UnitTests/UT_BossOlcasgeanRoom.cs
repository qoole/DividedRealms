using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.Styles;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>
    /// Olcasgean's room (OlcasgeanAndPrimals.cs) in a test region: the Air and Fire primals' loop, the Water primal's escape,
    /// the Earth primal's root, what the Earthmenders heal, and that two rooms share nothing. The clock and the movement are
    /// stepped by hand; no world tick runs.
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossOlcasgeanRoom
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly PropertyInfo Clock = typeof(GameLoop).GetProperty(nameof(GameLoop.GameLoopTime));
        private static readonly Array Calculators = (Array)typeof(GameLiving).GetField("m_propertyCalc", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
        private Array _oldCalculators;
        private EpicTestServerScope _server;
        private PetTestLanguageScope _language;
        private Region _region;
        private long _oldTime;

        public sealed class TestAir : AirPrimal
        {
            public override bool CastSpell(Spell spell, SpellLine line, ISpellCastingAbilityHandler handler = null, bool checkLos = true) => false;
        }
        public sealed class TestFire : FirePrimal
        {
            public override bool CastSpell(Spell spell, SpellLine line, ISpellCastingAbilityHandler handler = null, bool checkLos = true) => false;
        }
        public sealed class TestWater : WaterPrimal
        {
            public Vector3? MovedTo;
            public override bool CastSpell(Spell spell, SpellLine line, ISpellCastingAbilityHandler handler = null, bool checkLos = true) => false;
            public override bool MoveInRegion(ushort regionID, int x, int y, int z, ushort heading)
            {
                MovedTo = new Vector3(x, y, z);
                return true;
            }
        }
        public class Caster : GameNPC
        {
            public readonly List<GameObject> CastOn = [];
            public readonly List<Spell> Cast = [];
            public bool Recasting;
            public override bool IsInstantHarmfulSpellCastingLocked => false;
            public override bool CastSpell(Spell spell, SpellLine line, ISpellCastingAbilityHandler handler = null, bool checkLos = true)
            {
                CastOn.Add(TargetObject);
                Cast.Add(spell);
                return true;
            }
            public override bool CastSpell(Spell spell, SpellLine line, bool checkLos) => CastSpell(spell, line, null, checkLos);
        }
        public sealed class TestEarth : EarthPrimal { }
        public sealed class TestOlcasgean : Olcasgean
        {
            public int Deaths;
            public override void Die(GameObject killer) => Deaths++;
        }
        public sealed class TestCopy : Olcasgean2
        {
            public int Deaths;
            public override void Die(GameObject killer) => Deaths++;
        }
        public sealed class Bot : GameBot
        {
            private Bot() : base((OfflineWorldBotRecord)null) { }
        }

        [SetUp]
        public void SetUp()
        {
            DOL.Logging.LoggerManager.InitializeWithExplicitLibrary(null, DOL.Logging.LogLibrary.None);
            _oldTime = GameLoop.GameLoopTime;
            _oldCalculators = (Array)Calculators!.Clone();
            GameLiving.LoadCalculators();
            _server = new EpicTestServerScope();
            _language = new PetTestLanguageScope();
            _region = NewRegion(62);
            Clock.SetValue(null, 1_000_000L);
        }

        [TearDown]
        public void TearDown()
        {
            Clock.SetValue(null, _oldTime);
            Array.Copy(_oldCalculators, Calculators!, _oldCalculators.Length);
            _language.Dispose();
            _server.Dispose();
        }

        private static Region NewRegion(ushort id)
        {
            var region = new Region(new RegionData { Id = id, Name = "Galladoria test", Description = "Galladoria test", Mobs = [] });
            region.Zones.Add(new Zone(region, id, "Galladoria test", 0, 0, 65536, 65536, id, false, 0, false, 0, 0, 0, 0, 0));
            return region;
        }

        private T Npc<T>(int x, int y, int z, Region region = null) where T : GameNPC, new()
        {
            var npc = new T { X = x, Y = y, Z = z, CurrentRegion = region ?? _region, Level = 80 };
            npc.movementComponent.ForceUpdatePosition();
            npc.SpawnPoint = new Point3D(x, y, z);
            npc.ObjectState = GameObject.eObjectState.Active;
            npc.Health = npc.MaxHealth;
            npc.SubZoneObject = new SubZoneObject(npc);
            Region home = npc.CurrentRegion;
            Assert.That(typeof(Region).GetMethod("AddObject", Hidden)!.Invoke(home, [npc]), Is.True);
            Zone zone = home.Zones[0];
            Assert.That(zone.AddObject(npc), Is.True);
            SubZoneObject sub = npc.SubZoneObject;
            sub.DestinationSubZone.AddObject(sub.Node);
            zone.OnObjectAddedToZone();
            sub.OnSubZoneRelocation();
            return npc;
        }

        private static TBrain Brain<TBrain>(GameNPC body) where TBrain : StandardMobBrain, new()
        {
            var brain = new TBrain();
            body.SetOwnBrain(brain);
            return brain;
        }

        private static object Call(object target, string method) => target.GetType().GetMethod(method, Hidden)!.Invoke(target, [null]);
        private static bool Flag(object target, string field) => (bool)target.GetType().GetField(field, Hidden)!.GetValue(target);
        private static void Wait(long milliseconds) => Clock.SetValue(null, GameLoop.GameLoopTime + milliseconds);
        private static void SetHealth(GameNPC npc, int percent) => npc.Health = npc.MaxHealth * percent / 100;

        // ---- the loops -----------------------------------------------------------------------------------------------

        /// <summary>Flies for <paramref name="seconds"/>, thinking every <paramref name="think"/>; the points it came to, in order.</summary>
        private static List<int> Fly(GameNPC npc, StandardMobBrain brain, (int X, int Y, int Z)[] points, int seconds, int think, out int stops)
        {
            var visited = new List<int>();
            stops = 0;
            int last = -1;
            for (int ms = 0; ms < seconds * 1000; ms += 100)
            {
                if (ms % think == 0) brain.Think();
                npc.movementComponent.Tick();
                if (ms > 0 && !npc.IsMoving) stops++;
                Wait(100);
                int at = Array.FindIndex(points, p => npc.IsWithinRadius(new Point3D(p.X, p.Y, p.Z), 30));
                if (at >= 0 && at != last) visited.Add(at); // twice in a row: it turned back
                last = at;
            }
            return visited;
        }

        [Test]
        public void TheAirPrimalFliesItsLoopWithoutStoppingAndAlwaysFromTheStart()
        {
            var first = Npc<TestAir>(39713, 61264, 12372);
            first.AddToWorld();
            var points = AirPrimal.PatrolPoints;
            var visited = Fly(first, (AirPrimalBrain)first.Brain, points, 90, 2000, out int stops);
            Assert.That(stops, Is.Zero, "it never stands still");
            Assert.That(visited.Count, Is.GreaterThan(points.Length), "more than one lap");
            Assert.That(visited, Is.EqualTo(Enumerable.Range(0, visited.Count).Select(i => i % points.Length)), "every point in order");

            var second = Npc<TestAir>(39713, 61264, 12372);
            second.AddToWorld();
            Assert.That(Fly(second, (AirPrimalBrain)second.Brain, points, 10, 2000, out _)[0], Is.Zero, "another one begins at the start");
        }

        [Test]
        public void TheFirePrimalWalksOnWhenItsFightEnds()
        {
            var fire = Npc<TestFire>(39481, 63240, 11699);
            fire.AddToWorld();
            var brain = (FirePrimalBrain)fire.Brain;
            var raider = Npc<Caster>(39600, 62600, 11690);
            raider.Realm = eRealm.Albion;
            raider.IsConfused = true; // a monster fights a plain NPC only when one of them is confused
            var visited = Fly(fire, brain, FirePrimal.PatrolPoints, 7, 2500, out _);
            brain.AddToAggroList(raider, 100);
            visited.AddRange(Fly(fire, brain, FirePrimal.PatrolPoints, 20, 2500, out int stops));
            Assert.That((brain.FSM.GetCurrentState().StateType, stops), Is.EqualTo((eFSMStateType.AGGRO, 0)), "it walks its loop while it fights");
            // Nobody hits it: after 25 s it leaves the fight, somewhere between two points.
            visited.AddRange(Fly(fire, brain, FirePrimal.PatrolPoints, 40, 2500, out stops));
            Assert.That(brain.HasAggro, Is.False);
            Assert.That(stops, Is.Zero);
            Assert.That(visited.Count, Is.GreaterThanOrEqualTo(8), "about 4,000 round at 200: two laps and more");
            Assert.That(visited, Is.EqualTo(Enumerable.Range(0, visited.Count).Select(i => i % 4)), "it never turns back");
        }

        // ---- two rooms -----------------------------------------------------------------------------------------------

        [Test]
        public void EachRoomCountsItsOwnDeadPrimals()
        {
            Region other = NewRegion(63);
            // His room's NPCs load in any order: the first Olcasgean is here before the one that starts the event.
            var olcasgean = Npc<Olcasgean>(39237, 62644, 11685);
            Assert.That(OIBrain.Of(olcasgean), Is.Null);
            var here = Brain<OIBrain>(Npc<OlcasgeanInitializator>(41116, 64419, 12746));
            var there = Brain<OIBrain>(Npc<OlcasgeanInitializator>(41116, 64419, 12746, other));
            var primal = Npc<TestAir>(39713, 61264, 12372);
            Assert.That(OIBrain.Of(primal), Is.SameAs(here));
            Assert.That(OIBrain.Of(Npc<TestAir>(39713, 61264, 12372, other)), Is.SameAs(there));
            for (int i = 0; i < 4; i++) OIBrain.Of(primal).CountDeadPrimal();
            Assert.That((here.DeadPrimalsCount, there.DeadPrimalsCount), Is.EqualTo((4, 0)));

            var copy = Brain<OlcasgeanBrain2>(Npc<Olcasgean2>(40170, 62600, 11681));
            var otherCopy = Brain<OlcasgeanBrain2>(Npc<Olcasgean2>(40170, 62600, 11681, other));
            copy.Think();
            otherCopy.Think();
            Assert.That((Flag(copy, "wake_up_boss2"), Flag(otherCopy, "wake_up_boss2")), Is.EqualTo((true, false)));
            here.ResetEvent();
            Assert.That(here.DeadPrimalsCount, Is.Zero);
        }

        [Test]
        public void TheTwoBodiesShareEveryBlowButTheOneThatKills()
        {
            var olcasgean = Npc<TestOlcasgean>(39237, 62644, 11685);
            var copy = Npc<TestCopy>(40170, 62600, 11681);
            olcasgean.TakeDamage(null, eDamageType.Body, 1_000, 0);
            Assert.That(copy.Health, Is.EqualTo(copy.MaxHealth - 1_000));
            copy.TakeDamage(null, eDamageType.Body, 1_000, 0);
            Assert.That(olcasgean.Health, Is.EqualTo(copy.MaxHealth - 2_000));

            // A death is processed later. It ends the other body only if it finds that one alive.
            copy.TakeDamage(null, eDamageType.Body, copy.Health, 0);
            Assert.That((copy.Health, copy.Deaths, olcasgean.IsAlive), Is.EqualTo((0, 1, true)));
            copy.Health = olcasgean.Health;
            olcasgean.TakeDamage(null, eDamageType.Body, olcasgean.Health, 0);
            Assert.That((olcasgean.Health, olcasgean.Deaths, copy.IsAlive), Is.EqualTo((0, 1, true)));
        }

        // ---- the Water primal ----------------------------------------------------------------------------------------

        private TestWater Water(out WaterPrimalBrain brain)
        {
            var water = Npc<TestWater>(39547, 62071, 11688);
            brain = Brain<WaterPrimalBrain>(water);
            return water;
        }

        [Test]
        public void AStunLandsOnTheWaterPrimalOnlyWhileItPreparesItsEscapeAndStopsItForTheFight()
        {
            var water = Water(out var brain);
            SetHealth(water, 11);
            brain.OnHurt();
            Assert.That(water.HasAbility(Abilities.CCImmunity), Is.True, "above 10%: no stun");

            SetHealth(water, 10);
            brain.OnHurt();
            Assert.That(brain.IsPreparingEscape, Is.True);
            Assert.That((water.HasAbility(Abilities.CCImmunity), water.HasAbility(Abilities.StunImmunity)), Is.EqualTo((false, false)), "a stun lands");
            Assert.That((water.HasAbility(Abilities.MezzImmunity), water.HasAbility(Abilities.RootImmunity)), Is.EqualTo((true, true)), "nothing else does");

            Wait(4_000);
            Assert.That(Call(brain, "PrepareEscape"), Is.Positive, "still waiting");
            water.IsStunned = true;
            Assert.That(Call(brain, "PrepareEscape"), Is.Zero);
            water.IsStunned = false;
            Assert.That(water.HasAbility(Abilities.CCImmunity), Is.True, "immune again");
            Wait(10_000);
            SetHealth(water, 5);
            brain.OnHurt();
            Assert.That((brain.IsPreparingEscape, brain.IsRegenerating, water.MovedTo), Is.EqualTo((false, false, (Vector3?)null)), "no second try in this fight");
        }

        [Test]
        public void WithoutAStunItRegeneratesInTheWaterfallUntilSomeoneHitsIt()
        {
            var water = Water(out var brain);
            brain.AddToAggroList(Npc<Caster>(39600, 62000, 11688), 100);
            SetHealth(water, 10);
            brain.OnHurt();
            Wait(5_000);
            Assert.That(Call(brain, "PrepareEscape"), Is.Zero);
            Assert.That(water.MovedTo, Is.EqualTo(new Vector3(39652, 60831, 11893)));
            Assert.That((brain.IsRegenerating, brain.HasAggro), Is.EqualTo((true, false)));
            Assert.That(water.HasAbility(Abilities.CCImmunity), Is.True, "too late for a stun");

            int health = water.Health;
            Assert.That(Call(brain, "Regenerate"), Is.EqualTo(2_000));
            Assert.That(water.Health - health, Is.EqualTo(water.MaxHealth / 20), "5%");
            Call(brain, "Regenerate");
            Assert.That(water.HealthPercent, Is.EqualTo(20));

            brain.OnHurt();
            Assert.That(brain.IsRegenerating, Is.False, "a hit ends it");
            Assert.That(Call(brain, "Regenerate"), Is.Zero);
            Assert.That(water.HealthPercent, Is.EqualTo(20));
            SetHealth(water, 9);
            brain.OnHurt();
            Assert.That(brain.IsPreparingEscape, Is.True, "at 10% it tries again");
        }

        [Test]
        public void LeftAloneItRegeneratesToFullAndFightsOn()
        {
            var water = Water(out var brain);
            SetHealth(water, 10);
            brain.OnHurt();
            Wait(5_000);
            Call(brain, "PrepareEscape");
            int turns = 1;
            while ((int)Call(brain, "Regenerate") > 0 && turns < 100) turns++;
            Assert.That((turns, water.Health, brain.IsRegenerating), Is.EqualTo((18, water.MaxHealth, false)), "18 x 5%");
        }

        [Test]
        public void ItsEscapeIsItsOwnAndEndsWithItsLife()
        {
            var water = Water(out var brain);
            Water(out var otherBrain);
            SetHealth(water, 10);
            brain.OnHurt();
            Assert.That((brain.IsPreparingEscape, otherBrain.IsPreparingEscape), Is.EqualTo((true, false)));
            water.Health = 0;
            Wait(5_000);
            Assert.That(Call(brain, "PrepareEscape"), Is.Zero);
            Assert.That(water.MovedTo, Is.Null);
        }

        [Test]
        public void ABlowMakesItTryToEscapeAndABlowInTheWaterfallStopsTheHealing()
        {
            var water = Water(out var brain);
            var bot = (Bot)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Bot));
            typeof(GameNPC).GetField("m_brains", Hidden)!.SetValue(bot, new System.Collections.ArrayList());
            SetHealth(water, 50);
            water.TakeDamage(bot, eDamageType.Slash, water.MaxHealth * 2 / 5, 0);
            Assert.That((water.HealthPercent, brain.IsPreparingEscape), Is.EqualTo(((byte)10, true)));
            Wait(5_000);
            Call(brain, "PrepareEscape");
            water.TakeDamage(bot, eDamageType.Slash, 0, 0);
            Assert.That(brain.IsRegenerating, Is.True, "a miss or a resist does not stop it");
            water.TakeDamage(bot, eDamageType.Slash, 1, 0);
            Assert.That(brain.IsRegenerating, Is.False);
        }

        [Test]
        public void RemovedFromTheWorldItNeitherEscapesNorHeals()
        {
            var water = Water(out var brain);
            SetHealth(water, 10);
            brain.OnHurt();
            Wait(5_000);
            water.ObjectState = GameObject.eObjectState.Inactive;
            Assert.That((Call(brain, "PrepareEscape"), water.MovedTo), Is.EqualTo(((object)0, (Vector3?)null)));
            water.ObjectState = GameObject.eObjectState.Active;
            Call(brain, "PrepareEscape");
            Assert.That(brain.IsRegenerating, Is.True);
            water.ObjectState = GameObject.eObjectState.Inactive;
            int health = water.Health;
            Assert.That((Call(brain, "Regenerate"), water.Health), Is.EqualTo(((object)0, health)));
        }

        [Test]
        public void ADeadRaiderDoesNotEndItsTeleports()
        {
            var water = Water(out var brain);
            var raider = Npc<Caster>(39600, 62000, 11688);
            brain.AddToAggroList(raider, 100);
            var marked = (List<GameLiving>)typeof(WaterPrimalBrain).GetField("Port_Enemys", Hidden)!.GetValue(brain);
            var dead = Npc<Caster>(39600, 62050, 11688);
            dead.Health = 0;
            marked.Add(dead);
            typeof(WaterPrimalBrain).GetField("IsTargetTeleported", Hidden)!.SetValue(brain, true);
            Call(brain, "PickTeleportPlayer");
            Assert.That((marked.Count, Flag(brain, "IsTargetTeleported")), Is.EqualTo((0, false)), "the next one can be picked");
        }

        // ---- the raid's stun -----------------------------------------------------------------------------------------

        private static Spell Stun(double castTime, int level, int id, int radius = 0) => new(new DbSpell
        {
            Name = "Test stun", SpellID = id, Type = nameof(eSpellType.Stun), Target = nameof(eSpellTarget.ENEMY), Range = 1500, CastTime = castTime,
            Duration = 9, Radius = radius
        }, level);

        [Test]
        public void RaidersWantAStunOnItOnlyInThatWindow()
        {
            var water = Water(out var brain);
            Assert.That(EpicEncounterTactics.WantsStun(water), Is.False);
            SetHealth(water, 10);
            brain.OnHurt();
            Assert.That(EpicEncounterTactics.WantsStun(water), Is.True);
            water.IsStunned = true;
            Assert.That(EpicEncounterTactics.WantsStun(water), Is.False, "one is enough");
            Assert.That(EpicEncounterTactics.AllDungeonRules.Single(r => r.Encounter == "PrimalOrder").Control, Is.Not.Null);

            Spell slow = Stun(3, 40, 1), quick = Stun(2, 20, 2), high = Stun(1, 60, 3), area = Stun(0, 10, 4, 350);
            Spell[] book = [slow, quick, high, area];
            Assert.That(EpicEncounterTactics.QuickestStun(book, 50, _ => true), Is.SameAs(quick));
            Assert.That(EpicEncounterTactics.QuickestStun(book, 50, s => s != quick), Is.SameAs(slow), "the other one is on its recast");
            Assert.That(EpicEncounterTactics.QuickestStun(book, 5, _ => true), Is.Null);
        }

        [Test]
        public void AStunStyleIsKnownByItsProc()
        {
            static Style Hit(string proc)
            {
                var style = new Style(new DbStyle { Name = "Test style", ID = 1, SpecKeyName = "Shields", SpecLevelRequirement = 1 }, null);
                style.Procs.Add(new StyleProcInfo(new Spell(new DbSpell { SpellID = 9, Name = proc, Type = proc, Target = "Enemy" }, 1), 0, 100));
                return style;
            }
            Assert.That((BotMeleeStylePolicy.Stuns(Hit("StyleStun")), BotMeleeStylePolicy.Stuns(Hit("StyleSpeedDecrease")), BotMeleeStylePolicy.Stuns(null)),
                Is.EqualTo((true, false, false)));
        }

        // ---- the Earth primal and its Earthmenders --------------------------------------------------------------------

        [Test]
        public void TheEarthPrimalsRootIsOneOfItsSpells()
        {
            var earth = Npc<TestEarth>(39727, 62620, 11684);
            earth.AddToWorld();
            Spell root = earth.InstantHarmfulSpells?.SingleOrDefault(s => s.Name == "Roots from Earth");
            Assert.That(root, Is.Not.Null, "cast like any spell of his, whenever its recast is ready");
            Assert.That(root.RecastDelay, Is.InRange(15_000, 25_000));
        }

        [TestCase(typeof(GuardianEarthmenderBrain))]
        [TestCase(typeof(MagicalEarthmenderBrain))]
        [TestCase(typeof(NaturalEarthmenderBrain))]
        [TestCase(typeof(ShadowyEarthmenderBrain))]
        public void AnEarthmenderHealsTheEarthPrimalWithinAThousand(Type brainType)
        {
            var mender = Npc<Caster>(30_000, 30_000, 10_000);
            var brain = (StandardMobBrain)Activator.CreateInstance(brainType)!;
            brain.AggroLevel = 0;
            mender.SetOwnBrain(brain);
            var earth = Npc<TestEarth>(31_200, 30_000, 10_000);
            earth.SetOwnBrain(new EarthPrimalBrain());
            SetHealth(earth, 50);
            brain.Think();
            Assert.That(mender.CastOn, Is.Empty, "1,200 away");
            earth.RemoveFromWorld();
            var near = Npc<TestEarth>(30_900, 30_000, 10_000);
            near.SetOwnBrain(new EarthPrimalBrain());
            SetHealth(near, 50);
            brain.Think();
            Assert.That(mender.CastOn, Does.Contain(near), "900 away");
        }
    }
}
