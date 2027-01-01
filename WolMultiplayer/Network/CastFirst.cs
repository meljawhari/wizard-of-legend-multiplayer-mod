namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the host's wizard cast and was ended in its first frames, and the copy here has the press but has not read it. After a standstill the press and the
    /// news of that end come in one frame. The end waits until the copy has begun, so that its beginning is seen and heard here too: of a blow (HeldHits), and of
    /// a fall, a death and a pull (PlayerStateSync), which every news of the wizard says again.
    /// </summary>
    internal sealed class CastFirst
    {
        internal const float LongestSec = 0.05f; // the press has its turn in the next frame

        private CastId _cast;
        private float _since;
        private WaitedFrames _frames;

        /// <summary>With every news of such an end. waits: that press is still to be read, by a wizard that can cast.</summary>
        internal bool Holds(CastId cut, bool waits, float now, CastStep step = CastStep.Unheard)
        {
            if (!waits || !IsFirst(cut)) return false;
            if (!cut.Equals(_cast))
            {
                _cast = cut;
                _since = now;
                _frames = default(WaitedFrames);
            }
            _frames.Reach(step);
            return _frames.IsTurnToCome(now) || now - _since < LongestSec;
        }

        /// <summary>
        /// Whether the copy can begin the cast of a press that is still to come: it is free, or slides after a dash, or is in another cast. On the host the press cut that one
        /// short: a dash out of a volley of fire arcs, and a blow 3 ms later. Only a free copy waited, so both guests saw the blow alone, and four shards flew on the host
        /// that nobody else saw (moments-random-versus 2026-12-29_08-20-18, 245.9 s). castingHere: the button of the arcana that the copy casts, or -1.
        /// stunned: by a blow from before that cast. On the host that stun was over, or there would have been no cast, and the press ends it here too (StunnedInput.EndsStun). A guest stood
        /// still for 283 ms, and in that time a wizard came out of a stun, threw its axe and was hit again. The axe flew on for 0.3 s and struck three enemies, and that guest never had it
        /// (versus-match-chaos 2026-12-30_00-37-58, 145.2 s).
        /// </summary>
        internal static bool StillComes(bool freeOrSliding, bool stunned, int castingHere, int cut) => freeOrSliding || stunned || castingHere >= 0 && castingHere != cut;

        /// <summary>
        /// The copy has met that very press and cast nothing with it: it was told that the press did nothing on its player's own screen, whose stun ended a moment after the host's.
        /// A copy that is free casts with the host's first news of the cast. A blow in the first frames of it came before that news: a Thunder Dash was
        /// hit 34 ms after its beginning, and its lightning struck on two of three screens (moments-random-fight 2026-12-30_09-12-03, 61.5 s).
        /// So the end that names the cast is news of it too.
        /// </summary>
        internal static bool IsOwed(CastId cut, ushort lastPress, int castsWithIt) => IsFirst(cut) && lastPress != 0 && cut.Press == lastPress && castsWithIt == 0;

        /// <summary>
        /// The press of that cast is not even here: it goes by another way than the blow, and is said again until it is confirmed. The host's wizard cast Chaos Drop and was hit in the same picture. Both guests had
        /// the blow first, and nobody saw the clone that struck on for a second and hurt one of them (moments-versus at 120 pictures a second 2026-12-31_16-46-40, 82.0 s).
        /// </summary>
        /// <param name="newest">The newest input that is here of this wizard.</param>
        internal static bool IsUnheard(ushort press, ushort newest) => press != 0 && unchecked((short)(press - newest)) > 0;

        internal void Clear()
        {
            _cast = default(CastId);
            _frames = default(WaitedFrames);
        }

        /// <summary>A later cast of one press comes from the button that is held, and no press is waited for.</summary>
        internal static bool IsFirst(CastId cut) => cut.IsKnown && cut.Number == 1;
    }

    /// <summary>How far the press of such a cast has come here: not heard yet, heard and still to have its turn, or met without a cast, which the copy begins now.</summary>
    internal enum CastStep { Unheard, Waits, Owed }

    /// <summary>
    /// A press has its turn in one frame, and the wizard casts in the next. So the end of that cast waits for those two frames, however long they are: after one of half a second a wait of
    /// 0.05 s was over in the very frame of the press's turn, between the end of the stun and the cast. The blow stunned the copy anew, and no axe was ever thrown
    /// (cast-after-stun 2026-12-30_13-12-56, all three times).
    /// </summary>
    internal struct WaitedFrames
    {
        private float _seenAt; // the time of a frame is the same all through it
        private int _seen;
        private CastStep _step;

        /// <summary>The next step has its two frames too. A press was heard 0.05 s after the blow that ended its cast, as the host had stood still for 0.89 s: the copy was told to begin
        /// that cast in the very frame in which the wait was over, and nobody there saw the clone (blow-before-press-versus 2026-12-31_18-36-12, 17.7 s). At most three times two frames.</summary>
        internal void Reach(CastStep step)
        {
            if (step <= _step) return;
            _step = step;
            _seen = 0;
        }

        internal bool IsTurnToCome(float now)
        {
            if (_seen == 0 || now != _seenAt) _seen++;
            _seenAt = now;
            return _seen <= 2;
        }
    }
}
