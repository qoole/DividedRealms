using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using DOL.Events;
using DOL.GS;
using DOL.GS.PacketHandler;
using DOL.GS.Spells;
using DOL.Language;

namespace DOL.AI.Brain
{
    /// <summary>
    /// A brain for the necromancer pets.
    /// </summary>
    /// <author>Aredhel</author>
    public class NecromancerPetBrain : ControlledMobBrain
    {
        public NecromancerPetBrain(GameLiving owner) : base(owner) { }

        public void CancelCompanionTravelBuffs()
        {
            if (Owner is not GameBot bot || !CompanionFollowPolicy.WaitingForLeaderToStop(bot) ||
                !HasPendingSelfBuffCommand) return;
            // Between the dequeue and the enqueue below a kept order is in no queue: SettleLostOrders must not look then.
            lock (_queueLock)
            {
                // The native helpful-command queue is at most two entries.
                var retained = new System.Collections.Generic.List<SpellQueueEntry>(2);
                int count = m_spellQueue.Count;
                for (int i = 0; i < count && m_spellQueue.TryDequeue(out SpellQueueEntry entry); i++)
                    if (entry.Target != Body || !CompanionFollowPolicy.IsOrdinaryBuff(Body, entry.Spell))
                    {
                        retained.Add(entry);
                        m_spellQueue.Enqueue(entry);
                    }
                // Native StopCurrentSpellcast also clears this queue. Preserve
                // any non-buff command that was waiting behind the canceled buff.
                if (CompanionFollowPolicy.CancelOrdinaryBuffs(Body))
                    foreach (SpellQueueEntry entry in retained) m_spellQueue.Enqueue(entry);
            }
        }

        // Native casting requests are asynchronous. The queue can be empty
        // before IsCasting becomes true, including while waiting for LoS.
        public bool HasPendingBotCommand => HasSpellsQueued() || HasAttackSpellsQueued() ||
            Body?.IsCasting == true || Body?.castingComponent?.HasPendingSkillRequests == true ||
            Body?.castingComponent?.HasPendingLosCheckRequests == true;

        /// <summary>
        /// True only while the servant is verifiably processing a helpful
        /// command on itself. A previous enemy may remain in the aggro list
        /// until maintenance runs; that stale flag must not cancel this cast.
        /// </summary>
        public bool HasPendingSelfBuffCommand
        {
            get
            {
                if (Body == null)
                    return false;

                SpellHandler current = Body.castingComponent?.SpellHandler;
                if (current?.Spell != null)
                    return current.Target == Body && !current.Spell.IsHarmful;

                SpellHandler queued = Body.castingComponent?.QueuedSpellHandler;
                if (queued?.Spell != null)
                    return queued.Target == Body && !queued.Spell.IsHarmful;

                if (m_spellQueue.TryPeek(out SpellQueueEntry command))
                    return command.Target == Body && command.Spell?.IsHarmful == false;

                return Body.TargetObject == Body &&
                       Body.castingComponent?.TryPeekPendingSpell(out Spell pending) == true &&
                       pending?.IsHarmful == false;
            }
        }

        /// <summary>
        /// Brain main loop.
        /// </summary>
        /// <summary>
        /// A servant command that has been pending this long is dropped (owner 2026-10-29: a Necromancer companion in
        /// Keltoi Fogou stood facing its servant after the fight, for good). A self-buff the servant cannot finish (no
        /// power, a target check it keeps failing) stayed queued, and both the shade and the servant waited on it.
        /// </summary>
        public const long PendingCommandLimitMilliseconds = 10_000;
        private long _pendingCommandSince;

        /// <summary>True when a pending command was stuck past the limit and has just been dropped.</summary>
        public bool DropStuckCommand()
        {
            long now = GameLoop.GameLoopTime;
            // Only out of combat: in a fight the servant's commands follow each other all the time.
            if (!HasPendingBotCommand || Body?.InCombat == true || Owner is GameLiving { InCombat: true } ||
                Owner is GameBot { Brain: BotBrain { HasAggro: true } })
            {
                _pendingCommandSince = 0;
                return false;
            }
            if (_pendingCommandSince == 0)
            {
                _pendingCommandSince = now;
                return false;
            }
            if (now - _pendingCommandSince < PendingCommandLimitMilliseconds)
                return false;
            _pendingCommandSince = 0;
            ClearSpellQueue();
            ClearAttackSpellQueue();
            if (Body?.IsCasting == true)
                Body.StopCurrentSpellcast();
            if (Owner is GameBot bot)
                DOL.Logging.LoggerManager.Create(typeof(NecromancerPetBrain)).Info(
                    $"NECRO_SERVANT_COMMAND_DROPPED bot=\"{bot.Name}\" servant=\"{Body?.Name}\" region={Body?.CurrentRegionID} " +
                    $"after={PendingCommandLimitMilliseconds / 1000}s");
            return true;
        }

