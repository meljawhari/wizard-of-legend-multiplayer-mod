using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What a screen showed until the host's word came, or while the time was slow, beside the same moment on the other (package VERSUSLEFT, moments-random-versus 2026-12-30_13-37-56 and
    // moments-random 2026-12-30_13-45-18). Each rule asks that both screens had the same thing in the same order, and bounds how long or how far by what the recording says.
    internal sealed partial class Comparer
    {
        // The host's wizard went from a blow straight into its signature. The word of that comes after the word of the blow, and a copy stands or shows the blow for that long: 77 ms in a frame
        // of 82 (138.8 s), 32 ms of a blow that the host never drew, as its wizard cast in the same frame (221.0 s). Null: it was not so, or it took longer than word and frame explain.
        private (Rec Host, Rec Guest)? SignatureOutOfTheStun(string slot, long t)
        {
            if (slot == _guest.Slot) return null;
            static bool IsSignature(Rec r) => r.F.Length > 2 && r.F[2] == "signature";
            List<Rec> mine = _guest.InOrder("wst", slot), its = _host.InOrder("wst", slot);
            int g = mine.FindIndex(r => r.T > t);
            if (g >= 0 && mine[g].F[0] == "Idle") g++; // it stood in between
            if (g < 0 || g >= mine.Count || !IsSignature(mine[g])) return null;
            int stun = g > 0 && mine[g - 1].F[0] == "Idle" ? g - 2 : g - 1;
            if (stun < 0 || mine[stun].F[0] != "Hurt") return null;
            int h = its.FindIndex(r => IsSignature(r) && r.F[0] == mine[g].F[0] && Math.Abs(r.T - mine[g].T) <= SameStepMs);
            if (h < 1 || its[h - 1].F[0] != "Hurt") return null;
            long late = mine[g].T - its[h].T;
            return late >= 0 && late <= _rules["wst"].GlimpseMs + RoundTrip(t) + _guest.LongestFrame(its[h].T, mine[g].T + 1) ? (its[h], mine[g]) : null;
        }

        private bool StoodBeforeTheWordOfASignature(Rec step) =>
            step.F[0] == "Idle" && SignatureOutOfTheStun(step.Key, step.T) is { } casts && step.T >= casts.Host.T - _rules["wst"].GlimpseMs;

        /// <summary>The last blow and the cast came in one frame there, so that blow was never drawn.</summary>
        private bool ShowsABlowThatTheSignatureHid(string key, string clip, long began, long ended)
        {
            if (key[0] != 'w' || clip != "Hurt" || SignatureOutOfTheStun(key[1..], began) is not { } casts) return false;
            return began >= casts.Host.T - StillMs && ended <= casts.Guest.T + StillMs
                && Between(_host.InOrder("wst", key[1..]), casts.Host.T - UsualFrameMs, casts.Host.T + 1).Any(r => r.F[0] == "Hurt");
        }

        // After a dash a wizard slides for a quarter of a second, and then runs on if its player still wants to. A signature slowed the time down 11 ms before the end of that slide on the screen of
        // the one who cast it, and 65 ms after it on the host: the slide lasted 0.74 s there, and its player had let go by its end (218.5 s).
        private bool SlidOnInSlowMotion(List<Rec> hostStates, Rec run, List<Rec> guestStates)
        {
            int h = IndexIn(hostStates, run);
            if (run.F[0] != "Run" || h < 1 || h + 1 >= hostStates.Count || hostStates[h - 1].F[0] != "PlayerSlide") return false;
            int g = guestStates.FindIndex(r => r.F[0] == "PlayerSlide" && Math.Abs(r.T - hostStates[h - 1].T) <= SameStepMs);
            return g >= 0 && g + 1 < guestStates.Count && guestStates[g + 1].F[0] == hostStates[h + 1].F[0] && guestStates[g + 1].F[0] == "Idle"
                && guestStates[g + 1].T > run.T && PutOffBySlowMotion(run.T, guestStates[g + 1].T);
        }

        // The game brings a wizard back out of a pit in 0.2 s, unseen: its body and its shadow are switched off. The first step goes by a clock that still says how far the last flight was, so one screen
        // may be there at once and the other halfway (107.2 s). The own wizard only, where the host's flight ends, in the same flight. The camera glides after it either way.
        private bool AheadOnTheFlightBack(string key, Rec g)
        {
            const double SamePlace = 0.5;
            if (key != _guest.Slot || g.F.Length <= 3 || g.F[3] != Carried) return false;
            var mine = _guest.InOrder("wst", key).LastOrDefault(r => r.T <= g.T);
            if (mine == null || mine.F[0] != Carried) return false;
            var its = _host.InOrder("wst", key);
            int h = its.FindIndex(r => r.F[0] == Carried && Math.Abs(r.T - mine.T) <= SameStepMs);
            if (h < 0) return false;
            long end = h + 1 < its.Count ? its[h + 1].T : long.MaxValue;
            return _host.InOrder("wiz", key).LastOrDefault(r => r.T >= its[h].T && r.T <= end) is { } last && last.F[3] == Carried
                && Math.Sqrt(Math.Pow(last.Num(0) - g.Num(0), 2) + Math.Pow(last.Num(1) - g.Num(1), 2)) <= SamePlace;
        }

        // Missiles leave a wizard that is on that flight. It goes up to 0.1 units in a millisecond, so a frame puts two screens 1.7 units apart. They leave quickly after one another, so some lay
        // within the limit of another one, and the two that were left were no pair: 3.9 units (330.2 s). Off along the way of the flight, by no more than it went in one frame.
        private bool LeftAWizardOnItsFlightBack(Rec h, Rec g, int place)
        {
            const int AroundMs = 100;
            const double Reach = 4.5, Beside = 0.3;
            foreach (string slot in _host.Of("wiz").Select(r => r.Key).Distinct())
            {
                if (!Flies(_host, h) || !Flies(_guest, g)) continue;
                var way = Between(_host.InOrder("wiz", slot), h.T - AroundMs, h.T + AroundMs).Where(r => r.F.Length > 3 && r.F[3] == Carried).ToList();
                if (!way.Exists(r => Far(r.Num(0) - h.Num(place), r.Num(1) - h.Num(place + 1)) <= Reach)) continue;
                double x = h.Num(place) - g.Num(place), y = h.Num(place + 1) - g.Num(place + 1), off = Far(x, y);
                for (int i = 1; i < way.Count; i++)
                {
                    double dx = way[i].Num(0) - way[i - 1].Num(0), dy = way[i].Num(1) - way[i - 1].Num(1), far = Far(dx, dy);
                    if (far <= Beside || way[i].T <= way[i - 1].T) continue;
                    if (Math.Abs(x * dy - y * dx) / far <= Beside && off <= far / (way[i].T - way[i - 1].T) * UsualFrameMs) return true;
                }

                bool Flies(Recording game, Rec at) => game.InOrder("wst", slot).LastOrDefault(r => r.T <= at.T)?.F[0] == Carried;
            }
            return false;

            static double Far(double x, double y) => Math.Sqrt(x * x + y * y);
        }

        /// <summary>One of these that has its partner on the other screen, a frame of such a flight away.</summary>
        private bool HasItsPartnerAlongAFlightBack(Rec one, List<Rec> others, bool onHost, int place) => others.Exists(o => Math.Abs(o.T - one.T) <= OneMomentMs
            && LeftAWizardOnItsFlightBack(onHost ? one : o, onHost ? o : one, place));

        // The line of a Lightning Dash grows for as long as its wizard dashes, and sparks at both ends as it goes. The host's wizard fell into a pit 5 ms into the dash, and the own one dashed on for 0.12 s,
        // until the word came: its line was longer, and its sparks 2.8 units off (92.3 s). Both lines have to be there, of the same dash, and to have lasted as long.
        private bool SparksOfADashThatAPitEnded(string name, Rec h, Rec g, double off)
        {
            const string Dash = "LightningDash", Line = "ShockLine", Spark = "LightningHitEffect";
            const int LineMs = 1500, SameLifeMs = 60;
            if (name != Spark || Begun(_host, h) is not { } there || Begun(_guest, g) is not { } here || Math.Abs(there.Began - here.Began) > SameStepMs) return false;
            long longer = here.Dashed - there.Dashed;
            return longer > 0 && Math.Abs((h.T - there.Line) - (g.T - here.Line)) <= SameLifeMs && off <= DashUnitsPerMs * longer;

            (long Began, long Dashed, long Line)? Begun(Recording game, Rec spark)
            {
                var states = game.InOrder("wst", _guest.Slot);
                int d = states.FindLastIndex(r => r.T <= spark.T && r.F[0] == Dash);
                if (d < 0 || d + 1 >= states.Count || states[d + 1].F[0] != "Fall" || spark.T - states[d].T > LineMs) return null;
                var line = Between(game.InOrder("prj"), states[d].T, states[d + 1].T + UsualFrameMs).LastOrDefault(r => r.F[0] == "w" + _guest.Slot && r.F[1] == Line);
                return line == null ? null : (states[d].T, states[d + 1].T - states[d].T, line.T);
            }
        }

        // The host's wizard was hit with the arrows of a Multi Shot still hanging before it, and they broke there. The own ones had shot off just before the word came, and broke where they had got to
        // (cast-back-arrows 2026-12-30_14-59-31, 13.5 s: 2.2 units, 0.07 s after they left). No further off than an arrow flies in that time: its trail, which went with it, says how long it was.
        private bool ArrowsThatBrokeAsTheWordCame(string name, Rec h, Rec g, double off)
        {
            const string Arrow = "MultiShotArrow", Puff = "WindWallHitEffect", Trail = "WindTrail";
            const double UnitsPerMs = 0.04;
            string body = "w" + _guest.Slot;
            if (name != Puff || !_guest.InOrder("gone", body).Exists(r => _guest.SameFrame(r.T, g.T) && r.F[0] == Arrow && r.F.Length > 3 && r.F[3] == "1")) return false;
            if (!Between(_host.InOrder("wst", _guest.Slot), h.T - UsualFrameMs, h.T + UsualFrameMs).Any(r => r.F[0] == "Hurt")) return false;
            var trails = _guest.InOrder("wipe", body).FindAll(r => _guest.SameFrame(r.T, g.T) && r.F[0] == Trail);
            return trails.Count > 0 && off <= UnitsPerMs * (trails.Max(r => r.Num(3)) * 1000 + 2 * UsualFrameMs);
        }

        // An arcana that is lifted first and thrown then gets its next level with the throw (Throw Boulder: 1, then 2). The host's wizard was hit before it threw, and the own one had thrown: the shot was taken
        // back, and the number stays until the next cast sets it to 1 (cast-back-rock 2026-12-30_15-00-58, 12.8 s). Nothing asks for it before. Only with the shot of that very cast taken back, a step more here than there, and read after the throw.
        private bool LevelOfAThrowThatWasTakenBack(string who, string unit, Rec g, long until)
        {
            const string Before = "s.", After = ".level", Lifted = "UseThrowBoulder";
            const int ReadWithinMs = 250 + 2 * UsualFrameMs; // numbers are read every 250 ms (SyncRecorder.StatInterval), so before the word or after it: 35 ms before, 34 and 177 ms after in three runs
            if (who != $"wizard in slot {_guest.Slot}" || unit != Before + Lifted + After) return false;
            string body = "w" + _guest.Slot;
            if (CastAt(_guest, g.T) is not { } here || CastAt(_host, here.Began + SameStepMs) is not { } there || Math.Abs(there.Began - here.Began) > SameStepMs) return false;
            var steps = StepsOf(_guest, here);
            if (steps.Count <= StepsOf(_host, there).Count || g.T < steps[^1].T || g.T > steps[^1].T + ReadWithinMs) return false;
            return Between(_guest.InOrder("back", body), steps[^1].T, here.Next).Any(r => r.F[0] == "Boulder") && (here.Next == long.MaxValue || until <= here.Next + ReadWithinMs);

            (long Began, long Next)? CastAt(Recording game, long at)
            {
                var casts = game.InOrder("wst", _guest.Slot).FindAll(r => r.F[0] == Lifted);
                int c = casts.FindLastIndex(r => r.T <= at);
                return c < 0 ? null : (casts[c].T, c + 1 < casts.Count ? casts[c + 1].T : long.MaxValue);
            }

            List<Rec> StepsOf(Recording game, (long Began, long Next) cast) =>
                Between(game.InOrder("atk"), cast.Began, cast.Next - 1).Where(r => r.F[0] == body && r.F[1] == Lifted).ToList();
        }
    }
}
