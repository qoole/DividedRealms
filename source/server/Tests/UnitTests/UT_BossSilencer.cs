using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.PlayerClass;
using DOL.GS.ServerProperties;
using NUnit.Framework;
using OpenDAoC.Pathing;
using T = DOL.GS.EpicEncounterTactics;

namespace DOL.UnitTests
{
    /// <summary>The Silencer: immune to one damage type at a time, the slime pool, and the raid's plan for both.</summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_BossSilencer : UT_BossCaerSidiFixture
    {
        /// <summary>The real script (the class name is the encounter's name); a test finishes the teleport's short delay itself.</summary>
        public sealed class Silencer : DOL.GS.Silencer
        {
            public bool Dead, Resting;
            public long LastFought;
            public int Lost;
            public List<GameLiving> Sent;
            private int _health;
            public override bool IsAlive => !Dead;
            public override int Health { get => _health; set { Lost += _health - value; _health = value; } }
            public override bool InCombatInLast(int milliseconds) => LastFought > 0 ? Now - LastFought < milliseconds : !Resting;
            public override bool InCombat => !Resting;
            public override void StartAttack(GameObject target) { }
            public override void AddXPGainer(GameLiving xpGainer, double damageAmount) { }
            protected override void SendToPool(GameLiving raider) => Sent.Add(raider);

            public void Raise()
            {
                _health = 90_000;
                Lost = 0;
            }
        }

        public sealed class Fighter : Bot
        {
            private Fighter() { }
            public DbInventoryItem Weapon;
            public eActiveWeaponSlot Slot;
            public ICharacterClass Class;
            public override DbInventoryItem ActiveWeapon => Weapon;
            public override eActiveWeaponSlot ActiveWeaponSlot => Slot;
            public override ICharacterClass CharacterClass => Class;
        }

        /// <summary>A flat floor everywhere at one height, or none.</summary>
        private sealed class FlatFloor(float? height) : PathfindingMgrBase, IPathfindingMgr
        {
            bool IPathfindingMgr.IsAvailable => true;
            bool IPathfindingMgr.HasNavmesh(Zone zone) => true;
            EDtPolyFlags[] IPathfindingMgr.DefaultFilters => [];
            Vector3? IPathfindingMgr.GetFloorBeneath(Zone zone, Vector3 position, float maxDepth, EDtPolyFlags[] filters) => At(position);
            Vector3? IPathfindingMgr.GetClosestPoint(Zone zone, Vector3 position, float xRange, float yRange, float zRange, EDtPolyFlags[] filters) => At(position);
            private Vector3? At(Vector3 position) => height is float z ? new Vector3(position.X, position.Y, z) : null;
        }

        private const int X = 31035, Y = 36303, Z = 15621;
        private Silencer _boss;

        [SetUp]
        public void SetUpBoss() => _boss = NewBoss(X);

        private Silencer NewBoss(int x)
        {
            Silencer boss = Npc<Silencer>(x, Y, Z);
            typeof(DOL.GS.Silencer).GetField("<Adaptation>k__BackingField", Hidden)!.SetValue(boss, new SilencerAdaptation());
            typeof(GameLiving).GetField("m_effects", Hidden)!.SetValue(boss, new DOL.GS.Effects.GameEffectList(boss));
            boss.Sent = [];
            Brain<SilencerBrain>(boss);
            boss.Raise();
            return boss;
        }

        private Fighter Raider(eDamageType weapon = eDamageType.Slash)
        {
            Fighter bot = Npc<Fighter>(X + 60, Y, Z);
            bot.Weapon = Sword(weapon);
            bot.Class = new ClassArmsman();
            return bot;
        }

        private static DbInventoryItem Sword(eDamageType type) =>
            new() { Template = new DbItemTemplate { Object_Type = (int)eObjectType.SlashingWeapon, Type_Damage = (int)type } };

        private static Spell Nuke(eDamageType type) => new(new DbSpell
        {
            SpellID = 90_000 + (int)type, Type = eSpellType.DirectDamage.ToString(), Target = "Enemy", Damage = 200, DamageType = (int)type, Range = 1500
        }, 50);

        /// <summary>A hit as combat lands it: first the script may change it, then the damage is dealt. Returns the health he lost.</summary>
        private static int Hit(Silencer boss, GameLiving attacker, eDamageType type, int damage = 100, Action<AttackData> change = null)
        {
            var ad = new AttackData { Attacker = attacker, Target = boss, DamageType = type, Damage = damage, CriticalDamage = 10, AttackResult = eAttackResult.HitUnstyled };
            change?.Invoke(ad);
            int before = boss.Lost;
            boss.ModifyAttack(ad);
            boss.TakeDamage(ad);
            return boss.Lost - before;
        }

        /// <summary>He is hit with a type and the announced change lands.</summary>
        private void Adapt(Silencer boss, eDamageType type)
        {
            Hit(boss, Raider(type), type);
            Now += SilencerAdaptation.AnnounceMilliseconds;
            Assert.That(boss.Adaptation.IsImmuneTo(type, Now), Is.True);
        }

        // ---- one type at a time ----------------------------------------------------------------------------------------

        [TestCase(eDamageType.Slash)]
        [TestCase(eDamageType.Cold)]
        public void HeAnnouncesATypeAndThreeSecondsLaterItDoesNothing(eDamageType type)
        {
            GamePlayer player = Human(X + 100, Y, Z, out Recorder heard);
            player.Name = "Aelwyn";
            Assert.That(Hit(_boss, player, type), Is.EqualTo(110), "the hit he answers still hurts");
            string word = type == eDamageType.Slash ? "slashing" : "cold";
            Assert.That(heard.Messages, Is.EqualTo(new[]
            {
                $"In response to Aelwyn's attack, the Silencer's body mass changes subtly, adapting itself to further {word} attacks"
            }));

            Now += 2_999;
            Assert.That(Hit(_boss, player, type), Is.EqualTo(110), "not yet");
            Now += 1;
            Assert.That(Hit(_boss, player, type), Is.Zero);
            Assert.That(heard.Messages, Has.Count.EqualTo(2), "one announcement and the line about the immune hit");
            Assert.That(heard.Messages[1], Does.Contain($"immune to {word} attacks"));
        }

        [Test]
        public void EveryOtherTypeStillHurtsAndHisResistsStayTheSame()
        {
            Adapt(_boss, eDamageType.Slash);
            foreach (eDamageType type in new[] { eDamageType.Crush, eDamageType.Thrust, eDamageType.Body, eDamageType.Cold, eDamageType.Energy,
                         eDamageType.Heat, eDamageType.Matter, eDamageType.Spirit })
            {
                Assert.That(Hit(_boss, Raider(), type), Is.EqualTo(110), type.ToString());
                Assert.That(_boss.GetResist(type), Is.EqualTo(type is eDamageType.Crush or eDamageType.Thrust ? 30 : 50), type.ToString());
            }
            Assert.That(_boss.GetResist(eDamageType.Slash), Is.EqualTo(30));
            Assert.That(Hit(_boss, Raider(), eDamageType.Slash), Is.Zero);
        }

        [Test]
        public void TheImmunityMovesToANewTypeOnlyAfterTheFullTime()
        {
            Adapt(_boss, eDamageType.Slash); // from now on
            Now += 19_999;
            Hit(_boss, Raider(), eDamageType.Heat);
            Assert.That(_boss.Adaptation.WarnsOf(eDamageType.Heat, Now), Is.False, "he can't change again yet");
            Now += 1;
            Hit(_boss, Raider(), eDamageType.Slash);
            Assert.That(_boss.Adaptation.IsImmuneTo(eDamageType.Slash, Now + 60_000), Is.True, "his own type changes nothing");
            Hit(_boss, Raider(), eDamageType.Heat);
            Assert.That(_boss.Adaptation.WarnsOf(eDamageType.Heat, Now), Is.True);
            Assert.That(Hit(_boss, Raider(), eDamageType.Slash), Is.Zero, "the old type until the change");
            Now += 3_000;
            Assert.That(Hit(_boss, Raider(), eDamageType.Slash), Is.EqualTo(110), "one type at a time");
            Assert.That(Hit(_boss, Raider(), eDamageType.Heat), Is.Zero);
        }

        [Test]
        public void ACrowdLetsHimChangeSooner()
        {
            Assert.That(new[] { 0, 1, 8, 24, 40, 200 }.Select(n => SilencerAdaptation.ChangeMilliseconds(20, n)),
                Is.EqualTo(new[] { 20_000, 20_000, 20_000, 13_000, 6_000, 6_000 }));
            Assert.That(SilencerAdaptation.ChangeMilliseconds(10, 40), Is.EqualTo(3_000), "the property is the full time");
            Assert.That(SilencerAdaptation.ChangeMilliseconds(-5, 1), Is.Zero);
            for (int n = 8; n < 40; n++)
                Assert.That(SilencerAdaptation.ChangeMilliseconds(20, n + 1), Is.LessThan(SilencerAdaptation.ChangeMilliseconds(20, n)), $"{n} attackers");

            Adapt(_boss, eDamageType.Slash);
            foreach (int _ in Enumerable.Range(0, 40)) Hit(_boss, Raider(), eDamageType.Slash);
            Now += 5_999;
            Hit(_boss, Raider(), eDamageType.Heat);
            Assert.That(_boss.Adaptation.WarnsOf(eDamageType.Heat, Now), Is.False);
            Now += 1;
            Hit(_boss, Raider(), eDamageType.Heat);
            Assert.That(_boss.Adaptation.WarnsOf(eDamageType.Heat, Now), Is.True, "40 attackers: after 6 s");
        }

        [Test]
        public void TheTimeIsAServerProperty()
        {
            var attribute = (ServerPropertyAttribute)typeof(Properties).GetField(nameof(Properties.EPIC_SILENCER_CHANGE_SECONDS))!
                .GetCustomAttributes(typeof(ServerPropertyAttribute), false).Single();
            Assert.That((attribute.Key, attribute.DefaultValue), Is.EqualTo(("epic_silencer_change_seconds", (object)20)));

            int saved = Properties.EPIC_SILENCER_CHANGE_SECONDS;
            Properties.EPIC_SILENCER_CHANGE_SECONDS = 5;
            try
            {
                Adapt(_boss, eDamageType.Slash);
                Now += 5_000;
                Hit(_boss, Raider(), eDamageType.Heat);
                Assert.That(_boss.Adaptation.WarnsOf(eDamageType.Heat, Now), Is.True);
            }
            finally { Properties.EPIC_SILENCER_CHANGE_SECONDS = saved; }
        }

        [Test]
        public void APetClassIsOneAttackerAndAMonsterIsNone()
        {
            Fighter owner = Raider();
            foreach (int i in Enumerable.Range(0, 5)) Hit(_boss, Pet(owner, X + 50 + i, Y, Z), eDamageType.Crush);
            Hit(_boss, owner, eDamageType.Crush);
            Hit(_boss, Raider(), eDamageType.Crush);
            Assert.That(_boss.Adaptation.AttackerCount, Is.EqualTo(2));
            Mob monster = Npc<Mob>(X, Y, Z);
            Brain<StandardMobBrain>(monster);
            Hit(_boss, monster, eDamageType.Crush);
            Assert.That(_boss.Adaptation.AttackerCount, Is.EqualTo(2));
        }

        // ---- a new fight -----------------------------------------------------------------------------------------------

        [Test]
        public void HeForgetsHisAttackersAndHisImmunityWhenTheFightIsOver()
        {
            Adapt(_boss, eDamageType.Slash);
            ((SilencerBrain)_boss.Brain).AggroLevel = 0;
            _boss.Brain.Think();
            Assert.That(_boss.Adaptation.AttackerCount, Is.EqualTo(1), "his list is empty for a moment, the raid still fights him");
            _boss.Resting = true;
            _boss.Brain.Think();
            Assert.That(_boss.Adaptation.AttackerCount, Is.Zero);
            Assert.That(Hit(_boss, Raider(), eDamageType.Slash), Is.EqualTo(110));
            Assert.That(_boss.Adaptation.WarnsOf(eDamageType.Slash, Now), Is.True, "a new fight: ready to change at once");
        }

        [Test]
        public void HealedAfterHalfAMinuteWithoutABlowHeForgetsHisImmunityToo()
        {
            Adapt(_boss, eDamageType.Slash);
            Fighter hiding = Raider();
            ((SilencerBrain)_boss.Brain).AddToAggroList(hiding, 100); // still hated, so the fight is not over
            _boss.LastFought = Now;
            Now += 31_000;
            _boss.Brain.Think();
            Assert.That(_boss.Health, Is.EqualTo(_boss.MaxHealth));
            Assert.That(_boss.Adaptation.AttackerCount, Is.Zero);
            Assert.That(_boss.Adaptation.IsImmuneTo(eDamageType.Slash, Now), Is.False);
        }

        [Test]
        public void ANewSilencerStartsClean()
        {
            Adapt(_boss, eDamageType.Slash);
            try { _boss.AddToWorld(); }
            catch (Exception) when (_boss.Adaptation.AttackerCount == 0) { } // the rest of a spawn needs a whole world
            Assert.That(_boss.Adaptation.AttackerCount, Is.Zero);
            Assert.That(_boss.Adaptation.IsImmuneTo(eDamageType.Slash, Now), Is.False);
        }

        [Test]
        public void TwoSilencersAdaptApart()
        {
            Silencer other = NewBoss(X + 9_000);
            Adapt(_boss, eDamageType.Slash);
            Assert.That(Hit(other, Raider(), eDamageType.Slash), Is.EqualTo(110));
            Assert.That(other.Adaptation.AttackerCount, Is.EqualTo(1));
        }

        // ---- the slime pool --------------------------------------------------------------------------------------------

        [Test]
        public void ThePoolShipsOnForPlayersAndBots()
        {
            Assert.That(EpicEncounterMechanics.PerEncounterValues(), Is.SupersetOf(new[] { "AllowDisplacement@Silencer=true", "AllowBotDisplacement@Silencer=true" }));
        }

        [Test]
        public void ARaiderWhoHitsHimWithTheImmuneTypeIsSentToThePool()
        {
            PathfindingProvider.SetPathfindingMgr(new FlatFloor(13_850));
            Adapt(_boss, eDamageType.Slash);
            Player player = Human(X + 100, Y, Z, out _);
            Fighter bot = Raider(), clean = Raider(eDamageType.Crush);
            Hit(_boss, player, eDamageType.Slash);
            Hit(_boss, bot, eDamageType.Slash);
            Hit(_boss, clean, eDamageType.Crush);
            Assert.That(_boss.Sent, Is.EquivalentTo(new GameLiving[] { player, bot }), "nobody else");

            foreach (GameLiving raider in _boss.Sent.Concat(_boss.Sent).ToArray()) _boss.MoveToPool(raider); // two blows landed together
            Assert.That((player.Moves, bot.Moves), Is.EqualTo((1, 1)), "once");
            Assert.That(player.MovedTo, Is.EqualTo(new Vector3(DOL.GS.Silencer.SlimePool.X, DOL.GS.Silencer.SlimePool.Y, 13_850)), "on the floor there");
            Assert.That((bot.X, bot.Y, bot.Z), Is.EqualTo((38_990, 31_850, 13_850)));
        }

        [Test]
        public void WithoutAFloorAtThePoolNobodyIsMoved()
        {
            Player player = Human(X + 100, Y, Z, out _);
            Fighter bot = Raider();
            foreach (float? floor in new float?[] { null, 13_000 }) // none, and one far under the pool
            {
                PathfindingProvider.SetPathfindingMgr(new FlatFloor(floor));
                _boss.MoveToPool(player);
                _boss.MoveToPool(bot);
            }
            PathfindingProvider.SetPathfindingMgr(null);
            _boss.MoveToPool(player);
            Assert.That((player.Moves, bot.Moves), Is.EqualTo((0, 0)));
        }

        [Test]
        public void NobodyIsMovedWithTheSwitchOffOrAfterTheFight()
        {
            PathfindingProvider.SetPathfindingMgr(new FlatFloor(13_850));
            Player player = Human(X + 100, Y, Z, out _);
            Fighter dead = Raider(), bot = Raider();
            dead.Dead = true;
            _boss.MoveToPool(dead);
            _boss.MoveToPool(null);
            EpicEncounterMechanics.SetFor("AllowBotDisplacement", "Silencer", false);
            _boss.MoveToPool(bot);
            EpicEncounterMechanics.SetFor("AllowDisplacement", "Silencer", false);
            _boss.MoveToPool(player);
            EpicEncounterMechanics.ResetPerEncounter();
            _boss.Dead = true;
            _boss.MoveToPool(player);
            Assert.That((player.Moves, bot.Moves, dead.Moves), Is.EqualTo((0, 0, 0)));
        }

        [Test]
        public void APetDoesNothingWithTheImmuneTypeAndNeitherItNorItsOwnerIsMoved()
        {
            Adapt(_boss, eDamageType.Crush);
            Assert.That(Hit(_boss, Pet(Raider(), X + 50, Y, Z), eDamageType.Crush), Is.Zero);
            Assert.That(Hit(_boss, Pet(Human(X + 100, Y, Z, out _), X + 50, Y, Z), eDamageType.Crush), Is.Zero);
            Assert.That(_boss.Sent, Is.Empty);
            Assert.That(Hit(_boss, Pet(Raider(), X + 50, Y, Z), eDamageType.Slash), Is.EqualTo(110));
        }

        [Test]
        public void DamageNobodyAimedDoesNothingAndSendsNobodyAway()
        {
            Adapt(_boss, eDamageType.Heat);
            Fighter raider = Raider();
            Assert.That(Hit(_boss, raider, eDamageType.Heat, change: ad => ad.CausesCombat = false), Is.Zero, "a later tick of a heat DoT");
            _boss.TakeDamage(raider, eDamageType.Heat, 100, 0);
            Assert.That(_boss.Lost, Is.EqualTo(110), "only the hit he adapted to");
            Assert.That(_boss.Sent, Is.Empty);
            Now += 60_000;
            Hit(_boss, raider, eDamageType.Cold, change: ad => ad.CausesCombat = false);
            Assert.That(_boss.Adaptation.WarnsOf(eDamageType.Cold, Now), Is.False, "nor does he adapt to one");
        }

        // ---- the raid's plan -------------------------------------------------------------------------------------------

        private T.Advice Plan(Fighter bot) => T.Decide(bot, _boss, [_boss, bot], 0, false, Now);

        [Test]
        public void ABotHoldsFromTheAnnouncementOfItsTypeUntilHisNextChange()
        {
            Fighter slasher = Raider(), crusher = Raider(eDamageType.Crush);
            Assert.That((Plan(slasher).Action, T.MeleeForbidden(slasher, _boss)), Is.EqualTo((T.BotAction.None, false)));

            Hit(_boss, slasher, eDamageType.Slash);
            Assert.That(T.MeleeForbidden(slasher, _boss), Is.True, "announced");
            T.Advice hold = Plan(slasher);
            Assert.That((hold.Action, hold.StandAt), Is.EqualTo((T.BotAction.Reposition, (Vector3?)new Vector3(X + 60, Y, Z))), "where it stands");
            Assert.That(hold.Reason, Does.StartWith("silencer-adapts"));
            Assert.That((Plan(crusher).Action, T.MeleeForbidden(crusher, _boss)), Is.EqualTo((T.BotAction.None, false)), "another type goes on");
            Now += 23_000;
            Assert.That(T.MeleeForbidden(slasher, _boss), Is.True, "immune, until he changes");

            Hit(_boss, crusher, eDamageType.Crush);
            Assert.That(T.MeleeForbidden(crusher, _boss), Is.True);
            Assert.That(T.MeleeForbidden(slasher, _boss), Is.True, "the old type for three more seconds");
            Now += 3_000;
            Assert.That((Plan(slasher).Action, T.MeleeForbidden(slasher, _boss)), Is.EqualTo((T.BotAction.None, false)));
            _boss.Dead = true;
            Assert.That(T.MeleeForbidden(crusher, _boss), Is.False);
        }

        [Test]
        public void TheTypeABotReallyLandsCounts()
        {
            Fighter knight = Raider();
            knight.Class = new ClassDeathKnight();
            knight.Weapon.Id_nb = DOL.GS.Spells.DeathKnight.Nethersbane; // his conjured weapon always lands cold
            Hit(_boss, Raider(), eDamageType.Slash);
            Assert.That(T.MeleeForbidden(knight, _boss), Is.False, "its slash is never what lands");
            _boss.Adaptation.Reset();
            Hit(_boss, Raider(eDamageType.Cold), eDamageType.Cold);
            Assert.That(T.MeleeForbidden(knight, _boss), Is.True);
            Assert.That(T.WeaponForbidden(_boss, knight.Weapon, knight), Is.True, "nor does he swap to it");
        }

        [Test]
        public void AnArcherHoldsItsFireLikeTheOthers()
        {
            Fighter archer = Raider(eDamageType.Thrust);
            archer.Slot = eActiveWeaponSlot.Distance;
            Assert.That(T.BowForbidden(archer, _boss), Is.False);
            Hit(_boss, Raider(), eDamageType.Thrust);
            Assert.That(T.BowForbidden(archer, _boss), Is.True);
            Assert.That(Plan(archer).Reason, Does.StartWith("silencer-adapts"));
            Assert.That(T.BowForbidden(archer, Npc<Mob>(X, Y, Z)), Is.False, "only at him");
        }

        [Test]
        public void ACasterUsesItsOtherSpellsAndHoldsOnlyWhenItHasNone()
        {
            Fighter wizard = Raider(eDamageType.Crush), healer = Raider(eDamageType.Crush);
            wizard.Class = new ClassWizard();
            healer.Class = new ClassCleric();
            wizard.Spells = new List<Spell> { Nuke(eDamageType.Heat), Nuke(eDamageType.Cold) };
            Hit(_boss, Raider(), eDamageType.Heat);
            Assert.That(T.ForbidsSpell(wizard, _boss, Nuke(eDamageType.Heat)), Is.True);
            Assert.That(T.ForbidsSpell(wizard, _boss, Nuke(eDamageType.Cold)), Is.False);
            Assert.That(Plan(wizard).Action, Is.EqualTo(T.BotAction.None), "a cold spell is left");
            wizard.Spells = new List<Spell> { Nuke(eDamageType.Heat) };
            Assert.That(Plan(wizard).Reason, Does.StartWith("silencer-adapts"));

            _boss.Adaptation.Reset();
            Hit(_boss, Raider(), eDamageType.Crush);
            Assert.That(Plan(healer).Reason ?? "", Does.Not.StartWith("silencer-adapts"), "a healer heals on");
        }

        [Test]
        public void ThePetsStayOnHim()
        {
            Fighter owner = Raider();
            foreach (eDamageType type in new[] { eDamageType.Crush, eDamageType.Slash, eDamageType.Thrust })
            {
                _boss.Adaptation.Reset();
                Mob pet = Pet(owner, X + 50, Y, Z);
                pet.MeleeDamageType = type;
                Hit(_boss, Raider(), type);
                Assert.That(T.PetMustNotHit(pet, _boss), Is.False, type.ToString());
            }
        }
    }
}
