using System;
using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the own wizard is being dragged, carried, held or thrown by a hit on the host, so it goes
    /// where the host's is instead of predicting. It ends with the first state from the host for which
    /// that is over, and also when no state comes any more.
    /// </summary>
    internal sealed class GrabFollow
    {
        internal const float EaseSec = 0.15f; // the difference at the start is not jumped over
        internal const float LateSec = 0.25f; // no news for this long: let go
        internal const float FarOff = 6f;     // taken to another place, nothing to glide along

        private const float PutElsewhere = 1.5f; // between two news: no throw, the host's wizard was put there

        // The host's game was slow, or the line: a step that is late, and too long for one picture. The host shoved a wizard in frames of 73 and 54 ms, and on the guest's
        // screen it went 1.5 units in one picture of 16 ms (grabs 2026-12-29_21-44-46, shove-smooth). It takes as long as the news took, but no longer than this.
        internal const float LongestLateSec = 0.1f;
        internal const float LateFromSec = 0.025f; // between two news; a host at 60 frames a second sends one with each
        internal const float ShortStep = 0.3f;     // units; as long as a step of a lance

        private float _since, _last = -1f; // negative = free
        private Vector2 _ahead; // of the host when it began
        private Vector2 _behind; // what was left of a late step as it was heard of
        private float _lateAt, _lateSec;
        private Vector2 _host;

        internal bool Active(float now) => _last >= 0f && now - _last < LateSec;

        /// <summary>The host's wizard is held at this position: where the own one goes.</summary>
        internal Vector2 Next(Vector2 own, Vector2 host, float now)
        {
            Vector2 moved = host - _host;
            _host = host;
            // While a difference glides away, the host's wizard can be put where the own one is already. The old
            // difference would then lead past both.
            bool put = now - _since < EaseSec && moved.x * moved.x + moved.y * moved.y >= PutElsewhere * PutElsewhere;
            float far = moved.x * moved.x + moved.y * moved.y;
            if (!Active(now) || put)
            {
                _since = now;
                _behind = new Vector2(0f, 0f);
                _lateSec = 0f;
                _ahead = own - host;
                if (_ahead.x * _ahead.x + _ahead.y * _ahead.y >= FarOff * FarOff) _ahead = new Vector2(0f, 0f);
            }
            else if (far >= FarOff * FarOff) _lateSec = 0f;
            else if (now - _last > LateFromSec && far >= ShortStep * ShortStep)
            {
                float still = Late(now);
                _behind = new Vector2(_behind.x * still - moved.x, _behind.y * still - moved.y);
                _lateAt = now;
                _lateSec = Math.Min(now - _last, LongestLateSec);
            }
            _last = now;
            return At(now);
        }

        /// <summary>Between two news: a late step or the difference at the start is still on its way. The second went on only with each news: of a host at 12 frames a second
        /// each step counted as put elsewhere, and the wizard stood until the last, then went all of them in one picture.</summary>
        internal bool Moves(float now) => Active(now) && (Late(now) > 0f || now - _since < EaseSec);

        /// <summary>Where the own wizard is at this moment, by the last news.</summary>
        internal Vector2 At(float now)
        {
            float left = Math.Max(0f, 1f - (now - _since) / EaseSec), late = Late(now);
            return new Vector2(_host.x + _ahead.x * left + _behind.x * late, _host.y + _ahead.y * left + _behind.y * late);
        }

        private float Late(float now) => _lateSec <= 0f ? 0f : Math.Max(0f, 1f - (now - _lateAt) / _lateSec);

        internal void End() => _last = -1f;

        private const float NewsSec = 0.15f; // as late as a guest shows what the host moves, on a good line

        /// <summary>Guest: how far from a thing that pulls somebody along he may be here and still be held by it.</summary>
        /// <param name="reach">as in the game, where he moves in the same step</param>
        internal static float Reach(float reach, float speed, int rttMs) => reach + Math.Max(0f, speed) * (NewsSec + Math.Max(0, rttMs) / 1000f);
    }
}
