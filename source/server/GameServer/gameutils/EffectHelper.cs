using System;
using System.Collections.Generic;
using System.Reflection;
using DOL.Database;
using DOL.GS.ServerProperties;
using DOL.GS.Spells;
using DOL.Logging;

namespace DOL.GS
{
    public static class EffectHelper
    {
        private static readonly Logger log = LoggerManager.Create(MethodBase.GetCurrentMethod().DeclaringType);

        public const int MAX_PROPERTIES_PER_EFFECT = 6; // Must be at least equal to the maximum number of properties that can be applied by a single effect.

        public static bool IsWithinConcentrationBuffRadius(GameLiving effectOwner, GameLiving effectSource, eSpellType spellType)
        {
            int radius = spellType is eSpellType.EnduranceRegenBuff ?
                Properties.ENDURANCE_CONCENTRATION_BUFF_RANGE :
                Properties.CONCENTRATION_BUFF_RANGE;

            return radius == 0 || effectOwner.IsWithinRadius(effectSource, radius);
        }

        public static void SendSpellAnimation(ECSGameSpellEffect e, bool noSound = false)
        {
            if (e == null || e.SpellHandler.Spell.ClientEffect == 0)
                return;

            ISpellHandler spellHandler = e.SpellHandler;
            Spell spell = spellHandler.Spell;
            GameLiving target;

            // Focus damage shield. Need to figure out why this is needed.
            if (spell.IsPulsing && spell.SpellType == eSpellType.DamageShield)
                target = spellHandler.Target;
            else
                target = e.Owner;

            foreach (GamePlayer player in e.Owner.GetPlayersInRadius(WorldMgr.VISIBILITY_DISTANCE))
                player.Out.SendSpellEffectAnimation(spellHandler.Caster, target, spell.ClientEffect, 0, noSound, 1);
        }