        public override void Think()
        {
            SettleLostOrders();

            if (WarlockPetFearEffect.IsFleeing(Body))
                return;

            DropStuckCommand();
            // The shade issues a servant self-buff while its own route may still
            // be running. Follow movement then restarts the three-second servant
            // cast on every pet pulse. Freeze only this verified helpful
            // self-command. Any attack against the shade or servant immediately
            // releases the hold and lets the normal combat FSM defend them.
            if (HasPendingSelfBuffCommand && Owner is GameBot { Brain: BotBrain ownerBrain } owner &&
                !owner.InCombat && !owner.IsAttacking && !ownerBrain.HasAggro &&
                !Body.InCombat && !Body.IsAttacking)
            {
                if (Body.IsMoving)
                    Body.StopMoving();
                CheckSpellQueue();
                return;
            }

            // An attack that ended during its last swing leaves the orders that waited for it.
            if (!Body.IsCasting && (HasSpellsQueued() || HasAttackSpellsQueued()) && Body.attackComponent.weaponAction?.IsAttackRoundFinished != false)
                CheckSpellQueue();

            CheckTether();
            FSM.Think();
        }

        public override void Attack(GameObject target)
        {
            if (m_orderAttackTarget == null && !Body.InCombat)
                ClearAttackSpellQueue();

            base.Attack(target);
        }

        public override bool CanSpellStillBeCastOnTarget(Spell spell, GameLiving target)
        {
            return true;
        }

        public override void Disengage()
        {
            base.Disengage();
            ClearAttackSpellQueue();
        }

        public override void OnAttackedByEnemy(AttackData ad)
        {
            base.OnAttackedByEnemy(ad);

            // The servant is the vulnerable half of a Necromancer. Persistent
            // and temporary GameBot shades have no human input to cancel an
            // autonomous route, so hand a real hit back to the owner at once.
            // The ordinary BotBrain then chooses the legal spell/range action;
            // this does not give the shade a separate combat implementation.
            if (Owner is not GameBot { Brain: BotBrain ownerBrain } owner ||
                ad?.GeneratesAggro != true || ad.Attacker is not GameLiving attacker ||
                !attacker.IsAlive || attacker.ObjectState is not GameObject.eObjectState.Active ||
                attacker.CurrentRegion != owner.CurrentRegion ||
                !GameServer.ServerRules.IsAllowedToAttack(owner, attacker, true))
            {
                return;
            }

            owner.WakeRecoveryRest();
            owner.StopMovingOnPath();
            owner.StopFollowing();
            owner.StopMoving();
            ownerBrain.AddToAggroList(attacker, Math.Max(1, ad.Damage + ad.CriticalDamage));
            BotBrain.EnterOwnedPetCombatState(ownerBrain.FSM);
            ownerBrain.NextThinkTick = GameLoop.GameLoopTime;
        }

        #region Events

        public void OnOwnerFinishPetSpellCast(Spell spell, SpellLine spellLine, GameLiving target, int powerPaid = 0, List<Spell> disabledSpells = null)
        {
            _openOrders[spell] = new(target, powerPaid, disabledSpells ?? []);

            if (Body.IsCasting)
                MessageToHumanOwner("AI.Brain.Necromancer.CastSpellAfterAction", eChatType.CT_System, Body.Name);

            if (spell.IsInstantCast)
                AddToAttackSpellQueue(spell, spellLine, target);
            else
                AddToSpellQueue(spell, spellLine, target);

            // Immediately try to cast.
            CheckSpellQueue();
        }

