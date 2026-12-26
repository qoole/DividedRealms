namespace DOL.GS.PropertyCalc
{
    [PropertyCalculator(eProperty.BlockChance)]
    public class BlockChanceCalculator : PropertyCalculator
    {
        public override int CalcValue(GameLiving living, eProperty property)
        {
            // The returned value is multiplied by 10 to allow for 1 decimal place of precision.
            // Caller should divide by 10 to get the actual percentage.

            int chance = 0;

            // Players and GameBots share the player formula: Shields spec,
            // dexterity and items (+Shield skill). TryBlock checks the Shield
            // ability, the shield itself and its quality and condition.
            if (PlayerDefenseFormula.UsesPlayerDefense(living))
            {
                chance += PlayerDefenseFormula.Block(living.GetModified(eProperty.Dexterity),
                    living.GetModifiedSpecLevel(Specs.Shields));
                chance += living.AbilityBonus[property] * 10;
            }
            else if (living is GameNPC npc)
                chance += npc.BlockChance * 10;

            return chance;
        }
    }
}
