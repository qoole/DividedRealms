using DOL.AI.Brain;
using DOL.GS.Keeps;
using DOL.GS.ServerProperties;
using DOL.GS.Styles;
using DOL.Database;
using static DOL.GS.GameObject;

namespace DOL.GS
{
    public class NpcAttackAction : AttackAction, ILosCheckListener
    {
        private const double TIME_TO_TARGET_THRESHOLD_BEFORE_RANGED_SWITCH = 500; // NPCs will switch to ranged if further than melee range + (this * maxSpeed * 0.001).

        private readonly GameNPC _npcOwner;
        private CheckLosTimer _checkLosTimer;
        private bool _hasLos;
        private GameObject _losCheckTarget;
        private bool _wasMeleeWeaponSwitchForced; // Used to prevent NPCs from switching to their ranged weapon automatically if they explicitly switched to a melee weapon during combat.

        private static int LosCheckInterval => Properties.CHECK_LOS_DURING_RANGED_ATTACK_MINIMUM_INTERVAL;
        private bool IsArcherGuardOrImmobile => _npcOwner is GuardArcher || _npcOwner.MaxSpeedBase == 0;

        public NpcAttackAction(GameNPC owner) : base(owner)
        {
            _npcOwner = owner;
        }

        public override void ForgetDeparted()
        {
            base.ForgetDeparted();
            if (GameLiving.HasDeparted(_losCheckTarget))
                _losCheckTarget = null;
        }

        protected override bool PrepareMeleeAttack()
        {
            // Check spells before attacking to allow spell casting opportunity.
            // The NPC service's think cycles are not synchronized with attack cycles,
            // so without this, melee-attacking NPCs cannot reliably cast spells.
            if (_npcOwner.Brain is NecromancerPetBrain necroBrain)
            {
                if (necroBrain.CheckSpellQueue())
                    return false;
            }
            else if (_npcOwner.Brain is StandardMobBrain brain)
            {
                if (brain.CheckSpells(StandardMobBrain.eCheckSpellType.Offensive))
                {
                    _npcOwner.StopAttack();
                    return false;
                }
            }
            else if (_npcOwner.Brain is BotBrain botBrain)
            {
                if (botBrain.CheckSpells(BotBrain.eCheckSpellType.Offensive))
                {
                    _npcOwner.StopAttack();
                    return false;
                }
            }

            if (!_npcOwner.IsAttacking)
                return false;

            int meleeAttackRange = _npcOwner.MeleeAttackRange;
            int maxSpeed = _npcOwner.MaxSpeed;

            if (maxSpeed > 0)
                meleeAttackRange += (int) (TIME_TO_TARGET_THRESHOLD_BEFORE_RANGED_SWITCH * maxSpeed * 0.001);

            // NPCs try to switch to their ranged weapon whenever possible.
            DbInventoryItem distanceWeapon = _npcOwner.Inventory?.GetItem(eInventorySlot.DistanceWeapon);
            bool isGameBot = _npcOwner is GameBot;
            GameBot rangedBot = _npcOwner as GameBot;
            eCharacterClass botClass = rangedBot?.CharacterClass != null
                ? (eCharacterClass)rangedBot.CharacterClass.ID
                : eCharacterClass.Unknown;
            bool botCanUseRanged = rangedBot != null && BotRangedCombat.CanUse(rangedBot, distanceWeapon);
            if (!_npcOwner.IsInterruptedOrSelfInterrupted() &&
                distanceWeapon != null &&
                BotRangedCombat.AllowsAutomaticNpcRangedSwitch(isGameBot, botClass, botCanUseRanged) &&
                !_npcOwner.IsWithinRadius(_target, meleeAttackRange) &&
                !_wasMeleeWeaponSwitchForced)
            {
                bool timerActive = _checkLosTimer != null && _checkLosTimer.IsAlive;
                bool targetChanged = _losCheckTarget != _target;

                if (timerActive && targetChanged)
                {
                    _hasLos = false;
                    _checkLosTimer.ChangeTarget(_target);
                }

                if (!timerActive || targetChanged || _hasLos)
                {
                    SwitchToRangedAndTick();
                    return false;
                }
            }

            _combatStyle = _npcOwner is GameBot meleeBot
                ? BotMeleeStylePolicy.Select(meleeBot, LastAttackData)
                : StyleComponent.GetStyleToUse();

            if (_npcOwner is GameBot styleBot && _combatStyle != null)
            {
                DbInventoryItem styleWeapon = (eObjectType)_combatStyle.WeaponTypeRequirement == eObjectType.Shield
                    ? _leftWeapon : _weapon;
                if (!StyleProcessor.CheckEnduranceCost(styleBot, styleWeapon, _combatStyle))
                    _combatStyle = null;
                // A shield is only the required item for validating a shield
                // style.  It is not the damaging weapon for the swing.  Keep
                // _weapon on the bot's active main-hand weapon so shield styles
                // do not feed a zero-DPS shield into WeaponAction and report
                // an apparent 0-damage attack.  This applies to both temporary
                // companions and autonomous GameBots.
            }

            if (!base.PrepareMeleeAttack())
                return false;

            // The target isn't in melee range yet. Check if another target is in range to attack on the way to the main target.
            if (!_npcOwner.IsWithinRadius(_target, meleeAttackRange) &&
                _npcOwner.Brain is not IControlledBrain &&
                _npcOwner.Brain is StandardMobBrain npcBrain)
            {
                GameLiving lastHighestThreatInAttackRange = npcBrain.LastHighestThreatInAttackRange;

                if (lastHighestThreatInAttackRange != null)
                    _target = lastHighestThreatInAttackRange;

                if (_target == null || !_npcOwner.IsWithinRadius(_target, meleeAttackRange))
                {
                    _interval = TICK_INTERVAL_FOR_NON_ATTACK;
                    return false;
                }
            }

            // 1.2 epic rule (Icelord Kvasir: cold heals him a fifth): a bot whose melee weapon deals a damage type the target's
            // rule forbids does not swing at it. Companion bots too; an autonomous gamebot is sent to the adds by the rule.
            if (_npcOwner is GameBot coldBot && EpicEncounterTactics.MeleeForbidden(coldBot, _target as GameLiving))
            {
                _interval = TICK_INTERVAL_FOR_NON_ATTACK;
                return false;
            }

            return true;
        }

