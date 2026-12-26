using System;
using DOL.AI.Brain;
using DOL.Database;
using DOL.Events;
using DOL.GS;
using DOL.GS.Movement;
using DOL.GS.PacketHandler;

namespace DOL.GS
{
    public class Xaga : GameEpicBoss
    {
        private static new readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public Xaga()
            : base()
        {
        }
        public override int GetResist(eDamageType damageType)
        {
            switch (damageType)
            {
                case eDamageType.Slash: return 40;// dmg reduction for melee dmg
                case eDamageType.Crush: return 40;// dmg reduction for melee dmg
                case eDamageType.Thrust: return 40;// dmg reduction for melee dmg
                default: return 70;// dmg reduction for rest resists
            }
        }
        public override void TakeDamage(GameObject source, eDamageType damageType, int damageAmount, int criticalAmount)
        {
            if (EpicEncounterActors.IsCombatant(source))
            {
                if (this.IsOutOfTetherRange)//dont take any dmg if is too far away from spawn point
                {
                    if (damageType == eDamageType.Body || damageType == eDamageType.Cold || damageType == eDamageType.Energy || damageType == eDamageType.Heat
                        || damageType == eDamageType.Matter || damageType == eDamageType.Spirit || damageType == eDamageType.Crush || damageType == eDamageType.Thrust
                        || damageType == eDamageType.Slash)
                    {
                        GamePlayer truc;
                        if (source is GamePlayer)
                            truc = (source as GamePlayer);
                        else
                            truc = ((source as GameSummonedPet)?.Owner as GamePlayer);
                        if (truc != null)
                            truc.Out.SendMessage(this.Name + " is immune to any damage!", eChatType.CT_System, eChatLoc.CL_ChatWindow);
                        base.TakeDamage(source, damageType, 0, 0);
                        return;
                    }
                }
                else//take dmg
                {
                    base.TakeDamage(source, damageType, damageAmount, criticalAmount);
                }
            }
        }

        public override int MaxHealth
        {
            get { return 100000; }
        }
        public override int MeleeAttackRange => 450;
        public override bool HasAbility(string keyName)
        {
            if (IsAlive && keyName == GS.Abilities.CCImmunity)
                return true;

            return base.HasAbility(keyName);
        }
        public override double GetArmorAF(eArmorSlot slot)
        {
            return 350;
        }
        public override double GetArmorAbsorb(eArmorSlot slot)
        {
            // 85% ABS is cap.
            return 0.20;
        }
        // Her own pair of fairies. Another Xaga has her own two.
        public Tine Tine { get; private set; }
        public Beatha Beatha { get; private set; }

        public void SpawnTineBeatha()
        {
            if (Tine == null || !Tine.IsAlive)
            {
                Tine tine = new Tine();
                tine.X = 27211;
                tine.Y = 54902;
                tine.Z = 13007;
                tine.CurrentRegion = CurrentRegion;
                tine.Heading = 2157;
                tine.RespawnInterval = -1;
                tine.Xaga = this;
                Tine = tine;
                tine.AddToWorld();
            }
            if (Beatha == null || !Beatha.IsAlive)
            {
                Beatha beatha = new Beatha();
                beatha.X = 27614;
                beatha.Y = 54866;
                beatha.Z = 13018;
                beatha.CurrentRegion = CurrentRegion;
                beatha.Heading = 2038;
                beatha.RespawnInterval = -1;
                beatha.Xaga = this;
                Beatha = beatha;
                beatha.AddToWorld();
            }
        }
        public override void ProcessDeath(GameObject killer)
        {
            if (Tine != null && Tine.IsAlive)
                Tine.Die(Tine);
            if (Beatha != null && Beatha.IsAlive)
                Beatha.Die(Beatha);
            base.ProcessDeath(killer);
        }
        public override bool AddToWorld()
        {
            INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60168075);
            LoadTemplate(npcTemplate);

