#if DEBUG
namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// How far a wizard got in its cast, seen once in each picture. The first picture after the cast counts too: only that one shows where it came to. A Vine Dash of 5 units ended in a
    /// frame of 91 ms on the host. The last picture within the cast had it at 1.94 there and at 4.62 on the guest, the next at 5.06 and 5.00 (at-rest-1 2026-12-31_00-45-09, 91.4 s).
    /// What comes after that, a slide, is no part of the cast.
    /// </summary>
    internal struct FarthestInCast
    {
        private bool _wasCasting;

        internal float Far { get; private set; }

        internal void See(bool casting, float away)
        {
            if ((casting || _wasCasting) && away > Far) Far = away;
            _wasCasting = casting;
        }
    }
}
#endif
