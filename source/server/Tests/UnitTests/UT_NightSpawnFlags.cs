using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    // Owner 2026-10-31: a day/night spawn saved while asleep must not store its asleep flags (peace, can't target,
    // no name), or it never wakes up again (night ghosts that could never be fought).
    [TestFixture]
    public class UT_NightSpawnFlags
    {
        [Test]
        public void SleepingNightSpawnKeepsItsOwnFlagsApart()
        {
            // built without the constructor (it needs a running server)
            NightSpawn ghost = (NightSpawn)RuntimeHelpers.GetUninitializedObject(typeof(NightSpawn));
            typeof(GameNPC).GetField("m_brains", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(ghost, new ArrayList());
            typeof(GameNPC).GetField("m_flags", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(ghost, GameNPC.eFlags.GHOST);
            ghost.SetHidden(true);
            Assert.Multiple(() =>
            {
                Assert.That(ghost.Flags.HasFlag(GameNPC.eFlags.PEACE), Is.True, "asleep: shown peaceful");
                Assert.That(ghost.Flags.HasFlag(GameNPC.eFlags.CANTTARGET), Is.True);
                Assert.That(typeof(GameNPC).GetField("m_flags", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ghost),
                    Is.EqualTo(GameNPC.eFlags.GHOST), "SaveIntoDatabase writes this field, without the asleep flags");
            });
        }
    }
}
