using System;
using System.Collections.Generic;
using System.Threading;
using DOL.GS.ServerProperties;

namespace DOL.GS
{
    public class AttackerTracker
    {
        private readonly GameLiving _owner;
        private readonly AttackerCheckTimer _attackerCheckTimer;
        private readonly Lock _lock = new();

        private readonly Dictionary<GameLiving, AttackerInfo> _attackers = new();
        private int _meleeAttackerCount;

        private GameLiving _lastInterrupter;
        private long _interruptExpireTime;
        private long _selfInterruptExpireTime;

        public int Count
        {
            get
            {
                lock (_lock)
                {
                    return _attackers.Count;
                }
            }
        }

        public int MeleeCount => Volatile.Read(ref _meleeAttackerCount);

        public ICollection<GameLiving> Attackers
        {
            get
            {
                List<GameLiving> result = GameLoop.GetListForTick<GameLiving>();

                lock (_lock)
                {
                    result.EnsureCapacity(_attackers.Count);

                    foreach (GameLiving key in _attackers.Keys)
                        result.Add(key);
                }

                return result;
            }
        }

        public AttackerTracker(GameLiving owner)
        {
            ArgumentNullException.ThrowIfNull(owner);

            _owner = owner;
            _attackerCheckTimer = AttackerCheckTimer.Create(this);
        }

        public void AddOrUpdate(GameLiving attacker, bool isMelee, long expireTime)
        {
            ArgumentNullException.ThrowIfNull(attacker);

            if (attacker == _owner)
                return;

            AttackerInfo attackerInfo = new(isMelee, expireTime);

            lock (_lock)
            {
                if (_attackers.TryGetValue(attacker, out AttackerInfo existing))
                {
                    _attackers[attacker] = attackerInfo;

                    if (existing.IsMelee != isMelee)
                    {
                        if (isMelee)
                            _meleeAttackerCount++;
                        else
                            _meleeAttackerCount--;
                    }
                }
                else
                {
                    _attackers.Add(attacker, attackerInfo);
                    _attackerCheckTimer.WakeUp();

                    if (isMelee)
                        _meleeAttackerCount++;
                }
            }
        }

        public bool ContainsAttacker(GameLiving attacker)
        {
            ArgumentNullException.ThrowIfNull(attacker);

            lock (_lock)
            {
                return _attackers.ContainsKey(attacker);
            }
        }

        public void SetInterrupt(GameLiving interrupter, long expireTime)
        {
            ArgumentNullException.ThrowIfNull(interrupter);

            lock (_lock)
            {
                // Don't update the interrupt expire time if it's earlier than the current one.
                if (_interruptExpireTime >= expireTime)
                    return;

                _lastInterrupter = interrupter;
                _interruptExpireTime = expireTime;
                _attackerCheckTimer.WakeUp();
            }
        }

        public void SetSelfInterrupt(long expireTime)
        {
            lock (_lock)
            {
                _selfInterruptExpireTime = expireTime;
            }
        }

        public bool IsInterrupted(out GameLiving lastInterrupter)
        {
            lastInterrupter = null;

            lock (_lock)
            {
                if (_interruptExpireTime > GameLoop.GameLoopTime)
                {
                    lastInterrupter = _lastInterrupter;
                    return true;
                }
            }

            return false;
        }

        public bool IsSelfInterrupted()
        {
            return Volatile.Read(ref _selfInterruptExpireTime) > GameLoop.GameLoopTime;
        }

        public bool IsInterruptedOrSelfInterrupted()
        {
            return IsInterrupted(out _) || IsSelfInterrupted();
        }

        public long GetInterruptRemainingDuration()
        {
            // If HARD_INTERRUPT_ON_ATTACKED is true, there is no distinction between _selfInterruptTime and _interruptTime.
            long interruptTime = Properties.HARD_INTERRUPT_ON_ATTACKED ?
                Math.Max(Volatile.Read(ref _selfInterruptExpireTime), Volatile.Read(ref _interruptExpireTime)) :
                Volatile.Read(ref _selfInterruptExpireTime);
            return Math.Max(0, interruptTime - GameLoop.GameLoopTime);
        }

        public void Clear()
        {
            lock (_lock)
            {
                _attackers.Clear();
                _meleeAttackerCount = 0;
                _lastInterrupter = null;
                _interruptExpireTime = 0;
                _selfInterruptExpireTime = 0;
                _attackerCheckTimer.Stop();
            }
        }

        private bool TryClearInterrupt()
        {
            lock (_lock)
            {
                if (_interruptExpireTime > GameLoop.GameLoopTime)
                    return false;

                _lastInterrupter = null;
            }

            return true;
        }

        /// <summary>A real player lowers an epic NPC's armor factor scaling this much.</summary>
        public const double PlayerArmorFactorStep = 0.04;
        /// <summary>A pet (up to the epic NPC's pet cap) lowers it this much.</summary>
        public const double PetArmorFactorStep = 0.01;
        /// <summary>It never drops below this.</summary>
        public const double ArmorFactorScalingFloor = 0.4;