        public void OnPetBeginCast(Spell spell, SpellLine spellLine)
        {
            DebugMessageToOwner($"Now casting '{spell}'");

            // This message is for spells from the spell queue only, so suppress it for insta cast buffs coming from the pet itself.
            if (spellLine.Name != NecromancerPet.PetInstaSpellLine)
            {
                Owner.Notify(GameLivingEvent.CastStarting, Body, new CastingEventArgs(Body.CurrentSpellHandler));
                MessageToHumanOwner("AI.Brain.Necromancer.PetCastingSpell", eChatType.CT_System, Body.Name);
            }
        }

        /// <summary>
        /// Process events.
        /// </summary>
        public override void Notify(DOLEvent e, object sender, EventArgs args)
        {
            base.Notify(e, sender, args);

            if (e == GameLivingEvent.CastFailed)
            {
                // Tell owner why cast has failed.
                switch ((args as CastFailedEventArgs).Reason)
                {
                    case CastFailedEventArgs.Reasons.TargetTooFarAway:
                        if (!LoseOrder((args as CastFailedEventArgs).SpellHandler?.Spell, "its target is too far away"))
                            MessageToHumanOwner("AI.Brain.Necromancer.ServantFarAwayToCast", eChatType.CT_SpellResisted);
                        break;

                    case CastFailedEventArgs.Reasons.NotEnoughPower:
                        MessageToHumanOwner("AI.Brain.Necromancer.NoPower", eChatType.CT_SpellResisted, Body.Name);
                        break;
                }
            }
            else if (e == GameLivingEvent.AttackFinished)
                Owner.Notify(GameLivingEvent.AttackFinished, Owner, args);
        }

        #endregion

        #region Orders

        /// <summary>
        /// The spells the owner paid for that the servant has neither cast nor lost yet. The key is the ordered Spell object
        /// itself: every order gets its own copy, and the servant's own spells are never in here.
        /// </summary>
        private readonly ConcurrentDictionary<Spell, OpenOrder> _openOrders = new(ReferenceEqualityComparer.Instance);

        // Held while an order moves between the queues and the casting component, so that it is never seen in neither.
        private readonly Lock _queueLock = new();

        private const string TARGET_DEAD = "its target is dead or gone";
        private const int BOT_PAUSE_AFTER_LOST_ORDER = 2000;

        private readonly record struct OpenOrder(GameLiving Target, int PowerPaid, List<Spell> DisabledSpells);

        /// <summary>A bot gives no attack order before this time: it would repeat a lost one, and pay again, without end.</summary>
        public long NextBotOrderTick { get; private set; }

        /// <summary>The servant's spell goes off: from here on its power is spent.</summary>
        public void OnOrderFired(Spell spell)
        {
            _openOrders.TryRemove(spell, out _);
        }

        /// <summary>
        /// Closes an order the servant will not cast. The owner is told why; the power and the reuse timer are lost, as in the
        /// original game. Only call it for a spell that can no longer go off. False if the spell is no open order.
        /// </summary>
        public bool LoseOrder(Spell spell, string reason) => CloseOrder(spell, reason, false);

        /// <summary>
        /// Closes an order that a newer one pushed out. Only here the owner gets the power and the reuse timer back (patch 1.79).
        /// </summary>
        public bool ReplaceOrder(Spell spell) => CloseOrder(spell, "a newer order took its place", true);

        private bool CloseOrder(Spell spell, string reason, bool refund)
        {
            if (spell == null || !_openOrders.TryRemove(spell, out OpenOrder order))
                return false;

            NextBotOrderTick = GameLoop.GameLoopTime + BOT_PAUSE_AFTER_LOST_ORDER;

            if (refund)
            {
                foreach (Spell disabledSpell in order.DisabledSpells)
                    Owner.DisableSkill(disabledSpell, 0);
            }

            if (!Owner.IsAlive)
                return true;

            int returned = refund && order.PowerPaid > 0 ? Owner.ChangeMana(Owner, eManaChangeType.Spell, order.PowerPaid) : 0;

            if (Owner is GamePlayer playerOwner)
            {
                string message = $"The {Body.Name} did not cast {spell.Name}: {reason}.";

                if (returned > 0)
                    message += $" You regain {returned} power.";

                if (refund && order.DisabledSpells.Count > 0)
                    message += " It is ready again.";

                MessageToOwner(message, eChatType.CT_SpellResisted, playerOwner);
            }

            return true;
        }

