namespace DOL.GS
{
    public class ProcECSGameEffect : ECSGameSpellEffect
    {
        private readonly Spell _procSpell;

        public ProcECSGameEffect(in ECSGameEffectInitParams initParams, Spell procSpell) : base(initParams)
        {
            // Null when the world lacks the proc spell. Core throws, which would remove the caster from the world.
            _procSpell = procSpell;
        }

        public override bool IsBetterThan(ECSGameEffect effect)
        {
            // Same as the base implementation, but we compare the proc spell values instead.

            if (effect is not ProcECSGameEffect procEffect)
                return false;

            if (_procSpell == null || procEffect._procSpell == null)
                return _procSpell != null || procEffect._procSpell == null;

            double thisSpellValue = _procSpell.Value;
            double otherSpellValue = procEffect._procSpell.Value;

            if (thisSpellValue > 0 && otherSpellValue > 0)
                return thisSpellValue * Effectiveness >= otherSpellValue * effect.Effectiveness;

            double thisSpellDamage = _procSpell.Damage;
            double otherSpellDamage = procEffect._procSpell.Damage;

            return thisSpellDamage * Effectiveness >= otherSpellDamage * effect.Effectiveness;
        }

        public override void OnStartEffect()
        {
            // "A crystal shield covers you."
            // "A crystal shield covers {0}'s skin."
            OnEffectStartsMsg(true, false, true);
        }

        public override void OnStopEffect()
        {
            // "Your crystal shield fades."
            // "{0}'s crystal shield fades."
            OnEffectExpiresMsg(true, false, true);
        }
    }
}
