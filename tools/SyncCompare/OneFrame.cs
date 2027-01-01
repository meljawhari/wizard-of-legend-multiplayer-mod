using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What is on one screen only because something ended or went past within a frame or two there, and what a long frame moved.
    // All from playthrough-loop 2026-12-28_11-33-22, -earth 11-56-16 and -rush 12-14-04.
    internal sealed partial class Comparer
    {
        private const double OnTheEnemy = 3;

        // The host's enemy began an attack without a wind-up and was struck in the very next frame, before it did anything. A copy hears of the blow
        // later and had begun by then (loop, 541.5 s: a wind knight's shield, 16 ms on the host and 51 on the guests).
        private bool OfAStateCutAsItBegan(Rec what) =>
            _hostSpawns.Any(e => StateBefore(_guest.InOrder("est", e.Key), what, IsBlow) is >= 0 and var at && _guest.InOrder("est", e.Key)[at] is var copy && CutAsItBegan(e.Key, copy)
                && (StandsAt(_guest, e.Key, what.T, what.Num(1), what.Num(2)) || StandsNext(e.Key, what)))
            || OfACastCutAsItBegan(what);

        // The state that this belongs to. The word of the stop can be written in the same millisecond as what the copy did just before it, one line further down: a Flame Wolf struck, and the
        // word came that its wizard fell into a pit (moments-4 2026-12-31_21-23-26, 120.9 s). Then it belongs to the state before.
        private static int StateBefore(List<Rec> states, Rec what, Func<Rec, bool> stops)
        {
            int at = states.FindLastIndex(s => s.T <= what.T);
            while (at > 0 && states[at].T == what.T && states[at].Index > what.Index && stops(states[at])) at--;
            return at;
        }

        // The same for a wizard: a leap that a blow met 2 ms after it had begun on the host, and 34 ms after on the guest's own screen, with the whirl
        // that it makes in its second frame (moments-4 2026-12-29_01-40-28, 377.6 s).
        private bool OfACastCutAsItBegan(Rec what)
        {
            return _guest.Of("wst").Select(s => s.Key).Distinct().Any(slot =>
            {
                List<Rec> there = _host.InOrder("wst", slot), here = _guest.InOrder("wst", slot);
                int g = StateBefore(here, what, IsStruck);
                if (g < 0 || g + 1 >= here.Count || IsStruck(here[g]) || here[g].F[0] is "Idle" or "Run" || here[g + 1].T - here[g].T > SameStepMs) return false;
                int h = there.FindIndex(s => s.F[0] == here[g].F[0] && Math.Abs(s.T - here[g].T) <= SameStepMs);
                return h >= 0 && h + 1 < there.Count && IsStruck(there[h + 1]) && there[h + 1].F[0] == here[g + 1].F[0] && _host.AtMostAFrame(there[h].T, there[h + 1].T)
                    && what.T - here[g].T > there[h + 1].T - there[h].T
                    && PlaceAt(_guest.InOrder("wiz", slot), what.T) is var (x, y) && Math.Abs(what.Num(1) - x) <= OnTheEnemy && Math.Abs(what.Num(2) - y) <= OnTheEnemy;
            });
        }

        // The third swing of a Chaos Scythe rings (the game's ChaosScytheObject.EmitRing, from its picture). It struck on all screens, and on the host a blow met its wizard in that very frame: the
        // scythe swung there as the first two do, heard 50 ms after the strike and not 16, and without a ring. On the guests the word of the blow came a frame later, and it rang
        // (moments-random-versus 2026-12-30_11-42-09, 45.7 s, both guests; on one of them 0.7 s after the strike, as slow motion had begun). This sound only, one for each such strike, and only where the swing was.
        private const string ScytheCast = "UseChaosScytheBasic", ScytheCrackle = "ChaosLightningCrackle";

        private bool RangOnAfterTheHostsWasStopped(string name, Rec sound)
        {
            const int RingsWithinMs = 150, InSlowMotionMs = 1000;
            if (name != ScytheCrackle) return false;
            foreach (string slot in _guest.Of("wst").Select(s => s.Key).Distinct())
            {
                bool Its(Rec a) => a.F.Length > 3 && a.F[0] == "w" + slot && a.F[1] == ScytheCast;
                var swing = Between(_guest.InOrder("atk"), sound.T - InSlowMotionMs, sound.T).LastOrDefault(Its);
                if (swing == null || sound.T - swing.T > RingsWithinMs && !Between(_guest.InOrder("slow"), swing.T, swing.T + RingsWithinMs).Any(s => s.F[0] == "1") || Math.Abs(swing.Num(2) - sound.Num(1)) > AtItsFeet || Math.Abs(swing.Num(3) - sound.Num(2)) > AtItsFeet) continue;
                if (Between(_guest.InOrder("snd"), swing.T, sound.T).Any(s => s != sound && s.F[0] == name && Math.Abs(s.Num(1) - sound.Num(1)) <= AtItsFeet && Math.Abs(s.Num(2) - sound.Num(2)) <= AtItsFeet)) continue;
                var hosts = Between(_host.InOrder("atk"), swing.T - SameStepMs, swing.T + SameStepMs).Where(Its).OrderBy(a => Math.Abs(a.T - swing.T)).FirstOrDefault();
                if (hosts != null && _host.InOrder("wst", slot).Exists(s => IsStruck(s) && s.T >= hosts.T && _host.SameFrame(hosts.T, s.T))) return true;
            }
            return false;
        }

        // The game begins the picture of a hurt wizard anew as it freezes. The recorder writes that down only if the picture had come 2 % further. In the slow motion of a signature it had not,
        // if that began before the blow; on a guest it began one frame after it, and the picture was 8 % on (moments-random-versus 2026-12-30_11-42-09, 32.1 s: ice 348 ms after the blow on
        // both). Only if both froze, out of a blow, and the time of the other screen was slow from that blow on.
        private bool FrozeWithAPictureJustBegun(string slot, long began, bool onGuest, int withinMs)
        {
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            var ice = here.InOrder("wst", slot).Find(s => s.F[0] == "Frozen" && here.SameFrame(s.T, began));
            if (ice == null) return false;
            var states = there.InOrder("wst", slot);
            int froze = states.FindIndex(s => s.F[0] == "Frozen" && Math.Abs(s.T - ice.T) <= withinMs);
            if (froze < 1 || states[froze - 1] is not { } blow || blow.F[0] != "Hurt") return false;
            var slow = there.InOrder("slow").FindLast(s => s.T <= states[froze].T);
            return slow != null && slow.F[0] == "1" && (slow.T <= blow.T || there.SameFrame(slow.T, blow.T));
        }

        // The other way round, within one cast: the host's Earth Rebound had just leapt off when the blow came in that very frame; the guests' was struck before it
        // leapt (moments-versus 2026-12-29_03-12-04, 74.2 s: sound, dust and the leap's own attack). Only what is the wizard's (its attack bears its name, the rest is
        // where it stands), in the frame of the blow, and only if the guest's was struck then too, out of the same cast.
        private bool DueAsTheBlowCame(Rec what)
        {
            return _host.Of("wst").Select(s => s.Key).Distinct().Any(slot =>
            {
                List<Rec> there = _host.InOrder("wst", slot), here = _guest.InOrder("wst", slot);
                int h = there.FindIndex(s => s.T >= what.T);
                if (h < 1 || !IsStruck(there[h]) || !_host.NotAfter(there[h].T, what.T) || IsStruck(there[h - 1]) || there[h - 1].F[0] is "Idle" or "Run") return false;
                int g = here.FindIndex(s => s.F[0] == there[h].F[0] && Math.Abs(s.T - there[h].T) <= SameStepMs);
                if (g < 1 || here[g - 1].F[0] != there[h - 1].F[0]) return false;
                return what.Kind == "atk" ? what.F[1] == "Player" + slot
                    : PlaceAt(_host.InOrder("wiz", slot), what.T) is var (x, y) && Math.Abs(what.Num(1) - x) <= AtItsFeet && Math.Abs(what.Num(2) - y) <= AtItsFeet;
            });
        }

        // A leap is thrown twice: up, and down as it begins to fall. The host's wizard had begun to fall when it froze; the guest's copy had leapt off 42 ms later than the host's and was still rising
        // (moments-random-versus 2026-12-30_20-41-03, 192.3 s: 65 ms of rising there, and here the ice after 66, before that frame was looked at). Only if both leapt off in the same cast and the
        // same blow met both, and the guest's rose no longer than the host's had, but for a frame. The strike as it lands is another row, and is told as ever.
        private bool FallOfALeapThatTheBlowMetRising(Rec fall)
        {
            const string Leaps = "Player";
            const int RisesMs = 500;
            if (fall.F[0] != "-" || !fall.F[1].StartsWith(Leaps, StringComparison.Ordinal)) return false;
            string slot = fall.F[1][Leaps.Length..];
            bool Its(Rec r) => r.F[0] == "-" && r.F[1] == fall.F[1];
            List<Rec> there = _host.InOrder("wst", slot), here = _guest.InOrder("wst", slot);
            int h = there.FindIndex(s => s.T >= fall.T), g = h < 1 ? -1 : here.FindIndex(s => s.F[0] == there[h].F[0] && Math.Abs(s.T - there[h].T) <= SameStepMs);
            if (g < 1 || !IsStruck(there[h]) || here[g - 1].F[0] != there[h - 1].F[0]) return false;
            var up = Between(_host.InOrder("atk"), fall.T - RisesMs, fall.T - 1).LastOrDefault(Its);
            var copys = Between(_guest.InOrder("atk"), here[g].T - RisesMs, here[g].T).LastOrDefault(Its);
            return up != null && copys != null && LeaptOff(_host, up) && LeaptOff(_guest, copys) && Math.Abs(copys.T - up.T) <= SameStepMs
                && (here[g].T - copys.T <= fall.T - up.T || _guest.AtMostAFrame(copys.T + fall.T - up.T, here[g].T));

            static bool LeaptOff(Recording game, Rec row) => game.OfItsFrame(game.InOrder("snd"), row.T).Any(s => s.F[0] == "StandardJump" && Math.Abs(s.Num(1) - row.Num(2)) <= AtItsFeet && Math.Abs(s.Num(2) - row.Num(3)) <= AtItsFeet);
        }

        private const double AtItsFeet = 1;
        private static bool IsStruck(Rec s) => s.F[0] is "Hurt" or "Frozen" or "Dead" or "Fall";

        /// <param name="copy">The guest's state.</param>
        private bool CutAsItBegan(string id, Rec copy)
        {
            if (IsBlow(copy)) return false;
            List<Rec> there = _host.InOrder("est", id), here = _guest.InOrder("est", id);
            int h = there.FindIndex(s => s.F[0] == copy.F[0] && Math.Abs(s.T - copy.T) <= SameStepMs), g = here.IndexOf(copy);
            return h >= 0 && h + 1 < there.Count && IsBlow(there[h + 1]) && _host.AtMostAFrame(there[h].T, there[h + 1].T)
                && g + 1 < here.Count && IsBlow(here[g + 1]) && here[g + 1].T - copy.T <= SameStepMs;
        }

        // A state that takes it elsewhere: the last sample is from before the jump. A summoner woke, jumped and was struck 14 ms later on the host, 47 ms later on the
        // guests, who heard the jump (playthrough-rush 2026-12-29_20-21-10, 357.2 s: ChaosBeamStart 8.5 units from the last sample, and where the next one is).
        private bool StandsNext(string id, Rec what) => _guest.InOrder("ene", id).Find(p => p.T > what.T) is { } next && next.T - what.T <= SameStepMs
            && Math.Abs(next.Num(0) - what.Num(1)) <= AtItsFeet && Math.Abs(next.Num(1) - what.Num(2)) <= AtItsFeet;

        private static bool StandsAt(Recording game, string id, long t, double x, double y) => game.InOrder("ene", id).LastOrDefault(p => p.T <= t) is { } at
            && Math.Abs(at.Num(0) - x) <= OnTheEnemy && Math.Abs(at.Num(1) - y) <= OnTheEnemy;

        // The sound of a body in the last moment before its death. No guest hears of that before the death (loop, 1222.2 s: the test killed all, 17 ms later;
        // earth 2026-12-28_13-09-36, 78.2 s: the stars of one that fell 14 ms later;
        // playthrough-air 2026-12-28_13-56-11, 478.7 s: all orbs of a super summoner died with it, and with the last its armor).
        private bool OfOneThatDiedAtOnce(Rec sound)
        {
            const int SendMs = 50, SameDeathMs = 500;
            return sound.F[0] is "Frozen" or "StunEffect" or "ArmorDissipateEffect" && _hostSpawns.Any(e => _host.InOrder("est", e.Key).Find(s => s.F[0] == "Dead" && s.T >= sound.T) is { } dead && dead.T - sound.T <= SendMs
                && StandsAt(_host, e.Key, sound.T, sound.Num(1), sound.Num(2))
                && _guest.InOrder("est", e.Key).Any(s => s.F[0] == "Dead" && Math.Abs(s.T - dead.T) <= SameDeathMs));
        }

        // The ice of a frost archer or mage is ready with this sound, and a blow broke it in the next moment. The guests' was not ready yet when they heard of the
        // blow: they are a little behind, and the blow is shown at once (playthrough 2026-12-28_12-19-09, 156.2 s: 15 ms; loop 2026-12-28_12-45-02, 1227.2 s: 32 ms).
        private bool IceReadyAsItsMakerWasStruck(Rec sound)
        {
            const int TwoFramesMs = 35;
            const double Beside = 1.5;
            if (sound.F[0] != "Frozen") return false;
            return _hostSpawns.Any(e =>
            {
                if (Attacked(_host, e.Key, sound.T, TwoFramesMs) is not { } here || Attacked(_guest, e.Key, sound.T, SameStepMs) is not { } there) return false;
                return here.Attack.F[0] == there.Attack.F[0] && Math.Abs(here.Attack.T - there.Attack.T) <= SameStepMs && there.Blow.T - there.Attack.T < sound.T - here.Attack.T
                    && _host.InOrder("ene", e.Key).LastOrDefault(p => p.T <= sound.T) is { } at && Math.Abs(at.Num(0) - sound.Num(1)) <= Beside && Math.Abs(at.Num(1) - sound.Num(2)) <= Beside;
            });

            // The attack that a blow ended soon after that moment.
            static (Rec Attack, Rec Blow)? Attacked(Recording game, string id, long at, int withinMs)
            {
                var states = game.InOrder("est", id);
                int blow = states.FindIndex(s => s.T >= at && IsBlow(s));
                return blow > 0 && states[blow].T - at <= withinMs && !IsBlow(states[blow - 1]) && states[blow - 1].T <= at ? (states[blow - 1], states[blow]) : null;
            }
        }

        // A ball of poison burst on a crate and broke it. The guests hear of the broken crate at once, before their ball is there, and it flies on (loop 2026-12-28_12-45-02,
        // 1860.2 s). They hear the wood instead.
        private bool OnWoodThatItBroke(Rec sound)
        {
            const double Beside = 1.1, SamePlace = 0.1;
            return sound.F[0] == "ImpactPoison" && _host.OfItsFrame(_host.InOrder("snd"), sound.T)
                .Any(h => h.F[0] == "WoodBreak" && Math.Abs(h.Num(1) - sound.Num(1)) <= Beside && Math.Abs(h.Num(2) - sound.Num(2)) <= Beside
                    && Between(_guest.InOrder("snd"), h.T - SameStepMs, h.T + SameStepMs)
                        .Any(g => g.F[0] == "WoodBreak" && Math.Abs(g.Num(1) - h.Num(1)) <= SamePlace && Math.Abs(g.Num(2) - h.Num(2)) <= SamePlace));
        }

        // Icicles break with a picture of their own name (playthrough 2026-12-29_20-57-30, 315.4 s).
        private static bool IsPiece(string effect) => effect.EndsWith("DebrisEmitter", StringComparison.Ordinal) || effect.EndsWith("BreakEffect", StringComparison.Ordinal);

        // Several arcs fly one after the other, each on a bent way. The first grazed a thing on one screen and just missed it on the other, where the next one broke it: the noise is at one
        // place on both, and each blast lies before that thing, 1.4 and 2.0 units away to two sides. Of a single arc the blast has to be at one place (playthrough 2026-12-29_20-57-30, 107.0 s).
        private bool BothBeforeOneThingThatTheyStruck(Rec h, Rec g)
        {
            const double Before = 2.1, SamePlace = 0.1;
            const int FliesMs = 750;
            if (h.F[0] != "FireExplosion" || !SeveralFly(_host, h.T) || !SeveralFly(_guest, g.T)) return false;
            var there = Struck(_guest, g);
            return Struck(_host, h).Any(a => there.Any(b => Far(a, b) <= SamePlace));

            static bool SeveralFly(Recording on, long t) => Between(on.InOrder("prj"), t - FliesMs, t).Count(p => p.F[1] == "FireArc") > 1;
            static List<Rec> Struck(Recording on, Rec blast) => on.OfItsFrame(on.InOrder("snd"), blast.T).Where(s => s.F[0] == "ImpactFire" && Far(s, blast) <= Before).ToList();
            static double Far(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(1) - b.Num(1), 2) + Math.Pow(a.Num(2) - b.Num(2), 2));
        }

        // An arc of fire flies on through whom it touches and bursts there, by the touches of each screen. Enemies stand some tenths of a unit elsewhere and arcs come five in a second: a
        // burst at one enemy that the guest's arc just missed was paired with the guest's at another one, 3.6 to 8.7 units off (playthrough-loop 2026-12-30_14-56-02, 838.3, 1705.4 and
        // 1865.5 s). Only bursts in the middle of a flight, each at an enemy that this arc's wizard struck in that frame, and not the same one: a burst at the same enemy has to be at one place. The
        // arc has to be on the other screen too. Where one ends is said by FireArcEnd, and that burst is judged as before. How many there are is judged with all of them (HowMany).
        // At one enemy they are of two touches too if they are of two arcs of that wizard: 100 ms apart they went through the same mage, and the burst of the host's second one was paired with
        // that of the guest's first (playthrough 2026-12-30_17-44-28, 756.7 s, 1.8 units). Which arc it was is told by how far each had flown by then.
        private bool BurstsOfArcsAtTwoEnemies(Rec h, Rec g)
        {
            const int FliesMs = 1500, TogetherMs = 150;
            const double AtIt = 0.1, Body = 2.5, SameStart = 1;
            if (h.F[0] != "FireExplosion" || g.F[0] != h.F[0]) return false;
            var here = Struck(_host, h, _guest);
            var there = Struck(_guest, g, _host);
            return here.Length > 0 && there.Length > 0 && (here[0].Who != there[0].Who || here.Any(a => there.Any(b => a.By == b.By && OfTwoArcs(a.By))));

            bool OfTwoArcs(string wizard) => ArcByItsFlight(_host, h, wizard) is { } a && ArcByItsFlight(_guest, g, wizard) is { } b
                ? Same(a, _guest) is { } there && there != b && Same(b, _host) is { } here && here != a : OfTwoThrows(h, g, wizard);

            static Rec? Same(Rec arc, Recording other) => Between(other.InOrder("prj"), arc.T - TogetherMs, arc.T + TogetherMs)
                .Where(o => o.F[1] == arc.F[1] && o.F[0] == arc.F[0] && Far(o, 2, arc, 2) <= SameStart).OrderBy(o => Math.Abs(o.T - arc.T)).FirstOrDefault();

            // Several arcs may strike in one frame: the nearest of those struck is the one that this blast is at (four in one frame at 1705.184 s, the next one 2.4 units away).
            (string Who, string By)[] Struck(Recording on, Rec blast, Recording other)
            {
                if (on.OfItsFrame(on.InOrder("snd"), blast.T).Any(s => s.F[0] == "FireArcEnd" && Far(s, 1, blast, 1) <= AtIt)) return new (string, string)[0];
                var all = on.OfItsFrame(on.InOrder("hit"), blast.T).Where(r => r.Key.StartsWith('e') && Flies(on, r.F[2], blast.T, other))
                    .Select(r => (Who: r.Key, By: r.F[2], Body: on.InOrder("ene", r.Key[1..]).FindLast(e => e.T <= blast.T)))
                    .Where(r => r.Body != null && Far(r.Body, 0, blast, 1) <= Body).OrderBy(r => Far(r.Body!, 0, blast, 1)).ToList();
                return all.Where(r => r.Who == all[0].Who).Select(r => (r.Who, r.By)).ToArray();
            }

            static bool Flies(Recording on, string wizard, long t, Recording other) => Between(on.InOrder("prj"), t - FliesMs, t).Any(a => a.F[1] == "FireArc" && a.F[0] == wizard
                && !(EndOf(on, a) is { } end && end.T < t)
                && Between(other.InOrder("prj"), a.T - TogetherMs, a.T + TogetherMs).Any(o => o.F[1] == a.F[1] && o.F[0] == a.F[0] && Far(o, 2, a, 2) <= SameStart));
            static double Far(Rec a, int i, Rec b, int j) => Math.Sqrt(Math.Pow(a.Num(i) - b.Num(j), 2) + Math.Pow(a.Num(i + 1) - b.Num(j + 1), 2));
        }

        // Which of a wizard's arcs of fire this blast is of: told by how far each had flown by then. Null if it is of none, or if two would do.
        private static Rec? ArcByItsFlight(Recording on, Rec blast, string wizard)
        {
            const int FliesMs = 1500;
            const double OffItsWay = 0.75, Clearly = 0.5;
            var arcs = Between(on.InOrder("prj"), blast.T - FliesMs, blast.T).Where(a => a.F[1] == "FireArc" && a.F[0] == wizard)
                .Select(a => (Arc: a, End: EndOf(on, a))).Where(a => a.End != null && a.End.T >= blast.T && a.End.T > a.Arc.T)
                .Select(a => (a.Arc, Off: Math.Abs(Far(a.Arc, 2, blast, 1) - Far(a.Arc, 2, a.End!, 0) * (blast.T - a.Arc.T) / (a.End!.T - a.Arc.T)))).OrderBy(a => a.Off).ToList();
            return arcs.Count > 0 && arcs[0].Off <= OffItsWay && (arcs.Count == 1 || arcs[1].Off - arcs[0].Off >= Clearly) ? arcs[0].Arc : null;

            static double Far(Rec a, int i, Rec b, int j) => Math.Sqrt(Math.Pow(a.Num(i) - b.Num(j), 2) + Math.Pow(a.Num(i + 1) - b.Num(j + 1), 2));
        }

        // A throw can be of two arcs, side by side: then two would do for each blast, and nothing was said, though the host's was of the third throw and the guest's of the fifth (moments-random-fight
        // 2026-12-31_20-08-52, 110.9 s, 2.3 units). The slow motion of a signature began after both blasts and made the rest of those flights longer, so that how far one had flown by then is told by
        // its usual speed. Which arc is which is told by its place in the volley, that has to have as many arcs on both screens, each begun near the same place. If one arc would do for both blasts, it stays red.
        private bool OfTwoThrows(Rec h, Rec g, string wizard)
        {
            const double SameStart = 1;
            List<Rec> volleyHere = VolleyBefore(_host, h, wizard), volleyThere = VolleyBefore(_guest, g, wizard);
            if (volleyHere.Count == 0 || volleyHere.Count != volleyThere.Count) return false;
            for (int i = 0; i < volleyHere.Count; i++) if (Far(volleyHere[i], 2, volleyThere[i], 2) > SameStart) return false;
            // On one screen the slow motion can have caught every arc of the volley (there on the host): then the other one says how fast they fly.
            if ((UsualSpeed(_host, _slowHost.Value, h, wizard) ?? UsualSpeed(_guest, _slowGuest.Value, g, wizard)) is not { } speedHere) return false;
            double speedThere = UsualSpeed(_guest, _slowGuest.Value, g, wizard) ?? speedHere;
            List<int> here = WouldDo(_host, _slowHost.Value, h, volleyHere, speedHere), there = WouldDo(_guest, _slowGuest.Value, g, volleyThere, speedThere);
            return here.Count > 0 && there.Count > 0 && !here.Intersect(there).Any();

            // All the arcs that this wizard threw one after the other, around this blast.
            static List<Rec> VolleyBefore(Recording on, Rec blast, string wizard)
            {
                const int FliesMs = 1500, NextWithinMs = 250;
                var arcs = on.InOrder("prj").Where(a => a.F[1] == "FireArc" && a.F[0] == wizard).ToList();
                int last = arcs.FindLastIndex(a => a.T <= blast.T && blast.T - a.T <= FliesMs), first = last;
                if (last < 0) return new List<Rec>();
                while (first > 0 && arcs[first].T - arcs[first - 1].T <= NextWithinMs) first--;
                while (last + 1 < arcs.Count && arcs[last + 1].T - arcs[last].T <= NextWithinMs) last++;
                return arcs.GetRange(first, last - first + 1);
            }

            // Which of them have flown as far by then as the blast is from where they began. One that a slow motion held up on its way there has flown less, and nobody knows how much: it would do if it can have come so far.
            static List<int> WouldDo(Recording on, List<(long From, long Ms)> slow, Rec blast, List<Rec> volley, double speed)
            {
                const double OffItsWay = 0.75;
                return Enumerable.Range(0, volley.Count).Where(i => volley[i].T < blast.T && EndOf(on, volley[i]) is { } end && end.T >= blast.T
                    && speed * (blast.T - volley[i].T) - Far(volley[i], 2, blast, 1) is var further && further >= -OffItsWay
                    && (further <= OffItsWay || slow.Any(s => s.From <= blast.T && s.From + s.Ms >= volley[i].T))).ToList();
            }

            // In units a millisecond: of the wizard's arc next to this blast whose flight no slow motion touched.
            static double? UsualSpeed(Recording on, List<(long From, long Ms)> slow, Rec blast, string wizard) => on.InOrder("prj")
                .Where(a => a.F[1] == "FireArc" && a.F[0] == wizard).OrderBy(a => Math.Abs(a.T - blast.T)).Select(a => (Arc: a, End: EndOf(on, a)))
                .Where(a => a.End != null && a.End.T > a.Arc.T && !slow.Any(s => s.From <= a.End.T && s.From + s.Ms >= a.Arc.T))
                .Select(a => (double?)(Far(a.Arc, 2, a.End!, 0) / (a.End!.T - a.Arc.T))).FirstOrDefault();

            static double Far(Rec a, int i, Rec b, int j) => Math.Sqrt(Math.Pow(a.Num(i) - b.Num(j), 2) + Math.Pow(a.Num(i + 1) - b.Num(j + 1), 2));
        }

        // An arc of fire also ends at what it meets: a wall, a shot of an enemy, a blow. Each screen's arc by its own touches, and some 0.5 % of them ended at an enemy on one screen and flew
        // on past it on the other. Then two blasts are left over, of two arcs, and were paired: at the earth boss that of the host's arc of slot 2 at the end of its way with that of the
        // guest's own at the end of its way, 10.3 units, for each had ended at the boss on the other screen (playthrough-loop 2026-12-29_21-47-35, 1992.8 s). The two have to be of two arcs that
        // both screens have, and wherever one of them ended sooner than on the other screen there has to be somebody to meet, an enemy's shot that ended with it, or the floor that a slam cracks there. One of the two may
        // also be the burst at a touch of an arc that flies on. The rest stays red.
        private bool EndsOfTwoArcsThatMetSomebody(Rec h, Rec g)
        {
            const int FliesMs = 1500, TogetherMs = 60, SameFrameMs = 25, AsLongMs = 60;
            const double AtItsEnd = 1.3, SameStart = 2 /* a blow of the boss pushed the wizards: 1.7 */, SameEnd = 1.5, Meets = 3, BesideItsWay = 0.5;
            if (h.F[0] != g.F[0] || h.F[0] != "FireExplosion" && h.F[0] != "SmokeEmitter") return false;
            Rec? endsHere = EndedAt(_host, h), endsThere = EndedAt(_guest, g);
            if (endsHere == null && endsThere == null) return false; // BurstsOfArcsAtTwoEnemies
            return (endsHere ?? BurstAtATouch(_host, h)) is { } a && (endsThere ?? BurstAtATouch(_guest, g)) is { } b && Same(a, _host, _guest) is { } alsoA && Same(b, _guest, _host) is { } alsoB && alsoA != b && alsoB != a
                && (endsHere == null || SoonerForAReason(_host, a, _guest, alsoA)) && (endsThere == null || SoonerForAReason(_host, alsoB, _guest, b));

            static Rec? EndedAt(Recording on, Rec blast) => Between(on.InOrder("prj"), blast.T - FliesMs, blast.T)
                .Where(a => a.F[1] == "FireArc" && a.F[0].StartsWith('w') && EndOf(on, a) is { } end && Math.Abs(end.T - blast.T) <= SameFrameMs && Far(end, 0, blast, 1) <= AtItsEnd)
                .OrderBy(a => Far(EndOf(on, a)!, 0, blast, 1)).FirstOrDefault();

            // Or it flew on: then it burst at somebody whom that wizard struck in this frame.
            static Rec? BurstAtATouch(Recording on, Rec blast) => blast.F[0] != "FireExplosion" ? null : on.OfItsFrame(on.InOrder("hit"), blast.T)
                .Where(r => r.Key.StartsWith('e') && on.InOrder("ene", r.Key[1..]).FindLast(e => e.T <= blast.T) is { } body && Far(body, 0, blast, 1) <= Meets)
                .Select(r => ArcByItsFlight(on, blast, r.F[2])).FirstOrDefault(arc => arc != null) ?? BurstAtTheSlam(on, blast);

            // Or a slam running through the floor met it there, and it was over two frames later (1992.0 s of that run, 5.7 units). Then no blow names the wizard: only one of them may have an arc on this very way.
            static Rec? BurstAtTheSlam(Recording on, Rec blast)
            {
                if (!on.OfItsFrame(on.InOrder("cos"), blast.T).Any(c => c.F[0] == "FloorCrackEmitter" && Far(c, 1, blast, 1) <= SameEnd)) return null;
                var arcs = Between(on.InOrder("prj"), blast.T - FliesMs, blast.T).Where(a => a.F[1] == "FireArc" && a.F[0].StartsWith('w')).Select(a => a.F[0]).Distinct()
                    .Select(w => ArcByItsFlight(on, blast, w)).Where(a => a != null && EndOf(on, a) is { } end && BesideTheWay(a, end, blast) <= BesideItsWay).ToList();
                return arcs.Count == 1 ? arcs[0] : null;
            }

            static double BesideTheWay(Rec arc, Rec end, Rec blast)
            {
                double x = end.Num(0) - arc.Num(2), y = end.Num(1) - arc.Num(3), length = Math.Sqrt(x * x + y * y);
                return length < 0.1 ? double.MaxValue : Math.Abs(x * (blast.Num(2) - arc.Num(3)) - y * (blast.Num(1) - arc.Num(2))) / length;
            }

            // Two of one wizard can begin in one frame, some tenths of a unit apart: the nearest one, and it has to be so from both sides.
            static Rec? Same(Rec arc, Recording its, Recording other) => Nearest(arc, other) is { } there && Nearest(there, its) == arc ? there : null;

            static Rec? Nearest(Rec arc, Recording on) => Between(on.InOrder("prj"), arc.T - TogetherMs, arc.T + TogetherMs)
                .Where(o => o.F[1] == arc.F[1] && o.F[0] == arc.F[0] && Far(o, 2, arc, 2) <= SameStart).OrderBy(o => Far(o, 2, arc, 2) + Math.Abs(o.T - arc.T) / 200.0).FirstOrDefault();

            static bool SoonerForAReason(Recording host, Rec hosts, Recording guest, Rec guests)
            {
                if (EndOf(host, hosts) is not { } there || EndOf(guest, guests) is not { } here) return false;
                long longer = (here.T - guests.T) - (there.T - hosts.T);
                if (Math.Abs(longer) <= AsLongMs && Far(there, 0, here, 0) <= SameEnd) return true;
                return longer > 0 ? MetSomebody(host, there) : MetSomebody(guest, here);
            }

            static bool MetSomebody(Recording on, Rec end) =>
                Between(on.InOrder("ene"), end.T - FliesMs, end.T).GroupBy(e => e.Key).Any(one => Far(one.Last(), 0, end, 0) <= Meets)
                || Between(on.InOrder("went"), end.T - SameFrameMs, end.T + SameFrameMs).Any(w => w != end && w.Key.StartsWith('p') && Far(w, 0, end, 0) <= SameEnd
                    && on.InOrder("prj", w.Key[1..]).FindLast(p => p.T <= w.T) is { } shot && shot.F[0].StartsWith('e'))
                || Between(on.InOrder("cos"), end.T - SameFrameMs, end.T + SameFrameMs).Any(c => c.F[0] == "FloorCrackEmitter" && Far(c, 1, end, 0) <= AtItsEnd); // the boss's slam runs through the floor, 4 units and more

            static double Far(Rec a, int i, Rec b, int j) => Math.Sqrt(Math.Pow(a.Num(i) - b.Num(j), 2) + Math.Pow(a.Num(i + 1) - b.Num(j + 1), 2));
        }

        // An arc of fire flies on through what it breaks, with a small blast before it. A guest hears of the broken thing from the host, often a frame before its own arc is
        // there, and that arc then touches nothing: spark, noise and pieces are the same on both screens, and the blast is on one. Two such, at things ten units
        // apart, were taken for one at the wrong place (playthrough-rush 2026-12-28_23-57-28, 311.5 s).
        private bool BeforeAThingThatBrokeOnBoth(Rec blast, Recording game)
        {
            const int NewsMs = 100;
            const double Before = 2.1, OnIt = 0.8, SamePlace = 0.1;
            var other = game == _host ? _guest : _host;
            if (blast.F[0] != "FireExplosion") return false;
            return Broken(game, blast.T - NewsMs, blast.T + NewsMs).Any(b => game.SameFrame(b.T, blast.T) && Far(blast, 1, b, 1) <= Before
                && Broken(other, b.T - NewsMs, b.T + NewsMs).Any(o => Far(b, 1, o, 1) <= SamePlace
                    && !other.OfItsFrame(other.InOrder("cos"), o.T).Any(c => c.F[0] == blast.F[0] && Far(c, 1, o, 1) <= Before)));

            IEnumerable<Rec> Broken(Recording on, long from, long to) => Between(on.InOrder("snd"), from, to).Where(s => s.F[0] == "ImpactFire"
                && on.OfItsFrame(on.InOrder("cos"), s.T).Any(c => IsPiece(c.F[0]) && Far(c, 1, s, 1) <= OnIt));
            static double Far(Rec a, int i, Rec b, int j) => Math.Sqrt(Math.Pow(a.Num(i) - b.Num(j), 2) + Math.Pow(a.Num(i + 1) - b.Num(j + 1), 2));
        }

        // The bars of a room fall as it is cleared. They fell on the guest 35 ms after the host's, just as an arc of fire was there: it ended at them, and the host's flew on through the
        // gap, 2.1 units (playthrough 2026-12-29_20-57-30, 375.7 s). By the moment of the bars: that very piece had broken on the other screen before its shot
        // ended, and here it broke later than there: in the frame of the blast, or after it (the third player's screen, 41 ms).
        private bool EndedAtWhatWasGoneOnTheOther(Rec h, Rec g)
        {
            const double OnIt = 0.8, SamePlace = 0.1;
            if (h.F[0] != "FireExplosion" && h.F[0] != "HitSparkEmitter" && h.F[0] != "SmokeEmitter") return false;
            return Ended(_guest, g, _host, h) || Ended(_host, h, _guest, g);

            static bool Ended(Recording at, Rec blast, Recording gone, Rec its) => at.OfItsFrame(at.InOrder("cos"), blast.T).Concat(Between(at.InOrder("cos"), blast.T, blast.T + LongestTripMs)).Any(p => p.F[0].EndsWith("DebrisEmitter", StringComparison.Ordinal)
                && Far(p, blast) <= OnIt && Between(gone.InOrder("cos"), p.T - LongestTripMs, Math.Min(p.T, its.T)).Any(o => o.F[0] == p.F[0] && Far(o, p) <= SamePlace && !gone.SameFrame(o.T, its.T)));
            static double Far(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(1) - b.Num(1), 2) + Math.Pow(a.Num(2) - b.Num(2), 2));
        }

        // The test puts wizards elsewhere at once, and says so (kind "apart", "wizard"). A blow that falls right after that shows where the wizard was put on the host. The guest hears of the
        // blow at once, and of the new place with the next state some frames later: there it shows on the same wizard, which still stands where it was (ground-aims 2026-12-31_22-10-11,
        // 200.6 s: put 15 ms before a barrage struck both, 4.4 and 4.8 units). Only the same blows by their numbers, each mark on its own wizard, and none that is there already.
        private bool OfABlowAtAWizardJustPut(Rec h, Rec g)
        {
            const int JustPutMs = 50;
            const double OnIt = 1.1, Chest = 0.85, Elsewhere = 1;
            if (h.F[0] != g.F[0] || h.F[0] != "HitSparkEmitter" && !h.F[0].EndsWith("HitEffect", StringComparison.Ordinal)) return false;
            var puts = Between(_host.InOrder("apart"), h.T - JustPutMs, h.T).Where(put => put.Key == "wizard" && put.F.Length > 5).ToList();
            return puts.Exists(put => BothHear(put) && On(h, put.Num(4), put.Num(5)))
                && puts.Exists(put => BothHear(put) && Stands(put) is { } at && On(g, at.Num(0), at.Num(1)) && Far(at.Num(0), at.Num(1), put.Num(4), put.Num(5)) > Elsewhere);

            bool BothHear(Rec put) => _host.OfItsFrame(_host.InOrder("blow", put.F[0]), h.T).Any(b => _guest.OfItsFrame(_guest.InOrder("blow", put.F[0]), g.T).Any(o => o.F[0] == b.F[0]));
            Rec? Stands(Rec put) => _guest.OfItsFrame(_guest.InOrder("wiz", put.F[0]), g.T).FirstOrDefault();
            static bool On(Rec mark, double x, double y) => Far(mark.Num(1), mark.Num(2), x, y + Chest) <= OnIt;
            static double Far(double x, double y, double toX, double toY) => Math.Sqrt((x - toX) * (x - toX) + (y - toY) * (y - toY));
        }

        // The circle of an attack that a blow ended after one or two frames. A guest that has not begun it when it hears of the blow leaves it out: it would come and
        // go in the same moment (loop 2026-12-28_12-45-02, 881.4 and 1250.8 s: 16 and 33 ms on the host).
        private bool OfAnAttackOfAFrame(Rec circle)
        {
            const int TwoFramesMs = 35;
            return circle.F[1] == "CastingCircle" && _hostSpawns.Any(e =>
            {
                var states = _host.InOrder("est", e.Key);
                int i = states.FindIndex(s => !IsBlow(s) && s.T <= circle.T && _host.SameFrame(s.T, circle.T));
                return i >= 0 && i + 1 < states.Count && IsBlow(states[i + 1]) && states[i + 1].T - states[i].T <= TwoFramesMs
                    && !_guest.InOrder("est", e.Key).Any(s => s.F[0] == states[i].F[0] && Math.Abs(s.T - circle.T) <= SameStepMs);
            });
        }

        // The arrows of a wind spirit come every tenth of a second, and a blow ended them on the host just as the next were due. A guest hears of a blow a moment after
        // it, and its copy had just shot them (loop 2026-12-28_12-45-02, 591.2 s: 2 ms before). Damage is the host's alone.
        private bool ShotAsItsMakerWasStruck(Rec arrow)
        {
            const string Arrows = "WindZoneAttack";
            const double Around = 1.6;
            if (arrow.F[1] != Arrows) return false;
            return _hostSpawns.Any(e =>
            {
                List<Rec> here = _host.InOrder("est", e.Key), there = _guest.InOrder("est", e.Key);
                int g = there.FindIndex(s => s.T >= arrow.T), h = g < 0 ? -1 : here.FindIndex(s => IsBlow(s) && Math.Abs(s.T - there[g].T) <= SameStepMs);
                return g > 0 && h > 0 && IsBlow(there[g]) && _guest.AtMostAFrame(arrow.T, there[g].T) && there[g - 1].F[0] == "Attack" && here[h - 1].F[0] == "Attack"
                    && _guest.InOrder("ene", e.Key).LastOrDefault(p => p.T <= arrow.T) is { } at && Math.Abs(at.Num(0) - arrow.Num(2)) <= Around && Math.Abs(at.Num(1) - arrow.Num(3)) <= Around;
            });
        }

        // Frozen and struck out of it in the same frame, by two wizards (loop, 1180.9 s: 1 ms). Ice that stood for longer is shown on the guest too, for as long (EnemyRecovers.StandInIce).
        private bool IceWithinAFrame(Rec ice)
        {
            return ice.F[0] == "FrozenOverlay" && _hostSpawns.Any(e =>
            {
                var states = _host.InOrder("est", e.Key);
                int i = states.FindIndex(s => s.F[0] == "Frozen" && _host.SameFrame(s.T, ice.T));
                return i >= 0 && i + 1 < states.Count && states[i + 1].F[0] != "Frozen" && _host.SameFrame(states[i].T, states[i + 1].T);
            });
        }

        // A wind knight whirls up some air in the first step of the wind-up of its slash (WindKnightWindSlashState.WindupUpdate). One that dodged a blow a frame after it had begun
        // was shown on the guest for that frame too, but with no step in it, as the dodge was there already (last-shots 2026-12-29_01-26-37, 800.0 s, 9 of 12).
        private bool TwirlOfAFrame(Rec twirl)
        {
            const string Slash = "WindKnightWindSlash";
            const int FrameMs = 25, ToldMs = 500;
            if (twirl.F[0] != "WindTwirlEffect") return false;
            return _hostSpawns.Any(e =>
            {
                List<Rec> here = _host.InOrder("est", e.Key), there = _guest.InOrder("est", e.Key);
                int h = here.FindLastIndex(s => s.F[0] == Slash && s.T <= twirl.T); // the dodge can stand at the same millisecond
                return h >= 0 && Brief(here, h) && here[h + 1].T >= twirl.T && Enumerable.Range(0, there.Count).Any(g => Math.Abs(there[g].T - here[h].T) <= ToldMs && Brief(there, g));
            });

            static bool Brief(List<Rec> states, int i) => states[i].F[0] == Slash && i + 1 < states.Count && states[i + 1].T - states[i].T <= FrameMs;
        }

        // The same with a guest that had a step in it after all. last-shots holds the copy's state back (kind "held"), and by then the copy has run on to where the host's dodge had
        // taken it: the twirl was at its hand on both screens, 1.8 units apart (last-shots 2026-12-29_04-05-04, 820.2 s). Only for the knight that the test names.
        private bool TwirlOfASlashThatTheTestHeld(Rec h, Rec g, int place)
        {
            const string Slash = "WindKnightWindSlash";
            const int FrameMs = 25, LongestHoldMs = 500;
            const double Hand = 3;
            if (h.F[0] != "WindTwirlEffect" || g.F[0] != h.F[0] || g.T <= h.T || g.T - h.T > LongestHoldMs) return false;
            return _guest.Of("held").Exists(x =>
            {
                if (x.F[0] != Slash || x.T < h.T - FrameMs || x.T > g.T) return false;
                List<Rec> here = _host.InOrder("est", x.Key), there = _guest.InOrder("est", x.Key);
                int i = here.FindLastIndex(s => s.F[0] == Slash && s.T <= h.T), shown = there.FindLastIndex(s => s.F[0] == Slash && s.T <= g.T);
                return i >= 0 && i + 1 < here.Count && here[i + 1].T - here[i].T <= FrameMs && here[i + 1].T >= h.T && shown >= 0 && there[shown].T >= x.T
                    && AtHand(_host, x.Key, h) && AtHand(_guest, x.Key, g);
            });

            bool AtHand(Recording game, string knight, Rec twirl) =>
                PlaceAt(game.InOrder("ene", knight), twirl.T) is { } at && Math.Sqrt(Math.Pow(at.X - twirl.Num(place), 2) + Math.Pow(at.Y - twirl.Num(place + 1), 2)) <= Hand;
        }

        // What an enemy shows only for a frame, and the guest not at all. HowMany leaves these out too, or a rule for one of them says nothing for six.
        private bool OfAFrame(Rec effect) => By(effect, IceWithinAFrame(effect)) || By(effect, TwirlOfAFrame(effect));

        // A copy finishes what the host's enemy has fired before it goes on (ShotCount.Awaits, 0.3 s at most), and what came next was over by then: a mage stood for 0.18 s on the
        // host and for one frame on the guest, right after its last ball (last-shots 2026-12-29_01-26-37, 31.8 and 157.0 s). The state after it must be the same.
        // Or it did not stand at all: the host's had stood for 82 ms and was in its next attack before the copy's last ball had left its hand, which began that attack in the same frame
        // (last-shots-1 2026-12-30_18-03-49, 27.7 s).
        private bool StoodAfterItsLateShot(Rec step, List<Rec> host, double tol)
        {
            const int FrameMs = 25;
            int h = host.IndexOf(step);
            var there = _guest.InOrder("est", step.Key);
            if (step.F[0] != "Idle") return AfterThatStand();
            int g = there.FindIndex(s => s.F[0] == "Idle" && s.T >= step.T && s.T <= step.T + tol);
            if (g < 0 && h > 0 && h + 1 < host.Count)
            {
                int next = there.FindIndex(s => s.F[0] == host[h + 1].F[0] && s.T >= host[h + 1].T - FrameMs && s.T <= host[h + 1].T + tol);
                return next > 0 && there[next - 1].F[0] == host[h - 1].F[0] && ThrewJustBefore(there[next].T);
            }
            return h >= 0 && h + 1 < host.Count && g >= 0 && g + 1 < there.Count && there[g + 1].F[0] == host[h + 1].F[0] && there[g + 1].T - there[g].T <= FrameMs
                && there[g].T >= host[h + 1].T - FrameMs
                && ThrewJustBefore(there[g].T);

            bool ThrewJustBefore(long t) => Between(_guest.InOrder("prj"), t - FrameMs, t).Any(shot => shot.F[0] == "e" + step.Key);

            // The state after that stand has the same reason: a wind spirit stood for a frame after its arrows and walked for 155 ms on the host. The copy, whose arrows a step held back, came through both as the
            // host's was in its next attack, and walked for 42 ms, less than a glimpse (last-shots-2 2027-01-01_00-45-14, 26.9 s). Both made the shot, and the same states follow it.
            bool AfterThatStand()
            {
                if (h < 2 || h + 1 >= host.Count || host[h - 1].F[0] != "Idle" || step.T - host[h - 1].T > FrameMs || !Between(_host.InOrder("prj"), host[h - 1].T - FrameMs, host[h - 1].T).Any(shot => shot.F[0] == "e" + step.Key)) return false;
                int at = there.FindIndex(s => s.F[0] == step.F[0] && s.T >= step.T && s.T <= step.T + tol);
                return at > 1 && at + 1 < there.Count && there[at - 1].F[0] == "Idle" && there[at - 2].F[0] == host[h - 2].F[0] && there[at].T - there[at - 1].T <= FrameMs && ThrewJustBefore(there[at - 1].T)
                    && there[at].T >= host[h + 1].T - FrameMs && there[at + 1].F[0] == host[h + 1].F[0] && there[at + 1].T - there[at].T < _rules["est"].GlimpseMs;
            }
        }

        // A bolt that goes from one body to the next draws a line between them. Of two on exactly one point the game draws its end spark, of two a little
        // apart nothing (enemies-thunder 2026-12-27_23-14-44, 34.6 s: the test had put both guests on one point). Only if both were hit on both screens.
        // A hair is enough: 0.01 on the guest and 0.00 on the host (rooms-lightning-2 2027-01-01_05-21-08, 94.7 s, and 2026-12-31_11-28-06, 205.2 s). So they must be written further apart there than here.
        // From half a unit on it draws the spark again (SectionedTrailEmitter.Emit: none if half a unit back from the end is behind the beginning). Two wizards stood 0.505 apart on the guest and 0.492 on the host:
        // a spark on the guest only (rooms-lightning-2 2027-01-01_06-04-52, 96.5 s). There the two lengths must lie on either side of that half, a hair from each other, and both screens must show the line from the same place.
        private bool TipBetweenTwoOnOnePoint(Rec tip, Recording here, Recording there)
        {
            const int SampleMs = 250, WordMs = 35; // on a guest it is the word of the host that a wizard was hit, and its own bolt came 29 ms later
            const double OnePoint = 0.011, Further = 0.005, AtTheBody = 1; // places are written in hundredths
            const double Half = 0.5, Written = 0.0142, Hair = 0.05; // two places written in hundredths make a length wrong by up to 0.0142
            if (tip.F[0] != "LightningTip") return false;
            var hit = (here == _guest ? Between(here.InOrder("dmg"), tip.T - WordMs, tip.T + WordMs) : here.WithinAFrameOf(here.InOrder("dmg"), tip.T))
                .Where(d => d.Key.StartsWith("w", StringComparison.Ordinal) && there.InOrder("dmg", d.Key).Any(g => g.F[0] == d.F[0] && Math.Abs(g.T - d.T) <= SameStepMs))
                .Select(d => d.Key[1..]).Distinct().ToList();
            return hit.Any(one => At(here, one) is { } a && Math.Abs(a.Num(0) - tip.Num(1)) <= AtTheBody && Math.Abs(a.Num(1) - tip.Num(2)) <= AtTheBody
                && hit.Any(two => two != one && (Off(here, one, two) is <= OnePoint and var off && Off(there, one, two) > off + Further || AboutHalfAUnit(one, two))));

            bool AboutHalfAUnit(string one, string two) => Length(here, one, two) is var longer && Length(there, one, two) is var shorter && longer >= Half - Written && shorter <= Half + Written
                && longer > shorter + Further && longer <= shorter + Hair && Lines(here.OfItsFrame(here.InOrder("cos"), tip.T)).Any(line => Math.Abs(Apart(line, tip) - Half) <= 2 * Written && Lines(Between(there.InOrder("cos"), tip.T - SameStepMs, tip.T + SameStepMs)).Any(other => Apart(line, other) <= Hair));
            static IEnumerable<Rec> Lines(IEnumerable<Rec> effects) => effects.Where(c => c.F[0] == "LightningLine");
            static double Apart(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(1) - b.Num(1), 2) + Math.Pow(a.Num(2) - b.Num(2), 2));
            double Length(Recording game, string one, string two) => At(game, one) is { } a && At(game, two) is { } b
                ? Math.Sqrt(Math.Pow(a.Num(0) - b.Num(0), 2) + Math.Pow(a.Num(1) - b.Num(1), 2)) : double.NaN;

            Rec? At(Recording game, string slot) => game.InOrder("wiz", slot).LastOrDefault(r => r.T <= tip.T) is { } at && tip.T - at.T <= SampleMs ? at : null;
            double Off(Recording game, string one, string two) => At(game, one) is { } a && At(game, two) is { } b
                ? Math.Max(Math.Abs(a.Num(0) - b.Num(0)), Math.Abs(a.Num(1) - b.Num(1))) : double.NaN;
        }

        // After two seconds of running a wizard gets fast, with a sound and a burst of air. The guest's own did in the frame in which the host's blow arrived; the
        // host's was struck in its last frame before that (crossing 2026-12-28_15-19-42, 188.4 s: 1.990 s of running there, 2.008 s here). Both must have run
        // up to the same blow, as long but for two frames.
        // The host's gets fast only when its player's own is told to have (RunSlide), so it can also be struck while that word is under way, however long it has run (fault-wan-100
        // 2026-12-29_16-21-14, 57.4 s: struck 25 ms after the burst here, which hears of it 60 ms later and has slid on by then).
        private bool GotFastAsItWasStruck(string name, Rec what)
        {
            const int FrameMs = 20, TwoFramesMs = 35, ClockMs = 5;
            const double Beside = 2;
            if (name != "RunSpeed" && name != "DashAirBurst") return false;
            List<Rec> there = _host.InOrder("wst", _guest.Slot), here = _guest.InOrder("wst", _guest.Slot);
            double oneWay = RoundTrip(what.T) / 2 + TwoFramesMs;
            int g = here.FindIndex(s => s.F[0] == "Hurt" && s.T >= what.T && s.T - what.T <= FrameMs + oneWay);
            if (g < 1) return false;
            bool ahead = here[g].T - what.T > FrameMs || here[g - 1].F[0] != "Run"; // it went on after the burst
            int began = here[g - 1].F[0] == "PlayerSlide" && here[g - 1].T >= what.T ? g - 2 : g - 1;
            if (began < 0 || here[began].F[0] != "Run" || here[began].T > what.T || _guest.InOrder("wiz", _guest.Slot).FindLast(w => w.T <= what.T) is not { } body
                || Math.Abs(body.Num(0) - what.Num(1)) > Beside || Math.Abs(body.Num(1) - what.Num(2)) > Beside) return false;
            int h = there.FindIndex(s => s.F[0] == "Hurt" && Math.Abs(s.T - here[g].T) <= SameStepMs);
            if (h < 1 || there[h - 1].F[0] != "Run") return false;
            long due = what.T - here[began].T, ran = there[h].T - there[h - 1].T;
            if (ahead) return ran >= due - TwoFramesMs && there[h].T <= here[g].T && here[g].T - there[h].T <= oneWay && there[h].T - what.T <= oneWay;
            return ran >= due - TwoFramesMs && ran <= due + ClockMs;
        }

        // The lightning boss dashes from wall to wall at 67 units a second, and only the sounds at both ends tell where (its body stands as a pillar meanwhile). A
        // wizard's shot that flies through that line meets it on one screen and is a frame late on the other. The spark and sound of a blow are shown at
        // once; the blow itself is the host's (rush, 382.3 s). Only beside such a spark, on the line of a dash that both screens had.
        private bool OnOneThatDashedPast(string name, Rec sound)
        {
            const string End = "TeleStrike";
            const int LastsMs = 450;
            const double Beside = 1;
            if (!name.StartsWith("Impact", StringComparison.Ordinal) || name == "ImpactPhysicalHeavy") return false;
            double x = sound.Num(1), y = sound.Num(2);
            if (!_guest.OfItsFrame(_guest.InOrder("cos"), sound.T)
                    .Any(c => c.F[0] == "HitSparkEmitter" && Math.Abs(c.Num(1) - x) <= Beside && Math.Abs(c.Num(2) - y) <= Beside)) return false;
            var from = Between(_guest.InOrder("snd"), sound.T - LastsMs, sound.T).LastOrDefault(s => s.F[0] == End);
            var to = Between(_guest.InOrder("snd"), sound.T, sound.T + LastsMs).FirstOrDefault(s => s.F[0] == End);
            if (from == null || to == null || to.T - from.T > LastsMs || !OnHost(from) || !OnHost(to)) return false;
            double dx = to.Num(1) - from.Num(1), dy = to.Num(2) - from.Num(2), far = dx * dx + dy * dy;
            if (far <= Beside) return false;
            double part = Math.Max(0, Math.Min(1, ((x - from.Num(1)) * dx + (y - from.Num(2)) * dy) / far));
            return Math.Abs(from.Num(1) + part * dx - x) <= Beside && Math.Abs(from.Num(2) + part * dy - y) <= Beside;

            bool OnHost(Rec end) => Between(_host.InOrder("snd"), end.T - SameStepMs, end.T + SameStepMs)
                .Any(s => s.F[0] == End && Math.Abs(s.Num(1) - end.Num(1)) <= Beside && Math.Abs(s.Num(2) - end.Num(2)) <= Beside);
        }

        // A guest whose game had just stood still in long frames shows the pause that much later: the end of a level loads the next one, here of a
        // busy computer (rush, 442.0 s: 0.6 s after frames of 727 ms together). Only a pause, and no later than those frames were long.
        private bool PausedAfterLongFrames(Rec pause, List<Rec> guest, int tol)
        {
            const int BeforeMs = 1500;
            if (pause.F[0] != "Paused" || guest.Find(r => r.F[0] == "Paused" && r.T > pause.T + tol) is not { } late || late.T - pause.T > BeforeMs) return false;
            return late.T - pause.T <= Between(_guest.Feel("hitchMs"), pause.T - BeforeMs, late.T).Sum(r => r.Num(1));
        }

        // A mimic leaps at its victim, and last-shots held the guest's copy back at the start (kind "held"), so it bit from where its shorter leap had brought it: 1.9 units
        // off after 0.22 s (2026-12-28_23-41-39, 340.3 s). Only of the enemy that the test names, and no further than one can leap in the time it was late.
        private bool BegunLateAsTheTestHeldIt(Rec h, Rec g)
        {
            const int LongestHoldMs = 500;
            const double UnitsPerSec = 12;
            if (g.T <= h.T || g.T - h.T > LongestHoldMs || Apart(h, g) > UnitsPerSec * (g.T - h.T) / 1000.0) return false;
            string enemy = g.F[0].TrimStart('e');
            return _guest.Of("held").Exists(x => x.Key == enemy && x.T >= h.T - 20 && x.T <= g.T);
        }

        // A lunge of the last boss goes on by the physics while the guest draws one long frame, and its strike comes at the end of that (loop, 2027.5 s: 138 ms).
        // Only as far as that frame explains: where the host's boss itself was within that time.
        private bool LungedInALongFrame(Rec h, Rec g, double distance)
        {
            const string Lunge = "FinalBossSuperLunge";
            const int JustMs = 35;
            if (h.F[1] != Lunge || _guest.Feel("hitchMs").Find(f => f.Num(1) >= SilentMs && f.T <= g.T && g.T - f.T <= JustMs) is not { } frame) return false;
            return _hostSpawns.Any(e => _host.InOrder("est", e.Key).FindLast(s => s.T <= h.T)?.F[0] == Lunge
                && Between(_host.InOrder("ene", e.Key), h.T, h.T + (long)frame.Num(1)).Any(p => Math.Sqrt(Math.Pow(p.Num(0) - g.Num(2), 2) + Math.Pow(p.Num(1) - g.Num(3), 2)) <= distance));
        }

        // An archer aims at a wizard close by, and each screen has that wizard a little elsewhere: one that a stroke of its own pushed (loop, 1175.9 s: 0.8 units
        // apart, 1.8 from the archer), one that is thrown past (playthrough-air 2026-12-28_07-58-39, 404.2 s), or one that stands so close that 0.1 units are 25
        // degrees (earth, 68.1 s; playthrough-earth 2026-12-28_09-12-12, 473.2 s). It aims from 0.4 above where its line begins, which
        // fits all of these to a degree. Only if both lines point to the same wizard where that screen has it, as the line begins or as its way is written down.
        // Where one that moves fast was between two looks is not known so well.
        private bool AimsAtTheSameOneCloseBy(Rec h, Rec g, Rule rule)
        {
            const double Close = 3, MostApart = 1, BowUp = 0.4, StillDegrees = 5, Moves = 0.2;
            const int AroundMs = 100;
            if (!IsAimLine(h) || TurnOf(_host, h) is not { } there || TurnOf(_guest, g) is not { } here || there.F[0] == Unsaid || here.F[0] == Unsaid) return false;
            return _host.Of("wiz").Select(r => r.Key).Distinct().Any(slot =>
                PlaceAt(_host.InOrder("wiz", slot), there.T) is var (ax, ay) && PlaceAt(_guest.InOrder("wiz", slot), here.T) is var (bx, by)
                && Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by)) <= MostApart && PointsTo(_host, h, there, slot) && PointsTo(_guest, g, here, slot));

            bool MovesThen(List<Rec> way, long t) => !(PlaceAt(way, t - AroundMs) is var (fromX, fromY) && PlaceAt(way, t + AroundMs) is var (toX, toY)
                && Math.Abs(toX - fromX) <= Moves && Math.Abs(toY - fromY) <= Moves);
            // Nor may it point better to another: two wizards stood side by side, and the host's archer aimed at one, the guests' at the other
            // (air 2026-12-28_08-49-00, 857.0 s).
            bool PointsTo(Recording game, Rec line, Rec turn, string slot) => new[] { line.T, turn.T }.Any(t =>
                Off(game, line, turn, slot, t) is { } off && off <= (MovesThen(game.InOrder("wiz", slot), t) ? rule.Degrees : StillDegrees)
                && !game.Of("wiz").Select(r => r.Key).Distinct().Any(other => Off(game, line, turn, other, t) + StillDegrees < off));

            // Null: not close by.
            double? Off(Recording game, Rec line, Rec turn, string slot, long t)
            {
                if (PlaceAt(game.InOrder("wiz", slot), t) is not var (atX, atY)) return null;
                double way = turn.Num(0) * Math.PI / 180, x = atX - line.Num(2), y = atY - line.Num(3) - BowUp;
                return Math.Sqrt(x * x + y * y) <= Close ? Between(Math.Cos(way), Math.Sin(way), x, y) : null;
            }
        }

        // A wind mage's spread arrows are over after 0.28 s by the clock and dissolve where they are then, but the physics moves them, in steps of its own. One guest's game stood still for 154 ms in their
        // flight, and they had made fewer steps by then: 3.8 units nearer, on the same lines (moments-random-fight 2026-12-31_15-42-47, 154.5 s; 2026-12-30_20-48-26, 245.5 s: 144 ms, 2.9 units;
        // 2026-12-31_01-30-05, 281.1 s: 104 ms, 2.7). If the frame lies before the first step, its steps come on top: 3.3 units further (2026-12-29_18-57-21, 143.7 s: 102 ms).
        // Only if both screens had that arrow, of the same one and the same way, for as long, each ended on its line, and off by no more than it flies in the longest frame of its flight.
        private bool ArrowsWhoseFlightHadALongFrame(string name, Rec h, Rec g)
        {
            const string Arrow = "MultiShotArrow", Puff = "WindWallHitEffect";
            const int LongestFlightMs = 500;
            const double UnitsPerMs = 0.04, Beside = 0.5, SameWay = 2;
            if (name != Puff) return false;
            var here = Flown(_guest, g);
            return Flown(_host, h).Any(a => here.Any(b => a.Of == b.Of && Math.Abs(a.Way - b.Way) <= SameWay && Math.Abs(a.Began - b.Began) <= SameStepMs
                && Math.Abs(a.Ms - b.Ms) <= TwoFramesMs && Math.Abs(a.Far - b.Far) <= UnitsPerMs * Math.Max(a.Frame, b.Frame)));

            List<(string Of, double Way, long Began, long Ms, double Far, double Frame)> Flown(Recording game, Rec puff)
            {
                var all = new List<(string, double, long, long, double, double)>();
                foreach (var shot in Between(game.InOrder("prj"), puff.T - LongestFlightMs, puff.T).Where(r => r.F[1] == Arrow))
                {
                    if (TurnOf(game, shot) is not { } turn || turn.F[0] == Unsaid) continue;
                    double way = turn.Num(0) * Math.PI / 180, x = puff.Num(1) - shot.Num(2), y = puff.Num(2) - shot.Num(3), far = x * Math.Cos(way) + y * Math.Sin(way);
                    if (far > 0 && Math.Abs(x * Math.Sin(way) - y * Math.Cos(way)) <= Beside)
                        all.Add((shot.F[0], turn.Num(0), shot.T, puff.T - shot.T, far, game.LongestFrame(shot.T - UsualFrameMs, puff.T)));
                }
                return all;
            }
        }
    }
}
