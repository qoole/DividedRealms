using System;
using System.Runtime.CompilerServices;
using DOL.GS;
using DOL.GS.ServerRules;
using NUnit.Framework;
using static DOL.GS.ServerRules.IServerRules;

namespace DOL.UnitTests
{
    /// <summary>
    /// Experience shared by a group for a monster (NpcKillRewardProcessor.GroupExperience, used for players and bots).
    /// OpenDAoC-Core 6ac049c6e: the group's highest level is the one it had at the kill.
    /// </summary>
    [TestFixture]
    public sealed class UT_GroupExperience
    {
        private sealed class Creature : GameNPC
        {
            public int TestLevel;
            public override byte Level { get => (byte) TestLevel; set => TestLevel = value; }
            public override int EffectiveLevel => TestLevel;
            public override long ExperienceValue => GetExperienceValueForLevel(TestLevel);
            public override long GetExperienceValueForLevel(int level) => level * 1000;
        }

        private static Creature Make(int level)
        {
            var creature = (Creature) RuntimeHelpers.GetUninitializedObject(typeof(Creature));
            creature.TestLevel = level;
            return creature;
        }

        private static ConColor Con(int level, int npcLevel) => CharacterConLevelGrid.GetConColor(CharacterConLevelGrid.GetConLevel(level, npcLevel));

        [Test]
        public void ALeaderWhoLevelsUpFromTheKillDoesNotLowerTheOthersShare()
        {
            // A far higher new level makes the difference plain; one level is enough at the edge of a color.
            Creature leader = Make(29), member = Make(27);
            Creature npc = Make(29);
            var stats = new EntityCountTotalDamagePair(2, 100, leader.EffectiveLevel);
            long before = NpcKillRewardProcessor.GroupExperience(npc, member, stats);

            leader.TestLevel = 40;
            Assert.That(Con(leader.EffectiveLevel, npc.Level), Is.LessThan(ConColor.Yellow), "the new level would lower the share");

            Assert.That(before, Is.EqualTo(14_500), "an even split");
            Assert.That(NpcKillRewardProcessor.GroupExperience(npc, member, stats), Is.EqualTo(before));
        }

        [Test]
        public void AMonsterGreyToTheHighestMemberGivesNothing()
        {
            Assert.That(NpcKillRewardProcessor.GroupExperience(Make(10), Make(10), new EntityCountTotalDamagePair(2, 100, 50)), Is.Zero);
        }

        [Test]
        public void ALowMemberIsPaidAsForAMonsterOfTheHighestMembersColor()
        {
            for (int highest = 2; highest <= 50; highest++)
            {
                for (int npcLevel = 1; npcLevel <= 50; npcLevel++)
                {
                    ConColor color = Con(highest, npcLevel);
                    if (color is ConColor.Grey || color >= ConColor.Yellow)
                        continue;

                    for (int level = 1; level < highest; level++)
                    {
                        if (Con(level, npcLevel) <= color)
                            continue;

                        int equivalent = 0;
                        for (int i = level - 1; i > 0 && equivalent == 0; i--)
                            equivalent = Con(level, i) == color ? i : 0;

                        Assert.That(NpcKillRewardProcessor.GroupExperience(Make(npcLevel), Make(level), new EntityCountTotalDamagePair(2, 100, highest)),
                            Is.EqualTo(equivalent * 500), $"highest {highest}, member {level}, monster {npcLevel}");
                    }
                }
            }
        }
    }
}
