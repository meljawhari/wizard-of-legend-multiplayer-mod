namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the host's wizards went into a portal, and what this screen does with that news (ExitPortalSync).
    /// News that is here before a load begins is about the floor that is left. News that comes during a load is about the new one, where
    /// the host's game was the first: a portal at the start can take the wizards in the frame in which they arrive.
    /// </summary>
    internal sealed class PortalNews
    {
        internal enum Step { Nothing, Wait, Look, Drop }

        internal const float LookSec = 0.5f;    // the portal can open here a moment later. The move itself takes a second
        internal const float LongestSec = 2f;   // then the host's wizards have long walked on

        private bool _any, _ofNewFloor;
        private float _heardAt, _lookSince;

        internal void Hear(bool loading, float now)
        {
            _any = true;
            _ofNewFloor = loading;
            _heardAt = _lookSince = now;
        }

        internal void Forget() => _any = false;

        /// <summary>In every frame. leaves: the host has gone on to one more floor.</summary>
        internal Step Next(bool loading, bool leaves, float now)
        {
            if (!_any) return Step.Nothing;
            if (!loading) return Step.Look;
            if (!_ofNewFloor || leaves || now - _heardAt >= LongestSec) return Step.Drop;
            _lookSince = now;
            return Step.Wait;
        }

        /// <summary>After a Look that found nothing.</summary>
        internal bool GivesUp(float now) => now - _lookSince >= LookSec;

        internal float Waited(float now) => now - _heardAt;

        /// <summary>Without the time in which this screen was still loading.</summary>
        internal float Looked(float now) => now - _lookSince;
    }
}