        public static eEffect GetEffectFromSpell(Spell spell)
        {
            switch (spell.SpellType)
            {
                case eSpellType.WarlockPrimer: return eEffect.WarlockPrimer;
                case eSpellType.MaulerStance: return eEffect.MaulerStance;
                case eSpellType.VampiirFlight: return eEffect.MovementSpeedBuff;
                case eSpellType.VampiirDetermination: return eEffect.VampiirDetermination;
                case eSpellType.VampiirFeint: return eEffect.VampiirFeint;
                case eSpellType.HereticHellflower: return eEffect.HereticHellflower;
                case eSpellType.HereticCocoon: return eEffect.AblativeArmor;
                case eSpellType.DeathKnightForm: return eEffect.DeathKnightForm;
                case eSpellType.DeathKnightMagicWard: return eEffect.AblativeArmor;
                case eSpellType.DeathKnightIgnore: return eEffect.DeathKnightIgnore;
                case eSpellType.DeathKnightPowerShield: return eEffect.DeathKnightPowerShield;
                case eSpellType.DeathKnightEmpowerment: return eEffect.DeathKnightEmpowerment;
                case eSpellType.DeathKnightRegenerate: return eEffect.HealOverTime;
                case eSpellType.HealAllOverTime: return eEffect.HealOverTime;
                case eSpellType.DeathKnightSnare: return eEffect.MovementSpeedDebuff;
                case eSpellType.DeathKnightServant: return eEffect.Pet;
                case eSpellType.DeathKnightPowerLock: return eEffect.DeathKnightPowerLock;
                case eSpellType.MaulerControl: return eEffect.MaulerControl;
                case eSpellType.MaulerUtility: return eEffect.MaulerUtility;
                case eSpellType.MaulerStat: return eEffect.MaulerStat;
                case eSpellType.WarlockChamber: return eEffect.WarlockChamber;
                case eSpellType.WarlockChainDot: return eEffect.DamageOverTime;
                case eSpellType.StormforgedAura: return eEffect.StormforgedAura;
                case eSpellType.StormforgedChant: return eEffect.StormforgedChant;
                case eSpellType.StormforgedWard: return eEffect.StormforgedWard;
                case eSpellType.StormforgedAvatar: return eEffect.StormforgedAvatar;
                case eSpellType.StormforgedSecondThunder: return eEffect.StormforgedSecondThunder;
                case eSpellType.StormforgedStormguard: return eEffect.StormforgedStormguard;
                case eSpellType.StormforgedRide: return eEffect.StormforgedRide;
                case eSpellType.StormforgedEye: return eEffect.StormforgedEye;
                case eSpellType.ArcingPower: return eEffect.ArcingPower;
                case eSpellType.StormSovereignAbility:
                case eSpellType.MasterLevelAbility: return eEffect.MasterLevel;
                case eSpellType.DazzlingArray: return eEffect.MasterLevel;
                case eSpellType.EnervatingGas: return eEffect.MasterLevel;
                case eSpellType.InebriatingFumes: return eEffect.MasterLevel;
                case eSpellType.MentalSiphon: return eEffect.MasterLevel;
                case eSpellType.ChokingVapors: return eEffect.MasterLevel;
                case eSpellType.SenseDullingCloud: return eEffect.MasterLevel;
                case eSpellType.EnergyTempest: return eEffect.MasterLevel;

                #region Positive Effects

                case eSpellType.Bladeturn:
                    return eEffect.Bladeturn;
                case eSpellType.DamageAdd:
                    return eEffect.DamageAdd;
                //case eSpellType.DamageReturn:
                //    return eEffect.DamageReturn;
                case eSpellType.DamageShield: // FocusShield: Could be the wrong SpellType here.
                    return eEffect.FocusShield;
                case eSpellType.AblativeArmor:
                case eSpellType.MagicAblativeArmor:
                case eSpellType.BothAblativeArmor:
                case eSpellType.GroupAblativeHalfOnCaster:
                    return eEffect.AblativeArmor;
                case eSpellType.MeleeDamageBuff:
                case eSpellType.SavageDPSBuff:
                    return eEffect.MeleeDamageBuff;
                case eSpellType.ParryBuff:
                case eSpellType.SavageParryBuff:
                    return eEffect.ParryBuff;
                case eSpellType.CombatSpeedBuff:
                case eSpellType.SavageCombatSpeedBuff:
                    return eEffect.MeleeHasteBuff;
                //case eSpellType.Celerity: // Possibly the same as CombatSpeedBuff?
                //    return eEffect.Celerity;
                case eSpellType.SpeedOfTheRealm:
                case eSpellType.SpeedEnhancement:
                    return eEffect.MovementSpeedBuff;
                case eSpellType.HealOverTime:
                    return eEffect.HealOverTime;
                case eSpellType.CombatHeal:
                    return eEffect.CombatHeal;

                // Stats.
                case eSpellType.StrengthBuff:
                    return eEffect.StrengthBuff;
                case eSpellType.DexterityBuff:
                    return eEffect.DexterityBuff;
                case eSpellType.ConstitutionBuff:
                    return eEffect.ConstitutionBuff;
                case eSpellType.StrengthConstitutionBuff:
                    return eEffect.StrConBuff;
                case eSpellType.DexterityQuicknessBuff:
                    return eEffect.DexQuiBuff;
                case eSpellType.AcuityBuff:
                    return eEffect.AcuityBuff;
                case eSpellType.ArmorAbsorptionBuff:
                    return eEffect.PhysicalAbsorptionBuff; // Every ABS buff are applied as secondary ABS buff and don't modify armor ABS.
                case eSpellType.BaseArmorFactorBuff:
                    return eEffect.BaseAFBuff;
                case eSpellType.SpecArmorFactorBuff:
                    return eEffect.SpecAFBuff;
                case eSpellType.SavageEvadeBuff:
                    return eEffect.EvadeBuff;
                case eSpellType.SavageStyleEvadeBuff:
                    return eEffect.SavageStyleEvadeBuff;
                case eSpellType.SavageStyleParryBuff:
                    return eEffect.SavageStyleParryBuff;
                case eSpellType.PaladinArmorFactorBuff:
                    return eEffect.PaladinAf;

                // Resists.
                case eSpellType.CrushResistBuff:
                case eSpellType.SavageCrushResistanceBuff:
                    return eEffect.CrushResistBuff;
                case eSpellType.SlashResistBuff:
                case eSpellType.SavageSlashResistanceBuff:
                    return eEffect.SlashResistBuff;
                case eSpellType.ThrustResistBuff:
                case eSpellType.SavageThrustResistanceBuff:
                    return eEffect.ThrustResistBuff;
                case eSpellType.BodyResistBuff:
                    return eEffect.BodyResistBuff;
                case eSpellType.SpiritResistBuff:
                    return eEffect.SpiritResistBuff;
                case eSpellType.EnergyResistBuff:
                    return eEffect.EnergyResistBuff;
                case eSpellType.HeatResistBuff:
                    return eEffect.HeatResistBuff;
                case eSpellType.ColdResistBuff:
                    return eEffect.ColdResistBuff;
                case eSpellType.MatterResistBuff:
                    return eEffect.MatterResistBuff;
                case eSpellType.BodySpiritEnergyBuff:
                    return eEffect.BodySpiritEnergyBuff;
                case eSpellType.HeatColdMatterBuff:
                    return eEffect.HeatColdMatterBuff;
                case eSpellType.AllMagicResistBuff:
                case eSpellType.AllMagicResistsBuff:
                case eSpellType.AllSecondaryMagicResistsBuff:
                    return eEffect.AllMagicResistsBuff;
                case eSpellType.AllMeleeResistsBuff:
                case eSpellType.SavageMeleeResistanceBuff:
                    return eEffect.AllMeleeResistsBuff;
                case eSpellType.Fury:
                    return eEffect.TankFury;
                case eSpellType.Rampage:
                    return eEffect.TankRampage;
                case eSpellType.MetalGuard:
                    return eEffect.PhysicalAbsorptionBuff;
                case eSpellType.SiegeProtection:
                    return eEffect.SiegeProtection;
                case eSpellType.CostFreeChance:
                    return eEffect.CostFreeChance;
                case eSpellType.CrowdControlGuard:
                    return eEffect.CrowdControlGuard;
                case eSpellType.DamageReflection:
                    return eEffect.DamageReflection;
                case eSpellType.ArcheryDamageBuff:
                    return eEffect.ArcheryDamageBuff;
                case eSpellType.UninterruptibleAura:
                    return eEffect.UninterruptibleAura;
                case eSpellType.HelpingHand:
                    return eEffect.HelpingHand;
                case eSpellType.TrackStealth:
                    return eEffect.TrackStealth;
                case eSpellType.MeleeDamageTypeAura:
                    return eEffect.MeleeDamageTypeAura;
                case eSpellType.BolaShot:
                case eSpellType.TotemSnare:
                case eSpellType.PoisonSnare:
                    return eEffect.MovementSpeedDebuff;
                case eSpellType.WeaponSkillDebuff:
                    return eEffect.WeaponSkillDebuff;
                case eSpellType.HealthArmorChant:
                    return eEffect.HealthArmorChant;
                case eSpellType.SpellDamageDebuff:
                    return eEffect.SpellDamageDebuff;
                case eSpellType.PowerCostDebuff:
                    return eEffect.PowerCostDebuff;
                case eSpellType.SpellRangeBuff:
                    return eEffect.SpellRangeBuff;
                case eSpellType.DamageReduction:
                    return eEffect.DamageReduction;
                case eSpellType.StealthDetectionAura:
                    return eEffect.StealthDetectionAura;
                case eSpellType.StaffSkillBuff:
                    return eEffect.StaffSkillBuff;
                case eSpellType.HealingReceivedBuff:
                    return eEffect.HealingReceivedBuff;
                case eSpellType.HealingDoneBuff:
                    return eEffect.HealingDoneBuff;
                case eSpellType.SpellCritAura:
                    return eEffect.SpellCritAura;
                case eSpellType.IceGrip:
                    return eEffect.IceGrip;
                case eSpellType.FlameCocoon:
                    return eEffect.FlameCocoon;
                case eSpellType.BattleControl:
                    return eEffect.BattleControl;
                case eSpellType.AllyStealth:
                    return eEffect.AllyStealth;
                case eSpellType.Speedwarp:
                    return eEffect.Speedwarp;
                case eSpellType.StyleZeal:
                    return eEffect.StyleZeal;
                case eSpellType.MeleeTruth:
                    return eEffect.MeleeTruth;
                // DR-216 loyalty cloaks; ArtifactSpellDamage had no effect type, so its bonus never applied.
                case eSpellType.ArtifactSpellDamage:
                    return eEffect.SpellDamageBuff;
                case eSpellType.MeleeCritBuff:
                    return eEffect.MeleeCritBuff;
                case eSpellType.ParryBlockBuff:
                    return eEffect.ParryBlockBuff;
                case eSpellType.LoyalArcaneLeadership:
                    return eEffect.ArcaneLeadership;
                case eSpellType.IgnoreBladeturn:
                    return eEffect.IgnoreBladeturn;
                case eSpellType.GroupDDRadius:
                    return eEffect.GroupDDRadius;
                case eSpellType.ControlShrug:
                    return eEffect.ControlShrug;
                case eSpellType.DiseaseWard:
                    return eEffect.DiseaseWard;
                case eSpellType.SimulacrumSacrifice:
                    return eEffect.SimulacrumSacrifice;
                case eSpellType.InCombatSpeed:
                    return eEffect.MovementSpeedBuff;
                case eSpellType.Siegebreaker:
                    return eEffect.Siegebreaker;
                case eSpellType.BlightSurge:
                    return eEffect.BlightSurge;

                // Regens.
                case eSpellType.HealthRegenBuff:
                    return eEffect.HealthRegenBuff;
                case eSpellType.EnduranceRegenBuff:
                    return eEffect.EnduranceRegenBuff;
                case eSpellType.PowerRegenBuff:
                    return eEffect.PowerRegenBuff;

                // Misc.
                case eSpellType.OffensiveProc:
                case eSpellType.PoisonCoating:
                    return eEffect.OffensiveProc;
                case eSpellType.DefensiveProc:
                    return eEffect.DefensiveProc;
                case eSpellType.HereticPiercingMagic:
                    return eEffect.HereticPiercingMagic;

                #endregion

                #region Negative Effects

                case eSpellType.StyleBleeding:
                    return eEffect.Bleed;
                case eSpellType.DamageOverTime:
                    return eEffect.DamageOverTime;
                case eSpellType.Charm:
                    return eEffect.Charm;
                case eSpellType.DamageSpeedDecrease:
                case eSpellType.DamageSpeedDecreaseNoVariance:
                case eSpellType.StyleSpeedDecrease:
                case eSpellType.SpeedDecrease:
                case eSpellType.UnbreakableSpeedDecrease:
                case eSpellType.PreventFlight:
                    return eEffect.MovementSpeedDebuff;
                case eSpellType.MeleeDamageDebuff:
                    return eEffect.MeleeDamageDebuff;
                case eSpellType.StyleCombatSpeedDebuff:
                case eSpellType.CombatSpeedDebuff:
                    return eEffect.MeleeHasteDebuff;
                case eSpellType.Disease:
                    return eEffect.Disease;
                case eSpellType.Confusion:
                    return eEffect.Confusion;

                // Crowd control.
                case eSpellType.StyleStun:
                case eSpellType.Stun:
                    return eEffect.Stun;
                //case eSpellType.StunImmunity:
                //    return eEffect.StunImmunity;
                case eSpellType.Mesmerize:
                    return eEffect.Mez;
                case eSpellType.MesmerizeDurationBuff:
                    return eEffect.MesmerizeDurationBuff;
                //case eSpellType.MezImmunity:
                //    return eEffect.MezImmunity;
                //case eSpellType.SnareImmunity: // Not implemented.
                //    return eEffect.SnareImmunity;
                case eSpellType.Nearsight:
                    return eEffect.Nearsight;

                // Stats.
                case eSpellType.StrengthDebuff:
                    return eEffect.StrengthDebuff;
                case eSpellType.DexterityDebuff:
                    return eEffect.DexterityDebuff;
                case eSpellType.ConstitutionDebuff:
                    return eEffect.ConstitutionDebuff;
                case eSpellType.StrengthConstitutionDebuff:
                    return eEffect.StrConDebuff;
                case eSpellType.DexterityQuicknessDebuff:
                    return eEffect.DexQuiDebuff;
                case eSpellType.WeaponSkillConstitutionDebuff:
                    return eEffect.WsConDebuff;
                //case eSpellType.AcuityDebuff: // Not sure what this is yet.
                //    return eEffect.Acuity;
                case eSpellType.ArmorAbsorptionDebuff:
                    return eEffect.ArmorAbsorptionDebuff;
                case eSpellType.ArmorFactorDebuff:
                    return eEffect.ArmorFactorDebuff;

                // Resists.
                case eSpellType.BodyResistDebuff:
                    return eEffect.BodyResistDebuff;
                case eSpellType.SpiritResistDebuff:
                    return eEffect.SpiritResistDebuff;
                case eSpellType.EnergyResistDebuff:
                    return eEffect.EnergyResistDebuff;
                case eSpellType.HeatResistDebuff:
                    return eEffect.HeatResistDebuff;
                case eSpellType.ColdResistDebuff:
                    return eEffect.ColdResistDebuff;
                case eSpellType.MatterResistDebuff:
                    return eEffect.MatterResistDebuff;
                case eSpellType.CrushResistDebuff:
                    return eEffect.CrushResistDebuff;
                case eSpellType.ThrustResistDebuff:
                    return eEffect.ThrustResistDebuff;
                case eSpellType.AcuityDebuff:
                    return eEffect.AcuityDebuff;
                case eSpellType.SlashResistDebuff:
                    return eEffect.SlashResistDebuff;
                case eSpellType.CrushSlashThrustDebuff:
                    return eEffect.AllMeleeResistsDebuff;

                // Misc.
                case eSpellType.DirectDamage:
                    return eEffect.DirectDamage;
                case eSpellType.FacilitatePainworking:
                    return eEffect.FacilitatePainworking;
                case eSpellType.FatigueConsumptionBuff:
                    return eEffect.FatigueConsumptionBuff;
                case eSpellType.FatigueConsumptionDebuff:
                    return eEffect.FatigueConsumptionDebuff;
                case eSpellType.DirectDamageWithDebuff:
                    if (spell.DamageType == eDamageType.Body)
                        return eEffect.BodyResistDebuff;
                    else if (spell.DamageType == eDamageType.Cold)
                        return eEffect.ColdResistDebuff;
                    else if (spell.DamageType == eDamageType.Heat)
                        return eEffect.HeatResistDebuff;
                    else
                        return eEffect.Unknown;
                case eSpellType.PiercingMagic:
                    return eEffect.PiercingMagic;
                case eSpellType.PveResurrectionIllness:
                    return eEffect.ResurrectionIllness;
                case eSpellType.RvrResurrectionIllness:
                    return eEffect.RvrResurrectionIllness;

                #endregion

                // Pets.
                case eSpellType.SummonTheurgistPet:
                case eSpellType.SummonNoveltyPet:
                case eSpellType.SummonAnimistPet:
                case eSpellType.SummonAnimistFnF:
                case eSpellType.SummonSpiritFighter:
                case eSpellType.StormSovereignWolf:
                case eSpellType.StormforgedPet:
                case eSpellType.SummonHunterPet:
                case eSpellType.SummonUnderhill:
                case eSpellType.SummonDruidPet:
                case eSpellType.SummonSimulacrum:
                case eSpellType.SummonNecroPet:
                case eSpellType.SummonCommander:
                case eSpellType.SummonMinion:
                case eSpellType.SummonJuggernaut:
                case eSpellType.SummonAnimistAmbusher:
                    return eEffect.Pet;
                default:
                    return eEffect.Unknown;
            }
        }