            RespawnInterval = ServerProperties.Properties.SET_SI_EPIC_ENCOUNTER_RESPAWNINTERVAL * 60000; //1min is 60000 miliseconds
            Faction = FactionMgr.GetFactionByID(96);
            XagaBrain sBrain = new XagaBrain();
            SetOwnBrain(sBrain);
            SaveIntoDatabase();
            LoadedFromScript = false;
            bool success = base.AddToWorld();
            if (success)
                SpawnTineBeatha();
            return success;
        }
        [ScriptLoadedEvent]
        public static void ScriptLoaded(DOLEvent e, object sender, EventArgs args)
        {
            GameNPC[] npcs;

            npcs = WorldMgr.GetNPCsByNameFromRegion("Xaga", 191, (eRealm) 0);
            if (npcs.Length == 0)
            {
                log.Warn("Xaga not found, creating it...");

                log.Warn("Initializing Xaga...");
                Xaga SB = new Xaga();
                SB.Name = "Xaga";
                SB.Model = 917;
                SB.Realm = 0;
                SB.Level = 81;
                SB.Size = 250;
                SB.CurrentRegionID = 191; //galladoria

                SB.Strength = 260;
                SB.Intelligence = 220;
                SB.Piety = 220;
                SB.Dexterity = 200;
                SB.Constitution = 200;
                SB.Quickness = 125;
                SB.BodyType = 5;
                SB.MeleeDamageType = eDamageType.Slash;
                SB.Faction = FactionMgr.GetFactionByID(96);

                SB.X = 27397;
                SB.Y = 54975;
                SB.Z = 12949;
                SB.TetherRange = 2500;
                SB.MaxSpeedBase = 300;
                SB.Heading = 2013;

                INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60168075);
                SB.LoadTemplate(npcTemplate);

                XagaBrain ubrain = new XagaBrain();
                ubrain.AggroLevel = 100;
                ubrain.AggroRange = 500;
                SB.SetOwnBrain(ubrain);

                SB.AddToWorld();
                SB.Brain.Start();
                SB.SaveIntoDatabase();
            }
            else
                log.Warn("Xaga exist ingame, remove it and restart server if you want to add by script code.");
        }
    }
}

namespace DOL.AI.Brain
{
    public class XagaBrain : StandardMobBrain
    {
        private static readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public XagaBrain()
            : base()
        {
            AggroLevel = 100;
            AggroRange = 500;
        }
        private bool RemoveAdds = false;
        public override void Think()
        {
            if (!CheckProximityAggro() && DOL.GS.EpicEncounterMechanics.FightIsOver(Body))
            {
                //set state to RETURN TO SPAWN
                FSM.SetCurrentState(eFSMStateType.RETURN_TO_SPAWN);
                Body.Health = Body.MaxHealth;
                if (!RemoveAdds)
                {
                    if (Body is Xaga xaga)
                    {
                        if (xaga.Beatha?.Brain is BeathaBrain brain1 && xaga.Beatha.IsAlive && brain1.HasAggro)
                            brain1.ClearAggroList();
                        if (xaga.Tine?.Brain is TineBrain brain2 && xaga.Tine.IsAlive && brain2.HasAggro)
                            brain2.ClearAggroList();
                    }
                    RemoveAdds = true;
                }
            }
            if (HasAggro && Body.TargetObject != null)
                RemoveAdds = false;
            base.Think();
        }
        
        public override void OnAttackedByEnemy(AttackData ad)
        {
            if (Body.IsAlive && Body is Xaga xaga)
            {
                if (xaga.Beatha?.Brain is BeathaBrain brain1 && xaga.Beatha.IsAlive && !brain1.HasAggro)
                    AddAggroListTo(brain1);
                if (xaga.Tine?.Brain is TineBrain brain2 && xaga.Tine.IsAlive && !brain2.HasAggro)
                    AddAggroListTo(brain2);
            }
            base.OnAttackedByEnemy(ad);
        }
    }
}
////////////////////////////////////////////////Beatha/////////////////////////////////////////////
#region Beatha
namespace DOL.GS
{
    public class Beatha : GameEpicBoss
    {
        private static new readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public const short PATROL_SPEED = 250;

        // Low over the floor, so that melee can reach her.
        private static readonly (int X, int Y, int Z)[] _patrolPoints =
        [
            (27572, 54473, 12991),
            (27183, 54530, 13017),
            (27213, 55106, 13052),
            (27581, 55079, 13041)
        ];

        // The Xaga she belongs to; null when she was summoned on her own.
        public Xaga Xaga { get; set; }

        public Beatha()
            : base()
        {
        }
        public override void StartAttack(GameObject target)
        {
        }
        public override void ReturnToSpawnPoint(short speed)
        {
            return;
        }
        // Offline DAoC: Beatha's damage no longer heals Xaga (it healed her twice the damage
        // of every Void, thousands per pulse against a raid, and bots could never finish her).
        // The original is behind EpicEncounterMechanics.AllowBeathaHealsXaga.
        public override void DealDamage(AttackData ad)
        {
            if (EpicEncounterMechanics.AllowBeathaHealsXaga && ad != null && Xaga != null && Xaga.IsAlive)
                Xaga.Health += ad.Damage * 2;
            base.DealDamage(ad);
        }
        public override int MaxHealth
        {
            get { return 50000; }
        }
        public override bool HasAbility(string keyName)
        {
            if (IsAlive && keyName == GS.Abilities.CCImmunity)
                return true;

            return base.HasAbility(keyName);
        }
        public override double GetArmorAF(eArmorSlot slot)
        {
            return 300;
        }
        public override double GetArmorAbsorb(eArmorSlot slot)
        {
            // 85% ABS is cap.
            return 0.20;
        }
        public override bool AddToWorld()
        {
            INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60158330);
            LoadTemplate(npcTemplate);

