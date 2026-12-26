using System.Runtime.CompilerServices;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    [TestFixture]
    public class UT_BotConcentrationUpdate
    {
        // Only players have the component that sends this at the end of the tick, but bots keep a concentration pool as well.
        private sealed class CountingBot : GameBot
        {
            private CountingBot() : base((OfflineWorldBotRecord)null) { }
            public int Changes;
            public override void OnUsedConcentrationChanged() => Changes++;
        }

        [Test]
        public void ABotHearsThatItsConcentrationChanged()
        {
            var bot = (CountingBot)RuntimeHelpers.GetUninitializedObject(typeof(CountingBot));
            EffectListComponent effects = EffectListComponent.Create(bot);

            effects.RequestPlayerUpdate(EffectHelper.PlayerUpdate.Stats);
            Assert.That(bot.Changes, Is.Zero);

            effects.RequestPlayerUpdate(EffectHelper.PlayerUpdate.Concentration);
            Assert.That(bot.Changes, Is.EqualTo(1));
        }
    }
}
