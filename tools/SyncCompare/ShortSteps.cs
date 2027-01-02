using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // A stand or a run of a moment that one screen left out (kind 2 of the red rows, O430): each was looked at in the recordings of ten runs, four of them with the bodies too. Nothing
    // jumped there, and what followed came within 91 ms. Each rule is for one cause, and what has not that cause stays red.
    internal sealed partial class Comparer
    {
        private const int CaughtUpMs = 100; // what comes no later than this is in time again

        // The game was behind by its long frames: it left the state before the step that much later than the other screen, and by then the step was over, or all but a glimpse of it.
        // Whatever followed came in time again (playthrough 2026-12-29_20-57-30, 65.1 and 364.6 s; -air 21-23-36, 64.3, 222.2, 310.0 and 1013.1 s; -fire 21-30-33, 564.5 s; -lightning
        // 20-55-26, 595.3 s). Not if its frames since it last was in time do not explain all of the delay, and not if it never was in the state before the step.
        // Nor if a friend's copy ran where the host's never did: it can only know that from the host.
        private bool BehindByItsLongFrames(string kind, List<Rec> shown, Rec step, List<Rec> copy, Recording copyGame)
        {
            const int LongestMs = 300, SinceMs = 2000, SendingOfEnemiesMs = 50; // seen: up to 291 ms, after two seconds of long frames
            int i = IndexIn(shown, step), at = LastAt(copy, step.T);
            if (!(IsStep(step) || kind == "est" && step.F[0] == "Chase") || i < 1 || i + 1 >= shown.Count || at < 0 || at + 1 >= copy.Count) return false;
            if (copyGame == _host && step.F[0] != "Idle" && step.Key != _guest.Slot) return false;
            Rec before = shown[i - 1], next = shown[i + 1], left = copy[at + 1], follows = left;
            if (copy[at].F[0] != before.F[0] || Math.Abs(copy[at].T - before.T) > _rules[kind].WithinMs) return false;
            if (left.F[0] == step.F[0])
            {
                if (kind == "wst") return false; // both have it, and the one that is a glimpse has its own rules
                if (at + 2 >= copy.Count || copy[at + 2].T - left.T >= _rules[kind].GlimpseMs) return false;
                follows = copy[at + 2];
            }
            long late = left.T - step.T;
            if (late <= TwoOfThemMs || late > LongestMs || follows.F[0] != next.F[0] || Math.Abs(follows.T - next.T) > CaughtUpMs) return false;
            long since = left.T - SinceMs, usual = TwoOfThemMs + (kind == "est" ? SendingOfEnemiesMs : 0);
            // It can have fallen further behind only by the slow frames since that state began there.
            if (late > Math.Max(0, copy[at].T - before.T) + copyGame.InSlowFrames(copy[at].T, left.T) + usual) return false;
            // Back from one state to the one before it, on both screens, without the steps that one of them lacks.
            for (int its = i - 1; at >= 0 && its >= 0 && copy[at].T > since; at--, its--)
            {
                while (at >= 0 && copy[at].F[0] != shown[its].F[0] && IsStep(copy[at])) at--;
                while (at >= 0 && its >= 0 && copy[at].F[0] != shown[its].F[0] && IsStep(shown[its])) its--;
                if (at < 0 || its < 0 || copy[at].F[0] != shown[its].F[0]) break;
                if (copy[at].T - shown[its].T <= TwoOfThemMs) since = Math.Max(since, copy[at].T);
            }
            double held = copyGame.InSlowFrames(since, left.T);
            return late <= held + usual && late <= 2 * held;
        }

        // Two dozen small blobs came out of others at once, stunned as they were made: a frame of 165 ms on the host, whose word went out when it was over, and one of 221 ms on the guest, which made
        // the last six of them 183 ms into it. Their stun was over 53 ms after the host's, so it was a glimpse (attack-meets-3 2026-12-31_18-47-59, 105.1 s: 0.38 s late, for 39 ms). Only the
        // state that an enemy is made with, only if those two frames explain the delay, and only if the next state came in time.
        private bool MadeWithItInALongFrame(List<Rec> shown, Rec step, List<Rec> copy)
        {
            const int SendingMs = 50;
            int i = IndexIn(shown, step), at = copy.FindIndex(c => c.F[0] == step.F[0] && c.T >= step.T && c.T - step.T <= _rules["est"].WithinMs);
            if (i < 0 || i + 1 >= shown.Count || at < 0 || at + 1 >= copy.Count) return false;
            Rec late = copy[at];
            if (!_hostSpawns[step.Key].Any(m => _host.SameFrame(m.T, step.T)) || !_guestSpawns[step.Key].Any(m => _guest.SameFrame(m.T, late.T))) return false;
            if (copy[at + 1].F[0] != shown[i + 1].F[0] || Math.Abs(copy[at + 1].T - shown[i + 1].T) > CaughtUpMs) return false;
            // A long frame that began before the next sending kept the word back until it was over.
            long sent = _host.Hitches(step.T, step.T + SendingMs).Select(r => r.T).Append(step.T).Max();
            double held = _guest.InSlowFrames(sent, late.T);
            return late.T - sent <= held + SendingMs + TwoOfThemMs && late.T - sent <= 2 * held;
        }

        // A game stood still in the very frame in which something began there, and its word went out when that frame was over. The other screen began it later by no more than that frame and
        // the ordinary limit (at-rest-1 2026-12-30_21-53-36, 20.2 s: 626 ms, the frame 602). The frame has its own row. first: what one screen has and the other had not in time.
        // Only a cast of the wizard that this very game steers: when a stun, a pause or a friend's step is over there, no word of it goes out, and a difference in it is a fault.
        private void LeaveOutBegunInAStand(List<Rec> first, List<Rec> later, List<Rec> all, List<Rec> others, Recording game, double tol)
        {
            foreach (var step in first.ToList())
            {
                if (!IsCast(step) || step.Key != (game == _host ? "0" : game.Slot)) continue;
                if (others.Find(r => r.F[0] == step.F[0] && r.T > step.T) is not Rec its || !By(step, BegunInAStand(step, its, all, game, tol))) continue;
                first.Remove(step);
                later.Remove(its);
            }
        }

        // The same for an enemy, whose states only the host tells: its game stood still in the frame in which the enemy did something else, and the guest's did that as soon as the word was there,
        // 0.55 s later (attack-meets-1 2026-12-31_02-33-36, 20.5 s: a frame of 518 ms, the Idle 26 ms before it by its row, the guest's 8 ms after it). Any state, as each comes by that word. Not if the
        // guest was in another state before it, or showed it later than one sending after that frame.
        private bool ToldAfterAStand(Rec step, Rec its, List<Rec> allHost, List<Rec> allGuest)
        {
            const int SendingOfEnemiesMs = 50;
            int i = IndexIn(allHost, step), j = IndexIn(allGuest, its);
            if (i < 1 || j < 1 || allHost[i - 1].F[0] != allGuest[j - 1].F[0] || allGuest[j - 1].T >= step.T) return false;
            var frame = _host.LongestFrameAround(step.T);
            return frame.Ms > 0 && its.T >= frame.Ended - OneFrameMs && its.T <= frame.Ended + SendingOfEnemiesMs + OneFrameMs;
        }

        private static bool BegunInAStand(Rec step, Rec its, List<Rec> all, Recording game, double tol) =>
            game.LongFrameAround(step.T) is > 0 and var stood && its.T - step.T <= stood + tol && !all.Exists(r => r.F[0] == step.F[0] && r.T > step.T && r.T <= its.T);

        // A friend's copy is held as much longer as its blow came later. From then on until the next blow was there, the guest's game drew two pictures at most beside its long
        // frames (soak-versus-4p 2026-12-30_08-25-10, 332.9 s: free for 87 ms, the blow before 26 ms late; frames of 34 and 55 ms). Not if that blow came in time.
        private bool FreeBetweenLongFrames(FreeTime free, Rec first, Rec blow)
        {
            long late = first.T - free.Before.T, word = free.First.T + Math.Max(late, SendingMs);
            return late is >= OneFrameMs and <= TwoOfThemMs && Math.Abs(blow.T - free.Again.T) <= TwoOfThemMs
                && blow.T - word <= _guest.InSlowFrames(word, blow.T) + TwoOfThemMs && _guest.Hitches(word, blow.T).Any();
        }

        // Free for one picture between two blows: both words leave with the same sending (the same run, 1490.1 s: 15 ms). Only if the guest shows both blows in time.
        // Pictures do not come evenly: one of the host's stood for 21 ms where they took 17, two guests drew it and the third had both words between two of its own
        // (versus-match 2027-01-01_02-28-46, 22.7 s). So the length of the pictures around then says what one is. A second one would have come after 34 ms.
        private bool FreeBetweenTwoSendingsOfAWizard(FreeTime free, Rec first, Rec blow) =>
            Math.Abs(first.T - free.Before.T) <= TwoOfThemMs && free.Again.T - free.First.T <= Math.Max(SendingMs, free.First.F[0] is "Idle" or "Run" ? _host.OnePictureAtMost(free.First.T, free.Again.T) : 0)
            && Math.Abs(blow.T - free.Again.T) <= CaughtUpMs;

        // Free for two pictures: the word of it waits for the host's next sending, the word of the blow leaves at once. So a guest has one sending less than the host to show it, and if the
        // rest is no longer than one picture of its own, both words can come between two of those (versus-match-chaos 2027-01-01_06-04-21, 104.9 s: 33 ms; two guests showed it for the one
        // picture that was left, the third took both blows in time and not that). Only standing and walking: a cast in it is told. Not if the next blow left the guest more time.
        private bool FreeForOnePictureAfterTheSending(FreeTime free, List<Rec> host, Rec first, Rec blow)
        {
            long late = first.T - free.Before.T, word = SentInThePictureAfter(free.First.T, free.Again.T);
            double picture = _guest.UsualPicture(free.First.T, blow.T), twoOfTheHosts = _host.UsualPicture(free.First.T, free.Again.T) * 2;
            return Math.Abs(late) <= TwoOfThemMs && free.Again.T - free.First.T <= twoOfTheHosts && free.Again.T - word <= picture && blow.T - late - word <= picture
                && host.Skip(IndexIn(host, free.First)).TakeWhile(r => r != free.Again).All(r => r.F[0] is "Idle" or "Run");
        }

        // A word leaves as a picture is made, not in between: if the host's next one came 18 ms after that and not 17, so did the word (versus-match-air 2027-01-02_13-26-46, 314.7 s: two guests never
        // had that wizard free, and only one was let off, by that 1 ms). Only a picture of its own that the host recorded: one that lay too close to the blow for that counts as the blow's.
        private long SentInThePictureAfter(long from, long blow) => _host.FirstWritten(from + SendingMs, blow) is long next && _host.DrewBetween(next, blow) ? next : from + SendingMs;

        // A guest's own wizard was free, and its player cast at once. The host heard of the button a trip later: there it had begun to run by then
        // (versus-match-air 2026-12-29_20-36-03, 234.9 s: 58 ms). Only a run between the same stand, begun together, and the same cast.
        private bool RanUntilThePressCame(List<Rec> host, Rec run, List<Rec> own)
        {
            int i = IndexIn(host, run), k = LastAt(own, run.T);
            if (run.Key != _guest.Slot || run.F[0] != "Run" || i < 1 || i + 1 >= host.Count || k < 0) return false;
            if (own[k].F[0] != "Idle") k--;
            if (k < 0 || k + 1 >= own.Count || own[k].F[0] != "Idle" || host[i - 1].F[0] != "Idle" || Math.Abs(own[k].T - host[i - 1].T) > OneFrameMs) return false;
            Rec cast = host[i + 1], its = own[k + 1];
            if (IsStep(cast) || IsBlow(cast) || its.F[0] != cast.F[0] || cast.T < its.T || cast.T - its.T > RoundTrip(cast.T) + TwoOfThemMs + OneFrameMs) return false;
            _lateFromThePress[its] = cast.T - its.T;
            return true;
        }

        private readonly Dictionary<Rec, long> _lateFromThePress = new();

        // The own wizard made a series of four strokes, and the host's game stood still for most of the first two: its strokes came 340, 410, 450 and 490 ms after the guest's. By their time
        // the third here was held against the first there, and one was left over (versus-match-chaos 2026-12-30_00-37-58, 113.1 s). They belong together in their order. Only if both series
        // came out of the same step, have as many strokes, at least three, and ended at one blow, and if the first was no later than usual but for the host's long frames.
        private List<(Rec There, Rec Here)> SeriesInOrder(List<Rec> there, List<Rec> here)
        {
            const int Least = 3;
            var found = new List<(Rec, Rec)>();
            if (here.FirstOrDefault()?.Key != _guest.Slot) return found;
            static int Count(List<Rec> all, int from)
            {
                int n = 1;
                while (from + n < all.Count && all[from + n].F[0] == all[from].F[0]) n++;
                return n;
            }
            static Rec? BlowAfter(List<Rec> all, int from) => all.Skip(from).Take(2).FirstOrDefault(IsBlow);
            for (int i = 1, n; i < here.Count; i += n)
            {
                n = Count(here, i);
                if (n < Least || IsBlow(here[i]) || here[i].F[0] is "Idle" or "Run" || BlowAfter(here, i + n) is not { } blow) continue;
                for (int j = 1, m; j < there.Count; j += m)
                {
                    m = Count(there, j);
                    long late = there[j].T - here[i].T;
                    if (m != n || there[j].F[0] != here[i].F[0] || there[j - 1].F[0] != here[i - 1].F[0] || late <= 0 || late > _rules["wst"].WithinMs
                        || late - _host.InSlowFrames(here[i].T, there[j].T) > SameStepMs || BlowAfter(there, j + m) is not { } same || Math.Abs(same.T - blow.T) > SameStepMs) continue;
                    for (int k = 0; k < n; k++) found.Add((there[j + k], here[i + k]));
                    break;
                }
            }
            return found;
        }

        // The last stroke of such a series: the blow met the host's wizard before that could strike, 20 ms into it, and the guest's had struck long before (the same run, 113.3 s).
        private bool LastOfASeriesThatTheBlowMet(Rec attack)
        {
            if (attack.F[0] != "w" + _guest.Slot) return false;
            List<Rec> there = _host.InOrder("wst", _guest.Slot), here = _guest.InOrder("wst", _guest.Slot);
            if (here.FindLast(s => s.T <= attack.T) is not { } stroke) return false;
            var its = SeriesInOrder(there, here).Find(p => p.Here == stroke).There;
            return its != null && IndexIn(there, its) + 1 is var next && next < there.Count && IsBlow(there[next]) && there[next].T - its.T < attack.T - stroke.T;
        }

        // Every stroke of that series is as late on the host as the first one, and so the blow that ends it there comes before one that the player's own screen had begun (the same
        // run, 235.1 s: the first 59 ms late, the second 60, and the blow 58 ms after the third). i: the stroke that the host lacks. 0: not of such a series.
        private long LateFromItsPress(List<Rec> own, int i)
        {
            string stroke = own[i].F[0];
            while (i > 0 && own[i - 1].F[0] == stroke) i--;
            return _lateFromThePress.TryGetValue(own[i], out long late) ? late : 0;
        }

        // The host's wizard stood as the picture of one long frame was drawn, and the blow met it in the next one. The player's own had begun to run: for that the host had no frame
        // (versus-match-chaos 2026-12-30_00-37-58, 95.3 s: free for 80 ms there, all in a frame of 81 ms, and for 135 ms here).
        private bool NoFrameForAStep(Rec step, Rec stood, Rec blow) => step.F[0] == "Run" && stood.F[0] == "Idle" && _host.AtMostAFrame(stood.T, blow.T);

        // A wizard stood, ran and stood again, a picture each, and then cast: in all it is one glimpse (soak-versus-4p 2026-12-30_08-25-10, 115.2 s: 51 ms on the host, where the
        // player's button came later than the end of the stun). The host sends that 60 times a second, and what is lost is not sent again. One that goes on for longer counts each.
        private List<Rec> OneGlimpseOfSteps(List<Rec> glimpses, List<Rec> all, List<Rec> others)
        {
            var kept = new List<Rec>(glimpses);
            for (int from = 0; from < all.Count; from++)
            {
                int to = from;
                while (to + 1 < all.Count && IsStep(all[to]) && all[to + 1].T - all[to].T < _rules["wst"].GlimpseMs) to++;
                if (to - from < 2) continue;
                Rec after = all[to];
                if (after.T - all[from].T <= _rules["wst"].GlimpseMs + OneFrameMs && !IsStep(after) && !IsBlow(after)
                    && others.Exists(s => s.F[0] == after.F[0] && Math.Abs(s.T - after.T) <= TwoOfThemMs))
                    foreach (var step in all.GetRange(from + 1, to - from - 1)) kept.RemoveAll(r => r == step && By(r, true, "OneGlimpseOfSteps"));
                from = to;
            }
            return kept;
        }

        // While a Fire Beam shoots, the game begins the last part of its picture again and again, every 75 to 100 ms, and when the beam is over the round that runs then is played to its end. So by which
        // side of that moment a round ends the cast is a whole round longer or not. Both casts began together, and the copy's last round 74 ms after the host's: the copy was still in it as the next press
        // came, the host's wizard had stood for 64 ms (clear-view-versus-4p 2027-01-02_02-21-00, 72.1 s; its player's own stood for 9). How much later that round began, if both pictures say so:
        // the same part of the same one, begun again on both, played for as long, and ended with the cast.
        private long LaterInTheLastRoundOfItsPicture(Rec stood, Rec next)
        {
            const int SameLengthMs = 20;
            static (long Began, double Round, Rec Last)? LastRound(Recording game, string wizard, long ended)
            {
                var pictures = game.InOrder("pic", wizard);
                int i = pictures.FindIndex(p => p.T >= ended);
                if (i < 1 || !game.SameFrame(ended, pictures[i].T)) return null;
                Rec last = pictures[i], round = pictures[i - 1];
                long began = last.T - (long)last.Num(4);
                return last.Num(1) > 0 && round.F[0] == last.F[0] && round.F[1] == last.F[1] && round.Num(4) < last.Num(4) && game.SameFrame(round.T, began) ? (began, round.Num(4), last) : null;
            }
            if (LastRound(_host, "w" + stood.Key, stood.T) is not { } there || LastRound(_guest, "w" + next.Key, next.T) is not { } here) return 0;
            if (there.Last.F[0] != here.Last.F[0] || there.Last.F[1] != here.Last.F[1] || Math.Abs(there.Last.Num(4) - here.Last.Num(4)) > SameLengthMs) return 0;
            long later = here.Began - there.Began;
            return later > 0 && later <= Math.Max(there.Round, here.Round) + SameLengthMs ? later : 0;
        }

        // The game asks twice how far the wizard is, once from the enemy and once from the place beside the wizard. Where the two disagree, a chase stops for one picture and goes on
        // (versus-match-chaos 2026-12-30_00-37-58, 143.6 s: four times in half a second). The picture of the enemy is the same, a run. The mod has no part in it on the host, and no guest is
        // told: it hears 20 times a second. Only if the chase goes on for longer than a glimpse each time (else TornBetween judges it), and the guest's is in one of the two as well.
        private bool ChaseStoppedForOnePicture(List<Rec> host, Rec stop, List<Rec> guest)
        {
            int i = IndexIn(host, stop), its = LastAt(guest, stop.T);
            static bool Chases(Rec r) => r.F[0] is "Chase" or "Surround";
            if (!StopsForOnePicture(host, i) || i + 2 >= host.Count || host[i + 2].T - host[i + 1].T < _rules["est"].GlimpseMs) return false;
            return its >= 0 && (Chases(guest[its]) || its + 1 < guest.Count && Chases(guest[its + 1]) && guest[its + 1].T - stop.T <= CaughtUpMs);
        }

        private bool StopsForOnePicture(List<Rec> host, int i) => i > 0 && i + 1 < host.Count && host[i].F[0] == "Surround"
            && host[i - 1].F[0] == "Chase" && host[i + 1].F[0] == "Chase" && _host.AtMostAFrame(host[i].T, host[i + 1].T);
    }
}
