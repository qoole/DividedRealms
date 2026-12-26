using DOL.GS;
using DOL.GS.Spells;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>Cure Nearsight, Cure All and Bolstering Roar once stripped Bladeturn, because an unknown name parsed to 0.</summary>
    [TestFixture]
    public sealed class UT_RemoveSpellEffectNames
    {
        private sealed class Nearsight : CureNearsightSpellHandler
        {
            private Nearsight() : base(null, null, null) { }
            public eEffect[] Effects => EffectsToRemove.ToArray();
        }

        private sealed class All : CureAllSpellHandler
        {
            private All() : base(null, null, null) { }
            public eEffect[] Effects => EffectsToRemove.ToArray();
        }

        private sealed class Roar : BolsteringRoarSpellHandler
        {
            private Roar() : base(null, null, null) { }
            public eEffect[] Effects => EffectsToRemove.ToArray();
        }

        private static T Bare<T>() => (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T));

        [Test]
        public void CuresNeverRemoveBladeturn() => Assert.Multiple(() =>
        {
            Assert.That(Bare<Nearsight>().Effects, Is.EqualTo(new[] { eEffect.Nearsight }));
            Assert.That(Bare<All>().Effects, Has.No.Member(eEffect.Bladeturn).And.Member(eEffect.Bleed));
            Assert.That(Bare<Roar>().Effects, Is.EquivalentTo(new[] { eEffect.Mez, eEffect.MovementSpeedDebuff, eEffect.Snare }));
            Assert.That((int)eEffect.Unknown, Is.Zero, "an unset effect type must not name a real effect");
        });
    }
}
