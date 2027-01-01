namespace WolMultiplayer.Network
{
    /// <summary>
    /// An arcana that does something every 0.1 s for as long as its button is held (UseChaosBall: a charge, then three needles).
    /// The release comes to every screen, but each one has its own clock for the beats: a release beside a beat gave one more on one
    /// screen. So the player's own screen counts, and says so in the byte that also numbers the shots of a volley
    /// (InputState.Shot); the others beat when they are told to. No Unity types: the unit tests link this file.
    /// </summary>
    internal struct OwnBeats
    {
        internal const byte Mark = 0x40, LetGoMark = 0x80; // no volley has 64 shots
        internal const int Most = 31;

        private int _beats;
        private bool _letGo;

        internal void Begins()
        {
            _beats = 0;
            _letGo = false;
        }

        internal void Beats() { if (_beats < Most) _beats++; }

        /// <summary>It was held as long as it can be and went off by itself, with the button still down.</summary>
        internal void LetsGo() => _letGo = true;

        internal byte Word => (byte)(Mark | _beats | (_letGo ? LetGoMark : 0));
    }

    /// <summary>The same arcana of another player's wizard.</summary>
    internal struct ToldBeats
    {
        private const int Unknown = -1;
        internal const int Ahead = 4; // beats: more than a slow frame or a late press makes. Nobody gets a full ball by saying so

        private int _beats, _told, _due;
        private byte _old; // what was said about the cast before; 0 = nothing
        private byte _cast; // the last one of the player's own screen that was one here
        private bool _letGo;

        /// <param name="word">What the newest input says as the cast begins here. It can still be about the last cast.</param>
        /// <param name="casts">How many the player's own screen has begun by then (Count). One more: the word is about this one, also if that is let go there
        /// already. It was taken for an old one, and the own clock decided about the last beat.</param>
        internal void Begins(byte word, byte casts)
        {
            _beats = _due = 0;
            _told = Unknown;
            _letGo = false;
            _old = 0;
            bool isNew = casts != _cast && (word & OwnBeats.Mark) != 0;
            _cast = casts;
            if (isNew) Hear(word, casts);
            else if (word == OwnBeats.Mark) _told = 0;
            else _old = word;
        }

        /// <summary>Counts the casts by the words of all inputs, one after the other: each begins with a word without a beat.</summary>
        internal static byte Count(byte casts, byte before, byte word) => word == OwnBeats.Mark && before != word ? (byte)(casts + 1) : casts;

        internal void Hear(byte word, byte casts)
        {
            if ((word & OwnBeats.Mark) == 0 || word == _old && casts == _cast) return;
            _old = 0;
            _cast = casts;
            _told = word & OwnBeats.Most;
            _letGo = (word & OwnBeats.LetGoMark) != 0;
        }

        /// <summary>The clock here says that a beat is due.</summary>
        internal void Due() => _due++;

        /// <summary>Whether it takes place. Without any word of this cast the clock has to do.</summary>
        internal bool MayBeat => _told == Unknown || _beats < _told;

        /// <summary>
        /// Whether the next beat is of the kind that the clock here asks for: the first ones charge, those after them shoot (UseChaosBall). The clock knows only that
        /// one is due. While it still charged, the word of the first shot was there, and that beat went into a ball that was full: three needles fewer.
        /// </summary>
        /// <param name="charges">How many beats fill the ball.</param>
        internal bool IsNext(bool shoots, int charges) => _told == Unknown || shoots == _beats >= charges;

        internal bool Owes => IsBehind && _beats < _due + Ahead;

        /// <summary>The same on a guest, which decides nothing: it need not doubt what was told.</summary>
        internal bool IsBehind => _beats < _told;

        /// <summary>How many there were on the player's own screen, by the newest word; none said: 0.</summary>
        internal int Told => _told == Unknown ? 0 : _told;

        /// <summary>How many there were here.</summary>
        internal int Beats => _beats;

        internal void Beat() => _beats++;

        /// <summary>On its player's own screen it went off by itself, after all the beats that were told.</summary>
        internal bool LetGo => _letGo && _beats >= _told;

        /// <summary>Going off by itself is the player's own screen's decision, if that says anything.</summary>
        internal bool MayLetGo => _told == Unknown || LetGo;
    }
}