            Flags = eFlags.FLYING;
            CurrentPathPoint = MovementMgr.CreatePath(EPathType.Loop, PATROL_SPEED, _patrolPoints);

            AbilityBonus[eProperty.Resist_Body] = 60;
            AbilityBonus[eProperty.Resist_Heat] = -20;//weak to heat
            AbilityBonus[eProperty.Resist_Cold] = 99;//resi to cold
            AbilityBonus[eProperty.Resist_Matter] = 60;
            AbilityBonus[eProperty.Resist_Energy] = 60;
            AbilityBonus[eProperty.Resist_Spirit] = 60;
            AbilityBonus[eProperty.Resist_Slash] = 40;
            AbilityBonus[eProperty.Resist_Crush] = 40;
            AbilityBonus[eProperty.Resist_Thrust] = 40;

            Faction = FactionMgr.GetFactionByID(96);
            BeathaBrain sBrain = new BeathaBrain();
            SetOwnBrain(sBrain);
            return base.AddToWorld();
        }
    }
}
namespace DOL.AI.Brain
{
    public class BeathaBrain : StandardMobBrain
    {
        private static readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public BeathaBrain()
            : base()
        {
            AggroLevel = 100;
            AggroRange = 500;
        }       
        public override void OnAttackedByEnemy(AttackData ad)
        {
            if (Body.IsAlive && Body is Beatha { Xaga: Xaga xaga })
            {
                if (xaga.Brain is XagaBrain brain1 && xaga.IsAlive && xaga.IsAvailableToJoinFight)
                    AddAggroListTo(brain1);
                if (xaga.Tine?.Brain is TineBrain brain2 && xaga.Tine.IsAlive && xaga.Tine.IsAvailableToJoinFight)
                    AddAggroListTo(brain2);
            }
            base.OnAttackedByEnemy(ad);
        }
        public override void Think()
        {
            // Offline DAoC: while fighting, Beatha holds her position low over the floor so
            // melee can reach her; she only circles the room when nothing is engaging her. The original (she circles
            // even while fought) is behind EpicEncounterMechanics.AllowFairyFlight.
            if (Body.IsAlive && HasAggro && !EpicEncounterMechanics.AllowFairyFlight)
            {
                if (Body.IsMoving)
                    Body.StopMoving();
            }
            // Out of a fight the patrolling state flies her round. In a fight nothing else restarts her.
            else if (Body.IsAlive && HasAggro && !Body.IsMovingOnPath)
                Body.MoveOnPath(Beatha.PATROL_SPEED);
            if (!CheckProximityAggro() && DOL.GS.EpicEncounterMechanics.FightIsOver(Body))
            {
                Body.Health = Body.MaxHealth;
            }
            if (HasAggro && Body.IsAlive)
            {
                GameLiving target = Body.TargetObject as GameLiving;
                if (target != null)
                {
                    Body.SetGroundTarget(target.X, target.Y, target.Z);
                    Body.CastSpell(BeathaAoe, SkillBase.GetSpellLine(GlobalSpellsLines.Mob_Spells),false);
                }
            }
            base.Think();
        }
        private Spell m_BeathaAoe;
        private Spell BeathaAoe
        {
            get
            {
                if (m_BeathaAoe == null)
                {
                    DbSpell spell = new DbSpell();
                    spell.AllowAdd = false;
                    spell.CastTime = 0;
                    spell.RecastDelay = Util.Random(4,8);
                    spell.ClientEffect = 4568;
                    spell.Icon = 4568;
                    spell.Damage = 450;
                    spell.Name = "Beatha's Void";
                    spell.TooltipId = 4568;
                    spell.Range = 3000;
                    spell.Radius = 450;
                    spell.SpellID = 11707;
                    spell.Target = eSpellTarget.AREA.ToString();
                    spell.Type = eSpellType.DirectDamageNoVariance.ToString();
                    spell.Uninterruptible = true;
                    spell.MoveCast = true;
                    spell.DamageType = (int) eDamageType.Cold;
                    m_BeathaAoe = new Spell(spell, 70);
                }
                return m_BeathaAoe;
            }
        }
    }
}
#endregion
/////////////////////Tine///////////////
#region Tine
namespace DOL.GS
{
    public class Tine : GameEpicBoss
    {
        private static new readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public const short PATROL_SPEED = 250;

        // Low over the floor, so that melee can reach her.
        private static readonly (int X, int Y, int Z)[] _patrolPoints =
        [
            (27168, 54598, 13023),
            (27597, 54579, 13008),
            (27606, 55086, 13055),
            (27208, 55133, 13067)
        ];

        // The Xaga she belongs to; null when she was summoned on her own.
        public Xaga Xaga { get; set; }