        protected override bool PrepareRangedAttack()
        {
            if (_npcOwner is GameBot bot)
            {
                // Never feed a visual-only NPC item (zero DPS/delay) into the
                // player damage pipeline, nor let an instrument become a bow.
                if (!BotRangedCombat.CanUse(bot, _weapon) || bot.Endurance < bot.rangeAttackComponent.ShotEnduranceCost)
                {
                    _interval = TICK_INTERVAL_FOR_NON_ATTACK;
                    bot.StopAttack();
                    // A target fought with the distance weapon only (Funus): wait for endurance, never swing at it.
                    if (!EpicEncounterTactics.FightsAtRange(bot, _target as GameLiving))
                        SwitchToMeleeAndTick();
                    return false;
                }
                bot.rangeAttackComponent.UpdateAmmo(_weapon);
            }

            if (_checkLosTimer == null)
                _checkLosTimer = new(_npcOwner, this, _target);
            else if (_losCheckTarget != _target)
            {
                _hasLos = false;
                _checkLosTimer.ChangeTarget(_target);
                _interval = TICK_INTERVAL_FOR_NON_ATTACK;
                return false;
            }

            bool isAiming = _npcOwner.rangeAttackComponent.RangedAttackState is not eRangedAttackState.None;
            // Bots follow the player's rules: sight and range count until the arrow leaves the bow.
            bool followsPlayerRules = _npcOwner is GameBot;
            bool shouldCheckLos = !isAiming || followsPlayerRules || Properties.CHECK_LOS_DURING_NPC_RANGED_ATTACK;

            if (shouldCheckLos && !_hasLos)
            {
                if (isAiming && _losCheckTarget == _target)
                    OnOutOfRangeOrNoLosRangedAttack();

                _interval = TICK_INTERVAL_FOR_NON_ATTACK;
                return false;
            }

            bool shouldCheckDistance = !isAiming || followsPlayerRules || Properties.CHECK_RANGE_AT_NPC_RANGED_ATTACK_END;

            if (shouldCheckDistance && !_npcOwner.IsWithinRadius(_target, _npcOwner.attackComponent.AttackRange))
            {
                OnOutOfRangeOrNoLosRangedAttack();
                return false;
            }

            return base.PrepareRangedAttack();
        }

