using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A Fire Bounce comes down every 5 units and leaps on, and the recorder writes the goal of each leap as an attack. Somebody or something stood just where it came down: on one screen
        // the ball met it right before the landing and was over, on the other it landed first, began the next leap and was over in the same frame (moments-random-fight 2026-12-31_02-17-51,
        // 84.4 s: 0.5 units and 33 ms apart, one hit on the same enemy) or 67 ms and 1.2 units later (2026-12-31_02-18-57, 65.5 s: an icicle). Nobody sees a leap in that, only the burst, and
        // both have it. A leap that went further is told, and so is one beside which the other screen's ball did not burst.
        private bool LeapThatWasOverAsItBegan(Rec r, bool onHost)
        {
            const string Landed = "FireArrowStart", Burst = "ImpactFire";
            const int OverMs = 80, ApartMs = 150;
            const double Beside = 1, UnitsPerMs = 0.022; // 5 units in 0.23 s
            var (here, there) = onHost ? (_host, _guest) : (_guest, _host);
            bool Sound(Rec s, string name) => s.F[0] == name;
            double Off(Rec a, Rec b) => Away(a.Num(1) - b.Num(1), a.Num(2) - b.Num(2));
            var leap = r.Kind == "snd" ? r : r.F[0] != "-" || r.F[1] != "FireBounce" ? null
                : here.OfItsFrame(here.InOrder("snd"), r.T).Where(s => Sound(s, Landed)).OrderBy(s => Math.Abs(s.T - r.T)).FirstOrDefault();
            return leap != null && Sound(leap, Landed)
                && Between(here.InOrder("snd"), leap.T, leap.T + OverMs).Any(s => Sound(s, Burst) && Off(s, leap) <= Beside / 2 + UnitsPerMs * (s.T - leap.T))
                && Between(there.InOrder("snd"), leap.T - ApartMs, leap.T + ApartMs).Any(s => Sound(s, Burst) && Off(s, leap) <= Beside);
        }
    }
}
