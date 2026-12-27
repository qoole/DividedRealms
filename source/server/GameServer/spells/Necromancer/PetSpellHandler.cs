using System.Collections.Generic;
using DOL.AI.Brain;
using DOL.GS.PacketHandler;
using DOL.Language;

namespace DOL.GS.Spells
{
    /// <summary>
    /// Handler for spells that are issued by the player, but cast
    /// by his pet.
    /// </summary>
    [SpellHandler(eSpellType.PetSpell)]
    class PetSpellHandler : SpellHandler
    {
        public override string ShortDescription => "Servant spell:";

        public PetSpellHandler(GameLiving caster, Spell spell, SpellLine spellLine) : base(caster, spell, spellLine) { }

        /// <summary>
        /// Check if we have a pet to start with.
        /// </summary>
        /// <param name="selectedTarget"></param>
        /// <returns></returns>
        public override bool CheckBeginCast(GameLiving selectedTarget)
        {
            if (!base.CheckBeginCast(selectedTarget))
                return false;

            if (Caster.ControlledBrain == null)
            {
                if (Caster is GamePlayer playerCaster)
                    MessageToCaster(LanguageMgr.GetTranslation(playerCaster.Client, "PetSpellHandler.CheckBeginCast.NoControlledBrainForCast"), eChatType.CT_SpellResisted);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Called when spell has finished casting.
        /// </summary>
        /// <param name="target"></param>
        public override void FinishSpellCast(GameLiving target)
        {
            // IGamePlayer is the bot adapter, not an interface on GamePlayer.
            // Human shade commands must reach the same servant queue as bots.
            if (Caster is not (GamePlayer or IGamePlayer) || Caster.ControlledBrain == null)
                return;

            NecromancerPetBrain petBrain = Spell.SubSpellID > 0 ? Caster.ControlledBrain as NecromancerPetBrain : null;
            Spell servantSpell = petBrain == null ? null : SkillBase.GetSpellByID(Spell.SubSpellID);

            // Nothing is paid without a spell to order, and no reuse timer starts.
            if (petBrain != null && servantSpell is not { SubSpellID: 0 })
                return;

            List<Spell> disabledSpells = [];

            if (Spell.RecastDelay > 0 && m_startReuseTimer)
            {
                foreach (Spell spell in SkillBase.GetSpellList(SpellLine.KeyName))
                {
                    if (spell.SpellType == Spell.SpellType && spell.RecastDelay == Spell.RecastDelay && spell.Group == Spell.Group)
                    {
                        Caster.DisableSkill(spell, spell.RecastDelay);
                        disabledSpells.Add(spell);
                    }
                }
            }

            if (petBrain == null)
                return;

            // Last, because the servant may give the order back at once, with the power and the reuse timer.
            int powerCost = PowerCost(Caster);
            int powerPaid = powerCost > 0 ? -Caster.ChangeMana(Caster, eManaChangeType.Spell, -powerCost) : 0;
            servantSpell.Level = Spell.Level;
            petBrain.OnOwnerFinishPetSpellCast(servantSpell, SpellLine, target, powerPaid, disabledSpells);
        }
    }
}
