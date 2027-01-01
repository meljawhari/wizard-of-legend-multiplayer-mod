namespace WolMultiplayer.Network
{
    /// <summary>
    /// The game begins the signature while its button is down, also out of a stun and long after the press: the meter can fill, or the cast before it end, on each
    /// screen at another time. So the own wizard alone goes by the button. When it begins without a press that has told of it, the player's game tells a new one
    /// (InputState.Signed), under a number of its own, and the other screens begin by that press only (PressQueue.WasSignature).
    /// </summary>
    internal sealed class SignatureStart
    {
        private int _toldSkill = -1;
        private ushort _told;

        /// <summary>The button whose signature begins in this frame without a press, or -1.</summary>
        internal int Skill { get; private set; } = -1;

        /// <summary>The own wizard is about to begin it. down: the button goes down in this frame, and that is still to be sent. press, casts: the last one that was sent.</summary>
        internal void Begins(int skill, bool down, ushort press, int casts) =>
            Skill = down || (_toldSkill == skill && _told == press && casts == 0) ? -1 : skill;

        /// <summary>It did not after all, or the press has been sent.</summary>
        internal void Over() => Skill = -1;

        /// <summary>This input was sent. signs: the button whose press in it was the signature, or -1.</summary>
        internal void Sent(ushort seq, int signs)
        {
            if (signs < 0) return;
            _toldSkill = signs;
            _told = seq;
        }

        /// <summary>
        /// Whether a copy of another player's wizard begins its signature. signs: its last press was the signature. down: that button goes down in this frame.
        /// hostMayUse: by the newest news it is ready on the host, or that wizard casts. Without it only the press itself counts, which can be there before the news. A button that is
        /// merely held did not: the host's wizard had used the signature and was frozen out of it at once, the copy met the late press in the ice and cast it whole after the thaw.
        /// </summary>
        internal static bool CopyBegins(bool signs, bool down, bool hostMayUse) => signs && (down || hostMayUse);

        /// <summary>
        /// The cooldown of an arcana begins, and it has to be over at once. As the meter fills the game ends the cooldown of the signature's arcana. A player cast it just before
        /// the meter was full there, on the host it was full just before the cast: 0 for the player and 2.05 s on the host, which then refused the next cast
        /// (moments-random 2026-12-29_13-27-49, 87.3 s, Earth Wheel). So with a full meter it has none, whichever came first. On every screen, the player's own too: a press that is
        /// repeated, or let go in the same frame, casts it as an ordinary one there with a full meter.
        /// </summary>
        /// <param name="healsInstead">With the relic that gives health for a full meter it is an arcana like the others.</param>
        internal static bool NeedsNoRest(bool full, bool isItsArcana, bool asSignature, bool healsInstead) => full && isItsArcana && !asSignature && !healsInstead;

        internal void Clear()
        {
            Skill = _toldSkill = -1;
            _told = 0;
        }
    }
}
