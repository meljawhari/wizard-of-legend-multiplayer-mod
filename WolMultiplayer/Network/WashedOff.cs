using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Guest: what a wizard's last casts have washed off it (StatusesBack), for the case that the host's wizard never made them. A status comes back only when none of the casts that
    // would have ended it is left, and with the time that it would have had by then. Uses no Unity type.
    internal sealed class WashedOff
    {
        private const float LongestSec = 5f; // no word about a cast comes later

        private sealed class Gone
        {
            internal EnemyStatus Status; // as it was then
            internal float At;
            internal readonly List<CastId> By = new List<CastId>(); // one without a name stays: nobody takes it back
        }

        private readonly List<Gone> _gone = new List<Gone>();

        /// <summary>Whether an arcana of this element (the game's ElementType) ends this status as it is cast: DoTManager.ApplyStopElement. Lightning and chaos also end the ice
        /// around a wizard, which is no status but a state. tools/PatchCheck/TakenAlong.cs compares.</summary>
        internal static bool Ends(int element, StatusKind kind)
        {
            switch (kind)
            {
                case StatusKind.Slow: return element == 0 || element == 6;   // fire, chaos
                case StatusKind.Burn: return element == 1 || element == 6;   // water
                case StatusKind.Poison: return element == 2 || element == 6; // air
                case StatusKind.Shock: return element == 4 || element == 6;  // earth
                default: return false;
            }
        }

        internal bool IsEmpty => _gone.Count == 0;

        /// <summary>This cast is about to end these. What a cast before it has ended would have met its end now as well.</summary>
        internal void Ends(CastId cast, int element, List<EnemyStatus> running, float now)
        {
            _gone.RemoveAll(one => now - one.At > LongestSec || running.Exists(runs => runs.Kind == one.Status.Kind)); // it came back since, by a blow
            foreach (var one in _gone)
                if (Ends(element, one.Status.Kind) && !one.By.Contains(cast)) one.By.Add(cast);
            foreach (var status in running)
            {
                var one = new Gone { Status = status, At = now };
                one.By.Add(cast);
                _gone.Add(one);
            }
        }

        /// <summary>The host's wizard never made these casts. What comes back of it, as it would be now.</summary>
        internal List<EnemyStatus> NeverWas(Predicate<CastId> which, float now)
        {
            var back = new List<EnemyStatus>();
            for (int i = _gone.Count - 1; i >= 0; i--)
            {
                var one = _gone[i];
                if (one.By.RemoveAll(cast => cast.IsKnown && which(cast)) == 0 || one.By.Count > 0) continue;
                _gone.RemoveAt(i);
                if (now - one.At <= LongestSec && After(one.Status, now - one.At) is EnemyStatus left) back.Add(left);
            }
            return back;
        }

        /// <summary>The host says that this one is over there.</summary>
        internal void IsOver(StatusKind kind) => _gone.RemoveAll(one => one.Status.Kind == kind);

        internal void Clear() => _gone.Clear();

        /// <summary>A status so many seconds later, null = it is over. RootSec is the time between two of its hits.</summary>
        internal static EnemyStatus? After(EnemyStatus status, float sec)
        {
            status.Sec -= sec;
            while (status.Sec <= 0f)
            {
                if (status.Ticks <= 1 || status.RootSec <= 0f) return null;
                status.Ticks--;
                status.Sec += status.RootSec;
            }
            return status;
        }
    }
}
