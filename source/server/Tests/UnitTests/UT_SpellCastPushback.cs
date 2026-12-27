using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.Database;
using DOL.GS;
using DOL.GS.ServerProperties;
using DOL.GS.Spells;
using NUnit.Framework;

namespace DOL.UnitTests
{
    [TestFixture, NonParallelizable]
    public class UT_SpellCastPushback
    {
        private bool _enabled;
        private int _hit, _cap;
        private long _time;
        private GameLiving _caster;
        private GameServer _previous;
        private PetTestLanguageScope _language;
        private sealed class Server : GameServer
        {
            protected override IObjectDatabase DataBaseImpl => DispatchProxy.Create<IObjectDatabase, UT_UnobservedConcentration.EmptyReads>();
            protected override DOL.GS.ServerRules.IServerRules ServerRulesImpl => new DOL.GS.ServerRules.NormalServerRules();
        }

        private sealed class Cast : SpellHandler
        {
            public bool Finished;
            public Cast(GameLiving caster, Spell spell) : base(caster, spell, new SpellLine("pushback", "pushback", "", true)) { }
            public override void FinishSpellCast(GameLiving target) { Finished = true; }
            public bool Stopped;
            protected override void InterruptCasting(bool isMoving) { Stopped = true; }
        }

        [SetUp]
        public void Setup()
        {
            _previous = GameServer.Instance;
            _language = new PetTestLanguageScope();
            GameServer.LoadTestDouble((Server)RuntimeHelpers.GetUninitializedObject(typeof(Server)));
            _enabled = Properties.SPELL_DAMAGE_PUSHBACK;
            _hit = Properties.SPELL_DAMAGE_PUSHBACK_PER_HIT;
            _cap = Properties.SPELL_DAMAGE_PUSHBACK_CAP;
            _time = GameLoop.GameLoopTime;
            Properties.SPELL_DAMAGE_PUSHBACK = true;
            Properties.SPELL_DAMAGE_PUSHBACK_PER_HIT = 500;
            Properties.SPELL_DAMAGE_PUSHBACK_CAP = 1000;
            Now(10000);
        }

        [TearDown]
        public void Cleanup()
        {
            if (_caster?.effectListComponent != null) _caster.effectListComponent.ServiceObjectId.Unregister();
            Properties.SPELL_DAMAGE_PUSHBACK = _enabled;
            Properties.SPELL_DAMAGE_PUSHBACK_PER_HIT = _hit;
            Properties.SPELL_DAMAGE_PUSHBACK_CAP = _cap;
            Now(_time);
            GameServer.LoadTestDouble(_previous);
            _language.Dispose();
        }

