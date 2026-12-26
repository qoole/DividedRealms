using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>Between two thoughts a brain sleeps in the service store: it is registered but not running, and must not be started again.</summary>
    [TestFixture]
    public sealed class UT_SleepingBrain
    {
        private sealed class CountingBrain : ABrain
        {
            public int Starts { get; private set; }
            public override void Think() { }

            public override bool Start()
            {
                Starts++;
                return true;
            }
        }

        [Test]
        public void OnlyAnUnregisteredBrainIsStarted()
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var npc = (GameNPC)RuntimeHelpers.GetUninitializedObject(typeof(GameNPC));
            var brain = new CountingBrain();
            FieldInfo brains = typeof(GameNPC).GetField("m_brains", hidden);
            brains?.SetValue(npc, System.Activator.CreateInstance(brains.FieldType, 1) is IList list ? list : null);
            typeof(GameNPC).GetField("m_ownBrain", hidden).SetValue(npc, brain);

            brain.ServiceObjectId.Value = ServiceObjectId.SLEEPING_ID;
            npc.OnAutonomousBotNearby();
            Assert.That(brain.Starts, Is.Zero, "a sleeping brain wakes by itself");

            brain.ServiceObjectId.Value = ServiceObjectId.UNSET_ID;
            npc.OnAutonomousBotNearby();
            Assert.That(brain.Starts, Is.EqualTo(1));
        }
    }
}
