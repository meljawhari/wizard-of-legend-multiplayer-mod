using System;
using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: has something rushed into a wizard and pushed it along? Judged once in a physics step, by the wizard's
    /// speed as its own code left it in the step before and as the engine has it now.
    /// </summary>
    internal struct Shove
    {
        internal const float RushSpeed = 12f;  // units a second. Nothing walks that fast; the air boss dashes at about 50
        internal const float LeastGain = 6f;   // less than this the own prediction takes care of
        internal const float RestSpeed = 3f;   // from here a wizard glides 0.2 units
        internal const float LongestSec = 0.5f; // after the last touch
        internal const float HitSec = 0.1f;    // after the glide; until then a guest may still follow
        internal const float Inside = 0.2f;    // bodies that only touch overlap by 0.01
        private const float SameWay = 0.9f;    // cosine
        private const float Faster = 1f;

        private bool _on;
        private Vector2 _speed;
        private float _touchedAt, _onUntil;
        private bool _hit;

        /// <summary>The engine made the wizard faster, away from something that rushes at it. A wizard that lunges at
        /// something or away from something slow is not pushed.</summary>
        /// <param name="depth">How far the two bodies are inside each other. What came down on a wizard stands still by now, or is dead, and
        /// the engine throws the wizard out: a super lancer sent two of them 8 units away (playthrough 2026-12-27_20-52-37, 729.4 s).
        /// Nobody lunges from inside another body.</param>
        internal static bool Pushes(Vector2 before, Vector2 now, Vector2 away, Vector2 rush, float depth = 0f)
        {
            float length = Length(away);
            if (length <= 0f) return false;
            float gain = ((now.x - before.x) * away.x + (now.y - before.y) * away.y) / length;
            if (gain < LeastGain) return false;
            return (rush.x * away.x + rush.y * away.y) / length >= RushSpeed
                || depth >= Inside && (now.x * away.x + now.y * away.y) / length >= RushSpeed;
        }

        /// <summary>A blow gave the wizard another speed. The guest follows the host's while it is pushed along and lets no speed of its own count, so
        /// that of the blow was lost there: its wizard stood still, and the host's slid 4 units further (playthrough-air 2026-12-28_11-33-23, 587.5 s).
        /// So that is part of the push.</summary>
        internal void Struck(float time) => _hit = _on || (_onUntil > 0f && time - _onUntil < HitSec);

        /// <summary>The speed that a wall leaves: it takes away what goes into it.</summary>
        /// <param name="normal">of the wall, either way; zero: none</param>
        internal static Vector2 Along(Vector2 speed, Vector2 normal)
        {
            float into = speed.x * normal.x + speed.y * normal.y;
            return new Vector2(speed.x - normal.x * into, speed.y - normal.y * into);
        }

        /// <param name="pushed">Something pushes it in this step.</param>
        /// <param name="walks">Its player walks: that sets the speed anew.</param>
        /// <returns>The wizard still goes where it was pushed, and not by its own doing.</returns>
        /// <param name="wall">The normal of a wall that it touches: it slides along that. Zero: none.</param>
        internal bool Step(bool pushed, bool walks, Vector2 now, float time, Vector2 wall = default(Vector2))
        {
            pushed |= _hit && !walks;
            _hit = false;
            if (pushed) _touchedAt = time;
            _on = pushed || (_on && !walks && time - _touchedAt < LongestSec && (Glides(now, _speed) || Glides(now, Along(_speed, wall))));
            if (_on) _onUntil = time;
            _speed = now;
            return _on;
        }

        private static float Length(Vector2 v) => (float)Math.Sqrt(v.x * v.x + v.y * v.y);

        // Only slower than before and the same way. A lunge or a dash of its own is neither.
        private static bool Glides(Vector2 now, Vector2 before)
        {
            float speed = Length(now), last = Length(before);
            return speed > RestSpeed && speed <= last + Faster && now.x * before.x + now.y * before.y >= SameWay * speed * last;
        }
    }
}