        public Tine()
            : base()
        {
        }
        public override void StartAttack(GameObject target)
        {
        }
        public override void ReturnToSpawnPoint(short speed)
        {
            return;
        }
        public override int MaxHealth
        {
            get { return 50000; }
        }
        public override bool HasAbility(string keyName)
        {
            if (IsAlive && keyName == GS.Abilities.CCImmunity)
                return true;

            return base.HasAbility(keyName);
        }
        public override double GetArmorAF(eArmorSlot slot)
        {
            return 300;
        }
        public override double GetArmorAbsorb(eArmorSlot slot)
        {
            // 85% ABS is cap.
            return 0.20;
        }
        public override bool AddToWorld()
        {
            INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60167084);
            LoadTemplate(npcTemplate);

            Faction = FactionMgr.GetFactionByID(96);
            Flags = eFlags.FLYING;
            CurrentPathPoint = MovementMgr.CreatePath(EPathType.Loop, PATROL_SPEED, _patrolPoints);

            AbilityBonus[eProperty.Resist_Body] = 60;
            AbilityBonus[eProperty.Resist_Heat] = 99;//resi to heat
            AbilityBonus[eProperty.Resist_Cold] = -20;//weak to cold
            AbilityBonus[eProperty.Resist_Matter] = 60;
            AbilityBonus[eProperty.Resist_Energy] = 60;
            AbilityBonus[eProperty.Resist_Spirit] = 60;
            AbilityBonus[eProperty.Resist_Slash] = 40;
            AbilityBonus[eProperty.Resist_Crush] = 40;
            AbilityBonus[eProperty.Resist_Thrust] = 40;

            TineBrain sBrain = new TineBrain();
            SetOwnBrain(sBrain);
            return base.AddToWorld();
        }
    }
}
namespace DOL.AI.Brain
{
    public class TineBrain : StandardMobBrain
    {
        private static readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public TineBrain()
            : base()
        {
            AggroLevel = 100;
            AggroRange = 500;
        }

        public override void OnAttackedByEnemy(AttackData ad)
        {
            if (Body.IsAlive && Body is Tine { Xaga: Xaga xaga })
            {
                if (xaga.Brain is XagaBrain brain1 && xaga.IsAlive && xaga.IsAvailableToJoinFight)
                    AddAggroListTo(brain1);
                if (xaga.Beatha?.Brain is BeathaBrain brain2 && xaga.Beatha.IsAlive && xaga.Beatha.IsAvailableToJoinFight)
                    AddAggroListTo(brain2);
            }
            base.OnAttackedByEnemy(ad);
        }
        public override void Think()
        {
            // Offline DAoC: while fighting, Tine holds her position low over the floor so
            // melee can reach her; she only circles the room when nothing is engaging her. The original (she circles
            // even while fought) is behind EpicEncounterMechanics.AllowFairyFlight.
            if (Body.IsAlive && HasAggro && !EpicEncounterMechanics.AllowFairyFlight)
            {
                if (Body.IsMoving)
                    Body.StopMoving();
            }
            // Out of a fight the patrolling state flies her round. In a fight nothing else restarts her.
            else if (Body.IsAlive && HasAggro && !Body.IsMovingOnPath)
                Body.MoveOnPath(Tine.PATROL_SPEED);
            if (!CheckProximityAggro() && DOL.GS.EpicEncounterMechanics.FightIsOver(Body))
            {
                Body.Health = Body.MaxHealth;
            }
            if (HasAggro && Body.IsAlive)
            {
                GameLiving target = Body.TargetObject as GameLiving;
                if (target != null)
                {
                    Body.SetGroundTarget(target.X, target.Y, target.Z);
                    Body.CastSpell(TineAoe, SkillBase.GetSpellLine(GlobalSpellsLines.Mob_Spells),false);
                }
            }
            base.Think();
        }
        private Spell m_TineAoe;
        private Spell TineAoe
        {
            get
            {
                if (m_TineAoe == null)
                {
                    DbSpell spell = new DbSpell();
                    spell.AllowAdd = false;
                    spell.CastTime = 0;
                    spell.RecastDelay = Util.Random(4,8);
                    spell.ClientEffect = 4227;
                    spell.Icon = 4227;
                    spell.Damage = 450;
                    spell.Name = "Tine's Fire";
                    spell.TooltipId = 4227;
                    spell.Range = 3000;
                    spell.Radius = 450;
                    spell.SpellID = 11708;
                    spell.Target = eSpellTarget.AREA.ToString();
                    spell.Type = eSpellType.DirectDamageNoVariance.ToString();
                    spell.Uninterruptible = true;
                    spell.MoveCast = true;
                    spell.DamageType = (int) eDamageType.Heat;
                    m_TineAoe = new Spell(spell, 70);
                }
                return m_TineAoe;
            }
        }
    }
}
#endregion
