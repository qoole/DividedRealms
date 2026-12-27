using System;
using DOL.AI.Brain;
using DOL.Database;
using DOL.GS;
using DOL.GS.PacketHandler;

namespace DOL.GS
{
    public class Easmarach : GameEpicBoss
    {
        private static new readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public Easmarach()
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
                Point3D spawn = new Point3D(SpawnPoint.X, SpawnPoint.Y, SpawnPoint.Z);
                if (EpicEncounterMechanics.AllowPositionPuzzleFor(this) && !source.IsWithinRadius(spawn, TetherRange))//dont take any dmg 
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
                            truc.Out.SendMessage(this.Name + " is too far away from waterfall and is immune to your damage!", eChatType.CT_System, eChatLoc.CL_ChatWindow);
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
        public override void ReturnToSpawnPoint(short speed)
        {
            speed = 300;
            base.ReturnToSpawnPoint(speed);
        }
        public override void ProcessDeath(GameObject killer)
        {
            foreach(GamePlayer player in GetPlayersInRadius(10000))
            {
                if(player != null)
                {
                    player.Out.SendMessage("With the death of the Easmarach, the current of the falls reduces significantly.", eChatType.CT_Broadcast, eChatLoc.CL_ChatWindow);
                }
            }
            base.ProcessDeath(killer);
        }
        public override bool AddToWorld()
        {
            INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60160317);
            LoadTemplate(npcTemplate);

            RespawnInterval = ServerProperties.Properties.SET_SI_EPIC_ENCOUNTER_RESPAWNINTERVAL * 60000; //1min is 60000 miliseconds
            Faction = FactionMgr.GetFactionByID(96);
            FixedSpeed = false; // he may have died as he circled

            EasmarachBrain sBrain = new EasmarachBrain();
            SetOwnBrain(sBrain);
            LoadedFromScript = false; //load from database
            SaveIntoDatabase();
            base.AddToWorld();
            return true;
        }     
    }
}

namespace DOL.AI.Brain
{
    public class EasmarachBrain : StandardMobBrain
    {
        private static readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public EasmarachBrain()
            : base()
        {
            AggroLevel = 100;
            AggroRange = 500;
        }
        public void BroadcastMessage(String message)
        {
            foreach (GamePlayer player in Body.GetPlayersInRadius(WorldMgr.VISIBILITY_DISTANCE))
            {
                player.Out.SendMessage(message, eChatType.CT_Broadcast, eChatLoc.CL_SystemWindow);
            }
        }
        public const int PanicHealthPercent = 30;
        /// <summary>How long he fights at his spawn between two panics. A lap of the lake takes about as long.</summary>
        public const int FightMilliseconds = 15000;
        private const int CirclingSpeed = 280;
        private const int CirclingLimitMilliseconds = 40000;
        private const int CirclingCheckMilliseconds = 250;
        /// <summary>His lap, from his spawn and back to it: a circle 1,300 wide just above the flat bed of the lake.</summary>
        public static readonly (int X, int Y, int Z)[] Lap =
        [
            (87, -325, -55), (325, -563, -70), (650, -650, -35), (975, -563, 0), (1213, -325, 5), (1300, 0, 15),
            (1213, 325, 50), (975, 563, 60), (650, 650, 40), (325, 563, 40), (87, 325, 55), (0, 0, 0),
        ];
        private const int ToSpawn = -1;
        private int _lapPoint = ToSpawn;
        private long _lapLimit;
        private long _nextPanic;
        /// <summary>He is panicking: he circles the lake and fights nobody.</summary>
        public bool IsCircling { get; private set; }

