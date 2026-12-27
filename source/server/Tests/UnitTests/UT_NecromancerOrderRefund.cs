using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.AI.Brain;
using DOL.Database;
using DOL.Events;
using DOL.GS;
using DOL.GS.Effects;
using DOL.GS.PacketHandler;
using DOL.GS.PlayerClass;
using DOL.GS.PropertyCalc;
using DOL.GS.ServerProperties;
using DOL.GS.Spells;
using NUnit.Framework;

namespace DOL.UnitTests;

/// <summary>
/// A Necromancer pays for a spell the servant casts. When the servant never casts it, the order is dropped and the
/// power is lost, as in the original game. Only an order that a newer one pushed out is refunded. The servant's real casting component runs here; only the client's line of sight answer and
/// the spell's effect are replaced.
/// </summary>
[TestFixture, NonParallelizable]
public sealed class UT_NecromancerOrderRefund
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int FullPower = 100;
    private const int SpellPower = 10;
    private const int Cost = 12; // what a list caster without a focus staff pays for 10 power
    private const int WrapperId = 987001;
    private const int PayloadId = 987101;
    private static readonly SpellLine Line = new("Deathsight", "Deathsight", "Deathsight", true);

    private readonly List<GameLiving> _actors = [];
    private readonly List<int> _spellIds = [];
    private static readonly Dictionary<int, int> ReuseTimers = [];
    private GameServer _oldServer;
    private long _oldTime;
    private int _oldLosTimeout;
    private bool _oldHardInterrupt;
    private PetTestLanguageScope _language;
    private TestRegion _region;
    private Player _player;
    private GameLiving _owner;
    private Servant _servant;
    private NecromancerPetBrain _brain;
    private Enemy _enemy;

    private sealed class EmptyServer : GameServer
    {
        protected override IObjectDatabase DataBaseImpl =>
            DispatchProxy.Create<IObjectDatabase, UT_UnobservedConcentration.EmptyReads>();
        protected override GS.ServerRules.IServerRules ServerRulesImpl => new GS.ServerRules.NormalServerRules();
    }

    private sealed class SpellIndex : SkillBase
    {
        public static Dictionary<int, Spell> Index => m_spellIndex;
        public static Dictionary<string, List<Spell>> Lines => m_lineSpells;
    }

    private sealed class TestRegion : Region
    {
        public TestRegion() : base(new RegionData { Id = 100, Name = "Test", Description = "Test", Mobs = [] }) =>
            _objects = new GameObject[10];

        public void Place(int id, GameObject obj)
        {
            obj.ObjectID = (ushort) id;
            _objects[id - 1] = obj;
        }

        public void Clear(int id) => _objects[id - 1] = null;
    }

    public class ClientPackets : DispatchProxy
    {
        public enum Answer { Later, Yes, No, NotAsked }
        public Answer Mode = Answer.Later;
        public readonly List<string> Messages = [];
        public readonly Queue<(ILosCheckListener Listener, ushort Target)> Questions = new();

        protected override object Invoke(MethodInfo method, object[] args)
        {
            if (method.Name == nameof(IPacketLib.SendMessage))
                Messages.Add((string) args[0]);
            else if (method.Name == nameof(IPacketLib.SendLosCheckRequest))
            {
                var listener = (ILosCheckListener) args[2];
                ushort target = ((GameObject) args[1]).ObjectID;

                if (Mode is Answer.NotAsked)
                    return false;
                if (Mode is Answer.Later)
                    Questions.Enqueue((listener, target));
                else
                    listener.HandleLosCheckResponse(null, Mode is Answer.Yes ? LosCheckResponse.True : LosCheckResponse.False, target);

                return true;
            }

            return method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;
        }
    }

    private sealed class Player : GamePlayer
    {
        private Player() : base(null, null) { }
        public IPacketLib Packets;
        public GameClient TestClient;
        public override IPacketLib Out => Packets;
        public override GameClient Client => TestClient;
        public override bool IsAlive => true;
        public override bool InCombat => false;
        public override int Health { get; set; }
        public override int Mana { get; set; }
        public override byte ManaPercent => (byte) Mana;
        public override void DisableSkill(Skill skill, int duration) => ReuseTimers[skill.ID] = duration;
        public override ICharacterClass CharacterClass => new ClassNecromancer();
        public override int GetModified(eProperty property) => 0;
        public override int GetModifiedSpecLevel(string spec) => 1;
        public override void Notify(DOLEvent e, object sender, EventArgs args) { }
        public override IControlledBrain ControlledBrain { get; set; }
        public override int ChangeMana(GameObject source, eManaChangeType type, int amount)
        {
            int old = Mana;
            Mana = Math.Clamp(Mana + amount, 0, FullPower);
            return Mana - old;
        }
    }

    private sealed class Bot : GameBot
    {
        private Bot() : base((OfflineWorldBotRecord) null) { }
        public override bool IsAlive => true;
        public override bool InCombat => false;
        public override int Mana { get; set; }
        public override byte ManaPercent => (byte) Mana;
        public override int GetModified(eProperty property) => 0;
        public override IControlledBrain ControlledBrain { get; set; }
        public override int GetModifiedSpecLevel(string spec) => 1;
        public override byte Level { get; set; }
        public int OrdersGiven;
        public override ICharacterClass CharacterClass => new ClassNecromancer();
        public override bool IsCasting => false;
        public override void DisableSkill(Skill skill, int duration) => ReuseTimers[skill.ID] = duration;
        public override GameObject TargetObject { get; set; }
        public override bool CastSpell(Spell spell, SpellLine line, bool checkLos) { OrdersGiven++; return true; }
        public override int ChangeMana(GameObject source, eManaChangeType type, int amount)
        {
            int old = Mana;
            Mana = Math.Clamp(Mana + amount, 0, FullPower);
            return Mana - old;
        }
    }

    private sealed class Servant : NecromancerPet
    {
        private Servant() : base(null) { }
        public override string Name { get => "servant"; set { } }
        public override byte Level { get; set; }
        public override int Health { get; set; }
        public override int MaxHealth => 100;
        public override byte HealthPercent => 100;
        public override int Mana { get; set; }
        public override byte ManaPercent => 100;
        public override bool IsAlive => true;
        public override bool InCombat => false;
        public override bool IsMoving => false;
        public override short MaxSpeedBase { get; set; }
        public override void StopMoving() { }
        public override int GetModified(eProperty property) => 100;
        public override GameObject TargetObject { get; set; }
        public override int CalculateCastingTime(SpellHandler spellHandler) => spellHandler.Spell.CastTime;
        public void Silence(long until) => m_silencedTime = until;
    }

    private sealed class Enemy : GameNPC
    {
        public bool Dead;
        public override string Name { get => "enemy"; set { } }
        public override byte Level { get; set; }
        public override int Health { get; set; }
        public override bool IsAlive => !Dead;
    }

    /// <summary>Counts the spells that went off instead of applying them.</summary>
    private sealed class CountingHandler(GameLiving caster, Spell spell, SpellLine line) : SpellHandler(caster, spell, line)
    {
        public static readonly List<int> Fired = [];
        public static Action OnFire;
        public override void FinishSpellCast(GameLiving target)
        {
            Fired.Add(Spell.ID);
            OnFire?.Invoke();
        }
    }

    [SetUp]
    public void SetUp()
    {
        _oldServer = GameServer.Instance;
        _oldTime = GameLoop.GameLoopTime;
        _oldLosTimeout = Properties.LOS_CHECK_TIMEOUT;
        _oldHardInterrupt = Properties.HARD_INTERRUPT_ON_ATTACKED;
        Properties.LOS_CHECK_TIMEOUT = 1500;
        Properties.HARD_INTERRUPT_ON_ATTACKED = true;
        GameServer.LoadTestDouble((EmptyServer) RuntimeHelpers.GetUninitializedObject(typeof(EmptyServer)));
        _language = new PetTestLanguageScope();
        SetTime(100_000);
        ScriptMgr.ClearSpellHandlerCache();
        var cache = (ConcurrentDictionary<eSpellType, Func<GameLiving, Spell, SpellLine, ISpellHandler>>)
            typeof(ScriptMgr).GetField("_spellHandlerConstructorCache", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        cache[eSpellType.DirectDamage] = (caster, spell, line) => new CountingHandler(caster, spell, line);
        CountingHandler.Fired.Clear();
        CountingHandler.OnFire = null;

        _region = new TestRegion();
        _player = Actor<Player>(1);
        _player.Packets = DispatchProxy.Create<IPacketLib, ClientPackets>();
        _player.TestClient = (GameClient) RuntimeHelpers.GetUninitializedObject(typeof(GameClient));
        typeof(GameClient).GetField("<Account>k__BackingField", Hidden).SetValue(_player.TestClient, new DbAccount { Name = "test", Language = "EN" });
        typeof(GameClient).GetField("<ClientState>k__BackingField", Hidden).SetValue(_player.TestClient, GameClient.eClientState.Playing);
        _servant = Actor<Servant>(2);
        _servant.Mana = 5000;
        _servant.MaxSpeedBase = 200;
        _enemy = Actor<Enemy>(3);
        Own(_player);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (GameLiving actor in _actors)
        {
            actor.castingComponent.ServiceObjectId.Unregister();
            actor.attackComponent.ServiceObjectId.Unregister();
            actor.effectListComponent.ServiceObjectId.Unregister();
        }

        _actors.Clear();

        foreach (int id in _spellIds)
            SpellIndex.Index.Remove(id);

        _spellIds.Clear();
        ReuseTimers.Clear();
        SpellIndex.Lines.Remove(Line.KeyName);
        CountingHandler.OnFire = null;
        ScriptMgr.ClearSpellHandlerCache();
        Properties.LOS_CHECK_TIMEOUT = _oldLosTimeout;
        Properties.HARD_INTERRUPT_ON_ATTACKED = _oldHardInterrupt;
        _language.Dispose();
        GameServer.LoadTestDouble(_oldServer);
        SetTime(_oldTime);
    }

    // The spell goes off: never a refund.

    [TestCase(3.0)]
    [TestCase(0.0)]
    public void ASpellThatGoesOffIsNeverRefunded(double castTime)
    {
        Order(1, castTime);
        AnswerLos(LosCheckResponse.True);
        Cast();
        Assert.That(CountingHandler.Fired, Is.EqualTo(new[] { PayloadId + 1 }));
        Think(3);
        _brain.OnRelease();
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost));
        Assert.That(ClosedOrders, Is.Empty);
    }

    [Test]
    public void ASpellThatEndsTheServantIsNotRefunded()
    {
        CountingHandler.OnFire = () => _brain.OnRelease();
        Order(1);
        AnswerLos(LosCheckResponse.True);
        Cast();
        Assert.That(CountingHandler.Fired, Has.Count.EqualTo(1));
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost));
    }

    // The servant can't cast it: the power is lost, one message, nothing left behind.

    [Test]
    public void ADeadTargetCostsThePowerAndDoesNotBlockTheNextOrder()
    {
        _enemy.Dead = true;
        Order(1);
        Think();
        ExpectLoss("dead");

        _enemy.Dead = false;
        _owner.Mana = FullPower;
        Order(2);
        AnswerLos(LosCheckResponse.True);
        Cast();
        Assert.That(CountingHandler.Fired, Is.EqualTo(new[] { PayloadId + 2 }));
    }

    [TestCase(LosCheckResponse.False)]
    [TestCase(LosCheckResponse.Timeout)]
    public void NoLineOfSightCostsThePower(LosCheckResponse answer)
    {
        Order(1);
        Think();
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost), "The question is still open");
        Assert.That(_brain.HasPendingBotCommand, Is.True);
        AnswerLos(answer);
        Think();
        ExpectLoss("see its target");
        Assert.That(Client.Messages, Has.Count.EqualTo(1), "One message, not two");
    }

    [Test]
    public void ARememberedNoLineOfSightAnswerCostsThePower()
    {
        Client.Mode = ClientPackets.Answer.No;
        Order(1);
        Think();
        ExpectLoss("see its target");
    }

    [Test]
    public void OnePaymentIsNeverTwoCasts()
    {
        Order(1);
        AnswerLos(LosCheckResponse.False);
        Think();
        _owner.Mana = FullPower;

        Order(2);
        Think();
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost), "The question is still open");
        AnswerLos(LosCheckResponse.True);
        Cast();
        _brain.CheckSpellQueue();
        AnswerLos(LosCheckResponse.True);
        Cast();
        Assert.That(CountingHandler.Fired, Is.EqualTo(new[] { PayloadId + 2 }));
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ATargetThatLeavesBeforeTheAnswerCostsThePower(bool idReused)
    {
        Order(1);
        _region.Clear(3);

        if (idReused)
            Actor<Enemy>(3);

        AnswerLos(LosCheckResponse.Timeout, 3);
        Wait(3000);
        Think();
        ExpectLoss();
        Assert.That(_brain.HasPendingBotCommand, Is.False);
    }

    [Test]
    public void AQuestionThatWasNeverAskedCostsThePower()
    {
        Client.Mode = ClientPackets.Answer.NotAsked;
        Order(1);
        Wait(3000);
        Think();
        ExpectLoss();
        Assert.That(_brain.HasPendingBotCommand, Is.False);
    }

    [Test]
    public void AnOrderGivenWhileTheServantIsStunnedIsDropped()
    {
        Client.Mode = ClientPackets.Answer.Yes;
        _servant.IsStunned = true;
        Order(1);
        Think();
        ExpectLoss("stunned");
        _servant.IsStunned = false;
        _brain.CheckSpellQueue();
        Cast();
        Assert.That(CountingHandler.Fired, Is.Empty, "A dropped order is not kept for later");
    }

    [Test]
    public void ASilencedServantCostsThePower()
    {
        Order(1);
        _servant.Silence(long.MaxValue);
        AnswerLos(LosCheckResponse.True);
        Think();
        ExpectLoss("silenced");
    }

    [Test]
    public void ATargetOutOfReachCostsThePowerWithOneMessage()
    {
        Client.Mode = ClientPackets.Answer.Yes;
        _enemy.X = 5000;
        _enemy.movementComponent.ForceUpdatePosition();
        Order(1);
        Cast();
        Think();
        ExpectLoss("too far");
        Assert.That(Client.Messages, Has.Count.EqualTo(1), "One message, not two");
    }

    [Test]
    public void AnInstantRefusedWithinTheRepeatGapCostsThePower()
    {
        Client.Mode = ClientPackets.Answer.Yes;
        Order(1, 0);
        _servant.castingComponent.Tick();
        Assert.That(CountingHandler.Fired, Has.Count.EqualTo(1));
        Order(1, 0);
        Think();
        Cast();
        Assert.That(CountingHandler.Fired, Has.Count.EqualTo(1));
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - 2 * Cost));
        Assert.That(ClosedOrders, Has.Length.EqualTo(1));
    }

    [Test]
    public void AnInterruptedCastAndTheOrderBehindItAreBothLost()
    {
        Client.Mode = ClientPackets.Answer.Yes;
        Order(1);
        _servant.castingComponent.Tick();
        Order(2);
        _servant.castingComponent.Tick();
        Think();
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - 2 * Cost), "One is being cast, the other waits its turn");
        Assert.That(_servant.castingComponent.QueuedSpellHandler, Is.Not.Null);

        _servant.StopCurrentSpellcast();
        Think(3);
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - 2 * Cost));
        Assert.That(ClosedOrders, Has.Length.EqualTo(2));
    }

    [Test]
    public void AnAcceptedOrderThatStillGoesOffAfterAStopIsNotRefunded()
    {
        Client.Mode = ClientPackets.Answer.Yes;
        Order(1);
        _servant.StopCurrentSpellcast();
        Think(3);
        Cast();
        Assert.That(CountingHandler.Fired, Has.Count.EqualTo(1));
        Think(3);
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost));
    }

    [Test]
    public void AThirdOrderReplacesTheSecondAndOnlyTheSecondIsGivenBack()
    {
        Client.Mode = ClientPackets.Answer.Yes;

        for (int i = 1; i <= 3; i++)
        {
            Order(i);
            _servant.castingComponent.Tick();
        }

        Think();
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - 2 * Cost));
        Assert.That(ClosedOrders, Has.Length.EqualTo(1));
        Assert.That(ClosedOrders[0], Does.Contain("Payload 2").And.Contain("newer order"));

        for (int i = 0; i < 4; i++)
            Cast();

        Assert.That(CountingHandler.Fired, Is.EqualTo(new[] { PayloadId + 1, PayloadId + 3 }));
    }

    [TestCase(3.0, false)]
    [TestCase(0.0, false)]
    [TestCase(3.0, true)]
    public void AReleasedServantDoesNotCastALostOrder(double castTime, bool started)
    {
        Order(1, castTime);
        AnswerLos(LosCheckResponse.True);

        if (started)
            _servant.castingComponent.Tick();

        _brain.OnRelease();
        Cast();
        Assert.That(CountingHandler.Fired, Is.Empty);
        ExpectLoss();
    }

    [Test]
    public void ReleasingTheServantClosesOpenOrdersOnce()
    {
        Order(1);
        _brain.OnRelease();
        _brain.OnRelease();
        ExpectLoss();
    }

    [TestCase(3.0)]
    [TestCase(0.0)]
    public void AnOrderWaitsForTheUnfinishedSwingAndIsThenCast(double castTime)
    {
        Client.Mode = ClientPackets.Answer.Yes;
        _servant.attackComponent.weaponAction = new WeaponAction(_servant, null, new WeaponAttackSpeeds(null, null, 1000, 0, 1000), 1, 0, null, 0);
        typeof(WeaponAction).GetProperty(nameof(WeaponAction.AttackRoundEndTime)).SetValue(_servant.attackComponent.weaponAction, long.MaxValue);
        Order(1, castTime);
        Client.Messages.Clear();
        Think(3);
        Cast();
        Assert.That(CountingHandler.Fired, Is.Empty);
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost), "Waiting its turn is not a loss");
        Assert.That(Client.Messages, Is.Empty);

        _servant.attackComponent.weaponAction = null;
        Think();
        Cast();
        Assert.That(CountingHandler.Fired, Is.EqualTo(new[] { PayloadId + 1 }));
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost));
    }

    [TestCase(3.0)]
    [TestCase(0.0)]
    public void DuringASwingAThirdOrderReplacesTheFirstAtOnce(double castTime)
    {
        Client.Mode = ClientPackets.Answer.Yes;
        _servant.attackComponent.weaponAction = new WeaponAction(_servant, null, new WeaponAttackSpeeds(null, null, 1000, 0, 1000), 1, 0, null, 0);
        typeof(WeaponAction).GetProperty(nameof(WeaponAction.AttackRoundEndTime)).SetValue(_servant.attackComponent.weaponAction, long.MaxValue);

        for (int i = 1; i <= 3; i++)
            Order(i, castTime);

        Assert.That(_owner.Mana, Is.EqualTo(FullPower - 2 * Cost));
        Assert.That(ClosedOrders, Has.Length.EqualTo(1));
        Assert.That(ClosedOrders[0], Does.Contain("Payload 1").And.Contain("newer order"));

        _servant.attackComponent.weaponAction = null;

        for (int i = 0; i < 4; i++)
        {
            Think();
            Cast();
        }

        Assert.That(CountingHandler.Fired, Is.EqualTo(new[] { PayloadId + 2, PayloadId + 3 }));
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - 2 * Cost));
    }

    /// <summary>Order 1 and 2 share a reuse timer, 3 has none.</summary>
    private void GiveReuseTimers()
    {
        SpellIndex.Lines[Line.KeyName] = [Wrapper(1, SpellPower, 30), Wrapper(2, SpellPower, 30), Wrapper(3, SpellPower)];
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ALostOrderKeepsTheReuseTimer(bool atOnce)
    {
        GiveReuseTimers();

        if (atOnce)
            _enemy.Dead = true;

        Order(1, reuse: 30);

        if (!atOnce)
        {
            Assert.That(ReuseTimers, Is.EqualTo(new Dictionary<int, int> { [WrapperId + 1] = 30_000, [WrapperId + 2] = 30_000 }));
            AnswerLos(LosCheckResponse.False);
        }

        ExpectLoss();
        Assert.That(ReuseTimers, Is.EqualTo(new Dictionary<int, int> { [WrapperId + 1] = 30_000, [WrapperId + 2] = 30_000 }));
    }

    [Test]
    public void ASpellThatGoesOffKeepsItsReuseTimer()
    {
        GiveReuseTimers();
        Client.Mode = ClientPackets.Answer.Yes;
        Order(1, reuse: 30);
        Cast();
        Think(3);
        Assert.That(CountingHandler.Fired, Is.EqualTo(new[] { PayloadId + 1 }));
        Assert.That(ReuseTimers.Values, Is.EqualTo(new[] { 30_000, 30_000 }));
    }

    [Test]
    public void AMissingServantSpellCostsNothing()
    {
        GiveReuseTimers();
        Order(1, payload: false, reuse: 30);
        Assert.That(ReuseTimers, Is.Empty);
        Assert.That(_owner.Mana, Is.EqualTo(FullPower));
    }

    private void KeepSwinging()
    {
        _servant.attackComponent.weaponAction = new WeaponAction(_servant, null, new WeaponAttackSpeeds(null, null, 1000, 0, 1000), 1, 0, null, 0);
        typeof(WeaponAction).GetProperty(nameof(WeaponAction.AttackRoundEndTime)).SetValue(_servant.attackComponent.weaponAction, long.MaxValue);
    }

    [TestCase(3.0)]
    [TestCase(0.0)]
    public void AReplacedOrderGivesTheReuseTimerBack(double castTime)
    {
        GiveReuseTimers();
        KeepSwinging();
        Order(1, castTime, reuse: 30);
        Order(3, castTime);
        Order(3, castTime);
        Assert.That(ReuseTimers, Is.EqualTo(new Dictionary<int, int> { [WrapperId + 1] = 0, [WrapperId + 2] = 0 }));
        Assert.That(ClosedOrders, Has.Length.EqualTo(1));
        Assert.That(ClosedOrders[0], Does.Contain($"regain {Cost} power").And.EndsWith("It is ready again."));
    }

    [Test]
    public void ARefundNeverGoesOverFullPower()
    {
        KeepSwinging();
        Order(1);
        Order(2);
        _owner.Mana = FullPower - 3;
        Order(3, power: 0);
        Assert.That(_owner.Mana, Is.EqualTo(FullPower));
        Assert.That(ClosedOrders, Has.Length.EqualTo(1));
        Assert.That(ClosedOrders[0], Does.Contain("regain 3 power"));
    }

    [Test]
    public void ALostOrderThatCostNothingTellsWhy()
    {
        _owner.Mana = 50;
        Order(1, power: 0);
        AnswerLos(LosCheckResponse.False);
        Think();
        Assert.That(_owner.Mana, Is.EqualTo(50));
        Assert.That(Client.Messages, Has.Count.EqualTo(1));
        Assert.That(Client.Messages[0], Does.Contain("did not cast").And.Not.Contain("regain"));
    }

    [Test]
    public void ASpellTheServantCastsByItselfIsNotTouched()
    {
        _owner.Mana = 50;
        _servant.TargetObject = _enemy;
        _servant.CastSpell(Payload(1, 3), Line, true);
        AnswerLos(LosCheckResponse.False);
        Think(3);
        Assert.That(_owner.Mana, Is.EqualTo(50));
        Assert.That(ClosedOrders, Is.Empty);
        Assert.That(Client.Messages, Has.Count.EqualTo(1), "The old line of sight message stays");
    }

    [Test]
    public void ABotLosesThePowerWithoutAMessage()
    {
        Bot bot = Actor<Bot>(4);
        Own(bot);
        int before = bot.Mana;
        _enemy.Dead = true;
        Order(1);
        Think();
        Assert.That(CountingHandler.Fired, Is.Empty);
        Assert.That(bot.Mana, Is.LessThan(before));
        Assert.That(_brain.HasPendingBotCommand, Is.False);
        Assert.That(Client.Messages, Is.Empty);
    }

    [Test]
    public void ABotPausesItsAttackOrdersAfterALostOne()
    {
        Bot bot = Actor<Bot>(4);
        Own(bot);
        var botBrain = new BotBrain { Body = bot };
        typeof(GameNPC).GetField("m_ownBrain", Hidden).SetValue(bot, botBrain);
        ((Dictionary<int, SpellLine>) typeof(BotBrain).GetField("_knownSpellLines", Hidden).GetValue(botBrain))[WrapperId + 1] = Line;
        MethodInfo attack = typeof(BotBrain).GetMethod("TryIssueNecromancerServantCommand", Hidden);
        _enemy.Dead = true;
        Order(1);
        _enemy.Dead = false;
        bot.Level = 50;
        bot.TargetObject = _enemy;
        bot.Spells = [Wrapper(1, SpellPower)];

        Wait(1900);
        attack.Invoke(botBrain, [BotBrain.eCheckSpellType.Offensive]);
        Assert.That(bot.OrdersGiven, Is.Zero);
        Wait(200);
        attack.Invoke(botBrain, [BotBrain.eCheckSpellType.Offensive]);
        Assert.That(bot.OrdersGiven, Is.EqualTo(1));
    }

    private ClientPackets Client => (ClientPackets) (object) _player.Packets;
    private string[] ClosedOrders => Client.Messages.Where(message => message.Contains("did not cast")).ToArray();

    private void ExpectLoss(string reason = null)
    {
        Assert.That(CountingHandler.Fired, Is.Empty);
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost));
        Assert.That(ClosedOrders, Has.Length.EqualTo(1));
        Assert.That(ClosedOrders[0], Does.Not.Contain("regain").And.Not.Contain("ready again"));

        if (reason != null)
            Assert.That(ClosedOrders[0], Does.Contain(reason));

        Think(3);
        Assert.That(_owner.Mana, Is.EqualTo(FullPower - Cost));
        Assert.That(ClosedOrders, Has.Length.EqualTo(1));
    }

    private void Own(GameLiving owner)
    {
        _owner = owner;
        _owner.Mana = FullPower;
        _brain = new NecromancerPetBrain(owner) { Body = _servant, FSM = new FSM() };
        typeof(GameNPC).GetField("m_ownBrain", Hidden).SetValue(_servant, _brain);
        _owner.ControlledBrain = _brain;
    }

    private static Spell Payload(int number, double castTime) => new(new DbSpell
    {
        SpellID = PayloadId + number, Name = $"Payload {number}", Type = "DirectDamage", Target = "Enemy",
        Range = 1500, CastTime = castTime, Damage = 1
    }, 1);

    private static Spell Wrapper(int number, int power, int reuse = 0) => new(new DbSpell
    {
        SpellID = WrapperId + number, Name = $"Order {number}", Type = "PetSpell", Target = "Enemy",
        Range = 1500, Power = power, SubSpellID = PayloadId + number, RecastDelay = reuse
    }, 1);

    /// <summary>The shade finishes its own cast, as in play: it pays and orders the servant.</summary>
    private void Order(int number, double castTime = 3, int power = SpellPower, bool payload = true, int reuse = 0)
    {
        if (payload)
        {
            SpellIndex.Index[PayloadId + number] = Payload(number, castTime);
            _spellIds.Add(PayloadId + number);
        }

        var handler = (SpellHandler) Activator.CreateInstance(
            typeof(SpellHandler).Assembly.GetType("DOL.GS.Spells.PetSpellHandler"), _owner, Wrapper(number, power, reuse), Line);
        handler.FinishSpellCast(_enemy);
    }

    private void AnswerLos(LosCheckResponse answer, ushort target = 0)
    {
        int count = Client.Questions.Count;

        while (count-- > 0)
        {
            var question = Client.Questions.Dequeue();
            question.Listener.HandleLosCheckResponse(_player, answer, target == 0 ? question.Target : target);
        }
    }

    private void Cast()
    {
        _servant.castingComponent.Tick();
        Wait(3500);
        _servant.castingComponent.Tick();
    }

    private void Think(int times = 1)
    {
        while (times-- > 0)
            _brain.Think();
    }

    private static void Wait(int milliseconds) => SetTime(GameLoop.GameLoopTime + milliseconds);

    private T Actor<T>(int id) where T : GameLiving
    {
        T actor = (T) RuntimeHelpers.GetUninitializedObject(typeof(T));

        foreach (string field in new[] { "_changeHealthLock", "_changeManaLock", "_changeEnduranceLock", "_abilitiesLock", "_disabledSkillsLock" })
            Set(typeof(GameLiving), actor, field, new System.Threading.Lock());

        Set(typeof(GameLiving), actor, "m_disabledSkills", new Dictionary<(int, Type), (long, Skill)>());

        foreach (string property in new[] { "ItemBonus", "AbilityBonus", "BaseBuffBonusCategory", "SpecBuffBonusCategory", "OtherBonus", "DebuffCategory", "SpecDebuffCategory" })
            Set(typeof(GameLiving), actor, $"<{property}>k__BackingField", new PropertyIndexer());

        Set(typeof(GameLiving), actor, "<TempProperties>k__BackingField", new PropertyCollection());
        Set(typeof(GameLiving), actor, "m_effects", new GameEffectList(actor));
        Set(typeof(GameLiving), actor, "m_abilities", new Dictionary<string, Ability>());
        Set(typeof(GameLiving), actor, "<ActivePulseSpells>k__BackingField", new ConcurrentDictionary<eSpellType, Spell>());

        if (actor is GameNPC)
        {
            Set(typeof(GameNPC), actor, "m_brains", new ArrayList());
            Set(typeof(GameNPC), actor, "m_spells", new List<Spell>());
        }

        actor.CurrentRegion = _region;
        actor.ObjectState = GameObject.eObjectState.Active;
        actor.castingComponent = CastingComponent.Create(actor);
        actor.effectListComponent = EffectListComponent.Create(actor);
        actor.attackComponent = new AttackComponent(actor);
        actor.styleComponent = StyleComponent.Create(actor);

        if (actor is GameNPC npc)
        {
            npc.castingComponent = (NpcCastingComponent) actor.castingComponent;
            npc.movementComponent = new NpcMovementComponent(npc);
            actor.movementComponent = npc.movementComponent;
            npc.movementComponent.ForceUpdatePosition();
        }

        if (actor is not Enemy)
            Set(typeof(GameObject), actor, "<Realm>k__BackingField", eRealm.Albion);

        _region.Place(id, actor);
        _actors.Add(actor);
        return actor;
    }

    private static void Set(Type type, object target, string field, object value) => type.GetField(field, Hidden).SetValue(target, value);

    private static void SetTime(long value) =>
        typeof(GameLoop).GetProperty(nameof(GameLoop.GameLoopTime)).SetValue(null, value);
}
