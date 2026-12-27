using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.Database;
using DOL.GS;
using DOL.GS.PlayerClass;
using DOL.GS.RealmAbilities;
using NUnit.Framework;

namespace DOL.UnitTests
{
    /// <summary>How far away a player sees a stealthed enemy: the same for a hidden player and a hidden gamebot.</summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_StealthDetectionRange
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private ModernRaTestScope _scope;

        [SetUp] public void Setup() => _scope = new ModernRaTestScope();
        [TearDown] public void Cleanup() => _scope.Dispose();

        private sealed class Watcher : GamePlayer
        {
            private Watcher() : base(null, null) { }
            public bool SeeHidden, DetectHidden;
            public override byte Level { get; set; }
            public override eRealm Realm { get => eRealm.Albion; set { } }
            public override bool IsAlive => true;
            public override int X => 0;
            public override int Y => 0;
            public override int Z => 0;
            public override ushort CurrentRegionID { get => 1; set { } }
            public override bool HasAbility(string keyName) => DetectHidden && keyName == Abilities.DetectHidden;
        }

        private sealed class HiddenPlayer : GamePlayer
        {
            private HiddenPlayer() : base(null, null) { }
            public int Stealth, Distance;
            public override eRealm Realm { get => eRealm.Hibernia; set { } }
            public override bool IsStealthed => true;
            public override int X => Distance;
            public override int Y => 0;
            public override int Z => 0;
            public override ushort CurrentRegionID { get => 1; set { } }
            public override ICharacterClass CharacterClass => new ClassRanger();
            public override int GetModifiedSpecLevel(string keyName) => Stealth;
        }

        private sealed class HiddenBot : GameBot
        {
            private HiddenBot() : base((OfflineWorldBotRecord)null) { }
            public int Stealth, Distance;
            public override eRealm Realm { get => eRealm.Hibernia; set { } }
            public override bool IsStealthed => true;
            public override int X => Distance;
            public override int Y => 0;
            public override int Z => 0;
            public override ushort CurrentRegionID { get => 1; set { } }
            public override ICharacterClass CharacterClass => new ClassRanger();
            public override int GetModifiedSpecLevel(string keyName) => Stealth;
        }

        private static T New<T>() where T : GameLiving
        {
            T living = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
            living.effectListComponent = EffectListComponent.Create(living);
            foreach (FieldInfo field in typeof(GameLiving).GetFields(Hidden))
                if (field.GetValue(living) == null && field.FieldType.GetConstructor(Type.EmptyTypes) != null && !field.FieldType.IsAbstract)
                    field.SetValue(living, Activator.CreateInstance(field.FieldType));
            return living;
        }

        private static GameClient Client()
        {
            var client = (GameClient)RuntimeHelpers.GetUninitializedObject(typeof(GameClient));
            client.Account = new DbAccount { PrivLevel = 1 };
            return client;
        }

        private static void SetClient(GamePlayer player)
        {
            for (Type type = typeof(GamePlayer); type != null; type = type.BaseType)
                foreach (FieldInfo field in type.GetFields(Hidden | BindingFlags.DeclaredOnly))
                    if (field.FieldType == typeof(GameClient)) { field.SetValue(player, Client()); return; }
            Assert.Fail("no client field");
        }

        private static bool Sees(int level, int stealth, int distance, bool bot, bool seeHidden = false, bool detectHidden = false)
        {
            Watcher watcher = New<Watcher>();
            SetClient(watcher);
            watcher.Level = (byte)level;
            watcher.DetectHidden = detectHidden;
            if (seeHidden)
                watcher.AddAbility(new AtlasOF_SeeHidden(new DbAbility { KeyName = "See Hidden", Name = "See Hidden", Description = "" }, 1), false);
            if (bot)
            {
                HiddenBot target = New<HiddenBot>();
                (target.Stealth, target.Distance) = (stealth, distance);
                return watcher.CanDetect(target);
            }
            HiddenPlayer enemy = New<HiddenPlayer>();
            typeof(GameLiving).GetField("m_effects", Hidden)!.SetValue(enemy, new DOL.GS.Effects.GameEffectList(enemy));
            SetClient(enemy);
            (enemy.Stealth, enemy.Distance) = (stealth, distance);
            return watcher.CanDetect(enemy);
        }

        // The farthest distance at which the enemy is seen, by halves.
        private static int Range(int level, int stealth, bool bot, bool seeHidden = false, bool detectHidden = false)
        {
            int near = 0, far = 8_000;
            while (far - near > 1)
            {
                int middle = (near + far) / 2;
                if (Sees(level, stealth, middle, bot, seeHidden, detectHidden)) near = middle;
                else far = middle;
            }
            return near;
        }

        [Test]
        public void SeeHiddenIsAsGoodAtEveryLevel([Values] bool bot, [Values(20, 35, 50)] int level) =>
            Assert.That(Range(level, level, bot, seeHidden: true), Is.EqualTo(900).Within(1));

        [Test]
        public void SeeHiddenHasNoLimit([Values] bool bot) =>
            Assert.That(Range(50, 0, bot, seeHidden: true), Is.EqualTo(2_700).Within(1));

        [Test]
        public void DetectHiddenHasNoLimit([Values] bool bot) =>
            Assert.That(Range(50, 0, bot, detectHidden: true), Is.EqualTo(2_750).Within(1));

        [Test]
        public void PlainSightIsUnchanged([Values] bool bot) => Assert.Multiple(() =>
        {
            Assert.That(Range(50, 50, bot), Is.EqualTo(125).Within(1));
            Assert.That(Range(50, 30, bot), Is.EqualTo(525).Within(1));
        });
    }
}
