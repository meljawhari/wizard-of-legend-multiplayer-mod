using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The game gives a runner its speed once in a picture, and the drag of its body takes it away again in the steps of the physics, a hundredth of a second each. So the longer a picture,
    /// the less way: 8.2 units a second as a rule, 5.4 with pictures of 100 to 150 ms. The host's wizard fell 2.3 units behind the one that its player saw (moments-random
    /// 2026-12-30_16-17-16, 311.4 s). Now it keeps in a long picture the speed that it has at 60 pictures a second. From 50 a second up nothing changes.
    /// </summary>
    internal struct EvenRun
    {
        internal const int GameSteps = 2;        // so many go by the game's own drag: a picture at 60 a second has one or two
        internal const float LongestSec = 0.15f; // the player may have let go of the stick meanwhile: after that it comes to rest as ever
        private const float PictureSec = 1f / 60f;
        private const float Same = 0.03f;        // a share of the speed; more is a wall, a blow or something else that moves it

        private Vector2 _given, _expected;
        private int _steps;
        private float _sec;
        private bool _runs;

        /// <summary>The game has given it this speed in a picture.</summary>
        internal void Begin(Vector2 velocity)
        {
            _given = _expected = velocity;
            _steps = 0;
            _sec = 0f;
            _runs = velocity.x != 0f || velocity.y != 0f;
        }

        internal void Clear() => Begin(default(Vector2));

        /// <summary>Before each step of the physics. True: it goes on with this speed.</summary>
        internal bool Step(Vector2 velocity, float drag, float sec, out Vector2 keeps)
        {
            keeps = velocity;
            if (!_runs || sec <= 0f || drag <= 0f) return false;
            Vector2 off = velocity - _expected;
            if (off.x * off.x + off.y * off.y > Same * Same * (_given.x * _given.x + _given.y * _given.y) || _sec + sec > LongestSec)
            {
                _runs = false;
                return false;
            }
            _steps++;
            _sec += sec;
            bool keepsIt = _steps > GameSteps;
            if (keepsIt) keeps = Times(_given, Share(drag, sec));
            _expected = Times(keeps, AfterAStep(drag, sec));
            return keepsIt;
        }

        private static Vector2 Times(Vector2 way, float share) => new Vector2(way.x * share, way.y * share);

        // As the physics of the game does it.
        private static float AfterAStep(float drag, float sec) => 1f / (1f + drag * sec);

        /// <summary>The share of the given speed that a step begins with at 60 pictures a second, on average.</summary>
        internal static float Share(float drag, float sec)
        {
            float steps = PictureSec / sec, left = steps, speed = 1f, sum = 0f;
            for (; left > 0f; left--)
            {
                sum += speed * (left < 1f ? left : 1f);
                speed *= AfterAStep(drag, sec);
            }
            return sum / steps;
        }
    }
}
