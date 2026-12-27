using System;
using DOL.AI.Brain;
using DOL.Events;
using DOL.GS;
using DOL.Database;
using DOL.GS.Movement;
using DOL.GS.ServerProperties;

//Mob with packageid="HostBaf" in same region as bosss will come if he is pulled/aggroed
//Make sure to add that packageid to Host rooms, unless it will not bring a friends!
//DO NOT REMOVE Host Initializator from ingame or encounter will  not work!
//Eight copies patrol the tower and a random one is the real Host: his death kills the other seven.
namespace DOL.GS
{
    public class HostInitializator : GameNPC
    {
        public HostInitializator() : base()
        {
        }

        #region Initializator Timer Cycle + SpawnHostCopy

        public void StartTimer()
        {
            ECSGameTimer myTimer = new(this, DisplayTimeEvent);
            myTimer.Start();
        }

        public int DisplayTimeEvent(ECSGameTimer timer)
        {
            if (!IsAlive)
                return 0;

            DoStuff();
            return 10000;
        }

        public const int HOST_COUNT = 8;

        private Host[] _hosts = [];
        private long _nextSpawnTime;

        public void DoStuff()
        {
            if (_hosts.Length > 0)
            {
                // Ask the Hosts themselves: a count goes wrong when one leaves the world without dying.
                foreach (Host host in _hosts)
                {
                    if (host.IsAlive)
                        return;
                }

                _hosts = [];
                _nextSpawnTime = GameLoop.GameLoopTime + Properties.SET_SI_EPIC_ENCOUNTER_RESPAWNINTERVAL * 60000L; //1min is 60000miliseconds
                return;
            }

            if (GameServiceUtils.ShouldTick(_nextSpawnTime))
                SpawnHostCopy();
        }

        public void SpawnHostCopy()
        {
            Host[] hosts = new Host[HOST_COUNT];
            int realHost = Util.Random(HOST_COUNT - 1);

            for (int i = 0; i < hosts.Length; i++)
            {
                Host Add = new Host();
                Add.X = this.X;
                Add.Y = this.Y;
                Add.Z = this.Z;
                Add.CurrentRegion = this.CurrentRegion;
                Add.Heading = this.Heading;
                Add.IsRealHost = i == realHost;
                hosts[i] = Add;
            }

            foreach (Host host in hosts)
            {
                host.Siblings = hosts;
                host.AddToWorld();
            }

            _hosts = hosts;
        }

        #endregion

        #region AddToWorld + ScriptLoaded

        public override bool AddToWorld()
        {
            StartTimer();
            HIBrain hi = new HIBrain();
            SetOwnBrain(hi);
            base.AddToWorld();
            return true;
        }

        [ScriptLoadedEvent]
        public static void ScriptLoaded(DOLEvent e, object sender, EventArgs args)
        {
            GameNPC[] npcs;
            npcs = WorldMgr.GetNPCsByNameFromRegion("Host Initializator", 60, (eRealm)0);
            if (npcs.Length == 0)
            {
                log.Warn("Host Initializator not found, creating it...");

                log.Warn("Initializing Host Initializator...");
                HostInitializator CO = new HostInitializator();
                CO.Name = "Host Initializator";
                CO.GuildName = "DO NOT REMOVE!";
                CO.RespawnInterval = 5000;
                CO.Model = 665;
                CO.Realm = 0;
                CO.Level = 50;
                CO.Size = 50;
                CO.CurrentRegionID = 60; //caer sidi
                CO.Flags ^= eFlags.CANTTARGET;
                CO.Flags ^= eFlags.FLYING;
                CO.Flags ^= eFlags.DONTSHOWNAME;
                CO.Flags ^= eFlags.PEACE;
                CO.Faction = FactionMgr.GetFactionByID(64);
                CO.X = 26995;
                CO.Y = 29733;
                CO.Z = 17871;
                HIBrain ubrain = new HIBrain();
                CO.SetOwnBrain(ubrain);
                CO.AddToWorld();
                CO.SaveIntoDatabase();
                CO.Brain.Start();
            }
            else
                log.Warn(
                    "Host Initializator exist ingame, remove it and restart server if you want to add by script code.");
        }

        #endregion
    }
}

namespace DOL.AI.Brain
{
    public class HIBrain : StandardMobBrain
    {
        private static readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public HIBrain()
            : base()
        {
            ThinkInterval = 2000;
        }

        public override void Think()
        {
            base.Think();
        }
    }
}

///////////////////////////////////////////////////Host Copy////////////////////////////////////
namespace DOL.GS
{
    public class Host : GameEpicBoss
    {
        public Host() : base()
        {
        }



        public override int MeleeAttackRange => 350;

        public override int GetResist(eDamageType damageType)
        {
            switch (damageType)
            {
                case eDamageType.Slash: return 40;// dmg reduction for melee dmg
                case eDamageType.Crush: return 40;// dmg reduction for melee dmg
                case eDamageType.Thrust: return 40;// dmg reduction for melee dmg
                default: return 50;// dmg reduction for rest resists
            }
        }
        public override int MaxHealth
        {
            get { return 30000; }
        }
        public override double GetArmorAF(eArmorSlot slot)
        {
            return 250;
        }
        public override double GetArmorAbsorb(eArmorSlot slot)
        {
            // 85% ABS is cap.
            return 0.20;
        }

        public override void ProcessDeath(GameObject killer)
        {
            if (IsRealHost)
            {
                foreach (Host sibling in Siblings)
                {
                    if (sibling != this && sibling.IsAlive)
                        sibling.Die(killer); //kill rest of copies if real one dies
                }
            }

            base.ProcessDeath(killer);
        }

