using System;
using System.Collections.Generic;
using DOL.AI.Brain;
using DOL.Database;
using DOL.Events;
using DOL.GS;
using DOL.GS.Movement;
using DOL.GS.Scripts;

namespace DOL.GS.Scripts
{
    public class SkeletalSacristan : GameEpicBoss
    {
        /// <summary>A player's normal run speed: he can be kept up with, but only just.</summary>
        public const short PATROL_SPEED = 191;

        /// <summary>He runs until he has not been hit for this long, then the fight is over.</summary>
        public const int FIGHT_MILLISECONDS = 60 * 1000;

        /// <summary>His loop round the corridor. His spawn lies on the way to the sixth point.</summary>
        public static readonly (int X, int Y, int Z)[] PatrolPoints =
        [
            (31826, 32256, 16750),
            (32846, 32250, 16750),
            (35357, 32243, 16494),
            (35408, 35788, 16494),
            (33112, 35808, 16750),
            (30259, 35800, 16750),
            (30238, 32269, 16750)
        ];

        /// <summary>The point he runs to first when he is attacked at his spawn (an index of PatrolPoints).</summary>
        public const int FIRST_PATROL_POINT = 5;

        public override int GetResist(eDamageType damageType)
        {
            switch (damageType)
            {
                case eDamageType.Slash: return 40;// dmg reduction for melee dmg
                case eDamageType.Crush: return 40;// dmg reduction for melee dmg
                case eDamageType.Thrust: return 40;// dmg reduction for melee dmg
                // dmg reduction for rest resists (was 70; goal 3 tuning 2026-10-07, see the walk speed below). The original 70
                // is behind EpicEncounterMechanics.AllowSacristanPatrol.
                default: return EpicEncounterMechanics.AllowSacristanPatrol ? 70 : 55;
            }
        }
        public override int MaxHealth
        {
            get { return 100000; }
        }
        

        public override bool HasAbility(string keyName)
        {         
            if (IsAlive && keyName == "CCImmunity")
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
        public override bool AddToWorld()
		{
			Model = 916;
			Name = "Skeletal Sacristan";
			Size = 85;
			Level = 77;
			Gender = eGender.Neutral;
			BodyType = 11; // undead
			TetherRange = 0;
			RoamingRange = 0;
            RespawnInterval = ServerProperties.Properties.SET_SI_EPIC_ENCOUNTER_RESPAWNINTERVAL * 60000; //1min is 60000 miliseconds

            INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60166180);
			LoadTemplate(npcTemplate);
			SkeletalSacristanBrain sBrain = new SkeletalSacristanBrain();
			SetOwnBrain(sBrain);
			// Only his death forgets the loop. Taken out of the world while he ran, he would come back running, with nobody near.
			CurrentPathPoint = null;
			base.AddToWorld();
            SaveIntoDatabase();
            LoadedFromScript = false;
			return true;
		}
	    [ScriptLoadedEvent]
		public static void ScriptLoaded(DOLEvent e, object sender, EventArgs args)
		{
			if (log.IsInfoEnabled)
				log.Info("Skeletal Sacristan NPC Initializing...");
		}

        public override void ReturnToSpawnPoint(short speed)
        {
            // With the original patrol he goes home once the fight is over, and waits there.
            if (IsAlive && (!EpicEncounterMechanics.AllowSacristanPatrol || InCombatInLast(FIGHT_MILLISECONDS)))
                return;
            base.ReturnToSpawnPoint(speed);
        }
        public override void StartAttack(GameObject target)
        {
        }
        public override bool IsVisibleToPlayers => true;
    }
    
}
namespace DOL.AI.Brain
{
	public class SkeletalSacristanBrain : StandardMobBrain
	{
        public SkeletalSacristanBrain()
        {
            foreach ((int x, int y, int z) in SkeletalSacristan.PatrolPoints)
                _roamingPathPoints.Add(new Point3D(x, y, z));
        }

        private List<Point3D> _roamingPathPoints = new List<Point3D>();
        private int _lastRoamIndex = 0;
        private bool _running;

