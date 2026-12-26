using System;
using DOL.GS;
using DOL.GS.ServerProperties;

namespace DOL.AI.Brain
{
    public class TurretFNFBrain : TurretBrain
    {
        protected override bool CheckLosBeforeCastingOffensiveSpells => Properties.CHECK_LOS_BEFORE_AGGRO_FNF;
        protected override bool CanAddToAggroListFromMultipleLosChecks => true;

        public TurretFNFBrain(GameLiving owner) : base(owner) { }

        public override void Think()
        {
            CheckProximityAggro();

            if (!CheckSpells(eCheckSpellType.Offensive))
                CheckSpells(eCheckSpellType.Defensive);
        }

        public override bool CheckProximityAggro()
        {
            // AI shrooms assist one deliberate fight; even a single-target
            // spell would pull an entire camp if every turret scanned/randomly
            // selected fresh mobs. Human-owned manual FnFs keep native behavior.
            if (AnimistSingleTargetPolicy.AppliesTo(Owner))
                return false;

            // FnF turrets need to add all players and NPCs to their aggro list to be able to switch target randomly and effectively.
            _playerAggroLosChecksThisTick = 0;
            _npcAggroLosChecksThisTick = 0;
            CheckPlayerAggro();
            CheckNpcAggro();
            return HasAggro;
        }

        protected override void CheckPlayerAggro()
        {
            // Copy paste of 'base.CheckPlayerAggro()' except we add all players in range.

            foreach (var player in BuildPlayerAggroCandidateLoop())
            {
                if (!CanConsiderProximityTarget(player))
                    continue;

                if (player.IsStealthed || player.Steed != null)
                    continue;

                if (player.effectListComponent.ContainsEffectForEffectType(eEffect.Shade))
                    continue;

                if (Properties.CHECK_LOS_BEFORE_AGGRO_FNF)
                    SendPlayerAggroLosCheck(player, player);
                else
                    AddToAggroList(player);
            }
        }

        protected override void CheckNpcAggro()
        {
            // Copy paste of 'base.CheckNPCAggro()' except we add all NPCs in range.

            foreach (var npc in BuildNpcAggroCandidateLoop())
            {
                if (!CanConsiderProximityTarget(npc))
                    continue;

                if (npc is GameTaxi or GameTrainingDummy)
                    continue;

                if (Properties.CHECK_LOS_BEFORE_AGGRO_FNF)
                {
                    if (npc.Brain is ControlledMobBrain theirControlledNpcBrain && theirControlledNpcBrain.GetPlayerOwner() is GamePlayer theirOwner)
                    {
                        SendNpcAggroLosCheck(theirOwner, npc);
                        continue;
                    }
                    else if (GetPlayerOwner() is GamePlayer ourOwner)
                    {
                        SendNpcAggroLosCheck(ourOwner, npc);
                        continue;
                    }
                }

                AddToAggroList(npc);
            }
        }

        protected bool CanConsiderProximityTarget(GameLiving target)
        {
            if (Body is TurretFnfPet && Owner is GameBot { IsAutonomousWorldBot: true } bot && BotAnimistPolicy.AppliesTo(bot))
                return AggroLevel > 0 && target != null && !bot.IsObjectGreyCon(target) &&
                    GameServer.ServerRules.IsAllowedToAttack(Body, target, true);
            // The private Stormforged field storm is useful against low-level enemies too.
            // Stock FnFs retain their owner-relative grey-con restriction.
            if (Body is TurretFnfPet { NPCTemplate.TemplateId: 60171002 } && Owner is GamePlayer)
                return AggroLevel > 0 && target != null && target.IsAlive &&
                    GameServer.ServerRules.IsAllowedToAttack(Body, target, true);
            return CanAggroTarget(target);
        }

        protected override AggroTable BuildAggroTable()
        {
            return new(new FnfTurretThreatStrategy(this));
        }

        protected override GameLiving CalculateNextAttackTarget()
        {
            return AnimistSingleTargetPolicy.AppliesTo(Owner) ?
                base.CalculateNextAttackTarget() :
                CleanUpAggroListAndGetHighestModifiedThreat();

        }

        public override void UpdatePetWindow() { }
        public override void OnAttackedByEnemy(AttackData ad) { }

        protected class FnfTurretThreatStrategy : ControlledNpcThreatStrategy
        {
            public FnfTurretThreatStrategy(StandardMobBrain owner) : base(owner) { }

            // The aggro list keeps attackers that have since moved beyond this rooted turret's reach; casting at them
            // was refused as "too far" (sandbox 2026-11-09: one Forest's Incarnation 100x at 4502 > 1000).
            public override bool ShouldBeIgnored(GameLiving target)
            {
                if (base.ShouldBeIgnored(target))
                    return true;

                Spell spell = (_owner.Body as TurretPet)?.TurretSpell;

                if (spell == null)
                    return false;

                int reach = spell.IsPBAoE ? spell.Radius : spell.CalculateEffectiveRange(_owner.Body);
                return !_owner.Body.IsWithinRadius(target, reach);
            }

            public override GameLiving SelectTarget(ReadOnlySpan<AggroTable.TargetCandidate> candidates)
            {
                if (candidates.Length == 0 ||
                    _owner.Body is not TurretPet turretPet ||
                    turretPet.Brain is not StandardMobBrain brain)
                {
                    return null;
                }

                Spell turretSpell = turretPet.TurretSpell;
                int randomIndex = Util.Random(candidates.Length - 1);
                GameLiving selectedFallback = candidates[randomIndex].Living;
                GameLiving selectedPrimary = null;

                // Prioritize targets that don't already have our effect and aren't immune to it.
                // If there's none, allow them to be attacked again but only if our spell does damage.
                if (turretSpell != null)
                {
                    for (int i = 0; i < candidates.Length; i++)
                    {
                        int index = (randomIndex + i) % candidates.Length;
                        GameLiving living = candidates[index].Living;

                        if (!brain.LivingHasEffect(living, turretSpell) &&
                            !living.effectListComponent.ContainsEffectForEffectType(eEffect.SnareImmunity))
                        {
                            selectedPrimary = living;
                            break;
                        }
                    }
                }

                if (selectedPrimary != null)
                    return selectedPrimary;

                if (turretSpell != null && turretSpell.Damage > 0)
                    return selectedFallback;

                return null;
            }
        }
    }
}
