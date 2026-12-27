using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS.ServerRules;
using NUnit.Framework;

namespace DOL.GS.Tests;

/// <summary>
/// A gamebot counts as a player for the PvP immunity timer, in both directions. Every refusal is paired with the same
/// attack without immunity, so another line of the rules can't make a test pass.
/// </summary>
[TestFixture, NonParallelizable]
public sealed class UT_GamebotPvpImmunity
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private sealed class Server : GameServer
    {
        protected override IObjectDatabase DataBaseImpl => DispatchProxy.Create<IObjectDatabase, DOL.UnitTests.UT_UnobservedConcentration.EmptyReads>();
        protected override IServerRules ServerRulesImpl => new NormalServerRules();
    }

    private sealed class Human : GamePlayer
    {
        private Human() : base(null, null) { }
        public bool Immune;
        public GameClient Connection;
        public override GameClient Client => Connection;
        public override bool IsInvulnerableToAttack => Immune;
        public override bool IsAlive => true;
        public override bool IsStealthed => false;
        public override eRealm Realm { get; set; }
        public override IControlledBrain ControlledBrain { get; set; }
        public override Region CurrentRegion { get => null; set { } }
        public override int X => 0;
        public override int Y => 0;
        public override int Z => 0;
    }

    private sealed class Bot : GameBot
    {
        private Bot() : base((OfflineWorldBotRecord)null) { }
        public int Along;
        public override bool IsAlive => true;
        public override bool IsStealthed => false;
        public override eRealm Realm { get; set; }
        public override IControlledBrain ControlledBrain { get; set; }
        public override Region CurrentRegion { get => null; set { } }
        public override int X => Along;
        public override int Y => 0;
        public override int Z => 0;
    }

    private sealed class Npc : GameNPC
    {
        public override bool IsAlive => true;
        public override eRealm Realm { get; set; }
    }

    private sealed class Engine : GameSiegeWeapon
    {
        public override bool IsAlive => true;
        public override eRealm Realm { get; set; }
    }

    private sealed class ProbeBrain : BotBrain
    {
        public GameLiving NextTarget() => CalculateNextAttackTarget();
        public void Fights(GameLiving enemy, long aggro) => AggroList[enemy] = new(aggro);
        public bool StillFights(GameLiving enemy) => AggroList.ContainsKey(enemy);
    }

    private sealed class HybridProbe : HybridCoopRules
    {
        public bool General(GameLiving attacker, GameLiving defender) => GeneralAttack(attacker, defender, true);
    }

    private GameServer _previous;
    private Human _human;
    private Bot _bot;

    [SetUp]
    public void SetUp()
    {
        _previous = GameServer.Instance;
        GameServer.LoadTestDouble((Server)RuntimeHelpers.GetUninitializedObject(typeof(Server)));
        _human = Player(eRealm.Albion);
        _bot = Gamebot(eRealm.Midgard);
    }

    [TearDown]
    public void TearDown() => GameServer.LoadTestDouble(_previous);

    private static T Raw<T>() where T : GameLiving
    {
        T living = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        living.ObjectState = GameObject.eObjectState.Active;
        typeof(GameLiving).GetField("<TempProperties>k__BackingField", Hidden)!.SetValue(living, new PropertyCollection());
        living.effectListComponent = EffectListComponent.Create(living);
        return living;
    }

    private static Human Player(eRealm realm)
    {
        Human human = Raw<Human>();
        human.Realm = realm;
        human.Connection = (GameClient)RuntimeHelpers.GetUninitializedObject(typeof(GameClient));
        human.Connection.Account = new DbAccount { Name = "test", PrivLevel = 1 };
        typeof(GameClient).GetField("<ClientState>k__BackingField", Hidden)!.SetValue(human.Connection, GameClient.eClientState.Playing);
        human.attackComponent = new AttackComponent(human);
        return human;
    }

    private static T With<T>(eRealm realm, ABrain brain) where T : GameNPC
    {
        T npc = Raw<T>();
        npc.Realm = realm;
        typeof(GameNPC).GetField("m_brains", Hidden)!.SetValue(npc, new ArrayList());
        if (brain != null)
        {
            brain.Body = npc;
            typeof(GameNPC).GetField("m_ownBrain", Hidden)!.SetValue(npc, brain);
        }
        return npc;
    }

    private static Bot Gamebot(eRealm realm, GamePlayer owner = null)
    {
        Bot bot = With<Bot>(realm, new ProbeBrain());
        typeof(GameBot).GetField("<Owner>k__BackingField", Hidden)!.SetValue(bot, owner);
        typeof(GameBot).GetField("<IsAutonomousWorldBot>k__BackingField", Hidden)!.SetValue(bot, owner == null);
        bot.attackComponent = new AttackComponent(bot);
        return bot;
    }

    private static bool Allowed(GameLiving attacker, GameLiving defender) =>
        GameServer.ServerRules.IsAllowedToAttack(attacker, defender, true);

    private void AllowedOnlyWithoutImmunity(Func<bool> allowed)
    {
        _human.Immune = false;
        Assert.That(allowed(), Is.True, "control: no immunity");
        _human.Immune = true;
        Assert.That(allowed(), Is.False, "immune");
        _human.Immune = false;
        Assert.That(allowed(), Is.True, "immunity over");
    }

    [Test]
    public void AGamebotMayNotAttackAnImmunePlayer() => AllowedOnlyWithoutImmunity(() => Allowed(_bot, _human));

    [Test]
    public void AnImmunePlayerMayNotAttackAGamebot() => AllowedOnlyWithoutImmunity(() => Allowed(_human, _bot));

    [Test]
    public void AGamebotAndAnImmunePlayersPetMayNotFight()
    {
        Npc pet = With<Npc>(_human.Realm, new ControlledMobBrain(_human));
        AllowedOnlyWithoutImmunity(() => Allowed(_bot, pet));
        AllowedOnlyWithoutImmunity(() => Allowed(pet, _bot));
    }

    [Test]
    public void AGamebotAndAnImmunePlayersCompanionMayNotFight()
    {
        Bot companion = Gamebot(_human.Realm, _human);
        AllowedOnlyWithoutImmunity(() => Allowed(_bot, companion));
        AllowedOnlyWithoutImmunity(() => Allowed(companion, _bot));
    }

    [Test]
    public void AGamebotsPetMayNotAttackAnImmunePlayer()
    {
        Npc pet = With<Npc>(_bot.Realm, new ControlledMobBrain(_bot));
        AllowedOnlyWithoutImmunity(() => Allowed(pet, _human));
    }

    [Test]
    public void AnEnemyPlayersSiegeEngineMayNotHitAnImmunePlayer()
    {
        Engine engine = With<Engine>(eRealm.Midgard, null);
        typeof(GameSiegeWeapon).GetField("m_owner", Hidden)!.SetValue(engine, Player(eRealm.Midgard));
        AllowedOnlyWithoutImmunity(() => Allowed(engine, _human));
    }

    [Test]
    public void ACompanionsProcPetRespectsImmunity()
    {
        Npc pet = With<Npc>(eRealm.Midgard, new ProcPetBrain(Gamebot(eRealm.Midgard, Player(eRealm.Midgard))));
        AllowedOnlyWithoutImmunity(() => Allowed(pet, _human));
    }

    [Test]
    public void ACompanionOfAnEnemyPlayerRespectsImmunity()
    {
        Bot companion = Gamebot(eRealm.Midgard, Player(eRealm.Midgard));
        AllowedOnlyWithoutImmunity(() => Allowed(companion, _human));
    }

    [Test]
    public void ImmunityDoesNotStopMonstersOrRealmGuards()
    {
        _human.Immune = true;
        foreach (Npc npc in new[] { With<Npc>(eRealm.None, null), With<Npc>(eRealm.Midgard, null) })
        {
            Assert.That(Allowed(npc, _human), Is.True);
            Assert.That(Allowed(_human, npc), Is.True);
        }
    }

    [Test]
    public void TheHybridRulesRespectImmunityToo()
    {
        HybridProbe rules = new();
        AllowedOnlyWithoutImmunity(() => rules.General(_bot, _human));
        AllowedOnlyWithoutImmunity(() => rules.General(_human, _bot));
    }

    // Else the bots would spare a mesmerized enemy for the sake of one they may not attack.
    [Test]
    public void AnImmunePlayerAndHisPetAreNoFreeEnemies()
    {
        Npc pet = With<Npc>(_human.Realm, new ControlledMobBrain(_human));
        AllowedOnlyWithoutImmunity(() => BotPvpCrowdControl.IsFreeEnemy(_bot, _human));
        AllowedOnlyWithoutImmunity(() => BotPvpCrowdControl.IsFreeEnemy(_bot, pet));
    }

    [Test]
    public void ABotDoesNotPickAnImmunePlayer() =>
        AllowedOnlyWithoutImmunity(() => ((ProbeBrain)_bot.Brain).CanAggroTarget(_human));

    [Test]
    public void ABotDropsAPlayerWhoBecomesImmuneAndFightsTheNextEnemy()
    {
        ProbeBrain brain = (ProbeBrain)_bot.Brain;
        Bot other = Gamebot(eRealm.Hibernia);
        other.Along = 100;
        brain.Fights(_human, 100);
        brain.Fights(other, 10);
        Assert.That(brain.NextTarget(), Is.SameAs(_human), "control: no immunity");

        _human.Immune = true;
        Assert.That(brain.NextTarget(), Is.SameAs(other));
        Assert.That(brain.StillFights(_human), Is.False);
    }

    [Test]
    public void ABotWhoseOnlyEnemyBecomesImmuneHasNoFightLeft()
    {
        ProbeBrain brain = (ProbeBrain)_bot.Brain;
        brain.Fights(_human, 100);
        Assert.That(brain.NextTarget(), Is.SameAs(_human), "control: no immunity");

        _human.Immune = true;
        Assert.That(brain.NextTarget(), Is.Null);
        Assert.That(brain.HasAggro, Is.False, "an empty list is what sends the bot back to its own business");
    }

    /// <summary>Judged too early, the event would end with "enemy realms cannot fight you here".</summary>
    [Test]
    public void AWaveEventJudgesThePlaceOnlyAfterTheImmunity()
    {
        AllowedOnlyWithoutImmunity(() => WaveSurvivalEvent.PlaceCanBeJudged(_bot, _human));
        _human.Immune = false;
        Assert.That(WaveSurvivalEvent.PlaceCanBeJudged(null, _human), Is.False, "no attacker yet");
    }
}
