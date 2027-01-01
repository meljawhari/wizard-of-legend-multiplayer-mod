namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: another player's signature that was told in a dash (InputState.ToSign) and had not begun yet. It begins on all screens after the dash, if the button is still down then.
    ///   - Until the host's wizard casts it or its player says so, that button of the copy counts as up. The news that a tap was over can be lost: the copy cast the signature alone.
    ///   - The host's wizard has begun it, and the copy is still in the dash. The host's was struck out of its own and cast out of the stun, and the news of that blow was lost here.
    ///     Then it is owed until the copy is out of the air.
    /// Both: OrdersTests, a signature in a dash.
    /// </summary>
    internal sealed class ToldSignature
    {
        internal const float OwedSec = 0.5f; // longer than any dash and its slide

        private ushort _press;
        private float _since;

        /// <summary>The button of the last one that the host's wizard has begun.</summary>
        internal int Skill { get; private set; } = -1;

        internal static bool Waits(bool toSign, int castsHere, bool told) => toSign && castsHere == 0 && !told;

        /// <summary>With each news in which the host's wizard casts it. press: the one that told of it.</summary>
        internal void HostCasts(int skill, ushort press, float now)
        {
            if (press == _press && skill == Skill) return;
            Skill = skill;
            _press = press;
            _since = now;
        }

        /// <summary>press, castsHere: the last press of that button here, and what the copy cast with it. can: it is not in the air, and in no stun.</summary>
        internal bool Comes(ushort press, int castsHere, bool can, float now) => Skill >= 0 && press != 0 && press == _press && castsHere == 0 && can && now - _since <= OwedSec;

        internal void Clear()
        {
            Skill = -1;
            _press = 0;
            _since = 0f;
        }
    }
}
