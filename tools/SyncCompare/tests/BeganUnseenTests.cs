using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // A picture that was set back before it had gone 0.02 rounds, which the recorder cannot see (BeganUnseen.cs), and beside it those that stay faults.
    internal static class BeganUnseenTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Check(string what, bool clean, Session s, string kind, string text, string rule)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains(text)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        private static void Slow(List<Ev> side, double from, double to)
        {
            side.RemoveAll(e => e.Kind == "slow");
            side.Add(New(from, "slow", "-", "1"));
            side.Add(New(to, "slow", "-", "0"));
        }

        [Test]
        private static void ABlowSetAPictureBackThatHadHardlyMoved()
        {
            // A frost archer struck twice. The guest's one picture: the game's time in it, and how far it came.
            foreach (var (what, slow, key, state, blowAt, ms, to, onGuest, clean) in new[]
            {
                ("as recorded", true, "e900", "Hurt", 50.529, 91, "0.18", false, true), ("the host's was the slower one", true, "e900", "Hurt", 50.529, 91, "0.18", true, true),
                ("no slow motion", false, "e900", "Hurt", 50.529, 91, "0.18", false, false), ("it lacks nothing of its time", true, "e900", "Hurt", 50.529, 75, "0.18", false, false),
                ("no blow there", true, "e900", "", 50.529, 91, "0.18", false, false), ("a blow at another time", true, "e900", "Hurt", 50.700, 91, "0.18", false, false),
                ("another state", true, "e900", "Attack", 50.529, 91, "0.18", false, false), ("a wizard", true, "w1", "Hurt", 50.529, 91, "0.18", false, false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                var (one, longer) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                bool enemy = key[0] == 'e';
                if (enemy) foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(45, "esp", "900", "FrostArcher", "100.00", "100.00"));
                foreach (var (side, blows) in new[] { (one, new[] { (50.0, "Hurt"), (50.514, "Hurt") }), (longer, new[] { (50.043, "Hurt"), (blowAt, state) }) })
                {
                    side.Add(New(48, enemy ? "est" : "wst", key[1..], enemy ? new[] { "Idle" } : new[] { "Idle", "-" }));
                    foreach (var (at, name) in blows.Where(b => b.Item2 != "")) side.Add(New(at, enemy ? "est" : "wst", key[1..], enemy ? new[] { name } : new[] { name, "-" }));
                }
                one.Add(Pic(50.003, key, "Idle", "0.36", 182, 230));
                one.Add(Pic(50.517, key, "Hurt", "0.05", 21, 514));
                one.Add(Pic(50.815, key, "Hurt", "0.29", 121, 298));
                longer.Add(Pic(50.059, key, "Idle", "0.17", 84, 220));
                longer.Add(Pic(50.846, key, "Hurt", to, ms, 787));
                foreach (var side in new[] { s.Host, s.Guest })
                    if (slow) Slow(side, side == one ? 49.961 : 49.930, side == one ? 50.831 : 50.952);
                    else side.RemoveAll(e => e.Kind == "slow");
                Check(what, clean, s, "pic", "began again", "BeganAgainUnseen");
            }

            static Ev Pic(double ends, string key, string clip, string to, int ms, int real) => New(ends, "pic", key, clip, "0.00", to, ms.ToString(), real.ToString(), "0.00", clip == "Hurt" ? "417" : "500");
        }
    }
}
