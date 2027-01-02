using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What the host's enemy showed for so short a time that no copy can be asked for it.
    internal sealed partial class Comparer
    {
        // An enemy with 10 health got three blows of 7 in one frame. The host tells of a state as it changes, and it changed to Hurt between the first and the second: 3 was true then, and every guest
        // showed it until its copy fell, 62 to 82 ms later. The recorder looks once a frame and had only 0 (versus-match-chaos 2027-01-01_20-01-42, 130.3 s). Only what the blows of that frame leave one
        // after the other, and only until the word after the next can have brought the rest.
        private bool HealthBetweenTwoBlowsOfOneFrame(Rec shown, List<Rec> host, List<Rec> guest)
        {
            const int TwoSendingsMs = 100;
            if (!shown.Key.StartsWith('e')) return false;
            int at = guest.IndexOf(shown);
            if (at < 0 || at + 1 >= guest.Count || guest[at + 1].T - shown.T > TwoSendingsMs + UsualFrameMs) return false;
            int h = host.FindLastIndex(r => r.T <= shown.T + UsualFrameMs); // the guest's clock is about the host's
            if (h < 1 || shown.T - host[h].T > _rules["hp"].WithinMs || guest[at + 1].Num(0) != host[h].Num(0)) return false;
            double left = host[h - 1].Num(0);
            var blows = _host.OfItsFrame(_host.InOrder("hit", shown.Key), host[h].T).ToList();
            foreach (var blow in blows.Take(blows.Count - 1))
                if ((left -= blow.Num(0)) == shown.Num(0)) return left > 0;
            return false;
        }

        // The whole computer stood still for 430 ms. The host's enemy had just begun to chase and was struck as that was over, so its chase lasted for 477 ms and was hardly seen to move; the copies began
        // theirs in the first frame after it and had it for 12 ms, a glimpse, and the next chase was taken for it (versus-match-chaos 2027-01-01_20-01-42, 148.6 s, all three guests). Only if the host's
        // was no longer than that frame and a glimpse, and the guest's stood right before the same blow, as late as its own long frame made it.
        private bool StoodInTheSameStandstill(List<Rec> allHost, Rec r, List<Rec> allGuest, Dictionary<Rec, Rec> pairOf)
        {
            const int LagMs = 100;
            int i = IndexIn(allHost, r), glimpse = _rules["est"].GlimpseMs;
            if (i + 1 >= allHost.Count || IsBlow(r) || !IsBlow(allHost[i + 1])) return false;
            long ended = allHost[i + 1].T;
            double stood = _host.LongestFrame(r.T, ended);
            if (stood < LongMs || ended - r.T - stood > glimpse + UsualFrameMs) return false;
            var blow = allHost.Skip(i + 1).TakeWhile(b => IsBlow(b) && _host.SameFrame(b.T, ended)).FirstOrDefault(pairOf.ContainsKey);
            if (blow == null) return false;
            int g = IndexIn(allGuest, pairOf[blow]) - 1;
            if (g < 0 || allGuest[g].F[0] != r.F[0]) return false;
            double here = _guest.LongestFrame(r.T, allGuest[g].T);
            return here >= LongMs && ended - r.T - here <= glimpse && allGuest[g].T - r.T - here <= LagMs;
        }

        // An aim line belongs to a state, and est leaves out a state shorter than its glimpse. BegunAndStopped asks for the first moment of the state, as what comes later has
        // struck; a line never strikes. An archer went on after 34 ms, and its line came 22 ms after its state, in one slow frame (playthrough-loop
        // 2026-12-28_17-12-09, 1199.1 s).
        private bool DrawnInAGlimpse(Rec warning)
        {
            if (warning.Kind != "warn" || !warning.F[0].StartsWith('e')) return false;
            var states = _host.InOrder("est", warning.F[0].Substring(1));
            int i = states.FindLastIndex(r => r.T <= warning.T);
            return i >= 0 && i + 1 < states.Count && !IsBlow(states[i]) && states[i + 1].T - states[i].T <= _rules["est"].GlimpseMs;
        }

        // The last boss makes an orb every half second, whose line shows where its beam will go. The first beam that strikes a wizard ends them all, and those to come
        // (FinalBossChaosBeamState.StopBeams). On the host the third line stood for 67 ms then and never became a beam. On one guest his attack was 0.1 s behind, and the word
        // of the blow came 18 ms before that line was due (last-boss 2026-12-30_00-09-53, 38.1 s). Only if the line before it ended with it on the host, and here
        // before the missing one was due, by how much later the line before it had come.
        private bool LineOfABeamStoppedBeforeIt(Rec warning)
        {
            const string Beam = "FinalBossChaosBeam";
            const int ApartMs = 1000; // the lines: 0.5 s and a slow frame
            const double SamePlace = 0.1;
            if (!IsAimLine(warning) || EndOf(_host, warning) is not { } end) return false;
            if (!Between(_host.InOrder("atk"), warning.T - ApartMs, end.T).Any(a => a.F[1] == Beam) || !Between(_guest.InOrder("atk"), warning.T - ApartMs, end.T + _rules["warn"].WithinMs).Any(a => a.F[1] == Beam)) return false;
            var before = Between(_host.InOrder("warn"), warning.T - ApartMs, warning.T - 1).LastOrDefault(SameLine);
            if (before == null || EndOf(_host, before) is not { } with || !_host.SameFrame(with.T, end.T)) return false;
            var here = _guest.InOrder("warn").Where(SameLine).MinBy(r => Math.Abs(r.T - before.T));
            return here != null && Math.Abs(here.T - before.T) <= _rules["warn"].WithinMs && EndOf(_guest, here) is { } stopped
                && stopped.T <= warning.T + (here.T - before.T) + _guest.LongestFrame(here.T, stopped.T);

            bool SameLine(Rec r) => IsAimLine(r) && r.F[0] == warning.F[0] && Math.Abs(r.Num(2) - warning.Num(2)) <= SamePlace && Math.Abs(r.Num(3) - warning.Num(3)) <= SamePlace;
        }

        // The laser of a cyclops has no owner in the recording. One was struck 15 ms after it had drawn its line, and the line was there for 18 ms; the guest was told of
        // the blow only (playthrough-loop 2026-12-29_21-47-35, 569.6 s). Only a line above an enemy whose attack began in that frame and ended by a blow within a glimpse,
        // and only if the copy never began that attack there.
        private bool LineOfOneThatWasStruckAtOnce(Rec warning)
        {
            const double Beside = 1.6; // it begins 1.3 above its place, half a unit to a side
            if (warning.Kind != "warn" || warning.F[0] != "-" || warning.F[1] != "LaserLine") return false;
            long glimpse = _rules["est"].GlimpseMs, within = _rules["est"].WithinMs;
            foreach (var began in _host.OfItsFrame(_host.InOrder("est"), warning.T).Where(r => !IsBlow(r) && r.T <= warning.T))
            {
                if (!(PlaceAt(_host.InOrder("ene", began.Key), warning.T) is var (x, y)) || Math.Pow(warning.Num(2) - x, 2) + Math.Pow(warning.Num(3) - y, 2) > Beside * Beside) continue;
                var states = _host.InOrder("est", began.Key);
                int i = states.IndexOf(began);
                if (i + 1 >= states.Count || !IsBlow(states[i + 1]) || states[i + 1].T - began.T > glimpse) continue;
                if (!Between(_guest.InOrder("est", began.Key), began.T - glimpse, states[i + 1].T + within).TakeWhile(r => !IsBlow(r)).Any(r => r.F[0] == began.F[0])) return true;
            }
            return false;
        }

        // BegunAndStopped is for an attack in the first moment of its state. A knight's was written down 6 ms after its state, in the same slow frame, and two wizards
        // struck it 26 ms later: the guest was told of the blow only (spells-chaos 2026-12-29_00-09-47, 115.1 s). Later than within one frame it is another moment of
        // the attack. It must have hurt nobody, and the guest must have shown the blow and not that state.
        private bool StruckNobodyInAGlimpse(Rec attack)
        {
            if (attack.Kind != "atk" || !attack.F[0].StartsWith('e')) return false;
            string id = attack.F[0].Substring(1);
            var states = _host.InOrder("est", id);
            int i = states.FindLastIndex(r => r.T <= attack.T);
            if (i < 0 || i + 1 >= states.Count || !_host.SameFrame(states[i].T, attack.T) || IsBlow(states[i]) || !IsBlow(states[i + 1]) || states[i + 1].T - states[i].T > _rules["est"].GlimpseMs) return false;
            if (Between(_host.InOrder("hit"), attack.T, states[i + 1].T).Any(h => h.F[2] == attack.F[0])) return false;
            var there = Between(_guest.InOrder("est", id), states[i].T - _rules["est"].GlimpseMs, states[i + 1].T + _rules["est"].WithinMs).ToList();
            return there.Any(r => r.F[0] == states[i + 1].F[0]) && !there.TakeWhile(r => !IsBlow(r)).Any(r => r.F[0] == states[i].F[0]);
        }

        // An orb of the last boss first shows where its lasers will go, and they hurt nobody then. They go with it. One was struck down 14 ms after they had
        // come, so they stood in one picture, and the copies fell a frame earlier in their attack (the same run, 2089.6 s, both guests).
        // With their boss they are gone at once and never in the state Dead: lines that stood for 23 ms (last-boss-3 2027-01-01_03-47-26, 37.5 s, both guests).
        private bool LinesOfAnOrbThatFellAtOnce(Rec attack)
        {
            const double BesideIt = 1.5; // half a unit around its middle, which is one above its place
            if (attack.Kind != "atk" || attack.F[0] != "-" || attack.F[1] != "NeutralLaserOrbAttack") return false;
            foreach (var orb in _hostSpawns)
            {
                if (orb.LastOrDefault(r => r.T <= attack.T)?.F[0] != "LaserOrb") continue;
                IEnumerable<Rec> Falls(Recording game, long from, long to) => Between(game.InOrder("est", orb.Key), from, to).Where(r => r.F[0] == "Dead").Concat(Between(game.InOrder("edie", orb.Key), from, to));
                if (!(Falls(_host, attack.T, attack.T + _rules["est"].GlimpseMs).FirstOrDefault() is { } fell)) continue;
                if (!(_host.InOrder("ene", orb.Key).LastOrDefault(r => r.T <= fell.T) is { } at)
                    || Math.Sqrt(Math.Pow(at.Num(0) - attack.Num(2), 2) + Math.Pow(at.Num(1) - attack.Num(3), 2)) > BesideIt) continue;
                if (Falls(_guest, fell.T - _rules["est"].WithinMs, fell.T + _rules["est"].WithinMs).Any()) return true;
            }
            return false;
        }

        // A wizard's chaos minion began to wind up and was struck down 15 ms later, before it fired: the copy fell with the blow and never came to it
        // (helpers 2026-12-28_19-36-48, 29.0 s). Only if a helper beside the attack was hit then on both screens, and neither has shown it since.
        private bool OfAHelperThatFellAtOnce(Rec attack)
        {
            const double BesideIt = 1.5;
            if (attack.Kind != "atk" || !attack.F[0].StartsWith('w')) return false;
            long glimpse = _rules["est"].GlimpseMs, within = _rules["est"].WithinMs;
            foreach (var hit in Between(_host.InOrder("hit"), attack.T, attack.T + glimpse).Where(r => r.Key.StartsWith('e')))
            {
                string its = "h" + hit.Key.Substring(1);
                bool ShownSince(Recording game, long since) => new[] { "pic", "move" }.Any(kind => game.InOrder(kind, its).Exists(r => r.T > since));
                if (!_host.InOrder("pic", its).Exists(r => r.T <= hit.T) || ShownSince(_host, hit.T)) continue;
                if (!Between(_host.InOrder("cos"), hit.T, hit.T + glimpse).Any(r => r.F[0] == "Flash." + hit.Key
                    && Math.Sqrt(Math.Pow(r.Num(1) - attack.Num(2), 2) + Math.Pow(r.Num(2) - attack.Num(3), 2)) <= BesideIt)) continue;
                var fell = Between(_guest.InOrder("dmg", hit.Key), hit.T - within, hit.T + within).LastOrDefault();
                if (fell != null && !ShownSince(_guest, fell.T)) return true;
            }
            return false;
        }

        // A summoner's orb woke on the host, aimed at once and was hit 78 ms later. The copies woke as the word came, and the blow, which is shown at once,
        // was there 16 and 40 ms after that: they never came to the aiming (the same run, 1210.7 s, both guests). Only if the host's began within a
        // frame of its waking, and the copy woke later than the host's and was hit within a glimpse.
        private bool HitAsItWoke(string id, long began)
        {
            var states = _host.InOrder("est", id);
            int i = states.FindLastIndex(r => r.T <= began);
            if (i < 0 || i + 1 >= states.Count || IsBlow(states[i]) || !IsBlow(states[i + 1])) return false;
            long within = _rules["est"].WithinMs, glimpse = _rules["est"].GlimpseMs;
            if (!_host.InOrder("wake", id).Exists(r => _host.AtMostAFrame(Math.Min(r.T, states[i].T), Math.Max(r.T, states[i].T)))) return false;
            var late = _guest.InOrder("wake", id).Find(r => r.T >= states[i].T && r.T <= states[i].T + within);
            return late != null && Between(_guest.InOrder("est", id), late.T, late.T + glimpse).Any(r => r.F[0] == states[i + 1].F[0]);
        }

        // A laser orb whose way is over, or that found none, leaves its standing for its standing (LaserOrbRoamState.ExitTransition changes into its own state): such a beginning looks like nothing at all,
        // and a copy takes only the newest state from the host. So the host's needs no partner as long as the copy stands then, too, or comes to stand as late as it may. Before, each place in which
        // a copy lacked one had its own rule: as it woke (attack-meets-4 2026-12-29_15-09-22, 183.5 s), once more after that (2026-12-30_20-48-45, 196.4 s), two within one message (2026-12-31_12-28-00,
        // 185.7 s), a floor that was left (2027-01-01_07-29-34, 205.6 s), and a death 87 ms after the copy's and 118 ms after the host's (07-51-36, 418.0 s). Only standing: a second attack is one more.
        // Where it goes, its picture and what it does next have rows of their own.
        private bool StandsAnew(Rec step, List<Rec> shown, List<Rec> copy)
        {
            const string Standing = "Idle";
            int i = IndexIn(shown, step);
            if (i < 1 || step.F[0] != Standing || shown[i - 1].F[0] != Standing) return false;
            int stands = copy.FindLastIndex(r => r.F[0] == Standing && r.T <= step.T + _rules["est"].WithinMs);
            return stands >= 0 && (stands + 1 == copy.Count || copy[stands + 1].T >= step.T);
        }

        // Of a laser orb such a beginning is no step at all, on either screen: how often it stood anew is counted nowhere. The host's stood anew four times in 0.2 s, and its copy five times, bunched by the
        // messages and by a word that the test held: one of each was left over, 2 s apart, and the last was "in a different order" (attack-meets-4 2027-01-01_10-03-34, 185.1 s).
        private List<Rec> OneStand(Life its, List<Rec> states) => KindOf(its.Prefab) != "LaserOrb" ? states
            : states.Where((r, i) => !By(r, i > 0 && r.F[0] == "Idle" && states[i - 1].F[0] == "Idle", "StandsAnew")).ToList();

        // What its picture shows of that: it begins again. The recorder sees it only if enough of the picture had passed. The host's had stood for 32 ms each time, the copy for 83 (the same run, 183.3 s). Only as the
        // orb stood anew on that screen, and if it did so on the host at about that time, too; one of the host's that no message told only needs a copy that stands.
        private bool BeganAgainAsItStoodAnew(string key, string clip, long began, bool onGuest)
        {
            if (key[0] != 'e' || clip != "Idle" || KindOf(_hostSpawns[key[1..]].FirstOrDefault()?.F[0] ?? "") != "LaserOrb") return false;
            string id = key[1..];
            long within = _rules["est"].WithinMs;
            bool Anew(Recording game, long from, long to)
            {
                var all = game.InOrder("est", id);
                return all.Where((r, i) => i > 0 && r.T >= from && r.T <= to && r.F[0] == "Idle" && all[i - 1].F[0] == "Idle").Any();
            }
            if (!Anew(onGuest ? _guest : _host, began - StillMs, began)) return false;
            return onGuest ? Anew(_host, began - within, began + within) : _guest.InOrder("est", id).FindLast(r => r.T <= began)?.F[0] == "Idle";
        }

        // A test holds the states of enemies back on the guest (kind "apart", "late"). If that begins between two of the host's that are the same and a frame or two apart, the first comes
        // at once and the second as late as the test says (attack-meets-4 2026-12-29_15-09-22, 171.7 s: a laser orb stood twice, 33 ms apart on the host, 231 on the guest). Only for a state
        // that was held (kind "held") for no longer than said, and only if the host's had begun it just before that, and anew. The first of the host's two, or null.
        private Rec? FirstOfTwoTornByTheTest(string id, string state, long began)
        {
            const int NewsMs = 150; // from the host's state to when the guest could have taken it
            var said = _guest.InOrder("apart").FindAll(r => r.Key == "late");
            var held = _guest.InOrder("held", id).FindLast(r => r.F[0] == state && r.T <= began);
            if (held == null) return null;
            int at = said.FindLastIndex(r => r.T <= held.T);
            if (at < 0 || said[at].Num(1) != 1 || began - held.T > said[at].Num(0) + StillMs) return null;
            var copy = _guest.InOrder("est", id);
            int second = copy.FindIndex(r => r.T == began && r.F[0] == state);
            if (second < 1 || copy[second - 1].F[0] != state || copy[second - 1].T > held.T) return null;
            var states = _host.InOrder("est", id);
            int i = states.FindLastIndex(r => r.T <= held.T);
            return i >= 1 && held.T - states[i].T <= NewsMs && states[i].F[0] == state && states[i - 1].F[0] == state
                && states[i].T - states[i - 1].T < _rules["est"].GlimpseMs && copy[second - 1].T >= states[i - 1].T - StillMs ? states[i - 1] : null;
        }

        // The last state before a death comes to a copy as late as all states do, and the death at once. So the copy did begin it, and died so soon after that it counts as a glimpse,
        // while the host's had it for longer (attack-meets-1 2026-12-29_17-54-13, 226.0 s: 116 ms on the host, 15 on the guest). A copy that never showed it is a difference as before.
        private bool CutShortByItsDeath(Rec step, List<Rec> shown, List<Rec> copy)
        {
            int next = IndexIn(shown, step) + 1, withinMs = _rules["est"].WithinMs;
            if (next <= 0 || next >= shown.Count || step.F[0] == "Dead" || shown[next].F[0] != "Dead") return false;
            int died = copy.FindIndex(r => r.F[0] == "Dead" && Math.Abs(r.T - shown[next].T) <= withinMs);
            return died >= 1 && copy[died - 1] is var its && its.F[0] == step.F[0] && its.T > step.T && its.T - step.T <= withinMs
                && copy[died].T - its.T < _rules["est"].GlimpseMs;
        }

        // A blow of the host's alone met an enemy that was gone alive a moment later, as a dove that flies off. The guest waits up to 0.15 s for a blow of its own
        // before it shows the look of the host's (HitLooks.WaitSec). If the body goes meanwhile, the spark and the sound still come where it stood, but there is nobody left to turn red
        // (last-shots-1 2026-12-30_19-56-49, 481.3 s: gone after 33 ms on the host, 67 ms after the news on the guest). Only if it was gone within that time on both screens, alive on both,
        // with the spark in the very frame in which the guest's went, and if the guest's never turned red.
        private bool FlashOfOneThatWasGoneAlive(string name, Rec flash, List<Rec> guests)
        {
            if (!name.StartsWith("Flash.e", StringComparison.Ordinal)) return false;
            long within = _rules["cos"].WithinMs;
            return !Between(guests, flash.T - within, flash.T + within).Any() && WasGoneAlive(name["Flash.e".Length..], flash);
        }

        // And its voice, for the same reason: the copy was gone before it began the state Hurt, in which it cries out (Knight-hit-and-taken in last-shots-3 2026-12-30_23-07-28,
        // 468.7 s: gone after 32 ms on the host, 33 ms after the news on the guest). Only the cry that began with that very state, of one whose copy never began it.
        private bool VoiceOfOneThatWasGoneAlive(string name, Rec cry) =>
            name.Contains("Hurt", StringComparison.Ordinal)
            && _host.OfItsFrame(_host.InOrder("est"), cry.T).Any(s => s.F[0] == "Hurt"
                && !Between(_guest.InOrder("est", s.Key), s.T, s.T + _rules["snd"].WithinMs).Any(c => c.F[0] == "Hurt") && WasGoneAlive(s.Key, cry));

        private bool WasGoneAlive(string id, Rec flash)
        {
            const int WaitsMs = 150, WordMs = 250;
            const double OnTheBody = 2;
            string body = "e" + id;
            var there = Between(_host.InOrder("edie", id), flash.T, flash.T + WaitsMs).FirstOrDefault();
            var here = Between(_guest.InOrder("edie", id), flash.T, flash.T + WordMs + WaitsMs).FirstOrDefault();
            if (there == null || here == null || !Alive(_host, there.T) || !Alive(_guest, here.T)) return false;
            return Between(_guest.InOrder("dmg", body), here.T - WaitsMs, here.T).Any()
                && _guest.OfItsFrame(_guest.InOrder("cos"), here.T).Any(c => c.F[0] == "HitSparkEmitter"
                    && Math.Sqrt(Math.Pow(c.Num(1) - flash.Num(1), 2) + Math.Pow(c.Num(2) - flash.Num(2), 2)) <= OnTheBody);

            bool Alive(Recording game, long t) => game.InOrder("hp", body).LastOrDefault(r => r.T <= t) is { } left && left.Num(0) > 0;
        }

        // A versus round was won 36 ms after a blow, in a picture of the host that took 70 ms, and the arena took all its enemies away with health left. The guests had shown the number of the
        // blow, stood in a long picture as the health came, and had no enemy any more after it: "had 54 until the end" (versus-match-chaos 2027-01-01_19-15-21, 83.5 s, all three). The limit for
        // "gone again before anybody could see it" is the one of the rule, counted in ordinary pictures: in a long one nobody can be told anything. Only if that blow's number, and the whole
        // of it, stood over the copy, if the copy had everything before it, and if the copy went as soon after that number as the host's enemy after the blow.
        private bool HealthOfOneThatWasTakenAway(List<Rec> host, int h, List<Rec> guest, int field, Life there, Life? here, int glimpseMs)
        {
            if (h == 0 || h + 1 < host.Count || guest.Count == 0 || there.Died is not long went || here?.Died is not long wentHere) return false;
            double left = host[h].Num(field), lost = host[h - 1].Num(field) - left;
            if (left <= 0 || lost <= 0 || guest[^1].Num(field) != host[h - 1].Num(field) || guest[^1].T > wentHere) return false;
            if (went < host[h].T || InOrdinaryPictures(_host, host[h].T, went) >= glimpseMs) return false;
            return Between(_guest.InOrder("dmg", host[h].Key), host[h].T - SameStepMs, wentHere)
                .Any(d => d.T > guest[^1].T && d.Num(0) == lost && InOrdinaryPictures(_guest, d.T, wentHere) < glimpseMs);

            static double InOrdinaryPictures(Recording game, long from, long to) => to - from - game.InSlowFrames(from, to);
        }

        // What a body looks like is written down only while no loading screen is up (SyncRecorder). A guest came back into the fight with the last boss, and four of his laser orbs were shot
        // down on its screen 0.1 to 1.1 s before that lifted: "Layer.Actor 0 until the end", though nobody can have seen them (boss-sync-last1 2027-01-01_12-32-05, second recording, 0.3 s).
        // Only the looks, only of a copy that appeared and died under one and the same loading screen of the guest, and of which not one look was written down.
        private bool DiedBehindTheLoadingScreen(Life copy) =>
            copy.Seen && copy.Signs.Count == 0 && copy.Died is long died && _coveredGuest.Value.Any(c => c.From <= copy.From && died <= c.From + c.Ms);

        private bool OfOneThatWasHitAsItWoke(Rec warning) => warning.Kind == "warn" && warning.F[0].StartsWith('e') && HitAsItWoke(warning.F[0].Substring(1), warning.T);
    }
}
