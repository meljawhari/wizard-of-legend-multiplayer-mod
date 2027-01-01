using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>What Wind Slam keeps, as one number: that it has sent its further slams, how many, and whether its signature is under way.</summary>
    internal static class SentSlams
    {
        internal static float Of(bool sent, int count, bool flying) => count * 4 + (sent ? 2 : 0) + (flying ? 1 : 0);

        internal static void Read(float value, out bool sent, out int count, out bool flying)
        {
            int all = value > 0f ? (int)value : 0;
            sent = (all & 2) != 0;
            flying = (all & 1) != 0;
            count = all / 4;
        }
    }

    /// <summary>The way of a basic arcana's last strike as one number, never below 0: 0 before the first strike, else its degrees, above 0 and up to 360.</summary>
    internal static class StrikeWay
    {
        internal static float Of(float x, float y)
        {
            if (x * x + y * y < 0.0001f) return 0f;
            float degrees = (float)(Math.Atan2(y, x) * 180.0 / Math.PI);
            return degrees > 0f ? degrees : degrees + 360f;
        }

        internal static void Read(float value, out float x, out float y)
        {
            bool none = !(value > 0f);
            x = none ? 0f : (float)Math.Cos(value * Math.PI / 180.0);
            y = none ? 0f : (float)Math.Sin(value * Math.PI / 180.0);
        }
    }

    /// <summary>
    /// Guest: what one arcana remembers from one cast to the next, as it was before each of the last casts here. A cast that the host's
    /// wizard never made is taken out of that row, so that the next one begins with what the host's begins with. Uses no Unity type.
    /// </summary>
    internal sealed class CastMemory
    {
        internal const int Most = 8; // casts; a refusal comes within a round trip
        private const int LaterBy = 600; // inputs: a press that is farther ahead is an old one, from more than nine minutes ago (Numbers.Far)

        private struct One
        {
            public ushort Press;
            public int Number; // of the casts with this press, from 1
            public float Before;
        }
        private readonly List<One> _casts = new List<One>();

        internal void Clear() => _casts.Clear();

        /// <returns>What the arcana begins with: another value than now if CutThere has counted this cast already.</returns>
        internal float Begins(ushort press, int number, float now)
        {
            int i = Find(press, number);
            if (i >= 0)
            {
                now = _casts[i].Before;
                _casts.RemoveRange(i, _casts.Count - i);
            }
            if (_casts.Count == Most) _casts.RemoveAt(0);
            _casts.Add(new One { Press = press, Number = number, Before = now });
            return now;
        }

        /// <summary>
        /// The host's wizard was hit out of this cast. It counts also if it never began here (the wizard was stunned here first), and it
        /// turned as often as the host's.
        /// </summary>
        /// <param name="turned">The host's cast has turned it round an odd number of times.</param>
        /// <param name="sets">What a cast sets it to, if it does not turn it.</param>
        /// <returns>True if the arcana has to remember something else now.</returns>
        internal bool CutThere(ushort press, int number, bool turns, bool turned, float sets, ref float now)
        {
            float was = now;
            int i = Find(press, number);
            if (i < 0)
            {
                i = _casts.FindIndex(c => c.Press == press ? c.Number > number : unchecked((ushort)(c.Press - press)) < LaterBy);
                if (i < 0) i = _casts.Count;
                if (_casts.Count == Most)
                {
                    if (i == 0) return false; // too long ago
                    _casts.RemoveAt(0);
                    i--;
                }
                _casts.Insert(i, new One { Press = press, Number = number, Before = i < _casts.Count ? _casts[i].Before : now });
                if (!turns && i == _casts.Count - 1) now = sets;
            }
            if (turns)
            {
                bool turnedHere = (i == _casts.Count - 1 ? now : _casts[i + 1].Before) != _casts[i].Before;
                if (turnedHere != turned) Turn(i + 1, ref now);
            }
            return now != was;
        }

        private int Find(ushort press, int number) => press == 0 ? -1 /* not known */ : _casts.FindIndex(c => c.Press == press && c.Number == number);

        /// <summary>The host never made the first cast of this press; andLater: nor any other with it.</summary>
        /// <param name="turns">Each cast turns it round (true) or sets it anew, whatever it was (false).</param>
        /// <param name="now">What the arcana remembers now; what it should.</param>
        /// <returns>True if that is something else.</returns>
        internal bool NeverMade(ushort press, bool andLater, bool turns, ref float now)
        {
            float was = now;
            for (int i = _casts.Count - 1; i >= 0; i--)
                if (_casts[i].Press == press && (andLater || _casts[i].Number == 1)) TakeOut(i, turns, ref now);
            return now != was;
        }

        /// <summary>The host never made exactly this cast. The same word can come several times.</summary>
        internal bool NeverMadeThis(ushort press, int number, bool turns, ref float now)
        {
            float was = now;
            int i = Find(press, number);
            if (i >= 0) TakeOut(i, turns, ref now);
            return now != was;
        }

        private void TakeOut(int i, bool turns, ref float now)
        {
            float before = _casts[i].Before;
            bool isLast = i == _casts.Count - 1;
            bool turned = (isLast ? now : _casts[i + 1].Before) != before;
            _casts.RemoveAt(i);
            if (isLast) now = before;
            else if (!turns) SetBefore(i, before); // the cast after it has set it anew already
            else if (turned) Turn(i, ref now);
        }

        private void Turn(int from, ref float now)
        {
            for (int n = from; n < _casts.Count; n++) SetBefore(n, 1f - _casts[n].Before);
            now = 1f - now;
        }

        private void SetBefore(int i, float before)
        {
            var one = _casts[i];
            one.Before = before;
            _casts[i] = one;
        }
    }
}