        public override void AttackMostWanted()
        {
            if (IsCircling)
                return;
            else
            {
                Body.TargetObject = CalculateNextAttackTarget();
                if (Body.TargetObject != null)
                {
                    if (!CheckSpells(eCheckSpellType.Offensive))
                    {
                        Body.StartAttack(Body.TargetObject);
                    }
                }
            }
            base.AttackMostWanted();
        }
        private void StartPanic()
        {
            IsCircling = true;
            ClearAggroList();
            Body.StopAttack();
            Body.StopCurrentSpellcast();
            Body.StopMoving();
            Body.TargetObject = null;
            BroadcastMessage(String.Format("{0} panics and circles the lake!", Body.Name));
            Body.MaxSpeedBase = CirclingSpeed;
            Body.FixedSpeed = true; // a wounded monster slows down
            _lapPoint = ToSpawn;
            _lapLimit = GameLoop.GameLoopTime + CirclingLimitMilliseconds;
            SwimToLapPoint();
            new ECSGameTimer(Body, new ECSGameTimer.ECSTimerCallback(CircleTheLake), CirclingCheckMilliseconds);
        }
        private Point3D LapPoint()
        {
            Point3D spawn = Body.SpawnPoint;
            if (_lapPoint == ToSpawn)
                return new Point3D(spawn.X, spawn.Y, spawn.Z);
            var point = Lap[_lapPoint];
            return new Point3D(spawn.X + point.X, spawn.Y + point.Y, spawn.Z + point.Z);
        }
        private void SwimToLapPoint()
        {
            // The raid may have drawn him away from the lake, so he finds his way back to it first. Nothing stands in it.
            if (_lapPoint == ToSpawn)
                Body.PathTo(LapPoint(), CirclingSpeed);
            else
                Body.WalkTo(LapPoint(), CirclingSpeed);
        }
        private int CircleTheLake(ECSGameTimer timer)
        {
            // Removed from the world, or back in it with another brain: this lap is over.
            if (Body?.IsAlive != true || Body.Brain != this || !IsCircling)
                return 0;
            if (GameLoop.GameLoopTime >= _lapLimit)
            {
                // He could not finish his lap. He must not stay where nobody reaches him.
                Body.StopMoving();
                Body.MoveInRegion(Body.CurrentRegionID, Body.SpawnPoint.X, Body.SpawnPoint.Y, Body.SpawnPoint.Z, Body.SpawnHeading);
                EndPanic();
                return 0;
            }
            // He turns a little before each point, so he does not stop at it.
            if (!Body.IsWithinRadius(LapPoint(), 90))
            {
                if (!Body.IsMoving)
                    SwimToLapPoint();
                return CirclingCheckMilliseconds;
            }
            if (_lapPoint == Lap.Length - 1)
            {
                EndPanic();
                return 0;
            }
            _lapPoint++;
            SwimToLapPoint();
            return CirclingCheckMilliseconds;
        }
        private void EndPanic()
        {
            IsCircling = false;
            _nextPanic = GameLoop.GameLoopTime + FightMilliseconds;
            Body.FixedSpeed = false;
            if (NpcTemplateMgr.GetTemplate(60160317) is { } npcTemplate)
                Body.MaxSpeedBase = npcTemplate.MaxSpeed;
        }
        public override void Think()
        {
            if (Body.IsAlive && !IsCircling && HasAggro && Body.HealthPercent <= PanicHealthPercent && GameLoop.GameLoopTime >= _nextPanic)
                StartPanic();

            if (Body.IsAlive)
            {
                Point3D nopass = new Point3D(37653, 52843, 10758);//you shall not pass!
                foreach (GameLiving player in EncounterTargets.InRadius(Body, 10000, bots: EncounterTargets.DisplacesBots(Body)))
                {
                    if(player != null)
                    {
                        if(player.IsAlive && EncounterTargets.NotGm(player))
                        {
                            if (player.IsWithinRadius(nopass, 1000))
                            { 
                                if (EpicEncounterMechanics.AllowDisplacementFor(Body)) EncounterDisplacement.Move(player, Body.CurrentRegionID, 40067, 50494, 11708, 1066, DisplacementKind.Barrier, Body);
                                EncounterTargets.Tell(player, "The strong current of the waterfall pushes you behind", eChatType.CT_Broadcast, eChatLoc.CL_ChatWindow);
                            }
                        }
                    }
                }
            }
            if (Body.InCombatInLast(65 * 1000) == false && this.Body.InCombatInLast(70 * 1000))
            {
                Body.Health = Body.MaxHealth;
                _nextPanic = 0;
                INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60160317);
                Body.MaxSpeedBase = npcTemplate.MaxSpeed;
            }
            if (IsCircling)
                return;
            if (Body.IsOutOfTetherRange && Body.TargetObject != null)
            {
                Point3D spawn = new Point3D(Body.SpawnPoint.X, Body.SpawnPoint.Y, Body.SpawnPoint.Z);
                GameLiving target = Body.TargetObject as GameLiving;
                INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60160317);
                if (target != null)
                {
                    if (!target.IsWithinRadius(spawn, Body.TetherRange))
                    {
                        Body.MaxSpeedBase = 0;
                    }
                    else
                        Body.MaxSpeedBase = npcTemplate.MaxSpeed;
                }
            }
            base.Think();
        }
    }
}
