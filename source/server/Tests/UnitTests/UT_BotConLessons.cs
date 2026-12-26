using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    [TestFixture]
    public class UT_BotConLessons
    {
        private static RouteThreatAction Solo(ConColor con, int pack, bool highLevel = false, bool dense = false, bool mayRetarget = true) =>
            AutonomousRouteThreatPolicy.Decide(con, false, pack, false, false, 0, mayRetarget, highLevelSolo: highLevel, denseWorld: dense);

        private static RouteThreatAction Party(ConColor con, int pack, bool strong, int above = 5, bool detour = false, int hardest = int.MinValue,
            bool deadly = false, bool boss = false) =>
            AutonomousRouteThreatPolicy.Decide(con, true, pack, boss, detour, 0, true, levelsAboveReference: above, strongParty: strong,
                hardestLevelsAbove: hardest, provenDeadly: deadly);

        [Test]
        public void AHighLevelSoloBotPullsASingleOrangeInsteadOfGivingUp()
        {
            Assert.That(Solo(ConColor.Orange, 1), Is.EqualTo(RouteThreatAction.Retarget), "below level 45 the old rule stands");
            Assert.That(Solo(ConColor.Orange, 1, highLevel: true), Is.EqualTo(RouteThreatAction.Pull));
            Assert.That(Solo(ConColor.Orange, 2, highLevel: true), Is.EqualTo(RouteThreatAction.Retarget), "not a pair");
            Assert.That(Solo(ConColor.Red, 1, highLevel: true), Is.EqualTo(RouteThreatAction.Retarget), "red stays off limits alone");
        }

        [Test]
        public void ASoloBotFightsAYellowPairItCannotGoAround()
        {
            Assert.That(Solo(ConColor.Yellow, 2), Is.EqualTo(RouteThreatAction.Pull));
            Assert.That(Solo(ConColor.Yellow, 3), Is.EqualTo(RouteThreatAction.Retarget), "a yellow pack is still a pack");
            Assert.That(AutonomousRouteThreatPolicy.Decide(ConColor.Yellow, false, 2, false, true, 0, true), Is.EqualTo(RouteThreatAction.Detour), "around it if it can");
        }

        [Test]
        public void PacksCountForMoreInAtlantis()
        {
            Assert.That(Solo(ConColor.Blue, 2), Is.EqualTo(RouteThreatAction.Pull));
            Assert.That(Solo(ConColor.Blue, 3, dense: true, mayRetarget: true), Is.EqualTo(RouteThreatAction.Retarget));
            Assert.That(Solo(ConColor.Blue, 1, dense: true), Is.EqualTo(RouteThreatAction.Pull));
        }

        [Test]
        public void AStrongPartyTreatsRedAsNormal()
        {
            Assert.That(Party(ConColor.Red, 2, strong: true, detour: true), Is.EqualTo(RouteThreatAction.Pull), "pulled, not walked around");
            Assert.That(Party(ConColor.Red, 2, strong: false, detour: true), Is.EqualTo(RouteThreatAction.Detour));
            Assert.That(Party(ConColor.Red, 3, strong: true, detour: true), Is.EqualTo(RouteThreatAction.Detour), "a red pack is still a pack");
        }

        [Test]
        public void AStrongPartyPullsOneOrTwoPurplesButNoCamp()
        {
            Assert.That(Party(ConColor.Purple, 1, strong: true, above: 11), Is.EqualTo(RouteThreatAction.Pull));
            Assert.That(Party(ConColor.Purple, 2, strong: true, above: 13), Is.EqualTo(RouteThreatAction.Pull), "the level 63 pair of the test");
            Assert.That(Party(ConColor.Purple, 3, strong: true, above: 11), Is.EqualTo(RouteThreatAction.Retarget), "a purple camp wiped a party");
            Assert.That(Party(ConColor.Purple, 6, strong: true, above: 13, detour: true), Is.EqualTo(RouteThreatAction.Detour), "griffolich, 6 together");
            Assert.That(Party(ConColor.Purple, 1, strong: true, above: 15), Is.EqualTo(RouteThreatAction.Retarget), "too far above");
            Assert.That(Party(ConColor.Purple, 1, strong: false, above: 11), Is.EqualTo(RouteThreatAction.Retarget));
        }

        [Test]
        public void ALevelFiftyPartyHasRoomAboveThePurpleLine()
        {
            int firstPurple = 0;
            for (int level = 51; firstPurple == 0; level++)
                if (CharacterConLevelGrid.GetConColor(CharacterConLevelGrid.GetConLevel(50, level)) == ConColor.Purple)
                    firstPurple = level;
            Assert.That(firstPurple, Is.EqualTo(61));
            Assert.That(AutonomousRouteThreatPolicy.StrongPartyPurpleLevelsAbove - (firstPurple - 50), Is.GreaterThanOrEqualTo(4),
                "61 to 64: under 12 above left level 61 alone, and no purple was ever pulled");
        }

        [Test]
        public void AStrongPartyPullsAPurpleItCouldWalkAround()
        {
            Assert.That(Party(ConColor.Purple, 1, strong: true, above: 13, detour: true), Is.EqualTo(RouteThreatAction.Pull), "9 of 11 went around");
            Assert.That(Party(ConColor.Purple, 1, strong: false, above: 11, detour: true), Is.EqualTo(RouteThreatAction.Detour));
            Assert.That(Party(ConColor.Purple, 1, strong: true, above: 15, detour: true), Is.EqualTo(RouteThreatAction.Detour), "too far above");
        }

        [Test]
        public void APurplePairGoesByItsHardestMember()
        {
            Assert.That(Party(ConColor.Purple, 2, strong: true, above: 12, hardest: 14), Is.EqualTo(RouteThreatAction.Pull), "the 64 and 60 pair");
            Assert.That(Party(ConColor.Purple, 2, strong: true, above: 12, hardest: 15), Is.EqualTo(RouteThreatAction.Retarget), "the 62 and 65 that wiped a party");
        }

        [Test]
        public void ABossStaysOffLimitsHoweverStrongTheParty()
        {
            Assert.That(Party(ConColor.Purple, 1, strong: true, above: 11, boss: true), Is.EqualTo(RouteThreatAction.Retarget));
        }

        [Test]
        public void APurpleThatKeepsKillingPartiesIsLeftAlone()
        {
            Assert.That(AutonomousMobLessons.Felt(ConColor.Purple, 4, 10, true), Is.EqualTo(ConColor.Purple), "the colour cannot rise past purple");
            Assert.That(AutonomousMobLessons.IsDeadly(4, 10), Is.True);
            Assert.That(Party(ConColor.Purple, 1, strong: true, above: 11, deadly: true), Is.EqualTo(RouteThreatAction.Retarget));
            Assert.That(Party(ConColor.Purple, 1, strong: true, above: 11, detour: true, deadly: true), Is.EqualTo(RouteThreatAction.Detour));
        }

        [Test]
        public void ARedThatFeelsPurpleIsNotPulledAsAPurple()
        {
            ConColor felt = AutonomousMobLessons.Felt(ConColor.Red, 4, 10, true);
            Assert.That(felt, Is.EqualTo(ConColor.Purple));
            Assert.That(Party(felt, 1, strong: true, above: 8, deadly: AutonomousMobLessons.IsDeadly(4, 10)), Is.EqualTo(RouteThreatAction.Retarget));
        }

        [Test]
        public void AFewDeathsMakeNoPurpleDeadly()
        {
            Assert.That(AutonomousMobLessons.IsDeadly(1, 10), Is.False, "too few fights: one wipe is not a lesson");
            Assert.That(AutonomousMobLessons.IsDeadly(8, 4), Is.False, "a third of fights lost, still worth trying");
            Assert.That(AutonomousMobLessons.IsDeadly(7, 5), Is.True);
        }

        [Test]
        public void ALonePurpleStaysOffLimitsSolo()
        {
            Assert.That(AutonomousRouteThreatPolicy.Decide(ConColor.Purple, false, 1, false, false, 0, true, levelsAboveReference: 11,
                strongParty: true, highLevelSolo: true), Is.EqualTo(RouteThreatAction.Retarget));
        }

        // One coordinator pulse of the between-pull rest, as AutonomousBotGroupCoordinator runs it for a party of one lowest member.
        private static bool Pulse(bool recovering, bool combatObserved, int power)
        {
            bool ready = AutonomousBotGroupCoordinator.ReadyForGroupPull(100, power, 100, true);
            return AutonomousBotGroupCoordinator.ReviewsBetweenPullRecovery(recovering, combatObserved, true, ready)
                ? AutonomousBotGroupCoordinator.ShouldRecoverAfterGroupCombat(recovering, 100, power, 100, true)
                : recovering;
        }

        [Test]
        public void ARestStartedWithNoFightEndsOnceThePartyIsFull()
        {
            bool recovering = Pulse(false, false, 60);
            Assert.That(recovering, Is.True, "below 80 power starts the rest");
            Assert.That(recovering = Pulse(recovering, false, 90), Is.True, "ready to pull, but a rest runs to full");
            Assert.That(Pulse(recovering, false, 100), Is.False, "this stayed true for the rest of the task");
        }

        [Test]
        public void NoRestStartsForAPartyAlreadyReady()
        {
            Assert.That(AutonomousBotGroupCoordinator.ReviewsBetweenPullRecovery(false, false, true, true), Is.False);
            Assert.That(AutonomousBotGroupCoordinator.ReviewsBetweenPullRecovery(false, false, false, false), Is.False, "no task yet");
            Assert.That(AutonomousBotGroupCoordinator.ReviewsBetweenPullRecovery(false, true, true, true), Is.True, "after a fight it looks once");
        }

        [Test]
        public void AStrongPartyHasAHealerAndFourAtLevel()
        {
            Assert.That(AutonomousRouteThreatPolicy.IsStrongParty(4, true, 45), Is.True);
            Assert.That(AutonomousRouteThreatPolicy.IsStrongParty(3, true, 50), Is.False);
            Assert.That(AutonomousRouteThreatPolicy.IsStrongParty(5, false, 50), Is.False);
            Assert.That(AutonomousRouteThreatPolicy.IsStrongParty(5, true, 44), Is.False);
        }

        [Test]
        public void APartyBreaksOffOnlyFromALostFight()
        {
            Assert.That(AutonomousRouteThreatPolicy.ShouldBreakOff(5, 5, true, true, 100, ConColor.Red), Is.False);
            Assert.That(AutonomousRouteThreatPolicy.ShouldBreakOff(5, 3, true, true, 100, ConColor.Red), Is.False, "two down of five, healer up");
            Assert.That(AutonomousRouteThreatPolicy.ShouldBreakOff(5, 2, true, true, 90, ConColor.Blue), Is.True, "more than half down");
            Assert.That(AutonomousRouteThreatPolicy.ShouldBreakOff(5, 4, true, false, 90, ConColor.Orange), Is.True, "the healer fell to something hard");
            Assert.That(AutonomousRouteThreatPolicy.ShouldBreakOff(7, 6, true, false, 90, ConColor.Yellow), Is.False, "an even monster is finished without a healer");
            Assert.That(AutonomousRouteThreatPolicy.ShouldBreakOff(5, 2, true, false, 20, ConColor.Red), Is.False, "nearly won: finish it");
            Assert.That(AutonomousRouteThreatPolicy.ShouldBreakOff(2, 1, true, false, 90, ConColor.Red), Is.False, "too small to run as a party");
        }

        [Test]
        public void TooFewFightsTeachNothing()
        {
            Assert.That(AutonomousMobLessons.Felt(ConColor.Red, 1, 10, false), Is.EqualTo(ConColor.Red));
            Assert.That(AutonomousMobLessons.Felt(ConColor.Red, 11, 0, true), Is.EqualTo(ConColor.Red));
        }

        [Test]
        public void AMonsterBotsKeepBeatingFeelsEasier()
        {
            Assert.That(AutonomousMobLessons.Felt(ConColor.Red, 19, 1, true), Is.EqualTo(ConColor.Orange));
            Assert.That(AutonomousMobLessons.Felt(ConColor.Orange, 19, 1, false), Is.EqualTo(ConColor.Yellow));
            Assert.That(AutonomousMobLessons.Felt(ConColor.Yellow, 40, 0, false), Is.EqualTo(ConColor.Yellow), "never below yellow");
        }

        [Test]
        public void AMonsterThatKeepsKillingFeelsHarder()
        {
            Assert.That(AutonomousMobLessons.Felt(ConColor.Blue, 7, 8, false), Is.EqualTo(ConColor.Yellow));
            Assert.That(AutonomousMobLessons.Felt(ConColor.Purple, 1, 20, true), Is.EqualTo(ConColor.Purple));
        }

        [Test]
        public void ALoneBotNeverLearnsAPurpleIsBelowRed()
        {
            Assert.That(AutonomousMobLessons.Felt(ConColor.Purple, 30, 0, false), Is.EqualTo(ConColor.Red));
            Assert.That(AutonomousMobLessons.Felt(ConColor.Purple, 30, 0, true), Is.EqualTo(ConColor.Red));
        }

        [Test]
        public void ShapePotionsStayInTownsAndHousing()
        {
            foreach (ushort region in new ushort[] { 10, 101, 201, 2, 102, 202 })
                Assert.That(DOL.GS.Spells.CostumeSpellHandlerRules.AllowedIn(region), Is.True, $"region {region}");
            Assert.That(DOL.GS.Spells.CostumeSpellHandlerRules.AllowedIn(1), Is.False);
            Assert.That(DOL.GS.Spells.CostumeSpellHandlerRules.AllowedIn(73), Is.False);
        }

        [Test]
        public void SoloAndGroupLessonsAreKeptApart()
        {
            Assert.That(AutonomousMobLessons.Key("cyclops", true), Is.Not.EqualTo(AutonomousMobLessons.Key("cyclops", false)));
        }
    }
}
