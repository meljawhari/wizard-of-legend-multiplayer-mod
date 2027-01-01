using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: shots of the own wizard that ended at an enemy or a wizard here, and which of them the host's word has named. Two alike of one cast can come to it in one step,
    /// and it is chance which one the game lets hit: the other flies on. If the host's was the other one, the two change places (PropSync). Uses no Unity type.
    /// </summary>
    internal sealed class SisterShots
    {
        internal struct Met
        {
            public int Id;          // the seed of its dice
            public string Kind;
            public int Wizard;      // its slot, or -1: an enemy
            public float X, Y;      // where it ended
            public float WayX, WayY, Speed, Turned; // how it flew; degrees
            public float At;
        }

        private const float KeptSec = 1f;
        private const float WaitSec = 0.03f;     // the host's word of the other one would be here with this one
        private const float SameMomentSec = 0.1f;
        private const float SameEnemy = 2f;      // an enemy stands a little elsewhere on each screen

        private readonly List<Met> _met = new List<Met>();
        private readonly Dictionary<int, float> _told = new Dictionary<int, float>();

        internal void Ended(Met shot)
        {
            _met.RemoveAll(m => shot.At - m.At > KeptSec);
            _met.Add(shot);
        }

        /// <summary>The host has said that this shot ended.</summary>
        internal void Told(int id, float now)
        {
            if (_told.Count > 64)
                foreach (int old in new List<int>(_told.Keys))
                    if (now - _told[old] > KeptSec) _told.Remove(old);
            _told[id] = now;
        }

        internal void Clear()
        {
            _met.Clear();
            _told.Clear();
        }

        /// <summary>The host's shot ended at endX, endY; this screen's copy of it is at x, y by now, past that place. Null: no other one ended here in its stead.</summary>
        /// <param name="isTime">False: the word about that one may still come.</param>
        internal Met? InsteadOf(int id, string kind, int wizard, float endX, float endY, float x, float y, float speed, float now, out bool isTime)
        {
            isTime = _told.TryGetValue(id, out float heard) && now - heard >= WaitSec;
            if (speed <= 0f) return null;
            float passed = now - Length(x - endX, y - endY) / speed;
            Met? best = null;
            foreach (var met in _met)
            {
                if (met.Id == id || met.Kind != kind || met.Wizard != wizard || _told.ContainsKey(met.Id) || now - met.At > KeptSec) continue;
                if (Math.Abs(met.At - passed) > SameMomentSec || Length(met.X - endX, met.Y - endY) > SameEnemy) continue;
                if (best == null || Math.Abs(met.At - passed) < Math.Abs(best.Value.At - passed)) best = met;
            }
            return best;
        }

        /// <summary>It has its successor: no other one takes its place.</summary>
        internal void Taken(int id) => _met.RemoveAll(m => m.Id == id);

        private static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
    }
}
