using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What was left of playthrough-fire 2026-12-29_21-30-33 and is no fault of the mod (O330).
    internal sealed partial class Comparer
    {
        // A friend's player let go of the stick just as the host's game stood still for 310 ms. Its inputs left after that frame, so the copy ran on for 232 ms longer and 1.7 units further
        // (942.4 s), and went back within 0.4 s. Whoever does run on through such a frame is moved by the whole of it at its end, so a copy that waited there would be wrong more often.
        // Both must have run and then stood, the copy's end may be late by that frame and the way of the news, and no further than one runs in it.
        private bool RanOnUntilTheNewsOfTheStop(Rec g, double beyond)
        {
            List<Rec> here = _guest.InOrder("wst", g.Key), there = _host.InOrder("wst", g.Key);
            int stop = here.FindLastIndex(s => _guest.NotBefore(g.T, s.T));
            if (stop >= 0 && here[stop].F[0] == "Run") stop++;
            if (!Stops(here, stop) || g.T > here[stop].T && !_guest.AtMostAFrame(here[stop].T, g.T)) return false;
            int its = there.FindLastIndex(s => s.T <= here[stop].T);
            if (!Stops(there, its) || here[stop - 1].T > there[its].T || g.T < there[its].T) return false;
            double frame = _host.HeldUp(there[its].T, here[stop].T);
            return frame >= LongMs && here[stop].T - there[its].T <= frame + RoundTrip(g.T) + TwoFramesMs && beyond <= UnitsPerMs * frame;

            static bool Stops(List<Rec> steps, int i) => i > 0 && i < steps.Count && steps[i].F[0] == "Idle" && steps[i - 1].F[0] == "Run";
        }

        // A drake drifted for 67 ms on the host before a blow met it, and sounded in its second frame. The guest heard of that late, and of the blow as soon as ever: its copy drifted for
        // 16 ms and never came to a second frame (588.4 s, WindAmbience).
        // The lightning boss hums in his Idle pose, 93 ms after it began: the host's was struck 9 ms later, the copy 59 ms after it began, which are several frames (fault-dropout-on-death
        // 2027-01-01_10-47-54, 78.0 s). So for a pose the copy may have stood longer, if it was struck before the sound was due, as long after its beginning as on the host, and the host's was struck in the
        // picture after the sound. Not for an attack: a player has to hear that one.
        private bool OfAStateThatABlowCutSooner(Rec sound)
        {
            const double ItsPlace = 1;
            return sound.F[3] == "1" && _hostSpawns.Any(spawns =>
            {
                List<Rec> there = _host.InOrder("est", spawns.Key), here = _guest.InOrder("est", spawns.Key);
                int i = there.FindLastIndex(s => s.T <= sound.T);
                if (i < 0 || i + 1 >= there.Count || IsBlow(there[i]) || !IsBlow(there[i + 1]) || _host.SameFrame(there[i].T, sound.T)) return false;
                int copy = here.FindIndex(s => s.F[0] == there[i].F[0] && Math.Abs(s.T - there[i].T) <= SameStepMs);
                return copy >= 0 && copy + 1 < here.Count && here[copy + 1].F[0] == there[i + 1].F[0]
                    && (_guest.AtMostAFrame(here[copy].T, here[copy + 1].T) || there[i].F[0] == "Idle" && here[copy + 1].T - here[copy].T < sound.T - there[i].T && _host.AtMostAFrame(sound.T, there[i + 1].T))
                    && here[copy + 1].T - here[copy].T < there[i + 1].T - there[i].T
                    && _host.InOrder("ene", spawns.Key).LastOrDefault(p => p.T <= sound.T) is { } at && Off(at, 0, sound, 1) <= ItsPlace;
            });
        }

        // A wizard ran into a crate in the moment in which a friend's shot struck it. The first one breaks it, with its own sound: on the host the foot, on the screen of that friend, whose own
        // blow counts at once, the shot (618.7 s: ImpactPhysicalLight there, ImpactAir here; 8 ms apart). Only for one thing that broke on both screens in that moment, by a foot on one and
        // by a blow on the other, and only if both have the attack beside it.
        // Who casts is ahead by the way of the news on the own screen, and runs on into the thing on the host: a beam broke an icicle here 145 ms before the wizard's foot did there
        // (moments-random-fight 2026-12-31_02-17-51, 24.0 s). So it may be as long if the attack is that of this screen's own wizard.
        // The foot can be that of a helper too: a wind minion is set down in an icicle that the blow of the same cast breaks in that frame, and the game's touch sounds once more
        // (helpers-2 2027-01-01_04-48-00, 187.9 s). The recorder says where a helper stands only as it appears, so only then.
        // A blade that met an enemy too in that frame sounds once, at the enemy, and its spark at the ice is only noted as left out; and its attack can be written right behind what it broke
        // (clear-view-4p 2027-01-02_03-52-19, 76.8 s: the own blade here, the foot of the same wizard there).
        private bool BrokenByAFootOnOneScreen(string name, Rec sound, bool onGuest)
        {
            const string Foot = "ImpactPhysicalLight";
            const int BreaksWithinMs = 50, OwnWithinMs = 160, FliesMs = 500, JustSetDownMs = 50;
            const double AtTheFoot = 0.6, AtItsFoot = 0.1, FromTheFoot = 2.5, SamePlace = 0.1, AtTheThing = 0.6, FromTheAttack = 4;
            if (!name.StartsWith("Impact", StringComparison.Ordinal)) return false;
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            foreach (var broke in Broken(here.OfItsFrame(here.InOrder("cos"), sound.T)))
                foreach (var other in Broken(Between(there.InOrder("cos"), broke.T - OwnWithinMs, broke.T + OwnWithinMs)).Where(o => o.F[0] == broke.F[0] && Off(o, 1, broke, 1) <= SamePlace))
                    if ((name == Foot ? ByAFoot(here, broke, sound) && Blows(there, other).Any(s => ByABlow(other, s) || s.F[0] != Foot && SparkLeftOut(there, other)) : ByABlow(broke, sound) && Blows(there, other).Any(s => ByAFoot(there, other, s)))
                        && Attacks(here, broke).Intersect(Attacks(there, other)).Any(a => Math.Abs(other.T - broke.T) <= BreaksWithinMs || OwnBlowFirst(a, broke, other))) return true;
            return false;

            bool OwnBlowFirst(string attack, Rec broke, Rec other) =>
                attack.StartsWith("w" + _guest.Slot + " ", StringComparison.Ordinal) && (onGuest ? name != Foot && broke.T < other.T : name == Foot && other.T < broke.T);
            static IEnumerable<Rec> Broken(IEnumerable<Rec> effects) => effects.Where(c => c.F[0].EndsWith("BreakEffect", StringComparison.Ordinal));
            static IEnumerable<Rec> Blows(Recording game, Rec broke) => game.OfItsFrame(game.InOrder("snd"), broke.T).Where(s => s.F[0].StartsWith("Impact", StringComparison.Ordinal));
            static bool ByABlow(Rec broke, Rec s) => s.F[0] != Foot && Off(s, 1, broke, 1) <= AtTheThing;
            static bool SparkLeftOut(Recording game, Rec broke) => game.OfItsFrame(game.InOrder("hid"), broke.T).Any(h => h.F[0] == "HitSparkEmitter" && Off(h, 1, broke, 1) <= AtTheThing);
            static bool ByAFoot(Recording game, Rec broke, Rec s) => s.F[0] == Foot && Off(s, 1, broke, 1) <= FromTheFoot
                && (game.Of("wiz").Select(w => w.Key).Distinct().Any(slot => PlaceAt(game.InOrder("wiz", slot), s.T) is var (x, y)
                    && Math.Sqrt(Math.Pow(x - s.Num(1), 2) + Math.Pow(y - s.Num(2), 2)) <= AtTheFoot)
                    || Between(game.InOrder("min"), s.T - JustSetDownMs, s.T).Any(m => Off(m, 1, s, 1) <= AtItsFoot));
            static IEnumerable<string> Attacks(Recording game, Rec broke) => Between(game.InOrder("atk"), broke.T - FliesMs, broke.T + SameFrameMs)
                .Where(a => a.F[0].StartsWith('w') && Off(a, 2, broke, 1) <= FromTheAttack).Select(a => a.F[0] + " " + a.F[1]);
        }

        // A ghoul had just begun its stroke when a blow turned it. On the host the blow lies before the frame is drawn; the guest reads of it after its animator has run, so the picture of the
        // stroke stands there for one frame more, turned already, and the recorder gives the whole of it to the side at its end (451.9 and 912.9 s: 33 ms, 16 of them turned).
        // Only if that blow ended the picture on both screens, each looked to the host's side before it, and to the guest's after it.
        // The sample at the blow itself can be taken before the turn, and names the old state then: the next one counts (spells-water 2026-12-30_07-14-40, 157.7 and 161.2 s: the host's
        // knight was struck 50 ms into its stroke, still to the left in the sample of that moment and to the right 16 ms later, as a second blow came).
        private bool TurnedByTheBlowThatEndedIt(Rec h, Rec g, string its, string own)
        {
            return h.Key[0] == 'e' && Ended(_host, h) && Ended(_guest, g);

            bool Ended(Recording game, Rec picture)
            {
                string id = picture.Key[1..];
                var blow = game.InOrder("est", id).FindLast(s => s.T <= picture.T);
                if (blow == null || blow.F[0] != "Hurt" || !game.AtMostAFrame(blow.T, picture.T)) return false;
                var looks = game.InOrder("ene", id).FindAll(r => r.F.Length > FacesField);
                return looks.FindLast(r => !game.NotBefore(r.T, blow.T)) is { } before && blow.T - before.T <= SampleMs && Way(before) == its
                    && looks.Find(r => game.NotBefore(r.T, blow.T) && !(r.F[3] != "Hurt" && Way(r) == its)) is { } after && after.T - blow.T <= SampleMs && Way(after) == own;
            }
        }
    }
}
