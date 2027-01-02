using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // How evenly wizards and enemies move (kind "move", see MotionMeter.cs of the mod).
    internal sealed partial class Comparer
    {
        /// <summary>The seconds in which one screen saw some bodies move. Of the same bodies, the screen of their player (for enemies the host's) shows
        /// what is the game's own.</summary>
        internal sealed class Motion
        {
            internal double Way, LongestBack, Jump, Uneven;
            private double _said; // the way of the seconds that say how even it was
            internal int SaidSeconds; // those that say how even it was
            internal int Seconds, Backs, GlideMs, TreadMs, Restarts;

            /// <param name="put">The test or the game put it elsewhere in that second, which says nothing about how even it goes. Everything else of it counts.</param>
            internal void Add(Rec r, bool put)
            {
                Seconds++;
                // The share of a second in all is its way. Somebody who vanishes to another part of the level goes 377 units in one frame, and that second
                // alone was half of the whole: 77 % on the guest against 50 %, and 51 against 59 % without it (enemies-super-1 2026-12-28_03-12-33).
                bool vanished = r.Num(3) > FarAway;
                if (!vanished) Way += r.Num(0);
                Backs += (int)r.Num(1);
                LongestBack = Math.Max(LongestBack, r.Num(2));
                Jump = Math.Max(Jump, r.Num(3));
                // -1: too little of a steady way in it to say (MotionMeter.NotSaid). Everything else of that second counts.
                if (!vanished && !put && r.Num(4) >= 0)
                {
                    SaidSeconds++;
                    _said += r.Num(0);
                    Uneven += r.Num(4) * r.Num(0);
                }
                GlideMs += (int)r.Num(5);
                TreadMs += (int)r.Num(6);
                Restarts += (int)r.Num(7);
            }

            /// <summary>These seconds in motion, and with what they say of how even it was also what the other part says: one sum over the seconds of both, each by its way.</summary>
            internal Motion HowEvenWith(Motion part) => new() { Seconds = Seconds, SaidSeconds = SaidSeconds + part.SaidSeconds, _said = _said + part._said, Uneven = Uneven + part.Uneven };

            internal double BacksAMinute => Seconds == 0 ? 0 : Backs * 60.0 / Seconds;
            internal double Unevenness => _said > 0 ? Uneven / _said : 0;

            public override string ToString() => FormattableString.Invariant(
                $"{BacksAMinute:0.#} steps back a minute (longest {LongestBack:0.00}), {Unevenness:0} % uneven, longest jump {Jump:0.00}, glided {GlideMs} ms, walked on the spot {TreadMs} ms, {Restarts} pictures begun again, in {Seconds} s ({SaidSeconds} of them say how even)");
        }

        internal readonly List<(string Whose, Motion Copy, Motion Original)> Motions = new();
        internal int TurnsTakenBack;
        /// <summary>What the seconds of refused casts say of how evenly the other guests' wizards went. null: there were none.</summary>
        internal string? InRefusedCasts;

        private const int TossedBacks = 4; // steps back in a second, where it is played
        private const int StoodWay = 8;       // the field of a row
        private const double FarForNoWay = 3; // units in a second; standing about or a hop comes to less
        private const double PutAJump = 2, PutJumpsApart = 0.5; // units
        private const int MostJumps = 7; // of the longest one's length, in a second
        private const double FarAway = 100; // units, more than any dash or leap and than a screen is wide
        private const double StepsASecond = 100; // of the game's physics

        // A test puts an enemy elsewhere at once, and says so (kind "apart", "put"). The guests hear of no such move: the host's enemy goes there in one frame and the copy in
        // four, as it does wherever it is behind. moved-aside does that with a knight 13 times, and those seconds were all that said how even an enemy went: 129 % beside 93
        // (2026-12-29_02-18-48). Only that enemy, and only how even the second is in which it was put.
        private bool PutElsewhereInThatSecond(Rec r)
        {
            const int GlidesMs = 300;
            return r.Key[0] == 'e' && _host.InOrder("apart", "put").Any(put => put.Num(0).ToString("0") == r.Key[1..] && put.T >= r.T - MoveRowMs - GlidesMs && put.T <= r.T);
        }

        // spike-turned lets the copy of a wizard begin each strike a quarter further round, and the mod turns it in its middle: its hop goes on around a corner. The test says so (kind "apart",
        // "turned"). Turned a frame after it began the copy went 127 to 130 % unevenly beside 105 to 110, and with the word 0.05 s later 115 beside 113 (ten runs of 2026-12-30 at 60 pictures);
        // five laps of it were the first run long enough to be judged (2026-12-31_17-40-22). Only that wizard, and only how even the second is in which that happened.
        private bool TurnedByTheTestInThatSecond(Rec r)
        {
            const int HopMs = 300;
            return r.Key[0] == 'w' && new[] { _host, _guest }.Any(from => from.InOrder("apart", "turned").Any(t => t.Num(0).ToString("0") == r.Key[1..] && t.T >= r.T - MoveRowMs - HopMs && t.T <= r.T));
        }

        // Thrown to and fro where it is played. Usually that shows as steps back; but a body that changes its direction with nearly every frame has no way against which
        // a step could go back, and MotionMeter counts none: 6.6 units in a second with a standing picture and not half a unit of steady way. The same second was
        // 12 steps back on the other screen (attack-meets-2 2026-12-29_13-55-44, the air boss's vortex at 147.2 s: 65 a minute beside 24).
        private static bool Tossed(Rec r) => r.Num(1) >= TossedBacks
            || r.F.Length > StoodWay && r.Num(4) < 0 && r.Num(3) <= 0 && r.Num(StoodWay) >= FarForNoWay;

        // The game itself puts a wizard elsewhere in one frame, on both screens alike: Void Shift does it five times in half a second, 7 to 8 units each. What such a
        // second says about evenness is the luck of how the hops fall into the frames and into the seconds: 477 % for one screen's and 164 for the other's of the same five
        // hops, and with it 132 % beside 107 for the whole run (moments-versus 2026-12-29_14-00-43, 174 s). A jump that only one screen shows counts as before, and so does a second
        // whose way is much longer than such hops, and one of an enemy: its copy glides after it.
        private bool PutByTheGameOnBoth(Rec r, List<Rec> others) =>
            r.Key[0] == 'w' && r.Num(3) >= PutAJump && r.Num(0) <= r.Num(3) * MostJumps && others.Exists(o => Math.Abs(o.T - r.T) <= MoveRowMs && Math.Abs(o.Num(3) - r.Num(3)) <= PutJumpsApart);

        // The same, by the way of the whole second. How long the longest step was is less what a walk covers in that frame, so a long frame made it another: 59.50 and 61.69 of the
        // same 62.10 units (rooms-lightning-2 2026-12-29_17-33-28, 224.0 s, a frame of 163 ms). And a flight goes in many steps: a room that calls the guest's wizard in flew it 63
        // to 153 units in 0.2 s, a dozen times in that run and more than nine tenths of all its way. No wizard walks or dashes 30 units in a second,
        // nor 10 in one frame: nearly all such seconds of that run and of the green one of 2026-12-28_15-05-25 had a step like that on both screens. A copy that alone jumps, or
        // jumps further within the same way, is told.
        private bool FlownByTheGameOnBoth(Rec r, List<Rec> others)
        {
            const double Flight = 30, InAFrame = 10, SameWay = 0.5;
            return r.Key[0] == 'w' && r.Num(0) >= Flight && r.Num(3) >= InAFrame
                && others.Exists(o => o.Num(3) >= InAFrame && Math.Abs(o.T - r.T) <= MoveRowMs && Math.Abs(o.Num(0) - r.Num(0)) <= SameWay);
        }

        // The end of a second cuts through a flight, and a part of it can be shorter than any limit: the host saw 6.83 units of one in a step and 12.83 in that second, 1063 % uneven,
        // the guest 11.23 and 13.24 (rooms-air-2 2026-12-29_16-33-04, 266.2 s; the other 75 came with the next second). But both screens say that the game carries the wizard
        // (state TeleToLoc). Only a second into which such a flight falls here, and only if the other screen has the same one.
        private bool CarriedByTheGameOnBoth(Rec r, Recording here)
        {
            const int SameFlightMs = 500;
            if (r.Key[0] != 'w') return false;
            string slot = r.Key[1..];
            var there = (here == _host ? _guest : _host).InOrder("wst", slot).Where(s => s.F[0] == Carried).ToList();
            var states = here.InOrder("wst", slot);
            for (int i = 0; i < states.Count && states[i].T <= r.T; i++)
                if (states[i].F[0] == Carried && (i + 1 == states.Count || states[i + 1].T >= r.T - MoveRowMs) && there.Exists(s => Math.Abs(s.T - states[i].T) <= SameFlightMs)) return true;
            return false;
        }

        // Somebody who runs against a pillar or a wall gets nowhere, and the physics of the game can push the body half a pixel back and forth there, by where exactly it stands. The pillars of
        // the earth boss did it to the host's own wizard, which nothing steers (fault-wan-200+fps120 2026-12-31_09-56-09, 0.77|41.99, 15 steps in a second), and a day later to three copies at the
        // same pillars, each step 0.02 units, while their players' wizards stood still 0.07 units beside (2027-01-01_10-58-16, 62.6 s: 17, 13 and 20 steps, 80 a minute beside 0).
        // Nobody can see that. Only steps so small, of a wizard that runs on the spot for a third of a second, on both screens, at one place. Longer steps are told, and a copy that is held
        // while its player goes on. The steps alone are left out; everything else of that second counts.
        private bool TremblesWhereBothRunOnTheSpot(Rec r, Recording shown, Recording played)
        {
            const double APicturesDot = 0.035; // units; MotionMeter.BackBy is about half of one, and the row is rounded to 0.01
            const double SamePlace = 0.15;
            if (r.Key[0] != 'w' || r.Num(1) < 1 || r.Num(2) > APicturesDot) return false;
            return OnTheSpot(shown) is { } here && OnTheSpot(played) is { } there && Math.Abs(here.X - there.X) <= SamePlace && Math.Abs(here.Y - there.Y) <= SamePlace;

            // The longest time in that second in which its places lie within half a dot of each other, though it runs.
            (double X, double Y)? OnTheSpot(Recording game)
            {
                const int LeastMs = 300;
                const double Still = 0.05;
                var rows = Between(game.InOrder("wiz", r.Key[1..]), r.T - MoveRowMs, r.T).ToList();
                for (int i = 0; i < rows.Count; i++)
                {
                    int k = i;
                    while (k < rows.Count && rows[k].F[3] == "Run" && Math.Abs(rows[k].Num(0) - rows[i].Num(0)) <= Still && Math.Abs(rows[k].Num(1) - rows[i].Num(1)) <= Still) k++;
                    if (k > i && rows[k - 1].T - rows[i].T >= LeastMs) return (rows[i].Num(0), rows[i].Num(1));
                }
                return null;
            }
        }

        private const string Carried = "TeleToLoc";

        // The sums above take a guest's own wizard for the measure of its copies, so they never tell of it itself, and a second in which it shakes is even left out of them (Tossed). It
        // shook with 17 steps back in a second at two pillars that held the host's, and only the copies beside it, with 8, were told (fault-lossy-5 2026-12-30_00-18-43, 69.8 s).
        // In 4584 such seconds of 146 runs of 29 and 30 December those two were the only ones with 8 or more beside a calm copy; the next had 5.
        private bool OwnShakesAlone(Rec r)
        {
            const int Shakes = 8, Calm = 1;
            const int BesideMs = MoveRowMs * 3 / 2;
            var there = _host.InOrder("move", r.Key).FindAll(o => Math.Abs(o.T - r.T) <= BesideMs);
            return r.Num(1) >= Shakes && there.Count > 0 && there.TrueForAll(o => o.Num(1) <= Calm);
        }

        // A friend's wizard casts, both guests see it begin, and the host, which holds that press until a blow, refuses it: the host's copy, which stands beside the friend's as "where
        // they are played", never did any of it. moments-random-refused has hardly a second without one: 60 % beside 40 in all, 61 beside 39 in those seconds and 49 beside 47 in the
        // others, and 64 on the screen of that wizard's own player (2026-12-31_21-44-39, +fps120). At 60 pictures it was 46 beside 30 each time. Only that wizard, only from its press until it
        // is home again, and only how even the second is that a part of it falls into. Those seconds are held against the player's own screen, which showed the same casts.
        private bool InARefusedCast(Rec r) => Refused.Spans.Exists(s => r.Key == "w" + s.Slot && s.From <= r.T && s.Until >= r.T - MoveRowMs);

        // Of the copies of the other guests' wizards. What is left beside the host's is judged as in every run, if it is long enough. If neither part is but both together are, they are judged
        // together: refused-sweep-chaos+fps120 2027-01-02_07-23-57 has 21 s, 19 beside the host's and 2 in refused casts. Without the screens of their players that is told instead.
        private void MovesInRefusedCasts(Motion rest, Motion restOfHosts, Rule rule, Func<Rec, bool> judged)
        {
            bool OfAnother(Rec r) => r.Key[0] == 'w' && r.Key != "w0" && r.Key != "w" + _guest.Slot;
            var shown = _guest.InOrder("move").Where(r => OfAnother(r) && judged(r) && InARefusedCast(r)).ToList();
            if (shown.Count == 0) return;
            Motion copy = new(), own = new(), hosts = new();
            foreach (var r in shown) copy.Add(r, false);
            foreach (var r in _host.InOrder("move").Where(r => OfAnother(r) && judged(r) && InARefusedCast(r))) hosts.Add(r, false);
            var players = _others?.Value.Where(o => o.Role != "host" && o.Slot != _guest.Slot).ToList() ?? new List<Recording>();
            foreach (var player in players)
                foreach (var r in player.InOrder("move", "w" + player.Slot).Where(r => judged(r) && InARefusedCast(r))) own.Add(r, false);
            int left = Math.Min(rest.SaidSeconds, restOfHosts.SaidSeconds), here = Math.Min(copy.SaidSeconds, own.SaidSeconds);
            InRefusedCasts = FormattableString.Invariant($"of these beside a cast that the host refused: {copy.Unevenness:0} % uneven ({copy.SaidSeconds} s), on their players' own screens {own.Unevenness:0} % ({own.SaidSeconds} s); {left} s are left to hold against the host's copies{(left < rule.LeastSeconds ? $", too few to judge alone (at least {rule.LeastSeconds})" : "")}");
            if (!rule.Compare || rule.UnevenMore <= 0) return;
            const string Whose = "other guests' wizards on the guest's screen, in the seconds of casts that the host refused";
            if (here >= rule.LeastSeconds)
            {
                if (copy.Unevenness > own.Unevenness + rule.UnevenMore)
                    Report("move", Time.Start, $"{Whose}: moved {copy.Unevenness:0} % unevenly, {own.Unevenness:0} % on their players' own screens (at most {rule.UnevenMore} points more; {copy.Seconds} s in motion)");
            }
            // One original for both parts: the host's copies, and in the seconds of refused casts the screens of their players.
            else if (left < rule.LeastSeconds && own.SaidSeconds > 0 && shown.TrueForAll(r => players.Exists(p => "w" + p.Slot == r.Key))
                && Math.Min(rest.SaidSeconds + copy.SaidSeconds, restOfHosts.SaidSeconds + own.SaidSeconds) >= rule.LeastSeconds)
            {
                Motion all = rest.HowEvenWith(copy), played = restOfHosts.HowEvenWith(own);
                InRefusedCasts += FormattableString.Invariant($"; neither part is long enough alone, they were judged together: {all.Unevenness:0} % uneven ({all.SaidSeconds} s) beside {played.Unevenness:0} % ({played.SaidSeconds} s)");
                if (all.Unevenness > played.Unevenness + rule.UnevenMore)
                    Report("move", Time.Start, $"other guests' wizards on the guest's screen, judged together in and out of casts that the host refused: moved {all.Unevenness:0} % unevenly, {played.Unevenness:0} % where they are played (the host's copies and, in those casts, their players' own screens; at most {rule.UnevenMore} points more; {all.Seconds} s in motion)");
            }
            // Else the run is as short as those that were never judged.
            else if (left < rule.LeastSeconds && Math.Min(rest.SaidSeconds + copy.SaidSeconds, restOfHosts.SaidSeconds + hosts.SaidSeconds) >= rule.LeastSeconds)
                Report("move", Time.Start, $"{Whose}: nothing can be said of how evenly they moved. {left} s are left beside the host's copies and {here} s beside their players' own screens, {rule.LeastSeconds} are needed");
        }

        private void Moves()
        {
            var all = Groups("move").ToList();
            void Sum(string whose, bool copyOnGuest, Func<string, bool> which, bool friends = false)
            {
                Motion copy = new(), original = new();
                foreach (var body in all.Where(b => which(b.Key)))
                {
                    var played = copyOnGuest ? body.Host : body.Guest;
                    // Something throws it to and fro where it is played: the vortex of the air boss drew two wizards who stood still through its middle, back and forth,
                    // 5 to 17 times a second on both screens. How often each frame shows that is luck (attack-meets-2 2026-12-29_01-03-09: 203 a minute beside 157, and
                    // 111 beside 152 of the other wizard). Such seconds say nothing about a copy.
                    var tossed = played.FindAll(Tossed);
                    bool Calm(Rec r) => !tossed.Exists(t => Math.Abs(t.T - r.T) <= MoveRowMs) || !By(r, true, "ThrownToAndFro");
                    var shown = copyOnGuest ? body.Guest : body.Host;
                    var (shownBy, playedBy) = copyOnGuest ? (_guest, _host) : (_host, _guest);
                    bool Refusal(Rec r) => friends && InARefusedCast(r);
                    foreach (var r in shown.Where(Judged).Where(Calm)) copy.Add(r, Refusal(r) || By(r, PutElsewhereInThatSecond(r)) || By(r, TurnedByTheTestInThatSecond(r)) || By(r, PutByTheGameOnBoth(r, played)) || By(r, FlownByTheGameOnBoth(r, played)) || By(r, CarriedByTheGameOnBoth(r, shownBy)));
                    foreach (var r in shown.Where(Judged).Where(Calm))
                        if (By(r, TremblesWhereBothRunOnTheSpot(r, shownBy, playedBy))) copy.Backs -= (int)r.Num(1);
                    foreach (var r in played.Where(Judged).Where(Calm)) original.Add(r, Refusal(r) || By(r, PutElsewhereInThatSecond(r)) || By(r, TurnedByTheTestInThatSecond(r)) || By(r, PutByTheGameOnBoth(r, shown)) || By(r, FlownByTheGameOnBoth(r, shown)) || By(r, CarriedByTheGameOnBoth(r, playedBy)));
                }
                if (copy.Seconds > 0 && original.Seconds > 0) Motions.Add((whose, copy, original));
                if (friends) MovesInRefusedCasts(copy, original, _rules["move"], Judged);
            }
            Sum("the host's wizard on the guest's screen", true, key => key == "w0");
            Sum("the guest's wizard on the host's screen", false, key => key == "w" + _guest.Slot);
            Sum("other guests' wizards on the guest's screen (beside the host's copies)", true, key => key[0] == 'w' && key != "w0" && key != "w" + _guest.Slot, friends: true);
            Sum("enemies on the guest's screen", true, key => key[0] == 'e');
            var rule = _rules["move"];
            // The game moves bodies 100 times a second. At 144 frames every third one shows no step at all, at 30 each shows three or four:
            // boss-sync 2026-12-28_02-11-06, held at 30 on the host and 144 on the guest, 30 % uneven where it was played and 80 % for the copy.
            double hostsOwn = UnevenAt(_host.HeldFps), guestsOwn = UnevenAt(_guest.HeldFps);
            foreach (var (whose, copy, original) in rule.Compare ? Motions : new())
            {
                double ofTheRate = _host.HeldFps == null || _guest.HeldFps == null ? 0
                    : Math.Max(0, whose.EndsWith("host's screen") ? hostsOwn - guestsOwn : guestsOwn - hostsOwn);
                double unevenMore = rule.UnevenMore + ofTheRate;
                if (rule.BacksMore > 0 && copy.Backs >= rule.LeastBacks && copy.BacksAMinute > original.BacksAMinute + rule.BacksMore)
                    Report("move", Time.Start, $"{whose}: {copy.BacksAMinute:0} steps back a minute, {original.BacksAMinute:0} where they are played (at most {rule.BacksMore} more; {copy.Backs} in {copy.Seconds} s)");
                if (rule.UnevenMore > 0 && Math.Min(copy.SaidSeconds, original.SaidSeconds) >= rule.LeastSeconds && copy.Unevenness > original.Unevenness + unevenMore)
                    Report("move", Time.Start, $"{whose}: moved {copy.Unevenness:0} % unevenly, {original.Unevenness:0} % where they are played (at most {unevenMore:0} points more; {copy.Seconds} s in motion)");
            }

            // In percent, of a body that goes at one speed: how far the steps of single frames are from the usual one.
            static double UnevenAt(double? fps)
            {
                double steps = StepsASecond / (fps ?? StepsASecond), part = steps - Math.Floor(steps);
                return 200 * part * (1 - part) / steps;
            }
            foreach (var r in rule.Compare ? _guest.InOrder("move", "w" + _guest.Slot).Where(Judged).Where(OwnShakesAlone) : new List<Rec>())
                Report("move", r.T, $"the guest's own wizard went {r.Num(1):0} steps back in a second on its own screen, on the host it was calm");
            TurnsTakenBack = Of(_guest, "feel").Count(r => r.F[0] == "turnTakenBack" && Judged(r));

            bool Judged(Rec r) => Time.Steady(r.T, 1000) && !NearChange(r.T);
        }
    }
}