        public static eEffect GetImmunityEffectFromSpell(Spell spell)
        {
            switch (spell.SpellType)
            {
                case eSpellType.Mesmerize:
                    return eEffect.MezImmunity;
                case eSpellType.StyleStun:
                case eSpellType.Stun:
                    return eEffect.StunImmunity;
                case eSpellType.SpeedDecrease:
                case eSpellType.UnbreakableSpeedDecrease:
                case eSpellType.BolaShot:
                    return eEffect.SnareImmunity;
                case eSpellType.Nearsight:
                    return eEffect.NearsightImmunity;
                default:
                    return eEffect.Unknown;
            }
        }

        public static eEffect GetNpcImmunityEffectFromSpell(Spell spell)
        {
            switch (spell.SpellType)
            {
                case eSpellType.Mesmerize:
                    return eEffect.NPCMezImmunity;
                case eSpellType.StyleStun:
                case eSpellType.Stun:
                    return eEffect.NPCStunImmunity;
                default:
                    return eEffect.Unknown;
            }
        }

        public static void SendSpellResistAnimation(ECSGameSpellEffect e)
        {
            if (e is null)
                return;

            foreach (GamePlayer player in e.Owner.GetPlayersInRadius(WorldMgr.VISIBILITY_DISTANCE))
                player.Out.SendSpellEffectAnimation(e.SpellHandler.Caster, e.Owner, e.SpellHandler.Spell.ClientEffect, 0, false, 0);
        }

