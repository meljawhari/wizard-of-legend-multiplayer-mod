using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The beginning of a versus round. It lies within the four seconds after loading in which no other look or sound is judged, and nobody saw that the guests' bell rang half a second before the
    // host's in most first rounds (O962, versus-match+fps120 2026-12-31_22-23-26: 0.65 s). So the round's own words are judged here at any time, each by the host's moment in the recordings:
    // "ready", the number of the round, "fight", the bell, and the first step of each wizard.
    internal sealed partial class Comparer
    {
        // The last three go by one clock on every screen. "Ready" comes with the arena, and a first step with its player's word.
        private const int ByTheClockMs = 100, WithTheArenaMs = 500, FirstStepMs = 300;
        private const int LongestCountdownMs = 8000, SameRoundMs = 3000, JustBesideMs = 50;

        private const string NumberOfTheRound = "the number of the round";

        private sealed class RoundStart
        {
            internal long Ready;
            internal readonly Dictionary<string, long> Words = new Dictionary<string, long>();
            internal readonly Dictionary<string, long> FirstSteps = new Dictionary<string, long>();
        }

        // The host gives its wizards their health back as a round begins, and stood still for 906 ms in that very picture: it could tell nobody before it was over, and the guest had it 174 ms after
        // that (round-bell 2027-01-01_01-43-27, 24.6 s). Only by the measured end of the picture in which the host wrote it down.
        private bool ToldAfterTheHostsLongPicture(Rec host, List<Rec> guest, int field, long within)
        {
            var (ms, ended) = _host.LongestFrameAround(host.T);
            return ms >= Recording.LongStallMs && ended > host.T && guest.Exists(r => r.T >= host.T && r.T <= ended + within && r.Num(field) == host.Num(field));
        }

        private static List<RoundStart> StartsIn(Recording game)
        {
            var all = new List<RoundStart>();
            var titles = game.InOrder("cos").FindAll(r => r.F[0].StartsWith("RoundTitle.", StringComparison.Ordinal) || r.F[0] == "FightTitle");
            var bells = game.InOrder("snd").FindAll(r => r.F[0] == "MetalBell");
            for (int i = 0; i < titles.Count; i++)
            {
                if (titles[i].F[0] != "RoundTitle.ready") continue;
                // The duel after a boss shows "ready" too. Its titles in between have no number of a round.
                if (i + 1 >= titles.Count || !titles[i + 1].F[0].StartsWith("RoundTitle.", StringComparison.Ordinal) || titles[i + 1].F[0] == "RoundTitle.ready") continue;
                long until = titles[i].T + LongestCountdownMs;
                var one = new RoundStart { Ready = titles[i].T };
                if (titles[i + 1].T <= until) one.Words[NumberOfTheRound] = titles[i + 1].T;
                if (i + 2 < titles.Count && titles[i + 2].F[0] == "FightTitle" && titles[i + 2].T <= until) one.Words["\"fight\""] = titles[i + 2].T;
                if (Between(bells, one.Ready, until).FirstOrDefault() is { } bell) one.Words["the bell"] = bell.T;
                foreach (var step in Between(game.InOrder("wst"), one.Ready, until))
                    if (step.F[0] is not ("Idle" or "Paused" or "Dead") && !one.FirstSteps.ContainsKey(step.Key)) one.FirstSteps[step.Key] = step.T;
                all.Add(one);
            }
            return all;
        }

        // How much (ms) of that time lay in one long picture. Those behind the loading screen have rows of their own.
        private static double Held(Recording game, long from, long to) =>
            Math.Max(game.HeldUp(from, to), game.Feel("loadingMs").Select(r => Math.Min(to, r.T) - Math.Max(from, r.T - r.Num(1))).DefaultIfEmpty(0).Max());

        // A guest whose line had dropped comes back while the host's countdown runs: the host's "ready" stands behind the guest's own loading screen, and the guest shows it as that lifts, and the number right
        // after it (versus-tokens 2027-01-01_10-59-58: 1.09 s after the host's, 0.06 s after its screen had lifted; 0.8 to 1.2 s in all six plays). "Fight" and the bell go by the host's clock again.
        // Not where the host loads the arena too, as before a first round: both begin it then.
        private long? LoadedDuring(long hostReady)
        {
            bool Covers((long From, long Ms) c) => c.From <= hostReady + JustBesideMs && c.From + c.Ms > hostReady;
            if (_coveredHost.Value.Any(Covers)) return null;
            return _coveredGuest.Value.Where(Covers).Select(c => (long?)(c.From + c.Ms)).FirstOrDefault();
        }

        private void RoundStarts()
        {
            var there = StartsIn(_guest);
            foreach (var host in StartsIn(_host))
            {
                // Who came in the middle of it, or was away, had no "ready" then.
                var guest = there.FindAll(g => Math.Abs(g.Ready - host.Ready) <= SameRoundMs).OrderBy(g => Math.Abs(g.Ready - host.Ready)).FirstOrDefault();
                if (guest == null || _breaks.Value.Any(b => b.To >= host.Ready - SameRoundMs && b.From <= host.Ready + LongestCountdownMs)) continue;
                long? loaded = LoadedDuring(host.Ready), heard = HeardOfTheCountAt(host);
                Judge("\"ready\"", loaded is long lifted ? Math.Clamp(guest.Ready, host.Ready, lifted) : host.Ready, guest.Ready, WithTheArenaMs + (long)RoundTrip(host.Ready));
                foreach (var word in host.Words)
                    if (guest.Words.TryGetValue(word.Key, out long at))
                    {
                        long due = loaded != null && word.Key == NumberOfTheRound ? Math.Max(word.Value, guest.Ready) : word.Value;
                        if (By((host.Ready, word.Key), CountBeganInTheSilence(heard, due, at))) due = Math.Min(at, heard!.Value);
                        Judge(word.Key, due, at, ByTheClockMs);
                    }
                foreach (var step in host.FirstSteps)
                    if (guest.FirstSteps.TryGetValue(step.Key, out long at)) Judge("the first step of the wizard in slot " + step.Key, step.Value, at, FirstStepMs + (long)RoundTrip(step.Value));
            }

            // A game that stands still in one long picture shows what was due in it after it: only as long as that picture is measured to have been, right there.
            void Judge(string what, long host, long guest, long within)
            {
                // After the cut of its line the guest has no word of the host and goes on by itself (moments-random-menus-versus 2027-01-01_04-26-46: the next step of the countdown 1.4 s late).
                // What was due before the cut is judged, however late it came.
                if (host + within > Time.End) return;
                long apart = Math.Abs(guest - host), from = Math.Min(host, guest) - JustBesideMs, to = Math.Max(host, guest) + JustBesideMs;
                if (apart <= within || apart <= within + Math.Max(Held(_host, from, to), Held(_guest, from, to))) return;
                Report("snd", guest, $"a round begins: {what} came {apart / 1000.0:0.00} s {(guest < host ? "earlier" : "later")} on the guest (limit {within / 1000.0:0.00})");
            }
        }
    }
}
