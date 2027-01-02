// ThrownPast.cs: an own shot that met an enemy which another blow was throwing away, between two records of the host's enemy.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class ThrownPastTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // spells-chaos 2027-01-02_03-54-29, 46.8 s, by its times and places (x less 5, y less 38): blow of the other wizard at 46527 and 46553, bursts at 46710 and 46586.
        [Test]
        private static void AnOwnShotMeetsOneThatABlowThrowsPast()
        {
            foreach (var (what, hostThrower, guestThrower, struckThere, aside, blowAt, clean) in new[]
            {
                ("as recorded", "w0", "w0", "e3", 0.0, 37.827, true),
                ("no blow threw it on the host", "", "w0", "e3", 0.0, 37.827, false),
                ("no blow threw it on the guest", "w0", "", "e3", 0.0, 37.827, false),
                ("somebody else's blow on the host", "e5", "w0", "e3", 0.0, 37.827, false),
                ("the host's blow came after it had passed", "w0", "w0", "e3", 0.0, 37.9, false),
                ("the host's shot met another one", "w0", "w0", "e2", 0.0, 37.827, false),
                ("met beside the way of the host's enemy", "w0", "w0", "e3", 0.7, 37.827, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "cos" || e.Kind == "ene" && e.Key == "3" && e.T > Session.T0 + 37000 && e.T < Session.T0 + 38500);
                    foreach (var e in side.Where(e => e.Kind == "ene" && e.Key == "3")) (e.F[0], e.F[1]) = (e.T < Session.T0 + 37800 ? "2.66" : "6.65", "0.00");
                }
                void Enemy(System.Collections.Generic.List<Ev> side, double off, params (double T, double X)[] path)
                {
                    var like = side.First(e => e.Kind == "ene" && e.Key == "3").F;
                    foreach (var (t, x) in path)
                    {
                        var f = (string[])like.Clone();
                        (f[0], f[1]) = (Session.N(x), Session.N(off));
                        side.Add(New(t, "ene", "3", f));
                    }
                }
                Enemy(s.Host, 0, (37.746, 2.60), (37.827, 2.66), (37.861, 3.98), (37.978, 6.08), (38.009, 6.40), (38.027, 6.50), (38.094, 6.65), (38.3, 6.65));
                Enemy(s.Guest, aside, (37.787, 2.59), (37.854, 2.65), (37.904, 3.37), (38.020, 5.88));
                Enemy(s.Guest, 0, (38.052, 6.29), (38.136, 6.65), (38.3, 6.65));
                if (hostThrower != "") s.Host.Add(New(blowAt, "hit", "e3", "28", "0", hostThrower));
                if (guestThrower != "") s.Guest.Add(New(37.853, "hit", "e3", "28", "0", guestThrower));
                foreach (var (side, t, x, y, fromX, fromY, who) in new[] { (s.Host, 38.010, 5.27, 1.03, 4.88, 1.08, struckThere), (s.Guest, 37.886, 1.70, 1.42, 0.90, 1.50, "e3") })
                {
                    side.Add(New(t, "atk", "900", "w1", "UseChaosWeaponsFire", Session.N(x), Session.N(y)));
                    side.Add(New(t, "snd", "9000", "FireArcEnd", Session.N(x), Session.N(y), "1", "0"));
                    side.Add(New(t + 0.001, "cos", "9000", "FireExplosion", Session.N(x), Session.N(y), "0.00", "0", "4-4-4-4", "Effect"));
                    side.Add(New(t + 0.002, "went", "p900", Session.N(fromX), Session.N(fromY)));
                    side.Add(New(t + 0.016, "hit", who, "5", "0", "w1"));
                }
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                foreach (var (kind, name) in new[] { ("atk", "UseChaosWeaponsFire"), ("cos", "FireExplosion"), ("snd", "FireArcEnd") })
                {
                    var told = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains(name)).ToList();
                    if (!clean && kind != "atk") continue; // both lie as far from the enemy on each screen, which BesideABodyThatIsOff knows, or are judged with the attack: that is what tells
                    T.Check(told.Count == 0 == clean, $"{what}, {kind}: {told.Count} rows, {told.FirstOrDefault()?.Text}; {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
                }
            }
        }
    }
}
