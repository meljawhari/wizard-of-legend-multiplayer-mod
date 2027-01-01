using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // A blow ends a cast in the frame in which it does its work, or one or two frames before. Each screen runs the cast by its own frames, so one had done the work and the other had not.
    // The guest's stands until the host's word of the blow is there; the mod then takes back what goes on (LateShots, CutBefore), and a puff, a sound or a circle that is out cannot be.
    // 90 of the 236 moments of soak-versus-4p 2026-12-29_22-02-09 are of this kind. For it to be that, all of this is asked:
    //   the same blow ended the same cast on both screens (by its number, else by the host's record of the hit), or the other screen's blow came before the cast could begin there
    //   the cast there had not run for as long as this one needed, by no more than the frame in which the blow came there
    //   this arcana leaves just such a thing at just that moment of its cast and that far from its wizard, in at least two and one of five of its other casts in the two recordings
    //   it struck nobody whom the other screen's did not, or nothing stayed of that (LeftNothing)
    //   it did not outlast its cast: a shot or a stroke is gone within two frames of the blow here, or the host's word took it; a circle fades
    // A helper or a wizard's number that stays is told by its own rule in any case.
    internal sealed partial class Comparer
    {
        private const int TwoFramesOfABlowMs = 35;

        /// <param name="what">A stroke, shot, effect, circle or sound that only one screen has.</param>
        private bool AtItsWorkAsTheBlowCame(Rec what, bool onHost)
        {
            const int LeastCasts = 2; // one can be chance
            const int OneOf = 5; // a thing of another's came 0 to 2 times in 150 casts; the second throw of a row that lasts as its player likes, in every fourth
            var (shown, other) = onHost ? (_host, _guest) : (_guest, _host);
            foreach (string slot in WizardsOf(shown))
            {
                if (!CanBeOf(what, slot) || EndedByABlow(shown, slot, what.T) is not { } mine || SameBlowThere(mine.Blow, shown, other) is not { } blow) continue;
                double needed = what.T - mine.Cast.T;
                if (RanUntil(other, slot, blow, mine.Cast) is not { } ran || !SlowedByTheTest(other, slot, blow.T) && needed < ran - Math.Max(UsualFrameMs, other.HeldUp(blow.T - LongestSlowMs, blow.T))) continue;
                if (StruckMore(shown, other, slot, what.T, mine.Blow.T) || !IsOverWith(what, mine.Blow, shown)) continue;
                var (times, casts, onOne) = LeavesIt(slot, mine.Cast, what, needed, shown, SlowedByTheTest(shown, slot, mine.Blow.T));
                if (onOne >= LeastCasts && OneOf * times >= casts) return true;
            }
            return false;
        }

        // What a cast leaves as it ends, whenever that is: the thump at the end of a dash, the last breath of a whirl, the smoke of a blast. The same blow ended it on both screens, but on the
        // host the cast had not begun yet or had not come that far, and there the end leaves nothing. One sound or puff in the very frame of the blow, which cannot be called back.
        // (soak-versus-4p 2026-12-30_08-25-10: a blast 862.7, a whirl 973.4 and a dash 1069.3 s.)
        // Only if this arcana leaves the same thing as it ends in at least two of its other casts, and the host's had run for a shorter time.
        private bool LeftAsItsCastEnded(Rec what)
        {
            const int LeastCasts = 2; // one can be chance
            const double AsFar = 1;
            if (what.Kind is not ("cos" or "snd") || what.F[0].StartsWith("Phantom", StringComparison.Ordinal) || what.F[0].StartsWith("Flash.", StringComparison.Ordinal)) return false;
            foreach (string slot in WizardsOf(_guest))
            {
                if (EndedByABlow(_guest, slot, what.T) is not { } mine || !_guest.SameFrame(mine.Blow.T, what.T) || SameBlowThere(mine.Blow, _guest, _host) is not { } blow) continue;
                if (RanUntil(_host, slot, blow, mine.Cast) is not { } ran || ran >= mine.Blow.T - mine.Cast.T) continue;
                double off = FromItsWizard(_guest, slot, what);
                bool IsThisOne(Rec c) => c.Key == slot && Math.Abs(c.T - mine.Cast.T) <= SameStepMs;
                int AsItEnds(Recording game) => CastsOf(game, mine.Cast.F[0]).Count(c => !IsThisOne(c.Cast) && game.OfItsFrame(game.InOrder(what.Kind), c.Cast.T + c.Lasted)
                    .Any(r => NameOf(r, c.Cast.Key) == NameOf(what, slot) && Math.Abs(FromItsWizard(game, c.Cast.Key, r) - off) <= AsFar));
                if (Math.Max(AsItEnds(_host), AsItEnds(_guest)) >= LeastCasts) return true;
            }
            return false;
        }

        /// <summary>It did not go on after the blow that ended its cast here: gone with it, or taken back by the host's word.</summary>
        private bool IsOverWith(Rec what, Rec blow, Recording shown)
        {
            const int FadesMs = 80;   // 64 to 68 on all screens
            const int DartBreaksMs = 250;
            string slot = "w" + blow.Key;
            // The game breaks the last dart of a wizard that gets hurt (Player.AirDartBasic.OnExit): from then on it strikes nobody, and its pieces are gone a quarter of a second later
            // (AirDart.ResetProjectile). Seen 238 to 260 ms after the blow: playthrough-earth 2026-12-29_20-50-34, 1057.7, 1164.0 and 1237.2 s.
            bool IsTheDartThatBreaks() => what.F[1] == "AirDart" && blow.F[0] == "Hurt"
                && !Between(shown.InOrder("prj"), what.T + 1, blow.T).Any(r => r.F[0] == slot && r.F[1] == "AirDart");
            bool TakenByTheWord() => shown == _guest && (Between(_guest.InOrder("gone", slot), what.T, blow.T + TwoFramesOfABlowMs).Any(r => r.F.Length > 3 && r.F[3] == "1")
                || Between(_guest.InOrder("back", slot), what.T, blow.T + TwoFramesOfABlowMs).Any());
            // The box of a stroke strikes as it appears and is put away after a time of its own, 0.1 to 1 s, whatever becomes of the wizard; nobody sees it (UseWaterBlast, UsePiercingShock).
            // Only if it is the cast that the blow ended: phantoms, bombs and boomerangs that are on their way strike all the same, and one stroke of theirs too many is a difference.
            // One that moved goes on striking.
            bool StoodAndStruckNoMore(Rec end)
            {
                const double Stood = 0.3;
                return shown.InOrder("wst", blow.Key).FindLast(r => r.T <= what.T)?.F[0] == what.F[1] && end.F.Length > 1
                    && Math.Abs(end.Num(0) - what.Num(2)) <= Stood && Math.Abs(end.Num(1) - what.Num(3)) <= Stood
                    && !StruckMore(shown, shown == _host ? _guest : _host, blow.Key, what.T, end.T);
            }
            switch (what.Kind)
            {
                // Or in the very next frame, however long that was: a friend's spinner came 1 ms before the word of the blow and went 43 ms after it, with one frame of 42 ms between
                // (versus-match 2026-12-30_14-17-43, 46.7 s).
                case "prj": return EndOf(shown, what) is { } shot && (shot.T <= blow.T + TwoFramesOfABlowMs || shown.AtMostAFrame(blow.T, shot.T)) || EndOf(shown, what) is { } dart && dart.T <= blow.T + TwoFramesOfABlowMs + (IsTheDartThatBreaks() ? DartBreaksMs : 0) || TakenByTheWord();
                case "atk": return EndOf(shown, what) is not { } stroke || stroke.T <= blow.T + TwoFramesOfABlowMs || TakenByTheWord() || StoodAndStruckNoMore(stroke);
                case "warn": return EndOf(shown, what) is { } circle && circle.T <= blow.T + FadesMs;
                case "cos": return !what.F[0].StartsWith("Phantom", StringComparison.Ordinal) || TakenByTheWord(); // it would strike a moment later
                default: return true;
            }
        }

        // A phantom rogue runs at an enemy by itself on every screen. That enemy had died on the host, and the guest's phantom, which had come while it still stood here, struck once more, at
        // nobody (playthrough-earth 2026-12-29_20-50-34, 577.8 s: dead there 219 ms before the stroke, here 104; 585.4 s: 105 ms before it, here 59 after).
        // Only if the phantom came before the guest knew of the death, and the stroke hurt nobody. Its sound belongs to it.
        private bool PhantomStruckOneThatHadDied(Rec what)
        {
            const int StaysMs = 600, SoundMs = 120;
            const double Beside = 4.1, OfOne = 1.1;
            if (what.Kind == "snd")
                return what.F[0] == "RogueAttack" && Between(_guest.InOrder("atk"), what.T - SoundMs, what.T + SoundMs)
                    .Any(a => a.F[1] == "UsePhantomRoguesBasic" && Far(a, 2, what, 1) <= OfOne && PhantomStruckOneThatHadDied(a));
            if (what.F[1] != "UsePhantomRoguesBasic" || !what.F[0].StartsWith('w')) return false;
            if (_guest.WithinAFrameOf(_guest.InOrder("hit"), what.T).Any(h => h.F.Length > 2 && h.F[2] == what.F[0])) return false;
            var phantom = Between(_guest.InOrder("cos"), what.T - StaysMs, what.T).FirstOrDefault(c => c.F[0].StartsWith("PhantomRogue", StringComparison.Ordinal) && Far(c, 1, what, 2) <= Beside);
            return phantom != null && _hostSpawns.Any(e => Dies(_host, e.Key) is { } there && Dies(_guest, e.Key) is { } here
                && there > phantom.T && there <= what.T && here > there && here - there <= SameStepMs
                && _guest.InOrder("ene", e.Key).LastOrDefault(p => p.T <= here) is { } at && Far(at, 0, what, 2) <= Beside);

            long? Dies(Recording game, string id) => Between(game.InOrder("edie", id), what.T - StaysMs, what.T + StaysMs).FirstOrDefault()?.T;
        }

        private static IEnumerable<string> WizardsOf(Recording game) => game.Of("wst").Select(r => r.Key).Distinct();

        // Where the owner is written: 0 the wizard, 1 the name, 2 and 3 the place. An effect and a sound have only their name and place.
        private static bool HasOwner(Rec what) => what.Kind is "atk" or "prj" or "warn";
        private static string NameOf(Rec what, string slot) => what.F[HasOwner(what) ? 1 : 0].Replace("Player" + slot, "Player", StringComparison.Ordinal);
        private static bool CanBeOf(Rec what, string slot) => !HasOwner(what) || what.F[0] == "-" || what.F[0] == "w" + slot;

        private double FromItsWizard(Recording game, string slot, Rec what)
        {
            int x = HasOwner(what) ? 2 : 1;
            if (what.Kind == "snd" && what.F[1] == "0.00" && what.F[2] == "0.00") return 0; // heard everywhere
            return what.F.Length > x + 1 && PlaceAt(game.InOrder("wiz", slot), what.T) is var (atX, atY) ? Math.Sqrt(Math.Pow(what.Num(x) - atX, 2) + Math.Pow(what.Num(x + 1) - atY, 2)) : double.MaxValue;
        }

        // A wizard that parries is taken out of its cast as by a blow (the relic for parries in the middle of one).
        private const string Parries = "PlayerParry";

        private static bool IsCast(Rec state) => !IsStruck(state) && state.F[0] is not (Parries or "Idle" or "Run" or "PlayerSlide" or "Paused");

        // The cast that was going on at that moment, and the blow that ended it within a moment.
        private (Rec Cast, Rec Blow)? EndedByABlow(Recording game, string slot, long t)
        {
            var states = game.InOrder("wst", slot);
            int next = FirstAtOrAfter(states, t);
            // A thing of the frame of the blow can be written after it.
            if (next > 0 && IsStruck(states[next - 1]) && game.SameFrame(states[next - 1].T, t)) next--;
            while (next < states.Count && next > 0 && states[next].F[0] == states[next - 1].F[0]) next++; // the next swing of the same row
            // The cast can be written after what it made in its first frame.
            if (next < states.Count && IsCast(states[next]) && game.SameFrame(states[next].T, t)) next++;
            if (next == 0 || next >= states.Count || states[next].F[0] is not ("Hurt" or "Frozen" or "Dead" or Parries) || states[next].T - t > SameStepMs || !IsCast(states[next - 1])) return null;
            return (BeginningOf(states, next - 1), states[next]);
        }

        private static Rec BeginningOf(List<Rec> states, int at)
        {
            while (at > 0 && states[at - 1].F[0] == states[at].F[0]) at--;
            return states[at];
        }

        // The same blow on the other screen: every screen writes its number; ice and death have none, and there the host's record of the hit stands for it.
        private Rec? SameBlowThere(Rec blow, Recording shown, Recording other)
        {
            // A guest's wizard parries by the host's word alone.
            if (blow.F[0] == Parries) return Between(other.InOrder("wst", blow.Key), blow.T - SameStepMs, blow.T + SameStepMs).Where(r => r.F[0] == Parries).OrderBy(r => Math.Abs(r.T - blow.T)).FirstOrDefault();
            var number = shown.OfItsFrame(shown.InOrder("blow", blow.Key), blow.T).FirstOrDefault();
            if (number != null)
            {
                var there = Between(other.InOrder("blow", blow.Key), blow.T - SameStepMs, blow.T + SameStepMs).FirstOrDefault(r => r.F[0] == number.F[0]);
                return there == null ? null : other.OfItsFrame(other.InOrder("wst", blow.Key), there.T).FirstOrDefault(r => r.F[0] is "Hurt" or "Frozen" or "Dead");
            }
            var state = Between(other.InOrder("wst", blow.Key), blow.T - SameStepMs, blow.T + SameStepMs).Where(r => r.F[0] == blow.F[0]).OrderBy(r => Math.Abs(r.T - blow.T)).FirstOrDefault();
            var onTheHost = other == _host ? state : blow;
            return onTheHost != null && _host.WithinAFrameOf(_host.InOrder("hit", "w" + blow.Key), onTheHost.T).Any() ? state : null;
        }

        // stun-edge plays a cast slower on the screens of the others, so that the blow comes first there, and that screen says from when until when. How long it had run says nothing then.
        private static bool SlowedByTheTest(Recording there, string slot, long blow)
        {
            var said = there.InOrder("apart").FindAll(r => r.Key == "cast" && r.Num(0).ToString("0") == slot);
            int begin = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= blow);
            return begin >= 0 && begin + 1 < said.Count && said[begin + 1].Num(1) == 0 && said[begin + 1].T >= blow;
        }

        // How long this cast had run there when the blow came: not at all if the blow was there before it. Null if there is something else about it.
        private static double? RanUntil(Recording there, string slot, Rec blow, Rec cast)
        {
            var states = there.InOrder("wst", slot);
            int at = states.IndexOf(blow);
            while (at > 0 && IsStruck(states[at - 1]) && there.SameFrame(states[at - 1].T, states[at].T)) at--; // several blows of one frame
            if (at > 0 && states[at - 1].F[0] == cast.F[0])
            {
                var its = BeginningOf(states, at - 1);
                return Math.Abs(BegunLater(its, cast, there)) <= SameStepMs ? blow.T - its.T : null;
            }
            return blow.T - cast.T <= TwoFramesOfABlowMs + UsualFrameMs * 2 && !Between(states, cast.T - SameStepMs, blow.T + SameStepMs).Any(r => r.F[0] == cast.F[0]) ? 0 : null;
        }

        // It struck somebody whom the other screen's did not, and something of that stayed. A guest shows spark, sound and flash of its own hits at once; number, health, stun and push are
        // the host's word. In 32 recordings the host never had 1361 of 45780 own hits, on wizards mostly (410 of 559) because a blow
        // had ended the cast there, and none of them left anything: the same health on both screens, no stun, no number.
        private bool StruckMore(Recording shown, Recording other, string slot, long from, long blow)
        {
            string by = "w" + slot;
            List<Rec> Hits(Recording game, long first, long last) => Between(game.InOrder("hit"), first, last).Where(r => r.Key != by && r.F.Length > 2 && r.F[2] == by).ToList();
            return Hits(shown, from - UsualFrameMs, blow + TwoFramesOfABlowMs).Exists(mine => !Hits(other, mine.T - SameStepMs, mine.T + SameStepMs).Exists(its => its.Key == mine.Key) && !LeftNothing(mine));
        }

        // The spark of an own hit that the host never had promises something that does not come. A single one is allowed (LeftNothing), so many are a fault of their own: in 32 recordings of 29 and
        // 30 December it were 559 of 15625 on wizards and 802 of 30155 on enemies; in one recording with 200 hits or more at most 6.4 and 4.3 in a hundred.
        // On wizards most of them have one known cause, which is no fault: a blow struck the own wizard on the host just before its cast could hit there, and the guest hears of it a trip
        // later. Two who strike at each other in one rhythm repeat that for as long as they do (versus-match 2026-12-30_18-37-54, slot 2: 17 of 28; without them the recordings of 51 guests
        // in versus had 4.3 in a hundred at most, with them 10.9). These are told of (StruckBeforeItCouldHit) and not counted, and the limit for the others is 6 instead of 10.
        // On enemies it is the same, and one spin or Ice Chakram strikes up to twelve of them at once: 31 of 320 (versus-match-chaos 2027-01-01_06-46-31, slot 1), 30 of them so, in ten moments. Without
        // these the recordings of 181 guests had 5.3 in a hundred at most, so that limit is 6 now instead of 7.
        private void PromisesNotKept(Rule rule)
        {
            const int SameHitMs = 500; // as it was measured
            string own = "w" + _guest.Slot;
            foreach (var (kind, whom, most) in new[] { ('w', "wizards", rule.NeverOnWizardsPercent), ('e', "enemies", rule.NeverOnEnemiesPercent) })
            {
                var hits = _guest.Of("hit").Where(r => r.Key[0] == kind && r.Key != own && r.F.Length > 2 && r.F[2] == own && Time.Steady(r.T, rule.WithinMs)).ToList();
                if (hits.Count == 0 || hits.Count < rule.LeastHits) continue;
                var never = hits.FindAll(r => !Between(_host.InOrder("hit", r.Key), r.T - SameHitMs, r.T + SameHitMs).Any(h => h.F.Length > 2 && h.F[2] == own));
                never.RemoveAll(r => By(r, StruckBeforeItCouldHit(r)));
                if (100.0 * never.Count / hits.Count > most)
                    Report("hit", never[0].T, $"{never.Count} of the guest's own {hits.Count} hits on {whom} never were one on the host (limit {most} %): spark, sound and flash that promised nothing");
            }
        }

        // The host's own wizard of this guest was struck within a trip and two frames of this hit, and the guest shows the very same blow.
        private bool StruckBeforeItCouldHit(Rec hit)
        {
            double near = RoundTrip(hit.T) + UsualFrameMs * 2;
            return _host.InOrder("wst", _guest.Slot).Any(b => b.F[0] is "Hurt" or "Frozen" or "Dead" && Math.Abs(b.T - hit.T) <= near && SameBlowThere(b, _host, _guest) != null);
        }

        // Of the one who was struck: the same health on both screens a moment later, and no stun that only one screen has.
        private bool LeftNothing(Rec hit)
        {
            const int SettledMs = 700, ReadMs = 300; // the news, and health is read a few times a second while blow follows blow
            string kind = hit.Key[0] == 'w' ? "wst" : hit.Key[0] == 'e' ? "est" : "";
            if (kind == "") return true; // a thing of the room, each screen's own
            List<string> HealthThen(Recording game)
            {
                var all = game.InOrder("hp", hit.Key);
                int at = FirstAtOrAfter(all, hit.T + SettledMs - ReadMs + 1) - 1;
                return all.Skip(Math.Max(0, at)).TakeWhile(r => r.T <= hit.T + SettledMs + ReadMs).Select(r => r.F[0]).ToList();
            }
            List<string> there = HealthThen(_host), here = HealthThen(_guest);
            if ((there.Count > 0 || here.Count > 0) && !there.Intersect(here).Any()) return false;
            bool Stunned(Recording game, long first, long last) => Between(game.InOrder(kind, hit.Key[1..]), first, last).Any(r => r.F[0] is "Hurt" or "Frozen");
            return !Stunned(_guest, hit.T, hit.T + TwoFramesOfABlowMs) || Stunned(_host, hit.T - SameStepMs, hit.T + SameStepMs);
        }

        private readonly Dictionary<(Recording, string, string), List<(string Slot, Rec Cast, double Needed, double Off)>> _leavings = new();
        private readonly Dictionary<(Recording, string), List<(Rec Cast, long Lasted)>> _castsOf = new();

        // In how many of this arcana's other casts, by any wizard on either screen, it left the same thing at the same moment and as far away, and how many of them lasted that long.
        private (int Times, int Casts, int OnOneScreen) LeavesIt(string slot, Rec cast, Rec what, double needed, Recording shown, bool slowed)
        {
            const int SameMomentMs = 50;
            const double AsFar = 1;
            const double Slower = 0.7; // the slowest that stun-edge plays a cast: 0.75. Others that it did not slow leave the same thing sooner by as much
            string state = cast.F[0], name = NameOf(what, slot);
            double soonest = slowed ? needed * Slower : needed;
            double off = FromItsWizard(shown, slot, what);
            int times = 0, casts = 0, onOne = 0; // each cast is on both screens, so one cast counts twice in the first two
            foreach (var game in new[] { _host, _guest })
            {
                bool IsThisOne(Rec c) => c.Key == slot && Math.Abs(c.T - cast.T) <= SameStepMs;
                casts += CastsOf(game, state).Count(c => !IsThisOne(c.Cast) && c.Lasted >= soonest);
                int here = Leavings(game, what.Kind, name).Where(l => l.Cast.F[0] == state && !IsThisOne(l.Cast) && l.Needed >= soonest - SameMomentMs && l.Needed <= needed + SameMomentMs && Math.Abs(l.Off - off) <= AsFar)
                    .Select(l => l.Cast).Distinct().Count();
                times += here;
                onOne = Math.Max(onOne, here);
            }
            return (times, casts, onOne);
        }

        private List<(Rec Cast, long Lasted)> CastsOf(Recording game, string state)
        {
            if (_castsOf.TryGetValue((game, state), out var known)) return known;
            var all = new List<(Rec, long)>();
            foreach (string slot in WizardsOf(game))
            {
                var states = game.InOrder("wst", slot);
                for (int i = 0, next; i < states.Count; i = next)
                {
                    for (next = i + 1; next < states.Count && states[next].F[0] == states[i].F[0];) next++;
                    if (states[i].F[0] == state && next < states.Count) all.Add((states[i], states[next].T - states[i].T));
                }
            }
            return _castsOf[(game, state)] = all;
        }

        // Each thing of that name in the recording, with every cast that was going on then.
        private List<(string Slot, Rec Cast, double Needed, double Off)> Leavings(Recording game, string kind, string name)
        {
            if (_leavings.TryGetValue((game, kind, name), out var known)) return known;
            var all = new List<(string, Rec, double, double)>();
            foreach (string slot in WizardsOf(game))
            {
                var states = game.InOrder("wst", slot);
                foreach (var thing in game.InOrder(kind).Where(r => CanBeOf(r, slot) && NameOf(r, slot) == name))
                {
                    int at = FirstAtOrAfter(states, thing.T);
                    if (at == states.Count || states[at].T > thing.T && !(IsCast(states[at]) && game.SameFrame(states[at].T, thing.T))) at--;
                    if (at < 0 || !IsCast(states[at])) continue;
                    var cast = BeginningOf(states, at);
                    all.Add((slot, cast, thing.T - cast.T, FromItsWizard(game, slot, thing)));
                }
            }
            return _leavings[(game, kind, name)] = all;
        }
    }
}
