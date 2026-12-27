using System;
using DOL.AI.Brain;
using DOL.GS;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>Names that our world data uses and OpenDAoC-Core has changed. source/tools/world_class_names.py checks them all.</summary>
    [TestFixture]
    public class UT_WorldClassNames
    {
        [TestCase("DOL.GS.ParthananFarmController1")]
        [TestCase("DOL.GS.ParthananFarmController2")]
        [TestCase("DOL.GS.ParthananFarmController3")]
        public void AFarmControllerOfOurWorldRunsCoresController(string name)
        {
            Type type = typeof(GameServer).Assembly.GetType(name);
            Assert.That(type, Is.Not.Null);
            Assert.That(typeof(ParthananFarmController).IsAssignableFrom(type), Is.True);
            Assert.That(type.GetConstructor(Type.EmptyTypes), Is.Not.Null);
        }

        [TestCase("ParthananFarmLoughDerg")]
        [TestCase("ParthananFarmConnacht")]
        [TestCase("ParthananFarmLoughGur")]
        public void TheFarmsOfOurWorldAreKnown(string packageId)
        {
            Assert.That(ParthananFarmDefinitions.GetByFarmId(packageId), Is.Not.Null);
        }

        [Test]
        public void TaborsBrainCanBeMadeByName()
        {
            Assert.That(typeof(GameServer).Assembly.CreateInstance("DOL.AI.Brain.TaborBrain"), Is.InstanceOf<TaborBrain>());
        }
    }
}
