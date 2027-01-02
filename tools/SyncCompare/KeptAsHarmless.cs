using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What had been kept as harmless by hand (PROGRESS, package LEFTROWS): each bound to what the recording itself says of its cause.
    internal sealed partial class Comparer
    {
        // The Shock Whip looks for whom it lashes on every screen by itself. The host's lashed at one wizard only; its copies, and the own one of the player who swung it, lashed at the one beside it too, once or
        // twice, until the host's word came (soak-versus-4p 2026-12-30_08-25-10, 1181.5 s). Nobody was hurt by it: damage is the host's.
        // Since WHIPFIRST a friend's copy waits for that word, so this is for the own whip only, which acts at once.
        // Only if somebody stands there on both screens, the host's whip was at work in that swing and never came near them, no number came, and no more than two such lashes.
        private bool WhippedOneMoreBeforeTheWord(Rec lash)
        {
            const string Whip = "UseShockWhip";
            const double AtTheBody = 1.5;
            const int NumberMs = 300, AtMost = 2;
            if (lash.Kind != "atk" || lash.F[1] != Whip || lash.F[0][0] != 'w') return false;
            string slot = lash.F[0][1..];
            if (slot != _guest.Slot) return false;
            if (Swing(_guest, lash.T) is not var (from, to) || Swing(_host, from + SameStepMs) is not var (hostFrom, hostTo) || Math.Abs(hostFrom - from) > SameStepMs) return false;
            var hosts = Lashes(_host, hostFrom, hostTo);
            if (hosts.Count < 2) return false;
            if (!Lashes(_guest, from, to).Contains(lash)) return false;
            foreach (var key in _guest.Of("wiz").Select(r => r.Key).Distinct())
            {
                if (key == slot || PlaceAt(_guest.InOrder("wiz", key), lash.T) is not { } here || PlaceAt(_host.InOrder("wiz", key), lash.T) is not { } there) continue;
                if (Off(lash, here) > AtTheBody || Off(lash, there) > AtTheBody || hosts.Exists(h => Off(h, there) <= AtTheBody)) continue;
                if (Between(_host.InOrder("hit", "w" + key), hostFrom, hostTo).Any(h => h.F.Length > 2 && h.F[2] == lash.F[0])) continue;
                if (Between(_guest.InOrder("dmg", "w" + key), lash.T, lash.T + NumberMs).Any()) continue;
                if (Lashes(_guest, from, to).Count(o => PlaceAt(_guest.InOrder("wiz", key), o.T) is { } then && Off(o, then) <= AtTheBody) <= AtMost) return true;
            }
            return false;

            static double Off(Rec r, (double X, double Y) at) => Math.Sqrt(Math.Pow(r.Num(2) - at.X, 2) + Math.Pow(r.Num(3) - at.Y, 2));
            List<Rec> Lashes(Recording game, long a, long b) => Between(game.InOrder("atk"), a, b).Where(o => o.F[0] == lash.F[0] && o.F[1] == Whip).Skip(1).ToList(); // the first is the blow with which the swing begins, at the hand
            (long, long)? Swing(Recording game, long t)
            {
                var states = game.InOrder("wst", slot);
                int at = states.FindLastIndex(s => s.T <= t);
                return at < 0 || states[at].F[0] != Whip ? null : (states[at].T, at + 1 < states.Count ? states[at + 1].T : t);
            }
        }

        // Explosive Charge strikes at whom the dash touches. An enemy had died on the host just before the wizard dashed there, and the guest heard of it as its copy of the dash was already at the body
        // (soak-coop-3p 2026-12-30_08-35-52, 1082.1 s: 6 ms after that death on one screen, 45 on the other). Only that one stroke, right at the body, if the host dashed too and only after the death.
        private bool ChargedAtOneThatHadJustDied(Rec stroke)
        {
            const string Charge = "UseExplosiveCharge";
            const double AtTheBody = 1.3;
            const int DeadThereMs = 100, NewsMs = 60;
            if (stroke.Kind != "atk" || stroke.F[1] != Charge || stroke.F[0][0] != 'w') return false;
            string slot = stroke.F[0][1..];
            if (_guest.InOrder("wst", slot).LastOrDefault(s => s.T <= stroke.T) is not { } cast || cast.F[0] != Charge
                || !Between(_guest.InOrder("atk"), cast.T, stroke.T - 1).Any(a => a.F[0] == stroke.F[0] && a.F[1] == Charge)) return false; // the first one is that of the cast itself
            return _hostSpawns.Any(e => _host.InOrder("edie", e.Key).Find(d => d.T <= stroke.T && stroke.T - d.T <= DeadThereMs) is { } there
                && _guest.InOrder("edie", e.Key).Exists(d => Math.Abs(d.T - stroke.T) <= NewsMs && d.T >= there.T)
                && Between(_host.InOrder("wst", slot), there.T, there.T + SameStepMs).Any(s => s.F[0] == Charge)
                && _guest.InOrder("ene", e.Key).LastOrDefault(p => p.T <= stroke.T) is { } at && Far(at, 0, stroke, 2) <= AtTheBody);
        }

        // The hum of the Volt Splinters is one sound for all: VoltSplinterProjectile.PlaySpinAudio begins it again whenever it is silent while a splinter still circles, and each splinter that ends stops it.
        // On one screen it was silent just before the last ones ended, so it began once more for a moment (soak-coop-3p 2026-12-30_08-35-52, 899.4 and 1274.8 s: 69 and 2 ms).
        // Only if a splinter ends there right after it, and both screens had the hum before that one.
        private bool HumOfTheLastSplinters(string name, Rec sound, bool onHost)
        {
            const string Hum = "LightningPinball";
            const int CutMs = 100, RunsMs = 3500, ShortestMs = 2000;
            if (name != Hum) return false;
            var (shown, other) = onHost ? (_host, _guest) : (_guest, _host);
            if (HumBetweenTheLastTwoSplinters(shown, other, Hum, sound)) return true;
            var its = Between(shown.InOrder("snd"), sound.T - RunsMs, sound.T - ShortestMs).LastOrDefault(s => s.F[0] == Hum);
            if (its == null || !Between(other.InOrder("snd"), its.T - SameStepMs, its.T + SameStepMs).Any(s => s.F[0] == Hum)) return false;
            return Between(shown.InOrder("prj"), sound.T - 2 * RunsMs, sound.T).Any(p => p.F[1] == "VoltSplinterProjectile" && EndOf(shown, p) is { } end && end.T >= sound.T && end.T - sound.T <= CutMs);
        }

        // A wizard died, and time slowed down on every screen. The host's boss had just made its next rush; the copies, a frame or two behind, had not yet, and stood where it had begun for a third of a second
        // (soak-coop-3p 2026-12-30_08-35-52, 1099.3 s: the air boss, 2.6 units). Only while the time is slow on both, where the host's stood right before it did, in the same state, and if the copy
        // comes to the host's way before the slow motion is over. That is the bound, no number of its own: such a freeze stands almost still first and then speeds up, so whoever has a few
        // milliseconds left to go waits for most of it. It was 0.45 s at first; the air boss's copies left after 0.50 and 0.56 s of 0.85 (fault-dropout-on-boss-start 2026-12-31_14-34-07,
        // 74.5 s; fault-dropout-8s-on-death-rejoin 2026-12-31_13-29-43, 54.5 s, both guests), 34 and 40 ms behind the stroke that the host's had made just before.
        private bool StoodAsTimeSlowedDown(List<Rec> host, List<Rec> guest, Rec g)
        {
            const double There = 0.3;
            if (g.F.Length <= 3) return false;
            foreach (var slow in _slowGuest.Value)
            {
                if (g.T < slow.From || g.T > slow.From + slow.Ms) continue;
                int same = _slowHost.Value.FindIndex(s => Math.Abs(s.From - slow.From) <= SameStepMs);
                if (same < 0) continue;
                var there = _slowHost.Value[same];
                if (!Between(host, there.From - SameStepMs, there.From).Any(h => h.F[3] == g.F[3] && Far(h, 0, g, 0) <= There)) continue;
                var way = Between(host, there.From, there.From + there.Ms).ToList();
                if (Between(guest, g.T + 1, slow.From + slow.Ms).Any(later => way.Exists(h => h.F[3] == later.F[3] && Far(h, 0, later, 0) <= There) && Far(later, 0, g, 0) > There)) return true;
            }
            return false;
        }

        // The pieces of the Stalwart Defenders are pushed about while they stand, on each screen another way, and then each jumps to the place that the cast chose. Its stroke is written down where the jump begins
        // (soak-coop-3p 2026-12-30_08-35-52, 852.5 s: 3.4 units, all four landed at the same places). Only if each of the two has a jump of the same moment on the other screen, begun no further away than they are
        // pushed, that comes down at the same place. The two themselves need not belong together: the pairs go by where the jumps begin.
        private bool JumpsToTheSamePlace(Rec h, Rec g)
        {
            const double Pushed = 4, SamePlace = 0.3;
            const string Pieces = "StalwartDefenders";
            if (h.Kind != "atk" || h.F[1] != Pieces) return false;
            return AlsoOn(_guest, h, _host) && AlsoOn(_host, g, _guest);

            bool AlsoOn(Recording other, Rec jump, Recording shown) => Landings(shown, jump) is { Count: > 0 } its && Between(other.InOrder("atk"), jump.T - SameStepMs, jump.T + SameStepMs)
                .Where(a => a.F[0] == jump.F[0] && a.F[1] == Pieces && Far(a, 2, jump, 2) <= Pushed).Any(a => Landings(other, a).Exists(l => Far(l, 2, its[0], 2) <= SamePlace));
            static List<Rec> Landings(Recording game, Rec jump) => Between(game.InOrder("atk"), jump.T, jump.T + SameStepMs).Where(a => a.F[1] == "ChessPiece" && game.SameFrame(jump.T, a.T)).Take(1).ToList();
        }

        // The stun ends while the stick is pushed for one frame more. The host's wizard made that one step and turned round with it; the own one took it in the frame in which it was let go, or not at all, and kept
        // its side until the mod turned it after the host's (2026-12-29_23-37-53, 221.3 s, and 2026-12-29_06-49-05, 224.5 s: 0.45 and 0.53 s of standing).
        // Only right after a stun, for a step of the host's of at most three frames to its new side, and if the own one took that side then and kept it to the end.
        private bool KeptItsSideAfterAStun(string key, Shown g, List<Shown> there)
        {
            const int StunMs = 100, StepMs = 50, LongestMs = 600;
            if (key[0] != 'w' || g.Clip != "Idle" || g.R.F.Length <= LeftField) return false;
            string slot = key[1..];
            var stood = there.MaxBy(h => h.R.T - h.Began);
            if (stood == null || stood.R.F.Length <= LeftField || stood.R.Num(LeftField) is not (0 or 1)) return false;
            bool left = stood.R.Num(LeftField) == 1;
            double turned = left ? g.R.Num(LeftField) : 1 - g.R.Num(LeftField);
            if (turned <= 0 || (1 - turned) * (g.R.T - g.Began) > LongestMs) return false;
            if (!StunEnded(_guest, g.Began) || !StunEnded(_host, stood.Began)) return false;
            var step = Steps(_host, stood.Began);
            if (step.Count != 1 || step[0].Num(4) > StepMs || step[0].Num(LeftField) != (left ? 1 : 0) || Steps(_guest, g.Began).Exists(s => !_guest.AtMostAFrame(s.T - (long)s.Num(4), s.T))) return false;
            // The samples say to which side it faces (Way): once round, it stays so.
            var ways = Between(_guest.InOrder("wiz", slot), g.Began, g.R.T).Where(r => r.F.Length > ClipField && Way(r) is "left" or "right").Select(Way).ToList();
            string side = left ? "left" : "right";
            int first = ways.IndexOf(side);
            return first > 0 && ways.Skip(first).All(w => w == side);

            bool StunEnded(Recording game, long t)
            {
                var states = game.InOrder("wst", slot).FindAll(s => s.T <= t + StillMs);
                int last = states.FindLastIndex(IsStruck);
                return last >= 0 && last + 1 < states.Count && t - states[last + 1].T <= StunMs;
            }
            List<Rec> Steps(Recording game, long t) => Between(game.InOrder("pic", key), t - StunMs, t + StillMs).Where(p => p.F[0].StartsWith("Run", StringComparison.Ordinal) && p.F.Length > LeftField).ToList();
        }
    }
}
