using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// A barrel that broke slides on for a quarter of a second until it explodes. The host tells where its own was after some of that time and how fast it
    /// went, and a guest's copy makes up for the difference to what it was at the same age itself. Uses no Unity type.
    /// </summary>
    internal sealed class BarrelSlide
    {
        internal const float EverySec = 0.06f; // the host's words: three before it explodes
        internal const float SamePlace = 0.1f; // closer than that nobody sees it
        internal const float LongestSec = 1f;  // long after the explosion

        private struct Moment
        {
            public float Age, X, Y, SpeedX, SpeedY;
        }

        private readonly List<Moment> _was = new List<Moment>();
        private readonly List<Moment> _told = new List<Moment>();
        private float _next = EverySec;

        /// <summary>Host: whether its place is to be told now.</summary>
        internal bool ToTell(float age)
        {
            if (age < _next) return false;
            while (_next <= age) _next += EverySec; // a long frame: one word, not several
            return true;
        }

        /// <summary>Guest: so was the copy, in each frame.</summary>
        internal void Was(float age, float x, float y, float speedX, float speedY) =>
            _was.Add(new Moment { Age = age, X = x, Y = y, SpeedX = speedX, SpeedY = speedY });

        /// <summary>Guest: so was the host's.</summary>
        internal void Told(float age, float x, float y, float speedX, float speedY) =>
            _told.Add(new Moment { Age = age, X = x, Y = y, SpeedX = speedX, SpeedY = speedY });

        /// <summary>Guest: it was put elsewhere for another reason, and what it was before that says nothing any more.</summary>
        internal void PutElsewhere() => _was.Clear();

        /// <summary>Guest, after Was: how far the copy is to be shifted now, and by how much its speed changes.</summary>
        internal bool Shifts(out float x, out float y, out float speedX, out float speedY)
        {
            x = y = speedX = speedY = 0f;
            bool any = false;
            for (int i = 0; i < _told.Count; i++)
            {
                var told = _told[i];
                if (_was.Count == 0 || _was[_was.Count - 1].Age < told.Age) continue; // not so old yet
                _told.RemoveAt(i--);
                if (_was[0].Age > told.Age) continue; // broken here later, or put elsewhere since
                var own = At(told.Age);
                float dx = told.X - own.X, dy = told.Y - own.Y;
                if (dx * dx + dy * dy <= SamePlace * SamePlace) continue;
                float sx = told.SpeedX - own.SpeedX, sy = told.SpeedY - own.SpeedY;
                x += dx;
                y += dy;
                speedX += sx;
                speedY += sy;
                for (int k = 0; k < _was.Count; k++) // the next word is about the shifted one
                {
                    var was = _was[k];
                    was.X += dx;
                    was.Y += dy;
                    was.SpeedX += sx;
                    was.SpeedY += sy;
                    _was[k] = was;
                }
                any = true;
            }
            return any;
        }

        private Moment At(float age)
        {
            int after = _was.FindIndex(was => was.Age >= age);
            var b = _was[after];
            if (after == 0) return b;
            var a = _was[after - 1];
            float part = b.Age > a.Age ? (age - a.Age) / (b.Age - a.Age) : 1f;
            return new Moment
            {
                Age = age, X = a.X + (b.X - a.X) * part, Y = a.Y + (b.Y - a.Y) * part,
                SpeedX = a.SpeedX + (b.SpeedX - a.SpeedX) * part, SpeedY = a.SpeedY + (b.SpeedY - a.SpeedY) * part
            };
        }
    }
}
