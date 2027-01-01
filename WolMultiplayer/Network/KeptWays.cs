using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Guest: the host's word where to a shot flies off, kept until the shot here is let go too (WeaponsGo). Uses no Unity type.
    internal sealed class KeptWays
    {
        internal const float KeptSec = 2f; // the screens are never so far apart. It is over here, or came to its end in another way

        private struct Word
        {
            public Rebound It;
            public float At;
        }

        private readonly List<Word> _words = new List<Word>();

        internal int Count => _words.Count;

        internal void Keep(Rebound word, float now)
        {
            _words.RemoveAll(w => now - w.At >= KeptSec || w.It.Flight == word.Flight);
            _words.Add(new Word { It = word, At = now });
        }

        /// <summary>The word about this shot, once.</summary>
        internal bool Take(int flight, float now, out Rebound word)
        {
            int found = flight == 0 ? -1 : _words.FindIndex(w => w.It.Flight == flight && now - w.At < KeptSec);
            word = found >= 0 ? _words[found].It : default(Rebound);
            if (found >= 0) _words.RemoveAt(found);
            return found >= 0;
        }

        internal void Clear() => _words.Clear();

        private const int Parts = 256; // of a step of Heading: 1.4 degrees are 0.35 units at the end of the flight, enough to meet a corner that the host's flew past

        /// <summary>The host's word that a weapon goes from there that way. The rest of the way is told where a bounce has its count, which these have not.</summary>
        internal static Rebound Goes(int flight, float x, float y, float wayX, float wayY)
        {
            double steps = Math.Atan2(wayY, wayX) / (2 * Math.PI) * Heading.Steps;
            if (steps < 0) steps += Heading.Steps;
            int all = (int)Math.Round(steps * Parts) % (Heading.Steps * Parts);
            return new Rebound { Flight = flight, Nth = 1, Target = Rebound.Nobody, EnemyId = (ushort)(all % Parts), X = x, Y = y, Way = (byte)(1 + all / Parts) };
        }

        /// <summary>Of length 1.</summary>
        internal static void ReadWay(Rebound word, out float x, out float y)
        {
            double angle = (word.Way - 1 + word.EnemyId / (double)Parts) * 2 * Math.PI / Heading.Steps;
            x = (float)Math.Cos(angle);
            y = (float)Math.Sin(angle);
        }

        /// <summary>The angle up to which a weapon turns as it is let go: once around, and on to its way (ChaosWeapon.FireWeapon).</summary>
        internal static float TurnsTo(float from, float way) => way + (way - from > 0f ? 360f : -360f);
    }
}
