using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.PacketHandler;
using DOL.GS.Spells;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>The servant's own strength and dexterity buff: on the word "empower" and when it is summoned.</summary>
    [TestFixture, NonParallelizable]
    public class UT_NecromancerEmpower
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        private static readonly (int Id, string Type, int Level, int Value)[] Rows =
        [
            (310421, "StrengthBuff", 3, 12), (310426, "StrengthBuff", 31, 34), (310427, "StrengthBuff", 41, 42),
            (310021, "DexterityBuff", 3, 13), (310026, "DexterityBuff", 35, 40), (310027, "DexterityBuff", 44, 48)
        ];

        private Dictionary<string, SpellLine> _oldLines;
        private Dictionary<string, List<Spell>> _oldSpells;

        private sealed class Skills : SkillBase
        {
            public static Dictionary<string, SpellLine> Lines => m_spellLineIndex;
            public static Dictionary<string, List<Spell>> Spells => m_lineSpells;
        }

        private sealed class Servant : NecromancerPet
        {
            private Servant() : base(null) { }
            public List<int> Cast;
            public List<string> Said;
            public override byte Level { get; set; }
            public override int GetModified(eProperty property) => 0;
            public override bool CastSpell(Spell spell, SpellLine line, bool checkLos)
            {
                Cast.Add(spell.ID);
                return true;
            }
            public override void SayTo(GamePlayer target, eChatLoc loc, string message, bool announce = true) => Said.Add(message);
        }

        private sealed class Player : GamePlayer
        {
            private Player() : base(null, null) { }
        }

        private sealed class Buff(GameLiving caster, Spell spell, SpellLine line) : StrengthBuff(caster, spell, line)
        {
            public double Effectiveness => CalculateBuffDebuffEffectiveness();
        }

        private static T Raw<T>() => (T) RuntimeHelpers.GetUninitializedObject(typeof(T));

        [SetUp]
        public void SetUp()
        {
            _oldLines = new(Skills.Lines);
            _oldSpells = new(Skills.Spells);
            Skills.Lines[NecromancerPet.PetInstaSpellLine] = new SpellLine(NecromancerPet.PetInstaSpellLine, NecromancerPet.PetInstaSpellLine, "unknown", true);
            Skills.Spells[NecromancerPet.PetInstaSpellLine] = Rows.Select(row => Spell(row.Id, row.Type, row.Level, row.Value)).ToList();
        }

        [TearDown]
        public void TearDown()
        {
            Restore(Skills.Lines, _oldLines);
            Restore(Skills.Spells, _oldSpells);

            static void Restore<T>(Dictionary<string, T> live, Dictionary<string, T> old)
            {
                live.Remove(NecromancerPet.PetInstaSpellLine);

                if (old.TryGetValue(NecromancerPet.PetInstaSpellLine, out T value))
                    live[NecromancerPet.PetInstaSpellLine] = value;
            }
        }

        private static Spell Spell(int id, string type, int level, int value) =>
            new(new DbSpell { SpellID = id, Name = "Empower", Type = type, Target = "Self", Value = value, Duration = 1200, Uninterruptible = true }, level);

        private static Servant Summon(int template, int level, GameLiving owner)
        {
            var servant = Raw<Servant>();
            servant.Cast = [];
            servant.Said = [];
            servant.Level = (byte) level;
            servant.attackComponent = new AttackComponent(servant);
            typeof(NecromancerPet).GetField("<AppearanceTemplateId>k__BackingField", Hidden).SetValue(servant, template);
            typeof(GameNPC).GetField("m_brainSync", Hidden)?.SetValue(servant, new object());
            typeof(GameNPC).GetField("m_brains", Hidden)?.SetValue(servant, new System.Collections.ArrayList(1));
            typeof(GameNPC).GetField("m_ownBrain", Hidden).SetValue(servant, new NecromancerPetBrain(owner) { Body = servant });
            return servant;
        }

        [TestCase(205, 2)]
        [TestCase(205, 3, 310421, 310021)]
        [TestCase(205, 31, 310426, 310021)]
        [TestCase(206, 41, 310427, 310026)]
        [TestCase(206, 44, 310427, 310027)]
        [TestCase(204, 44)]
        public void TheServantTakesItsBestSpells(int template, int level, params int[] expected)
        {
            Servant servant = Summon(template, level, Raw<Player>());
            Assert.That(servant.Empower(), Is.EqualTo(expected.Length > 0));
            Assert.That(servant.Cast, Is.EqualTo(expected));
        }

        [TestCase("empower")]
        [TestCase("Empower")]
        public void TheOwnersWordEmpowers(string word)
        {
            var owner = Raw<Player>();
            Servant servant = Summon(206, 44, owner);
            Assert.That(servant.WhisperReceive(owner, word), Is.True);
            Assert.That(servant.Cast, Has.Count.EqualTo(2));
            Assert.That(servant.Said, Is.EqualTo(new[] { "As you command." }));
        }

        [Test]
        public void AFightingServantDoesNotClaimToObey()
        {
            var owner = Raw<Player>();
            Servant servant = Summon(206, 44, owner);
            servant.attackComponent.AttackState = true;
            servant.WhisperReceive(owner, "empower");
            Assert.That(servant.Cast, Is.Empty);
            Assert.That(servant.Said, Is.Empty);
        }

        [Test]
        public void AStrangersWordDoesNothing()
        {
            Servant servant = Summon(206, 44, Raw<Player>());
            Assert.That(servant.WhisperReceive(Raw<Player>(), "empower"), Is.False);
            Assert.That(servant.Cast, Is.Empty);
        }

        [TestCase("taunt")]
        [TestCase("disease")]
        [TestCase("weapons")]
        public void TheOtherWordsStayOff(string word)
        {
            var owner = Raw<Player>();
            Servant servant = Summon(206, 44, owner);
            Assert.That(servant.WhisperReceive(owner, word), Is.False);
            Assert.That(servant.Said, Is.Empty);
        }

        [Test]
        public void AWorldWithoutTheSpellsOffersNothing()
        {
            Skills.Spells.Remove(NecromancerPet.PetInstaSpellLine);
            var owner = Raw<Player>();
            Servant servant = Summon(206, 44, owner);
            Assert.That(servant.Empower(), Is.False);
            Assert.That(servant.WhisperReceive(owner, "arawn"), Is.False);
            Assert.That(servant.Said, Is.Empty);
        }

        [Test]
        public void APlayersServantGetsTheFullValue()
        {
            Servant servant = Summon(206, 44, Raw<Player>());
            var buff = new Buff(servant, Spell(310427, "StrengthBuff", 41, 42), Skills.Lines[NecromancerPet.PetInstaSpellLine]);
            Assert.That(buff.Effectiveness, Is.EqualTo(1.0));
        }
    }
}
