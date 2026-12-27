using System;
using System.Collections.Generic;
using System.Threading;

namespace DOL.GS
{
    /// <summary>
    /// The damage type one Silencer is immune to. He is immune to at most one type at a time. Hit with another type while he
    /// is ready, he announces it, and a moment later his immunity moves to that type. Hits come from many threads at once,
    /// so every member takes the lock.
    /// </summary>
    public sealed class SilencerAdaptation
    {
        /// <summary>From the announcement to the moment he is immune to the new type.</summary>
        public const int AnnounceMilliseconds = 3000;
        /// <summary>Up to this many different attackers he needs the full time before he can change again...</summary>
        public const int FewAttackers = 8;
        /// <summary>...and from this many on the shortest.</summary>
        public const int ManyAttackers = 40;
        /// <summary>The shortest time, in percent of the full time.</summary>
        public const int ShortestPercent = 30;

        private readonly Lock _lock = new();
        private readonly HashSet<GameObject> _attackers = [];
        private eDamageType? _immune;
        private eDamageType? _announced;
        private long _announcedLandsAt;
        private long? _changedAt;

        /// <summary>How long he must wait after a change: it falls evenly from the full time to the shortest.</summary>
        public static int ChangeMilliseconds(int seconds, int attackers)
        {
            double crowd = Math.Clamp((attackers - FewAttackers) / (double) (ManyAttackers - FewAttackers), 0, 1);
            return (int) (Math.Max(0, seconds) * 1000L * (100 - crowd * (100 - ShortestPercent)) / 100);
        }

        /// <summary>Natural, falling and GM damage are not weapons or spells: he never adapts to them.</summary>
        public static bool CanAdaptTo(eDamageType type) => Describe(type) != null;

        /// <summary>The type as his message names it ("slashing" attacks), or null when he can't adapt to it.</summary>
        public static string Describe(eDamageType type) => type switch
        {
            eDamageType.Slash => "slashing",
            eDamageType.Crush => "crushing",
            eDamageType.Thrust => "thrusting",
            eDamageType.Body => "body",
            eDamageType.Cold => "cold",
            eDamageType.Energy => "energy",
            eDamageType.Heat => "heat",
            eDamageType.Matter => "matter",
            eDamageType.Spirit => "spirit",
            _ => null
        };

        /// <summary>Counts <paramref name="attacker"/> and, when he is ready and not immune to <paramref name="type"/>,
        /// announces it. True when this hit is the one he answers.</summary>
        public bool Provoke(GameObject attacker, eDamageType type, long now, int seconds)
        {
            lock (_lock)
            {
                Land(now);
                _attackers.Add(attacker);

                if (_announced != null || _immune == type || !CanAdaptTo(type))
                    return false;

                if (_changedAt is long changed && now < changed + ChangeMilliseconds(seconds, _attackers.Count))
                    return false;

                _announced = type;
                _announcedLandsAt = now + AnnounceMilliseconds;
                return true;
            }
        }

        public bool IsImmuneTo(eDamageType type, long now)
        {
            lock (_lock)
            {
                Land(now);
                return _immune == type;
            }
        }

        /// <summary>He is immune to <paramref name="type"/>, or has announced it: a raider who knows the fight uses another.</summary>
        public bool WarnsOf(eDamageType type, long now)
        {
            lock (_lock)
            {
                Land(now);
                return _immune == type || _announced == type;
            }
        }

        public int AttackerCount
        {
            get
            {
                lock (_lock)
                    return _attackers.Count;
            }
        }

        /// <summary>A new fight: no attackers, no immunity, ready to change.</summary>
        public void Reset()
        {
            lock (_lock)
            {
                _attackers.Clear();
                _immune = null;
                _announced = null;
                _changedAt = null;
            }
        }

        private void Land(long now)
        {
            if (_announced == null || now < _announcedLandsAt)
                return;

            _immune = _announced;
            _announced = null;
            _changedAt = _announcedLandsAt;
        }
    }
}
