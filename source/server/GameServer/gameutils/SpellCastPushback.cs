using System;
using DOL.GS.ServerProperties;

namespace DOL.GS
{
    /// <summary>
    /// What a hit does to the cast of a player or a gamebot (companion or autonomous). With spell_damage_pushback on, damage
    /// delays the cast and explicit interrupts keep their normal path. With it off, a hit interrupts as in the original game:
    /// the level decides the chance, and a cast past its halfway point still finishes.
    /// </summary>
    public static class SpellCastPushback
    {
        public static bool AppliesTo(GameLiving caster) =>
            Properties.SPELL_DAMAGE_PUSHBACK && FollowsPlayerRules(caster);

        public static bool FollowsPlayerRules(GameLiving caster) => caster is GamePlayer or GameBot;

        /// <summary>
        /// Since patch 1.34, a missed or bladeturned arrow, a missed bolt and a resisted spell don't interrupt a player.
        /// A melee attack does, whether it hits or not.
        /// </summary>
        public static bool IsHarmlessMiss(GameLiving target, AttackData attack) =>
            FollowsPlayerRules(target) && attack.AttackResult is eAttackResult.Missed &&
            attack.AttackType is AttackData.eAttackType.Ranged or AttackData.eAttackType.Spell;

        /// <summary>
        /// Monsters and pets stay interrupted longer. With interrupts on, no bot does: it plays by the player's rules.
        /// </summary>
        public static bool HasLongInterrupt(GameNPC npc) =>
            npc is not (NecromancerPet or GameBot { Owner: not null }) && (Properties.SPELL_DAMAGE_PUSHBACK || npc is not GameBot);

        public static int DelayForHit(int alreadyApplied) =>
            Math.Min(Math.Max(0, Properties.SPELL_DAMAGE_PUSHBACK_PER_HIT),
                Math.Max(0, Properties.SPELL_DAMAGE_PUSHBACK_CAP - alreadyApplied));

        public static bool RequiresMeleeFallback(GameLiving caster, bool interrupted, bool recentlyHit) =>
            interrupted || !AppliesTo(caster) && recentlyHit;
    }
}
