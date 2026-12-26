using System;
using System.Numerics;
using DOL.AI.Brain;
using DOL.GS.PacketHandler;
using DOL.GS.ServerProperties;
using DOL.Language;

namespace DOL.GS.Spells
{
    public abstract class SummonAnimistPet : SummonSpellHandler
    {
        private int _summonX;
        private int _summonY;
        private int _summonZ;

        protected SummonAnimistPet(GameLiving caster, Spell spell, SpellLine line) : base(caster, spell, line) { }

        /// <summary>
        /// Turrets are planted on the caster's ground target. The movable pets added in patch 1.111 are not:
        /// they appear beside the caster like any other class's pet.
        /// </summary>
        protected virtual bool UsesGroundTarget => true;

        public override bool CheckBeginCast(GameLiving selectedTarget)
        {
            return ValidateCast() && base.CheckBeginCast(selectedTarget);
        }

        public override void FinishSpellCast(GameLiving target)
        {
            if (ValidateCast())
                base.FinishSpellCast(target);
        }

        public override void ApplyEffectOnTarget(GameLiving target)
        {
            base.ApplyEffectOnTarget(target);

            if (m_pet is TurretPet turretPet && m_pet.Spells != null && m_pet.Spells.Count > 0)
                turretPet.TurretSpell = m_pet.Spells[0];
        }

        protected override GameSummonedPet GetGamePet(INpcTemplate template)
        {
            return new TurretPet(template);
        }

        protected override IControlledBrain GetPetBrain(GameLiving owner)
        {
            return new TurretBrain(owner);
        }

        protected override void GetPetLocation(out int x, out int y, out int z, out ushort heading, out Region region)
        {
            if (!UsesGroundTarget)
            {
                base.GetPetLocation(out x, out y, out z, out heading, out region);
                return;
            }

            x = _summonX;
            y = _summonY;
            z = _summonZ;
            heading = Caster.Heading;
            region = Caster.CurrentRegion;
        }

        private bool ValidateCast()
        {
            if (!UsesGroundTarget)
                return true;

            if (!Caster.GroundTarget.IsValid)
            {
                if (Caster is GamePlayer playerCaster)
                    MessageToCaster(LanguageMgr.GetTranslation(playerCaster.Client, "SummonAnimistPet.CheckBeginCast.GroundTargetNull"), eChatType.CT_SpellResisted);

                return false;
            }

            if (!Caster.GroundTargetInView)
            {
                if (Caster is GamePlayer playerCaster)
                    MessageToCaster(LanguageMgr.GetTranslation(playerCaster.Client, "SummonAnimistPet.CheckBeginCast.GroundTargetNotInView"), eChatType.CT_SpellResisted);

                return false;
            }

            if (!Caster.IsWithinRadius(Caster.GroundTarget, Spell.CalculateEffectiveRange(Caster)))
            {
                if (Caster is GamePlayer playerCaster)
                    MessageToCaster(LanguageMgr.GetTranslation(playerCaster.Client, "SummonAnimistPet.CheckBeginCast.GroundTargetNotInSpellRange"), eChatType.CT_SpellResisted);

                return false;
            }

            if (!TryResolveSummonLocation(out _summonX, out _summonY, out _summonZ))
            {
                // Live shows "You can't see your target location from here!", which is misleading.
                MessageToCaster("There is no valid location near your ground target.", eChatType.CT_SpellResisted);
                return false;
            }

            return true;
        }

        private bool TryResolveSummonLocation(out int x, out int y, out int z)
        {
            x = Caster.GroundTarget.X;
            y = Caster.GroundTarget.Y;
            z = Caster.GroundTarget.Z;

            Zone zone = Caster.CurrentRegion.GetZone(x, y);

            if (zone == null)
                return false;

            if (!zone.IsPathfindingEnabled || zone.IsUnderwater(x, y, z))
                return true;

            float snapMaxDistance = Properties.ANIMIST_PET_SPAWN_SNAP_MAX_DISTANCE;

            if (snapMaxDistance <= 0)
                return true;

            Vector3 position = new(x, y, z);

            if (!PathfindingProvider.Instance.TrySnapToMesh(zone, ref position, snapMaxDistance))
                return false;

            x = (int) Math.Round(position.X);
            y = (int) Math.Round(position.Y);
            z = (int) Math.Round(position.Z);
            return true;
        }

        public override void CastSubSpells(GameLiving target) { }
    }
}
