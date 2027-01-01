namespace WolMultiplayer.Network
{
    // Host: who may buy the one cursed relic of a run now. A guest buys on its own screen once it was told yes, and that it did
    // is heard here a round trip later, or seconds later on a bad line. Until then nobody else may: a yes cannot be taken back, so two of them were two relics.
    // It ends with the guest's answer, which always comes, with the guest itself, or with the scene. No Unity types here.
    internal sealed class SaleTurn
    {
        private readonly int[] _allowedFor; // by slot the price, until it has bought or said no
        private int _buyer = -1;

        internal SaleTurn(int slots) { _allowedFor = new int[slots]; }

        internal bool Free => _buyer < 0;

        internal bool Ask(int slot, int price)
        {
            if (!Free || price <= 0) return false;
            _buyer = slot;
            _allowedFor[slot] = price;
            return true;
        }

        /// <summary>The guest says that it has bought. Its price, once for each yes; 0 if it had none.</summary>
        internal int Bought(int slot)
        {
            int price = _allowedFor[slot];
            _allowedFor[slot] = 0;
            return price;
        }

        /// <summary>The guest did not buy after all, or is gone.</summary>
        internal void Ends(int slot)
        {
            if (_buyer == slot) _buyer = -1;
            _allowedFor[slot] = 0;
        }

        /// <summary>Sold, or another scene. What a guest has bought just before that still counts when it is heard.</summary>
        internal void Over() => _buyer = -1;

        internal void Clear()
        {
            _buyer = -1;
            System.Array.Clear(_allowedFor, 0, _allowedFor.Length);
        }
    }
}
