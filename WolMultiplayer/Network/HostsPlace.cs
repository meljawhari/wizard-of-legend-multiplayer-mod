namespace WolMultiplayer.Network
{
    // Guest: where the host's game lets a wizard come back that falls. The word may be here before the
    // wizard falls on this screen, or after; it counts for one fall. No Unity types: the unit tests link this file.
    internal sealed class HostsPlace
    {
        internal const float KeptSec = 2f; // this screen shows the fall by then, or never

        private RoomPull _place;
        private float _heard;
        private bool _waits;

        internal void Hear(RoomPull place, float now)
        {
            _place = place;
            _heard = now;
            _waits = true;
        }

        internal void Forget() => _waits = false;

        /// <summary>For a wizard that falls now. True once for each word of the host.</summary>
        internal bool Take(float now, out float x, out float y)
        {
            x = _place.X;
            y = _place.Y;
            bool counts = _waits && now - _heard < KeptSec;
            _waits = false;
            return counts;
        }
    }
}
