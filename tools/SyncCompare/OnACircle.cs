using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What lies on a circle around a wizard at a moment that a blow, a dash or the end of its time chose. The circle is at one place on both screens; a few hundredths of a second
    // are a good part of its turn, or of the dash. Each rule names one thing of the game and asks for its circle (package ASIDEROWS, O434 and O425).
    internal sealed partial class Comparer
    {
        // A Flame Swirl that ends leaves two puffs, two and four units out and one to the side, as the swirl is turned just then (FlameSwirl.EndFlameSwirl of the game). It turns once in half a second, so a
        // blow that ended it 37 ms later turned them by 71 degrees: 4.8 units (soak-versus-4p 2026-12-30_08-25-10, 1184.1, 1483.2 and 1823.5 s). Only the two puffs of a swirl of the same wizard that a blow
        // ended on both screens, around one and the same middle. Which of the two is told does not matter: turned by 40 degrees, the host's inner puff lay nearer to the guest's outer one, and the
        // two were paired crosswise (soak-versus-4p 2026-12-30_15-26-47, 764.4 s).
        private bool PuffsOfASwirlThatABlowEnded(Rec h, Rec g, double distance)
        {
            if (h.F[0] != "SmokeEmitter" || g.F[0] != "SmokeEmitter") return false;
            return Swirls(_host, h).Any(a => Swirls(_guest, g).Any(b => a.Wizard == b.Wizard && Length(a.X - b.X, a.Y - b.Y) <= distance));

            static IEnumerable<(string Wizard, bool Outer, double X, double Y)> Swirls(Recording game, Rec puff)
            {
                const int TurnsMs = 1500;
                const double Between_ = 2, Exact = 0.05, AtItsWizard = 1.5;
                foreach (var other in game.OfItsFrame(game.InOrder("cos"), puff.T).Where(c => c != puff && c.F[0] == puff.F[0] && Math.Abs(Length(c.Num(1) - puff.Num(1), c.Num(2) - puff.Num(2)) - Between_) <= Exact).ToList())
                    foreach (bool outer in new[] { false, true })
                    {
                        Rec near = outer ? other : puff, far = outer ? puff : other;
                        double outX = (far.Num(1) - near.Num(1)) / Between_, outY = (far.Num(2) - near.Num(2)) / Between_;
                        double x = near.Num(1) - Between_ * outX + outY, y = near.Num(2) - Between_ * outY - outX; // "to the side" is a quarter turn on from "out"
                        foreach (var cast in Between(game.InOrder("atk"), puff.T - TurnsMs, puff.T).Where(a => a.F[1] == "UseFlameSwirl" && a.F[0].StartsWith('w')))
                        {
                            string wizard = cast.F[0][1..];
                            if (game.OfItsFrame(game.InOrder("wst", wizard), puff.T).Any(IsStruck) && PlaceAt(game.InOrder("wiz", wizard), puff.T) is var (atX, atY) && Length(atX - x, atY - y) <= AtItsWizard)
                                yield return (wizard, outer, x, y);
                        }
                    }
            }
        }

        // The rocks of a Boulder Shield fall to pieces when their time is up, wherever their wizard is by then. He dashed at 40 units a second just then, so 40 ms made 1.9 to 4.2 units (soak-versus-4p
        // 2026-12-30_08-25-10, 953.6 s). Only a ring of the same shape on both screens, moved as a whole, whose middle lies on the way of its dashing wizard on each.
        private bool RocksRoundADashingWizard(Rec h, Rec g, string kind)
        {
            const double SameShape = 0.15;
            if (h.F[0] is not ("EarthPebble" or "RockDebrisEmitter") || g.F[0] != h.F[0]) return false;
            List<Rec> there = Ring(_host, h), here = Ring(_guest, g);
            if (there.Count < 3 || there.Count != here.Count) return false;
            // By the middles: the two that were told need not be the same rock of the ring, each was only the nearest that was left.
            double byX = here.Average(r => r.Num(1)) - there.Average(r => r.Num(1)), byY = here.Average(r => r.Num(2)) - there.Average(r => r.Num(2));
            return there.TrueForAll(a => here.Exists(b => Length(b.Num(1) - a.Num(1) - byX, b.Num(2) - a.Num(2) - byY) <= SameShape))
                && Dashing(_host, there).Intersect(Dashing(_guest, here)).Any();

            List<Rec> Ring(Recording game, Rec of) => game.OfItsFrame(game.InOrder(kind), of.T).Where(r => r.F[0] == of.F[0]).ToList();

            static IEnumerable<string> Dashing(Recording game, List<Rec> ring)
            {
                const int TurnsMs = 6000, BackMs = 60;
                const double OnIt = 0.5, DashSpeed = 20;
                double x = ring.Average(r => r.Num(1)), y = ring.Average(r => r.Num(2));
                long t = ring[0].T;
                foreach (string wizard in Between(game.InOrder("atk"), t - TurnsMs, t).Where(a => a.F[1] == "SummonBoulderShield" && a.F[0].StartsWith('w')).Select(a => a.F[0][1..]).Distinct())
                {
                    var path = game.InOrder("wiz", wizard);
                    int last = FirstAtOrAfter(path, t); // the ring follows a step of the physics behind its wizard
                    for (int i = Math.Max(1, FirstAtOrAfter(path, t - BackMs)); i <= last && i < path.Count; i++)
                    {
                        Rec a = path[i - 1], b = path[i];
                        double wayX = b.Num(0) - a.Num(0), wayY = b.Num(1) - a.Num(1), way = Length(wayX, wayY);
                        if (b.T == a.T || way * 1000 / (b.T - a.T) < DashSpeed) continue;
                        double along = Math.Max(0, Math.Min(1, ((x - a.Num(0)) * wayX + (y - a.Num(1)) * wayY) / (way * way)));
                        if (Length(x - a.Num(0) - along * wayX, y - a.Num(1) - along * wayY) <= OnIt) { yield return wizard; break; }
                    }
                }
            }
        }

        // A splinter of Volt Splinter whose time is up beside its wizard flashes where it is on its circle. It goes once round in less than a second, and the guest's lived 72 ms longer after ten seconds
        // and several touches: 2.5 units (spells-lightning 2026-12-30_10-44-02, 165.3 s; it was taken for a flash of the Chained Dash that began in the same moment). Only the ends of the same
        // splinter, begun at one place, on the circle of its wizard on both screens, after about the same time.
        private bool EndOfASplinterRoundItsWizard(Rec h, Rec g)
        {
            const double SamePlace = 1, TogetherMs = 150;
            if (h.F[0] != "LightningHitEffect" || g.F[0] != h.F[0]) return false;
            return Ended(_host, h).Any(a => Ended(_guest, g).Any(b => a.Began.F[0] == b.Began.F[0] && Math.Abs(a.Began.T - b.Began.T) <= TogetherMs && Math.Abs(a.LivedMs - b.LivedMs) <= TogetherMs
                && Length(a.Began.Num(2) - b.Began.Num(2), a.Began.Num(3) - b.Began.Num(3)) <= SamePlace));

            static IEnumerable<(Rec Began, long LivedMs)> Ended(Recording game, Rec flash)
            {
                const int ShortestMs = 3600, LongestMs = 20000, EndsWithinMs = 60, BackMs = 50, StepMs = 10; // the circle follows a step of the physics or a frame behind its wizard, who dashed
                const double Circle = 3.3, Hand = 0.9, AtItsEnd = 1.5; // the end is written with the place of the frame before
                foreach (var shot in Between(game.InOrder("prj"), flash.T - LongestMs, flash.T - ShortestMs).Where(p => p.F[1] == "VoltSplinterProjectile" && p.F[0].StartsWith('w')))
                    if (EndOf(game, shot) is { } end && Math.Abs(end.T - flash.T) <= EndsWithinMs && Length(end.Num(0) - flash.Num(1), end.Num(1) - flash.Num(2)) <= AtItsEnd
                        && Enumerable.Range(0, BackMs / StepMs + 1).Any(back => PlaceAt(game.InOrder("wiz", shot.F[0][1..]), flash.T - back * StepMs) is var (x, y)
                            && Length(flash.Num(1) - x, flash.Num(2) - y - Hand) <= Circle))
                        yield return (shot, end.T - shot.T);
            }
        }

        // An Air Spinner that circles its wizard leaves a puff where it is as it ends (AirSpinner.ResetProjectile of the game). The host stood still for 125 ms just then, so its spinner lived 110 ms longer than
        // on all three guests, who agreed: 2.2 to 2.4 units, the other side of the circle (versus-match-air at 120 pictures a second, 2026-12-31_16-35-49, 160.9 s; a blow ended the one at 82.2 s, 87 ms later
        // on one guest). Of 1408 spinners in nine runs the one that lived longer was always further round in the same sense, by up to 1.7 degrees a millisecond. Only the same spinner of the same wizard,
        // on its circle on both screens, and only as far round as the longer life explains, with a frame to spare. A longer life than 150 ms only if that screen stood still for as long at the very end
        // (soak-versus-4p 2026-12-30_15-26-47, 343.1 s: a picture of 506 ms on one guest, whose spinner lived 288 ms longer).
        private bool EndOfASpinnerRoundItsWizard(Rec h, Rec g)
        {
            const double Circle = 2.7, DegreesPerMs = 1.8;
            const int TogetherMs = 300, LivesApartMs = 150, FrameMs = 17;
            if (h.F[0] != "WindTwirlSmallEffect" || g.F[0] != h.F[0]) return false;
            return Ended(_host, h).Any(a => Ended(_guest, g).Any(b =>
            {
                long longer = b.LivedMs - a.LivedMs;
                double round = (a.Degrees - b.Degrees) * (longer < 0 ? -1 : 1);
                return a.Began.F[0] == b.Began.F[0] && Math.Abs(a.Began.T - b.Began.T) <= TogetherMs && (Math.Abs(longer) <= LivesApartMs || StoodAsItEnded(longer > 0 ? _guest : _host, longer > 0 ? g : h, Math.Abs(longer)))
                    && (round % 360 + 360) % 360 <= DegreesPerMs * (Math.Abs(longer) + FrameMs);
            }));

            static bool StoodAsItEnded(Recording game, Rec puff, long forMs) => game.Stalls.Any(s => s.To - s.From >= forMs && puff.T >= s.From - FrameMs && puff.T <= s.To + FrameMs);

            static IEnumerable<(Rec Began, long LivedMs, double Degrees)> Ended(Recording game, Rec puff)
            {
                const int LongestMs = 3000, EndsWithinMs = 30, WrittenEveryMs = 200;
                foreach (var shot in Between(game.InOrder("prj"), puff.T - LongestMs, puff.T).Where(p => p.F[1] == Spinner && p.F[0].StartsWith('w')))
                {
                    if (EndOf(game, shot) is not { } end || Math.Abs(end.T - puff.T) > EndsWithinMs) continue;
                    // The blow that ends it throws its wizard away in the same picture, and the circle stays where he was: also his last place on record before the puff.
                    var wizard = game.InOrder("wiz", shot.F[0][1..]);
                    var before = wizard.LastOrDefault(w => w.T <= puff.T && puff.T - w.T - game.StoodStill(w.T, puff.T) <= WrittenEveryMs);
                    foreach (var at in new[] { PlaceAt(wizard, puff.T), before == null ? null : (before.Num(0), before.Num(1)) })
                        if (at is var (x, y) && Length(puff.Num(1) - x, puff.Num(2) - y) <= Circle)
                            yield return (shot, puff.T - shot.T, Math.Atan2(puff.Num(2) - y, puff.Num(1) - x) * 180 / Math.PI);
                }
            }
        }

        private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
    }
}
