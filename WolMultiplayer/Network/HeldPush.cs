using System;
using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the speed that a hit gave the own wizard, while the wizard follows the host's and has none of its own. It
    /// slows down as the engine would slow it down. What is left when the stun ends is given back: the host's wizard
    /// slides on for up to half a second after a short stun.
    /// The host's places come a picture or more after the blow, and are glided to. A stun of 50 ms is over by then: the own wizard had not
    /// gone the way of the push, and what was missing went as slowly as any small difference (versus-match 2026-12-29_20-41-31, 226.1 and 263.9 s: up to 2.2 units beside the
    /// host's, 1.4 after 0.25 s, and it cast from there). So the way is counted, and what was not gone of it is made up for as fast as the push itself.
    /// In slow pictures that is not enough yet: about two units were still missing 0.15 s after the stun (stun-edge 2026-12-29_23-46-28).
    /// </summary>
    internal struct HeldPush
    {
        internal const float OwedSec = 0.05f;  // so long the missing way takes: about 25 units a second for one unit, a blow has 30
        internal const float CutSec = 0.1f; // and a round trip: so much longer than here the host's wizard can be pushed on. Seen: 0.03 to 0.05
        internal const float OwedForSec = 0.3f; // after the stun. What is missing later has another cause

        internal Vector2 Speed { get; private set; }
        private Vector2 _went; // how far it would have come with the push

        /// <summary>The body's speed, before it is taken from it. Zero: no new push.</summary>
        internal void Take(Vector2 speed)
        {
            if (speed.x != 0f || speed.y != 0f) Speed = speed;
        }

        /// <summary>A push ends when the wizard sets a speed of its own. While it lasts its places are not compared with the host's, and up to a second of a dash that began in it was not either.</summary>
        internal static bool IsOver(bool moves, bool walks, bool dashes) => !moves || walks || dashes;

        /// <summary>One physics step.</summary>
        internal void Step(float drag, float seconds)
        {
            float left = Math.Max(0f, 1f - drag * seconds);
            _went = new Vector2(_went.x + Speed.x * left * seconds, _went.y + Speed.y * left * seconds);
            Speed = new Vector2(Speed.x * left, Speed.y * left);
        }

        /// <summary>The stun is over: what of the push is missing, if the wizard came this far in it.</summary>
        internal Vector2 Missing(Vector2 came) => new Vector2(_went.x - came.x, _went.y - came.y);

        /// <summary>
        /// What the host's wizard may be pushed on by while this one is not: it hears of its player's stick or signature, which end the push, only about 40 ms later (1 to 2 units,
        /// moments-random-versus 2026-12-29_08-34-00, 167.0 s), and a stun of 50 ms can come and go in one slow picture here. So much more may be missing; the host's place
        /// says how much of it is (PayBack).
        /// </summary>
        internal Vector2 GoesOn(float drag, float seconds)
        {
            float time = drag > 0f ? (1f - (float)Math.Exp(-drag * seconds)) / drag : seconds;
            return new Vector2(Speed.x * time, Speed.y * time);
        }

        /// <summary>One physics step after the stun: how much of the missing way is made up for in it. Never more than the wizard is off from the host's in that direction: a wall, or
        /// somebody in the way, can have held the host's.</summary>
        /// <param name="owed">What is still missing.</param>
        /// <param name="off">From the own wizard to the host's place.</param>
        internal static Vector2 PayBack(Vector2 owed, Vector2 off, float seconds)
        {
            float far = (float)Math.Sqrt(owed.x * owed.x + owed.y * owed.y);
            if (far <= 0f) return new Vector2(0f, 0f);
            float wayX = owed.x / far, wayY = owed.y / far, much = Math.Min(far, off.x * wayX + off.y * wayY);
            if (much <= 0f) return new Vector2(0f, 0f);
            float step = much * (1f - (float)Math.Exp(-seconds / OwedSec));
            return new Vector2(wayX * step, wayY * step);
        }

        internal Vector2 GiveBack()
        {
            var speed = Speed;
            Speed = new Vector2(0f, 0f);
            return speed;
        }
    }
}
