using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Guest: hits on a wizard that still lies dead here. The host only sends a hit on a living wizard, so
    // it has revived this one, and its next PlayerState says so. Uses no Unity type.
    // And one that ended a cast whose press is here, but was not seen by the wizard yet: after a standstill both come in one frame. The blow was first, and the
    // friend's leap was never seen or heard on that screen (moments-4 2026-12-28_17-23-41, 56.9 s).
    internal sealed class HeldHits
    {
        internal const float LongestSec = 0.5f; // later than this it was a blow from before the death
        internal const float CastSec = CastFirst.LongestSec;

        // One long frame counts for no more than this. A blow that waited for its cast was thrown away after a frame of 517 ms, although nobody had looked for it in between: the
        // guest had the number and the health, and the wizard cast on and never was stunned (cast-after-stun 2026-12-30_12-23-16, all three times).
        private const float MostOfAFrameSec = 0.1f;

        private struct Held
        {
            public WizardHit Hit;
            public float At;
            public WaitedFrames Frames; // for its cast

            internal bool WaitsOn(float now, float waited, CastStep step, out Held next)
            {
                next = this;
                next.Frames.Reach(step);
                bool isTurnToCome = next.Frames.IsTurnToCome(now);
                return isTurnToCome || waited - At < CastSec;
            }
        }

        private readonly List<Held> _held = new List<Held>();

        // When it was asked last, and the clock by which they wait. It stands while nothing waits: it is asked at the title screen too, and went on there after Clear.
        private float _last, _waited;

        internal void Add(WizardHit hit, float now)
        {
            if (_held.Count == 0)
            {
                _last = now;
                _waited = 0f;
            }
            GoOn(now);
            _held.Add(new Held { Hit = hit, At = _waited });
        }

        private void GoOn(float now)
        {
            _waited += Math.Min(now - _last, MostOfAFrameSec);
            _last = now;
        }

        // The oldest hit whose wizard is alive by now; ask again until false. castToCome: the cast that it ended is about to begin here. stepOf: how far that is.
        internal bool Take(Func<int, bool> isDead, float now, out WizardHit hit, Func<WizardHit, bool>? castToCome = null, Func<WizardHit, CastStep>? stepOf = null)
        {
            hit = default(WizardHit)!;
            if (_held.Count == 0) return false;
            GoOn(now);
            int waits = 0; // bits of the slots: a later blow does not come before the one that waits
            // Asked in every frame, so without lambdas: they make garbage even when nothing is held.
            for (int i = _held.Count - 1; i >= 0; i--)
                if (_waited - _held[i].At > LongestSec) _held.RemoveAt(i);
            for (int i = 0; i < _held.Count; i++)
            {
                hit = _held[i].Hit;
                if (isDead(hit.Slot) || (waits & (1 << hit.Slot)) != 0) continue;
                if (castToCome != null && castToCome(hit) && _held[i].WaitsOn(now, _waited, stepOf == null ? CastStep.Unheard : stepOf(hit), out var waiting))
                {
                    _held[i] = waiting;
                    waits |= 1 << hit.Slot;
                    continue;
                }
                _held.RemoveAt(i);
                return true;
            }
            hit = default(WizardHit)!;
            return false;
        }

        internal void Clear()
        {
            _held.Clear();
            _last = _waited = 0f;
        }
    }
}
