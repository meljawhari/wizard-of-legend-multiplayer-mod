using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What a shot shows somewhere on its way, and the two screens at two places of that way. Both from moments-4 2026-12-28_19-35-15.
    internal sealed partial class Comparer
    {
        private const double FastestShot = 35; // units a second

        // A shot that is let go of touches from its next picture on, and flies by the physics until then. One screen drew a frame of 69 ms in between: Vacuum Flame opened 1.9
        // units behind the enemy there, and the next frame put it where the host's was (108.2 s). Only as far along its way as that frame explains, and only if it was
        // put right: what it plays next is at the host's place.
        private bool FlewOnInALongFrame(Rec h, Rec g)
        {
            const int JustMs = 35, StepMs = 20, FlightMs = 3000, PutRightMs = 300;
            const double SameWay = 0.985, SamePlace = 0.1; // 10 degrees
            if (!h.F[0].StartsWith('w')) return false;
            double off = Length(h.Num(2) - g.Num(2), h.Num(3) - g.Num(3));
            if (!Explains(_guest, g) && !Explains(_host, h)) return false;
            if (_guest.InOrder("atk").FindLast(r => r.T < g.T && g.T - r.T <= FlightMs && r.F[0] == g.F[0] && r.F[1] == g.F[1]) is not { } start) return false;
            (double x, double y) = (h.Num(2) - start.Num(2), h.Num(3) - start.Num(3));
            (double toX, double toY) = (g.Num(2) - start.Num(2), g.Num(3) - start.Num(3));
            double lengths = Length(x, y) * Length(toX, toY);
            if (lengths == 0 || (x * toX + y * toY) / lengths < SameWay) return false;
            return Between(_guest.InOrder("snd"), g.T + 1, g.T + PutRightMs).Any(s => AtTheHosts(s) && Between(_host.InOrder("snd"), h.T, h.T + PutRightMs).Any(t => t.F[0] == s.F[0] && AtTheHosts(t)));

            bool Explains(Recording game, Rec one) => game.Feel("hitchMs").Exists(f => f.T <= one.T && one.T - f.T <= JustMs
                && off <= FastestShot * (f.Num(1) + StepMs) / 1000);
            bool AtTheHosts(Rec sound) => sound.F[3] == "1" && Length(sound.Num(1) - h.Num(2), sound.Num(2) - h.Num(3)) <= SamePlace;
            static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
        }

        // The earth boss raises rows of pillars, 1.5 units from one to the next, and of the many that rise at once each screen sounds others. Each of the two sounds has to stand on a pillar
        // that both screens have there: a row that goes another way on one of them is told (playthrough-hard 2026-12-30_14-26-02, 354.4 s: ten pillars were heard on the guest, seven on the host).
        private bool OtherPillarsOfTheSameRow(Rec h, Rec g)
        {
            const string Sound = "RockFormShort", Pillar = "EarthBossEarthPillar";
            const int RisesMs = 1200, LaterMs = 300;
            const double Same = 0.3;
            return h.F[0] == Sound && g.F[0] == Sound && new[] { h, g }.All(sound => Stands(_host, sound) && Stands(_guest, sound));

            static bool Stands(Recording game, Rec sound) => new[] { "atk", "again" }.Any(kind => Between(game.InOrder(kind), sound.T - RisesMs, sound.T + LaterMs)
                .Any(p => p.F.Length > 3 && p.F[1] == Pillar && Math.Abs(p.Num(2) - sound.Num(1)) <= Same && Math.Abs(p.Num(3) - sound.Num(2)) <= Same));
        }

        // A charged arrow of a wind archer is heard where it is shot, and once more some 0.1 s later wherever it is by then (WindArcherChargedArrow.Update). One screen stood still in between, and by its next
        // picture the arrow had flown 3.3 and 3.7 units further (moments-random 2026-12-30_20-48-10, 135.6 s: a frame of 110 ms; moments-random-fight 20-34-44, 202.7 s: 91 ms). Only if it was shot at the
        // same place on both, on the line of the other one's flight, and no further than that frame explains.
        private bool ArrowThatFlewOnInALongFrame(Rec h, Rec g)
        {
            const string Sound = "ChargedArrowShoot";
            const int BetweenMs = 400, JustMs = 35, StepMs = 20;
            const double Speed = 40, Same = 0.3;
            if (h.F[0] != Sound || g.F[0] != Sound) return false;
            return FlewOn(_guest, g, h) || FlewOn(_host, h, g);

            bool FlewOn(Recording game, Rec late, Rec soon)
            {
                double off = Math.Sqrt(Math.Pow(late.Num(1) - soon.Num(1), 2) + Math.Pow(late.Num(2) - soon.Num(2), 2));
                return game.Feel("hitchMs").Exists(f => Math.Abs(f.T - late.T) <= JustMs && off <= Speed * (f.Num(1) + StepMs) / 1000)
                    && Shots(_host, h).Any(a => Shots(_guest, g).Any(b => Math.Abs(a.Num(1) - b.Num(1)) <= Same && Math.Abs(a.Num(2) - b.Num(2)) <= Same) && IsAhead(a));

                bool IsAhead(Rec shot)
                {
                    double x = soon.Num(1) - shot.Num(1), y = soon.Num(2) - shot.Num(2), way = Math.Sqrt(x * x + y * y);
                    if (way <= Same) return false;
                    double toX = late.Num(1) - shot.Num(1), toY = late.Num(2) - shot.Num(2);
                    return (toX * x + toY * y) / way > way && Math.Abs(toX * y - toY * x) / way <= Same;
                }
            }

            static IEnumerable<Rec> Shots(Recording game, Rec second) => Between(game.InOrder("snd"), second.T - BetweenMs, second.T).Where(s => s != second && s.F[0] == Sound);
        }

        // A lance of ice gets its snow in the first picture after it was thrown (IceLance.Update), and the snow flies with it. One screen stood still in one long frame just
        // then: by its next picture the lance had flown on, there to the wall, 9.5 units (moments-3 2026-12-29_12-19-53, 265.8 s: the test's own 258 ms). Only along the
        // way of a lance that both screens have, no further than that frame explains, and only if it broke at the same place on both.
        // The first burst of ice comes with the snow, by the name that also the end of a lance and of other ice has: only one that lies on the snow of its screen
        // (spells-water 2026-12-30_07-50-03, 229.6 s: 2.2 units, a frame of 78 ms on the guest. Both came in the midst of what is counted as that frame).
        private bool SnowOfALanceThatFlewOnInALongFrame(Rec h, Rec g)
        {
            // Two lances of one throw, 70 ms apart, can be taken crosswise (soak-versus-4p 2026-12-29_22-02-09, 1307.1 s): then each of the two needs one of its own.
            const int OneThrowMs = 150;
            return OneThatFlewOnInALongFrame(h, g)
                || Between(_guest.InOrder("cos"), h.T - OneThrowMs, h.T + OneThrowMs).Any(o => o != g && OneThatFlewOnInALongFrame(h, o))
                    && Between(_host.InOrder("cos"), g.T - OneThrowMs, g.T + OneThrowMs).Any(o => o != h && OneThatFlewOnInALongFrame(o, g));
        }

        // The smoke of a Fireball begins in the first picture that comes 0.07 s after it was made, where the ball is by then, and flies with it (Fireball.Update). The guest's picture came after a
        // frame of 94 ms: 1.9 units further on (step-ways 2026-12-30_16-14-52, 43.6 s). By the same measure as the snow, and the ball has to burst at the same place on both.
        private bool SmokeOfAFireballThatFlewOnInALongFrame(Rec h, Rec g) => h.F[0] == Smoke && g.F[0] == Smoke && OneThatFlewOnInALongFrame(h, g);

        // The smoke is due 0.07 s of the game's time after the ball was made, and a ball leaves the hand at about that time too. Whichever comes first, the puff lies in the hand or a little way on.
        // In the slow motion of a signature one step of the physics lasts 0.1 s: the smoke came 701 and 741 ms after the ball, but the guest's ball was let go one step later than the host's, 11 ms
        // after its puff (relics-duel-8 2026-12-31_15-58-08, 105.3 s: 1.55 units). At full speed 65 and 83 ms (memory-rounds 2026-12-30_16-59-59, 68.6 s: 1.52).
        // One puff has to lie where its ball was made, the other on the way of the same ball, as old, and the ball has to burst at the same place on both.
        private bool SmokeAsTheBallLeftTheHand(Rec h, Rec g)
        {
            const int ChargedMs = 2000, SameBallMs = 500, AsOldMs = 100, FlightMs = 2000, SameBreakMs = 500;
            const double InTheHand = 0.1, SameStart = 0.3, MostAhead = 2, SameEnd = 0.5;
            if (h.F[0] != Smoke || g.F[0] != Smoke || Far(h, 1, g, 1) > MostAhead) return false;
            return Between(_host.InOrder("prj"), h.T - ChargedMs, h.T).Where(b => b.F[1] == "Fireball").Any(b => Between(_guest.InOrder("prj"), g.T - ChargedMs, g.T)
                .Any(o => o.F[0] == b.F[0] && o.F[1] == b.F[1] && Math.Abs(o.T - b.T) <= SameBallMs && Far(b, 2, o, 2) <= SameStart && Math.Abs(h.T - b.T - (g.T - o.T)) <= AsOldMs
                    && (Far(b, 2, h, 1) <= InTheHand || Far(o, 2, g, 1) <= InTheHand)
                    && Between(_host.InOrder("cos"), h.T, h.T + FlightMs).Any(end => end.F[0] == "FireExplosion" && OnTheWayTo(b, h, end) && OnTheWayTo(o, g, end)
                        && Between(_guest.InOrder("cos"), Math.Max(g.T, end.T - SameBreakMs), end.T + SameBreakMs).Any(e => e.F[0] == end.F[0] && Far(e, 1, end, 1) <= SameEnd))));

            static double Far(Rec a, int i, Rec b, int j) => Length(a.Num(i) - b.Num(j), a.Num(i + 1) - b.Num(j + 1));
        }

        private const string Smoke = "SmokeEmitter";

        private bool OneThatFlewOnInALongFrame(Rec h, Rec g)
        {
            const int JustMs = 35, StepMs = 20, HeldMs = 5000, SameBreakMs = 500, FlightMs = 2000;
            const double LanceSpeed = 40, Same = 1.5;
            if (h.F[0] is not (Smoke or "SnowEmitter" or "IcicleBreakEffect") || g.F[0] != h.F[0] || !WithItsSnow(_host, h) || !WithItsSnow(_guest, g)) return false;
            var (shot, breaks) = h.F[0] == Smoke ? ("Fireball", "FireExplosion") : ("IceLance", "IcicleBreakEffect");
            double off = Length(h.Num(1) - g.Num(1), h.Num(2) - g.Num(2));
            var (game, late, soon) = Explains(_guest, g) ? (_guest, g, h) : (_host, h, g);
            if (!Explains(game, late)) return false;
            return Between(_host.InOrder("prj"), h.T - HeldMs, h.T).Any(l => l.F[1] == shot
                && Between(_guest.InOrder("prj"), l.T - SameBreakMs, l.T + SameBreakMs).Any(o => o.F[0] == l.F[0] && o.F[1] == l.F[1] && Length(o.Num(2) - l.Num(2), o.Num(3) - l.Num(3)) <= Same)
                && Between(_host.InOrder("cos"), h.T, h.T + FlightMs).Any(end => end.F[0] == breaks
                    && Between(_guest.InOrder("cos"), end.T - SameBreakMs, end.T + SameBreakMs).Any(e => e.F[0] == end.F[0] && Length(e.Num(1) - end.Num(1), e.Num(2) - end.Num(2)) <= Same)
                    && OnTheWayTo(l, soon, late) && OnTheWayTo(l, late, end)));

            bool Explains(Recording one, Rec snow) => one.Feel("hitchMs").Exists(f => snow.T <= f.T + JustMs && snow.T >= f.T - Math.Max(JustMs, f.Num(1)) && off <= LanceSpeed * (f.Num(1) + StepMs) / 1000);

            static bool WithItsSnow(Recording game, Rec one) => one.F[0] is Smoke or "SnowEmitter"
                || game.OfItsFrame(game.InOrder("cos"), one.T).Any(s => s.F[0] == "SnowEmitter" && s.F[1] == one.F[1] && s.F[2] == one.F[2]);

        }

        // Between where the lance was made and the other one, or at that.
        private static bool OnTheWayTo(Rec lance, Rec one, Rec to)
        {
            const double Beside = 0.5;
            (double x, double y) = (to.Num(1) - lance.Num(2), to.Num(2) - lance.Num(3));
            (double atX, double atY) = (one.Num(1) - lance.Num(2), one.Num(2) - lance.Num(3));
            double all = Length(x, y);
            if (all == 0) return false;
            double along = (x * atX + y * atY) / all;
            return along >= -Beside && along <= all + Beside && Math.Abs(x * atY - y * atX) / all <= Beside;
        }

        // The aura of a cursed relic goes with the relic (CursedAura follows it). The host's begins where the relic is dropped, before it hops aside; the guest's relic begins where the host's
        // came to lie (relics-duel-3 2026-12-29_23-07-49, 168.8 s: 1.6 units). Only if both screens have that relic at one place then; where it lies is the drop's own check.
        private bool AuraOfARelicThatLiesAtOnePlace(Rec h, Rec g)
        {
            const int WithinMs = 100;
            const double SamePlace = 0.05, HopsUpTo = 2;
            return h.F[0] == "CursedAura" && g.F[0] == "CursedAura" && Between(_host.InOrder("loot"), h.T - WithinMs, h.T + WithinMs).Any(there => there.F[0] == "Relic"
                && Away(there, h) <= HopsUpTo && Between(_guest.InOrder("loot"), g.T - WithinMs, g.T + WithinMs).Any(here => here.F[0] == "Relic" && here.F[1] == there.F[1]
                && Away(here, g) <= SamePlace && Math.Abs(here.Num(2) - there.Num(2)) <= SamePlace && Math.Abs(here.Num(3) - there.Num(3)) <= SamePlace));

            static double Away(Rec drop, Rec aura) => Math.Sqrt(Math.Pow(drop.Num(2) - aura.Num(1), 2) + Math.Pow(drop.Num(3) - aura.Num(2), 2));
        }

        // The water around a wizard who casts Aqua Cooling is made once, at his feet, and played again at each later cast. Only after that does the game tell it whom to follow (UseAquaCooling.
        // SetBuffStatus), so it is written down where the cast before left it. The own wizard's cast at 1497.1 s was over on the other three screens before its water came; at the next one, at
        // 1513.4 s, they made it, at his feet, and his own had to be fetched from 12 units away (soak-versus-4p 2026-12-30_15-26-47). In the same picture it is at his feet on every screen.
        // Only if the one lies at the caster and the other at the very spot of an earlier one on its screen, and the caster stands and casts at the same place on both.
        private bool WaterFetchedFromTheCastBefore(Rec h, Rec g, double limit)
        {
            const string Water = "WaterAuraEffect", Cast = "UseAquaCooling";
            const int JustMs = 200, State = 3;
            const double SameSpot = 0.05;
            if (h.F[0] != Water || g.F[0] != Water) return false;
            return _host.Of("wiz").Select(r => r.Key).Distinct().Any(slot => Caster(_host, h, slot) is { } there && Caster(_guest, g, slot) is { } here
                && Length(there, 0, here, 0) <= limit
                && (Length(there, 0, h, 1) <= limit && LiesAtAnEarlierOne(_guest, g) || Length(here, 0, g, 1) <= limit && LiesAtAnEarlierOne(_host, h)));

            static Rec? Caster(Recording game, Rec water, string slot) => Between(game.InOrder("wiz", slot), water.T - JustMs, water.T).LastOrDefault(w => w.F[State] == Cast);
            static bool LiesAtAnEarlierOne(Recording game, Rec water) => game.InOrder("cos").Exists(c => c.T < water.T && c.F[0] == Water && Length(c, 1, water, 1) <= SameSpot);
            static double Length(Rec a, int ofA, Rec b, int ofB) => Math.Sqrt(Math.Pow(a.Num(ofA) - b.Num(ofB), 2) + Math.Pow(a.Num(ofA + 1) - b.Num(ofB + 1), 2));
        }

        // A flying Aqua Prison lets a drop fall every 0.2 s, where it is then. In one long picture it flies on first: the host's drop lay 2.0 units further along after a picture
        // of 85 ms, at 25 units a second (cooldown-edge 2026-12-29_16-08-10, 57.7 s). Only for the later of the two, straight on along the flight, no further than that picture explains by the
        // speed of this very flight, and only if the drops before and after it lie at the same places on both screens.
        private bool DropOfAFlightInALongFrame(Rec h, Rec g)
        {
            const int JustMs = 5, StepMs = 20, NextMs = 350;
            const double Same = 0.5, Beside = 0.1;
            if (h.F[0] != "WaterDropEmitter" || g.F[0] != h.F[0]) return false;
            var (game, late, soon) = h.T > g.T ? (_host, h, g) : (_guest, g, h);
            var other = ReferenceEquals(game, _host) ? _guest : _host;
            double off = Length(late, soon);
            return game.Feel("hitchMs").Where(f => Math.Abs(f.T - late.T) <= JustMs).Any(f =>
                Drops(game, late.T - NextMs, late.T - 1).Any(a => Drops(game, late.T + 1, late.T + NextMs).Any(b => IsOnBoth(a) && IsOnBoth(b) && Explains(a, b, f.Num(1)))));

            bool Explains(Rec a, Rec b, double frame)
            {
                double way = Length(a, b), x = (b.Num(1) - a.Num(1)) / way, y = (b.Num(2) - a.Num(2)) / way;
                if (way <= Same || b.T <= a.T) return false;
                double ahead = (late.Num(1) - soon.Num(1)) * x + (late.Num(2) - soon.Num(2)) * y;
                return ahead > 0 && OnTheWay(soon) && OnTheWay(late) && off <= way / (b.T - a.T) * (frame + StepMs);

                bool OnTheWay(Rec one)
                {
                    double toX = one.Num(1) - a.Num(1), toY = one.Num(2) - a.Num(2), along = toX * x + toY * y;
                    return along >= 0 && along <= way && Math.Abs(toX * y - toY * x) <= Beside;
                }
            }

            IEnumerable<Rec> Drops(Recording one, long from, long to) => Between(one.InOrder("cos"), from, to).Where(c => c.F[0] == h.F[0]);
            bool IsOnBoth(Rec drop) => Drops(other, drop.T - NextMs / 2, drop.T + NextMs / 2).Any(o => Length(o, drop) <= Same);
            static double Length(Rec one, Rec two) => Math.Sqrt((one.Num(1) - two.Num(1)) * (one.Num(1) - two.Num(1)) + (one.Num(2) - two.Num(2)) * (one.Num(2) - two.Num(2)));
        }

        // A ball of water ends with a ring of three drops round it. The host's was still in the hand as the blow came, the guest's had flown 1.8 units and ended there, where its player saw it
        // (cast-back-water-versus 2026-12-30_12-23-42, 17.2 s). Only drops on the ring of a ball of the same wizard that ends then on that screen, only if the blow is on both, and only
        // as far apart as the guest's ball has flown.
        // The ring is as wide as the ball, which grows while it is charged: Lerp(0.5, 1.25, charge) (WaterBallProjectile.Update), so a ball that the host's wizard dropped a little earlier has
        // a narrower one, 0.88 against 0.95 (cast-back-water+fps120 2027-01-02_05-11-21, 12.5 s). A ring of another width than 0.95 only as the Vacuum Flame's smoke (SmokeOfItsEnd.cs): the
        // guest's own ball of that cast, in the hand on the host, thrown here shortly before and gone on the way of that throw, as one and the same blow strikes, and both rings whole.
        private bool DropsRoundABallThatABlowEnded(Rec h, Rec g)
        {
            const string Ball = "WaterBall";
            const int EndMs = 60, BlowMs = 60, SameCastMs = 400;
            const double Usual = 0.95, Narrowest = 0.5, Widest = 1.25, Same = 0.05, FlownUpTo = 5;
            const double InTheHand = 0.3, SameHand = 0.5, OwnFlownUpTo = 3, SameWay = 20;
            if (h.F[0] != "WaterDropEmitter" || g.F[0] != h.F[0]) return false;
            return Ended(_host, h).Any(there => Ended(_guest, g).Any(here => here.Wizard == there.Wizard && Apart(there.At, here.At) <= FlownUpTo
                && (Math.Abs(there.Ring - Usual) <= Same && Math.Abs(here.Ring - Usual) <= Same || OwnBallInTheHandThere(there, here))));

            bool OwnBallInTheHandThere((string Wizard, Rec Shot, Rec At, double Ring) there, (string Wizard, Rec Shot, Rec At, double Ring) here)
            {
                if (_guest.Slot == "0" || here.Wizard != "w" + _guest.Slot || Blow(_host, h) is not { } blow || blow != Blow(_guest, g)) return false;
                var (theirs, mine) = (there.Shot, here.Shot);
                if (Math.Abs(theirs.T - mine.T) > SameCastMs || Length(theirs.Num(2) - mine.Num(2), theirs.Num(3) - mine.Num(3)) > SameHand) return false;
                if (Length(there.At.Num(0) - theirs.Num(2), there.At.Num(1) - theirs.Num(3)) > InTheHand) return false;
                double x = here.At.Num(0) - mine.Num(2), y = here.At.Num(1) - mine.Num(3), flown = Length(x, y);
                if (flown <= InTheHand || flown > OwnFlownUpTo) return false;
                if (TurnOf(_guest, mine) is not { } way || !Says(way) || way.T > g.T || g.T - way.T > LongestTripMs) return false;
                return Math.Abs(Math.IEEERemainder(Math.Atan2(y, x) * 180 / Math.PI - way.Num(0), 360)) <= SameWay
                    && Whole(_host, h, there.At, there.Ring) && Whole(_guest, g, here.At, here.Ring);
            }

            string? Blow(Recording game, Rec drop) => Between(game.InOrder("blow", _guest.Slot), drop.T - BlowMs, drop.T + BlowMs).Select(b => b.F[0]).FirstOrDefault();

            // Of the ring's drops the recording names three, a third of it apart, the first one above the ball.
            static bool Whole(Recording game, Rec drop, Rec at, double ring)
            {
                var all = game.OfItsFrame(game.InOrder("cos"), drop.T).Where(c => c.F[0] == drop.F[0]).ToList();
                return new (double X, double Y)[] { (0, 1), (0.866, -0.5), (-0.866, -0.5) }
                    .All(p => all.Exists(c => Length(c.Num(1) - at.Num(0) - ring * p.X, c.Num(2) - at.Num(1) - ring * p.Y) <= Same));
            }

            IEnumerable<(string Wizard, Rec Shot, Rec At, double Ring)> Ended(Recording one, Rec drop) =>
                Between(one.InOrder("went"), drop.T - EndMs, drop.T + EndMs).Where(w => w.Key.StartsWith("p", StringComparison.Ordinal))
                .Select(w => (Shot: one.InOrder("prj").FindLast(p => "p" + p.Key == w.Key && p.T <= w.T), At: w, Ring: Length(w.Num(0) - drop.Num(1), w.Num(1) - drop.Num(2))))
                .Where(s => s.Shot != null && s.Shot.F[1] == Ball && s.Ring >= Narrowest - Same && s.Ring <= Widest + Same
                    && Between(one.InOrder("blow"), drop.T - BlowMs, drop.T + BlowMs).Any(b => "w" + b.Key == s.Shot.F[0]))
                .Select(s => (s.Shot!.F[0], s.Shot!, s.At, s.Ring));
            static double Apart(Rec one, Rec two) => Length(one.Num(0) - two.Num(0), one.Num(1) - two.Num(1));
            static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
        }

        // The ice boss's three balls circle round him until he throws them, and each leaves its drop where it is then. In one long frame they circle on (ground-aims
        // 2026-12-30_06-26-33, 156.4 s: 199 ms on the guest, 2.2 units). Or in one while he winds up: they are turned in each picture, and the ring stays that much ahead (2026-12-31_20-17-21, 621.0 s:
        // 121 ms on the guest, 0.37 s before the throw, 1.6 units; in the 33 other throws of that run 0 to 10 degrees, there 33). No further than they circle in that frame and two usual ones. Only as he throws on both screens, and only if his bombs come to the same places.
        private bool DropOfTheIceBosssRingInALongFrame(Rec h, Rec g)
        {
            const string Throw = "IceBossWaterBomb", Bomb = "WaterBomb";
            const int JustMs = 10, ThrowMs = 1500, Bombs = 3;
            const double Same = 0.5, UnitsPerMs = 0.0145, UsualMs = 34, Ring = 4; // his balls are up to 3 from the middle of their ring, which is 1 above his feet
            if (h.F[0] != "WaterDropEmitter" || g.F[0] != h.F[0]) return false;
            double off = Math.Sqrt((h.Num(1) - g.Num(1)) * (h.Num(1) - g.Num(1)) + (h.Num(2) - g.Num(2)) * (h.Num(2) - g.Num(2)));
            if (off > UnitsPerMs * (Math.Max(LongestSinceTheThrow(_host, h), LongestSinceTheThrow(_guest, g)) + UsualMs)) return false;
            var hosts = Thrown(_host, h);
            var guests = Thrown(_guest, g);
            return hosts.Count == Bombs && guests.Count == Bombs && hosts.All(b => guests.Exists(o => Math.Abs(o.Num(2) - b.Num(2)) <= Same && Math.Abs(o.Num(3) - b.Num(3)) <= Same));

            // 0: none, or he does not throw.
            double LongestSinceTheThrow(Recording one, Rec drop) => Began(one, drop) is not { } began ? 0
                : one.InOrder("feel").Where(f => f.F[0] == "hitchMs" && f.T > began.T && f.T <= drop.T + JustMs).Select(f => f.Num(1)).DefaultIfEmpty(0).Max();

            Rec? Began(Recording one, Rec drop) => Between(one.InOrder("atk"), drop.T - ThrowMs, drop.T).LastOrDefault(a => a.F[1] == Throw
                && Math.Sqrt((a.Num(2) - drop.Num(1)) * (a.Num(2) - drop.Num(1)) + (a.Num(3) - drop.Num(2)) * (a.Num(3) - drop.Num(2))) <= Ring);

            List<Rec> Thrown(Recording one, Rec drop) => Began(one, drop) == null ? new List<Rec>()
                : Between(one.InOrder("atk"), drop.T - JustMs, drop.T + JustMs).Where(a => a.F[1] == Bomb).ToList();
        }

        // Chaos Eraser flashes on its way each 0.1 to 0.15 s, and the game rolls that on each screen by itself (ChaosEraser.EffectDelay). The signature's seven fly side by side
        // at 32 units a second, so a flash of one screen can have none of the other's near it (122.7 s). Only if both lie on the way of one that flies there.
        // The last boss shoots such seven too (FinalBossSuperEraser). They do not begin before his body but before his hands: their way is square to their row, to the side that each screen wrote down for them in whole degrees
        // (playthrough 2026-12-30_14-26-02, 959.4 s: the nearest flash of the guest's was 1.56 units away, and the row named one left over, at 8.5).
        private bool FlashedOnTheWayOfAShot(string kind, string name, Rec h, Rec g) =>
            kind == "cos" && name == "ChaosLightningBurst" && OnTheWay(_host, h) && OnTheWay(_guest, g);

        private bool OnTheWay(Recording game, Rec flash)
        {
            const string Shot = "ChaosEraser";
            const int FlightMs = 2000, SameCastMs = 50;
            const double Beside = 0.3, SquareToTheRow = 0.999, OutOfTheRow = 0.5; // within 2.5 degrees; 30 degrees
            var flying = Between(game.InOrder("prj"), flash.T - FlightMs, flash.T).Where(p => p.F[1] == Shot && p.F[0][0] is 'w' or 'e').ToList();
            return flying.Exists(shot =>
            {
                double wayX, wayY;
                var row = flying.FindAll(p => p.F[0] == shot.F[0] && Math.Abs(p.T - shot.T) <= SameCastMs);
                if (shot.F[0][0] == 'e')
                {
                    if (TurnOf(game, shot) is not { } turn || turn.F[0] == Unsaid) return false;
                    (double saidX, double saidY) = (Math.Cos(turn.Num(0) * Math.PI / 180), Math.Sin(turn.Num(0) * Math.PI / 180));
                    // One that takes a wizard sends another on from there, which is none of the row: on a guest that was late for the word it came 22 ms after the seven, and the row was
                    // taken to lie along their way (attack-meets-4 2027-01-01_12-10-08, 186.6 s).
                    row.RemoveAll(p => !ReferenceEquals(p, shot) && Math.Abs((p.Num(2) - shot.Num(2)) * saidX + (p.Num(3) - shot.Num(3)) * saidY)
                        > OutOfTheRow * Math.Sqrt(Math.Pow(p.Num(2) - shot.Num(2), 2) + Math.Pow(p.Num(3) - shot.Num(3), 2)));
                    var (one, last) = (row.OrderBy(p => p.Num(3)).First(), row.OrderBy(p => p.Num(3)).Last());
                    if (one.Num(3) == last.Num(3)) (one, last) = (row.OrderBy(p => p.Num(2)).First(), row.OrderBy(p => p.Num(2)).Last());
                    (wayX, wayY) = (last.Num(3) - one.Num(3), one.Num(2) - last.Num(2));
                    if (wayX * saidX + wayY * saidY < 0) (wayX, wayY) = (-wayX, -wayY);
                    if (wayX * saidX + wayY * saidY < SquareToTheRow * Math.Sqrt(wayX * wayX + wayY * wayY)) return false;
                }
                else
                {
                    if (PlaceAt(game.InOrder("wiz", shot.F[0][1..]), shot.T) is not var (fromX, fromY)) return false;
                    // Those of one cast begin in a row before their wizard, and all fly the same way.
                    (wayX, wayY) = (row.Average(p => p.Num(2)) - fromX, row.Average(p => p.Num(3)) - fromY);
                }
                double length = Math.Sqrt(wayX * wayX + wayY * wayY);
                if (length == 0) return false;
                (double x, double y) = (flash.Num(1) - shot.Num(2), flash.Num(2) - shot.Num(3));
                double along = (x * wayX + y * wayY) / length;
                return Math.Abs(x * wayY - y * wayX) / length <= Beside && along >= -Beside && along <= FastestShot * (flash.T - shot.T) / 1000 + Beside;
            });
        }
    }
}
