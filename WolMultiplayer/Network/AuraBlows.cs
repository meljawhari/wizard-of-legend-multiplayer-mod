using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>Guest: from where the last blows of the basic arcana came with which an Electric Aura may strike. Whether it does, and which way, is the host's word
    /// (ShotEvent.AuraStrikes), which names the blow. Uses no Unity type.</summary>
    internal sealed class AuraBlows
    {
        internal const int Most = 16; // a word is a round trip behind at most, and a series of blows takes longer. Those that the host did not strike with stay until then

        private struct Blow
        {
            public byte Wizard, Number;
            public ushort Press;
            public float X, Y;
        }

        private readonly List<Blow> _blows = new List<Blow>();

        internal void Came(byte wizard, ushort press, byte number, float x, float y)
        {
            _blows.RemoveAll(b => b.Wizard == wizard && b.Press == press && b.Number == number);
            if (_blows.Count >= Most) _blows.RemoveAt(0);
            _blows.Add(new Blow { Wizard = wizard, Press = press, Number = number, X = x, Y = y });
        }

        /// <summary>The place of the blow that this word is about. A blow strikes once.</summary>
        internal bool Take(ShotPlace word, out float x, out float y)
        {
            int i = _blows.FindIndex(b => word.IsAuraOf(b.Wizard, b.Press, b.Number));
            x = i < 0 ? 0f : _blows[i].X;
            y = i < 0 ? 0f : _blows[i].Y;
            if (i >= 0) _blows.RemoveAt(i);
            return i >= 0;
        }

        internal void Clear() => _blows.Clear();
    }
}
