namespace DOL.GS.PropertyCalc
{
    [PropertyCalculator(eProperty.ParryChance)]
    public class ParryChanceCalculator : PropertyCalculator
    {
        public override int CalcValue(GameLiving living, eProperty property)
        {
            // The returned value is multiplied by 10 to allow for 1 decimal place of precision.
            // Caller should divide by 10 to get the actual percentage.

            int chance = 0;

            // Players and GameBots (gamebots and companions) share the player
            // formula: Parry spec, dexterity, items (+Parry skill) and buffs.
            if (PlayerDefenseFormula.UsesPlayerDefense(living))
            {
                bool hasParry = living is GamePlayer player ? player.HasSpecialization(Specs.Parry)
                    : ((GameBot)living).HasSpecialization(Specs.Parry);
                chance += PlayerDefenseFormula.Parry(living.GetModified(eProperty.Dexterity), hasParry,
                    living.GetModifiedSpecLevel(Specs.Parry));

                chance += living.BaseBuffBonusCategory[property] * 10;
                chance += living.SpecBuffBonusCategory[property] * 10;
                chance -= living.DebuffCategory[property] * 10;
                chance += living.OtherBonus[property] * 10;
                chance += living.AbilityBonus[property] * 10;
            }
            else if (living is GameNPC npc)
                chance += npc.ParryChance * 10;

            return chance;
        }
    }
}