        public override void ReturnToSpawnPoint(short speed)
        {
            return;
        }
        /// <summary>He is the one whose death kills the others.</summary>
        public bool IsRealHost { get; set; }
        /// <summary>All the Hosts he came with, himself included.</summary>
        public Host[] Siblings { get; set; } = [];

        /// <summary>He walks his patrol at this speed.</summary>
        public const short PATROL_SPEED = 100;

        /// <summary>
        /// His patrol through the tower (OpenDAoC-Core cadc7b8c0, the points of the old HostPath's 52 WalkTo stages): from his
        /// spawn on the 3rd floor around it, down the stairs to the 2nd, around it, down to the 1st, around it, then all the
        /// way back up, round and round. Every copy walks its own chain of it (EpicEncounterTactics.HostPatrol predicts it).
        /// </summary>
        public static readonly (int X, int Y, int Z)[] PatrolPoints =
        [
            (26995, 29733, 17871),
            (26749, 29730, 17871),
            (26180, 30241, 17871),
            (25743, 30447, 17861),
            (25154, 30151, 17861),
            (24901, 29673, 17861),
            (25376, 29310, 17861),
            (25360, 29635, 17866),
            (25608, 29967, 17702),
            (25984, 29902, 17534),
            (26121, 29617, 17405),
            (25889, 29309, 17251),
            (25453, 29390, 17051),
            (25372, 29775, 16897),
            (25946, 29958, 16638),
            (26116, 29523, 16495),
            (26106, 29305, 16495),
            (25061, 29335, 16495),
            (25046, 30229, 16495),
            (25686, 30428, 16495),
            (26832, 29793, 16495),
            (25718, 29012, 16495),
            (25358, 29563, 16495),
            (25426, 29842, 16406),
            (25842, 29983, 16223),
            (26129, 29643, 16039),
            (25714, 29267, 15796),
            (25345, 29587, 15588),
            (25711, 29995, 15357),
            (26123, 29645, 15122),
            (25796, 28979, 15120),
            (24729, 29725, 15119),
            (25695, 30592, 15119),
            (26792, 29721, 15119),
            (26102, 29302, 15120),
            (26085, 29802, 15192),
            (25487, 29903, 15457),
            (25370, 29483, 15625),
            (25873, 29309, 15872),
            (26103, 29695, 16058),
            (25693, 29975, 16284),
            (25352, 29538, 16495),
            (25775, 29107, 16495),
            (26114, 29597, 16495),
            (25730, 29985, 16722),
            (25368, 29610, 16957),
            (25705, 29283, 17169),
            (26109, 29587, 17393),
            (25759, 30023, 17632),
            (25359, 29578, 17871),
            (25809, 29142, 17871),
            (26344, 29391, 17871)
        ];

        public override bool AddToWorld()
        {
            Model = 26;
            MeleeDamageType = eDamageType.Crush;
            Name = "Host";
            PackageID = IsRealHost ? "HostReal" : "HostCopy";
            RespawnInterval = -1;
            TetherRange = 0;
            Size = 60;
            Level = 79;
            MaxSpeedBase = 300;
            Flags = eFlags.GHOST;

            Faction = FactionMgr.GetFactionByID(64);
            BodyType = 6;
            Realm = eRealm.None;

            Strength = 5;
            Dexterity = 200;
            Constitution = 100;
            Quickness = 125;
            Piety = 220;
            Intelligence = 220;
            Empathy = 200;

            SetScriptedPath(MovementMgr.CreatePath(EPathType.Loop, PATROL_SPEED, PatrolPoints));

            HostBrain adds = new HostBrain();
            SetOwnBrain(adds);
            base.AddToWorld();
            return true;
        }
    }
}

namespace DOL.AI.Brain
{
    public class HostBrain : StandardMobBrain
    {
        private static readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public HostBrain()
            : base()
        {
            AggroLevel = 100;
            AggroRange = 400;
            ThinkInterval = 2500;
        }
        private bool _pulledFriends;

        public override void Think()
        {
            if (!CheckProximityAggro() && DOL.GS.EpicEncounterMechanics.FightIsOver(Body))
            {
                _pulledFriends = false;
                Body.Health = Body.MaxHealth;
            }
            if (Body.IsMoving)
            {
                foreach (GameLiving player in EncounterTargets.InRadius(Body, (ushort)AggroRange))
                {
                    if (player != null)
                    {
                        if (player.IsAlive && EncounterTargets.NotGm(player) && !IsInAggroList(player))
                            AddToAggroList(player, 10);
                    }
                }
            }
            if (HasAggro && Body.TargetObject != null && !_pulledFriends)
            {
                _pulledFriends = true;
                PullRegionFriends();
            }
            // Out of a fight each copy walks his loop (Host.PatrolPoints): the brain's patrol state, not a chain of WalkTo
            // stages (OpenDAoC-Core cadc7b8c0).
            base.Think();
        }

        /// <summary>The other Hosts and the mobs linked to them can be on any floor, so they are called from the whole region.
        /// Each gets everyone this Host fights, also one that already fights somebody.</summary>
        private void PullRegionFriends()
        {
            foreach (GameNPC npc in WorldMgr.GetNPCsFromRegion(Body.CurrentRegionID))
            {
                if (npc == null || npc == Body || !npc.IsAlive || npc.Brain is not StandardMobBrain friend)
                    continue;

                if (friend is HostBrain || npc.PackageID == "HostBaf")
                    AddAggroListTo(friend);
            }
        }
    }
}