        /// <summary>
        /// Offline DAoC: the share (0 to 1) of a player's armor drop that one gamebot (autonomous or companion) gives, and of
        /// the default-to-floor range that bots alone can take off. Owner, 2026-11-14: bots stand in for players, but at half
        /// strength, so a bot raid never turns an epic into a zerg fest. Server properties <c>epic_armor_counts_bots</c>
        /// (off: 0, the stock players-only rule) and <c>epic_armor_bot_strength_percent</c> (default 50).
        /// </summary>
        public static double BotArmorFactorShare()
        {
            if (!ServerProperties.Properties.EPIC_ARMOR_COUNTS_BOTS)
                return 0;

            int percent = ServerProperties.Properties.EPIC_ARMOR_BOT_STRENGTH_PERCENT;
            return Math.Clamp(percent, 0, 100) / 100.0;
        }

        /// <summary>
        /// The epic NPC armor factor scaling for a set of live attackers: real players -0.04 each, pets -0.01 each up to the
        /// pet cap, gamebots <see cref="BotArmorFactorShare"/> of a player's step each, and the bots' total drop capped at
        /// that share of the default-to-floor range (a GameEpicBoss: 1.6 to 1.0 at 50%); never below 0.4.
        /// </summary>
        public static double ScaledArmorFactor(double defaultFactor, int petCap, IEnumerable<GameLiving> attackers)
        {
            int players = 0, bots = 0, pets = 0;

            foreach (GameLiving attacker in attackers)
            {
                if (attacker is GamePlayer)
                    players++;
                else if (attacker is GameBot)
                    bots++;
                else if (attacker is GameSummonedPet && pets < petCap)
                    pets++;
            }

            return ScaledArmorFactor(defaultFactor, players, bots, pets, BotArmorFactorShare());
        }

        /// <summary>The armor factor scaling for these attacker counts (pure); see the overload above.</summary>
        public static double ScaledArmorFactor(double defaultFactor, int players, int bots, int pets, double botShare)
        {
            botShare = Math.Clamp(botShare, 0, 1);
            double botDrop = Math.Min(bots * PlayerArmorFactorStep * botShare,
                Math.Max(0, defaultFactor - ArmorFactorScalingFloor) * botShare);
            double factor = defaultFactor - players * PlayerArmorFactorStep - pets * PetArmorFactorStep - botDrop;
            return factor < ArmorFactorScalingFloor ? ArmorFactorScalingFloor : factor;
        }

        private readonly record struct AttackerInfo(bool IsMelee, long ExpireTime);

        private class StandardAttackerCheckTimer : AttackerCheckTimer
        {
            public StandardAttackerCheckTimer(AttackerTracker attackerTracker) : base(attackerTracker) { }

            protected override int OnTick(ECSGameTimer timer)
            {
                lock (_attackerTracker._lock)
                {
                    foreach (var pair in _attackerTracker._attackers)
                        TryRemoveAttacker(pair);

                    return base.OnTick(timer);
                }
            }
        }

        private class EpicNpcAttackerCheckTimer : AttackerCheckTimer
        {
            private IGameEpicNpc _epicNpc;

            public EpicNpcAttackerCheckTimer(AttackerTracker attackerTracker) : base(attackerTracker)
            {
                _epicNpc = attackerTracker._owner as IGameEpicNpc;
            }

            protected override int OnTick(ECSGameTimer timer)
            {
                // Update `ArmorFactorScalingFactor`.
                lock (_attackerTracker._lock)
                {
                    foreach (var pair in _attackerTracker._attackers)
                        TryRemoveAttacker(pair);

                    _epicNpc.ArmorFactorScalingFactor = ScaledArmorFactor(
                        _epicNpc.DefaultArmorFactorScalingFactor,
                        _epicNpc.ArmorFactorScalingFactorPetCap,
                        _attackerTracker._attackers.Keys);
                    return base.OnTick(timer);
                }
            }
        }

        private abstract class AttackerCheckTimer : ECSGameTimerWrapperBase
        {
            private const int CHECK_ATTACKERS_INTERVAL = 1000;

            protected readonly GameLiving _owner;
            protected readonly AttackerTracker _attackerTracker;

            public AttackerCheckTimer(AttackerTracker attackerTracker) : base(attackerTracker._owner)
            {
                _owner = attackerTracker._owner;
                _attackerTracker = attackerTracker;
                Interval = CHECK_ATTACKERS_INTERVAL;
            }

            public static AttackerCheckTimer Create(AttackerTracker attackerTracker)
            {
                if (attackerTracker._owner is IGameEpicNpc)
                    return new EpicNpcAttackerCheckTimer(attackerTracker);
                else
                    return new StandardAttackerCheckTimer(attackerTracker);
            }

            public void WakeUp()
            {
                if (IsAlive)
                    return;

                Start();
            }

            protected override int OnTick(ECSGameTimer timer)
            {
                return _attackerTracker.Count > 0 || !_attackerTracker.TryClearInterrupt() ? Interval : 0;
            }

            protected bool TryRemoveAttacker(KeyValuePair<GameLiving, AttackerInfo> pair)
            {
                AttackerInfo attackerInfo = pair.Value;

                if (attackerInfo.ExpireTime < GameLoop.GameLoopTime && _attackerTracker._attackers.Remove(pair.Key))
                {
                    if (attackerInfo.IsMelee)
                        _attackerTracker._meleeAttackerCount--;

                    return true;
                }

                return false;
            }
        }
    }
}
