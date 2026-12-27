using System;
using System.Collections.Generic;
using DOL.AI.Brain;
using DOL.Database;
using DOL.Events;
using DOL.GS;
using DOL.GS.PacketHandler;

namespace DOL.GS
{
	public class SyssroRuthless : GameEpicBoss
	{
		public SyssroRuthless() : base() { }

		[ScriptLoadedEvent]
		public static void ScriptLoaded(DOLEvent e, object sender, EventArgs args)
		{
			if (log.IsInfoEnabled)
				log.Info("Sys'sro the Ruthless Initializing...");
		}
		public override int GetResist(eDamageType damageType)
		{
			switch (damageType)
			{
				case eDamageType.Slash: return 20; // dmg reduction for melee dmg
				case eDamageType.Crush: return 20; // dmg reduction for melee dmg
				case eDamageType.Thrust: return 20; // dmg reduction for melee dmg
				default: return 30; // dmg reduction for rest resists
			}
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
		public override int MaxHealth
		{
			get { return 30000; }
		}

		public override int MeleeAttackRange => 350;
		public override bool HasAbility(string keyName)
		{
			if (IsAlive && keyName == GS.Abilities.CCImmunity)
				return true;
			return base.HasAbility(keyName);
		}
        public override void ProcessDeath(GameObject killer)
        {
			foreach(GameNPC npc in WorldMgr.GetNPCsFromRegion(CurrentRegionID))
            {
				if(npc != null)
                {
					if(npc.IsAlive && npc.Brain is PitMonsterBrain)
                    {
						npc.Die(npc);
                    }
                }
            }
            base.ProcessDeath(killer);
        }
        public override bool AddToWorld()
		{
			INpcTemplate npcTemplate = NpcTemplateMgr.GetTemplate(60166729);
			LoadTemplate(npcTemplate);
			RespawnInterval = ServerProperties.Properties.SET_EPIC_GAME_ENCOUNTER_RESPAWNINTERVAL * 60000;//1min is 60000 miliseconds
			Faction = FactionMgr.GetFactionByID(11);
			CreatePitMonsters();
			SyssroRuthlessBrain sbrain = new SyssroRuthlessBrain();
			SetOwnBrain(sbrain);
			LoadedFromScript = false;//load from database
			SaveIntoDatabase();
			base.AddToWorld();
			return true;
		}
		private List<PitMonster> _pitMonsters = [];

		#region Pit Monster location
		private static readonly (int X, int Y, int Z, ushort Heading)[] PitMonsterSpawns =
		[
			(41375, 40134, 7726, 2600),
			(41484, 40198, 7725, 1818),
			(41695, 40142, 7730, 1287),
			(41916, 40469, 7724, 347),
			(41995, 40874, 7726, 2754),
			(41780, 41185, 7727, 48),
			(41488, 41402, 7736, 1438),
			(41261, 41246, 7728, 3480),
			(41001, 40966, 7727, 2868),
			(40978, 40538, 7727, 3357),
			(41335, 40736, 7707, 2775),
			(41712, 40832, 7712, 1342),
			(41564, 40489, 7711, 107),
			(41481, 41083, 7719, 1829),
			(41490, 40758, 7701, 1979)
		];
		#endregion

		public void CreatePitMonsters()
        {
			// One that left without dying must not keep the pit empty.
			if (_pitMonsters.Exists(monster => monster.IsAlive && monster.ObjectState == eObjectState.Active))
				return;
			List<PitMonster> monsters = [];
			foreach (var (x, y, z, heading) in PitMonsterSpawns)
			{
				PitMonster Add = new PitMonster();
				Add.X = x;
				Add.Y = y;
				Add.Z = z;
				Add.CurrentRegion = CurrentRegion;
				Add.Heading = heading;
				Add.AddToWorld();
				monsters.Add(Add);
			}
			_pitMonsters = monsters;
        }
	}
}
namespace DOL.AI.Brain
{
	public class SyssroRuthlessBrain : StandardMobBrain
	{
		private static readonly Logging.Logger log = Logging.LoggerManager.Create(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
		public SyssroRuthlessBrain() : base()
		{
			AggroLevel = 100;
			AggroRange = 400;
			ThinkInterval = 1500;
		}
		public GameLiving randomtarget = null;
		public GameLiving RandomTarget
		{
			get { return randomtarget; }
			set { randomtarget = value; }
		}
		public bool IsTargetPicked = false;
		public bool IsPulled = false;
		List<GameLiving> Port_Enemys = new List<GameLiving>();
		public int ThrowPlayer(ECSGameTimer timer)
		{
			if (Body.IsAlive)
			{
				foreach (GameLiving player in EncounterTargets.InRadius(Body, 2500, bots: EncounterTargets.DisplacesBots(Body)))
				{
					if (player != null)
					{
						if (player.IsAlive && EncounterTargets.NotGm(player))
						{
							if (!Port_Enemys.Contains(player))
							{
								if (player != Body.TargetObject)
								{
									Port_Enemys.Add(player);
								}
							}
						}
					}
				}
				// Who died or left since is no pick: a player would be pulled back here from another region.
				Port_Enemys.RemoveAll(p => p?.IsAlive != true || p.CurrentRegion != Body.CurrentRegion);
				if (Port_Enemys.Count > 0)
				{
					GameLiving Target = Port_Enemys[Util.Random(0, Port_Enemys.Count - 1)];
					RandomTarget = Target;
					if (RandomTarget.IsAlive && RandomTarget != null)
					{
						EncounterDisplacement.Move(RandomTarget, 50, 41489, 40699, 8145, 2096, DisplacementKind.Throw, Body);
						Port_Enemys.Remove(RandomTarget);
					}
				}
				// Also with nobody to throw, or he would throw nobody for the rest of the fight.
				RandomTarget = null;//reset random target to null
				IsTargetPicked = false;
			}
			return 0;
		}
		public override void Think()
		{
			if (!CheckProximityAggro() && EpicEncounterMechanics.FightIsOver(Body))
			{
				//set state to RETURN TO SPAWN
				FSM.SetCurrentState(eFSMStateType.RETURN_TO_SPAWN);
				Body.Health = Body.MaxHealth;
				IsTargetPicked = false;
				IsPulled = false;
				RandomTarget = null;
			}
			if (HasAggro && Body.TargetObject != null)
			{
				if (IsTargetPicked == false)
                {
					new ECSGameTimer(Body, new ECSGameTimer.ECSTimerCallback(ThrowPlayer), Util.Random(10000, 15000));//timer to port and pick player
					IsTargetPicked = true;
                }
				if (IsPulled == false)
				{
					foreach (GameNPC npc in WorldMgr.GetNPCsFromRegion(Body.CurrentRegionID))
					{
						if (npc != null)
						{
							if (npc.IsAlive && npc.PackageID == "SyssroBaf")
							{
								AddAggroListTo(npc.Brain as StandardMobBrain); // add to aggro mobs with IssordenBaf PackageID
							}
						}
					}
					IsPulled = true;
				}
			}
			base.Think();
		}
	}
}
//////////////////////////////////////////////////////////////////////Pit snare mobs//////////////////////////////////////
namespace DOL.GS
{
	public class PitMonster : GameNPC
	{
		public PitMonster() : base() { }
		public override void TakeDamage(GameObject source, eDamageType damageType, int damageAmount, int criticalAmount)
		{
			if (NamedMobDamage.CountsAsAttacker(source))
			{
				if (damageType == eDamageType.Body || damageType == eDamageType.Cold ||
					damageType == eDamageType.Energy || damageType == eDamageType.Heat
					|| damageType == eDamageType.Matter || damageType == eDamageType.Spirit ||
					damageType == eDamageType.Crush || damageType == eDamageType.Thrust
					|| damageType == eDamageType.Slash)
				{
					GamePlayer truc;
					if (source is GamePlayer)
						truc = (source as GamePlayer);
					else
						truc = (source as GameSummonedPet)?.Owner as GamePlayer;
					if (truc != null)
						truc.Out.SendMessage(Name + " is immune to any damage!", eChatType.CT_System,
							eChatLoc.CL_ChatWindow);
					base.TakeDamage(source, damageType, 0, 0);
					return;
				}
				else
				{
					base.TakeDamage(source, damageType, damageAmount, criticalAmount);
				}
			}
		}
		public override double GetArmorAF(eArmorSlot slot)
		{
			return 1000;
		}
		public override double GetArmorAbsorb(eArmorSlot slot)
		{
			// 85% ABS is cap.
			return 0.85;
		}
		public override int MaxHealth
		{
			get { return 5000; }
		}
		public override void OnAttackEnemy(AttackData ad) //on enemy actions
		{
			if (ad != null && (ad.AttackResult == eAttackResult.HitUnstyled || ad.AttackResult == eAttackResult.HitStyle))
			{
				CastSpell(Snare, SkillBase.GetSpellLine(GlobalSpellsLines.Mob_Spells));
			}
			base.OnAttackEnemy(ad);
		}
        public override bool AddToWorld()
		{
			Model = 823;
			Name = "Sys'sro's Pit Monster";
			Size = 37;
			Level = (byte)Util.Random(60, 65);
			Strength = 80;
			Dexterity = 200;
			Constitution = 100;
			Quickness = 130;
			MaxSpeedBase = 0;
			Faction = FactionMgr.GetFactionByID(11);
			RespawnInterval = -1;
			PitMonsterBrain sbrain = new PitMonsterBrain();
			SetOwnBrain(sbrain);
			LoadedFromScript = true;
			base.AddToWorld();
			return true;
		}
		private Spell m_Snare;

