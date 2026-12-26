using System;
using System.Collections.Generic;
using System.Text;
using DOL.AI.Brain;
using DOL.Events;
using DOL.GS;
using DOL.GS.Movement;

namespace DOL.AI
{
    /// <summary>
    /// This class is the base of all artificial intelligence in game objects
    /// </summary>
    public abstract class ABrain : IShardedServiceObject<ABrain>
    {
        public FSM FSM { get; set; }
        public ServiceObjectId ServiceObjectId { get; }
        public virtual GameNPC Body { get; set; }
        public virtual int ThinkInterval { get; set; } = 2500;
        public bool IsActive => Body != null && Body.IsAlive && Body.ObjectState is GameObject.eObjectState.Active &&
                                (Body is GameBot { IsAutonomousWorldBot: true } || AutonomousSummonActivity.IsVisibleOrAutonomousSummon(Body));
        public long NextThinkTick
        {
            get => ServiceObjectId.NextTickMs;
            set => ServiceObjectId.NextTickMs = value;
        }
        protected virtual int ThinkOffsetOnStart => Util.Random(750, 3000);

        public ABrain()
        {
            ServiceObjectId = ServiceObjectFactory.CreateId(this);
        }

        public void HandleCriticalServiceException(Exception exception, string serviceName)
        {
            ServiceObjectId.Unregister();
            Body?.HandleCriticalServiceException(exception, serviceName);
        }

        /// <summary>
        /// Returns the string representation of the ABrain
        /// </summary>
        /// <returns></returns>
        public override string ToString()
        {
            return new StringBuilder()
                .Append("body name='").Append(Body==null?"(null)":Body.Name)
                .Append("' (id=").Append(Body==null?"(null)":Body.ObjectID.ToString())
                .Append("), active=").Append(IsActive)
                .Append(", ThinkInterval=").Append(ThinkInterval)
                .ToString();
        }

        /// <summary>
        /// Starts the brain thinking
        /// </summary>
        /// <returns>true if started</returns>
        public virtual bool Start()
        {
            if (!ServiceObjectId.Register())
                return false;

            // Offset the first think tick by a random amount so that not too many are grouped in one server tick.
            // We also delay the first think tick a bit because clients tend to send positive LoS checks when they shouldn't.
            NextThinkTick = GameLoop.GameLoopTime + ThinkOffsetOnStart;
            return true;
        }

        /// <summary>
        /// Stops the brain thinking
        /// </summary>
        /// <returns>true if stopped</returns>
        /// <summary>
        /// Whether a stopping brain sends its body back to its spawn point. A dead bot stays where it died: its
        /// brain stops on death, and sending the corpse "home" moved every dead bot to its spawn point within
        /// milliseconds, so no player or bot could resurrect it (found in game by chris4aker's Social Expansion
        /// fork, 2026-10-17: the corpse moved 34 ms after death). The bot's own release moves it later.
        /// </summary>
        public static bool ShouldReturnToSpawnOnStop(bool isBot, bool botIntentionalWorldMove, bool alive,
            bool nearSpawn, bool active) =>
            !(isBot && botIntentionalWorldMove) && !(isBot && !alive) && !nearSpawn && !active;

        public virtual bool Stop()
        {
            if (!ServiceObjectId.Unregister())
                return false;

            // Without `IsActive` check, charming a NPC that's returning to spawn would teleport it.
            // GameObject.MoveTo temporarily makes an autonomous GameBot inactive
            // while changing regions. Returning it to spawn from inside that
            // transfer creates a nested MoveTo and must not happen.
            if (ShouldReturnToSpawnOnStop(Body is GameBot, (Body as GameBot)?.IsIntentionalWorldMove == true,
                    Body.IsAlive, Body.IsAtSpawn, IsActive))
                Body.MoveInRegion(Body.CurrentRegionID, Body.SpawnPoint.X, Body.SpawnPoint.Y, Body.SpawnPoint.Z, Body.SpawnHeading);

            FSM?.SetCurrentState(eFSMStateType.WAKING_UP);
            return true;
        }

        public GamePlayer GetLosChecker(GameObject target)
        {
            // Returns the GamePlayer that should perform LoS checks on behalf of this entity.

            if (target == null || target == Body)
                return null;

            GamePlayer losChecker = target as GamePlayer;

            if (CanReplyToLosCheckRequests(losChecker))
                return losChecker;

            // GameBot's own BotBrain implements IControlledBrain so it can use
            // the ordinary pet/group command surface.  That does not make the
            // playerbot itself a pet.  Resolving its casts and shots through the
            // human owner's client, or a bystander's, leaves autonomous and /spawn
            // list casters waiting on client LoS replies and lets repeated cast
            // attempts consume every AI turn.  Actual summoned pets still use
            // their controlling player's LoS proxy.
            if (Body is GameBot)
                return null;

            if (this is IControlledBrain controlledBrain)
            {
                losChecker = controlledBrain.GetPlayerOwner();

                if (CanReplyToLosCheckRequests(losChecker))
                    return losChecker;
            }

            List<GamePlayer> playersInRadius = Body.GetPlayersInRadius(WorldMgr.VISIBILITY_DISTANCE);

            if (playersInRadius.Count == 0)
                return null;

            int start = Util.Random(playersInRadius.Count - 1);

            for (int i = 0; i < playersInRadius.Count; i++)
            {
                GamePlayer player = playersInRadius[(start + i) % playersInRadius.Count];

                if (CanReplyToLosCheckRequests(player))
                    return player;
            }

            return null;

            static bool CanReplyToLosCheckRequests(GamePlayer player)
            {
                // Currently allows players with a soft linkdeath timer running.
                return player != null &&
                    player.ObjectState is GameObject.eObjectState.Active &&
                    player.Client.ClientState is GameClient.eClientState.Playing;
            }
        }

        public virtual bool OnPathPointReached(PathPoint pathPoint)
        {
            // Returns true if the NPC should stop moving.
            // The path won't be resumed automatically.
            return false;
        }

        /// <summary>
        /// Receives all messages of the body
        /// </summary>
        /// <param name="e">The event received</param>
        /// <param name="sender">The event sender</param>
        /// <param name="args">The event arguments</param>
        public virtual void Notify(DOLEvent e, object sender, EventArgs args) { }

        /// <summary>
        /// This method is called whenever the brain does some thinking
        /// </summary>
        public abstract void Think();
    }
}
