namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: an enemy that a card brings lies there inactive until this screen's card has opened. With frames of 200 ms and more that took up
    /// to 1.3 s longer than on the host: the enemy was already fighting and being hit there. Uses no Unity type.
    /// </summary>
    internal sealed class CardWait
    {
        // A card opens in steps, a big enemy's in ten, and each waits for the next frame: at 20 to 30 frames a second it can be about so much later.
        internal const float UsualSec = 0.15f;

        /// <summary>
        /// Whether a card may ask its picture if it is laid out. The mod lays cards in a LateUpdate, and the engine moves the pictures on only between the Updates and
        /// the LateUpdates of a frame: in the next Update the picture is still the one of the card's last use.
        /// </summary>
        internal static bool MayAskPicture(int laidIn, int frame) => frame > laidIn + 1;

        private int _first = -1;
        private float _since = -1f;

        /// <summary>Asked in every frame. True: the host's has got up, and this screen's card is late.</summary>
        /// <param name="attacks">The newest state is more than standing and walking: that shows at once, or it is over before the card has opened.</param>
        /// <param name="state">The number of the newest state that the host told, -1: none yet. It changes when the enemy gets up, not before.</param>
        internal bool IsLate(int state, bool attacks, float now)
        {
            if (state < 0) return false;
            if (_first < 0) _first = state;
            if (state == _first) return false;
            if (_since < 0f) _since = now;
            return attacks || now - _since >= UsualSec;
        }
    }
}
