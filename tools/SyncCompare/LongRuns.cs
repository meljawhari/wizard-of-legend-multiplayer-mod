using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What the long playthroughs of 2026-12-28 (version 636) showed and is no fault of the mod: each bound to its cause on record.
    internal sealed partial class Comparer
    {
        private static double Far(Rec a, int ax, Rec b, int bx) => Math.Sqrt(Math.Pow(a.Num(ax) - b.Num(bx), 2) + Math.Pow(a.Num(ax + 1) - b.Num(bx + 1), 2));

        // Four barrels in a row went off together, each 1.4 to 1.6 units beside the host's. As many as possible were paired with one within the limit, which was
        // a neighbour's, and the two that were left stood 3.5 units apart (playthrough 2026-12-28_18-04-39, 374.2 s). It stays a difference; this only adds
        // how far apart the worst pair is if they are paired as well as can be.
        private string OfSeveralAtOnce(Rec h, Rec g, List<Rec> host, List<Rec> guest)
        {
            const int OneMomentMs = 50, Most = 8;
            var there = Between(host, h.T - OneMomentMs, h.T + OneMomentMs).ToList();
            var here = Between(guest, g.T - OneMomentMs, g.T + OneMomentMs).ToList();
            if (there.Count < 2 || there.Count > Most || there.Count != here.Count) return "";
            double Worst(int next, int used)
            {
                if (next == there.Count) return 0;
                double best = double.MaxValue;
                for (int i = 0; i < here.Count; i++)
                    if ((used & 1 << i) == 0) best = Math.Min(best, Math.Max(Apart(there[next], here[i]), Worst(next + 1, used | 1 << i)));
                return best;
            }
            double apart = Worst(0, 0);
            return apart >= Apart(h, g) - 0.05 ? "" : FormattableString.Invariant($"; one of {there.Count} that came together, which are {apart:0.0} units apart if each belongs to the nearest");
        }

        // Fire bosses' explosions go off 0.88 s after their marks, and not at all if the boss is dead by then. The host's died in the very frame in which they were
        // due. The guest hears of a death a moment after the marks are due there, and had them go off 1 ms before it (playthrough-earth
        // 2026-12-28_17-42-27, 562.0 s: 877 ms on the host, 875 on the guest). Only right before that death, at the place of an attack that both screens
        // made, and if the host's was as old when its maker died.
        private bool DueAsItsMakerDied(Rec sound)
        {
            const int TogetherMs = 20, LongestMs = 2000;
            const double SamePlace = 0.2, NearTheHosts = 1.5;
            foreach (var spawns in _guestSpawns)
            {
                var states = _guest.InOrder("est", spawns.Key);
                int died = states.FindIndex(s => s.F[0] == "Dead" && s.T >= sound.T && _guest.AtMostAFrame(sound.T, s.T));
                if (died < 1) continue;
                string attack = states[died - 1].F[0];
                var there = _host.InOrder("est", spawns.Key).Find(s => s.F[0] == "Dead");
                if (there == null) continue;
                foreach (var mark in Between(_guest.InOrder("atk"), sound.T - LongestMs, sound.T).Where(a => a.F[1] == attack && Far(a, 2, sound, 1) <= SamePlace))
                    if (Between(_host.InOrder("atk"), there.T - LongestMs, there.T).Any(a => a.F[1] == attack && Far(a, 2, mark, 2) <= NearTheHosts
                        && there.T - a.T <= sound.T - mark.T + TogetherMs)) return true;
            }
            return false;
        }

        // The charged shot of a familiar comes 0.37 s after the line with which it aims. The host's familiar went with its relic as that shot was due, and the guests heard of
        // it 0.08 s later: their copies shot in between (moments-random 2026-12-29_15-24-56, 105.7 s). Only from the place of that line, which both screens had,
        // right before the copy went too, and if the host's had been aiming no longer than the copy had as it shot.
        private bool ShotAsItsFamiliarWent(Rec sound)
        {
            const int TogetherMs = 20, NewsMs = 100, LongestMs = 1000;
            const double SamePlace = 0.2;
            foreach (var line in Between(_guest.InOrder("warn"), sound.T - LongestMs, sound.T).Where(l => l.F[0].StartsWith('e') && l.F[1] == "AimLine" && Far(l, 2, sound, 1) <= SamePlace))
            {
                string who = "h" + line.F[0][1..];
                Rec? Went(Recording game, long from, long to) => game.InOrder("hst", who).Find(s => s.F[0] == "Dead" && s.T >= from && s.T <= to);
                if (Went(_guest, sound.T, sound.T + NewsMs) == null || Went(_host, sound.T - NewsMs, sound.T + TogetherMs) is not { } there) continue;
                if (Between(_host.InOrder("warn"), there.T - LongestMs, there.T).Any(l => l.F[0] == line.F[0] && l.F[1] == line.F[1] && Far(l, 2, line, 2) <= SamePlace
                    && there.T - l.T <= sound.T - line.T + TogetherMs)) return true;
            }
            return false;
        }

        // The host stood still for 1.7 s, and a friend's charges went on in their own game. The host's game had the same number after that
        // (playthrough-earth 2026-12-28_17-42-27, 731.2 s). Only if it is there no later than that frame was long.
        private static bool CameAfterALongFrame(Rec value, Recording game, List<Rec> there, int field, long tol) => there.Any(r => r.T > value.T
            && r.Num(field) == value.Num(field) && game.LongestFrame(value.T, r.T) is var frame && frame >= LongMs && r.T - value.T <= tol + frame);

        // What lies on a body and its numbers are read four times a second. The host stood still for 1.5 s, 0.11 s after Babylon Scales had begun, which it had not
        // read yet: its first look after that frame showed them, 1.6 s after the friend's (moments-3 2026-12-29_11-49-36, 301.0 s). Only the first look after the
        // frame, and only if this one was at most one look before the frame.
        private static bool ReadAfterItStoodStill(Rec value, Recording game, List<Rec> there, int field)
        {
            const int LookMs = 250, FirstLookMs = 50;
            return there.Any(r => r.T > value.T && r.Num(field) == value.Num(field) && game.Hitches(r.T - FirstLookMs, r.T).Any(frame =>
                frame.T <= r.T && frame.Num(1) >= LookMs && frame.T - frame.Num(1) is var began && began >= value.T && began - value.T <= LookMs));
        }

        // A stream of lightning strikes in steps of 1.75 units until the wall. How much is left for the last one goes by hundredths: 0.17 units on the host, where it
        // struck once more beside the last strike, and nothing on both guests (playthrough-rush 2026-12-28_17-59-04, 392.3 s). Only such a short last step,
        // further on in the same line, and if the other screen has the strike before it.
        private bool ShortLastStep(Rec attack, Recording shown, Recording other)
        {
            const int StepMs = 100;
            const double ShortBy = 3, SamePlace = 0.5;
            if (attack.F[0] != "-") return false;
            bool Same(Rec r) => r.F[0] == "-" && r.F[1] == attack.F[1];
            var all = shown.InOrder("atk");
            foreach (var last in Between(all, attack.T - StepMs, attack.T - 1).Where(Same))
            {
                double step = Far(attack, 2, last, 2);
                if (step == 0 || step > SamePlace || Between(all, attack.T + 1, attack.T + StepMs).Any(r => Same(r) && Far(r, 2, attack, 2) <= SamePlace)) continue;
                bool InLine(Rec before)
                {
                    double way = Far(last, 2, before, 2);
                    return way >= ShortBy * step && way <= ShortBy && ((last.Num(2) - before.Num(2)) * (attack.Num(2) - last.Num(2)) + (last.Num(3) - before.Num(3)) * (attack.Num(3) - last.Num(3))) >= 0.9 * way * step;
                }
                if (Between(all, last.T - StepMs, last.T - 1).Any(b => Same(b) && InLine(b))
                    && Between(other.InOrder("atk"), last.T - _rules["atk"].WithinMs, last.T + _rules["atk"].WithinMs).Any(r => Same(r) && Far(r, 2, last, 2) <= SamePlace)) return true;
            }
            return false;
        }

        // (In versus the one behind the shield can be a wizard.) An enemy behind its shield was killed by a blow of 9992 on the host, and 14 ms later a guest's wizard struck it there: no shield any more. On that guest's own
        // screen the same stroke came before the news of the death and met the shield, which sounds otherwise (playthrough-rush 2026-12-28_17-59-04, 426.7 s).
        // Only if both screens have that stroke, and the news of the other blow came to the guest after it.
        private bool StruckBeforeTheNewsOfItsDeath(string name, Rec sound, bool onHost)
        {
            const int SameBlowMs = 50;
            const double OnTheBody = 2;
            const string Shield = "ImpactShield";
            if (!name.StartsWith("Impact", StringComparison.Ordinal) || (name == Shield) == onHost) return false;
            bool Sounds(Recording game, long t, bool shield) => game.OfItsFrame(game.InOrder("snd"), t)
                .Any(s => s.F[0].StartsWith("Impact", StringComparison.Ordinal) && s.F[0] == Shield == shield && Far(s, 1, sound, 1) <= OnTheBody);
            string own = "w" + _guest.Slot;
            foreach (var blow in (onHost ? _host : _guest).OfItsFrame((onHost ? _host : _guest).InOrder("hit"), sound.T).Where(b => b.Key != own && b.F[2] == own))
                foreach (var same in Between((onHost ? _guest : _host).InOrder("hit", blow.Key), blow.T - SameBlowMs, blow.T + SameBlowMs).Where(b => b.F[2] == own && b.F[0] == blow.F[0]))
                {
                    var (there, here) = onHost ? (blow, same) : (same, blow);
                    if (!Sounds(_host, there.T, false) || !Sounds(_guest, here.T, true)) continue;
                    if (Between(_host.InOrder("hit", blow.Key), there.T - SameBlowMs, there.T).Any(k => k != there
                        && Between(_host.InOrder("hp", blow.Key), k.T, there.T).Any(hp => hp.Num(0) <= 0)
                        && Between(_guest.InOrder("dmg", blow.Key), here.T, here.T + SameBlowMs + _rules["snd"].WithinMs).Any(d => d.F[0] == k.F[0]))) return true;
                }
            return false;
        }

        // Dead on the host, and the copy here still finished what the host's attack had come to (at most 0.1 s, LateAttack): a wizard's shot went on to it there and struck it 35 ms
        // after its death, with spark and sound. The host's went on through the place (playthrough-fire 2026-12-29_21-30-33, 950.8 s: a spinner that jumps from one to the next, as all of
        // a room were killed at once). Only for a wizard's blow of this very frame, at one that was gone on the host already and went here within that time.
        // Or the blow came here just before the host's enemy died, by another's blow: a nova struck it 24 ms before that death, and on the host it was due 14 ms after it (clear-view-4p
        // 2027-01-02_03-03-03, 66.8 s). Its splash of lightning stood alone and was paired with the spark of the nova's next blow at another enemy, who was flying off. Then, and for
        // a splash at all: the death at most a twentieth of a second from the blow, no blow of that wizard at it on the host, and the splash only at its sound.
        private bool OnOneThatWasGoneThere(string kind, string name, Rec seen, int place)
        {
            const int FinishesMs = 150, AtOnceMs = 50;
            const double OnTheBody = 2, OnePlace = 0.1;
            bool splash = SplashOfABlow.TryGetValue(name, out var sound);
            if (kind == "cos" ? !splash && name != "HitSparkEmitter" : kind != "snd" || !name.StartsWith("Impact", StringComparison.Ordinal)) return false;
            if (splash && !_guest.OfItsFrame(_guest.InOrder("snd"), seen.T).Any(s => s.F[0] == sound && Away(s.Num(1) - seen.Num(place), s.Num(2) - seen.Num(place + 1)) <= OnePlace)) return false;
            return _guest.OfItsFrame(_guest.InOrder("hit"), seen.T).Any(blow => blow.Key[0] == 'e' && blow.F[2].StartsWith('w')
                && _host.InOrder("edie", blow.Key[1..]).Exists(there => !splash && there.T < blow.T && blow.T - there.T <= FinishesMs
                    // By wizard: another's blow at it in that moment, which the host had, is not this one.
                    || Math.Abs(there.T - blow.T) <= AtOnceMs && !Between(_host.InOrder("hit", blow.Key), blow.T - AtOnceMs, blow.T + SameBlowMs).Any(h => h.F[2] == blow.F[2]))
                && _guest.InOrder("edie", blow.Key[1..]).Exists(here => here.T > blow.T && here.T - blow.T <= FinishesMs)
                && PlaceAt(_guest.InOrder("ene", blow.Key[1..]), blow.T) is var (x, y)
                && Math.Pow(seen.Num(place) - x, 2) + Math.Pow(seen.Num(place + 1) - y, 2) <= OnTheBody * OnTheBody);
        }

        // The Earth Axe leaves no crack where it comes down over a pit (EarthAxe.hitPit). It struck an enemy on the edge of one, 0.05 units further on on this screen
        // (playthrough 2026-12-28_18-04-39, 834.3 s). Only if both screens have the stroke, not at the same place, and somebody fell beside it on both.
        private bool CrackAtTheEdgeOfAPit(string name, Rec crack, Recording shown, Recording other)
        {
            const int FallMs = 500;
            const double SamePlace = 0.1, NearBy = 0.3, Beside = 3;
            if (!name.StartsWith("FloorCrack", StringComparison.Ordinal)) return false;
            bool Fell(Recording game) => Between(game.InOrder("snd"), crack.T - FallMs, crack.T + FallMs).Any(s => s.F[0] == "Fall" && Far(s, 1, crack, 1) <= Beside);
            return shown.OfItsFrame(shown.InOrder("atk"), crack.T).Where(a => a.F[1] == "UseEarthAxe" && Far(a, 2, crack, 1) <= SamePlace).Any(a =>
                Between(other.InOrder("atk"), a.T - _rules["atk"].WithinMs, a.T + _rules["atk"].WithinMs).Any(b => b.F[0] == a.F[0] && b.F[1] == a.F[1]
                    && Far(a, 2, b, 2) is var apart && apart > 0 && apart <= NearBy)) && Fell(shown) && Fell(other);
        }
    }
}
