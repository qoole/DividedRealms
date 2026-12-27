using System;
using System.Numerics;
using DOL.AI.Brain;
using DOL.Events;
using DOL.Database;
using DOL.GS;
using DOL.GS.PacketHandler;

namespace DOL.GS
{
    public class Silencer : GameEpicBoss
    {
        private static new readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public Silencer()
            : base()
        {
        }
        public void BroadcastMessage(String message)
        {
            foreach (GamePlayer player in this.GetPlayersInRadius(WorldMgr.VISIBILITY_DISTANCE))
            {
                player.Out.SendMessage(message, eChatType.CT_Broadcast, eChatLoc.CL_SystemWindow);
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

        /// <summary>The region the slime pool is in: Caer Sidi.</summary>
        public const ushort POOL_REGION = 60;

        /// <summary>
        /// The bottom of the slime pool in the caverns, where he sends a raider who hits him with the type he is immune to.
        /// Guides of the time say "the slime pool in the caverns" and tell the raider to climb the ladder and run back. The
        /// client has one room in Caer Sidi with both water and a rope climb, and the navmesh has its one ladder there; this
        /// is the flat floor at the foot of that ladder. Never checked in game.
        /// </summary>
        public static readonly Vector3 SlimePool = new(38990, 31850, 13855);

        /// <summary>A floor further than this from the spot is not the pool.</summary>
        private const int POOL_REACH = 256;

        /// <summary>Long enough for the hit that sends the raider away to be finished.</summary>
        private const int TELEPORT_DELAY = 100;

        /// <summary>What he is immune to now, and who has hit him in this fight.</summary>
        public SilencerAdaptation Adaptation { get; } = new();

        public override void ModifyAttack(AttackData ad)
        {
            // Here, so that the attacker's combat message shows no damage either.
            if (Adaptation.IsImmuneTo(ad.DamageType, GameLoop.GameLoopTime))
                ad.Damage = ad.StyleDamage = ad.CriticalDamage = 0;

            base.ModifyAttack(ad);
        }

        public override void TakeDamage(AttackData ad)
        {
            if (EpicEncounterActors.IsCombatant(ad.Attacker) && !IsAutomatic(ad))
                AnswerHit(ad.Attacker, ad.DamageType);

            base.TakeDamage(ad);
        }

        public override void TakeDamage(GameObject source, eDamageType damageType, int damageAmount, int criticalAmount)
        {
            if (Adaptation.IsImmuneTo(damageType, GameLoop.GameLoopTime))
                damageAmount = criticalAmount = 0;

            base.TakeDamage(source, damageType, damageAmount, criticalAmount);
        }

        /// <summary>
        /// Damage nobody chose to do at this moment: a damage add or damage shield, an item's proc, a later tick of a damage
        /// over time spell. He takes none of the type he is immune to, but he does not answer it: a raider could not stop it.
        /// </summary>
        private static bool IsAutomatic(AttackData ad) => !ad.CausesCombat ||
            ad.SpellHandler is Spells.AbstractDamageAddSpellHandler ||
            ad.SpellHandler?.SpellLine?.KeyName == GlobalSpellsLines.Item_Effects;

        private void AnswerHit(GameLiving attacker, eDamageType type)
        {
            if (!IsAlive)
                return;

            long now = GameLoop.GameLoopTime;

            if (Adaptation.IsImmuneTo(type, now))
            {
                EpicEncounterRestores.TellImmune(attacker, $"{Name} is immune to {SilencerAdaptation.Describe(type)} attacks!");

                if (EncounterTargets.IsRaider(attacker))
                    SendToPool(attacker);
            }

            // A pet counts as its owner: a pet class is one attacker, however many pets it has.
            GameLiving counted = attacker is not GameBot && attacker is GameNPC { Brain: IControlledBrain brain } ? brain.GetLivingOwner() ?? attacker : attacker;

            if (!Adaptation.Provoke(counted, type, now, ServerProperties.Properties.EPIC_SILENCER_CHANGE_SECONDS))
                return;

            BroadcastMessage($"In response to {attacker.Name}'s attack, the Silencer's body mass changes subtly, adapting itself to further {SilencerAdaptation.Describe(type)} attacks");
            new ECSGameTimer(this, _ => ShowChange(type), SilencerAdaptation.AnnounceMilliseconds);
        }

        private int ShowChange(eDamageType type)
        {
            // The fight may be over since the announcement.
            if (IsAlive && Adaptation.IsImmuneTo(type, GameLoop.GameLoopTime))
            {
                foreach (GamePlayer player in GetPlayersInRadius(WorldMgr.VISIBILITY_DISTANCE))
                    player.Out.SendSpellEffectAnimation(this, this, 9103, 0, false, 0x01);
            }

            return 0;
        }

        protected virtual void SendToPool(GameLiving raider)
        {
            new ECSGameTimer(this, _ => MoveToPool(raider), TELEPORT_DELAY);
        }

        public int MoveToPool(GameLiving raider)
        {
            if (!EpicEncounterMechanics.AllowDisplacementFor(this))
                return 0;

            // IsRecovering: one of two blows landed together already sent him there.
            if (!IsAlive || raider?.IsAlive != true || raider.CurrentRegionID != POOL_REGION || CurrentRegionID != POOL_REGION ||
                EncounterDisplacement.IsRecovering(raider))
                return 0;

            // Without a floor at the pool nobody is sent anywhere: better no teleport than a raider under the world.
            if (!EncounterDisplacement.TryLanding(PathfindingProvider.Instance, CurrentRegion.GetZone((int) SlimePool.X, (int) SlimePool.Y), SlimePool, out Vector3 floor) ||
                Vector3.Distance(floor, SlimePool) > POOL_REACH)
                return 0;

            EncounterDisplacement.Move(raider, POOL_REGION, (int) floor.X, (int) floor.Y, (int) floor.Z, raider.Heading, DisplacementKind.Teleport, this);
            return 0;
        }

        public override int GetResist(eDamageType damageType)
        {
            switch (damageType)
            {
                case eDamageType.Slash: return 30;
                case eDamageType.Crush: return 30;
                case eDamageType.Thrust: return 30; //30% dmg reduction for melee dmg
                default: return 50; // 50% reduction for rest resists
            }
        }

        public override bool AddToWorld()
        {
            INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60166029);
            LoadTemplate(npcTemplate);
            LoadTemplate(npcTemplate);
            Adaptation.Reset();

            RespawnInterval = ServerProperties.Properties.SET_SI_EPIC_ENCOUNTER_RESPAWNINTERVAL * 60000; //1min is 60000 miliseconds
            SilencerBrain adds = new SilencerBrain();
            SetOwnBrain(adds);
            LoadedFromScript = false;//load from database
            SaveIntoDatabase();
            base.AddToWorld();
            return true;
        }
    }
}

namespace DOL.AI.Brain
{
    public class SilencerBrain : StandardMobBrain
    {
        private static readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public SilencerBrain()
            : base()
        {
            AggroLevel = 100;
            AggroRange = 500;
            ThinkInterval = 5000;
            CanBaf = false;
        }
        public override void Think()
        {
            if (!CheckProximityAggro() && DOL.GS.EpicEncounterMechanics.FightIsOver(Body))
            {
                //set state to RETURN TO SPAWN
                FSM.SetCurrentState(eFSMStateType.RETURN_TO_SPAWN);
                Body.Health = Body.MaxHealth;
                (Body as Silencer)?.Adaptation.Reset();
            }
            if (Body.IsOutOfTetherRange)
            {
                FSM.SetCurrentState(eFSMStateType.RETURN_TO_SPAWN);
                Body.Health = Body.MaxHealth;
                ClearAggroList();
                (Body as Silencer)?.Adaptation.Reset();
            }
            else if (Body.InCombatInLast(30 * 1000) == false && this.Body.InCombatInLast(35 * 1000))
            {
                Body.Health = Body.MaxHealth;
                Body.Model = 934;
                (Body as Silencer)?.Adaptation.Reset();
            }
            base.Think();
        }
    }
}