        /// <summary>
        /// The original fight: he stands at his spawn until somebody attacks him, then runs his loop at a steady speed, with
        /// no stop at the corners, until the fight is over.
        /// </summary>
        private void ThinkOriginal()
        {
            if (Body.IsAlive && Body.InCombatInLast(SkeletalSacristan.FIGHT_MILLISECONDS))
            {
                // Only the aggro state may think while he runs: the idle state stops him and the patrol state turns him back
                // to the last corner.
                if (HasAggro)
                {
                    if (FSM.GetCurrentState() != FSM.GetState(eFSMStateType.AGGRO))
                        FSM.SetCurrentState(eFSMStateType.AGGRO);

                    base.Think();
                }

                if (!_running || !Body.IsMovingOnPath)
                    RunLoopFrom(_running ? PointAhead() : SkeletalSacristan.FIRST_PATROL_POINT);

                _running = true;
                return;
            }

            if (_running)
            {
                StopRunning();
                ClearAggroList();
                Body.Health = Body.MaxHealth;
            }

            base.Think();
        }

        /// <summary>Starts the loop at one of its points (an index of PatrolPoints).</summary>
        private void RunLoopFrom(int point)
        {
            var points = SkeletalSacristan.PatrolPoints;
            Body.MaxSpeedBase = SkeletalSacristan.PATROL_SPEED; // the first leg is run at this, whatever the path says
            Body.CurrentPathPoint = MovementMgr.CreatePath(EPathType.Loop, SkeletalSacristan.PATROL_SPEED, [.. points[point..], .. points[..point]]);
            Body.MoveOnPath(SkeletalSacristan.PATROL_SPEED);
        }

        /// <summary>The point he was running to when something stopped him, so that he never turns back.</summary>
        private int PointAhead()
        {
            PathPoint ahead = Body.CurrentPathPoint;
            int index = ahead == null ? -1 : Array.IndexOf(SkeletalSacristan.PatrolPoints, (ahead.X, ahead.Y, ahead.Z));
            return index < 0 ? SkeletalSacristan.FIRST_PATROL_POINT : index;
        }

        private void StopRunning()
        {
            _running = false;
            Body.StopMoving();
            Body.CurrentPathPoint = null; // with a path he would patrol it on his own
        }

        public override void Think()
		{
            if (EpicEncounterMechanics.AllowSacristanPatrol)
            {
                ThinkOriginal();
                return;
            }

            if (_running)
                StopRunning();

            if (Body.IsAlive)
            {
                if (Body.IsWithinRadius(_roamingPathPoints[_lastRoamIndex], 100))
                {
                    _lastRoamIndex++;
                }

                if(_lastRoamIndex >= _roamingPathPoints.Count)
                {
                    _lastRoamIndex = 0;
                    Body.ReturnToSpawnPoint(NpcMovementComponent.DEFAULT_WALK_SPEED);
                }
                else if (Body.InCombatInLast(10 * 1000))
                {
                    // Run 18 (2026-10-17, owner: change mechanics to suit bots): the raid chased him round his loop for
                    // 40 minutes without killing him; a 300-bot raid cannot keep up with a target that never stops. He
                    // now stands while he is being hit and walks on 10 s after the last blow (stats unchanged).
                    if (Body.IsMoving) Body.StopMoving();
                }
                else if(!Body.IsMoving)
                    // Goal 3 (owner permission to tune epic bosses, 2026-10-07): he walked his loop at 195-250, faster than
                    // a raid runs (~191), so most of a 300-bot raid could never keep up (Caer Sidi run: 86% -> 60% in 15
                    // minutes with 80+ bots idle and re-called). A walk the raid can follow keeps the chase. The original loop
                    // (never stopping) is behind EpicEncounterMechanics.AllowSacristanPatrol.
                    Body.WalkTo(_roamingPathPoints[_lastRoamIndex], (short)Util.Random(130, 160));
            }

            if (Body.InCombatInLast(60 * 1000) == false && Body.InCombatInLast(65 * 1000))
            {
                ClearAggroList();
                Body.Health = Body.MaxHealth;
            }
            base.Think();
		}
		
	}
}
