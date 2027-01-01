namespace WolMultiplayer.Network
{
    /// <summary>
    /// The hand of a cast. The game strikes forehand and backhand in turn: every stroke turns one flag of the wizard round. A screen on
    /// which that wizard made one stroke more or fewer has it the wrong way round from then on. So each cast has a name, which all
    /// screens give it alike, and the player's own screen says with it how the flag stood before and after its beginning.
    /// </summary>
    internal static class HandWord
    {
        // [mark 1][before 1][after 1][button 3][press 16][blow 16][count 10]: 48 bits, 6 bytes on the wire.
        internal const ulong Mark = 1UL << 47, Before = 1UL << 46, After = 1UL << 45;
        private const int CountBits = 10, BlowShift = CountBits, PressShift = BlowShift + 16, SkillShift = PressShift + 16;
        internal const int MostCount = 1 << CountBits; // the numbers start over after so many casts of one press, 90 s of the fastest; a copy is six behind at most (ToldHands.Near)

        /// <param name="press">The input with the press, 0 = not known.</param>
        /// <param name="blow">The number of the last hit that stunned the wizard, see SwingCount.</param>
        /// <param name="skill">The button. Two buttons can go down with one input, and the word of the one was taken for the other's: a dash pressed together with
        /// Chaos Lunge came on every other screen as the lunge was over, and never on its player's (moments-random, 282.1 s).</param>
        /// <remarks>All of it, not a sum of it. In 13 bits a Freezing Lunge had the name of a second Water Dash with a press 1882 inputs older: the copy took the word of the lunge for that of
        /// the dash, the button counted as down (HeldCasts.StaysDown), and it left its signature for a dash that nobody had made (landing-cut-versus 2026-12-31_21-52-19, 94.2 s).</remarks>
        internal static ulong NameOf(int skill, ushort press, ushort blow, int count) =>
            press == 0 ? 0UL : Mark | (ulong)(uint)skill << SkillShift | (ulong)press << PressShift | (ulong)blow << BlowShift | (uint)(count & MostCount - 1);

        internal static ulong Of(ulong name, bool before, bool after) =>
            name == 0 ? 0UL : name | (before ? Before : 0UL) | (after ? After : 0UL);

        internal static void Write(System.IO.BinaryWriter w, ulong word)
        {
            w.Write((uint)word);
            w.Write((ushort)(word >> 32));
        }

        internal static ulong Read(System.IO.BinaryReader r) => r.ReadUInt32() | (ulong)r.ReadUInt16() << 32;

        /// <summary>A dash turns no hand, so its word is free to say that it was a plain one, during its cooldown (ColdDashes): the flag after it is the other one. That goes for every dash, also
        /// one that begins later than its press, of which the press can say nothing.</summary>
        internal static ulong OfDash(ulong name, bool before, bool plain) => Of(name, before, before != plain);

        internal static bool IsPlainDash(bool before, bool after) => before != after;

        internal static ulong NameIn(ulong word) => word & ~(Before | After);
    }

    /// <summary>
    /// The cast that the one of a HandWord cut short, and how many steps it had made on its player's own screen: a dash held through the signature of Frost Swing begins only
    /// between two swings, later than its press, which can say nothing of them (InputState.Casts). One byte: the button of the cut cast above, the steps below. No steps is a word too:
    /// a copy that is ahead has made one by then. Not of a basic arcana, whose word would be 0, and that says nothing.
    /// </summary>
    internal static class CutWord
    {
        private const int Shift = 5;
        internal const int MostSteps = (1 << Shift) - 1; // that many or more

        internal static byte Of(int skill, int steps) => skill < 0 || skill >= InputState.Skills || steps < 0 ? (byte)0 : (byte)(skill << Shift | System.Math.Min(steps, MostSteps));

        internal static bool IsOf(byte word, int skill) => word != 0 && word >> Shift == skill;

        /// <summary>How many steps the wizard here has still to make before it ends its cast. unread: it is in the middle of one that is made and not counted yet.</summary>
        internal static int Missing(byte word, int skill, int made, bool unread) =>
            !IsOf(word, skill) ? 0 : System.Math.Max(0, (word & MostSteps) - made - (unread ? 1 : 0));

        /// <summary>The wizard here has made more steps than its player's own screen before the next cast. unread: as in Missing, and that one is too many as well.</summary>
        internal static bool HasMore(byte word, int skill, int made, bool unread) => IsOf(word, skill) && (word & MostSteps) < MostSteps && made + (unread ? 1 : 0) > (word & MostSteps);

        /// <summary>The next step would be one more than on its player's own screen.</summary>
        internal static bool AllMade(byte word, int skill, int made) => HasMore(word, skill, made, true);

        internal static int StepsOf(byte word) => word & MostSteps;
    }

    /// <summary>Counts the casts of one arcana since its last press or the last blow, as SwingCount does.</summary>
    internal struct CastCount
    {
        private ushort _press, _blow;
        private int _count;

        /// <summary>How many there were since this press, or since this blow.</summary>
        internal int Since(ushort press, ushort blow) => press == _press && blow == _blow ? _count : 0;

        /// <summary>The cast that begins next is this one of its player's.</summary>
        internal void GoOnAt(ushort press, ushort blow, int number)
        {
            _press = press;
            _blow = blow;
            _count = number - 1;
        }

        internal ulong Next(int skill, ushort press, ushort blow)
        {
            if (press != _press || blow != _blow) _count = 0;
            _press = press;
            _blow = blow;
            return HandWord.NameOf(skill, press, blow, ++_count);
        }
    }

    /// <summary>What another player's screen has said of the hands of its last casts (InputState.Hand). Not thread safe.</summary>
    internal sealed class ToldHands
    {
        internal const int FreshMs = 1500; // a press can wait here for the end of the cast before
        private const int Remembered = 16;

        private readonly ulong[] _words = new ulong[Remembered];
        private readonly int[] _at = new int[Remembered];
        private readonly byte[] _cuts = new byte[Remembered];
        private readonly ushort[] _saidIn = new ushort[Remembered];
        private int _heard;
        private ulong _last;

        /// <summary>Every input says the last one again.</summary>
        /// <param name="input">The number of the input that says it.</param>
        internal void Hear(ulong word, int nowMs, ushort input, byte cut = 0)
        {
            if (word == _last) return;
            _last = word;
            if ((word & HandWord.Mark) == 0) return;
            int i = _heard++ & (Remembered - 1);
            _words[i] = word;
            _at[i] = nowMs;
            _cuts[i] = cut;
            _saidIn[i] = input;
        }

        /// <summary>
        /// No cast is named before its press, so a word from an older input is another cast's: the numbers of the inputs start over after 18 minutes, and a wizard may have cast nothing since.
        /// While names were sums of 13 bits this was needed all the time: the first swing of the press 254 inputs before had the name of the seventh of a new one: the player's own wizard struck three times, and on every
        /// other screen, the host's too, it made up for a fourth, whose burst can hurt (versus-match 2026-12-31_00-43-53, 256.7 s).
        /// </summary>
        private bool IsSince(int i, ushort press) => unchecked((short)(_saidIn[i] - press)) >= 0;

        /// <param name="name">The cast of the wizard here, 0 = none.</param>
        /// <param name="press">The input with its press.</param>
        internal bool Of(ulong name, ushort press, int nowMs, out bool before, out bool after)
        {
            int i = Find(name, press, nowMs);
            before = i >= 0 && (_words[i] & HandWord.Before) != 0;
            after = i >= 0 && (_words[i] & HandWord.After) != 0;
            return i >= 0;
        }

        /// <summary>What this cast cut short, see CutWord. 0 = nothing that works in steps, or no word of it.</summary>
        internal byte CutBy(ulong name, ushort press, int nowMs)
        {
            int i = Find(name, press, nowMs);
            return i >= 0 ? _cuts[i] : (byte)0;
        }

        internal const int Near = 6; // so many casts a copy may be ahead or behind

        private int NumberOf(int at, int skill, ushort press, ushort blow, int about)
        {
            if (!IsSince(at, press)) return 0;
            ulong word = _words[at];
            for (int number = System.Math.Max(1, about - Near); number <= about + Near; number++)
                if (HandWord.NameOf(skill, press, blow, number) == HandWord.NameIn(word)) return number;
            return 0;
        }

        /// <summary>
        /// The number of the last cast that the player's own wizard made with this press since this blow, of those in a row: another arcana in between ends the row, unless the
        /// wizard here is past it. here: how many it has made. -1: nothing was heard of any, so the player's screen does not say that one is missing here, nor one too many.
        /// </summary>
        internal int LastInARow(int skill, ushort press, ushort blow, int here)
        {
            int last = -1;
            bool another = false;
            if (press == 0) return last;
            for (int back = System.Math.Min(Remembered, _heard); back >= 1; back--)
            {
                int number = NumberOf((_heard - back) & (Remembered - 1), skill, press, blow, here);
                if (number == 0) another = last > 0;
                else if (another && last >= here) break;
                else
                {
                    last = number;
                    another = false;
                }
            }
            return last;
        }

        /// <summary>
        /// Which cast with this button the player's own wizard made right after that one of another button, 0 = not told. A dash cuts a held Water Bounce short, and it goes on after the
        /// slide: a copy that was a throw behind before the dash counts on from its player's number, and does not make up for that throw later.
        /// </summary>
        internal int NumberAfter(ulong other, int skill, ushort press, ushort blow, int about)
        {
            if (other == 0 || press == 0) return 0;
            for (int back = 2; back <= System.Math.Min(Remembered, _heard); back++)
                if (HandWord.NameIn(_words[(_heard - back) & (Remembered - 1)]) == other)
                    return NumberOf((_heard - back + 1) & (Remembered - 1), skill, press, blow, about);
            return 0;
        }

        /// <summary>
        /// The player's own wizard has begun another cast since this one, however long ago: what its newest input says of its look belongs to that. No word of this one: not known, false.
        /// </summary>
        internal bool IsPast(ulong name, ushort press)
        {
            if (name == 0 || _heard == 0 || HandWord.NameIn(_words[(_heard - 1) & (Remembered - 1)]) == name) return false;
            for (int back = 2; back <= System.Math.Min(Remembered, _heard); back++)
            {
                int i = (_heard - back) & (Remembered - 1);
                if (HandWord.NameIn(_words[i]) == name && IsSince(i, press)) return true;
            }
            return false;
        }

        private int Find(ulong name, ushort press, int nowMs)
        {
            if (name == 0) return -1;
            for (int back = 1; back <= System.Math.Min(Remembered, _heard); back++)
            {
                int i = (_heard - back) & (Remembered - 1);
                if (HandWord.NameIn(_words[i]) == name && IsSince(i, press) && unchecked(nowMs - _at[i]) < FreshMs) return i;
            }
            return -1;
        }
    }
}