		private Spell Snare
		{
			get
			{
				if (m_Snare == null)
				{
					DbSpell spell = new DbSpell();
					spell.AllowAdd = false;
					spell.CastTime = 0;
					spell.RecastDelay = 2;
					spell.ClientEffect = 2135;
					spell.Icon = 2135;
					spell.TooltipId = 2135;
					spell.Name = "Beast Snare";
					spell.Value = 60;
					spell.Duration = 30;
					spell.Range = 350;
					spell.SpellID = 11801;
					spell.Target = eSpellTarget.ENEMY.ToString();
					spell.Type = eSpellType.StyleSpeedDecrease.ToString();
					spell.Uninterruptible = true;
					spell.MoveCast = true;
					spell.DamageType = (int)eDamageType.Body;
					m_Snare = new Spell(spell, 70);
				}
				return m_Snare;
			}
		}
	}
}
namespace DOL.AI.Brain
{
	public class PitMonsterBrain : StandardMobBrain
	{
		public PitMonsterBrain()
			: base()
		{
			AggroLevel = 100;
			AggroRange = 0;
			ThinkInterval = 1500;
		}
		public override void Think()
		{
			foreach (GameLiving player in EncounterTargets.InRadius(Body, (ushort)Body.attackComponent.AttackRange))
            {
				if(player != null)
                {
					if(player.IsAlive && EncounterTargets.NotGm(player) && !IsInAggroList(player))
						AddToAggroList(player, 200);
                }
				if(player == null || !player.IsAlive)
                {
					ClearAggroList();
                }
            }
			base.Think();
		}
	}
}
