using System;

namespace WolMultiplayer.Network
{
    /// <summary>What a whirling axe does right now, in this order for each throw.</summary>
    internal enum AxePhase : byte { Begins, Flies, Lies, Returns, Circles }

    /// <summary>What the host says of one. In Way of a Rebound.</summary>
    internal enum AxeSays : byte { Nothing, HeldInFlight, Down, HeldOnWay, Free }

    /// <summary>Guest: where the crater of one belongs that comes down now.</summary>
    internal enum AxeLands : byte { Here, AtTheHosts, WhereTheWordSays }

    /// <summary>Host: finds out that a wall holds an axe, which only the engine knows. Asked in every step of the physics. Uses no Unity type.</summary>
    internal sealed class AxeWatch
    {
        internal const float StillSec = 0.06f;  // three steps: one that slides along a corner stands for one at most
        internal const float FreeAfter = 0.5f;  // units
        private const float LeastPart = 0.2f;   // of the way that its speed would take it: less is standing still

        private AxePhase _phase;
        private float _x, _y, _still, _speed;
        private bool _saidInFlight, _heldOnWay;

        /// <param name="speed">Which the game has given it for the step to come.</param>
        internal AxeSays Step(AxePhase phase, float x, float y, float speed, float dt)
        {
            float moved = Far(x, y, _x, _y), could = _speed * dt;
            bool isNew = phase != _phase;
            var before = _phase;
            _phase = phase;
            _speed = speed;
            if (_heldOnWay)
            {
                if (phase != AxePhase.Circles && moved <= FreeAfter) return AxeSays.Nothing; // _x, _y: where it is held
                _heldOnWay = false;
                Now(x, y);
                return AxeSays.Free;
            }
            Now(x, y);
            if (isNew)
            {
                _still = 0f;
                return phase == AxePhase.Lies && before == AxePhase.Flies ? AxeSays.Down : AxeSays.Nothing;
            }
            if (phase != AxePhase.Flies && phase != AxePhase.Returns || could <= 0f || moved >= LeastPart * could)
            {
                _still = 0f;
                return AxeSays.Nothing;
            }
            _still += dt;
            if (_still < StillSec - dt / 2f) return AxeSays.Nothing;
            if (phase == AxePhase.Returns)
            {
                _heldOnWay = true;
                return AxeSays.HeldOnWay;
            }
            if (_saidInFlight) return AxeSays.Nothing;
            _saidInFlight = true;
            return AxeSays.HeldInFlight;
        }

        private void Now(float x, float y)
        {
            _x = x;
            _y = y;
        }

        internal static float Far(float x, float y, float otherX, float otherY) =>
            (float)Math.Sqrt((x - otherX) * (x - otherX) + (y - otherY) * (y - otherY));
    }

    /// <summary>Guest: what the host's words make of the copy of that axe. Uses no Unity type.</summary>
    internal sealed class AxeLead
    {
        internal const float SamePlace = 0.5f; // the copy stands or comes to stand there by itself
        private const float Speed = 64f;       // twice as fast as it is thrown: it has to catch up
        private const float There = 0.05f;

        internal bool HasGoal { get; private set; }
        /// <summary>The host's cannot get back to its wizard.</summary>
        internal bool IsHeld { get; private set; }
        /// <summary>What stands in its way here does not on the host.</summary>
        internal bool PassesWalls { get; private set; }
        /// <summary>A wall held it in flight on this screen.</summary>
        internal bool IsHeldHere { get; set; }
        private bool _isTold; // where the host's comes down
        internal float X { get; private set; }
        internal float Y { get; private set; }

        /// <summary>One that is on its way to the host's place, or was held here and has heard nothing yet, does not make its crater where it is.</summary>
        internal AxeLands Lands(float x, float y) =>
            HasGoal ? AxeWatch.Far(x, y, X, Y) <= SamePlace ? AxeLands.Here : AxeLands.AtTheHosts
            : IsHeldHere && !_isTold ? AxeLands.WhereTheWordSays : AxeLands.Here;

        internal void Hear(AxeSays says, float x, float y, AxePhase phase, float atX, float atY)
        {
            _isTold |= says == AxeSays.HeldInFlight || says == AxeSays.Down;
            if (says == AxeSays.Free)
            {
                HasGoal = IsHeld = false;
                PassesWalls = phase != AxePhase.Circles;
                return;
            }
            IsHeld = says == AxeSays.HeldOnWay;
            if (!IsHeld && AxeWatch.Far(x, y, atX, atY) <= SamePlace) return;
            if (!IsHeld && phase == AxePhase.Circles) return; // the word came late, and it is back
            PassesWalls = true;
            if (!IsHeld && phase == AxePhase.Returns) return; // the same, and it is on its way
            HasGoal = true;
            X = x;
            Y = y;
        }

        /// <summary>In every step of the physics. True: it goes with this speed instead of the game's.</summary>
        internal bool Step(AxePhase phase, float x, float y, float dt, out float speedX, out float speedY)
        {
            speedX = speedY = 0f;
            if (!IsHeld && phase >= AxePhase.Returns) HasGoal = false;
            if (!IsHeld && phase == AxePhase.Circles) PassesWalls = false;
            if (!HasGoal || phase == AxePhase.Begins) return false;
            float far = AxeWatch.Far(x, y, X, Y);
            if (far <= There) return true;
            float speed = Math.Min(Speed, far / dt) / far;
            speedX = (X - x) * speed;
            speedY = (Y - y) * speed;
            return true;
        }
    }
}
