namespace WolMultiplayer.Network
{
    /// <summary>
    /// How deep a purchase is in another one: StoreItem.Buy is called by its overrides. Whether a session is there is asked once, as the call begins. The last guest can drop out in the middle of it
    /// (the transport has its own thread), and a call that was counted is counted down all the same: with the outermost the lent wallet goes back (BuyerPlatinum). Uses no Unity type.
    /// </summary>
    internal sealed class PurchaseDepth
    {
        internal int Calls { get; private set; }

        /// <summary>Whether a call that begins now would be a purchase of its own, and not a part of one.</summary>
        internal bool IsNew => Calls == 0;

        /// <summary>Returns what <see cref="IsDone"/> has to be given.</summary>
        internal bool Begins(bool shared)
        {
            if (shared) Calls++;
            return shared;
        }

        /// <summary>Also after an error. True: that was the outermost, so what was lent for it goes back.</summary>
        internal bool IsDone(bool counted) => counted && Calls > 0 && --Calls == 0;
    }
}
