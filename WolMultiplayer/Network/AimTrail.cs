namespace WolMultiplayer.Network
{
    // Where another player aimed, moment by moment, as the news of it came. A copy that casts later than its player looks up where the player aimed at the same moment of the cast.
    // Uses no Unity type.
    internal sealed class AimTrail
    {
        private const int Remembered = 128; // frames; at 240 a second half a second, and a copy is not further behind

        private readonly float[] _at = new float[Remembered], _x = new float[Remembered], _y = new float[Remembered];
        private int _count;
        private float _late;

        internal void Clear()
        {
            _count = 0;
            _late = 0f;
            System.Array.Clear(_at, 0, Remembered);
            System.Array.Clear(_x, 0, Remembered);
            System.Array.Clear(_y, 0, Remembered);
        }

        /// <summary>The copy throws now, so long after its player's word of that throw came. The word leaves at the end of the frame of the throw, with the aim of that very frame: nothing is to be added.</summary>
        internal void CopyThrows(float wordsAgeSec) => _late = wordsAgeSec;

        /// <summary>Where the player aimed at this moment of its cast.</summary>
        internal bool Then(float now, out float x, out float y) => At(now - _late, out x, out y);

        internal void Note(float now, float x, float y)
        {
            int place = _count++ % Remembered;
            _at[place] = now;
            _x[place] = x;
            _y[place] = y;
        }

        /// <summary>The aim at that time. Between two notes it is the way between them: the copy's frames never fall just on them, and the note before would be half a frame old as a rule. Before the first of them: the first, the aim of the press. False: there is none at all.</summary>
        internal bool At(float when, out float x, out float y)
        {
            x = y = 0f;
            if (_count == 0) return false;
            int oldest = System.Math.Max(0, _count - Remembered), i = _count - 1;
            while (i > oldest && _at[i % Remembered] > when) i--;
            x = _x[i % Remembered];
            y = _y[i % Remembered];
            if (i == _count - 1 || _at[i % Remembered] > when) return true;
            int next = (i + 1) % Remembered;
            float part = (when - _at[i % Remembered]) / (_at[next] - _at[i % Remembered]);
            float midX = x + (_x[next] - x) * part, midY = y + (_y[next] - y) * part;
            // Between two opposite ways there is none: the nearer one.
            if (midX * midX + midY * midY >= 0.25f) { x = midX; y = midY; }
            else if (part >= 0.5f) { x = _x[next]; y = _y[next]; }
            return true;
        }
    }
}
