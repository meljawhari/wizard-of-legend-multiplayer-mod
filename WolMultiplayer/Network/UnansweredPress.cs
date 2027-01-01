namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: one button of a guest's wizard. Its last press was a cast on the player's own screen; has the wizard here cast with it? If it never does, whatever held it back (a cooldown
    /// that has longer to go than a press waits, no charge, a swarm that is still out, a menu, an empty slot), the guests are told so, and take the cast back. Asked before each turn
    /// of the wizard. The game says nothing itself: it asks each arcana whether it is ready, each kind in its own way, and passes on. Uses no Unity type.
    /// </summary>
    internal sealed class UnansweredPress
    {
        private ushort _given, _owed;

        /// <summary>
        /// A press that met a stun, a standstill or a pull is told with 32 bits, one for each of the newest inputs (StunnedInput.Stunned). After a standstill of the host the count jumps to
        /// the newest input, up to all that came meanwhile: then the bit was gone with the next frame. So it is said of its button too, which holds longer, once that is up.
        /// </summary>
        /// <param name="told">The wizard is stunned, or the press was ignored (NetManager.PressIgnored): if it was given to the wizard just now, it did nothing. Not one that was only left out: that can be a cast yet (OrdersTests.TwoButtonsAtOnce).</param>
        /// <returns>True once: say it.</returns>
        internal bool SaysAgain(ushort press, bool told, int casts, bool down)
        {
            bool isNew = press != _given;
            _given = press;
            if (press == 0 || casts > 0)
            {
                _owed = 0;
                return false;
            }
            if (isNew) _owed = told ? press : (ushort)0; // an older one: StunnedInput.StunBegins
            if (_owed == 0 || down) return false;
            _owed = 0;
            return true;
        }

        // A wizard that stands takes a press at once or never. One that was busy can take it as that ends, or be given it once more (HeldCasts), and the end of the cast is some frames off.
        internal const int BusyMs = 250;

        private ushort _press;
        private bool _open, _stood;
        private int _overSince = -1;

        /// <param name="press">The last press of this button that the wizard has been given, 0 = none.</param>
        /// <param name="there">It was a cast on its player's own screen.</param>
        /// <param name="casts">The casts that the wizard here has begun with it.</param>
        /// <param name="told">The guests hear of it in another way: it was left out, or met a stun (StunnedInput).</param>
        /// <param name="free">The wizard stands or walks.</param>
        /// <param name="down">The button is down for it.</param>
        /// <returns>True once: the wizard has not cast with this press and will not.</returns>
        internal bool BeganNothing(ushort press, bool there, int casts, bool told, bool free, bool down, int nowMs)
        {
            if (press != _press)
            {
                _press = press;
                _open = press != 0;
                _stood = free;
                _overSince = -1;
                if (told) _open = false;
                return false; // the wizard reads it in the turn that comes now
            }
            if (!_open) return false;
            if (casts > 0 || told)
            {
                _open = false;
                return false;
            }
            if (!there) return false; // its release can still say that it was one
            if (!_stood)
            {
                if (!free && down) _overSince = -1;
                else if (_overSince < 0) _overSince = nowMs & int.MaxValue;
                if (_overSince < 0 || unchecked((nowMs & int.MaxValue) - _overSince) < BusyMs) return false;
            }
            _open = false;
            return true;
        }
    }
}
