using System.Linq;

namespace SyncCompare.Tests
{
    // OneVoice.cs
    internal static class OneVoiceTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        // soak-versus-4p 2026-12-30_15-26-47, 1189.1 s
        [Test]
        private static void TwoOrbsThatFormTogetherShareOneSound()
        {
            foreach (var (what, name, hostsSecond, guestsSecond, clean) in new[]
            {
                ("as recorded", "IgnitionOrbLoop", true, true, true), ("one orb alone on the host", "IgnitionOrbLoop", false, true, false),
                ("one orb alone on the guest", "IgnitionOrbLoop", true, false, false), ("another sound", "MeteorLoop", true, true, false),
            })
            {
                var s = new Session(0);
                s.Host.Add(New(36, "cos", "1", "SmokeSmallEmitter", "33.34", "-23.92", "1.00", "90", "1-1-1-3", "Effect"));
                s.Host.Add(New(36, "snd", "2", name, "33.34", "-25.92", "1", "0", "0", "-1.00", "1.00"));
                if (hostsSecond) s.Host.Add(New(36, "hid", "-", "SmokeSmallEmitter", "32.63", "-22.77"));
                s.Guest.Add(New(0, "cos", "1", "SmokeSmallEmitter", "32.48", "-22.53", "1.00", "90", "1-1-1-3", "Effect"));
                s.Guest.Add(New(0, "snd", "2", name, "32.48", "-24.53", "1", "0", "0", "-1.00", "1.00"));
                if (guestsSecond) s.Guest.Add(New(56, "cos", "3", "SmokeSmallEmitter", "33.34", "-23.92", "1.00", "90", "1-1-1-3", "Effect"));
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    var sorted = screen.OrderBy(e => e.T).ToList();
                    screen.Clear();
                    screen.AddRange(sorted);
                }
                var found = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches
                    .Where(f => f.Kind == "snd" && f.Text.Contains(name) && f.Text.Contains("units apart")).ToList();
                T.Check(clean == (found.Count == 0), $"{what}: {string.Join("; ", found.Select(f => f.Text))}");
            }
        }
    }
}
