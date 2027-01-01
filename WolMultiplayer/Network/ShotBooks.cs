using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Which projectiles an enemy made in which of its states (EnemyShots.cs). Uses no Unity type.

    /// <summary>How far a shot is: made only, in the middle of its Start (the game announces it there), or past that.</summary>
    internal enum ShotStage { Unbegun, Beginning, Begun }

    /// <summary>
    /// The game announces a projectile only in its first frame (Projectile.Start). A blow or a death can come in between, and
    /// the shot was then counted to the wrong state: the host told one too few, and a guest took away a shot that flew on
    /// the host and could hurt it. So a shot is noted as it is made, and counted before anything changes.
    /// </summary>
    internal sealed class ShotBirths<T> where T : class
    {
        internal enum Told { Counted, Noted, Unseen }

        private readonly List<T> _noted = new List<T>();     // made, not counted yet
        private readonly HashSet<T> _counted = new HashSet<T>(); // counted, not announced yet
        private T? _beginning; // announced last, and its Start may still run

        internal void Made(T shot) => _noted.Add(shot);

        internal ShotStage StageOf(T shot) =>
            ReferenceEquals(shot, _beginning) ? ShotStage.Beginning
            : _counted.Contains(shot) || _noted.Contains(shot) ? ShotStage.Unbegun : ShotStage.Begun;

        /// <summary>No shot's Start runs at this moment.</summary>
        internal void NoneBegins() => _beginning = null;

        /// <summary>Counts what has been made. Before a state changes, and before a count is told or used.</summary>
        /// <param name="count">False: who made it is not known yet, so it waits for the announcement.</param>
        internal void Settle(Func<T, bool> count)
        {
            for (int i = 0; i < _noted.Count; i++)
            {
                var shot = _noted[i];
                if (!count(shot)) continue;
                _noted.RemoveAt(i--);
                _counted.Add(shot);
            }
        }

        /// <summary>The game announces it. Counted: nothing to do. Unseen: it was never noted as made.</summary>
        internal Told Announced(T shot)
        {
            _beginning = shot;
            return _counted.Remove(shot) ? Told.Counted : _noted.Remove(shot) ? Told.Noted : Told.Unseen;
        }

        /// <summary>Without those that the game has destroyed before it announced them, and the last one if it is gone.</summary>
        internal void LetGo(Func<T, bool> isGone)
        {
            _noted.RemoveAll(shot => isGone(shot));
            _counted.RemoveWhere(shot => isGone(shot));
            if (_beginning != null && isGone(_beginning)) _beginning = null;
        }

        internal void Clear()
        {
            _noted.Clear();
            _counted.Clear();
            _beginning = null;
        }
    }

    /// <summary>Who made a shot that does not say whose it is: the enemy whose attack was making shots at that moment.</summary>
    internal sealed class ShotMakers<TShot, TMaker> where TShot : class where TMaker : class
    {
        private const int Many = 64; // so many before those that have gone are forgotten

        private readonly Dictionary<TShot, TMaker> _makers = new Dictionary<TShot, TMaker>();
        private readonly Func<TShot, bool> _isGone;
        private TMaker? _now;
        private int _forgetAt = Many;

        internal ShotMakers(Func<TShot, bool> isGone) => _isGone = isGone;

        /// <summary>From now on this one makes what is made. Null: nobody that is known.</summary>
        internal void Begin(TMaker? maker) => _now = maker;

        internal void Made(TShot shot)
        {
            if (_now == null) return;
            if (_makers.Count >= _forgetAt) LetGo();
            _makers[shot] = _now;
        }

        /// <summary>Without the shots that are gone, and the makers that they name.</summary>
        internal void LetGo()
        {
            foreach (var one in new List<TShot>(_makers.Keys))
                if (_isGone(one)) _makers.Remove(one);
            _forgetAt = _makers.Count + Many;
        }

        internal TMaker? Of(TShot shot) => _makers.TryGetValue(shot, out var maker) ? maker : null;

        internal int Count => _makers.Count;

        internal void Clear()
        {
            _makers.Clear();
            _now = null;
            _forgetAt = Many;
        }
    }

    // An arrow that was made long before it flies is not in the count of shots made: the volley's steps say what has flown.
    internal static class VolleyLimit
    {
        /// <summary>Guest: whether the copy may let the next arrow fly. 0: the host's count is not known.</summary>
        internal static bool MayLetGo(int copySteps, int hostSteps) => hostSteps <= 0 || copySteps < hostSteps;

        /// <summary>
        /// Guest: whether the host's volley was cut short before its first shot. A blow or a death that speaks of the volley that still runs
        /// here says so by naming no step; about any other attack no step means that it is not counted.
        /// </summary>
        internal static bool EndedBeforeItsFirst(bool isAMagesVolley, int hostSteps) => isAMagesVolley && hostSteps == 0;
    }

    // The projectiles of an enemy's state, and of the state before it.
    internal struct ShotTally
    {
        internal byte Now, Before;

        /// <param name="ofTheStateBefore">Only announced, while its enemy is hit or dead: it was made before the blow.</param>
        internal void Add(bool ofTheStateBefore)
        {
            if (ofTheStateBefore) Up(ref Before);
            else Up(ref Now);
        }

        /// <param name="cameToNothing">What the state made went out in the very call that made it (ArcherVolley.CameToNothing): nobody saw it,
        /// and no copy makes it. Told of, it would hold every copy for a shot that never comes.</param>
        internal void Enter(bool cameToNothing = false)
        {
            Before = cameToNothing ? (byte)0 : Now;
            Now = 0;
        }

        private static void Up(ref byte count)
        {
            if (count < byte.MaxValue) count++;
        }

        /// <summary>Whether a state is one that a blow or a fall puts an enemy in, in which it does not shoot.</summary>
        internal static bool Ends(string state) => EnemyTrack.Interrupts(state) || state == "Fall";
    }

    // Guest: how often and how long a state was held for a shot, to find an enemy that is held each time.
    internal sealed class ShotHolds
    {
        internal const float EverySec = 10f;
        internal const int GivenUpInARow = 3;

        // An enemy whose count differs for a reason that waiting cannot mend would be held, and shown late, every time.
        private readonly Dictionary<string, int> _inARow = new Dictionary<string, int>();
        private readonly HashSet<string> _stops = new HashSet<string>();

        /// <summary>For the whole session: who was stopped. A run of the harness fails for it.</summary>
        internal readonly List<string> Stopped = new List<string>();

        /// <summary>No hold for this kind of enemy in this state any more. One that has begun is waited out.</summary>
        internal bool Stops(bool held, string kind, string state) => !held && _stops.Count > 0 && _stops.Contains($"{kind}.{state}");

        internal void NewFloor()
        {
            _inARow.Clear();
            _stops.Clear();
        }

        private readonly Dictionary<string, int> _who = new Dictionary<string, int>();
        private int _held, _gaveUp;
        private float _sum, _longest, _since;

        /// <param name="fired">The copy has fired as often as the host's enemy. Else it was given up.</param>
        internal void Add(string who, float waited, bool fired)
        {
            _held++;
            if (!fired) _gaveUp++;
            _inARow.TryGetValue(who, out int row);
            _inARow[who] = fired ? 0 : row + 1;
            if (!fired && row + 1 == GivenUpInARow && _stops.Add(who)) Stopped.Add(who);
            _sum += waited;
            _longest = Math.Max(_longest, waited);
            _who.TryGetValue(who, out int times);
            _who[who] = times + 1;
        }

        /// <summary>What to log now, null: nothing.</summary>
        internal string? Report(float now)
        {
            if (_held == 0 || now - _since < EverySec) return null;
            var names = new List<string>();
            foreach (var one in _who) names.Add($"{one.Key} x{one.Value}");
            names.Sort(StringComparer.Ordinal);
            string report = $"{_held} states held for a shot, {(int)(1000f * _sum / _held)} ms on average, at most {(int)(1000f * _longest)} ms, "
                            + $"{_gaveUp} given up: {string.Join(", ", names.ToArray())}";
            _who.Clear();
            _held = _gaveUp = 0;
            _sum = _longest = 0f;
            _since = now;
            return report;
        }
    }
}
