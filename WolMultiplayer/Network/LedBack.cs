using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: an enemy's body held the own wizard on one of the two screens, or took it along there, and not on the other. The difference grows with
    /// every step, up to 5 units, and the wizard then jumped. Now it is led to the host's place as soon as the difference shows, in a few steps.
    /// A difference that something else made and that stays (a pause of the line, a long frame) goes the same way; before, it was a jump too.
    /// </summary>
    internal sealed class LedBack
    {
        internal const float From = 0.8f;      // a tenth of a second of running, as HangWatch; less is walked off as ever
        internal const float Until = 0.15f;    // counts as equal, as OwnActionPrediction.Tolerance
        internal const float Reach = 0.8f;     // from the edge of a body: half of a wizard, and what an enemy walks (5 units a second) in 0.1 s
        internal const float SeenSec = 0.5f;   // the wizard has run on since then
        // For the whole way: 1 unit at 10 a second; a run has 8, a dash 40. As long as something holds the host's wizard and the player walks on, the own
        // one comes to rest a run of this time ahead. Taking away the own step as well made it tremble: the host's answer comes a round trip later.
        private const float GlideSec = 0.1f;
        internal const float Fastest = 40f;    // a dash
        private const float DashSec = 0.25f;   // a dash that begins a moment later on the host is right again after it
        // So far for so long: something holds it back on its way, and it jumps as before.
        private const float StuckFar = 1.5f, StuckSec = 0.5f;

        private float _nearAt, _bodyAt = float.MinValue, _dashAt = float.MinValue, _speed;
        private bool _gaveUp, _stays;

        internal bool Active { get; private set; }

        /// <summary>For each state of the host. True: the wizard is led, and nothing else puts it right.</summary>
        /// <param name="off">From the own place at that input, with all corrections, to the host's.</param>
        /// <param name="body">A body is near one of the two places.</param>
        /// <param name="stays">So far for so long that it is put right without a body too.</param>
        /// <param name="open">No wall and no pit in between.</param>
        /// <param name="roundTripSec">So old is what the host's place answers to.</param>
        /// <param name="now">Time in which the game ran: a long frame is no time to wait in (PlayedTime).</param>
        internal bool Hear(Vector2 off, bool body, bool stays, bool open, bool dashes, float roundTripSec, float now)
        {
            float far = Length(off);
            if (body) _bodyAt = now;
            if (dashes) _dashAt = now;
            if (far <= Until) _gaveUp = false;
            _stays = stays || (_stays && Active);
            bool may = open && !_gaveUp && (_stays || now - _bodyAt <= SeenSec);
            if (!Active || far < StuckFar) _nearAt = now;
            if (now - _nearAt > StuckSec) { _gaveUp = true; may = false; }
            if (!Active && !stays && (far < From || now - _dashAt < DashSec + roundTripSec)) may = false;
            if (!may || far <= Until)
            {
                End();
                return false;
            }
            if (!Active) _speed = 0f;
            Active = true;
            _speed = System.Math.Min(Fastest, System.Math.Max(_speed, far / GlideSec));
            return true;
        }

        /// <summary>One step of the physics on the way there.</summary>
        internal Vector2 Step(Vector2 left, float sec)
        {
            float far = Length(left), step = _speed * sec;
            return far <= step || far <= 0f ? left : new Vector2(left.x / far * step, left.y / far * step);
        }

        internal void End() => Active = false;

        internal void Clear()
        {
            End();
            _bodyAt = _dashAt = float.MinValue;
            _gaveUp = _stays = false;
        }

        private static float Length(Vector2 v) => (float)System.Math.Sqrt(v.x * v.x + v.y * v.y);
    }
}
