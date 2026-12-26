using System.Collections.Generic;
using DOL.GS;

namespace DOL.AI.Brain
{
    public class TurretBrain : ControlledMobBrain
    {
        public TurretBrain(GameLiving owner) : base(owner) { }

        public override int AggroRange
        {
            get
            {
                TurretPet body = Body as TurretPet;
                Spell spell = body.TurretSpell;
                return spell.IsPBAoE ? spell.Radius : spell.CalculateEffectiveRange(body);
            }
        }

        public override bool CheckSpells(eCheckSpellType type)
        {
            if (Body == null || AggressionState is eAggressionState.Passive)
                return false;

            Spell spell = (Body as TurretPet).TurretSpell;

            if (AnimistSingleTargetPolicy.AppliesTo(Owner))
            {
                if (!AnimistSingleTargetPolicy.IsSingleTargetPayload(spell)) return false;
                if (Body.IsCasting) return true;
            }

            if (spell == null || Body.GetSkillDisabledDuration(spell) != 0)
                return false;

            switch (type)
            {
                case eCheckSpellType.Defensive:
                {
                    if (spell.IsHarmful)
                        return false;

                    GameLiving target = FindTargetForDefensiveSpell(spell);
                    return TrustCast(spell, eCheckSpellType.Defensive, target, false);
                }
                case eCheckSpellType.Offensive:
                {
                    if (!spell.IsHarmful)
                        return false;

                    GameLiving target = CalculateNextAttackTarget();
                    return TrustCast(spell, eCheckSpellType.Offensive, target, true);
                }
            }

            return false;
        }

        protected override GameLiving CalculateNextAttackTarget()
        {
            bool singleTarget = AnimistSingleTargetPolicy.AppliesTo(Owner);
            GameLiving target = singleTarget ? AnimistSingleTargetPolicy.AssistTarget(Owner) : base.CalculateNextAttackTarget();
            Spell spell = (Body as TurretPet)?.TurretSpell;
            if (target == null || spell == null || spell.IsPBAoE)
                return target;

            // A rooted turret cannot close the distance. The owner's target or the attack order can be beyond its
            // reach, and casting at it anyway was refused as "too far" (overnight runs 2026-11-08 and 11-09: 82-95% of
            // gamebot turret casts; autonomous gamebots use BotAnimistPolicy, so the single-target check alone missed them).
            int range = spell.CalculateEffectiveRange(Body);
            if (Body.IsWithinRadius(target, range))
                return target;
            return singleTarget ? null : NearestAggroTargetInRange(range);
        }

        /// <summary>The closest living attacker on the aggro list that this turret can reach, or null.</summary>
        protected GameLiving NearestAggroTargetInRange(int range)
        {
            GameLiving best = null;
            int bestDistance = int.MaxValue;
            foreach (GameLiving living in GetUnorderedAggroList())
            {
                if (living == null || !living.IsAlive || living.ObjectState != GameObject.eObjectState.Active ||
                    living.CurrentRegion != Body.CurrentRegion || !GameServer.ServerRules.IsAllowedToAttack(Body, living, true))
                    continue;
                int distance = Body.GetDistanceTo(living);
                if (distance <= range && distance < bestDistance)
                {
                    best = living;
                    bestDistance = distance;
                }
            }
            return best;
        }

        protected override GameLiving FindTargetForDefensiveSpell(Spell spell)
        {
            List<GameLiving> targets = GameLoop.GetListForTick<GameLiving>();
            ushort spellRange = (ushort) spell.CalculateEffectiveRange(Body);

            foreach (GamePlayer player in Body.GetPlayersInRadius(spellRange))
            {
                if (!CanSpellStillBeCastOnTarget(spell, player))
                    continue;

                if (player == GetPlayerOwner())
                    return player;

                targets.Add(player);
            }

            foreach (GameNPC npc in Body.GetNPCsInRadius(spellRange))
            {
                if (!CanSpellStillBeCastOnTarget(spell, npc))
                    continue;

                if (npc == Body || npc == GetLivingOwner())
                    return npc;

                targets.Add(npc);
            }

            return targets.Count != 0 ? targets[Util.Random(targets.Count - 1)] : null;
        }

        protected virtual bool TrustCast(Spell spell, eCheckSpellType type, GameLiving target, bool checkLos)
        {
            if (AnimistSingleTargetPolicy.AppliesTo(Owner) &&
                (!AnimistSingleTargetPolicy.IsSingleTargetPayload(spell) ||
                 spell.IsHarmful && target != AnimistSingleTargetPolicy.AssistTarget(Owner)))
                return false;

            // A non-player caster still under an interrupt is refused without a message; wait it out instead.
            if (!spell.IsInstantCast && !spell.Uninterruptible && Body.GetInterruptRemainingDuration() > 0)
                return false;

            if (spell.IsPBAoE)
                return Body.CastSpell(spell, m_mobSpellLine);

            if (target == null)
            {
                Body.TargetObject = null;
                return false;
            }

            Body.TargetObject = target;
            return Body.CastSpell(spell, m_mobSpellLine, checkLos);
        }

        #region AI

        public override void FollowOwner() { }

        public override void Follow(GameObject target) { }

        public override void Goto(GameObject target) { }

        public override void ComeHere() { }

        public override void Stay() { }

        #endregion
    }
}