        public static int FillPropertiesFromEffect(eEffect effect, Span<eProperty> properties)
        {
            if (properties.Length < MAX_PROPERTIES_PER_EFFECT)
                throw new ArgumentException($"The properties span must have a length of at least {MAX_PROPERTIES_PER_EFFECT}.", nameof(properties));

            int count = 0;

            switch (effect)
            {
                case eEffect.StrengthBuff:
                case eEffect.StrengthDebuff:
                    properties[count++] = eProperty.Strength;
                    break;
                case eEffect.DexterityBuff:
                case eEffect.DexterityDebuff:
                    properties[count++] = eProperty.Dexterity;
                    break;
                case eEffect.ConstitutionBuff:
                case eEffect.ConstitutionDebuff:
                    properties[count++] = eProperty.Constitution;
                    break;
                case eEffect.AcuityBuff:
                case eEffect.AcuityDebuff:
                    properties[count++] = eProperty.Acuity;
                    break;
                case eEffect.StrConBuff:
                case eEffect.StrConDebuff:
                    properties[count++] = eProperty.Strength;
                    properties[count++] = eProperty.Constitution;
                    break;
                case eEffect.WsConDebuff:
                    properties[count++] = eProperty.WeaponSkill;
                    properties[count++] = eProperty.Constitution;
                    break;
                case eEffect.WeaponSkillDebuff:
                    properties[count++] = eProperty.WeaponSkill;
                    break;
                case eEffect.SpellDamageDebuff:
                    properties[count++] = eProperty.SpellDamage;
                    break;
                case eEffect.PowerCostDebuff:
                    properties[count++] = eProperty.SpellPowerCost;
                    break;
                case eEffect.SpellRangeBuff:
                    properties[count++] = eProperty.SpellRange;
                    break;
                case eEffect.SpellDamageBuff:
                    properties[count++] = eProperty.SpellDamage;
                    break;
                case eEffect.MeleeCritBuff:
                    properties[count++] = eProperty.CriticalMeleeHitChance;
                    break;
                case eEffect.ParryBlockBuff:
                    properties[count++] = eProperty.ParryChance;
                    properties[count++] = eProperty.BlockChance;
                    break;
                case eEffect.ArcaneLeadership:
                    properties[count++] = eProperty.SpellRange;
                    properties[count++] = eProperty.ResistPierce;
                    break;
                case eEffect.ControlShrug:
                    properties[count++] = eProperty.Resist_Body;
                    properties[count++] = eProperty.Resist_Cold;
                    properties[count++] = eProperty.Resist_Energy;
                    properties[count++] = eProperty.Resist_Heat;
                    properties[count++] = eProperty.Resist_Matter;
                    properties[count++] = eProperty.Resist_Spirit;
                    break;
                case eEffect.StaffSkillBuff:
                    properties[count++] = eProperty.Skill_Staff;
                    break;
                case eEffect.DexQuiBuff:
                case eEffect.DexQuiDebuff:
                    properties[count++] = eProperty.Dexterity;
                    properties[count++] = eProperty.Quickness;
                    break;
                case eEffect.BaseAFBuff:
                case eEffect.SpecAFBuff:
                case eEffect.PaladinAf:
                case eEffect.ArmorFactorDebuff:
                    properties[count++] = eProperty.ArmorFactor;
                    break;
                case eEffect.ArmorAbsorptionDebuff:
                    properties[count++] = eProperty.ArmorAbsorption;
                    break;
                case eEffect.PhysicalAbsorptionBuff:
                    properties[count++] = eProperty.PhysicalAbsorption;
                    break;
                case eEffect.MeleeDamageBuff:
                case eEffect.MeleeDamageDebuff:
                    properties[count++] = eProperty.MeleeDamage;
                    break;
                case eEffect.NaturalResistDebuff:
                    properties[count++] = eProperty.Resist_Natural;
                    break;
                case eEffect.BodyResistBuff:
                case eEffect.BodyResistDebuff:
                    properties[count++] = eProperty.Resist_Body;
                    break;
                case eEffect.SpiritResistBuff:
                case eEffect.SpiritResistDebuff:
                    properties[count++] = eProperty.Resist_Spirit;
                    break;
                case eEffect.EnergyResistBuff:
                case eEffect.EnergyResistDebuff:
                    properties[count++] = eProperty.Resist_Energy;
                    break;
                case eEffect.HeatResistBuff:
                case eEffect.HeatResistDebuff:
                    properties[count++] = eProperty.Resist_Heat;
                    break;
                case eEffect.ColdResistBuff:
                case eEffect.ColdResistDebuff:
                    properties[count++] = eProperty.Resist_Cold;
                    break;
                case eEffect.MatterResistBuff:
                case eEffect.MatterResistDebuff:
                    properties[count++] = eProperty.Resist_Matter;
                    break;
                case eEffect.HeatColdMatterBuff:
                    properties[count++] = eProperty.Resist_Heat;
                    properties[count++] = eProperty.Resist_Cold;
                    properties[count++] = eProperty.Resist_Matter;
                    break;
                case eEffect.BodySpiritEnergyBuff:
                    properties[count++] = eProperty.Resist_Body;
                    properties[count++] = eProperty.Resist_Spirit;
                    properties[count++] = eProperty.Resist_Energy;
                    break;
                case eEffect.AllMagicResistsBuff:
                case eEffect.TankFury:
                    properties[count++] = eProperty.Resist_Body;
                    properties[count++] = eProperty.Resist_Spirit;
                    properties[count++] = eProperty.Resist_Energy;
                    properties[count++] = eProperty.Resist_Heat;
                    properties[count++] = eProperty.Resist_Cold;
                    properties[count++] = eProperty.Resist_Matter;
                    break;
                case eEffect.SlashResistBuff:
                case eEffect.SlashResistDebuff:
                    properties[count++] = eProperty.Resist_Slash;
                    break;
                case eEffect.ThrustResistBuff:
                case eEffect.ThrustResistDebuff:
                    properties[count++] = eProperty.Resist_Thrust;
                    break;
                case eEffect.CrushResistBuff:
                case eEffect.CrushResistDebuff:
                    properties[count++] = eProperty.Resist_Crush;
                    break;
                case eEffect.AllMeleeResistsBuff:
                case eEffect.AllMeleeResistsDebuff:
                    properties[count++] = eProperty.Resist_Crush;
                    properties[count++] = eProperty.Resist_Thrust;
                    properties[count++] = eProperty.Resist_Slash;
                    break;
                case eEffect.HealthRegenBuff:
                    properties[count++] = eProperty.HealthRegenerationAmount;
                    break;
                case eEffect.PowerRegenBuff:
                    properties[count++] = eProperty.PowerRegenerationAmount;
                    break;
                case eEffect.EnduranceRegenBuff:
                    properties[count++] = eProperty.EnduranceRegenerationAmount;
                    break;
                case eEffect.MeleeHasteBuff:
                case eEffect.MeleeHasteDebuff:
                    properties[count++] = eProperty.MeleeSpeed;
                    break;
                case eEffect.MovementSpeedBuff:
                case eEffect.MovementSpeedDebuff:
                    properties[count++] = eProperty.MaxSpeed;
                    break;
                case eEffect.MesmerizeDurationBuff:
                    properties[count++] = eProperty.MesmerizeDurationReduction;
                    break;
                case eEffect.VampiirDetermination:
                    properties[count++] = eProperty.MesmerizeDurationReduction;
                    properties[count++] = eProperty.StunDurationReduction;
                    properties[count++] = eProperty.SpeedDecreaseDurationReduction;
                    break;
                case eEffect.FatigueConsumptionBuff:
                case eEffect.FatigueConsumptionDebuff:
                    properties[count++] = eProperty.FatigueConsumption;
                    break;
                case eEffect.EvadeBuff:
                case eEffect.SavageStyleEvadeBuff:
                    properties[count++] = eProperty.EvadeChance;
                    break;
                case eEffect.ParryBuff:
                case eEffect.SavageStyleParryBuff:
                    properties[count++] = eProperty.ParryChance;
                    break;
                default:
                    break;
            }

            return count;
        }

