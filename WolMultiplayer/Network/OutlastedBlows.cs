namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: for each wizard the last blow that did not stop its signature (StunnedInput.SignatureOutlasts), with that cast. Should the host say that it did not
    /// make this very cast, the blow stuns after all. Kept without the cast, it lay there for the rest of the session once the host had made it, and the next
    /// refused cast of any arcana ended in a stun that nobody else saw. Uses no Unity type.
    /// </summary>
    internal sealed class OutlastedBlows<T> where T : class
    {
        private struct Kept
        {
            public T? Blow;
            public int Skill;
            public ushort Press;
        }

        private struct Shown
        {
            public T? Blow;
            public float Since, Sec;
        }

        private readonly Kept[] _kept;
        private readonly Shown[] _shown;

        internal OutlastedBlows(int slots)
        {
            _kept = new Kept[slots];
            _shown = new Shown[slots];
        }

        /// <summary>This blow stuns the wizard here from now on, for so long.</summary>
        internal void Stuns(int slot, T blow, float now, float sec) => _shown[slot] = new Shown { Blow = blow, Since = now, Sec = sec };

        /// <summary>
        /// Its signature begins here. Out of a stun that is not over: the blow came first on this screen, and has to go on should the host refuse the signature. It was
        /// forgotten, and a friend's copy stood free while the host's was stunned (stun-edge-versus 2026-12-31_10-24-33 and 14-44-25, signature-refused, the other guest).
        /// </summary>
        internal void SignatureBegins(int slot, int skill, ushort press, float now)
        {
            if (_shown[slot].Blow is T blow && LeftOf(slot, blow, now) > 0f) Keep(slot, blow, skill, press);
        }

        /// <summary>What part of the whole stun is left: 1 for a blow that has not stunned here at all.</summary>
        internal float LeftOf(int slot, T blow, float now)
        {
            var shown = _shown[slot];
            if (!ReferenceEquals(shown.Blow, blow) || shown.Sec <= 0f) return 1f;
            return System.Math.Max(0f, 1f - (now - shown.Since) / shown.Sec);
        }

        internal void Keep(int slot, T blow, int skill, ushort press) => _kept[slot] = new Kept { Blow = blow, Skill = skill, Press = press };

        /// <summary>The host did not make this cast. The blow that has to stop it now, once, or null.</summary>
        internal T? Refused(int slot, int skill, ushort press)
        {
            var kept = _kept[slot];
            if (kept.Blow == null || kept.Skill != skill || kept.Press != press) return null;
            Forget(slot);
            return kept.Blow;
        }

        /// <summary>
        /// With each news of the host's wizard. hostCasts: the button of the arcana that it casts, or -1. skill, press: what the wizard here is casting, or -1.
        /// The blow is over when the host has made the cast too, or when the cast is over here.
        /// </summary>
        internal void Hear(int slot, int hostCasts, int skill, ushort press)
        {
            var kept = _kept[slot];
            if (kept.Blow != null && (hostCasts == kept.Skill || skill != kept.Skill || press != kept.Press)) Forget(slot);
        }

        internal bool Holds(int slot) => _kept[slot].Blow != null;

        internal void Forget(int slot) => _kept[slot] = default(Kept);

        /// <summary>Another wizard in this slot.</summary>
        internal void ForgetWizard(int slot)
        {
            Forget(slot);
            _shown[slot] = default(Shown);
        }

        internal void Clear()
        {
            System.Array.Clear(_kept, 0, _kept.Length);
            System.Array.Clear(_shown, 0, _shown.Length);
        }
    }
}
