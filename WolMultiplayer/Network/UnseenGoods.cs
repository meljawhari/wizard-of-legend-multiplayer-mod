namespace WolMultiplayer.Network
{
    // A shelf can have something else on it as soon as it has sold: a relic fills it again at the same place. Who pressed for what stood there
    // before must not get, and pay, what has come since: the slower of two buyers, or one that presses twice because nothing happens for a
    // round trip. A guest sees the new goods half a round trip later, and its press takes as long to come back. No Unity types here.
    internal static class UnseenGoods
    {
        internal const float NoticeSec = 0.1f; // nobody sees and presses faster than this

        /// <summary>What a shelf has now is not what a press a moment ago was for. Cheaper is.</summary>
        internal static bool AreNew(StoreGoods before, StoreGoods now) =>
            !now.Sold && (before.Sold || before.Id != now.Id || now.Price > before.Price);

        internal static bool PressedForOthers(float thereSinceSec, int roundTripMs) =>
            thereSinceSec < NoticeSec + System.Math.Max(0, roundTripMs) / 1000f;
    }
}
