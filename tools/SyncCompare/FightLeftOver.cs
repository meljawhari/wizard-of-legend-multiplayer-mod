using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What two recordings of moments-random-fight (2026-12-30_09-12-03 and 09-21-49) had left: rows where both screens played the same fight and a frame decided what was seen of it.
    internal sealed partial class Comparer
    {
        // ---- the attacks of a wizard that a guest's game showed after it had stood still ----------------

        private const int LongStandstillMs = 3000;
        // What stood still goes on where it was, so it comes as much later as the frame was long. The slow motion that began with it lasts its time after it: 0.5 to 1.05 s more.
        private const int EarlierMs = 50, SlowMotionMs = 1200, BeforeItMs = 700;
        private const double AtItsPlace = 0.6; // of a strike, on both screens: 0.35 at most

        // The host's own strikes of that time and the guest's late ones, in order, each once. Not judged by time alone: at the host's place, and only what the guest had not shown before it stood still.
        private Dictionary<Rec, Rec>? _afterStandstill;
        private readonly List<Rec> _owedAfterStandstill = new List<Rec>();

        private Dictionary<Rec, Rec> AfterStandstill()
        {
            if (_afterStandstill != null) return _afterStandstill;
            _afterStandstill = new Dictionary<Rec, Rec>();
            foreach (var s in _guest.Stalls.FindAll(s => s.To - s.From > LongStandstillMs && Time.Steady((s.From + s.To) / 2, (s.To - s.From) / 2)))
                foreach (var series in Between(_host.InOrder("atk"), s.From - BeforeItMs, s.To).Where(a => a.F[0].StartsWith('w')).GroupBy(a => (a.F[0], a.F[1])))
                {
                    List<Rec> Here(long from, long to) => Between(_guest.InOrder("atk"), from, to).Where(a => (a.F[0], a.F[1]) == series.Key).ToList();
                    var shown = Here(s.From - 2 * BeforeItMs, s.From);
                    var due = new List<Rec>();
                    var came = new List<(Rec Host, Rec Guest)>();
                    foreach (var h in series.OrderBy(h => h.T))
                    {
                        var before = shown.Where(g => Math.Abs(g.T - h.T) <= OneMomentMs && AtOnePlaceAs(h, g)).OrderBy(g => Math.Abs(g.T - h.T)).FirstOrDefault();
                        if (before == null) due.Add(h);
                        else if (shown.Remove(before)) came.Add((h, before));
                    }
                    long stood = s.To - s.From;
                    var late = Here(s.To, s.To + stood + SlowMotionMs);
                    int next = 0, last = -1;
                    for (int i = 0; i < due.Count; i++)
                    {
                        int at = late.FindIndex(next, g => g.T - due[i].T >= stood - EarlierMs && g.T - due[i].T <= stood + SlowMotionMs && AtOnePlaceAs(due[i], g));
                        if (at < 0) continue;
                        came.Add((due[i], late[at]));
                        next = at + 1;
                        last = i;
                    }
                    // A series that came late came whole: one that is missing between those that came is owed.
                    if (last < 0) continue;
                    foreach (var (h, g) in came) _afterStandstill[g] = h;
                    _owedAfterStandstill.AddRange(due.Take(last + 1).Where(h => h.T >= s.From && !came.Exists(c => c.Host == h)));
                }
            return _afterStandstill;

            bool AtOnePlaceAs(Rec h, Rec g) => Math.Sqrt(Math.Pow(h.Num(2) - g.Num(2), 2) + Math.Pow(h.Num(3) - g.Num(3), 2)) <= AtItsPlace;
        }

        private bool DueInAStandstill(Rec attack) => AfterStandstill().ContainsKey(attack) || AfterStandstill().ContainsValue(attack);

        // The effects of such a series: after a standstill in which a wizard's attacks were due and came, as much later as they did. Which one is it, as everywhere, does not matter.
        private bool EffectDueInAStandstill(Rec effect, List<Rec> host)
        {
            const int SeriesMs = 1500;
            return _guest.Stalls.Exists(s => s.To - s.From is var stood && stood > LongStandstillMs && effect.T >= s.To && effect.T <= s.To + stood + SlowMotionMs
                && AfterStandstill().Keys.Any(a => a.T >= s.To && Math.Abs(a.T - effect.T) <= SeriesMs)
                && Between(host, effect.T - stood - SlowMotionMs, effect.T - stood + EarlierMs).Any(h => h.T >= s.From - BeforeItMs));
        }

        // After the line for the standstill itself, which takes away all that differs in it.
        private void OwedAfterStandstill()
        {
            if (!_rules["atk"].Compare) return;
            AfterStandstill();
            foreach (var h in _owedAfterStandstill)
                Report("atk", h.T, $"{Entity(h.F[0], h.T)}: attack {h.F[1]} at ({h.F[2]}, {h.F[3]}) on the host never came on the guest, whose game had stood still, though those after it did");
        }

        // ---- single frames ------------------------------------------------------------------------------

        // A shot of ice broke on one that had died on the host while the news was on its way; the host's flew on over the place and broke further along (09-12-03, 32.3 s: 91 ms after his
        // death, 1.9 units). Only the same shot (thrown at one place), the guest's end on the way to the host's, and only if the body it struck was dead there and died here right after.
        private bool BrokeOnOneThatWasGoneThere(string name, Rec h, Rec g, int place)
        {
            const int FinishesMs = 150, FlightMs = 3000;
            const double OnTheBody = 2, SameThrow = 0.6, Beside = 0.3;
            if (name is not ("IcicleBreakEffect" or "IceExplode")) return false;
            var blow = _guest.OfItsFrame(_guest.InOrder("hit"), g.T).FirstOrDefault(b => b.Key[0] == 'e' && b.F[2].StartsWith('w')
                && _host.InOrder("edie", b.Key[1..]).Exists(there => there.T < b.T && b.T - there.T <= FinishesMs)
                && _guest.InOrder("edie", b.Key[1..]).Exists(here => here.T > b.T && here.T - b.T <= FinishesMs)
                && PlaceAt(_guest.InOrder("ene", b.Key[1..]), b.T) is var (x, y) && Away(g.Num(place) - x, g.Num(place + 1) - y) <= OnTheBody);
            if (blow == null) return false;
            return Between(_host.InOrder("prj"), h.T - FlightMs, h.T).Any(from => from.F[0] == blow.F[2]
                && Between(_guest.InOrder("prj"), g.T - FlightMs, g.T).Any(o => o.F[0] == from.F[0] && o.F[1] == from.F[1] && Away(o.Num(2) - from.Num(2), o.Num(3) - from.Num(3)) <= SameThrow)
                && Away(g.Num(place) - from.Num(2), g.Num(place + 1) - from.Num(3)) < Away(h.Num(place) - from.Num(2), h.Num(place + 1) - from.Num(3))
                && OffTheWay(g.Num(place), g.Num(place + 1), from.Num(2), from.Num(3), h.Num(place), h.Num(place + 1)) <= Beside);
        }

        // At the end of its reach a shot of ice met a wall of ice on the host, and on the guest its time was up a step before (09-21-49, 29.3 s: both were gone at one place, 0.03 units apart).
        // Only the sound of that touch, and only if the same shot was gone at the same place in the same moment, and what it had touched broke on the guest too.
        private bool OfAShotWhoseTimeWasUp(string name, Rec sound)
        {
            const int MomentMs = 100, FlightMs = 3000;
            const double SameEnd = 0.25, SameThrow = 0.6, Reach = 1.6, SamePlace = 0.1;
            if (!name.StartsWith("Impact", StringComparison.Ordinal)) return false;
            return Between(_host.InOrder("went"), sound.T, sound.T + MomentMs).Any(there => there.Key[0] == 'p' && Away(there.Num(0) - sound.Num(1), there.Num(1) - sound.Num(2)) <= Reach
                && _host.InOrder("prj", there.Key[1..]).FindLast(p => p.T <= there.T && there.T - p.T <= FlightMs) is { } from && from.F[0].StartsWith('w')
                && Between(_guest.InOrder("went"), there.T - MomentMs, there.T + MomentMs).Any(here => here.Key[0] == 'p' && Away(here.Num(0) - there.Num(0), here.Num(1) - there.Num(1)) <= SameEnd
                    && _guest.InOrder("prj", here.Key[1..]).FindLast(p => p.T <= here.T && here.T - p.T <= FlightMs) is { } its && its.F[0] == from.F[0] && its.F[1] == from.F[1]
                    && Away(its.Num(2) - from.Num(2), its.Num(3) - from.Num(3)) <= SameThrow)
                && _host.OfItsFrame(_host.InOrder("cos"), sound.T).Where(b => Breaks(b) && Away(b.Num(1) - sound.Num(1), b.Num(2) - sound.Num(2)) <= Reach).Any(b =>
                    Between(_guest.InOrder("cos"), sound.T - MomentMs, sound.T + MomentMs).Any(o => o.F[0] == b.F[0] && Away(o.Num(1) - b.Num(1), o.Num(2) - b.Num(2)) <= SamePlace)));

            static bool Breaks(Rec effect) => effect.F[0].Contains("Break", StringComparison.Ordinal);
        }

        // An enemy's sound comes as its picture has reached a point of it (Enemy.AttackState.PlayAttackAudio). The host's was due in the long frame in which it died, and a dead one makes none
        // (09-12-03, 191.3 s: a frame of 163 ms). Only if the picture there got no further before that frame than the guest's was as it sounded, and as far by its end.
        private bool DueInTheFrameOfItsDeath(string name, Rec sound)
        {
            const int LongMs = 50, WrittenMs = 35, AroundMs = 600;
            const double OnIt = 1;
            if (!name.EndsWith("Attack", StringComparison.Ordinal)) return false;
            return _host.Of("edie").Where(d => Math.Abs(d.T - sound.T) <= AroundMs).Any(dead =>
            {
                string body = "e" + dead.Key;
                if (PlaceAt(_guest.InOrder("ene", dead.Key), sound.T) is not var (x, y) || Away(sound.Num(1) - x, sound.Num(2) - y) > OnIt) return false;
                var there = _host.InOrder("pic", body).Find(p => Math.Abs(p.T - dead.T) <= WrittenMs);
                var here = _guest.InOrder("pic", body).Find(p => p.T - p.Num(4) <= sound.T && p.T >= sound.T);
                if (there == null || here == null || there.F[0] != here.F[0] || there.Num(6) <= 0 || there.Num(6) != here.Num(6)) return false;
                double frame = _host.LongestFrame(there.T - WrittenMs, there.T), at = here.Num(1) + (sound.T - (here.T - here.Num(4))) / here.Num(6);
                double step = WrittenMs / there.Num(6);
                return frame >= LongMs && at <= there.Num(2) + step && at >= there.Num(2) - (frame + WrittenMs) / there.Num(6) - step;
            });
        }

        // A picture ended by its body's death. From the moment its health is gone nothing slows it any more, and the guest's falls when the news of that is here, a frame or three later
        // (09-12-03, 268.3 s: 10 ms on the host, 43 on the guest, of a picture that a spell had made 3.2 times as slow). So how fast it went before that is compared.
        // One that was held still until about then had not gone backwards before: 31 ms of it seen, 68 since its health was gone (playthrough-hard 2026-12-30_14-26-02, 157.5 s: "-0.13 times").
        private double PerSecUntilItsHealthWasGone(Shown p, Recording game)
        {
            const int LongestMs = 100;
            string id = p.R.Key[1..];
            if (p.R.Key[0] != 'e' || p.WholeMs <= 0 || !game.InOrder("est", id).Exists(s => s.F[0] == "Dead" && game.SameFrame(s.T, p.R.T))) return p.PerSec;
            var gone = Between(game.InOrder("hp", p.R.Key), p.R.T - LongestMs, p.R.T).FirstOrDefault(r => r.Num(0) <= 0);
            double after = gone == null ? 0 : p.R.T - gone.T;
            return after <= 0 || after >= p.GameMs / 2 ? p.PerSec : (p.Rounds < 0 ? p.Rounds - after / p.WholeMs : Math.Max(0, p.Rounds - after / p.WholeMs)) / (p.GameMs - after) * 1000;
        }

        // Piercing Shock begins its picture anew at 0.3 of it as often as it is through its stroke, until its lightning is over, and then lets it run out. Two clocks: the last beginning can fall a
        // frame before or after the end of the lightning (09-12-03, 177.9 s: 6 on the host and the caster's own screen, 5 on the other guest). Only one more, only the last, and it ran out on both.
        // Slow motion makes that one more stroke long enough for a blow to end it: 0.85 of it on the host, while the caster's own screen was through its last 0.12 s before the blow
        // (moments-random-fight 2026-12-31_04-05-26, 165.7 s). Then the blow must be what ended it, and the same one must have come on the other screen after the stroke that ran out there.
        private bool OneMoreStrokeAsItsLightningEnded(Shown one, List<Shown> mine, List<Shown> others)
        {
            const double Anew = 0.3, Same = 0.02, RanOut = 0.98;
            const int CastMs = 3000, ApartMs = 200;
            if (one.R.Key[0] != 'w' || !InIt(_host) || !InIt(_guest)) return false;
            List<Shown> Strokes(List<Shown> all) => all.FindAll(s => s.Clip == one.Clip && Math.Abs(s.From - Anew) <= Same && Math.Abs(s.Began - one.Began) <= CastMs)
                .OrderBy(s => s.Began).ToList();
            var here = Strokes(mine);
            var there = Strokes(others);
            return there.Count > 0 && here.Count == there.Count + 1 && (here[^1].R.Num(2) >= RanOut || CutByTheSameBlow()) && there[^1].R.Num(2) >= RanOut
                && Math.Abs(here[^1].R.T - there[^1].R.T) <= ApartMs;

            bool CutByTheSameBlow()
            {
                bool isHosts = _host.InOrder("pic", one.R.Key).Contains(one.R);
                var (its, theirs) = isHosts ? (_host, _guest) : (_guest, _host);
                long end = here[^1].R.T;
                return its.InOrder("wst", one.R.Key[1..]).Exists(s => s.F[0] == "Hurt" && its.SameFrame(s.T, end))
                    && theirs.InOrder("wst", one.R.Key[1..]).Exists(s => s.F[0] == "Hurt" && s.T >= there[^1].R.T && Math.Abs(s.T - end) <= _rules["wst"].WithinMs);
            }

            bool InIt(Recording game) => game.InOrder("wst", one.R.Key[1..]).FindLast(s => s.T <= one.Began)?.F[0] == "UsePiercingShock";
        }

        // The screen on which that one more stroke did not begin stands until the blow (moments-random-fight 2026-12-31_04-05-26, 166.1 s: 0.12 s, in slow motion). Only if the other screen's
        // cast has exactly one stroke more, and the same blow ended the stand here and the cast there. Or the same next cast did: the host's stood for 148 ms before its dash, and slot 1's copy, whose
        // lightning was 63 ms of the game's time behind, was in that last stroke until the dash (moments-random-fight 2026-12-31_15-42-47, 167.7 s; the caster's own screen was as the host's).
        private bool StoodAfterItsLastStroke(Recording its, Recording theirs, Rec stand)
        {
            const string Cast = "UsePiercingShock";
            const double Anew = 0.3, Same = 0.02;
            if (stand.F[0] != "Idle") return false;
            int within = _rules["wst"].WithinMs;
            var here = its.InOrder("wst", stand.Key);
            int at = here.IndexOf(stand);
            if (at < 1 || at + 1 >= here.Count || here[at - 1].F[0] != Cast || here[at + 1] is not { } next || next.F[0] != "Hurt" && !IsCast(next)) return false;
            var there = theirs.InOrder("wst", stand.Key);
            int cast = there.FindLastIndex(s => s.T <= stand.T && s.F[0] == Cast);
            if (cast < 0 || cast + 1 >= there.Count || there[cast + 1].F[0] != next.F[0]) return false;
            long blow = here[at + 1].T, theirBlow = there[cast + 1].T;
            return blow - stand.T <= within && Math.Abs(blow - theirBlow) <= within
                && Strokes(theirs, there[cast].T, theirBlow) == Strokes(its, here[at - 1].T, stand.T) + 1;

            int Strokes(Recording game, long from, long to) => game.InOrder("pic", "w" + stand.Key)
                .Count(p => p.T >= from && (p.T <= to || game.SameFrame(p.T, to)) && p.F[0].StartsWith("Forehand") && Math.Abs(p.Num(1) - Anew) <= Same);
        }

        // The splash of a cast that a blow stopped goes on for a frame: a second ring of drops 14 ms after the first (Aqua Cooling, 09-12-03, 37.9 s: the blow came between the two). Only as the
        // very next thing of its name after one of that cast, close to it, and only after that blow.
        private bool SecondRingOfAStoppedCast(Rec drop)
        {
            const int FramesMs = 35;
            const double Ring = 4;
            if (drop.F[0] != "WaterDropEmitter") return false;
            var blow = Between(_guest.InOrder("wst", _guest.Slot), drop.T - FramesMs, drop.T).LastOrDefault(s => s.F[0] == "Hurt");
            return blow != null && Between(_guest.InOrder("cos"), drop.T - FramesMs, blow.T).Any(first => first.F[0] == drop.F[0] && !_guest.SameFrame(first.T, drop.T)
                && Away(first.Num(1) - drop.Num(1), first.Num(2) - drop.Num(2)) <= Ring && (OfAStoppedCast(first) || OfAStateCutAsItBegan(first)));
        }

        private static double Away(double x, double y) => Math.Sqrt(x * x + y * y);
    }
}