        public static PlayerUpdate GetPlayerUpdateFromEffect(eEffect effect)
        {
            // Doesn't set PlayerUpdate.CONCENTRATION.
            PlayerUpdate playerUpdate = PlayerUpdate.Icons;

            switch (effect)
            {
                case eEffect.StrengthBuff:
                case eEffect.StrengthDebuff:
                case eEffect.StrConBuff:
                case eEffect.StrConDebuff:
                {
                    playerUpdate |= PlayerUpdate.Stats;
                    playerUpdate |= PlayerUpdate.Encumbrance;
                    playerUpdate |= PlayerUpdate.WeaponArmor;
                    break;
                }
                case eEffect.ConstitutionBuff:
                case eEffect.ConstitutionDebuff:
                case eEffect.QuicknessBuff:
                case eEffect.QuicknessDebuff:
                case eEffect.AcuityBuff:
                case eEffect.AcuityDebuff:
                {
                    playerUpdate |= PlayerUpdate.Stats;
                    break;
                }
                case eEffect.DexterityBuff:
                case eEffect.DexterityDebuff:
                case eEffect.DexQuiBuff:
                case eEffect.DexQuiDebuff:
                case eEffect.WsConDebuff:
                {
                    playerUpdate |= PlayerUpdate.Stats;
                    playerUpdate |= PlayerUpdate.WeaponArmor;
                    break;
                }
                case eEffect.BodyResistBuff:
                case eEffect.BodyResistDebuff:
                case eEffect.SpiritResistBuff:
                case eEffect.SpiritResistDebuff:
                case eEffect.EnergyResistBuff:
                case eEffect.EnergyResistDebuff:
                case eEffect.HeatResistBuff:
                case eEffect.HeatResistDebuff:
                case eEffect.ColdResistBuff:
                case eEffect.ColdResistDebuff:
                case eEffect.MatterResistBuff:
                case eEffect.MatterResistDebuff:
                case eEffect.HeatColdMatterBuff:
                case eEffect.BodySpiritEnergyBuff:
                case eEffect.AllMagicResistsBuff:
                case eEffect.TankFury:
                case eEffect.SlashResistBuff:
                case eEffect.SlashResistDebuff:
                case eEffect.ThrustResistBuff:
                case eEffect.ThrustResistDebuff:
                case eEffect.CrushResistBuff:
                case eEffect.CrushResistDebuff:
                case eEffect.AllMeleeResistsBuff:
                case eEffect.AllMeleeResistsDebuff:
                {
                    playerUpdate |= PlayerUpdate.Resists;
                    break;
                }
                case eEffect.BaseAFBuff:
                case eEffect.SpecAFBuff:
                case eEffect.PaladinAf:
                case eEffect.ArmorFactorDebuff:
                {
                    playerUpdate |= PlayerUpdate.WeaponArmor;
                    break;
                }
                case eEffect.Mez:
                {
                    playerUpdate |= PlayerUpdate.GroupWindow;
                    break;
                }
                case eEffect.Disease:
                {
                    playerUpdate |= PlayerUpdate.Stats;
                    playerUpdate |= PlayerUpdate.Encumbrance;
                    playerUpdate |= PlayerUpdate.WeaponArmor;
                    playerUpdate |= PlayerUpdate.GroupWindow;
                    break;
                }
                case eEffect.DamageOverTime:
                {
                    playerUpdate |= PlayerUpdate.GroupWindow;
                    break;
                }
            }

            return playerUpdate;
        }

