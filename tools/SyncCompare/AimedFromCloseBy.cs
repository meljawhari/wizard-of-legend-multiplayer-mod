using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A homing missile circles its wizard first and then sets off at whom it goes for, each screen's from its own place in the ring to where that screen has him. From 0.2 units away 0.07 units are 19
        // degrees (spells-fire 2027-01-01_16-26-20, 103.3 s), and one who is being thrown is elsewhere by then (moments-random-versus 2027-01-01_17-06-38, 320.9 and 322.2 s: 5 degrees on the host, 14
        // and 29 on the guests, from 1.1 units). The sound as it sets off is written down with its place. Only if both set off as near to each other as a shot may appear, at the same one close by, and
        // each points at him where its own screen has him.
        private bool SetsOffAtTheSameOneCloseBy(Rec h, Rec g, Rule rule)
        {
            const string Missile = "HomingMissile";
            const int JustMs = 40;
            const double Close = 2.5, Sure = 4, Written = 0.03, Circle = 1.99, OnePlace = 0.3; // the ways are whole degrees, the places hundredths
            if (h.Kind != "prj" || h.F[1] != Missile || TurnOf(_host, h) is not { } there || TurnOf(_guest, g) is not { } here || !Says(there) || !Says(here)) return false;
            return Aims(_host, there).Any(a => Aims(_guest, here).Any(b => a.Who == b.Who && Length(a.X - b.X, a.Y - b.Y) <= rule.Distance))
                || WasCut(there) && WasCut(here) && h.F[0] == g.F[0] && FromItsCircle(_host, there, h.F[0]).Any(a => FromItsCircle(_guest, here, g.F[0]).Any(b => a.Who == b.Who && Length(a.X - b.X, a.Y - b.Y) <= OnePlace));

            // The recording has two sounds of a kind in one picture, and a whole ring of ten sets off in one (spells-fire 2027-01-01_19-27-02, 32.4 s). But each comes from its circle, whose middle is the
            // wizard's: back from the one that it goes for, against its way, to that circle. Only if it met him before it was looked at twice on both screens, so he was close by.
            static List<(string Who, double X, double Y)> FromItsCircle(Recording game, Rec turn, string wizard)
            {
                var found = new List<(string, double, double)>();
                long t = turn.T - JustMs / 2;
                if (PlaceAt(game.InOrder("wiz", wizard.Substring(1)), t) is not (double wx, double wy)) return found;
                double way = turn.Num(0) * Math.PI / 180, ax = Math.Cos(way), ay = Math.Sin(way);
                foreach (var (who, x, y) in Bodies(game, t))
                {
                    double dx = x - wx, dy = y - wy - WizardsMiddle, along = dx * ax + dy * ay, root = along * along - (dx * dx + dy * dy - Circle * Circle);
                    if (root < 0) continue;
                    double back = along + Math.Sqrt(root); // he stands inside it
                    if (back > Written && back <= Close && dx * dx + dy * dy < Circle * Circle) found.Add((who, x - back * ax, y - back * ay));
                }
                return found;
            }

            // At whom it can have set off, and from where.
            static List<(string Who, double X, double Y)> Aims(Recording game, Rec turn) => Between(game.InOrder("snd"), turn.T - JustMs, turn.T).Where(s => s.F[0] == Missile)
                .SelectMany(s => Bodies(game, s.T).Where(body => PointsAt(turn, body.X - s.Num(1), body.Y - s.Num(2))).Select(body => (body.Who, s.Num(1), s.Num(2)))).ToList();
            static bool PointsAt(Rec turn, double x, double y)
            {
                double far = Length(x, y), way = turn.Num(0) * Math.PI / 180;
                return far > Written && far <= Close && Between(Math.Cos(way), Math.Sin(way), x, y) <= Sure + Math.Atan(Written / far) * 180 / Math.PI;
            }
        }

        /// <summary>The lines of lightning that were drawn then, whoever asks where one went. The recorder leaves out one that ends within 1.5 units of another of the last 0.1 s and writes "hid" with its
        /// place: one in eight of those of a Current Burst that strikes again and again (spells-lightning 2027-01-02_09-10-07, 107.3 s: on both screens).</summary>
        private static IEnumerable<Rec> LinesDrawn(Recording game, long from, long to) =>
            new[] { "cos", "hid" }.SelectMany(kind => Between(game.InOrder(kind), from, to)).Where(line => line.F[0] == "LightningLine");

        private const double WizardsMiddle = 0.85, EnemysMiddle = 1; // over where it stands; whatever aims at it aims there

        /// <summary>The middles of all bodies at that moment.</summary>
        private static IEnumerable<(string Who, double X, double Y)> Bodies(Recording game, long t) =>
            new[] { (Kind: "wiz", Sign: "w", Up: WizardsMiddle), (Kind: "ene", Sign: "e", Up: EnemysMiddle) }.SelectMany(all => game.ByKey(all.Kind).Keys
                .Select(id => (Who: all.Sign + id, At: PlaceAt(game.InOrder(all.Kind, id), t), all.Up)).Where(body => body.At != null).Select(body => (body.Who, body.At!.Value.X, body.At.Value.Y + body.Up)));
    }
}
