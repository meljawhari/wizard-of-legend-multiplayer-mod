using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A shot is let go with its hand at the outline of a wall. The game asks for the wall only as a shot comes to that outline: one that begins just before it ends in its first step with a
        // spark, one that begins just past it flies out through the wall. Somebody whom a cast's recoil moves stands a few hundredths of a unit apart on two screens, so the line can lie between
        // them: a guest's icicle of Frost Fan began at 39.89 and broke at the arena's wall, the host's began at 39.92 and flew its 8.7 units (swap-press-versus 2027-01-02_07-31-12, 24.3 s; in
        // the same run all icicles that began up to 39.89 ended there, on both screens). Only the spark, only of a shot that came no further than its first step, only if the other screen's of that
        // cast began further along its flight by no more than such a hair and flew on, and only if nobody and no other shot was there to be met.
        private bool AtAWallThatTheOthersBeganPast(Rec spark, Recording here, Recording there)
        {
            const int FirstStepMs = 45; // a step of the physics, and the picture after it
            const int SameCastMs = 150;
            const double StoodApart = 0.05, AheadOfIt = 0.5, Clear = 1.5, FlewOn = 1, Same = 0.011; // the recorder writes hundredths
            const string AtAWall = "4-4-4-4"; // the colour of a spark at a wall; on somebody it is another
            if (spark.F[0] != "HitSparkEmitter" || spark.F.Length < 6 || spark.F[5] != AtAWall) return false;
            if (here.WithinAFrameOf(here.InOrder("hit"), spark.T).Any()) return false;
            foreach (var mine in Between(here.InOrder("prj"), spark.T - FirstStepMs, spark.T).Where(p => p.F[0].StartsWith('w') && Off(p, 2, spark, 1) <= AheadOfIt))
            {
                if (EndOf(here, mine) is not { } end || end.T < spark.T || end.T - mine.T > FirstStepMs || Off(end, 0, mine, 2) > Same || SomebodyWasThere(mine)) continue;
                var twin = Between(there.InOrder("prj"), mine.T - SameCastMs, mine.T + SameCastMs).Where(p => p.F[0] == mine.F[0] && p.F[1] == mine.F[1] && Off(p, 2, mine, 2) <= StoodApart)
                    .OrderBy(p => Math.Abs(p.T - mine.T)).FirstOrDefault();
                if (twin == null || EndOf(there, twin) is not { } over || Off(over, 0, twin, 2) < FlewOn) continue;
                double ahead = (twin.Num(2) - mine.Num(2)) * (over.Num(0) - twin.Num(2)) + (twin.Num(3) - mine.Num(3)) * (over.Num(1) - twin.Num(3));
                if (ahead > 0) return true;
            }
            return false;

            bool SomebodyWasThere(Rec mine)
            {
                foreach (string kind in new[] { "wiz", "ene" })
                    foreach (string who in here.Of(kind).Select(r => r.Key).Distinct())
                        if ((kind != "wiz" || mine.F[0] != "w" + who) && PlaceAt(here.InOrder(kind, who), spark.T) is var (x, y) && Math.Sqrt(Math.Pow(x - spark.Num(1), 2) + Math.Pow(y - spark.Num(2), 2)) <= Clear) return true;
                // two shots that meet show such a spark too, and then both are gone
                return Between(here.InOrder("went"), spark.T - FirstStepMs, spark.T + FirstStepMs).Any(w => w.Key.StartsWith('p') && w.Key != "p" + mine.Key && Off(w, 0, spark, 1) <= Clear);
            }
            static double Off(Rec a, int ofA, Rec b, int ofB) => Math.Sqrt(Math.Pow(a.Num(ofA) - b.Num(ofB), 2) + Math.Pow(a.Num(ofA + 1) - b.Num(ofB + 1), 2));
        }
    }
}
