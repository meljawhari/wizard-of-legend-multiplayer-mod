using System;
using UnityEngine;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Which way a shot, a strike or a warning was turned as it began, by two looks at it in the frames after. A shot that touched somebody before the second
    /// look has gone on to the next one by then: a dart of Shock Volley that touched a knight 15 ms after its throw was written down with 172 degrees, and
    /// with -6 on the screen where it touched the same knight a frame after the looks (spells-lightning 2026-12-28_09-32-50, 93.9 and 96.4 s). So what
    /// counts is its way until then. A Chaos Eraser stops at whom it touches, and the game takes its way from it: what counts is the way of the first look
    /// (spells-chaos 2026-12-28_23-11-29, 79.9 s: -1 degrees on the host, nothing on the guest). The same for a shield that throws a shot back, a wall, and a wizard
    /// who steers his shot after his aim (TurnRecorder.Turning). No Unity type but Vector2: the unit tests link this file.
    /// </summary>
    internal struct LaunchWay
    {
        private const float StillDegrees = 1f, StillPerSec = 60f, LeastDegrees = 0.05f;

        /// <summary>
        /// How far it may have turned in this much of the game's time and still count as lying still. In slow motion a frame is only a part of that: swords that circle
        /// their target went 0.7 degrees from look to look on the host and 1.4 on the guests, and were still on one screen and turning on the others
        /// (moments-3 2026-12-28_23-26-28, 131.0 s, 20 swords).
        /// </summary>
        internal static float StillWithin(float sec) => Math.Min(StillDegrees, Math.Max(LeastDegrees, StillPerSec * sec));

        /// <summary>
        /// How much of the game's time has to pass before the first look at what lies as its animation turns it. The knights' strike to the side swings six degrees too far in the
        /// first sixtieth of a second and back (the clip AttackRight, 0.333 to 0.350 s; the strike begins at 0.3375). At full speed that is over by the next picture. In slow
        /// motion both looks fell into it: 64 of 241 strikes of phantom knights went on turning, 3 of 14798 at full speed, on hosts as on guests
        /// (spells-chaos 2026-12-29_14-47-01, 77.5 s; moments-random-fight 14-46-28, 398.2 s).
        /// </summary>
        internal const float SettledAfterSec = 0.0125f;

        private bool _looked, _thrown, _touched, _steered, _swings, _steps;
        private Vector2 _first, _untilThen;

        /// <summary>It is about to touch somebody. Only the first time counts.</summary>
        internal void Touches(Vector2 way)
        {
            if (_touched || way.x == 0f && way.y == 0f) return; // it is still in the hand: the way it gets is yet to come
            _touched = true;
            _untilThen = way;
        }

        /// <summary>What it met gave it its first way: that is not how it was thrown, and nobody waits for that any more.</summary>
        internal void SentByWhatItMet()
        {
            if (_looked && !Unsent) return;
            _touched = true;
            _untilThen = default;
        }

        /// <summary>The host's word gave it another way: that is no turning of its own, and it is looked at anew. What it met before says enough.</summary>
        internal void TurnedByTheWord()
        {
            if (!_touched) this = default;
        }

        /// <summary>
        /// It was let go this way, and goes after somebody by itself as soon as a clock is over. A small ball of a Chaos Ball waits 0.125 s or more for that, and the looks came long before. But in one frame of
        /// 250 ms five balls were let go and had set off after their target by its end: two of them "went on turning", and all twenty had been let go as the host's (moments-3 2027-01-01_21-45-25, 293.6 s).
        /// </summary>
        /// <returns>False if what it met before says enough. Else the looks begin anew.</returns>
        internal bool SentOff(Vector2 way)
        {
            if (_touched && !_thrown || way.x == 0f && way.y == 0f) return false;
            this = default;
            Thrown(way);
            return true;
        }

        /// <summary>It has no way yet and may still get one: a ball in the hand. It is looked at until it has one, or is over.</summary>
        internal bool Waits => Unsent && !_touched;

        /// <summary>
        /// Its wizard turns it after his aim, a little in each frame. Whether that is more than counts as lying still is up to where he aims in just these two frames
        /// (spells-air 2026-12-29_13-43-23, 182.7 s: 40 of 1730 Sonic Booms on hosts, 43 of 1746 on guests).
        /// </summary>
        internal void Steered() => _steered = true;

        // The fastest as it begins: the beam of Fire Beam's signature swings 51 degrees a second, and the game turns an Aqua Beam after the aim by 86 at most.
        private const float SwingsPerSec = 120f;

        /// <summary>
        /// A beam. It swings by a clock or after the aim from its first moment on, slowly: a Fire Beam 23 degrees a second. So whether two looks a picture apart call it still was up to how long that picture
        /// was: one of 39.8 ms on the host said 85 degrees, one of 40.1 ms on the guest "went on turning", and both swung alike (clear-view 2027-01-01_23-10-59, 62.8 s). What counts is the way of the
        /// first look. Only as long as it turns no faster than a beam swings: one that is thrown round goes on turning as before.
        /// </summary>
        internal void Swings() => _swings = true;

        /// <summary>
        /// It flew off this way, and its wizard steers it from the next frame on. The looks come 34 to 102 ms after the throw, and by then one screen had steered a boom one frame, the other
        /// four: 21 to 41 degrees apart, thrown alike and at the same place (step-ways-versus 2026-12-30_10-59-07, 20.1 s). Where it ends is compared by its spark.
        /// </summary>
        internal void Thrown(Vector2 way)
        {
            Touches(way);
            _thrown = true;
        }

        /// <summary>Something met it or steered it before it was looked at twice: nobody knows whether it would have gone on turning by itself.</summary>
        internal bool Cut => _touched && !_thrown || _steps;

        /// <summary>
        /// It had no way yet at the last look. The small balls around a big Chaos Ball get theirs only as that ends, which is a picture earlier or later on another screen
        /// (attack-meets-4 2026-12-29_15-09-22, 179.3 s: ten balls sent off before the looks on the host, after them on the guest).
        /// </summary>
        internal bool Unsent { get; private set; }

        /// <summary>It got its way after the look before, so this look was its first one and another has to follow.</summary>
        internal bool JustSent { get; private set; }

        /// <param name="way">Now. Afterwards: the one that counts.</param>
        /// <param name="sec">The game's time since the look before.</param>
        /// <returns>True from the second look on, if it did not go on turning.</returns>
        internal bool Look(ref Vector2 way, float sec)
        {
            if (_touched) way = _untilThen;
            bool none = way.x == 0f && way.y == 0f, had = _first.x != 0f || _first.y != 0f;
            Unsent = none && !had;
            // The angle to no way at all is 0 or 180 degrees, by the sign of a zero: of ten balls that were sent off between the looks, the three that flew to the lower left
            // "went on turning" (attack-meets-4 2026-12-29_15-00-49, 178.8 s).
            JustSent = _looked && !had && !none;
            if (JustSent)
            {
                _first = way;
                return false;
            }
            if (!_touched && _looked && had && (way.x == 0f && way.y == 0f || Between(way, _first) is var by && by > StillWithin(sec)
                && (_steered || _swings && by <= SwingsPerSec * sec)))
            {
                way = _first; // it was stopped, or steered, or it swings
                _steps = true;
            }
            bool still = _looked && (way.x != 0f || way.y != 0f) && Between(way, _first) <= StillWithin(sec);
            if (!_looked) _first = way;
            _looked = true;
            return still;
        }

        private static double Between(Vector2 a, Vector2 b) =>
            Math.Abs(Math.Atan2((double)a.x * b.y - (double)a.y * b.x, (double)a.x * b.x + (double)a.y * b.y)) * 180.0 / Math.PI;
    }
}
