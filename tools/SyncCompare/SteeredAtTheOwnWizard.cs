using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A flame or super rogue's shuriken steers at its wizard for three quarters of a second (Shuriken.HandleHomingMovement), on each screen at where that wizard is there. The own wizard is further on
        // its way on its player's screen than on the host by what the line takes. At 200 ms it ran 3.1 units ahead; the shuriken missed it on both screens and burst at the same wall, 1.6 units further the
        // way that it ran (fault-wan-200+fps120 2027-01-02_12-56-19, 56.6 s). Only a shuriken thrown alike, at the guest's own wizard, that met nobody on either screen, and whose ends lie apart to the
        // side to which that wizard was ahead at the same age of the flight, and by less than it was.
        private bool EndOfAShurikenThatSteeredAtTheOwnWizard(Rec h, Rec g)
        {
            const int FlightMs = 2000, AsLongMs = 100, StepMs = 10;
            const double AtItsEnd = 0.5, SamePlace = 0.1, SameWay = 3, AtIt = 5, MetNobody = 1.5, SameSide = 15, Middle = 0.85;
            if (_guest.Slot == "0" || g.F[0] != h.F[0]) return false;
            string own = _guest.Slot;
            return Ending(_guest, g).Any(mine => Ending(_host, h).Any(theirs => mine.F[0] == theirs.F[0] && mine.F[1] == theirs.F[1] && Off(mine, 2, theirs, 2) <= SamePlace
                && Math.Abs((g.T - mine.T) - (h.T - theirs.T)) <= AsLongMs
                && TurnOf(_guest, mine) is { } way && TurnOf(_host, theirs) is { } its && Says(way) && Says(its) && Math.Abs(Math.IEEERemainder(way.Num(0) - its.Num(0), 360)) <= SameWay
                && ThrownAtTheOwn(theirs, its.Num(0)) && NobodyAt(_guest, g) && NobodyAt(_host, h) && AsFarAsItWasAhead(mine, theirs)));

            Rec[] Ending(Recording game, Rec burst) => Between(game.InOrder("prj"), burst.T - FlightMs, burst.T).Where(p => p.F[0][0] == 'e' && p.F[1] is "FireShuriken" or "Shuriken"
                && EndOf(game, p) is { } end && game.WithinAFrameOf(game.InOrder("went", "p" + p.Key), burst.T).Contains(end) && Off(end, 0, burst, 1) <= AtItsEnd).ToArray();

            // The enemy aims from its own place at the middle of the body, and the shuriken leaves from its hand. Whom it aims at is the host's to say.
            bool ThrownAtTheOwn(Rec shot, double way) => PlaceAt(_host.InOrder("ene", shot.F[0][1..]), shot.T) is var (x, y)
                && _host.ByKey("wiz").Keys.Select(w => (Wizard: w, Aside: PlaceAt(_host.InOrder("wiz", w), shot.T) is var (wx, wy)
                    ? Math.Abs(Math.IEEERemainder(Math.Atan2(wy + Middle - y, wx - x) * 180 / Math.PI - way, 360)) : 360)).OrderBy(w => w.Aside).First() is var (nearest, aside) && nearest == own && aside <= AtIt;

            bool NobodyAt(Recording game, Rec burst) => game.ByKey("wiz").Keys.All(w => PlaceAt(game.InOrder("wiz", w), burst.T) is var (x, y)
                && Math.Sqrt(Math.Pow(x - burst.Num(1), 2) + Math.Pow(y + Middle - burst.Num(2), 2)) > MetNobody);

            bool AsFarAsItWasAhead(Rec mine, Rec theirs)
            {
                double endX = g.Num(1) - h.Num(1), endY = g.Num(2) - h.Num(2), apart = Math.Sqrt(endX * endX + endY * endY);
                for (long age = 0; age <= Math.Min(g.T - mine.T, h.T - theirs.T); age += StepMs)
                {
                    if (PlaceAt(_guest.InOrder("wiz", own), mine.T + age) is not var (x, y) || PlaceAt(_host.InOrder("wiz", own), theirs.T + age) is not var (itsX, itsY)) return false;
                    if (Math.Sqrt(Math.Pow(x - itsX, 2) + Math.Pow(y - itsY, 2)) >= apart && Between(endX, endY, x - itsX, y - itsY) <= SameSide) return true;
                }
                return false;
            }
        }
    }
}
