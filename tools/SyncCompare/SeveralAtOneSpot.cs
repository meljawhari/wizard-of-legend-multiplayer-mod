using System;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // Of several effects of one name at one spot in one moment the recorder writes the first as "cos", and each screen can have another one first. Since package SPARKATONESPOT it writes those that look
    // different too (kind "also", with their look), and its header says that it does.
    internal sealed partial class Comparer
    {
        private bool BothKeepLooks => _host.KeepsLooks && _guest.KeepsLooks;

        // The host's look is among those that the guest had at that spot, and the guest's among the host's. Where there were more than the recorder looked at, it cannot be told.
        private bool AnotherOneAtThisSpot(Rec h, Rec g)
        {
            const double AtOneSpot = 0.5, Rounded = 0.02; // SyncRecorder.SameEffectSpot
            return BothKeepLooks && Had(_guest, g, h) && Had(_host, h, g);

            bool Had(Recording game, Rec written, Rec wanted)
            {
                const int AfterMs = 105; // SyncRecorder.SameEffectInterval, and its rounding
                return Between(game.InOrder("also"), written.T - 1, written.T + AfterMs).Any(o => o.F[0] == written.F[0] && Off(o, written) <= AtOneSpot + Rounded
                    && (o.F.Length <= LayerField || Off(o, wanted) <= AtOneSpot && Enumerable.Range(0, _looks.Length)
                        .All(i => _looksOfTheirOwn.ContainsKey(written.F[0] + " " + _looks[i]) || LooksAlike(wanted, o, i))));
            }
            static double Off(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(1) - b.Num(1), 2) + Math.Pow(a.Num(2) - b.Num(2), 2));
        }

        // For recordings without the kind "also". Three of the twelve arrows of an Air Sentry that burst at a wall touched it in one frame, in another order on each screen
        // (refused-sweep-air 2027-01-01_15-17-17, 121.7 s: the spark of 20 degrees on the host, of 95 on both guests). The recorder names where each arrow ended. Only if in the
        // frame of its spark each screen had an arrow that flew the way of the other one's spark and ended at a wall just there.
        private bool SparkOfAnotherArrow(Rec h, Rec g)
        {
            const int FliesMs = 500;
            const double JustThere = 0.1, SameWay = 4; // whole degrees on both sides, and places in hundredths, a third of a unit from where they began
            return h.F[0] == "WindWallHitEffect" && h.F[4] != Unsaid && g.F[4] != Unsaid && Had(_host, h, g) && Had(_guest, g, h);

            bool Had(Recording game, Rec written, Rec wanted) =>
                game.OfItsFrame(game.Feel("arrowEnd"), written.T).Any(e => EndedAt(e) is var (x, y) && Math.Abs(x - wanted.Num(1)) <= JustThere && Math.Abs(y - wanted.Num(2)) <= JustThere
                    && Between(game.InOrder("prj"), written.T - FliesMs, written.T).Any(p => p.F[1] == "Arrow" && TurnOf(game, p) is { } way && Says(way) && Alike(way.Num(0), wanted.Num(4))
                        && Alike(Math.Atan2(y - p.Num(3), x - p.Num(2)) * 180 / Math.PI, wanted.Num(4))));
            static bool Alike(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, 360)) <= SameWay;

            // "wall=True touched=True at=0.30,48.79 of=Player1"
            static (double X, double Y)? EndedAt(Rec end)
            {
                const string At = " at=";
                string said = end.F.Length > 2 ? end.F[2] : "";
                int from = said.IndexOf(At, StringComparison.Ordinal);
                if (from < 0 || !said.StartsWith("wall=True", StringComparison.Ordinal)) return null;
                string[] place = said[(from + At.Length)..].Split(' ')[0].Split(',');
                return place.Length == 2 && double.TryParse(place[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                    && double.TryParse(place[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y) ? (x, y) : null;
            }
        }
    }
}