        /// <summary>
        /// Closes every order that is in no queue and that the casting component no longer has. Asking here covers all the
        /// ways a cast can end. The result of CastSpell can't be used: it is also false for a spell that may still go off.
        /// </summary>
        private void SettleLostOrders()
        {
            if (_openOrders.IsEmpty)
                return;

            lock (_queueLock)
            {
                foreach ((Spell spell, OpenOrder order) in _openOrders)
                {
                    if (IsQueued(m_spellQueue, spell) || IsQueued(m_attackSpellQueue, spell) || Body.castingComponent.IsHandling(spell))
                        continue;

                    LoseOrder(spell, GetLossReason(spell, order));
                }
            }

            static bool IsQueued(ConcurrentQueue<SpellQueueEntry> queue, Spell spell)
            {
                foreach (SpellQueueEntry entry in queue)
                {
                    if (ReferenceEquals(entry.Spell, spell))
                        return true;
                }

                return false;
            }
        }

        private string GetLossReason(Spell spell, OpenOrder order)
        {
            if (NeedsLivingTarget(spell) && order.Target?.IsAlive != true)
                return TARGET_DEAD;

            if (Body.IsCrowdControlled)
                return "it is mesmerized or stunned";

            return Body.IsSilenced ? "it is silenced" : "its cast was refused or interrupted";
        }

        private static bool NeedsLivingTarget(Spell spell)
        {
            return spell.Target is not eSpellTarget.SELF && spell.Range != 0;
        }

        public override void OnRelease()
        {
            // The servant lives until the end of the tick. It must not cast an order that is reported as lost.
            Body.castingComponent.ClearSpellHandlers();
            Body.castingComponent.ClearStartRequests();

            foreach (Spell spell in _openOrders.Keys)
                LoseOrder(spell, "it is no longer under your control");

            base.OnRelease();
        }

        #endregion

        #region Spell Queue

        /// <summary>
        /// See if there are any spells queued up and if so, get the first one
        /// and cast it.
        /// </summary>
        public bool CheckSpellQueue()
        {
            // Only start casting if the pet has finished his attack round.
            // This will be false most of the time, unless called from the attack component directly.
            if (Body.attackComponent.weaponAction?.IsAttackRoundFinished == false)
            {
                MessageToHumanOwner("AI.Brain.Necromancer.CastSpellAfterAction", eChatType.CT_System, Body.Name);
                return false;
            }

            // Check the attack spell queue before casting spells.
            // This allows instant spells such as FP to be activated first.
            if (!Body.IsCasting)
                CheckAttackSpellQueue();

            lock (_queueLock)
            {
                SpellQueueEntry entry = TakeSpell(m_spellQueue);
                return entry != null && CastSpell(entry.Spell, entry.SpellLine, entry.Target, true);
            }
        }

        /// <summary>
        /// See if there are any spells queued up and if so, get the first one and cast it.
        /// </summary>
        public void CheckAttackSpellQueue()
        {
            lock (_queueLock)
            {
                int spellsQueued = m_attackSpellQueue.Count;

                for (int i = 0; i < spellsQueued; i++)
                {
                    SpellQueueEntry entry = TakeSpell(m_attackSpellQueue);

                    if (entry != null)
                        CastSpell(entry.Spell, entry.SpellLine, entry.Target, true);
                }
            }
        }

        /// <summary>
        /// Try to cast a spell, returning true if the spell started to cast.
        /// </summary>
        /// <returns>Whether or not the spell started to cast.</returns>
        private bool CastSpell(Spell spell, SpellLine line, GameObject target, bool checkLos)
        {
            GameLiving spellTarget = target as GameLiving;

            // Target must be alive, or this is a self spell, or this is a pbaoe spell.
            if (spellTarget?.IsAlive == true || !NeedsLivingTarget(spell))
            {
                if (spell.CastTime > 0)
                    Body.attackComponent.StopAttack();

                Body.TargetObject = spellTarget;
                return Body.CastSpell(spell, line, checkLos);
            }
            else
            {
                DebugMessageToOwner("Invalid target for spell '" + spell.Name + "'");
                LoseOrder(spell, TARGET_DEAD);
                return false;
            }
        }