        public static void RestoreAllEffects(GamePlayer player)
        {
            IList<DbPlayerXEffect> savedEffects = DOLDB<DbPlayerXEffect>.SelectObjects(DB.Column("ChardID").IsEqualTo(player.ObjectId));

            if (savedEffects == null)
                return;

            GameServer.Database.DeleteObject(savedEffects);

            foreach (DbPlayerXEffect savedEffect in savedEffects)
            {
                Spell spell = SkillBase.GetSpellByID(savedEffect.Var1);

                if (spell == null)
                    continue;

                SpellLine line = SkillBase.GetSpellLine(savedEffect.SpellLine, false);

                if (line == null)
                    continue;

                ISpellHandler handler = ScriptMgr.CreateSpellHandler(player, spell, line);
                handler.Spell.Duration = savedEffect.Duration;
                handler.StartSpell(player);
            }
        }

        public static void SaveAllEffects(GamePlayer player)
        {
            foreach (ECSGameSpellEffect effect in player.effectListComponent.GetSpellEffects())
            {
                try
                {
                    // Don't save effects from other players, as we won't be able to restore them correctly (different caster, dynamically scaled spell...)
                    if (effect.SpellHandler.Caster != player)
                        continue;

                    DbPlayerXEffect savedEffect = effect.GetSavedEffect();

                    if (savedEffect == null)
                        continue;

                    savedEffect.ChardID = player.ObjectId;
                    GameServer.Database.AddObject(savedEffect);
                }
                catch (Exception e)
                {
                    if (log.IsErrorEnabled)
                        log.Error($"Could not save effect (Effect: {effect}) (Player: {player})", e);
                }
            }
        }

        [Flags]
        public enum PlayerUpdate : ushort
        {
            None =          0,
            Icons =         1,
            Stats =         1 << 2,
            Resists =       1 << 3,
            WeaponArmor =   1 << 4,
            Encumbrance =   1 << 5,
            Concentration = 1 << 6,
            GroupWindow =   1 << 7,
            PetWindow =     1 << 8
        }
    }
}
