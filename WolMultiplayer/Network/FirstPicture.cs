using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// What an attack touched before its first picture was there (FreshStrikes.cs). Uses no Unity type.
    /// </summary>
    internal sealed class FirstPicture<TAttack, TTouched> where TAttack : class
    {
        private struct Fresh
        {
            public TAttack Attack;
            public int MadeIn;
            public List<TTouched>? Touched;
        }
        private readonly List<Fresh> _fresh = new List<Fresh>();

        /// <summary>Made after the pictures of this frame were moved on.</summary>
        internal void Made(TAttack attack, int frame) => _fresh.Add(new Fresh { Attack = attack, MadeIn = frame });

        /// <summary>Whether this touch waits until the attack has its first picture.</summary>
        internal bool Waits(TAttack attack, TTouched touched)
        {
            for (int i = 0; i < _fresh.Count; i++)
            {
                var fresh = _fresh[i];
                if (!ReferenceEquals(fresh.Attack, attack)) continue;
                (fresh.Touched ??= new List<TTouched>()).Add(touched);
                _fresh[i] = fresh;
                return true;
            }
            return false;
        }

        /// <summary>The pictures of this frame have been moved on: what was made in an earlier one has its own now, and each of its touches is told once.</summary>
        internal void PicturesAreThere(int frame, Action<TAttack, TTouched> touch)
        {
            for (int i = _fresh.Count - 1; i >= 0; i--)
            {
                var fresh = _fresh[i];
                if (fresh.MadeIn >= frame) continue;
                _fresh.RemoveAt(i); // first: a touch can throw
                if (fresh.Touched != null) foreach (var one in fresh.Touched) touch(fresh.Attack, one);
            }
        }
    }
}