        protected override bool FinalizeRangedAttack()
        {
            bool lostLos = !_hasLos && _losCheckTarget == _target;

            // If we've lost LoS against our current target, or if we're out of attack range.
            if (lostLos || !_npcOwner.IsWithinRadius(_target, _npcOwner.attackComponent.AttackRange))
            {
                _interval = TICK_INTERVAL_FOR_NON_ATTACK;

                // Keep RangedAttackState as Aim for mobile NPCs so StopAttack applies the melee switch delay and resets state.
                if (IsArcherGuardOrImmobile)
                    _npcOwner.rangeAttackComponent.RangedAttackState = eRangedAttackState.None;

                OnOutOfRangeOrNoLosRangedAttack();
                return false;
            }

            return base.FinalizeRangedAttack();
        }

        public override void OnForcedWeaponSwitch()
        {
            switch (_npcOwner.ActiveWeaponSlot)
            {
                case eActiveWeaponSlot.Standard:
                case eActiveWeaponSlot.TwoHanded:
                {
                    _wasMeleeWeaponSwitchForced = true;
                    break;
                }
                case eActiveWeaponSlot.Distance:
                {
                    _wasMeleeWeaponSwitchForced = false;
                    break;
                }
            }
        }

        protected override void InterruptAim(GameLiving attacker)
        {
            // Lords can only be interrupted by their own target, and in melee range.
            if (_npcOwner is GuardLord &&
                _npcOwner.MaxSpeedBase == 0 &&
                (attacker != _npcOwner.TargetObject || !_npcOwner.IsWithinRadius(attacker, _npcOwner.MeleeAttackRange)))
            {
               return;
            }

            _npcOwner.StopAttack();
            GameObject target = _npcOwner.TargetObject ?? _npcOwner.FollowTarget;

            if (target is not GameLiving livingFollowTarget)
                return;

            if (!_npcOwner.IsAllowedToFollow(livingFollowTarget))
            {
                _npcOwner.StopFollowing();
                return;
            }

            SwitchToMeleeAndTick();
        }

        public override void CleanUp()
        {
            if (_npcOwner.Brain is NecromancerPetBrain necroBrain)
                necroBrain.CheckSpellQueue();

            if (_checkLosTimer != null)
            {
                _checkLosTimer.Stop();
                _checkLosTimer = null;
            }

            _hasLos = false;
            _losCheckTarget = null;
            _wasMeleeWeaponSwitchForced = false;
            base.CleanUp();
        }

        public void HandleLosCheckResponse(GamePlayer player, LosCheckResponse response, ushort targetId)
        {
            _losCheckTarget = _npcOwner.CurrentRegion.GetObject(targetId);

            // The target may have changed. Don't act on an obsolete check.
            if (_losCheckTarget == null || _losCheckTarget != _target)
            {
                _hasLos = false;
                return;
            }

            // Refresh the LoS checker if the current one stops responding, and wait for a reply.
            if (response is LosCheckResponse.Timeout && _checkLosTimer != null && _checkLosTimer.IsAlive)
            {
                _checkLosTimer.RefreshLosCheckerForCurrentTarget();
                return;
            }

            _hasLos = response is LosCheckResponse.True;

            // Only react immediately if we aren't currently waiting for a bow draw completion.
            if (!_hasLos && _npcOwner.rangeAttackComponent.RangedAttackState is eRangedAttackState.None)
                OnOutOfRangeOrNoLosRangedAttack();
        }

        private void SwitchToMeleeAndTick()
        {
            if (!MaySwitchToMelee(_npcOwner.ActiveWeaponSlot, KeepsDistanceWeapon))
                return;

            _npcOwner.StartAttackWithMeleeWeapon(_target);
        }

        /// <summary>A bot that may fight its target only with its distance weapon (an epic rule: Funus, whom a melee swing heals
        /// to full) keeps it.</summary>
        // CheckInterruptTimer stops the attack (CleanUp forgets _target) before InterruptAim asks this, so the bot's own
        // target counts too. Play test duo14: with only _target asked, every interrupted draw on Funus still went to melee.
        private bool KeepsDistanceWeapon => _npcOwner is GameBot bot && KeepsDistanceWeaponFor(bot, _target, _npcOwner.TargetObject);

