using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The smoke of a flame or an arc of fire lies where that ended, and one of the two ended at another place for a reason that nobody could know in time.
    internal sealed partial class Comparer
    {
        // A Vacuum Flame is held over the head, and its player's own screen throws it at once. The host's wizard was struck with the flame still in the hand, so it went out there. Here it had been
        // thrown a moment before the word of that blow, and went out where it was by then: 1.7 units on (clear-view-versus-4p 2027-01-02_04-35-51, 68.7 s). VacuumFlame.ResetProjectile lays four puffs in
        // a square of 2 by 2.4 units and one in its middle, so the nearest of both squares were paired, and two others were left, 4.1 units apart.
        // Only the own flame of that cast, in the hand on the host and thrown here, only as one and the same blow strikes its wizard on both screens, only soon after the throw and on its way, and
        // only if both squares are whole: a puff that is missing or lies elsewhere stays red.
        private bool SmokeOfAFlameStillInTheHandThere(Rec h, Rec g)
        {
            const string Flame = "VacuumFlame";
            const int HeldMs = 5000, SameCastMs = 400;
            const double InTheHand = 0.3, SameHand = 0.5, FlownUpTo = 3, SameWay = 20;
            string own = "w" + _guest.Slot;
            if (_guest.Slot == "0" || h.F[0] != Smoke || g.F[0] != Smoke || Blow(_host, h) is not { } blow || blow != Blow(_guest, g)) return false;
            if (Ball(_host, h) is not { } theirs || Ball(_guest, g) is not { } mine || Math.Abs(theirs.T - mine.T) > SameCastMs || Away(theirs, mine.Num(2), mine.Num(3)) > SameHand) return false;
            if (!Squares(_host, h).Any(m => Away(theirs, m.X, m.Y) <= InTheHand)) return false;
            if (TurnOf(_guest, mine) is not { } way || !Says(way) || way.T > g.T || g.T - way.T > LongestTripMs) return false;
            return Squares(_guest, g).Any(m => Away(mine, m.X, m.Y) is > InTheHand and <= FlownUpTo
                && Math.Abs(Math.IEEERemainder(Math.Atan2(m.Y - mine.Num(3), m.X - mine.Num(2)) * 180 / Math.PI - way.Num(0), 360)) <= SameWay);

            string? Blow(Recording game, Rec puff) => game.OfItsFrame(game.InOrder("blow", _guest.Slot), puff.T).Select(b => b.F[0]).FirstOrDefault();
            Rec? Ball(Recording game, Rec puff) => Between(game.InOrder("prj"), puff.T - HeldMs, puff.T).LastOrDefault(p => p.F[0] == own && p.F[1] == Flame);
            static double Away(Rec ball, double x, double y) => Length(ball.Num(2) - x, ball.Num(3) - y);

            // The middle of each whole square that this puff is one of.
            static IEnumerable<(double X, double Y)> Squares(Recording game, Rec puff)
            {
                const double Same = 0.03; // the recorder writes two places behind the point
                var all = game.OfItsFrame(game.InOrder("cos"), puff.T).Where(c => c.F[0] == Smoke).ToList();
                var places = new (double X, double Y)[] { (0, 0), (-1, 1.2), (1, 1.2), (1, -1.2), (-1, -1.2) }; // the game's
                return places.Select(p => (X: puff.Num(1) - p.X, Y: puff.Num(2) - p.Y))
                    .Where(m => places.All(p => all.Exists(c => Length(c.Num(1) - m.X - p.X, c.Num(2) - m.Y - p.Y) <= Same)));
            }
        }

        // A wizard stood with his back to the wall of an arena. The host's Fire Arc was made a hand nearer to it and ended there in its first picture; on all three guests it flew on and ended 2.7 units
        // further on (clear-view-cost 2027-01-01_20-53-12, 35.5 s: made 0.08 units apart to the side). Of all arcs made within half a unit of that wall on the four screens about half ended at once.
        // Only the two ends of one and the same arc, made at one place, only if it ended at once on one screen alone, and only where the wall is known to be: another arc made just there ended at once on both.
        private bool SmokeOfAnArcMadeAtAWall(Rec h, Rec g)
        {
            const string Arc = "FireArc";
            const int FliesMs = 1500, EndsMs = 25, SameArcMs = 60;
            const double AtItsEnd = 1.3, SameStart = 0.3, JustThere = 0.75;
            if (h.F[0] != Smoke || g.F[0] != Smoke || Ended(_host, h) is not { } theirs || Ended(_guest, g) is not { } mine) return false;
            if (!Same(theirs, mine, SameStart) || AtOnce(_host, theirs) == AtOnce(_guest, mine)) return false;
            var (there, atTheWall) = AtOnce(_host, theirs) ? (_host, theirs) : (_guest, mine);
            var others = there == _host ? _guest : _host;
            return there.InOrder("prj").Any(a => a != atTheWall && IsArc(a) && Off(a, 2, atTheWall, 2) <= JustThere && AtOnce(there, a)
                && others.InOrder("prj").Any(b => IsArc(b) && Same(a, b, SameStart) && AtOnce(others, b)));

            static bool IsArc(Rec shot) => shot.F[1] == Arc && shot.F[0].StartsWith('w');
            static bool Same(Rec a, Rec b, double far) => a.F[0] == b.F[0] && Math.Abs(a.T - b.T) <= SameArcMs && Off(a, 2, b, 2) <= far;
            static bool AtOnce(Recording game, Rec arc) => EndOf(game, arc) is { } end && game.AtMostAFrame(arc.T, end.T);
            static Rec? Ended(Recording game, Rec puff) => Between(game.InOrder("prj"), puff.T - FliesMs, puff.T)
                .Where(a => IsArc(a) && EndOf(game, a) is { } end && Math.Abs(end.T - puff.T) <= EndsMs && Off(end, 0, puff, 1) <= AtItsEnd)
                .OrderBy(a => Off(EndOf(game, a)!, 0, puff, 1)).FirstOrDefault();
            static double Off(Rec a, int ofA, Rec b, int ofB) => Length(a.Num(ofA) - b.Num(ofB), a.Num(ofA + 1) - b.Num(ofB + 1));
        }
    }
}
