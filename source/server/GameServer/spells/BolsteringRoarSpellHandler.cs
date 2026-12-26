using System;
using System.Collections.Generic;

namespace DOL.GS.Spells
{
    [SpellHandler(eSpellType.BolsteringRoar)]
    public class BolsteringRoarSpellHandler : RemoveSpellEffectHandler
    {
        public override List<GameLiving> SelectTargets(GameObject castTarget) => TankShoutTargets.GroupAround(Caster, Spell);

        private static readonly eEffect[] _effects =
        [
            eEffect.Mez,
            eEffect.MovementSpeedDebuff,
            eEffect.Snare
        ];

        protected override ReadOnlySpan<eEffect> EffectsToRemove => _effects;

        public BolsteringRoarSpellHandler(GameLiving caster, Spell spell, SpellLine line) : base(caster, spell, line) { }
    }
}