        /// <summary>The bot keeps its distance weapon when either the attack's target or its own current target may be fought
        /// only at range (pure apart from the rule lookup).</summary>
        public static bool KeepsDistanceWeaponFor(GameBot bot, GameObject attackTarget, GameObject ownTarget) =>
            EpicEncounterTactics.FightsAtRange(bot, attackTarget as GameLiving) ||
            EpicEncounterTactics.FightsAtRange(bot, ownTarget as GameLiving);

        /// <summary>The NPC drops its distance weapon for its melee one (pure): only from the distance weapon, and never when it
        /// may fight its target with the distance weapon only. Play test duo4, 2026-11-07: the scout Funus fought had every
        /// draw interrupted by his hits, switched to her sword on each interrupt (InterruptAim) and healed him to full 128
        /// times in seven minutes; the raid could not take him below 89%.</summary>
        public static bool MaySwitchToMelee(eActiveWeaponSlot slot, bool fightsAtRangeOnly) =>
            slot is eActiveWeaponSlot.Distance && !fightsAtRangeOnly;

        private void SwitchToRangedAndTick()
        {
            if (_npcOwner.ActiveWeaponSlot is eActiveWeaponSlot.Distance)
                return;

            _npcOwner.StartAttackWithRangedWeapon(_target);
        }

        private void ForceLos()
        {
            // Ownerless autonomous GameBots have no client that can answer a
            // LOS request. Keep the accepted target in the same field used by
            // subsequent ranged ticks; leaving it null made every tick look
            // like a target change even after LOS had been accepted.
            _losCheckTarget = _target;
            _hasLos = true;
            _npcOwner.TurnTo(_target);
        }

        private void OnOutOfRangeOrNoLosRangedAttack()
        {
            // If we're a guard or an immobile NPC, let's forget about our target so that we can attack another one and not stare at the wall.
            // Otherwise, switch to melee, but keep the timer alive.

            if (IsArcherGuardOrImmobile)
            {
                if (_losCheckTarget is GameLiving livingLosCheckTarget)
                    (_npcOwner.Brain as StandardMobBrain)?.RemoveFromAggroList(livingLosCheckTarget);

                // We could not return here. This would force the NPC to draw its bow again.
                return;
            }

            if (!AttackComponent.AttackState)
                return;

            // A bot without line of sight draws its melee weapon and closes in. One that may fight its target only with its
            // distance weapon (Funus) keeps it and walks into sight instead.
            if (_npcOwner is GameBot && !_hasLos && MaySwitchToMelee(_npcOwner.ActiveWeaponSlot, KeepsDistanceWeapon))
            {
                SwitchToMeleeAndTick();
                return;
            }

            _npcOwner.StopAttack();
        }

        private class CheckLosTimer : ECSGameTimerWrapperBase
        {
            private readonly GameNPC _npcOwner;
            private readonly NpcAttackAction _attackAction;
            private GameLiving _target;
            private GamePlayer _losChecker;

            public CheckLosTimer(GameObject owner, NpcAttackAction attackAction, GameLiving target) : base(owner)
            {
                _npcOwner = owner as GameNPC;
                _attackAction = attackAction;
                ChangeTarget(target);
            }

            public void ChangeTarget(GameLiving newTarget)
            {
                if (newTarget == null)
                {
                    _target = null;
                    _losChecker = null;
                    Stop();
                    return;
                }

                _target = newTarget;
                RefreshLosCheckerForCurrentTarget();

                // Nobody near can answer: stop the timer and accept the line of sight. Bots and monsters fight without players
                // around, and an archer that waits for a reply would never shoot.
                if (_losChecker == null)
                {
                    _attackAction.ForceLos();
                    Stop();
                    return;
                }

                Start(0);
                Interval = LosCheckInterval;
            }

            public void RefreshLosCheckerForCurrentTarget()
            {
                _losChecker = _npcOwner.Brain.GetLosChecker(_target);
            }

            protected override int OnTick(ECSGameTimer timer)
            {
                if (_npcOwner.ObjectState is not eObjectState.Active)
                    return 0;

                // Run 24: the checker (a player or a pet's player owner) can be gone by the time the timer ticks
                // (NullReferenceException in TimerService); fall back to the forced LoS like "no checker" above.
                if (_losChecker?.Out == null || _target == null)
                {
                    _attackAction.ForceLos();
                    return 0;
                }
                _losChecker.Out.SendLosCheckRequest(_npcOwner, _target, _attackAction);
                return LosCheckInterval;
            }
        }
    }
}
