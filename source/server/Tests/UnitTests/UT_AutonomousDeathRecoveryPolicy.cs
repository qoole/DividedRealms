using System.Collections.Generic;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    [TestFixture]
    public class UT_AutonomousDeathRecoveryPolicy
    {
        [Test]
        public void RepeatedZeroExperienceDeathsPauseButNewProgressRestartsTheStreak()
        {
            const long firstDeath = 100_000;
            int second = AutonomousDeathRecoveryPolicy.NextNoExperienceDeathStreak(1,
                firstDeath, firstDeath + 40_000, false);
            int third = AutonomousDeathRecoveryPolicy.NextNoExperienceDeathStreak(second,
                firstDeath + 40_000, firstDeath + 80_000, false);

            Assert.Multiple(() =>
            {
                Assert.That(second, Is.EqualTo(2));
                Assert.That(AutonomousDeathRecoveryPolicy.RetryDelayMilliseconds(second), Is.Zero);
                Assert.That(third, Is.EqualTo(3));
                Assert.That(AutonomousDeathRecoveryPolicy.RetryDelayMilliseconds(third), Is.EqualTo(30_000));
                Assert.That(AutonomousDeathRecoveryPolicy.RetryDelayMilliseconds(8), Is.EqualTo(120_000));
                Assert.That(AutonomousDeathRecoveryPolicy.NextNoExperienceDeathStreak(third,
                    firstDeath + 80_000, firstDeath + 100_000, true), Is.EqualTo(1));
                Assert.That(AutonomousDeathRecoveryPolicy.NextNoExperienceDeathStreak(third,
                    firstDeath + 80_000, firstDeath + 1_100_000, false), Is.EqualTo(1));
            });
        }

        [Test]
        public void RecentLethalTargetIsSkippedWhenAnotherValidTargetExists()
        {
            var failed = new AutonomousBotDecisionEngine.Camp("failed", "Vale", "river sprite", eRealm.Albion,
                1, ConColor.Green, ConColor.Green, true, false, false, 1, 0, 0);
            var fresh = failed with { Id = "fresh", MonsterName = "young boar" };
            var blocked = new Dictionary<string, long> { ["river sprite"] = 100_000 };

            Assert.Multiple(() =>
            {
                Assert.That(AutonomousDeathRecoveryPolicy.PreferFreshTargets([failed, fresh], blocked, 50_000),
                    Is.EquivalentTo(new[] { fresh }));
                Assert.That(AutonomousDeathRecoveryPolicy.PreferFreshTargets([failed, fresh], blocked, 100_000),
                    Is.EquivalentTo(new[] { failed, fresh }));
                Assert.That(AutonomousDeathRecoveryPolicy.PreferFreshTargets([failed], blocked, 50_000),
                    Is.EquivalentTo(new[] { failed }), "Recovery must not remove the last XP-bearing camp");
            });
        }

        [Test]
        public void SalisburySpiritPackRequiresAFormedPartyWithoutBanningOtherSpirits()
        {
            Assert.Multiple(() =>
            {
                Assert.That(AutonomousAuditedCampPolicy.CanAssignToParty("capnbry:1:1:3:spirit", 1), Is.False);
                Assert.That(AutonomousAuditedCampPolicy.CanAssignToParty("capnbry:1:1:3:spirit", 3), Is.False);
                Assert.That(AutonomousAuditedCampPolicy.CanAssignToParty("capnbry:1:1:3:spirit", 4), Is.True);
                Assert.That(AutonomousAuditedCampPolicy.CanAssignToParty("capnbry:2:1:3:spirit", 1), Is.True);
            });
        }

        [Test]
        public void YellowFallbackCanActuallyBePulledAfterGreenWasUnavailable()
        {
            var maximum = AutonomousDeathRecoveryPolicy.EncounterMaximum(
                ConColor.Green, ConColor.Yellow, ConColor.Yellow, false);
            Assert.That(AutonomousDeathRecoveryPolicy.IsEligible(ConColor.Yellow, maximum), Is.True);
            Assert.That(AutonomousDeathRecoveryPolicy.IsEligible(ConColor.Orange, maximum), Is.False);
            Assert.That(AutonomousDeathRecoveryPolicy.IsEligible(ConColor.Grey, maximum), Is.False);
        }

        [Test]
        public void ANewOrdinaryCampRetainsItsLowerCeiling()
        {
            var maximum = AutonomousDeathRecoveryPolicy.EncounterMaximum(ConColor.Green, ConColor.Yellow, null, false);
            Assert.That(maximum, Is.EqualTo(ConColor.Green));
            Assert.That(AutonomousDeathRecoveryPolicy.IsEligible(ConColor.Yellow, maximum), Is.False);
        }

        [Test]
        public void BlueFallbackDoesNotPermitYellowAndDoesNotChangeDynamicGroupPolicy()
        {
            Assert.That(AutonomousDeathRecoveryPolicy.EncounterMaximum(ConColor.Green, ConColor.Yellow,
                ConColor.Blue, false), Is.EqualTo(ConColor.Blue));
            Assert.That(AutonomousDeathRecoveryPolicy.EncounterMaximum(ConColor.Orange, ConColor.Purple,
                ConColor.Yellow, true), Is.EqualTo(ConColor.Orange));
        }

        [Test]
        public void FallbackCannotExceedNaturalCeilingOrChooseGrey()
        {
            Assert.That(AutonomousDeathRecoveryPolicy.EncounterMaximum(ConColor.Green, ConColor.Yellow,
                ConColor.Purple, false), Is.EqualTo(ConColor.Yellow));
            Assert.That(AutonomousDeathRecoveryPolicy.EncounterMaximum(ConColor.Green, ConColor.Yellow,
                ConColor.Grey, false), Is.EqualTo(ConColor.Green));
        }
    }
}
