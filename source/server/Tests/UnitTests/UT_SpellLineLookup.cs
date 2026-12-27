using System.Collections.Generic;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>OpenDAoC-Core's lookup: everybody shares one line, and a line the world lacks is not made up.</summary>
    [TestFixture, NonParallelizable]
    public class UT_SpellLineLookup
    {
        private const string Name = "UT_SpellLineLookup";

        private sealed class Lines : SkillBase
        {
            public static Dictionary<string, SpellLine> Index => m_spellLineIndex;
        }

        [TearDown]
        public void TearDown() => Lines.Index.Remove(Name);

        [Test]
        public void AKnownLineIsShared()
        {
            SpellLine line = new(Name, Name, "", true);
            Lines.Index[Name] = line;
            Assert.That(SkillBase.GetSpellLine(Name), Is.SameAs(line));
        }

        [Test]
        public void AnUnknownLineIsNothing()
        {
            Assert.That(SkillBase.GetSpellLine(Name), Is.Null);
        }
    }
}