        /// <summary>
        /// This class holds a single entry for the spell queue.
        /// </summary>
        private class SpellQueueEntry
        {
            public Spell Spell { get; }
            public SpellLine SpellLine { get; }
            public GameLiving Target { get; }

            public SpellQueueEntry(Spell spell, SpellLine spellLine, GameLiving target)
            {
                Spell = spell;
                SpellLine = spellLine;
                Target = target;
            }

            public SpellQueueEntry(SpellQueueEntry entry) : this(entry.Spell, entry.SpellLine, entry.Target) { }
        }

        private ConcurrentQueue<SpellQueueEntry> m_spellQueue = new();
        private ConcurrentQueue<SpellQueueEntry> m_attackSpellQueue = new();

        public void ClearSpellQueue()
        {
            m_spellQueue.Clear();
        }

        public void ClearAttackSpellQueue()
        {
            m_attackSpellQueue.Clear();
        }

        /// <summary>
        /// Whether or not any spells are queued.
        /// </summary>
        public bool HasSpellsQueued()
        {
            return !m_spellQueue.IsEmpty;
        }

        /// <summary>
        /// Whether or not any spells are queued.
        /// </summary>
        public bool HasAttackSpellsQueued()
        {
            return !m_attackSpellQueue.IsEmpty;
        }

        /// <summary>
        /// Takes the next spell off the queue. It is not put back when the servant can't cast it: the order is lost then.
        /// </summary>
        /// <returns>The next spell or null, if no spell is in the queue.</returns>
        private SpellQueueEntry TakeSpell(ConcurrentQueue<SpellQueueEntry> queue)
        {
            if (queue.TryDequeue(out SpellQueueEntry spellQueueEntry))
                DebugMessageToOwner(string.Format("Taking spell '{0}' from the start of the queue in order to cast it", spellQueueEntry.Spell.Name));

            return spellQueueEntry;
        }

        /// <summary>
        /// Add a spell to the queue. If there are already 2 spells in the
        /// queue, remove the spell that the pet would cast next.
        /// </summary>
        /// <param name="spell">The spell to add.</param>
        /// <param name="spellLine">The spell line the spell is in.</param>
        /// <param name="target">The target to cast the spell on.</param>
        private void AddToSpellQueue(Spell spell, SpellLine spellLine, GameLiving target)
        {
            while (m_spellQueue.Count >= 2)
            {
                if (m_spellQueue.TryDequeue(out SpellQueueEntry spellQueueEntry))
                    ReplaceOrder(spellQueueEntry.Spell);
            }

            DebugMessageToOwner(string.Format("Adding spell '{0}' to the end of the queue", spell.Name));
            m_spellQueue.Enqueue(new SpellQueueEntry(spell, spellLine, target));
        }

        /// <summary>
        /// Add a spell to the queue. If there are already 2 spells in the
        /// queue, remove the spell that the pet would cast next.
        /// </summary>
        /// <param name="spell">The spell to add.</param>
        /// <param name="spellLine">The spell line the spell is in.</param>
        /// <param name="target">The target to cast the spell on.</param>
        private void AddToAttackSpellQueue(Spell spell, SpellLine spellLine, GameLiving target)
        {
            while (m_attackSpellQueue.Count >= 2)
            {
                if (m_attackSpellQueue.TryDequeue(out SpellQueueEntry spellQueueEntry))
                    ReplaceOrder(spellQueueEntry.Spell);
            }

            DebugMessageToOwner(string.Format("Adding spell '{0}' to the end of the queue", spell.Name));
            m_attackSpellQueue.Enqueue(new SpellQueueEntry(spell, spellLine, target));
        }

        #endregion

        #region Tether

        private const int SOFT_TETHER_RANGE = 1500;
        private const int HARD_TETHER_RANGE = 2000;
        private TetherTimer _tetherTimer = null;

