using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What one long frame of a game explains of its own wizard, and of the news that waited for it; and what a test explains that puts an enemy elsewhere.
    internal sealed partial class Comparer
    {
        // The guest's game stood still in the middle of its own dash. The game counts a third of a second of such a frame at the most, and the dash was over with it, after
        // a shorter way (spells-water 2026-12-29_12-09-08, 136.9 s: a frame of 372 ms, 1.2 units instead of 5.1). It is led on to the host's place afterwards, and that is
        // judged. Only the end of that dash, in the very frame, and only on the way between its beginning and where the host's ended.
        private (Rec Begun, Rec Ended)? OwnDashInALongFrame(long t)
        {
            const int BeforeMs = 5, AfterMs = 20;
            var frame = _guest.Feel("hitchMs").Find(f => f.Num(1) > _rules["feel"].FrameMs && f.T >= t - BeforeMs && f.T <= t + AfterMs);
            if (frame == null) return null;
            var states = _guest.InOrder("wst", _guest.Slot.ToString());
            int end = states.FindLastIndex(r => r.T <= frame.T + SameFrameMs);
            if (end < 1 || states[end].T < frame.T - AfterMs || !IsDash(states[end - 1])) return null;
            var begun = states[end - 1];
            return begun.T <= frame.T - frame.Num(1) + AfterMs * 2 && begun.T >= frame.T - frame.Num(1) - LongestDashMs ? (begun, states[end]) : null;
        }

        // A Poison Bolas that meets nobody any more flies for its time, folds up for a quarter of a second while it still flies, and bursts into leaves. These are two clocks, one started
        // by the end of the other, and the game looks at each once in a frame: an end that falls into a long frame is seen that much later, while the flight goes on at 25 units a second.
        // Three screens' burst up to 2.4 units apart on one line (moments-random 2026-12-29_00-26-22, 13-37-09 and 2026-12-30_20-39-04: 292.3, 306.7 and 317.4 s, frames of 39 to 187 ms).
        // The leaves hurt nobody. Only if the one that flew further had such a frame at one of the two ends, by no more than that frame's way, along the flight, and if nobody was struck then.
        private bool LeavesOfABolasWhoseTimeWasUpInALongFrame(Rec h, Rec g, double distance)
        {
            const string Leaves = "FallingLeafBurstEmitter", Bolas = "PoisonBolasProjectile";
            const int LivesMs = 4000, FoldsMs = 250, StruckMs = 100, LongMs = 30; // it glides to one that it struck, and bursts there after the same quarter of a second
            const double UnitsPerMs = 0.025;
            if (h.F[0] != Leaves || g.F[0] != Leaves) return false;
            if (ThrownBy(_host, h) is not { } thrower || ThrownBy(_guest, g) != thrower || Struck(_host, h, thrower) || Struck(_guest, g, thrower)) return false;
            if (_host.InOrder("wiz", thrower[1..]).LastOrDefault(r => r.T <= h.T) is not { } from) return false;
            double wayX = h.Num(1) - from.Num(0), wayY = h.Num(2) - from.Num(1), far = Math.Sqrt(wayX * wayX + wayY * wayY), offX = g.Num(1) - h.Num(1), offY = g.Num(2) - h.Num(2);
            if (far <= distance) return false;
            double along = (offX * wayX + offY * wayY) / far, beside = Math.Abs(offX * wayY - offY * wayX) / far;
            var (game, last) = along > 0 ? (_guest, g) : (_host, h);
            double frame = game.LongestFrame(last.T - FoldsMs - LongMs, last.T + LongMs);
            return frame >= LongMs && beside <= distance && Math.Abs(along) <= distance + frame * UnitsPerMs;

            // Only if there was no other one that these leaves could be of.
            static string? ThrownBy(Recording game, Rec leaves) =>
                game.InOrder("prj").Where(r => r.T >= leaves.T - LivesMs && r.T <= leaves.T && r.F.Length > 1 && r.F[1] == Bolas).ToList() is [{ } one] && one.F[0].StartsWith('w') ? one.F[0] : null;

            static bool Struck(Recording game, Rec leaves, string thrower) =>
                Between(game.InOrder("hit"), leaves.T - FoldsMs - StruckMs, leaves.T).Any(r => r.F.Length > 2 && r.F[2] == thrower);
        }

        // The time of a Poison Bolas can also run out in the very picture in which it touches a wall. The screen with the touch first stops it there, and it cracks; the other lets it fly on for the
        // quarter of a second in which it folds up, 6.2 units further on the same line, and it never cracks (spells-earth+fps120 2026-12-31_21-10-11, 232.7 s: seven in the air at once).
        // The leaves hurt nobody. Only if the nearer ones came a quarter of a second after a crack at their very place, the others lie on the line from where one was thrown, no further than that
        // time's way, their time ran out within two pictures of the touch, no crack was there on that screen, and nobody stands where it stopped.
        private bool LeavesOfABolasAtAWallAsItsTimeRanOut(Rec h, Rec g) =>
            h.F[0] == BolasLeaves && g.F[0] == BolasLeaves && (StoppedAsItsTimeRanOut(_host, h, _guest, g) || StoppedAsItsTimeRanOut(_guest, g, _host, h));

        /// <summary>The crack of such a one, which the other screen never had.</summary>
        private bool CrackOfABolasAtAWallAsItsTimeRanOut(Rec crack, Recording here, Recording there)
        {
            const int LeavesWithinMs = 400;
            return crack.F[0] == BolasCrack && Between(here.InOrder("cos"), crack.T, crack.T + LeavesWithinMs).Any(near => near.F[0] == BolasLeaves && BetweenLeaves(near, crack) <= SameSpot
                && Between(there.InOrder("cos"), near.T - LeavesWithinMs, near.T + LeavesWithinMs).Any(far => far.F[0] == BolasLeaves && StoppedAsItsTimeRanOut(here, near, there, far)));
        }

        private const string BolasLeaves = "FallingLeafBurstEmitter", BolasCrack = "VineWhip";
        private const double SameSpot = 0.1;

        private static double BetweenLeaves(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(1) - b.Num(1), 2) + Math.Pow(a.Num(2) - b.Num(2), 2));

        private static bool StoppedAsItsTimeRanOut(Recording here, Rec near, Recording there, Rec far)
        {
            const int LivesMs = 4000, FoldsMs = 250, TwoPicturesMs = 35;
            const double UnitsPerMs = 0.025, Beside = 0.3, Around = 1.5;
            double picture = Math.Max(here.LongestFrame(near.T - FoldsMs - TwoPicturesMs, near.T), there.LongestFrame(far.T - FoldsMs - TwoPicturesMs, far.T));
            if (Between(here.InOrder("snd"), near.T - FoldsMs - TwoPicturesMs - (long)picture, near.T - FoldsMs + TwoPicturesMs).LastOrDefault(s => s.F[0] == BolasCrack && BetweenLeaves(s, near) <= SameSpot) is not { } touch) return false;
            if (Math.Abs(far.T - FoldsMs - touch.T) > TwoPicturesMs + picture || BetweenLeaves(near, far) > (FoldsMs + picture) * UnitsPerMs) return false;
            if (Between(there.InOrder("snd"), touch.T - FoldsMs, far.T).Any(s => s.F[0] == BolasCrack && BetweenLeaves(s, near) <= Around)) return false;
            if (Between(here.InOrder("ene"), touch.T - FoldsMs, touch.T).Concat(Between(here.InOrder("wiz"), touch.T - FoldsMs, touch.T))
                .Any(who => Math.Abs(who.Num(0) - near.Num(1)) <= Around && Math.Abs(who.Num(1) - near.Num(2)) <= Around)) return false;
            return Between(here.InOrder("prj"), near.T - LivesMs, touch.T).Any(p => p.F.Length > 3 && p.F[1] == "PoisonBolasProjectile" && p.F[0].StartsWith('w')
                && BetweenLeaves(far, near) <= Math.Sqrt(Math.Pow(far.Num(1) - p.Num(2), 2) + Math.Pow(far.Num(2) - p.Num(3), 2)) && OffTheWay(near.Num(1), near.Num(2), p.Num(2), p.Num(3), far.Num(1), far.Num(2)) <= Beside);
        }

        // How old the picture of a wizard is by a frame in which the guest's game stood still: all of the frame, if it stood after it where it had been before it, but for what it walks from
        // one picture to the next. One that went on in the frame is judged as ever: for a dash there is OwnDashInALongFrame. After the frame no longer than any difference may last,
        // but for further long frames (Recording.ShownSince).
        private long StoodStillInALongFrame(List<Rec> guest, long t, int withinMs)
        {
            const int DrawnMs = 40, NextMs = 120; // the pictures are written down every tenth of a second
            const double Still = 0.5;
            foreach (var s in _guest.Stalls.Where(s => s.From <= t && _guest.ShownSince(s, t, withinMs) < withinMs).Reverse())
            {
                int first = FirstAtOrAfter(guest, s.To - DrawnMs);
                int before = FirstAtOrAfter(guest, s.From + DrawnMs) - 1;
                if (before < 0 || first >= guest.Count || first <= before || guest[first].T > s.To + NextMs) continue;
                double x = guest[first].Num(0) - guest[before].Num(0), y = guest[first].Num(1) - guest[before].Num(1);
                double walks = UnitsPerMs * (Math.Max(0, s.From - guest[before].T) + Math.Max(0, guest[first].T - s.To));
                if (Math.Sqrt(x * x + y * y) <= Still + walks) return Math.Min(s.To, t) - s.From;
            }
            return 0;
        }

        private const int LongestDashMs = 400;
        private static bool IsDash(Rec state) => state.F[0].EndsWith("Dash", StringComparison.Ordinal);

        // The host's wizard runs against a gap between an enemy and a wall, a hand too narrow, and its copy slips through. The mod puts the copy back when it has been more than a unit
        // off for 0.1 s (CopyPath.HeldSec), and until then it runs on: 1.9 units at the most (moments-random 2026-12-29_16-41-53, 235.4 s: 1.6). Only while the host's runs on the
        // spot with an enemy at its side, no further than that, and only if the copy was with it just before and just after.
        private bool SlippedPastWhatHoldsTheHosts(List<Rec> host, List<Rec> guest, Rec g, double off)
        {
            const double Farthest = 1 + 0.1 * 9, OnTheSpot = 0.15, Beside = 1, There = 0.6;
            const int AwayMs = 350, BackMs = 250;
            if (off > Farthest || g.F.Length < 4 || g.F[3] != "Run") return false;
            var stood = Between(host, g.T - AwayMs, g.T + BackMs).Where(r => r.F.Length > 3 && r.F[3] == "Run").ToList();
            if (stood.Count < 3 || stood[0].T > g.T - 100) return false;
            var at = stood[0];
            double Off(Rec r) => Math.Sqrt(Math.Pow(r.Num(0) - at.Num(0), 2) + Math.Pow(r.Num(1) - at.Num(1), 2));
            return stood.All(r => Off(r) <= OnTheSpot) && _host.Of("ene").Any(e => e.T >= stood[0].T && e.T <= g.T && Off(e) <= Beside)
                && Between(guest, g.T - AwayMs, g.T - 1).Any(r => Off(r) <= There) && Between(guest, g.T + 1, g.T + BackMs).Any(r => Off(r) <= There);
        }

        // A familiar of the charge kind flies 0.15 s, set from place to place by the pictures. The host's game stood still for most of that, and its familiar was past the enemy
        // without a blow; the guest's struck it (moments-random 2026-12-29_16-50-47, 329.8 s: a frame of 127 ms). The game does so alone too, and only the host's blows count.
        // Only for the splash and the sparks of a blow of that wizard in the guest's flight, while the host's familiar flew in such a frame and none of that wizard's blows met this enemy.
        private bool BlowOfAFamiliarThatTheHostsFlewPast(Rec g)
        {
            const int FlightMs = 150, AttackMs = 1500, JustMs = 35, NoBlowMs = 1000;
            if (!g.F[0].EndsWith("HitEffect", StringComparison.Ordinal) && g.F[0] != "HitSparkEmitter") return false;
            var blow = _guest.OfItsFrame(_guest.InOrder("hit"), g.T).FirstOrDefault(b => b.F.Length > 2 && b.F[2].StartsWith('w'));
            if (blow == null || Between(_host.InOrder("hit", blow.Key), g.T - NoBlowMs, g.T + NoBlowMs).Any(b => b.F.Length > 2 && b.F[2] == blow.F[2])) return false;
            bool Has(Recording game) => Between(game.InOrder("atk"), g.T - AttackMs, g.T).Any(a => a.F[0] == blow.F[2] && a.F[1].EndsWith("ChargeFamiliar", StringComparison.Ordinal));
            if (!Has(_host) || !Has(_guest)) return false;
            return _guest.Of("hst").Where(s => s.F[0] == "Attack" && s.T <= g.T && g.T - s.T <= AttackMs).Select(s => s.Key).Distinct().Any(who =>
            {
                if (_guest.InOrder("hst", who).FindLast(s => s.T <= g.T)?.F[0] != "Attack") return false;
                var its = _host.InOrder("hst", who);
                int over = its.FindIndex(s => s.F[0] != "Attack" && s.T >= g.T - AttackMs && its.Exists(b => b.F[0] == "Attack" && b.T < s.T && s.T - b.T <= AttackMs));
                return over > 0 && _host.Feel("hitchMs").Exists(f => f.Num(1) >= FlightMs / 2 && f.T <= its[over].T && its[over].T - f.T <= JustMs);
            });
        }

        // The same of a shot. The host's game stood still for 275 ms, 250 of them because the test wanted it, and its water ball was past the knight in that one frame, without a blow; the guests' struck it, and
        // the mod took that back (moments-1 2026-12-30_20-57-11, 303.6 s). Only for the look of a blow of a wizard whose same cast both screens have, in such a frame of the host's, and none of its blows met this one there.
        // Such a ball strikes more than once as it passes: its flight ends at the first strike, and what follows in the same frame of the host's belongs to it (moments-1 2026-12-31_17-47-50, 312.9 s: three in 124 ms).
        private bool BlowOfAShotThatTheHostsFlewPast(Rec g)
        {
            const int FlightMs = 1500, NoBlowMs = 1000, LongMs = 100, AheadMs = 50; // the caster's own ball was at the knight 28 ms before that frame began
            if (!g.F[0].EndsWith("HitEffect", StringComparison.Ordinal) && g.F[0] != "HitSparkEmitter") return false;
            var blow = _guest.OfItsFrame(_guest.InOrder("hit"), g.T).FirstOrDefault(b => b.F.Length > 2 && b.F[2].StartsWith('w'));
            if (blow == null || Between(_host.InOrder("hit", blow.Key), g.T - NoBlowMs, g.T + NoBlowMs).Any(b => b.F.Length > 2 && b.F[2] == blow.F[2])) return false;
            var held = _host.Feel("hitchMs").Where(f => f.Num(1) >= LongMs && f.T >= g.T && f.T - f.Num(1) <= g.T + AheadMs).ToList();
            if (held.Count == 0) return false;
            var ended = _guest.WithinAFrameOf(_guest.InOrder("went"), g.T).Concat(held.SelectMany(f => Between(_guest.InOrder("went"), f.T - (long)f.Num(1) - AheadMs, g.T))).Select(end => end.Key).ToHashSet();
            return Between(_guest.InOrder("atk"), g.T - FlightMs, g.T).Any(a => a.F[0] == blow.F[2]
                && Between(_host.InOrder("atk"), a.T - SameStepMs, a.T + SameStepMs).Any(b => b.F[0] == a.F[0] && b.F[1] == a.F[1])
                && ended.Contains("a" + a.Key));
        }

        // An Earth Minion crumbles where it is when its wizard loses the arcana. Here the test took it away in the middle of the minion's fall on its enemy: 221 ms after its leap on the host, 145 and 177 ms on
        // the guests, at 42.05, 44.08 and 43.57 of one fall (moments-1 2026-12-31_17-47-50, 325.0 s). Where a minion strikes is judged by its blow. Only for the same minion, dead in that moment on both screens,
        // after the same leap, in the same column between its top and the ground, and only if the one that fell for longer is the lower one.
        private bool CrumbledInItsFall(Rec h, Rec g)
        {
            const string Leap = "RockFormEffect";
            const int FallMs = 300, SameMs = 100, JustMs = 35;
            const double Beside = 0.5;
            if (h.F[0] != "RockDebrisEmitter" || g.F[0] != h.F[0] || Math.Abs(h.Num(1) - g.Num(1)) > Beside) return false;
            return _host.Of("hst").Select(s => s.Key).Distinct().Any(who =>
            {
                if (LeapOf(_host, who, h) is not Rec there || LeapOf(_guest, who, g) is not Rec here) return false;
                if (Math.Abs(there.Num(1) - here.Num(1)) > Beside || Math.Abs(there.Num(2) - here.Num(2)) > Beside) return false;
                long fellThere = h.T - there.T, fellHere = g.T - here.T;
                return Math.Abs(fellThere - fellHere) <= SameMs && (fellThere - fellHere) * (g.Num(2) - h.Num(2)) > 0;
            });

            // The leap is written down over the ground: its last two numbers say by how much.
            static Rec? LeapOf(Recording game, string who, Rec debris)
            {
                if (!Between(game.InOrder("hst", who), debris.T - JustMs, debris.T + JustMs).Any(s => s.F[0] == "Dead")) return null;
                var leap = Between(game.InOrder("cos"), debris.T - FallMs, debris.T).LastOrDefault(c => c.F[0] == Leap && c.F.Length > 9 && c.F[7] == "e" + who[1..]);
                return leap != null && Math.Abs(leap.Num(1) - debris.Num(1)) <= Beside
                    && debris.Num(2) <= leap.Num(2) + Beside && debris.Num(2) >= leap.Num(2) - leap.Num(9) - Beside ? leap : null;
            }
        }

        // How late the word of the end of a cast may be: 150 ms, or the round trip of the line and a frame on each side where the line alone is longer (dash-ball with 200 ms).
        private double ToldWithin(long t) => Math.Max(150, RoundTrip(t) + TwoFramesMs);

        // A guest's own wizard dashes at once. On the host it fell into a pit in the first picture of the same dash, and until that was told it was 5 units further on its own screen, slid and raised dust
        // (moments-1 2026-12-30_20-57-11, 67.8 s: 95 ms, with a frame of 80 ms there and one of 68 here).
        private bool OwnDashUntilTheFallWasTold(Rec r)
        {
            const int FirstMs = 35;
            if (_guest.Slot == "0") return false;
            List<Rec> here = _guest.InOrder("wst", _guest.Slot), there = _host.InOrder("wst", _guest.Slot);
            int fall = here.FindIndex(s => s.F[0] == "Fall" && s.T >= r.T), dash = fall - 1;
            if (dash > 0 && here[dash].F[0] == "PlayerSlide") dash--;
            if (dash < 0 || !here[dash].F[0].EndsWith("Dash", StringComparison.Ordinal) || r.T < here[dash].T) return false;
            int fell = there.FindIndex(s => s.F[0] == "Fall" && here[fall].T - s.T >= 0 && here[fall].T - s.T <= ToldWithin(s.T));
            return fell > 0 && there[fell - 1].F[0] == here[dash].F[0] && there[fell].T - there[fell - 1].T <= FirstMs;
        }

        // The same with death, and the host's wizard never began the dash: its player had pressed 19 ms before the news, and saw the portal of a Chaos Dash
        // (moments-random-fight 2026-12-31_02-17-51, 134.8 s). An effect of that dash only, at the wizard, and only if both died in that moment.
        // Its portal and its burst are taken away with the word since REFUSEDPORTAL, and the recording says so (WentWithItsThing): one that is left there is a fault. This is for its particles.
        private bool OwnDashUntilTheDeathWasTold(Rec r)
        {
            if (r.F[0] is "ChaosPortal" or "ChaosBurst") return false;
            const int ToldMs = 150, SameMs = 35;
            const double AtIt = 3;
            if (_guest.Slot == "0") return false;
            List<Rec> here = _guest.InOrder("wst", _guest.Slot), there = _host.InOrder("wst", _guest.Slot);
            int dead = here.FindIndex(s => s.F[0] == "Dead" && s.T >= r.T);
            if (dead < 1 || !here[dead - 1].F[0].EndsWith("Dash", StringComparison.Ordinal) || r.T < here[dead - 1].T || here[dead].T - here[dead - 1].T > ToldMs) return false;
            int died = there.FindIndex(s => s.F[0] == "Dead" && here[dead].T - s.T is >= -SameMs and <= ToldMs);
            return died >= 0 && !there.Exists(s => s.F[0] == here[dead - 1].F[0] && s.T <= there[died].T && s.T >= here[dead - 1].T - SameStepMs)
                && PlaceAt(_guest.InOrder("wiz", _guest.Slot), r.T) is var (x, y) && Away(x - r.Num(1), y - r.Num(2)) <= AtIt;
        }

        // The host's wizard died in the first picture of its leap, and that very frame lasted 200 ms. Nobody can hear of the death before it is over: both guests saw the wizard leap on for that long, its own
        // player too, and then lie where the host's lay (moments-1 2026-12-31_00-00-15, 56.4 s: 1.8 and 2.6 units). The word may be late by that frame and the way of the news, and no further than one leaps in it.
        private bool LeaptOnUntilTheDeathWasTold(Rec g, double beyond)
        {
            const double SamePlace = 0.5;
            List<Rec> here = _guest.InOrder("wst", g.Key), there = _host.InOrder("wst", g.Key);
            int dead = here.FindIndex(s => s.F[0] == "Dead" && s.T >= g.T);
            if (dead < 1 || here[dead - 1].T > g.T || here[dead - 1].F[0] is "Idle" or "Run") return false;
            int its = there.FindLastIndex(s => s.F[0] == "Dead" && s.T <= here[dead].T);
            if (its < 1 || there[its - 1].F[0] != here[dead - 1].F[0] || !_host.AtMostAFrame(there[its - 1].T, there[its].T) || Math.Abs(there[its - 1].T - here[dead - 1].T) > LongestTripMs) return false;
            double frame = _host.HeldUp(there[its].T, here[dead].T);
            if (frame < LongMs || here[dead].T - there[its].T > frame + RoundTrip(g.T) + TwoFramesMs || beyond > DashUnitsPerMs * frame) return false;
            Rec lies = _guest.InOrder("wiz", g.Key).Find(w => w.T >= here[dead].T), hosts = _host.InOrder("wiz", g.Key).Find(w => w.T >= there[its].T);
            return lies != null && hosts != null && Off(lies, 0, hosts, 0) <= SamePlace;
        }

        // The test let the host's wizard fall 0.13 s into its Bubble Dash, two steps after its last picture, and that game stood still in the same frame. A friend's copy dashed on for that long and was then
        // put where the host's fell (moments-random-versus 2026-12-31_01-57-21, 90.6 s: a frame of 98 ms, 2.7 units, back after 0.03 s). Out of the same dash on both screens, no further than a dash gets in
        // that frame, told by the frame after it, and in the end at one place.
        private bool CopyDashedOnUntilTheFallWasTold(Rec g, double beyond)
        {
            const double SamePlace = 0.5;
            List<Rec> here = _guest.InOrder("wst", g.Key), there = _host.InOrder("wst", g.Key);
            int fall = here.FindIndex(s => s.F[0] == "Fall" && s.T >= g.T);
            if (fall < 1 || here[fall - 1].T > g.T || !here[fall - 1].F[0].EndsWith("Dash", StringComparison.Ordinal)) return false;
            int fell = there.FindLastIndex(s => s.F[0] == "Fall" && s.T <= here[fall].T);
            if (fell < 1 || there[fell - 1].F[0] != here[fall - 1].F[0] || Math.Abs(there[fell - 1].T - here[fall - 1].T) > LongestTripMs) return false;
            double frame = _host.LongestFrame(there[fell].T, here[fall].T);
            if (frame <= _rules["feel"].FrameMs || here[fall].T - there[fell].T > RoundTrip(g.T) + TwoFramesMs || beyond > DashUnitsPerMs * frame) return false;
            Rec lies = _guest.InOrder("wiz", g.Key).Find(w => w.T >= here[fall].T), hosts = _host.InOrder("wiz", g.Key).Find(w => w.T >= there[fell].T);
            return lies != null && hosts != null && Off(lies, 0, hosts, 0) <= SamePlace;
        }

        private bool StrikesWhereTheOwnDashEnded(Rec h, Rec g)
        {
            if (g.F[0] != "w" + _guest.Slot || OwnDashInALongFrame(g.T) is not { } dash || g.F[1] != dash.Begun.F[0]) return false;
            var first = _guest.InOrder("atk").Find(a => a.F[0] == g.F[0] && a.F[1] == g.F[1] && Math.Abs(a.T - dash.Begun.T) <= SameFrameMs + 5);
            return first != null && OnTheWay((first.Num(2), first.Num(3)), (g.Num(2), g.Num(3)), (h.Num(2), h.Num(3)));
        }

        private bool StandsWhereTheOwnDashEnded(Rec g)
        {
            if (g.Key != _guest.Slot.ToString() || OwnDashInALongFrame(g.T) is not { } dash) return false;
            var from = _guest.InOrder("wiz", g.Key).LastOrDefault(r => r.T <= dash.Begun.T + 5);
            var its = _host.InOrder("wst", g.Key);
            int there = its.FindIndex(r => r.F[0] == dash.Begun.F[0] && Math.Abs(r.T - dash.Begun.T) <= LongestTripMs);
            var to = there < 0 || there + 1 >= its.Count ? null : _host.InOrder("wiz", g.Key).Find(r => r.T >= its[there + 1].T);
            return from != null && to != null && OnTheWay((from.Num(0), from.Num(1)), (g.Num(0), g.Num(1)), (to.Num(0), to.Num(1)));
        }

        private static bool OnTheWay((double X, double Y) from, (double X, double Y) at, (double X, double Y) to)
        {
            const double Aside = 0.3;
            static double Far((double X, double Y) a, (double X, double Y) b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
            return Far(from, at) + Far(at, to) <= Far(from, to) + Aside;
        }

        // The health that an enemy had when the host's game stood still in one long frame, and no longer when that was over. The host tells the health of enemies twenty
        // times a second, so the news of this one was not out yet (spells-air 2026-12-29_12-08-30, 180.3 s: 178 for 1040 ms, 997 of them in one frame). Only what
        // was replaced as soon as the game went on, and only if the guest then showed that.
        private bool SetRightBeforeTheHostStoodStill(List<Rec> host, int h, List<Rec> guest, int field)
        {
            const int NewsMs = 50 + 17, AfterMs = 20;
            if (h + 1 >= host.Count) return false;
            var (value, next) = (host[h], host[h + 1]);
            return _host.Feel("hitchMs").Exists(f => f.Num(1) > _rules["feel"].FrameMs && next.T >= f.T - AfterMs && next.T <= f.T + AfterMs
                    && value.T >= f.T - f.Num(1) - NewsMs && value.T <= f.T - f.Num(1) + AfterMs)
                && guest.Exists(g => g.T >= next.T - AfterMs && g.T <= next.T + LongestTripMs && g.Num(field) == next.Num(field));
        }

        // A guest's own water dragon met an icicle of the room in the last tenth of its flight and cried out. The host's flew past it, half a unit further on, was over, and broke that icicle
        // by the guest's word 180 ms later, with the same splash in the same place: only the cry is the dragon's own (moments-1 2026-12-30_19-02-02, 64.5 s).
        private bool AtAPropThatTheHostsBrokeByTheWord(Rec cry)
        {
            const int WordMs = 400;
            const double Near = 1.5;
            const string Splash = "WaterHitEffect", Breaks = "IcicleBreakEffect";
            if (_guest.Slot == "0") return false;
            bool In(Rec r, string name) => r.F[0] == name;
            var splash = _guest.OfItsFrame(_guest.InOrder("cos"), cry.T).FirstOrDefault(r => In(r, Splash) && Math.Abs(r.Num(1) - cry.Num(1)) <= Near && Math.Abs(r.Num(2) - cry.Num(2)) <= Near);
            if (splash == null || !_guest.OfItsFrame(_guest.InOrder("cos"), cry.T).Any(r => In(r, Breaks))) return false;
            var there = Between(_host.InOrder("cos"), cry.T, cry.T + WordMs).FirstOrDefault(r => In(r, Splash) && r.F[1] == splash.F[1] && r.F[2] == splash.F[2]);
            return there != null && _host.OfItsFrame(_host.InOrder("cos"), there.T).Any(r => In(r, Breaks))
                && _guest.Of("atk").Any(a => a.F[0] == "w" + _guest.Slot && a.F[1] == "UseAquaDragon" && a.T <= cry.T);
        }

        // The test puts an enemy elsewhere at once, and a copy glides there in a few frames, as it does wherever it is behind (PutElsewhereInThatSecond). On its way it met
        // the guest's water dragon, which cried out (spells-water 2026-12-29_12-16-41, 145.8 s). Only the dragon's cry, only in that glide and only on that way.
        private bool OfADragonThatItGlidedThrough(string name, Rec sound)
        {
            const int GlidesMs = 300;
            const double Reach = 1.5; // of a dragon, beside the straight way
            if (name != "AquaWhoosh") return false;
            if (By(sound, AtAPropThatTheHostsBrokeByTheWord(sound))) return true;
            return _host.InOrder("apart", "put").Where(put => sound.T >= put.T && sound.T <= put.T + GlidesMs).Any(put =>
            {
                var path = _host.InOrder("ene", put.Num(0).ToString("0"));
                var (before, after) = (path.LastOrDefault(r => r.T < put.T), path.Find(r => r.T > put.T));
                if (before == null || after == null) return false;
                double x = after.Num(0) - before.Num(0), y = after.Num(1) - before.Num(1), way = x * x + y * y;
                if (way < 1) return false; // it was put where it stood
                double part = Math.Clamp(((sound.Num(1) - before.Num(0)) * x + (sound.Num(2) - before.Num(1)) * y) / way, 0, 1);
                return Math.Sqrt(Math.Pow(sound.Num(1) - before.Num(0) - part * x, 2) + Math.Pow(sound.Num(2) - before.Num(1) - part * y, 2)) <= Reach;
            });
        }
    }
}
