using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // To which side the pictures look (kind "pic"): up, down, left or right, the same one on both screens. Until package SIDES the side was cut off
    // the name of a picture and nothing told of a knight that swung downwards on a guest and to the right on the host.
    // The game has no pictures to the left: it mirrors those to the right. How long one was mirrored a new recording says itself; for
    // an older one the samples of "wiz" and "ene" tell, ten a second.
    // A picture is on the side on which it was longer. For how long it was mirrored otherwise than the host's is judged beside that (Mirrored).
    // Where the limits come from: PROGRESS, packages SIDES and STRICT.
    internal sealed partial class Comparer
    {
        private const int LeftField = 5;     // of "pic": the part of its time that it was mirrored
        private const int UsualFrameMs = 17;
        private const double Mostly = 0.5;
        private const int OwnWaitsMs = 100;  // so much longer than a friend's stands the own wizard before the mod turns it: its input is ahead of the news (CopyFacing)
        private const int OwnLaterMs = 50;   // a frame or two and the error of the clocks
        private const string Aside = "aside"; // to the left or to the right, nobody has written down which

        private static readonly string[] Turning = { "Idle", "Run", "Walk" }; // the game puts these up anew with each turn. The side of all others stays

        private static bool TurnsAsItGoes(string clip) => Array.Exists(Turning, t => clip.StartsWith(t, StringComparison.Ordinal));

        private static string SideOf(Recording game, Shown p)
        {
            string side = p.R.F[0][p.Clip.Length..].ToLowerInvariant();
            if (side != "right") return side;
            if (p.R.F.Length > LeftField) return p.R.Num(LeftField) > Mostly ? "left" : "right";
            if (p.R.Key[0] == 'h') return Aside;
            var ways = game.InOrder(p.R.Key[0] == 'w' ? "wiz" : "ene", p.R.Key[1..])
                .FindAll(r => r.T > p.Began && r.T < p.R.T && r.F.Length > ClipField && r.F[ClipField] == p.R.F[0] && r.F[3] != "Dead" && Way(r) is "left" or "right");
            if (ways.Count == 0) return Aside;
            int left = ways.Count(r => Way(r) == "left");
            return left == 0 ? "right" : left == ways.Count ? "left" : Aside; // it turned meanwhile
        }

        private static bool SameSide(string a, string b) => a == b || a == Aside && b is "left" or "right" || b == Aside && a is "left" or "right";

        /// <param name="host">All pictures of this body and clip there, one with any side.</param>
        private void Sides(Rule rule, string key, bool own, string clip, List<Shown> host, List<Shown> guest, List<(Shown Host, Shown Guest)> pairs,
                           Func<Shown, bool> judged, ClipTimes sum)
        {
            Func<Shown, bool> whole = g => judged(g) && !NearChange(g.R.T); // one that is cut off by a new level has no record on the other screen
            if (host.Count == 0 || !host.Concat(guest).Any(p => p.R.F[0] != clip)) return; // a picture without sides
            var sides = new Dictionary<Shown, string>();
            foreach (var p in host) sides[p] = SideOf(_host, p);
            foreach (var p in guest) sides[p] = SideOf(_guest, p);
            string who = key[0] == 'h' ? $"helper {key[1..]}" : Entity(key, guest.Count > 0 ? guest[0].Began : host[0].Began);

            // Ms that this picture was surely to a side to which the host's was not for so long: a picture that was there for longer or shorter than
            // the host's alone is none. 0 if it is not known, or up or down.
            double Mirrored(Shown g, IEnumerable<Shown> there)
            {
                bool Known(Shown p) => sides[p] is "left" or "right" && p.R.F.Length > LeftField;
                var its = there.ToList();
                if (!Known(g) || its.Count == 0 || !its.TrueForAll(Known)) return 0;
                // Each of them to one side all along: that is what sides[] says, and it has been judged.
                if (its.Append(g).All(p => p.R.Num(LeftField) is 0 or 1)) return 0;
                double ms = g.R.T - g.Began, left = g.R.Num(LeftField) * ms;
                double hostMs = its.Sum(h => (double)(h.R.T - h.Began)), hostLeft = its.Sum(h => h.R.Num(LeftField) * (h.R.T - h.Began));
                return Math.Max(left - hostLeft, ms - left - (hostMs - hostLeft)) - Math.Max(0, ms - hostMs);
            }

            // of: what the host's picture beside it is. False: the side of the whole is another one, and that has been judged.
            void Part(Shown g, List<Shown> there)
            {
                if (g.R.T > Time.End) return; // how much of it was mirrored is only known for the whole of it
                double ms = Mirrored(g, there);
                if (ms <= 0) return;
                // The last of it went by while nobody saw the wizard: it stood, looked round and cast Chaos Drop, and the picture went on until it came down (moments-random-fight 2026-12-30_20-48-26, 188.3 s).
                if (ms > StillMs && By(g.R, key[0] == 'w' && HiddenInADrop(key[1..], g.R.T - (long)ms, g.R.T))) return;
                if (ms > StillMs) sum.PartMs.Add(ms);
                if (rule.OtherSideMs > 0 && ms > rule.OtherSideMs + (own ? OwnWaitsMs + RoundTrip(g.Began) : 0) + Math.Max(LongFrame(g), there.Max(HostsLongFrame)) && !(own && By(g.R, KeptItsSideAfterAStun(key, g, there)))
                    && !(there.Count == 1 && By(g.R, MirroredInTheFrameBeforeTheSlowMotion(key, there[0], g)))
                    && !By(g.R, TurnedEachTime(key, clip, g.Began, g.R.T)))
                    Report("pic", g.Began, FormattableString.Invariant($"{who}: the guest shows {clip} to another side for {ms:0} ms of its {g.R.T - g.Began}: mirrored for {100 * g.R.Num(LeftField):0} % of it, on the host for {string.Join(", ", there.Select(h => FormattableString.Invariant($"{100 * h.R.Num(LeftField):0} % of {h.R.T - h.Began} ms")))}"));
            }

            bool TurnedOnBoth(Shown h, Shown g) => sides[h] is "left" or "right" && sides[g] is "left" or "right" && h.R.F.Length > LeftField && g.R.F.Length > LeftField
                && h.R.Num(LeftField) is > 0 and < 1 && g.R.Num(LeftField) is > 0 and < 1 && Mirrored(g, new[] { h }) <= rule.OtherSideMs;

            if (TurnsAsItGoes(clip))
            {
                foreach (var g in guest.FindAll(g => whole(g)))
                {
                    long within = rule.TurnMs + (own ? (long)RoundTrip(g.Began) : 0) + Lost(_host, g.Began) + Lost(_guest, g.Began);
                    var near = host.FindAll(h => h.R.T >= g.Began - within && h.Began <= g.R.T + within);
                    if (near.Count == 0) continue; // another picture: Pictures
                    sum.Sided++;
                    // While the host showed it to another side only, a little before and after too. What it did not show at all is judged elsewhere.
                    long wrong = 0, from = 0;
                    foreach (var other in near.FindAll(h => !SameSide(sides[h], sides[g])))
                    {
                        long at = Math.Max(g.Began, other.Began), until = Math.Min(Math.Min(g.R.T, Time.End), other.R.T + within); // what it did after the line was cut is nobody's word
                        foreach (var h in near.FindAll(h => SameSide(sides[h], sides[g])).OrderBy(h => h.Began))
                        {
                            Alone(at, Math.Min(until, h.Began - within));
                            at = Math.Max(at, h.R.T + within);
                        }
                        Alone(at, until);
                    }
                    if (wrong <= 0)
                    {
                        Part(g, near);
                        continue;
                    }
                    // Both turned in the middle of it, as below (TurnedOnBoth): a wizard fell from the sky into a knight, which ran to the right and then to the left on every screen, mirrored
                    // for 41 % of 183 ms on the host and 73 % of 199 on the guest (moments-random 2026-12-29_16-50-47, 84.9 s).
                    var beside = near.MinBy(h => Math.Abs(h.Began - g.Began))!;
                    if (By(g.R, TurnedOnBoth(beside, g)))
                    {
                        Part(g, new List<Shown> { beside });
                        continue;
                    }
                    if (By(g.R, SteppedAsideInOneLongFrame(g, wrong))) continue;
                    if (By(g.R, WhollyInOneFrameOfTheHost(g))) continue;
                    if (By(g.R, wrong > rule.OtherSideMs && TurnWaitedForTheHostsFrame(key, g, guest, from, wrong, rule.OtherSideMs), nameof(TurnWaitedForTheHostsFrame))) continue;
                    if (By(g.R, key[0] == 'w' && HiddenInADrop(key[1..], FromTheDropOn(key[1..], from, from + wrong), from + wrong))) continue;
                    if (By(g.R, wrong > rule.OtherSideMs && TurnedEachTime(key, clip, from, from + wrong))) continue;
                    sum.TurnMs.Add(wrong);
                    if (rule.OtherSideMs > 0 && wrong > rule.OtherSideMs + (own ? OwnWaitsMs + (long)RoundTrip(g.Began) : 0) + LongFrame(g)) Tell(from, g, near.FindAll(h => !SameSide(sides[h], sides[g])).MinBy(h => Math.Abs(h.Began - g.Began))!, wrong);

                    void Alone(long at, long until)
                    {
                        long due = DueAfterABreak(at);
                        if (due > at) at = due + within;
                        foreach (long same in LookedAlike(at, until))
                        {
                            Longest(at, same);
                            at = same;
                        }
                        Longest(at, until);
                    }

                    void Longest(long at, long until)
                    {
                        if (until - at > wrong) (from, wrong) = (at, until - at);
                    }

                    // The game went on with one picture through a turn on this screen and began it again on the other, where the test had just put the knight elsewhere. By its larger
                    // part the long one was to the right, but not beside the short one: the samples say that both looked to the left then (moments-random 2026-12-29_03-12-18, 74.4 s;
                    // the other way round spells-water 2026-12-29_04-10-02, 136.4 s). Only if one of the two turned meanwhile: else its side holds for all of it.
                    IEnumerable<long> LookedAlike(long at, long until)
                    {
                        List<Rec> Samples(Recording game, long a, long b) => key[0] is not ('e' or 'w') ? new List<Rec>()
                            : Between(game.InOrder(key[0] == 'w' ? "wiz" : "ene", key[1..]), a, b).Where(r => r.F.Length > ClipField && Clip(r) == clip && Way(r) is "left" or "right").ToList();
                        bool TurnedIn(Recording game, Shown p) => Samples(game, p.Began, p.R.T).Select(Way).Distinct().Count() > 1;
                        if (sides[g] is not ("left" or "right") || !TurnedIn(_guest, g) && !near.Exists(h => TurnedIn(_host, h))) return Enumerable.Empty<long>();
                        var there = Samples(_host, at - SampleMs, until + SampleMs);
                        return Samples(_guest, at, until).FindAll(r => there.Count > 0 && Way(there.MinBy(o => Math.Abs(o.T - r.T))!) == Way(r)
                            && there.Exists(o => Math.Abs(o.T - r.T) <= SampleMs)).Select(r => r.T);
                    }
                }
                return;
            }

            var paired = new HashSet<Shown>(pairs.Select(p => p.Host));
            foreach (var (h, g) in pairs)
            {
                if (!whole(g) || g.R.T > Time.End) continue;
                sum.Sided++;
                long shown = g.R.T - g.Began;
                if (shown <= StillMs) continue;
                if (SameSide(sides[h], sides[g]))
                {
                    Part(g, new List<Shown> { h });
                    continue;
                }
                // On both screens it turned in the middle of the picture, on one just before the half and on the other just after: for how long is what counts
                // (playthrough-loop 2026-12-28_10-42-21, 1327.6 s: an earth boss's hook, mirrored for 48 and 62 % of 363 ms).
                if (By(g.R, TurnedOnBoth(h, g)))
                {
                    Part(g, new List<Shown> { h });
                    continue;
                }
                // The own wizard strikes first. A stroke that began later than the host's is the next one, which a blow kept the host's from making
                // (fault-wan-200-versus 2026-12-28_02-23-11, 39.8 s).
                if (own && clip != "Hurt" && By(g.R, g.Began > h.Began + OwnLaterMs && StruckBetween(h.Began, g.Began), "OwnLaterStroke")) continue;
                if (By(g.R, OneStrokeMoreBeforeTheBlow(g))) continue;
                if (By(g.R, BlowEndedTheLaterSeries(g), nameof(BlowEndedTheLaterSeries))) continue;
                if (By(g.R, LookedThereAllTheWhile(g))) continue;
                if (By(g.R, TheSameATripBefore(g), nameof(TheSameATripBefore))) continue;
                if (By(g.R, clip == "Hurt" && LookedThereInDrawingsOnEnd(key, g), nameof(LookedThereInDrawingsOnEnd))) continue;
                // Another one of the host's may be the one that is meant: one that began at the same time, or that has no partner.
                if (By(g.R, host.Exists(o => SameSide(sides[o], sides[g]) && Math.Abs(o.Began - g.Began) <= (paired.Contains(o) ? rule.TurnMs : rule.WithinMs)), "AnotherOneOfTheHosts")) continue;
                // The host's stroke waited for the end of a long frame, and its player had turned meanwhile: the guest's began in that time (versus-match-chaos
                // 2026-12-28_07-10-44, 176.6 s: a frame of 117 ms).
                if (clip != "Hurt" && By(g.R, g.Began < h.Began && _host.Feel("hitchMs").Exists(r => g.Began >= r.T - r.Num(1) && g.Began <= r.T && Math.Abs(h.Began - r.T) <= StillMs), "StrokeWaitedForAFrame")) continue;
                if (By(g.R, TurnedAsLongAfterAHeldState(g), nameof(TurnedAsLongAfterAHeldState))) continue;
                if (By(g.R, HeldUpInItsCombo(h, g))) continue;
                if (key[0] == 'w' && By(g.R, SwungLaterByACarriedDelay(key[1..], g, p => SameSide(SideOf(_host, p), sides[g])))) continue;
                if (By(g.R, shown <= rule.OtherSideMs && TurnedByTheBlowThatEndedIt(h.R, g.R, sides[h], sides[g]), nameof(TurnedByTheBlowThatEndedIt))) continue;
                if (By(g.R, own && shown <= rule.OtherSideMs && TurnedAStrokeSooner(h, g), "TurnedAStrokeSooner")) continue;
                if (By(g.R, own && shown <= rule.OtherSideMs && WentAlongADiagonal(h, g), "WentAlongADiagonal")) continue;
                if (By(g.R, shown <= rule.OtherSideMs && TurnedAwayAndBack(g), "TurnedAwayAndBack")) continue;
                if (By(g.R, SlidTillTheNextDash(g), nameof(SlidTillTheNextDash))) continue;
                if (By(g.R, shown <= rule.OtherSideMs && TurnedBackInTheNextRoll(h, g), nameof(TurnedBackInTheNextRoll))) continue;
                if (By(g.R, shown <= rule.OtherSideMs && TurnedThereInTheRollBefore(g), nameof(TurnedThereInTheRollBefore))) continue;
                if (By(g.R, CaughtInOneSending(g), nameof(CaughtInOneSending))) continue;
                if (RushedIntoItsStroke(key, h, g, host, out var stroke) && By(g.R, Mirrored(g, new[] { h, stroke! }) <= SameLongMs, nameof(RushedIntoItsStroke))) continue;
                if (By(g.R, OneDrawingOnBoth(key, h, g))) continue;
                if (By(g.R, TurnedAsItDied(h, g), nameof(TurnedAsItDied))) continue;
                if (By(g.R, BlowsInOneMoment(h, g) || BlowsInOneMoment(host.MinBy(o => Math.Abs(o.Began - g.Began))!, g), nameof(BlowsInOneMoment))) continue;
                if (By(g.R, StruckAgainInALongFrame(h, g))) continue;
                if (By(g.R, ShowsABlowThatTheSignatureHid(key, clip, g.Began, g.R.T))) continue;
                if (By(g.R, SteppedAsideInOneLongFrame(g, shown))) continue;
                if (By(g.R, TurnedAsALongFrameEnded(h, g), nameof(TurnedAsALongFrameEnded))) continue;
                if (By(g.R, MirroredLateForAFrame(h, g), nameof(MirroredLateForAFrame))) continue;
                if (By(g.R, UntilTheLastBlowOfItsFrameCame(key, h, g), nameof(UntilTheLastBlowOfItsFrameCame))) continue;
                if (By(g.R, CutByABlowInItsFirstFrame(h, g), nameof(CutByABlowInItsFirstFrame))) continue;
                if (By(g.R, AsAtTheSameBlow(g), nameof(AsAtTheSameBlow))) continue;
                if (By(g.R, AsOneThatCountedAsAGlimpse(g), nameof(AsOneThatCountedAsAGlimpse))) continue;
                if (By(g.R, HostsWasOfTheNextCast(h, g), nameof(HostsWasOfTheNextCast))) continue;
                sum.OtherSideMs.Add(shown);
                // It turned a little later than the host's, and then went on with the right one.
                bool turned = guest.Exists(o => SameSide(sides[o], sides[h]) && Math.Abs(o.Began - g.R.T) <= ClipJoinMs);
                if (rule.OtherSideMs > 0 && (!turned || shown > rule.OtherSideMs)) Tell(g.Began, g, h, shown);
            }

            // Its player pushed the stick to the side for one frame, which took the host 109 ms. The game turns a running wizard only in its next frame, and by then the host's stood again, looking
            // up as before. The copy here had run to that side meanwhile, and turned back when the host's had looked otherwise for as long as it waits (CopyFacing), and the word of that had
            // been late by the frame (playthrough-fire 2026-12-29_21-30-33, 209.8 s: 231 ms). Only for a friend's that stands, and for no longer than that frame more than is allowed.
            bool SteppedAsideInOneLongFrame(Shown g, long wrong)
            {
                if (own || key[0] != 'w' || clip != "Idle") return false;
                var steps = _host.InOrder("wst", key[1..]);
                int stands = steps.FindLastIndex(s => s.F[0] == "Idle" && Math.Abs(s.T - g.Began) <= StillMs * 2);
                if (stands < 1 || steps[stands - 1].F[0] != "Run") return false;
                double ran = steps[stands].T - steps[stands - 1].T, frame = _host.LongestFrame(steps[stands - 1].T, steps[stands].T + StillMs);
                return ran >= LongMs && frame >= ran - StillMs && wrong <= rule.OtherSideMs + frame;
            }

            // The recorder counts a whole frame for the side that is there at its end. A wizard under a hail of blows was struck, a frame of 105 ms followed, and in that came the news to
            // which side it looks next, before the blow that it goes with: 122 ms to the other side by the numbers, one drawing for the eye (ground-aims 2026-12-30_06-26-33, 201.2 s).
            // Only if it looked as the host's did just before.
            bool TurnedAsALongFrameEnded(Shown h, Shown g)
            {
                const int BeforeMs = 150; // a sample is written every 0.1 s or so
                if (key[0] != 'w' || g.R.T - g.Began - _guest.HeldUp(g.Began, g.R.T) > StillMs) return false;
                var before = Between(_guest.InOrder("wiz", key[1..]), g.Began - BeforeMs, g.Began).LastOrDefault();
                return before != null && before.F.Length > FacesField && SameSide(Way(before), sides[h]);
            }

            // The side of the whole is the one of the greater part. The last boss dashed to the left and was struck out of it: mirrored for all of 52 ms on the host, for 49 % of
            // 46 ms on one guest and 51 % on the other, so one frame was not, and only the first counted, with its whole length (playthrough-rush 2026-12-29_20-21-10,
            // 444.0 s). 2 of 529 dashes on guests that day began so, each for 16 ms.
            const int DrawnField = 3; // ms that it was drawn for, by which the recorder counts the part that it was mirrored: 33 of those 46
            bool MirroredLateForAFrame(Shown h, Shown g) => h.R.F.Length > LeftField && g.R.F.Length > LeftField && h.R.Num(LeftField) is 0 or 1
                && g.R.Num(LeftField) is > 0 and < 1 && g.R.F[0] == h.R.F[0]
                && Math.Abs(g.R.Num(LeftField) - h.R.Num(LeftField)) * g.R.Num(DrawnField) <= StillMs;

            // Blows have numbers. The one with which a picture of being struck began: the last of its frame.
            Rec? BlowOf(Recording game, Shown p) => key[0] != 'w' || clip != "Hurt" ? null
                : game.InOrder("blow", key[1..]).FindLast(b => b.T <= p.Began + StillMs / 4 && b.T >= p.Began - StillMs);

            // In a hail of blows, one every frame or two, the picture that began next to the guest's is that of another blow. What counts is where the host's wizard looked at the same one
            // (soak-versus-4p 2026-12-29_22-02-09, 683.1 s: seven blows in 80 ms, two of them in one frame here and in two there; to the left for 32 ms and for 25). Where the host's game
            // took that blow and the next in one long frame, it never drew it (the same run, 188.7 s: 127 ms apart in a frame of 157).
            bool AsAtTheSameBlow(Shown g)
            {
                if (BlowOf(_guest, g) is not { } here) return false;
                var blows = _host.InOrder("blow", key[1..]);
                int at = blows.FindIndex(b => b.F[0] == here.F[0]);
                if (at < 0) return false;
                if (host.Find(p => BlowOf(_host, p) == blows[at]) is { } its)
                {
                    if (its.R.F.Length <= LeftField || g.R.F.Length <= LeftField || its.R.F[0] != g.R.F[0]) return false;
                    double left = its.R.Num(LeftField), ms = (sides[g] == "left" ? left : sides[g] == "right" ? 1 - left : 0) * (its.R.T - its.Began);
                    return ms > 0 && ms >= g.R.T - g.Began - NotOnRecord(g, its) - StillMs;
                }
                return at + 1 < blows.Count && blows[at + 1].T - blows[at].T is long apart && apart >= LongMs && _host.LongestFrame(blows[at].T, blows[at + 1].T) >= apart
                    && !_host.InOrder("pic", key).Exists(p => p.T >= blows[at].T && p.T < blows[at + 1].T);
            }

            // The recorder counts the side of a drawing when the next one comes, so that of the last drawing of a picture is not on record (LookWatch). Twelve blows in 65 ms: after the second the wizard looked to the
            // right on both screens, and the host's turned to the left with the sixth. The guest heard the third to the ninth in one frame of 35 ms, and the one drawing that it had for them was the last, 14 ms long:
            // those counted as to the right too (at-rest-8-versus at 120 pictures a second 2027-01-01_09-36-12, 66.8 s: 49 ms). Ms of that drawing, if a later blow of the same picture of the host's came in the frame before it.
            long NotOnRecord(Shown g, Shown its)
            {
                long last = g.R.T - g.Began - (long)g.R.Num(DrawnField), drawn = g.R.T - last;
                if (last <= 0 || !_guest.AtMostAFrame(drawn, g.R.T)) return 0; // the game's time ran slower than the clock: no drawing was that long
                var later = Between(_host.InOrder("blow", key[1..]), its.Began + 1, its.R.T);
                return _guest.OfItsFrame(_guest.InOrder("blow", key[1..]), drawn).Any(b => b.T > g.Began && b.T <= drawn && later.Any(o => o.F[0] == b.F[0])) ? last : 0;
            }

            // Two blows 17 ms apart, and the second killed: struck to the left and then down on the host, and the guest drew only the first, as the second and the death came in one frame. The host's
            // first had 17 ms of the game's time, so it was taken for a glimpse and left out, and the guest's was held against the second (versus-match-chaos 2027-01-01_06-52-30, 130.7 s: 51 ms).
            // Only if the one that was left out began and ended with the guest's, to the same known side.
            bool AsOneThatCountedAsAGlimpse(Shown g) => key[0] == 'w' && clip == "Hurt" && sides[g] != Aside
                && _host.InOrder("pic", key).Select(r => new Shown(r)).Any(o => o.Clip == clip && Math.Abs(o.Began - g.Began) <= StillMs && Math.Abs(o.R.T - g.R.T) <= StillMs
                    && !host.Exists(p => p.R == o.R) && SideOf(_host, o) == sides[g]);

            // The guest's game stood still, and its copy cast later by that much: at that time the host's wizard was at its next arcana already, with a stroke of the same name
            // (soak-versus-4p 2026-12-29_22-02-09, 849.7 s: 436 ms, a Thunder Fan beside the Lightning Fist after it). Only if the host's of the same cast was to the same side.
            bool HostsWasOfTheNextCast(Shown h, Shown g)
            {
                if (key[0] != 'w' || StateAt(_guest, g) is not string cast || StateAt(_host, h) is not string next || next == cast) return false;
                double late = _guest.LongestFrame(g.Began - StillMs, g.Began + StillMs) - UsualFrameMs;
                return late >= LongMs && host.Exists(o => o.Began < h.Began && o.R.F[0] == g.R.F[0] && SameSide(sides[o], sides[g]) && StateAt(_host, o) == cast && g.Began - o.Began <= late + rule.TurnMs);

                string? StateAt(Recording game, Shown p) => game.InOrder("wst", key[1..]).FindLast(s => s.T <= p.Began + StillMs / 4)?.F[0];
            }

            // A picture that a blow, ice or death ended in the frame after it began. The recorder takes the side at the end of each frame, and gives one that lasted two frames on the
            // guest the side of the blow, for that was set by then; the host's lasted one frame and has its own (soak-versus-4p 2026-12-29_22-02-09, 289.1, 696.5 and 1074.9 s; playthrough-earth
            // 20-50-34, 724.0 s; versus-match 20-41-31, 264.6 s; spells-versus-air-guest 23-34-34, 123.4 s: 33 to 40 ms there, 15 to 26 on the host).
            // Only if it began at one moment on both, lasted no more than a frame on the host and two here, and the same kind of blow ended it on both.
            // Ice begins a frame after its blow, and the blow has turned the wizard by then. So with ice the two frames here count up to the blow, which took health (moments-versus
            // 2026-12-30_22-00-37, 136.5 s: a swing of 50 ms on its player's screen, hit after 32 of them and turned; on the host both came in the swing's first frame).
            // The guest's own wizard is ahead of the host's by the way there, and the blow is as long on its way back. So its picture lasts until the news of the blow, however many frames that is: there
            // only the news has to be here within two frames of the host's blow (moments-versus 2026-12-30_23-23-24, 120.0 s: a dash begun 36 ms before the host's, its blow heard 13 ms after the host's).
            bool CutByABlowInItsFirstFrame(Shown h, Shown g)
            {
                const int TwoFramesMs = 40, SameMomentMs = 50;
                if (key[0] != 'w' || h.R.F[0] != g.R.F[0] || Math.Abs(h.Began - g.Began) > SameMomentMs || !_host.AtMostAFrame(h.Began, h.R.T)) return false;
                Rec? Ends(Recording game, Shown p) => game.InOrder("wst", key[1..]).FindLast(s => s.T <= p.R.T) is { } state && IsStruck(state) && state.T > p.Began + StillMs / 4 && game.AtMostAFrame(state.T, p.R.T) ? state : null;
                if (Ends(_host, h) is not { } there || Ends(_guest, g) is not { } here || there.F[0] != here.F[0]) return false;
                Rec? BlowBeforeIce(Recording game, long began, Rec ice) =>
                    ice.F[0] != "Frozen" ? null : Between(game.InOrder("hp", key), began, ice.T).LastOrDefault(hp => game.AtMostAFrame(hp.T, ice.T));
                var heard = BlowBeforeIce(_guest, g.Began, here);
                if ((heard?.T ?? g.R.T) - g.Began <= TwoFramesMs) return true;
                return key[1..] == _guest.Slot && g.Began <= h.Began && heard != null && BlowBeforeIce(_host, h.Began - StillMs, there) is { } blow && heard.T >= blow.T && heard.T - blow.T <= TwoFramesMs;
            }

            // A wizard ran to the left for 0.18 s and then to the right, and all of the first lay in one frame of 208 ms of the host's game, which drew it running down before that and to
            // the right after it (versus-match-chaos 2026-12-30_00-37-58, 84.7 s, on both friends' screens). Only if the next one looks alike on both and begins at one moment.
            bool WhollyInOneFrameOfTheHost(Shown g) => key[0] == 'w' && _host.InOneFrame(g.Began, g.R.T)
                && guest.Find(o => o.Began >= g.R.T - StillMs && o.Began - g.R.T <= StillMs && o != g) is { } next
                && host.Exists(o => SameSide(sides[o], sides[next]) && Math.Abs(o.Began - next.Began) <= 2 * StillMs);

            // A wizard that dies is turned to the right at once, and its last picture is there for one drawing more. One that was cast 34 ms before that lasted for two drawings, so the
            // side of the greater part was one on the host and the other on both guests (moments-random 2026-12-30_06-42-42, 226.4 s: samples say left and then right on all three).
            // Only if both died in it, and looked the same way as it began.
            bool TurnedAsItDied(Shown h, Shown g)
            {
                const int ThreeDrawingsMs = 50;
                if (key[0] != 'w' || g.R.T - g.Began > ThreeDrawingsMs || h.R.T - h.Began > ThreeDrawingsMs) return false;
                string Before(Recording game, Shown p)
                {
                    var died = Between(game.InOrder("wst", key[1..]), p.Began, p.R.T).FirstOrDefault(s => s.F[0] == "Dead");
                    if (died == null) return "";
                    var first = Between(game.InOrder("wiz", key[1..]), p.Began - StillMs, died.T).LastOrDefault(r => r.F.Length > ClipField && Clip(r) == clip);
                    return first == null ? "" : Way(first);
                }
                string there = Before(_host, h);
                return there is "left" or "right" && there == Before(_guest, g);
            }

            // A test holds the word of a boss's attack back (kind "held"), and in that attack he turns every 0.38 s: right, down, right. The copy turned the same way as long after the attack had
            // begun there, 0.36 s later by the clock, and each picture was compared with the host's next one (attack-meets-4 2026-12-30_16-42-57, 379.3 s: 379 ms). Only in a state that was held.
            bool TurnedAsLongAfterAHeldState(Shown g)
            {
                const int LongestHeldMs = 500;
                if (key[0] != 'e') return false;
                var began = _guest.InOrder("est", key[1..]).FindLast(s => s.T <= g.Began);
                if (began == null || !_guest.InOrder("held", key[1..]).Exists(r => r.F[0] == began.F[0] && r.T <= began.T && began.T - r.T <= LongestHeldMs)) return false;
                var its = _host.InOrder("est", key[1..]).FindLast(s => s.F[0] == began.F[0] && s.T <= began.T);
                if (its == null || began.T - its.T > LongestHeldMs) return false;
                long later = began.T - its.T;
                return host.Exists(o => SameSide(sides[o], sides[g]) && Math.Abs(g.Began - o.Began - later) <= OwnLaterMs && Math.Abs(g.R.T - o.R.T - later) <= OwnLaterMs);
            }

            // The last boss dashes several times in a row, and at the end of the last dash he slides. The host's dashed on in the very frame in which a dash ended, and the word of that
            // came to the guest a frame or two after the copy's dash had ended: it slid for so long, the way it had dashed. The host's slide that it is compared with is the one of
            // the row before (attack-meets-4 2026-12-30_15-44-35, 449.0 s: 34 ms). Only between two dashes on the guest, and if the host's dashed the same way right before it dashed on.
            bool SlidTillTheNextDash(Shown g)
            {
                const int TwoFramesMs = 35;
                if (key[0] != 'e' || clip != "Slide" || g.R.T - g.Began > TwoFramesMs) return false;
                var ours = guestAll();
                Shown? before = ours.FindLast(p => IsDash(p) && p.R.T <= g.Began + StillMs), after = ours.Find(p => IsDash(p) && p.Began >= g.R.T - StillMs);
                if (before == null || after == null || g.Began - before.R.T > StillMs || after.Began - g.R.T > StillMs || !SameSide(SideOf(_guest, before), sides[g])) return false;
                var its = hostAll();
                return its.Exists(p => IsDash(p) && Math.Abs(p.Began - before.Began) <= rule.TurnMs * 2 && SameSide(SideOf(_host, p), sides[g])
                    && its.Exists(n => n != p && IsDash(n) && Math.Abs(n.Began - p.R.T) <= StillMs && SameSide(SideOf(_host, n), SideOf(_guest, after))));

                List<Shown> guestAll() => _guest.InOrder("pic", key).Select(r => new Shown(r)).ToList();
                List<Shown> hostAll() => _host.InOrder("pic", key).Select(r => new Shown(r)).ToList();
                static bool IsDash(Shown p) => p.R.F[0] is "DashUp" or "DashDown" or "DashRight";
            }

            // A seeker that runs over its target turns to the other side and back. It rolls anew only with a turn (Seeker.SeekerIdleState.HandleMovement), so the
            // host's that began again to the same side was to the other one for a frame, too short to be told. The guest's turned with it, and was gone before the
            // word of the turn back (helpers 2026-12-28_09-55-30, 16.3 s). Only the last roll on both screens.
            bool TurnedAwayAndBack(Shown g)
            {
                if (key[0] != 'h' || clip != "Roll" || g != guest.MaxBy(p => p.Began)) return false;
                var last = host.MaxBy(p => p.Began)!;
                return !SameSide(sides[last], sides[g]) && Math.Abs(g.Began - last.Began) <= rule.TurnMs
                    && host.Exists(p => p != last && sides[p] == sides[last] && Math.Abs(last.Began - p.R.T) <= StillMs)
                    && guest.Exists(p => p != g && sides[p] == sides[last] && Math.Abs(g.Began - p.R.T) <= StillMs);
            }

            // How long a roll went to the left or to the right (ms); 0 if it was not to the side.
            double Rolled(Shown p, string to) => p.R.F.Length <= LeftField || p.R.F[0] != "RollRight" ? 0
                : (p.R.T - p.Began) * (to == "left" ? p.R.Num(LeftField) : to == "right" ? 1 - p.R.Num(LeftField) : 0);
            bool IsSeekersRoll(Shown g) => key[0] == 'h' && clip == "Roll" && sides[g] is "left" or "right";

            // A guest's seeker turns by the host's word alone (SeekerSync.Turn). In frames of 119 and 69 ms it was a turn behind: it went to the left for 82 ms and turned to the
            // right in the middle of the next roll, whose larger part was to the left too (spells-versus-water-guest 2026-12-29_23-29-41, 58.2 s). All of it counts.
            bool TurnedBackInTheNextRoll(Shown h, Shown g) => IsSeekersRoll(g)
                && guest.Find(p => p != g && Math.Abs(p.Began - g.R.T) <= StillMs) is { } next && Rolled(next, sides[h]) > 0
                && Rolled(g, sides[g]) + Rolled(next, sides[g]) <= rule.OtherSideMs;

            // The last turn of the host's seeker is there, but in a frame of 73 ms, at the end of the roll before: that is written down as one with it. The turn back came as the
            // host's was gone (the same run, 58.5 s: 35 ms to the left on the host, 75 on the guest, and then 40 to the right).
            bool TurnedThereInTheRollBefore(Shown g)
            {
                if (!IsSeekersRoll(g) || g != guest.MaxBy(p => p.Began)) return false;
                var last = host.MaxBy(p => p.Began)!;
                return !SameSide(sides[last], sides[g]) && Math.Abs(g.Began - last.Began) <= rule.TurnMs && Rolled(last, sides[last]) > 0
                    && guest.Exists(p => p != g && Math.Abs(g.Began - p.R.T) <= StillMs && Rolled(p, sides[last]) >= Rolled(last, sides[last]));
            }

            // A seeker that whirls over its target looked to one side for a single frame on the host, and that was the frame of which a message told. The guest turns by these messages alone, 20 a second, so it
            // showed that side until the next one: 49 ms, twice to the millisecond (clear-view-versus-who 2027-01-01_23-07-18, 47.9 s: left 48 ms, down 33, right 15 on the host; left 50, right 49 on the guest;
            // helpers-1 at 120 pictures a second 2026-12-31_10-28-29, 86.8 s: right for 8 ms). One so short on the host is left out of the pairs, so the guest's stood beside the host's next or last.
            // Only for one sending, only if the host's had that side right before the guest's, and only if the guest's had turned away again while it was there: a seeker rolls anew only as it turns.
            bool CaughtInOneSending(Shown g)
            {
                const int SendingOfEnemiesMs = 50; // EnemyTrack.SendInterval
                if (key[0] != 'h' || clip != "Roll" || sides[g] == Aside || !_guest.AtMostAFrame(g.Began + SendingOfEnemiesMs, g.R.T)) return false;
                // Its last roll is in no recording: it goes with the seeker (SyncRecorder.TickHelpers).
                bool livedOn = _guest.InOrder("hst", key).Find(s => s.F[0] == "Dead" && s.T > g.Began) is { } died && died.T > g.R.T + StillMs;
                if (!livedOn && !guest.Exists(p => p != g && Math.Abs(p.Began - g.R.T) <= StillMs)) return false;
                return _host.InOrder("pic", key).Select(r => new Shown(r)).Any(o => o.Clip == clip && o.R.T - o.Began <= StillMs && SideOf(_host, o) == sides[g]
                    && o.Began <= g.Began && g.Began - o.R.T <= SendingOfEnemiesMs + RoundTrip(g.Began));
            }

            // The blow reaches the guest later, so the host's may lie up to a round trip after the stroke that it kept the host's from making.
            bool StruckBetween(long from, long to) => Between(_host.InOrder("wst", key[1..]), from, to + (long)RoundTrip(to)).Any(IsBlow);

            // The same, but the blow came long after that stroke had begun: the host's wizard was a whole stroke behind (it threw its first ball 0.11 s later), and the blow ended
            // its third as the guest was in its fourth, for which the player had turned (last-boss 2026-12-30_00-09-53, 73.6 s; both guests showed that one). Counted from the
            // beginning of the same cast: the same blow ended it on both screens, and the host's had made fewer strokes until then than this one's number.
            bool OneStrokeMoreBeforeTheBlow(Shown g)
            {
                if (key[0] != 'w' || clip == "Hurt") return false;
                var here = _guest.InOrder("wst", key[1..]);
                int cast = here.FindLastIndex(s => s.T <= g.Began + StillMs);
                if (cast < 0 || cast + 1 >= here.Count || !IsBlow(here[cast + 1]) || Math.Abs(here[cast + 1].T - g.R.T) > StillMs) return false;
                var there = _host.InOrder("wst", key[1..]);
                int same = there.FindLastIndex(s => s.F[0] == here[cast].F[0] && Math.Abs(s.T - here[cast].T) <= _rules["wst"].WithinMs);
                if (same < 0 || same + 1 >= there.Count || !IsBlow(there[same + 1]) || Math.Abs(there[same + 1].T - here[cast + 1].T) > StillMs + RoundTrip(g.R.T)) return false;
                int Strokes(Recording game, long from, long to) => game.InOrder("pic", key).Count(r => new Shown(r).Began >= from - StillMs && r.T <= to + StillMs);
                return Strokes(_guest, here[cast].T, g.R.T) > Strokes(_host, there[same].T, there[same + 1].T);
            }

            // The same for attacks in which each stroke is a cast of its own. The host's wizard began its Shock Touch 139 ms after its player's, in a long frame, and the blow that ended both
            // series came before its third swing, for which the player had turned: that one stood beside the host's first (versus-match 2026-12-30_22-31-43, 189.2 s). Only if the host's
            // series began later by no more than its slow frames took, and by that much its swing would have come after the blow: one that had its time and is missing is told.
            // The guest's may have been two swings ahead, and its third, not its last, stood beside the host's first (versus-match-chaos 2027-01-01_07-40-15, 174.8 s: 124 ms later after a frame of 133, and
            // the blow came in the very frame in which the host's third was due).
            bool BlowEndedTheLaterSeries(Shown g)
            {
                if (!own || key[0] != 'w' || clip == "Hurt") return false;
                List<Rec> here = _guest.InOrder("wst", key[1..]), there = _host.InOrder("wst", key[1..]);
                int its = here.FindLastIndex(s => s.T <= g.Began + StillMs), last = its;
                if (its < 0) return false;
                while (last + 1 < here.Count && here[last + 1].F[0] == here[its].F[0]) last++;
                if (last + 1 >= here.Count || !IsBlow(here[last + 1]) || Math.Abs(here[its + 1].T - g.R.T) > StillMs) return false;
                var blow = there.FindAll(IsBlow).MinBy(s => Math.Abs(s.T - here[last + 1].T));
                if (blow == null || Math.Abs(blow.T - here[last + 1].T) > StillMs + RoundTrip(g.R.T)) return false;
                int ended = there.IndexOf(blow) - 1;
                if (ended < 0 || there[ended].F[0] != here[last].F[0]) return false;
                static int First(List<Rec> steps, int i)
                {
                    while (i > 0 && steps[i - 1].F[0] == steps[i].F[0]) i--;
                    return i;
                }
                int first = First(here, last), begun = First(there, ended);
                long late = there[begun].T - here[first].T;
                double lost = late > 0 ? _host.InSlowFrames(here[first].T, there[begun].T) : 0;
                long due = here[its].T + late;
                return its - first > ended - begun && lost > 0 && late <= lost + TwoFramesMs && (due > blow.T || _host.SameFrame(due, blow.T));
            }

            // Long frames of the host held up a friend's combo, by no more than they took, and its player had turned before the host's stroke came: at the time of the
            // guest's the host's wizard still looked to the guest's side, or did within the time that was lost (playthrough-air 2026-12-28_10-42-22, 626.7 s: a frame of 130 ms;
            // 944.9 s: three of 83, 204 and 109 ms).
            bool HeldUpInItsCombo(Shown h, Shown g)
            {
                long late = h.Began - g.Began;
                if (own || key[0] != 'w' || clip == "Hurt" || late <= 0) return false;
                var casts = _host.InOrder("wst", key[1..]).FindAll(s => s.T <= h.Began);
                if (casts.Count == 0) return false;
                int first = casts.Count - 1;
                while (first > 0 && casts[first - 1].F[0] == casts[first].F[0]) first--;
                double lost = Between(_host.Feel("hitchMs"), casts[first].T, h.Began + StillMs).Sum(r => r.Num(1));
                return lost > 0 && late <= lost + TwoFramesMs
                    && _host.InOrder("pic", key).Exists(r => new Shown(r) is var p && p.Began < h.Began && p.R.T >= g.Began - late && SameSide(SideOf(_host, p), sides[g]));
            }

            // The own wizard acts a little sooner, so its player's turn came before this stroke here and before the next one on the host: here the stroke before
            // looked as the host's does, there the next one as this does (playthrough-air 2026-12-28_10-42-22, 393.7 s).
            bool TurnedAStrokeSooner(Shown h, Shown g)
            {
                bool Looks(Recording game, Func<Shown, bool> which, string side) =>
                    game.InOrder("pic", key).Exists(r => !TurnsAsItGoes(r.F[0]) && new Shown(r) is var p && which(p) && SameSide(SideOf(game, p), side));
                return clip != "Hurt" && g.Began <= h.Began && h.Began - g.Began <= RoundTrip(g.Began) + StillMs
                    && Looks(_guest, p => p.R.T <= g.Began + StillMs && g.Began - p.R.T <= ClipJoinMs, sides[h])
                    && Looks(_host, p => p.Began >= h.R.T - StillMs && p.Began - h.R.T <= ClipJoinMs, sides[g]);
            }

            // A wizard under 40 blows: its picture began anew on the guest every 50 ms and went on for 631 ms on the host, to the left on both. The host's next one, 14 ms down, was not drawn on the
            // guest, and the pairs go by the order: one from the middle of the 631 ms was held against those 14 (moments-random-versus 2026-12-30_23-32-58, 78.3 s). Only if a single picture of the
            // host's lay over all of the guest's, to the same known side from its beginning to its end.
            bool LookedThereAllTheWhile(Shown g)
            {
                bool Certain(Shown p) => sides[p] != Aside && p.R.F.Length > LeftField && p.R.Num(LeftField) is 0 or 1;
                return Certain(g) && host.Exists(o => Certain(o) && sides[o] == sides[g] && o.Began <= g.Began && o.R.T >= g.R.T);
            }

            // Blow after blow, and each is heard up to a round trip later: the guest drew right, down, down, up and down as the host had 115 ms before, and the second one down was held against the host's
            // up of that moment (fault-jitter-50 at 120 pictures a second 2026-12-31_17-22-07, 74.5 s: 77 ms, and 73 on the host). Only if the pictures before and after it are the same on both screens as well.
            bool TheSameATripBefore(Shown g)
            {
                if (key[0] != 'w' || clip != "Hurt") return false;
                List<Shown> here = guest.OrderBy(p => p.Began).ToList(), there = host.OrderBy(p => p.Began).ToList();
                int at = here.IndexOf(g);
                bool Alike(int i, int j) => i >= 0 && j >= 0 && i < here.Count && j < there.Count && sides[here[i]] != Aside && sides[here[i]] == sides[there[j]]
                    && Math.Abs(here[i].R.T - here[i].Began - (there[j].R.T - there[j].Began)) <= StillMs;
                return there.FindIndex(h => h.Began <= g.Began + StillMs && g.Began - h.Began <= RoundTrip(g.Began) + StillMs
                    && there.IndexOf(h) is var j && Alike(at - 1, j - 1) && Alike(at, j) && Alike(at + 1, j + 1)) >= 0;
            }

            // Three blows within 33 ms from three sides: right, left and down for a frame each. The guest shows a blow after the game has set the side of this
            // frame, so the recorder had the side of the first with the picture of the second there (enemies-super-2 2026-12-28_13-56-51, 135.8 s). Only if each
            // screen had as many blows then, and went on with the same picture. The pairs go by the order, and one picture of no length more on one screen shifts them:
            // then the host's of that moment is meant (spells-versus-chaos-guest 2026-12-28_15-16-01, 141.6 s: right, left and up on the guest, on the
            // host the left was drawn once and is in no record).
            bool BlowsInOneMoment(Shown h, Shown g)
            {
                const int MomentMs = 50;
                if (key[0] != 'w' || clip != "Hurt" || h.R.T - h.Began > MomentMs || g.R.T - g.Began > MomentMs || Math.Abs(h.Began - g.Began) > MomentMs) return false;
                Rec? Next(Recording game, Shown p) => game.InOrder("pic", key).Find(r => r.T > p.R.T && Math.Abs(new Shown(r).Began - p.R.T) <= StillMs);
                int Blows(Recording game, Shown p) => Between(game.InOrder("wst", key[1..]), p.Began - StillMs, p.R.T).Count(r => r.F[0] == "Hurt");
                return Next(_host, h) is Rec there && Next(_guest, g) is Rec here && there.F[0] == here.F[0] && SameSide(SideOf(_host, new Shown(there)), SideOf(_guest, new Shown(here)))
                    && there.F[0].StartsWith("Hurt", StringComparison.Ordinal) && Blows(_host, h) >= 3 && Blows(_host, h) == Blows(_guest, g);
            }

            // The next blow came from the other side, in a frame of the host that took 88 ms. The recorder gives all of a frame to the side at its end, and saw no new
            // beginning of the same picture there (moments-versus 2026-12-28_19-00-32, 160.1 s: left until that blow on both screens). Only if a sample from
            // before that blow says that the host's wizard looked to the guest's side, and the guest's picture ended with that blow.
            bool StruckAgainInALongFrame(Shown h, Shown g)
            {
                const int SameBlowMs = 50;
                if (key[0] != 'w' || clip != "Hurt") return false;
                return Between(_host.InOrder("wst", key[1..]), h.Began + StillMs, h.R.T - 1).Any(b => b.F[0] == "Hurt" && Math.Abs(b.T - g.R.T) <= SameBlowMs
                    && _host.LongestFrame(h.Began, h.R.T) > _rules["feel"].FrameMs
                    && Between(_host.InOrder("wiz", key[1..]), h.Began, b.T - 1).LastOrDefault() is { } before && before.F[ClipField].StartsWith("Hurt", StringComparison.Ordinal) && Way(before) == sides[g]);
            }

            // Its player ran along a diagonal: just before the cast the picture of the run changed between those two sides on both screens. The cast looks where the
            // player aims as it begins, a frame or two earlier on the own screen, and there the smallest turn decides (versus-match 2026-12-28_08-05-29,
            // 151.2 s: to the left, down and left again within 0.2 s, then one stroke of 99 ms down here and to the left there).
            // Its way in that time says so: it lies between the two sides, 10 degrees off their middle at most.
            bool WentAlongADiagonal(Shown h, Shown g)
            {
                const int BeforeMs = 250;
                const double LeastWay = 0.5, MostUneven = 0.7; // tan 35
                bool Between(Recording game, Shown cast)
                {
                    var places = game.InOrder("wiz", key[1..]).FindAll(r => r.T >= cast.Began - BeforeMs && r.T <= cast.Began);
                    if (places.Count < 2) return false;
                    double x = places[^1].Num(0) - places[0].Num(0), y = places[^1].Num(1) - places[0].Num(1);
                    var two = new[] { x < 0 ? "left" : "right", y < 0 ? "down" : "up" };
                    return Math.Max(Math.Abs(x), Math.Abs(y)) >= LeastWay && Math.Min(Math.Abs(x), Math.Abs(y)) >= MostUneven * Math.Max(Math.Abs(x), Math.Abs(y))
                        && two.Contains(sides[h]) && two.Contains(sides[g]);
                }
                bool Turned(Recording game, Shown cast)
                {
                    var ways = game.InOrder("wiz", key[1..]).FindAll(r => r.T >= cast.Began - BeforeMs && r.T <= cast.Began && r.F.Length > ClipField && r.F[ClipField].StartsWith("Run", StringComparison.Ordinal))
                        .Select(Way).Concat(game.InOrder("pic", key).FindAll(r => r.T >= cast.Began - BeforeMs && r.T <= cast.Began + StillMs && r.F[0].StartsWith("Run", StringComparison.Ordinal))
                            .Select(r => SideOf(game, new Shown(r)))).ToList();
                    return ways.Contains(sides[h]) && ways.Contains(sides[g]);
                }
                return Between(_host, h) && Between(_guest, g) && Turned(_host, h) && Turned(_guest, g);
            }


            // Under load the turn waits for the next frame.
            long LongFrame(Shown g) => (long)Math.Max(0, _guest.LongestFrame(g.Began, g.R.T) - UsualFrameMs);

            // The same on the host, whose picture turned a frame late: a knight that still looked to the right for 183 ms, two pictures and a half in frames of 98, 57 and 75 ms, and on the guest not at all
            // (spells-lightning 2026-12-30_16-01-41, 128.5 s). Which of the two screens waited is the same to the difference between them.
            long HostsLongFrame(Shown h) => (long)Math.Max(0, _host.LongestFrame(h.Began, h.R.T) - UsualFrameMs);

            void Tell(long t, Shown g, Shown h, long ms) =>
                Report("pic", t, $"{who}: the guest shows {clip} to another side for {ms} ms: {sides[g]}, on the host {sides[h]}");
        }
    }
}