        private void CheckTether()
        {
            // Bot movement is server-controlled: never kill a living servant
            // merely because its owner/path temporarily falls behind. Keep
            // the existing controlled-brain follow/combat behavior. World
            // removal and stable travel still perform their normal cleanup.
            // Human players retain the original distance warning and cutoff.
            if (Owner is GameBot)
            {
                _tetherTimer?.Stop();
                _tetherTimer = null;
                return;
            }

            // Check if pet is past hard tether range. If so, cut it right away.
            if (!Body.IsWithinRadius(Owner, HARD_TETHER_RANGE))
            {
                _tetherTimer?.Stop();
                (Body as NecromancerPet).CutTether();
                return;
            }

            // Check if pet is out of soft tether range.
            if (!Body.IsWithinRadius(Owner, SOFT_TETHER_RANGE))
                _tetherTimer ??= new(Body as NecromancerPet);
            else
            {
                if (_tetherTimer != null)
                {
                    // Pet is back in range, stop the timer.
                    _tetherTimer.OnReturnWithinRange();
                    _tetherTimer = null;
                }
            }
        }

        /// <summary>
        /// Timer for pet out of tether range.
        /// </summary>
        private class TetherTimer : ECSGameTimerWrapperBase
        {
            private NecromancerPet _pet;
            private GamePlayer _playerOwner;
            public int SecondsRemaining { get; set; } = 10;

            public TetherTimer(NecromancerPet pet) : base(pet)
            {
                _pet = pet;
                _playerOwner = pet.Owner as GamePlayer;
                Start(0);
            }

            protected override int OnTick(ECSGameTimer timer)
            {
                if (SecondsRemaining > 0)
                {
                    // Pet past its tether, update effect icon (remaining time) and send warnings to owner at t = 10 seconds and t = 5 seconds.
                    SetShadeIconRemainingTime(SecondsRemaining);

                    if (_playerOwner != null)
                    {
                        if (SecondsRemaining == 10)
                            MessageToOwner(LanguageMgr.GetTranslation(_playerOwner.Client.Account.Language, "AI.Brain.Necromancer.PetTooFarBeLostSecIm", SecondsRemaining), eChatType.CT_System, _playerOwner);
                        else if (SecondsRemaining == 5)
                            MessageToOwner(LanguageMgr.GetTranslation(_playerOwner.Client.Account.Language, "AI.Brain.Necromancer.PetTooFarBeLostSec", SecondsRemaining), eChatType.CT_System, _playerOwner);
                    }

                    SecondsRemaining -= 1;
                    return 1000;
                }

                Stop();

                if (_playerOwner != null)
                    MessageToOwner(LanguageMgr.GetTranslation(_playerOwner.Client.Account.Language, "AI.Brain.Necromancer.HaveLostBondToPet"), eChatType.CT_System, _playerOwner);

                _pet.CutTether();
                return 0;
            }

            public void OnReturnWithinRange()
            {
                SetShadeIconRemainingTime(-1);
                Stop();
            }

            private void SetShadeIconRemainingTime(int duration)
            {
                if (_playerOwner == null)
                    return;

                if (EffectListService.GetEffectOnTarget(_playerOwner, eEffect.Shade) is not NecromancerShadeECSGameEffect shadeEffect)
                    return;

                shadeEffect.SetTetherTimer(duration);
                shadeEffect.NeedsClientUpdate = true;
                int effectsCount = 1;
                _playerOwner.Out.SendUpdateIcons(ref effectsCount);
            }
        }

        /// <summary>
        /// Send a message to the shade.
        /// </summary>
        public static void MessageToOwner(string message, eChatType chatType, GamePlayer owner)
        {
            if ((owner != null) && (message.Length > 0))
                owner.Out.SendMessage(message, chatType, eChatLoc.CL_SystemWindow);
        }

        private void MessageToHumanOwner(string translationKey, eChatType chatType, params object[] arguments)
        {
            if (Owner is not GamePlayer playerOwner)
                return;
            MessageToOwner(
                LanguageMgr.GetTranslation(playerOwner.Client.Account.Language, translationKey, arguments),
                chatType,
                playerOwner);
        }

        /// <summary>
        /// For debugging purposes only.
        /// </summary>
        private void DebugMessageToOwner(string message)
        {
            if (GS.ServerProperties.Properties.ENABLE_DEBUG)
            {
                long tick = GameLoop.GameLoopTime;
                long seconds = tick / 1000;
                long minutes = seconds / 60;

                MessageToOwner(string.Format("[{0:00}:{1:00}.{2:000}] {3}", minutes % 60, seconds % 60, tick % 1000, message), eChatType.CT_Staff, Owner as GamePlayer);
            }
        }

        #endregion
    }
}
