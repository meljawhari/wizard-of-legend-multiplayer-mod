using System;

namespace WolMultiplayer.Network
{
    // Guest: when a Chaos Weapon that a cast let go here belongs back at its wizard (WeaponsBack). Uses no Unity type.
    internal static class WeaponsLetGo
    {
        private const float LeastSec = 0.02f; // a clock of the game with nothing left would never strike

        /// <summary>Whether the host's cast had told the game that it works, which is when a weapon goes, before something cut it short. saysSoFirst: an arcana that
        /// works in parts and says so with the first (darts, a volley, Fire Bombard). The others say it as they are done.</summary>
        internal static bool HadLetGo(bool fired, byte made, bool saysSoFirst) => fired || saysSoFirst && made > 0;

        /// <summary>What is left of a time that would have run on.</summary>
        internal static float StillLeft(float then, float ago) => Math.Max(LeastSec, then - ago);
    }
}
