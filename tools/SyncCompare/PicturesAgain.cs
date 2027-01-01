using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // Pictures that begin again, stand or look to another side by the numbers, while the eye sees the same on both screens (kind "pic", package PICTURESAGAIN). Each of these rules names the
    // attack or the moment that it is for; whatever is a little further off stays a difference (PicturesAgainTests).
    internal sealed partial class Comparer
    {
        private const string RocksSwing = "UseEarthAxeBasic"; // the sixth swing that can be held: it goes on from 0 (SwungAndPutOn)
        private const double HalfOfItsStroke = 0.55, StartOfItsStroke = 0.33; // GhoulLargeAttackState: where the next stroke's picture is put, and where it waits until then (iltool)

        // Attacks that begin a picture as they wind up, let it go on, and put the same one to a fixed place as they strike, and that have come to just about there by then: set on or set back, by the
        // frames of each game. Only set back it is a new picture for the recorder. The game has 45 such places (iltool, 30 Dec 2026); in 116 recordings of that day only these three, and the big ghoul's
        // (StrikesOutOfItsWindUp), came as close as 0.06 to theirs. An attack that is not here stays red.
        private static readonly Dictionary<string, (string Clip, double To)> PutOnAsItStrikes = new Dictionary<string, (string, double)>
            { { "LightningBossShockNet", ("GroundSlam", 0.5) }, { "FinalBossSuperCoil", ("Forehand", 0.35) }, { "AirBossGaleBlast", ("Backhand", 0.5) } };

        private static Rec? StateIn(Recording game, string key, Shown one) => game.InOrder(key[0] == 'w' ? "wst" : "est", key[1..]).FindLast(s => s.T <= one.Began + ClipJoinMs);

        // The state is written down at once, the end of the picture as the next one is drawn: 33 ms later in a slow frame.
        private static bool StruckAtItsEnd(Recording game, string key, Shown one) =>
            game.InOrder(key[0] == 'w' ? "wst" : "est", key[1..]).Exists(s => IsBlow(s) && one.R.T - s.T <= LikeWithinMs && s.T - one.R.T <= StillMs);

        private bool InOneStateAndStruck(string key, Shown h, Shown g, out Rec there, out Rec here)
        {
            there = StateIn(_host, key, h)!;
            here = StateIn(_guest, key, g)!;
            return there != null && here != null && there.F[0] == here.F[0] && h.WholeMs > 0 && h.WholeMs == g.WholeMs && StruckAtItsEnd(_host, key, h) && StruckAtItsEnd(_guest, key, g);
        }

        // A basic swing whose button stays down stands at 0 and is put on as it is let go. A blow met the host's in that very frame and the guest's a frame or two after it: 0.00 of it in 282 ms
        // and 0.23 in 315 (soak-versus-4p 2026-12-30_08-25-10, 486.1, 592.1, 624.5, 1702.2 and 1706.9 s; soak-coop-3p 08-35-52, 264.9 s). Held as long, and let go no more than three frames before the blow.
        private bool HeldSwingHitAsItWasLetGo(string key, Shown h, Shown g)
        {
            const int TwoFramesOnlyMs = 35;
            const double Rounded = 0.005;
            if (key[0] != 'w' || h.From != 0 || g.From != 0 || !InOneStateAndStruck(key, h, g, out _, out var cast)) return false;
            if (!SwungAndPutOn.TryGetValue(cast.F[0], out double putTo) && cast.F[0] != RocksSwing) return false;
            var (held, letGo) = h.Rounds < g.Rounds ? (h, g) : (g, h);
            double since = (letGo.Rounds - putTo) * letGo.WholeMs;
            return Math.Abs(held.Rounds) < Rounded && since >= -Rounded * letGo.WholeMs && since <= 3 * StillMs && Math.Abs(letGo.GameMs - since - held.GameMs) <= TwoFramesOnlyMs;
        }

        // The frame in which such a swing is let go moves the picture on by its whole length. In a frame of 107 ms that was a fifth of the picture at once: 0.53 of it in 524 ms on the guest
        // that cast it, 0.38 in 548 on the host (moments-random-versus 2026-12-30_18-10-31, 297.5 s). Held as long, if what lay of that frame behind the seeming moment counts as held.
        private bool SwingLetGoInALongFrame(string key, Shown h, Shown g)
        {
            const int TwoFramesOnlyMs = 35;
            if (key[0] != 'w' || h.From != 0 || g.From != 0 || h.WholeMs <= 0 || h.WholeMs != g.WholeMs) return false;
            if (StateIn(_host, key, h) is not { } there || StateIn(_guest, key, g) is not { } here || there.F[0] != here.F[0]) return false;
            if (!SwungAndPutOn.TryGetValue(here.F[0], out double putTo) && here.F[0] != RocksSwing) return false;
            if (h.Rounds <= putTo || g.Rounds <= putTo) return false;
            double Since(Shown one) => (one.Rounds - putTo) * one.WholeMs;
            double InTheFrame(Recording game, Shown one) => game.HeldUp(one.R.T - (long)Since(one), one.R.T);
            double hosts = InTheFrame(_host, h), guests = InTheFrame(_guest, g);
            return hosts + guests > 0 && Math.Abs(h.GameMs - Since(h) + hosts - (g.GameMs - Since(g) + guests)) <= TwoFramesOnlyMs;
        }

        // A mage holds its hand up until its balls fly, and puts the picture to its end then. The host's let them fly 65 ms before a blow. A guest with frames of 83, 110 and 72 ms made its balls
        // later, and its hand was still up as the blow came (playthrough-air 2026-12-29_21-23-36, 524.1 s: held for 622 and 706 ms). As LetGoAsItWasHit, but the hold may be longer by the longest
        // frame in it. Whether the balls flew is judged by themselves.
        private bool VolleyHeldInALongFrame(string key, Shown h, Shown g)
        {
            const double PutOnMs = 70, Rounded = 0.005;
            if (key[0] != 'e' || h.From != 0 || g.From != 0 || !InOneStateAndStruck(key, h, g, out _, out var attack) || !Volleys.Contains(attack.F[0])) return false;
            var (held, letGo, game) = h.Rounds < g.Rounds ? (h, g, _guest) : (g, h, _host);
            var slow = ReferenceEquals(game, _host) ? _guest : _host;
            double since = (letGo.Rounds - 1) * letGo.WholeMs, longer = held.GameMs - (letGo.GameMs - since);
            return Math.Abs(held.Rounds) < Rounded && since >= 0 && since <= PutOnMs && longer >= 0 && longer <= SameLongMs + slow.HeldUp(held.Began, held.R.T);
        }

        // A guest's mage whose health is gone holds its volley until its death says how far the host's had come (MageVolley.Before). It heard of that 8 ms before its arrows were due, so they flew
        // 57 ms late and 25 ms before it fell; the host's had flown 75 ms before its death (rooms-air-2 2026-12-31_16-09-27, 229.1 s: held for 908 and 975 ms, 1.07 and 0.00 of it). Nobody sees a
        // stop: the hand stands all through the wind-up. It may be held longer by no more than the time since the news. Whether the balls flew is judged by themselves.
        private bool VolleyHeldUntilItsDeathWasKnown(string key, Shown h, Shown g)
        {
            const double PutOnMs = 70, Rounded = 0.005;
            const int LongestWaitMs = 300; // LateAttack.LongestShortSec
            if (key[0] != 'e' || h.From != 0 || g.From != 0 || Math.Abs(g.Rounds) >= Rounded || !InOneStateAndStruck(key, h, g, out _, out var attack) || !Volleys.Contains(attack.F[0])) return false;
            bool Fell(Recording game, Shown one) => game.InOrder("est", key[1..]).Exists(s => s.F[0] == "Dead" && Math.Abs(s.T - one.R.T) <= StillMs);
            var gone = Between(_guest.InOrder("hp", key), g.R.T - LongestWaitMs, g.R.T).FirstOrDefault(r => r.Num(0) <= 0);
            double since = (h.Rounds - 1) * h.WholeMs, longer = g.GameMs - (h.GameMs - since);
            return gone != null && Fell(_host, h) && Fell(_guest, g) && since >= 0 && since <= PutOnMs && longer >= 0 && longer <= g.R.T - gone.T;
        }

        // PutOnAsItStrikes: the last boss puts Forehand to 0.35 as he strikes with his Mortal Coil. By then it has come to about there: a frame of 70 ms made it
        // 0.37 on the host, so it was set back and counts as a new picture, and on both guests it was set on, in one piece. That one lay nearer to the host's second part than to the first
        // (last-boss-3 2026-12-30_21-16-43, 66.6 s: 86 and 120 ms; the other guest's nearer to the first). As SetBackByShockNet. The whole must have begun as soon after the attack as the first
        // part, and end as the second does.
        private bool PairedWithItsSecondPart(string key, Shown h, Shown g, List<Shown> hosts, List<Shown> guests)
        {
            const double Rounded = 0.005, Farthest = 0.05;
            const int TwoFramesOnlyMs = 35;
            if (key[0] != 'e' || h.Clip != g.Clip || h.WholeMs <= 0 || h.WholeMs != g.WholeMs) return false;
            var (part, whole, all) = h.From > g.From ? (h, g, hosts) : (g, h, guests);
            int i = all.IndexOf(part);
            if (whole.From != 0 || i < 1) return false;
            var first = all[i - 1];
            double back = first.R.Num(2) - part.From;
            if (first.Clip != part.Clip || first.From != 0 || part.Began - first.R.T > StillMs || back < 0 || back > Farthest + Rounded || (back - 2 * Rounded) * part.WholeMs > TwoFramesOnlyMs) return false;
            var (its, other) = h.From > g.From ? (_host, _guest) : (_guest, _host);
            if (StateIn(its, key, first) is not { } there || StateIn(its, key, part) != there || StateIn(other, key, whole) is not { } here || there.F[0] != here.F[0]) return false;
            if (!PutOnAsItStrikes.TryGetValue(here.F[0], out var put) || g.Clip != put.Clip || Math.Abs(part.From - put.To) > Rounded) return false;
            return Math.Abs(first.Began - there.T - (whole.Began - here.T)) <= TwoFramesOnlyMs && Math.Abs(part.R.Num(2) - whole.R.Num(2)) * part.WholeMs <= SameLongMs;
        }

        // An earth mage that throws a boulder raises its hands, and from a quarter of its wind-up on the game puts that picture to its end in each frame, until three quarters
        // (EarthMageThrowBoulderState.WindupUpdate; iltool: the only wind-up that does so). One frame of 189 ms held the attack's first 176 and so all of that quarter, 133 ms, and the first that this
        // guest saw was the end of it; the other guest had no such frame, and no row (enemies-earth 2026-12-30_19-50-38, 71.1 s). FirstSeenAfterALongFrame asks for a frame as long as the picture.
        private bool RaisedInALongFrame(string key, Shown h, Shown g)
        {
            const double PutOnAt = 0.25, Until = 0.75, Rounded = 0.005;
            const int TwoFramesOnlyMs = 35;
            if (key[0] != 'e' || g.Clip != "Raise" || h.Clip != g.Clip || Math.Min(h.From, g.From) != 0 || Math.Max(h.From, g.From) != 1) return false;
            if (Math.Abs(h.R.Num(2) - 1) > Rounded || Math.Abs(g.R.Num(2) - 1) > Rounded) return false; // both were held there
            if (StateIn(_host, key, h) is not { } there || StateIn(_guest, key, g) is not { } here || there.F[0] != here.F[0] || here.F[0] != "EarthMageThrowBoulder") return false;
            var (late, its, game, other, others) = h.From == 1 ? (h, there, _host, g, here) : (g, here, _guest, h, there);
            double quarter = (other.R.T - others.T) / Until * PutOnAt;
            // The attack began in that frame, or in the one before, and the picture came in the next one: that was slow too, 44 ms.
            return game.Hitches(its.T, late.Began).Any(r => r.T - its.T >= quarter && r.T - r.Num(1) <= its.T + TwoFramesOnlyMs && (Math.Abs(r.T - late.Began) <= StillMs || r.T < late.Began && game.AtMostAFrame(r.T, late.Began)));
        }

        // As PutToItsEndByTheTremor, but a blow ended it and came later on the guest, so the two do not end alike. The tremor must have come as long after the attack began
        // (playthrough-loop 2026-12-29_21-47-35, 1789.5 s: 133 ms after it on the host, 101 on the guest, whose copy was 92 ms behind and wound up for less).
        private bool TremorCameAsSoon(string key, Shown h, Shown g)
        {
            if (key[0] != 'e' || g.Clip != "Point" || Math.Min(h.From, g.From) != 0 || Math.Max(h.From, g.From) != 1 || h.R.Num(2) < 1 || g.R.Num(2) < 1) return false;
            if (!InOneStateAndStruck(key, h, g, out var there, out var here) || here.F[0] != "EarthLancerTremorLance") return false;
            static double Came(Shown one, Rec attack) => one.R.T - (one.R.Num(2) - 1) * one.WholeMs - attack.T;
            return Math.Abs(Came(h, there) - Came(g, here)) <= SameLongMs;
        }

        // A blow ended the cast in its first or second drawing on both screens, and where the picture of it began is not to be seen: Tumble Fist's was put on in the second one on the host, and
        // the guests had but one (soak-versus-4p 2026-12-30_08-25-10, 859.1 s: 0.60 and 0.45).
        private bool StruckInItsFirstDrawings(string key, Shown h, Shown g) =>
            key[0] == 'w' && h.GameMs <= StillMs && g.GameMs <= StillMs && InOneStateAndStruck(key, h, g, out _, out _);

        // The big ghoul strikes three times. Its picture for the next stroke waits from 0.33 on, and a clock puts it to 0.55 with the stroke. By how much it is past that already hangs on the frames: the
        // recorder sees a step back on one screen and none on the other (playthrough-air 2026-12-29_21-23-36, 951.1 s: from 0.60; playthrough-loop 21-47-35, 1266.5 s: from 0.71 with a slow frame).
        // The game does so by itself. Only for that step, no further back than a few frames, and only if the picture is there for as long in all on the other screen.
        private bool StrokePutBackToItsHalf(string key, Shown one, List<Shown> its, List<Shown> others)
        {
            const double Rounded = 0.005;
            if (key[0] != 'e' || one.Clip is not ("AttackRight1" or "AttackRight2") || PrefabOf(key[1..], one.Began) != "GhoulLarge" || Math.Abs(one.From - HalfOfItsStroke) > Rounded) return false;
            var before = its.Find(o => o != one && o.Clip == one.Clip && Math.Abs(o.R.T - one.Began) <= ClipJoinMs && o.Began < one.Began);
            if (before == null || Math.Abs(before.From - StartOfItsStroke) > Rounded || StateIn(_host, key, one)?.F[0] != "Attack" || StateIn(_guest, key, one)?.F[0] != "Attack") return false;
            double back = (before.R.Num(2) - one.From) * one.WholeMs;
            return back >= 0 && back <= 2 * SameLongMs && others.Exists(o => o.Clip == one.Clip && Math.Abs(o.From - StartOfItsStroke) <= Rounded && o.Began <= before.Began + SameLongMs * 4
                && o.R.T > one.Began && Math.Abs(o.GameMs - before.GameMs - one.GameMs) <= SameLongMs);
        }

        // Until the clock of its wind-up is over, GhoulLargeAttackState.WindupUpdate puts that picture back to 0.55 in every frame in which it is past it (iltool: of all wind-ups of the game only this one asks
        // so anew in every frame how far its picture is). At 120 pictures a second one frame is 0.017 of it, and the recorder takes a step back from 0.02 on for a new picture: eight on the guest and two on the host, which both held it
        // for a third of a second (rooms-lightning-1 2026-12-31_14-41-38, 102.0 s; rooms-ice-1 11-18-37, 92.3 s). Only if each step goes from just past there to there, and both held it as long.
        private bool HeldAtItsHalf(string key, Shown one, List<Shown> its, List<Shown> others)
        {
            const double Rounded = 0.005;
            if (key[0] != 'e' || one.WholeMs <= 0 || one.Clip is not ("AttackRight1" or "AttackRight2") || PrefabOf(key[1..], one.Began) != "GhoulLarge") return false;
            if (StateIn(_host, key, one)?.F[0] != "Attack" || StateIn(_guest, key, one)?.F[0] != "Attack") return false;
            var there = others.FindLast(o => o.Clip == one.Clip && o.Began <= one.Began + SameLongMs && o.R.T > one.Began);
            return there != null && HeldFor(its, one) is double here && HeldFor(others, there) is double held && Math.Abs(here - held) <= SameLongMs;

            // How long the stroke stood, from its first picture on: all of its time without what the last picture went on. Null if a step back is another one.
            static double? HeldFor(List<Shown> all, Shown part)
            {
                bool Joins(int at) => all[at].Clip == part.Clip && Math.Abs(all[at].Began - all[at - 1].R.T) <= ClipJoinMs && all[at - 1].Clip == part.Clip;
                int first = all.IndexOf(part), last = first;
                while (first > 0 && Joins(first)) first--;
                while (last + 1 < all.Count && Joins(last + 1)) last++;
                if (Math.Abs(all[first].From - HalfOfItsStroke) > Rounded && Math.Abs(all[first].From - StartOfItsStroke) > Rounded) return null;
                for (int i = first + 1; i <= last; i++)
                {
                    double back = (all[i - 1].R.Num(2) - HalfOfItsStroke) * part.WholeMs;
                    if (Math.Abs(all[i].From - HalfOfItsStroke) > Rounded || back < 0 || back > 2 * SameLongMs) return null;
                }
                return all[last].R.T - all[first].Began - (all[last].R.Num(2) - all[first].From) * part.WholeMs;
            }
        }

        // A frost archer sets AttackWindup in every frame to the part of its five arrows that are there (FrostArcherAttackState.Update; iltool: no other archer sets it anew). In a frame of 112 ms the picture
        // ran on from 0.40 to 1.21, and the next one set it to 0.60 with the fourth arrow: a step back that the recorder sees, on that screen only (moments-random-fight 2026-12-31_13-49-57, 124.5 s).
        // Or the picture is set back in the long frame itself, and then the recorder counts that frame for neither piece: 133 and 581 ms on the guest, 878 on the host, with a frame of 123 ms between
        // (2026-12-31_20-08-52, 288.3 s). What the clock says beyond the first piece is that frame, and no more than it.
        // Only to such a part, no further back than that frame and a usual one, and only if the other screen has the whole draw in one piece that is as long.
        private bool SetToItsArrowsAfterALongFrame(string key, Shown one, List<Shown> its, List<Shown> others, Recording game)
        {
            const int Arrows = 5, LeastFrameMs = 50;
            const double Rounded = 0.005;
            double part = one.From * Arrows;
            if (key[0] != 'e' || one.Clip != "AttackWind" || one.WholeMs <= 0 || part < 1 - Rounded * Arrows || part > Arrows - 1 + Rounded * Arrows || Math.Abs(part - Math.Round(part)) > Rounded * Arrows) return false;
            if (PrefabOf(key[1..], one.Began) != "FrostArcher" || StateIn(_host, key, one)?.F[0] != "Attack" || StateIn(_guest, key, one)?.F[0] != "Attack") return false;
            var before = its.Find(o => o != one && o.Clip == one.Clip && o.From == 0 && Math.Abs(o.R.T - one.Began) <= ClipJoinMs && o.Began < one.Began);
            if (before == null) return false;
            double back = (before.R.Num(2) - one.From) * one.WholeMs, frame = game.LongestFrame(one.Began - ClipJoinMs, one.Began);
            double uncounted = Math.Min(Math.Max(0, before.R.T - before.Began - before.GameMs), frame + UsualFrameMs);
            return frame >= LeastFrameMs && back > 0 && back <= frame + UsualFrameMs
                && others.Exists(o => o.Clip == one.Clip && o.From == 0 && Math.Abs(o.Began - before.Began) <= MostBehindMs && Math.Abs(o.GameMs - before.GameMs - uncounted - one.GameMs) <= SameLongMs);
        }

        // A held Chaos Ball stands at 0.20 of its picture. The first drawing runs on to 0.23 and the next frame puts it back, on every screen, and the recorder sees a picture begin again there. The host's first
        // drawing lay in a frame of 688 ms, so that came 0.7 s after the guest's (held-casts 2026-12-31_14-22-42, 25.7 s). Only for a picture that stands still, that one drawing went before on
        // both screens in the same cast, and if nothing but the long frame made it last.
        private bool HeldAnewAfterALongFirstDrawing(string key, Shown one, List<Shown> its, List<Shown> others, bool onGuest)
        {
            var (game, other) = onGuest ? (_guest, _host) : (_host, _guest);
            if (key[0] != 'w' || StateIn(game, key, one) is not { } cast || FirstDrawing(one, its) is not { } first) return false;
            double lasted = first.R.T - first.Began, frame = game.HeldUp(first.Began, first.R.T);
            if (frame < LongMs || lasted - frame > TwoFramesMs) return false;
            return others.Exists(o => o.Clip == one.Clip && Math.Abs(o.From - one.From) <= 0.005 && StateIn(other, key, o)?.F[0] == cast.F[0]
                && FirstDrawing(o, others) is { } there && Math.Abs(there.Began - first.Began) <= _rules["pic"].WithinMs);

            static Shown? FirstDrawing(Shown held, List<Shown> all) => Math.Abs(held.R.Num(2) - held.From) > 0.005 ? null
                : all.Find(o => o != held && o.Clip == held.Clip && Math.Abs(o.From - held.From) <= 0.005 && o.Began < held.Began && Math.Abs(o.R.T - held.Began) <= ClipJoinMs && o.GameMs <= StillMs);
        }

        // A ghoul that rushes stands at the first drawing of its stroke. The host's turned round for the stroke itself, with one drawing of a walk between, so there it is two pictures: 368 ms to the
        // left and 415 to the right. The guest heard of the stroke at once and showed the same in one picture, 46 % of it to the left (playthrough-air 2026-12-29_21-23-36, 953.9 s).
        private bool RushedIntoItsStroke(string key, Shown h, Shown g, List<Shown> host, out Shown? stroke)
        {
            stroke = host.Find(o => o != h && o.Began >= h.R.T - 1 && o.Began - h.R.T <= ClipJoinMs && o.R.T > h.R.T);
            return key[0] == 'e' && g.Clip == "Attack" && stroke != null && StateIn(_host, key, h)?.F[0] == "Rush" && StateIn(_guest, key, g)?.F[0] == "Rush" && g.R.F.Length > LeftField
                && g.R.Num(LeftField) is > 0 and < 1; // it did turn
        }

        // One drawing on both screens, a little longer there for a slow frame: Wind Ball's Charge as it was let go (soak-coop-3p 2026-12-30_08-35-52, 1574.8 s: 24 ms).
        // Only for that picture: a flinch to the other side for one drawing is the fault that O404 repairs.
        private static bool OneDrawingOnBoth(string key, Shown h, Shown g) => key[0] == 'w' && g.Clip == "Charge" && h.GameMs == 0 && g.GameMs == 0 && h.R.T - h.Began <= LikeWithinMs && g.R.T - g.Began <= LikeWithinMs;

        // The host's enemy set out and turned in that frame, and the next frame of the host took 119 ms: the word of the turn went out after it (playthrough-lightning 2026-12-29_20-55-26, 95.5 s: 152 ms).
        // Or that frame had begun before the guest's enemy set out: 85 of its 115 ms lay after that, and the host's knight ran to the left with the picture to the right for all of it, since the game
        // mirrors it a frame after the turn (spells-lightning 2026-12-30_18-24-40, 17.4 s: 175 ms). So the whole of a frame counts that reaches into that time.
        // wrong: from this moment on, for so long.
        private bool TurnWaitedForTheHostsFrame(string key, Shown g, List<Shown> guest, long from, long wrong, double limit)
        {
            if (key[0] != 'e' || !guest.Exists(o => o != g && o.R.F[0] == g.R.F[0] && Math.Abs(o.Began - g.R.T) <= ClipJoinMs)) return false;
            double frame = Math.Max(_host.HeldUp(from, from + wrong), _host.LongestFrame(from, from + wrong));
            return frame >= LongMs && wrong - limit <= frame - UsualFrameMs;
        }

        // The recorder counts in the game's time which part of a picture was mirrored. The host's knight set out in a frame of 63 ms and was mirrored after it, as the game does; then a signature slowed
        // the time down. 12 % of 517 ms of the game are that frame, but of the 1761 ms that the picture was up they looked like 211 (moments-random 2026-12-31_01-53-58, 22.5 s; spells-lightning
        // 2026-12-30_16-01-41, 128.5 s: 96 ms in a frame of 98, taken for 183).
        // Only an enemy that looked to one side all along on the other screen, only if the frame in which its picture began is as long as that part, and was over before the time slowed down,
        // and if all that is known of it during the slow motion shows it to the side on which it stayed.
        private bool MirroredInTheFrameBeforeTheSlowMotion(string key, Shown h, Shown g)
        {
            const double Rounded = 0.005; // the part is written with two digits
            if (key[0] != 'e' || h.R.F.Length <= LeftField || g.R.F.Length <= LeftField) return false;
            double onHost = h.R.Num(LeftField), onGuest = g.R.Num(LeftField);
            bool hosts = onGuest is 0 or 1;
            if (hosts == onHost is 0 or 1) return false;
            var (one, game, slow) = hosts ? (h, _host, _slowHost.Value) : (g, _guest, _slowGuest.Value);
            double left = hosts ? onHost : onGuest;
            bool stayedLeft = left > Mostly;
            if (stayedLeft != ((hosts ? onGuest : onHost) == 1)) return false;
            double wrong = ((stayedLeft ? 1 - left : left) - Rounded) * one.GameMs;
            var slowed = slow.FindAll(s => s.From < one.R.T && s.From + s.Ms > one.Began);
            if (slowed.Count == 0) return false;
            long first = slowed.Min(s => s.From);
            // Its row comes in the frame after it, and that can be the one in which the picture began.
            if (!game.Feel("hitchMs").Exists(f => game.NotBefore(f.T, one.Began) && f.T - f.Num(1) <= one.Began && f.T < first && f.Num(1) >= wrong)) return false;
            var seen = Between(game.InOrder("ene", key[1..]), first, one.R.T).Where(r => r.F.Length > ClipField && Clip(r) == one.Clip).ToList();
            return seen.Count > 0 && seen.TrueForAll(r => Way(r) == (stayedLeft ? "left" : "right"));
        }
    }
}
