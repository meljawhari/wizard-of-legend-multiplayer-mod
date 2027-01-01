using System.Globalization;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SoundsCutOffTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)System.Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Comparer Compare(Session s)
        {
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                var sorted = screen.OrderBy(e => e.T).ToList();
                screen.Clear();
                screen.AddRange(sorted);
            }
            var rules = Rules.Load();
            rules["pic"].StartMs = 50;
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), rules);
        }

        // memory-rounds 2026-12-31_14-47-09, 41.0 s: a blow stopped the ball in the hand. The host's sounded to its end, the guest's was cut off after 0.08 s.
        // The places are those of cast-back-ball 2026-12-31_20-19-18: the ball is 0.83 units from its wizard and 1.06 from the other.
        [Test]
        private static void ASoundThatBreaksOffHereOnly()
        {
            foreach (var (what, heard, left, taken, hostName, hostState, hostX, hostAt, again, fine) in new[]
            {
                ("as in the run", 0.08, 0.6, "0", "FireballCast", "ShootFireball", 0.72, 0.011, false, false),
                ("a record from before does not say what cut it off", 0.08, -1, "", "FireballCast", "ShootFireball", 0.72, 0.011, false, true),
                ("the host's never cast it", 0.08, 0.6, "0", "", "Idle", 0.72, 0.011, false, true),
                ("the host's did something else, with another sound", 0.08, 0.6, "0", "WindSlash", "WindSlashBasic", 0.72, 0.011, false, true),
                ("the same sound in another cast", 0.08, 0.6, "0", "FireballCast", "UseBlazingCombo", 0.72, 0.011, false, true),
                ("the other wizard's", 0.08, 0.6, "0", "FireballCast", "ShootFireball", -0.28, 0.011, false, true),
                ("the game needed its source", 0.08, 0.6, "1", "FireballCast", "ShootFireball", 0.72, 0.011, false, true),
                ("the game played it a little later there", 0.08, 0.6, "0", "FireballCast", "ShootFireball", 0.72, 0.03, false, false),
                ("nearly over", 0.58, 0.1, "0", "FireballCast", "ShootFireball", 0.72, 0.011, false, true),
                ("cast again at once, and that is the host's", 0.08, 0.6, "0", "FireballCast", "ShootFireball", 0.72, 0.1, true, true),
            })
            {
                var s = new Session(0);
                static string Say(double value) => value.ToString("F2", CultureInfo.InvariantCulture);
                foreach (var game in new[] { s.Host, s.Guest })
                {
                    game.RemoveAll(r => r.Kind == "wiz" && r.T > Session.T0 + 49000 && r.T < Session.T0 + 52000);
                    for (int i = 0; i < 20; i++)
                    {
                        game.Add(New(49.5 + i * 0.1, "wiz", "1", "1.00", "0.00", "500", "ShootFireball", "3", "-"));
                        game.Add(New(49.5 + i * 0.1, "wiz", "0", "0.00", "0.00", "500", "Idle", "3", "-"));
                    }
                }
                s.Guest.Add(New(49.996, "wst", "1", "ShootFireball", "ShootFireball"));
                s.Guest.Add(New(50, "snd", "9063", "FireballCast", "0.72", "0.78", "1", "0", "0", "-1.00", "1.00"));
                s.Guest.Add(taken == "" ? New(50 + heard, "hush", "w1", "FireballCast", Say(heard)) : New(50 + heard, "hush", "w1", "FireballCast", Say(heard), Say(left), taken));
                if (again)
                {
                    s.Guest.Add(New(50.092, "wst", "1", "ShootFireball", "ShootFireball"));
                    s.Guest.Add(New(50.096, "snd", "9064", "FireballCast", "0.72", "0.78", "1", "0", "0", "-1.00", "1.00"));
                }
                s.Host.Add(New(50 + hostAt - 0.004, "wst", "1", hostState, hostState));
                if (hostName != "") s.Host.Add(New(50 + hostAt, "snd", "9067", hostName, Say(hostX), "0.78", "1", "0", "0", "-1.00", "1.00"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var told = Compare(s).Mismatches.Where(m => m.Text.Contains("broke off with its cast")).ToList();
                T.Check((told.Count == 0) == fine, $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // last-boss-3 2027-01-01_11-44-35, 83.6 s: a blow ended the host's volley after the third arc, and the guest took back its fourth. Another wizard beside it threw its first just then.
        // The places and times are those of the run.
        [Test]
        private static void ASoundOfAVolleyIsNotThatOfAnothersShot()
        {
            (double At, double X, double Y)[] hosts = { (0.132, 3.53, 1.83), (0.248, 2.23, 3.28), (0.348, 1.71, 3.82), (0.440, 1.80, 3.24) };
            (double At, double X, double Y)[] guests = { (0.133, 3.51, 1.82), (0.232, 2.21, 3.27), (0.332, 1.69, 3.81), (0.431, 1.80, 3.24) };
            foreach (var (what, hostsShots, cut, other, written, fine) in new[]
            {
                ("as in the run: the other's arc", 3, 4, true, true, true),
                ("the host's fourth went out too", 4, 4, false, true, false),
                ("the host's fourth went out beside the other's", 4, 4, true, true, false),
                ("the third broke off, and the host's went out", 4, 3, true, true, false),
                ("nobody's went out", 3, 4, false, true, true),
                ("without shots written down it is told as before", 3, 4, true, false, false),
            })
            {
                var s = new Session(0);
                static string Say(double value) => value.ToString("F2", CultureInfo.InvariantCulture);
                int id = 9063;
                void Arc(System.Collections.Generic.List<Ev> game, string who, double at, double x, double y)
                {
                    if (written) game.Add(New(50 + at, "prj", (++id).ToString(), who, "FireArc", Say(x), Say(y), "4-4-4-4", "Effect"));
                    game.Add(New(50 + at, "snd", (++id).ToString(), "FireArcStart", Say(x), Say(y), "1", "0", "0", "-1.00", "1.00"));
                }
                foreach (var (game, shots, count) in new[] { (s.Host, hosts, hostsShots), (s.Guest, guests, 4) })
                {
                    game.RemoveAll(r => r.Kind is ("wiz" or "wst") && r.T > Session.T0 + 49000 && r.T < Session.T0 + 52000);
                    for (int i = 0; i < 20; i++)
                    {
                        game.Add(New(49.5 + i * 0.1, "wiz", "1", "2.63", "1.99", "500", "ShootFireArc", "3", "-"));
                        game.Add(New(49.5 + i * 0.1, "wiz", "0", "1.39", "1.00", "500", "ShootFireArc", "3", "-"));
                    }
                    game.Add(New(50, "wst", "1", "ShootFireArc", "ShootFireArc"));
                    for (int i = 0; i < count; i++) Arc(game, "w1", shots[i].At, shots[i].X, shots[i].Y);
                }
                if (other) Arc(s.Host, "w0", 0.414, 1.53, 2.87);
                if (other) Arc(s.Guest, "w0", 0.464, 1.53, 2.87);
                s.Guest.Add(New(50 + guests[cut - 1].At + 0.05, "hush", "w1", "FireArcStart", "0.05", "0.80", "0"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var told = Compare(s).Mismatches.Where(m => m.Text.Contains("broke off with its cast")).ToList();
                T.Check((told.Count == 0) == fine, $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }
    }
}
