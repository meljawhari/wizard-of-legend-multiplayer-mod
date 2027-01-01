namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: a release says how many casts its player's wizard began with that press. If the player had not heard of the last blow by then, some of them can be casts that the wizard here
    /// never began, and it owes none of those: once it was stunned, it has begun all that it will of what came before. So the count is no higher than what had begun here as it was hit.
    /// The other guests are told that number too. No Unity types.
    /// </summary>
    internal sealed class ReleaseCounts
    {
        private readonly ushort[] _arrived = new ushort[InputState.Skills]; // the last press of each button that came
        private readonly ushort[] _press = new ushort[InputState.Skills];   // that the wizard here had last cast with at the blow
        private readonly int[] _begun = new int[InputState.Skills];         // and how often
        private ushort _blow; // 0 = none yet

        /// <summary>This blow has just stunned or frozen the wizard. Then Had for each button.</summary>
        internal void Blow(ushort number) => _blow = number;

        internal void Had(int skill, ushort press, int casts)
        {
            _press[skill] = press;
            _begun[skill] = casts;
        }

        /// <summary>With each press and release, in turn: how many casts it says.</summary>
        internal byte Of(ushort pressed, ushort released, ushort seq, ushort blowThere, byte casts)
        {
            InputState.NotePresses(_arrived, pressed, seq);
            int up = InputState.FirstSkill(released);
            if (up < 0 || casts == 0 || casts == InputState.ByFallen || _blow == 0 || blowThere == _blow || _press[up] == 0 || _press[up] != _arrived[up]) return casts;
            return (byte)System.Math.Min((int)casts, _begun[up]);
        }

        internal void Clear()
        {
            _blow = 0;
            System.Array.Clear(_arrived, 0, _arrived.Length);
            System.Array.Clear(_press, 0, _press.Length);
            System.Array.Clear(_begun, 0, _begun.Length);
        }
    }
}