        private static void Now(long tick) => typeof(GameLoop).GetProperty(nameof(GameLoop.GameLoopTime)).SetValue(null, tick);
        private Cast Begin(Type type = null, bool uninterruptible = false, int castTime = 3)
        {
            _caster = (GameLiving)RuntimeHelpers.GetUninitializedObject(type ?? typeof(GameBot));
            _caster.effectListComponent = EffectListComponent.Create(_caster);
            _caster.castingComponent = CastingComponent.Create(_caster);
            _caster.attackComponent = new AttackComponent(_caster);
            typeof(GameLiving).GetField("_interruptCallbackLock", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_caster, new System.Threading.Lock());
            var cast = new Cast(_caster, new Spell(new DbSpell { SpellID = 900001, Type = "DirectDamage", Target = "Enemy", CastTime = castTime, Uninterruptible = uninterruptible }, 1));
            typeof(SpellHandler).GetProperty(nameof(SpellHandler.CastState)).SetValue(cast, eCastState.Casting);
            typeof(SpellHandler).GetField("_castStartTick", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(cast, 10000L);
            typeof(CastingComponent).GetProperty(nameof(CastingComponent.SpellHandler)).SetValue(_caster.castingComponent, cast);
            typeof(SpellHandler).GetField("_calculatedCastTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(cast, 3000);
            typeof(SpellHandler).GetField("_castEndTick", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(cast, 13000L);
            return cast;
        }

        [TestCase(typeof(GamePlayer))]
        [TestCase(typeof(GameBot))]
        public void DamageDelaysAnActiveCastAndDoesNotCreateLockout(Type type)
        {
            Cast cast = Begin(type);
            Now(11000);
            _caster.StartDamageInterruptTimer(3000, new AttackData { Attacker = (GameNPC)RuntimeHelpers.GetUninitializedObject(typeof(GameNPC)), Damage = 10, AttackResult = eAttackResult.HitUnstyled });
            Assert.That(cast.DamagePushbackApplied, Is.EqualTo(500));
            Assert.That(cast.IsCastEndingSoon(0), Is.False);
            Assert.That(_caster.IsInterrupted(out _), Is.False);
            Assert.That(_caster.IsInterruptedOrSelfInterrupted(), Is.False, "BotBrain's ordinary casting/healing gates must stay open");
            Now(13000);
            Assert.That(cast.IsCastEndingSoon(0), Is.False);
            Now(13500);
            Assert.That(cast.IsCastEndingSoon(0), Is.True);
        }

        [Test]
        public void ManyHitsAreCappedAndNextCastHasAFreshBudget()
        {
            Cast cast = Begin();
            for (int i = 0; i < 20; i++) cast.ApplyDamagePushback();
            Assert.That(cast.DamagePushbackApplied, Is.EqualTo(1000));
            Now(14000);
            Assert.That(cast.IsCastEndingSoon(0), Is.True);
            Assert.That(new Cast(_caster, cast.Spell).DamagePushbackApplied, Is.Zero);
        }

        [Test]
        public void ZeroDamageAndSelfDamageDoNotPushBack()
        {
            Cast cast = Begin();
            _caster.StartDamageInterruptTimer(3000, new AttackData { Attacker = (GameNPC)RuntimeHelpers.GetUninitializedObject(typeof(GameNPC)), Damage = 0 });
            _caster.StartDamageInterruptTimer(3000, new AttackData { Attacker = _caster, Damage = 10 });
            _caster.StartDamageInterruptTimer(3000, new AttackData { Attacker = (GameNPC)RuntimeHelpers.GetUninitializedObject(typeof(GameNPC)), Damage = 10, AttackResult = eAttackResult.Missed });
            Assert.That(cast.DamagePushbackApplied, Is.Zero);
        }

        [Test]
        public void UninterruptibleAndInstantSpellsAreProtected()
        {
            Cast cast = Begin(uninterruptible: true);
            cast.ApplyDamagePushback();
            Assert.That(cast.DamagePushbackApplied, Is.Zero);
            cast = new Cast(_caster, new Spell(new DbSpell { Type = "DirectDamage", Target = "Enemy", CastTime = 0 }, 1));
            typeof(SpellHandler).GetProperty(nameof(SpellHandler.CastState)).SetValue(cast, eCastState.Casting);
            cast.ApplyDamagePushback();
            Assert.That(cast.DamagePushbackApplied, Is.Zero);
        }

        [Test]
        public void MonstersAndDisabledSettingKeepLegacyPolicy()
        {
            Assert.That(SpellCastPushback.AppliesTo((GameNPC)RuntimeHelpers.GetUninitializedObject(typeof(GameNPC))), Is.False);
            Begin();
            Properties.SPELL_DAMAGE_PUSHBACK = false;
            Assert.That(SpellCastPushback.AppliesTo(_caster), Is.False);
        }

        [Test]
        public void RecentDamageDoesNotForceGamebotToCancelItsCastAndMelee()
        {
            Begin();
            Assert.That(SpellCastPushback.RequiresMeleeFallback(_caster, false, true), Is.False);
            Assert.That(SpellCastPushback.RequiresMeleeFallback(_caster, true, true), Is.True,
                "An explicit interrupt still permits the old fallback");
            Properties.SPELL_DAMAGE_PUSHBACK = false;
            Assert.That(SpellCastPushback.RequiresMeleeFallback(_caster, false, true), Is.True);
        }

        [Test]
        public void SimultaneousHitsCannotExceedBudget()
        {
            Cast cast = Begin();
            System.Threading.Tasks.Parallel.For(0, 100, _ => cast.ApplyDamagePushback());
            Assert.That(cast.DamagePushbackApplied, Is.EqualTo(1000));
            Now(14000);
            Assert.That(cast.IsCastEndingSoon(0), Is.True);
        }

        [Test]
        public void QuickcastIsNotDelayed()
        {
            Cast cast = Begin(typeof(GamePlayer));
            typeof(SpellHandler).GetField("_quickcast", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(cast, RuntimeHelpers.GetUninitializedObject(typeof(QuickCastECSGameEffect)));
            cast.ApplyDamagePushback();
            Assert.That(cast.DamagePushbackApplied, Is.Zero);
        }

        [Test]
        public void CompletedCastsAndFocusChannelsCannotBeExtended()
        {
            Cast cast = Begin();
            Now(13000);
            cast.ApplyDamagePushback();
            Assert.That(cast.DamagePushbackApplied, Is.Zero);
            Now(11000);
            typeof(SpellHandler).GetProperty(nameof(SpellHandler.CastState)).SetValue(cast, eCastState.Focusing);
            cast.ApplyDamagePushback();
            Assert.That(cast.DamagePushbackApplied, Is.Zero);
        }

        [Test]
        public void CustomCapAllowsPartialFinalPushAndClampsNegativeSettings()
        {
            Cast cast = Begin();
            Properties.SPELL_DAMAGE_PUSHBACK_CAP = 750;
            cast.ApplyDamagePushback(); cast.ApplyDamagePushback();
            Assert.That(cast.DamagePushbackApplied, Is.EqualTo(750));
            Properties.SPELL_DAMAGE_PUSHBACK_PER_HIT = -1;
            Assert.That(SpellCastPushback.DelayForHit(0), Is.Zero);
            Properties.SPELL_DAMAGE_PUSHBACK_CAP = -1;
            Assert.That(SpellCastPushback.DelayForHit(0), Is.Zero);
        }

        [Test]
        public void DamageBeforeTheNextCastDoesNotCloseBotCastingAndHealingGates()
        {
            Begin();
            typeof(CastingComponent).GetProperty(nameof(CastingComponent.SpellHandler)).SetValue(_caster.castingComponent, null);
            _caster.StartDamageInterruptTimer(3000, new AttackData { Attacker = (GameNPC)RuntimeHelpers.GetUninitializedObject(typeof(GameNPC)), Damage = 10, AttackResult = eAttackResult.HitStyle });
            Assert.That(_caster.IsInterruptedOrSelfInterrupted(), Is.False);
            Assert.That(_caster.IsInterrupted(out _), Is.False);
            _caster.StartInterruptTimer(3000, AttackData.eAttackType.MeleeOneHand, _caster);
            Assert.That(_caster.IsSelfInterrupted(), Is.True, "The existing own-swing lockout remains separate");
        }

        // Pushback off: hits interrupt, as in the original game.

        // Their own level, so that the tests don't depend on property calculators another test loaded.
        private sealed class PlayerCaster : GamePlayer
        {
            private PlayerCaster() : base(null, null) { }
            public override int EffectiveLevel => 50;
        }

        private sealed class BotCaster : GameBot
        {
            private BotCaster() : base((OfflineWorldBotRecord)null) { }
            public override int EffectiveLevel => 50;
        }

        private sealed class Monster : GameNPC
        {
            public int TestLevel = 50;
            public override int EffectiveLevel => TestLevel == 0 ? 50 : TestLevel;
        }

        [Test]
        public void WithoutPushbackAMonsterTwentyLevelsLowerNeverInterrupts()
        {
            Properties.SPELL_DAMAGE_PUSHBACK = false;
            Begin(typeof(BotCaster));
            var weak = Raw<Monster>();
            weak.TestLevel = 30;

            for (int i = 0; i < 100; i++)
                _caster.StartDamageInterruptTimer(3000, new AttackData { Attacker = weak, Damage = 10, AttackType = AttackData.eAttackType.MeleeOneHand, AttackResult = eAttackResult.HitUnstyled });

            Assert.That(_caster.IsInterrupted(out _), Is.False);
        }

        private static T Raw<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

        private static AttackData Hit(AttackData.eAttackType type, eAttackResult result = eAttackResult.HitUnstyled) =>
            new() { Attacker = Raw<Monster>(), Damage = 10, AttackType = type, AttackResult = result };

        [TestCase(typeof(PlayerCaster))]
        [TestCase(typeof(BotCaster))]
        public void WithoutPushbackAHitInterruptsPlayersAndEveryBotForTheSameTime(Type type)
        {
            Properties.SPELL_DAMAGE_PUSHBACK = false;
            Cast cast = Begin(type);
            _caster.StartDamageInterruptTimer(3000, Hit(AttackData.eAttackType.MeleeOneHand));
            Assert.That(cast.DamagePushbackApplied, Is.Zero);
            Now(12999);
            Assert.That(_caster.IsInterrupted(out _), Is.True);
            Now(13000);
            Assert.That(_caster.IsInterrupted(out _), Is.False, "a gamebot has no longer lockout than a player");
        }

        [Test]
        public void WithPushbackAGamebotKeepsItsLongLockoutForExplicitInterrupts()
        {
            Begin(typeof(BotCaster));
            _caster.StartInterruptTimer(3000, AttackData.eAttackType.Spell, Raw<Monster>());
            Now(15499);
            Assert.That(_caster.IsInterrupted(out _), Is.True);
        }

        [TestCase(AttackData.eAttackType.Ranged, eAttackResult.Missed, false)]
        [TestCase(AttackData.eAttackType.Spell, eAttackResult.Missed, false)]
        [TestCase(AttackData.eAttackType.Ranged, eAttackResult.HitUnstyled, true)]
        [TestCase(AttackData.eAttackType.Spell, eAttackResult.HitUnstyled, true)]
        [TestCase(AttackData.eAttackType.MeleeOneHand, eAttackResult.Missed, true)]
        public void WithoutPushbackAMissedArrowOrBoltDoesNotInterrupt(AttackData.eAttackType type, eAttackResult result, bool interrupts)
        {
            Properties.SPELL_DAMAGE_PUSHBACK = false;
            Begin(typeof(BotCaster));
            _caster.StartDamageInterruptTimer(3000, Hit(type, result));
            Assert.That(_caster.IsInterrupted(out _), Is.EqualTo(interrupts));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AMissedArrowStillInterruptsAMonster(bool pushback)
        {
            Properties.SPELL_DAMAGE_PUSHBACK = pushback;
            Begin(typeof(Monster));
            _caster.StartDamageInterruptTimer(3000, Hit(AttackData.eAttackType.Ranged, eAttackResult.Missed));
            Assert.That(_caster.IsInterrupted(out _), Is.True);
        }

        [TestCase(typeof(BotCaster), false, 0, false)]
        [TestCase(typeof(BotCaster), false, 50, false)]
        [TestCase(typeof(BotCaster), true, 0, true)]
        [TestCase(typeof(BotCaster), true, 50, false)]
        [TestCase(typeof(Monster), false, 50, true)]
        public void AResistedSpell(Type target, bool pushback, int damage, bool interrupts)
        {
            Properties.SPELL_DAMAGE_PUSHBACK = pushback;
            Begin(target);
            var resisted = new Cast(Raw<Monster>(), new Spell(new DbSpell { Type = "DirectDamage", Target = "Enemy", CastTime = 2, Damage = damage }, 1));
            resisted.StartSpellNegatedInterruptTimer(_caster);
            Assert.That(_caster.IsInterrupted(out _), Is.EqualTo(interrupts));
        }

        [TestCase(11000, false)]
        [TestCase(11500, true)]
        [TestCase(12500, false)]
        public void WithoutPushbackTheHalfwayPointDecides(long hitOrCheckAt, bool stopped)
        {
            Properties.SPELL_DAMAGE_PUSHBACK = false;
            Cast cast = Begin(typeof(BotCaster));
            MethodInfo check = typeof(SpellHandler).GetMethod("PerformDuringCastInterruptCheck", BindingFlags.Instance | BindingFlags.NonPublic);

            if (hitOrCheckAt > 11500) // the hit lands after the check at the halfway point
            {
                Now(11500);
                Assert.That(check.Invoke(cast, null), Is.False);
            }

            Now(hitOrCheckAt);
            _caster.StartDamageInterruptTimer(3000, Hit(AttackData.eAttackType.MeleeOneHand));
            Assert.That(check.Invoke(cast, null), Is.EqualTo(stopped));
            Assert.That(cast.Stopped, Is.EqualTo(stopped));
        }
    }
}
