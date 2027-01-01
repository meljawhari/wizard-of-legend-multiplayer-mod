using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SoundOfAHeldCastTests
    {
        // stun-edge 2027-01-01_09-17-43, 11.5 s, as recorded on the host and on both guests, again and again, with a cast that the host made between each two.
        [Test]
        private static void ACastThatTheTestHadRefusedTakesItsSoundAlong()
        {
            foreach (var (what, slot, held, struck, hostCasts, soundAt, away, clean) in new[]
            {
                ("on its player's screen", "1", true, true, false, 36, 0.0, true),
                ("on a friend's", "0", true, true, false, 36, 0.0, true),
                ("no test held the press", "1", false, true, false, 36, 0.0, false),
                ("no blow on the host while it waited", "1", true, false, false, 36, 0.0, false),
                ("the host's wizard cast it, and was not heard", "1", true, true, true, 36, 0.0, false),
                ("a sound in the middle of the cast", "1", true, true, false, 80, 0.0, false),
                ("a sound elsewhere", "1", true, true, false, 36, 8.0, false),
            })
            {
                var s = new Session { TripMs = 7 };
                for (int lap = 0; lap < 10; lap++)
                {
                    long t = Session.T0 + 37000 + lap * 2400;
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.RemoveAll(e => e.Kind == "wst" && e.Key == slot && e.T >= t - 300 && e.T < t + 1200);
                        side.Add(new Ev { T = t - 300, Kind = "wst", Key = slot, F = new[] { "Idle", "-" } });
                        side.RemoveAll(e => e.Kind == "wiz" && e.Key == slot && e.T >= t - 300 && e.T < t + 1200);
                        for (int ms = -300; ms < 1200; ms += 50)
                            side.Add(new Ev { T = t + ms, Kind = "wiz", Key = slot, F = new[] { "-4.38", "1.78", "100", "Idle", "1" } });
                    }
                    void Add(bool host, int at, string kind, string key, params string[] f) => (host ? s.Host : s.Guest).Add(new Ev { T = t + at, Kind = kind, Key = key, F = f });
                    if (held) { Add(true, 0, "apart", "press", slot, "1"); Add(true, 173, "apart", "press", slot, "0"); }
                    if (hostCasts) Add(true, 30, "wst", slot, "ShootFireball", "ShootFireball");
                    if (struck) { Add(true, 92, "wst", slot, "Hurt", "-"); Add(true, 171, "wst", slot, "Idle", "-"); }
                    Add(false, 20, "wst", slot, "ShootFireball", "ShootFireball");
                    Add(false, soundAt, "snd", (900 + lap).ToString(), "FireballCast", Session.N(-4.38 + away), "1.78", "1", "0");
                    foreach (bool host in new[] { true, false }) Add(host, 1200, "snd", (950 + lap).ToString(), "FireballCast", "-4.38", "1.78", "1", "0");
                    Add(false, 123, "wst", slot, "Hurt", "-");
                    Add(false, 166, "wst", slot, "Idle", "-");
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Select(m => m.Text).Where(m => m.Contains("FireballCast: ")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "SoundOfACastThatTheTestHadRefused") == clean, $"{what}: counted");
            }
        }
    }
}
