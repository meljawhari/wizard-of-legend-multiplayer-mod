namespace WolMultiplayer.Network
{
    // Guest: where and when one homing missile ends, by the host's word, see MissilesPast. No Unity types.
    internal sealed class MissileEnd
    {
        /// <summary>So much further than the reach may somebody be on the host's screen: a wizard runs 1.5 units in 0.15 s.</summary>
        internal const float Edge = 1.5f;

        /// <summary>One that is still on its way when the host's is over flies on for so long at most.</summary>
        internal const float FliesOnSec = 0.15f;

        /// <summary>Touches on two screens that are further apart, or with so much more or less of the flight before them, are not the same moment of it. It flies 1.5 units in 0.06 s.</summary>
        internal const float SamePlace = 1.5f, SameTimeSec = 0.06f;

        private float _waitUntil, _toldAt;

        public bool IsTold { get; private set; }
        public float X { get; private set; }
        public float Y { get; private set; }
        public bool AtWall { get; private set; }

        /// <summary>It would have ended here, and stays until the host's word.</summary>
        public bool Waits { get; private set; }

        /// <summary>
        /// Whether a guest's missile may set off before the host has said so. A friend's never: that word comes as soon as its own clock is up. One whom the host's did not reach set off on
        /// both guests alone. The own one is a round trip ahead, and goes at once for somebody who is in reach on the host's screen too.
        /// </summary>
        internal static bool MaySetOff(bool own, bool hasWord, float distance, float reach) => hasWord || own && distance <= reach - Edge;

        /// <summary>
        /// For how long the host's has flown on from its touch, as this screen should show it. The own touch tells that only if it was the same one. Else the word has just come: a friend's
        /// missile is there now, and the own one is a round trip further.
        /// </summary>
        internal static float FlownOn(bool same, float sinceHere, bool own, float roundTrip) => same ? sinceHere : own && roundTrip > 0f ? System.Math.Min(sinceHere, roundTrip) : 0f;

        /// <summary>
        /// Whether both screens saw one touch. The place alone does not show it: the host's may have come back that way. Each says how long its missile still had to fly, which counts nothing
        /// but the flight. Before, the time of the word was asked, a round trip after the own touch: it has pictures of both games in it, so at 120 a second one that touched 0.12 s
        /// later than the own one passed for the same, and the own one ended 2.9 units too far (missile-cloud+fps120 2026-12-31_07-22-53).
        /// </summary>
        /// <param name="apart">Between the places of the two touches.</param>
        /// <param name="leftHere">How long this one still had to fly at its touch, in seconds; below 0: it had not set off.</param>
        /// <param name="leftThere">The same of the host's; below 0: not said.</param>
        internal static bool IsSameTouch(float apart, float leftHere, float leftThere) =>
            apart <= SamePlace && (leftHere < 0f || leftThere < 0f || System.Math.Abs(leftHere - leftThere) <= SameTimeSec);

        private const float StepsPerSec = 400f; // it flies for half a second, and the word has room for 254 steps

        /// <summary>How long it still flies, for the word of a touch (Rebound.EnemyId). 0 there says nothing.</summary>
        internal static ushort Say(float left) => left < 0f ? (ushort)0 : (ushort)System.Math.Max(1, System.Math.Min(Rebound.MostCounted, 1 + (int)System.Math.Round(left * StepsPerSec)));

        /// <summary>That, in seconds; below 0: it was not said.</summary>
        internal static float Said(ushort word) => word == 0 ? -1f : (word - 1) / StepsPerSec;

        /// <summary>The host's ended there.</summary>
        internal void Told(float x, float y, bool atWall, float now)
        {
            if (IsTold) return;
            IsTold = true;
            X = x;
            Y = y;
            AtWall = atWall;
            _toldAt = now;
        }

        /// <summary>It would end here now. False: it stays until the host's word is here.</summary>
        /// <param name="knowsItsWay">The own one, and the host has said where it struck and where to it flew on: it ends on the same line.</param>
        /// <param name="patience">How long the host's could still fly, and what its word may take after that.</param>
        internal bool MayEnd(bool knowsItsWay, float now, float patience, float readAt = float.MaxValue, System.Func<float, float>? longer = null)
        {
            if (IsTold || knowsItsWay) return true;
            Waits = AwaitWord.IsAwaited(ref _waitUntil, now, patience, readAt, longer);
            return !Waits;
        }

        /// <summary>It flies again: what it waited for has come, or it has only now set off.</summary>
        internal void FliesAgain()
        {
            Waits = false;
            _waitUntil = 0f;
        }

        /// <summary>The host's is over: whether this one ends now. It is at (x, y) and flies towards (wayX, wayY).</summary>
        /// <param name="straight">It homes on nobody and circles no more.</param>
        internal bool IsDue(bool straight, float x, float y, float wayX, float wayY, float now) =>
            IsTold && (Waits || now - _toldAt >= FliesOnSec || straight && (X - x) * wayX + (Y - y) * wayY <= 0f);
    }
}
