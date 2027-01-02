using System;
using System.Linq;

namespace SyncCompare.Tests
{
    // Pieces of one burst round a wizard that is off (LeftOverPieces.cs), and beside it those that stay faults.
    internal static class LeftOverPiecesTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // versus-match-air 2026-12-31_17-48-58, 71.4 s, with its numbers.
        [Test]
        private static void TwoPiecesThatAreLeftOverAreNoPair()
        {
            foreach (var (what, guestX, guestY, lastX, lastT, clean) in new[]
            {
                ("as recorded", 22.56, -23.04, 23.55, 50, true), ("one piece lies elsewhere", 22.56, -23.04, 23.05, 50, false), ("its wizard is not off", 24.08, -22.55, 23.55, 50, false),
                ("of another burst", 22.56, -23.04, 23.55, 50.1, false),
            })
            {
                var s = PlacesTests.Newer();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool here = side == s.Guest;
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 51000);
                    for (int i = 0; i < 20; i++) side.Add(New(49.02 + i * 0.1, "wiz", "1", Session.N(here ? guestX : 24.08), Session.N(here ? guestY : -22.55), "100", "Idle", "1"));
                    var pieces = here ? new[] { (21.91, -21.37), (22.23, -23.07), (lastX, -21.95) } : new[] { (23.43, -20.88), (23.74, -22.59), (25.06, -21.47) };
                    int n = 900;
                    foreach (var (x, y) in pieces) side.Add(New(here && x == lastX ? lastT : 50, "cos", (n++).ToString(), "IcicleBreakEffect", Session.N(x), Session.N(y), "1.00", "90", "4-4-4-4", "Actor"));
                    side.ByTime();
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "EachHasItsPartnerBesideABody") == clean, $"{what}: counted");
            }
        }

        // versus-match-chaos 2027-01-01_06-46-31, 77.8 s, with its distances: the burst of an Earth Axe among a crowd.
        [Test]
        private static void TwoSoundsOfOneBurstOnTwoBodiesAreNoPair()
        {
            foreach (var (what, struckHere, heardHere, by, hosts, critical, clean) in new[]
            {
                ("as recorded", true, false, "w0", "30", "0", true), ("the guest's burst missed the host's one", false, false, "w0", "30", "0", false), ("another wizard's blow", true, false, "w1", "30", "0", false),
                ("it was heard there too, elsewhere", true, true, "w0", "30", "0", false),
                // versus-match-chaos 2027-01-01_20-03-57, 147.3 s: 9 there, 6 here.
                ("the host's was critical", true, false, "w0", "45", "1", true), ("the host's was critical and another blow", true, false, "w0", "60", "1", false), ("as much as a critical one, and was none", true, false, "w0", "45", "0", false),
            })
            {
                var s = PlacesTests.Newer();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool here = side == s.Guest;
                    int n = 900;
                    void Blow(string whom, string from, bool heard, double x, double y, string amount = "30", string flag = "0")
                    {
                        side.Add(New(50, "hit", whom, amount, flag, from));
                        if (heard) side.Add(New(50, "snd", (n++).ToString(), "ImpactEarth", Session.N(x), Session.N(y), "1", "0", "0", "-1.00", "1.00"));
                    }
                    Stands(side, 801, here ? 100.5 : 100.24, here ? 99.32 : 99.04);
                    Stands(side, 802, here ? 99.3 : 99.08, here ? 98.55 : 98.45);
                    Stands(side, 803, 102.16, 98.68);
                    Blow("e801", "w0", true, here ? 100.5 : 100.24, here ? 100.32 : 100.04);
                    if (!here) Blow("e802", "w0", true, 99.08, 99.45, hosts, critical);
                    else
                    {
                        if (struckHere) Blow("e802", "w0", heardHere, 103.5, 96.5);
                        Blow("e803", by, true, 102.16, 99.68);
                    }
                    side.ByTime();
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "snd").Select(m => m.Text).ToList();
                T.Check(c.Excused.Any(e => e.Rule == "OnTwoBodiesOfOneBurst") == clean && found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(", ", c.Excused.Select(e => e.Rule))}");
            }
        }

        // versus-match-chaos 2027-01-01_20-09-39, 111.2 s, with its places and times: the host's blow on 801 is heard here with the axe's second burst, which also struck 802.
        [Test]
        private static void TheSoundOfABlowThatCameWithTheNextOwnOne()
        {
            foreach (bool first in new[] { true, false })
            foreach (var (what, wordMs, nextMs, heard, by, ownMs, clean) in new[]
            {
                ("as recorded", 20, 184, true, "w0", 0, true), ("no word of that blow", 0, 184, true, "w0", 0, false), ("the next one came later than the word is waited for", 20, 260, true, "w0", 0, false),
                ("it was silent", 20, 184, false, "w0", 0, false), ("the next one was another wizard's", 20, 184, true, "w1", 0, false),
                ("the guest had that blow itself, and was silent", 20, 184, true, "w0", 5, false),
            })
            {
                var s = PlacesTests.Newer();
                int n = 900;
                void Blow(System.Collections.Generic.List<Ev> side, double ms, string whom, string amount, string crit, string from, bool sounds, double x, double y)
                {
                    side.Add(New(50 + ms / 1000, "hit", whom, amount, crit, from));
                    if (sounds) side.Add(New(50 + ms / 1000, "snd", (n++).ToString(), "ImpactEarth", Session.N(x), Session.N(y), "1", "0", "0", "-1.00", "1.00"));
                }
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    Stands(side, 801, 100.35, 98.5);
                    Stands(side, 802, 101.41, 102.4);
                }
                // The axe's first burst on 802, beside which the second sound on 801 comes to lie. Without it that one is the host's partner, 1.8 units off.
                if (first) Blow(s.Host, -114, "e802", "10", "0", "w0", true, 100.17, 101.16);
                if (first) Blow(s.Guest, -164, "e802", "10", "0", "w0", true, 100.23, 101.15);
                Blow(s.Host, 0, "e801", "10", "0", "w0", true, 100.35, 99.5);
                s.Host.Add(New(50.002, "dmg", "e801", "10", "0", "0"));
                if (ownMs > 0) Blow(s.Guest, ownMs, "e801", "10", "0", "w0", false, 0, 0);
                if (wordMs > 0) s.Guest.Add(New(50 + wordMs / 1000.0, "dmg", "e801", "10", "0", "0"));
                Blow(s.Guest, 168, "e802", "30", "0", "w0", true, 101.41, 103.4);
                Blow(s.Guest, nextMs, "e801", "45", "1", by, heard, 101.24, 101.1);
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "snd").Select(m => m.Text).ToList();
                T.Check(c.Excused.Any(e => e.Rule == "HeardWithTheNextOwnBlow") == clean && found.Count == 0 == clean, $"{what}, first burst {first}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(", ", c.Excused.Select(e => e.Rule))}");
            }
        }

        private static void Stands(System.Collections.Generic.List<Ev> side, int enemy, double x, double y)
        {
            foreach (double at in new[] { 49.95, 50.05, 50.15, 50.25, 50.35 }) side.Add(New(at, "ene", enemy.ToString(), Session.N(x), Session.N(y), "90", "Idle", "0", "Idle"));
        }

        // versus-match-chaos 2027-01-01_08-16-53, 150.6 s, with its distances and times: an Earth Axe leaps and bursts a second time.
        [Test]
        private static void SoundsOfTheTwoBurstsOfAnAxeAreNoPair()
        {
            foreach (var (what, struckHere, heardHere, offHere, by, heardThere, clean) in new[]
            {
                ("as recorded", true, false, 0.0, "w0", false, true), ("the guest's first burst missed that one", false, false, 0.0, "w0", false, false),
                ("it was heard there too, elsewhere", true, true, 0.0, "w0", false, false), ("too far from the other one to be left out: it is missing", true, false, 0.6, "w0", false, false),
                ("another wizard's blow", true, false, 0.0, "w1", false, false), ("the host's second burst was heard on that enemy, elsewhere", true, false, 0.0, "w0", true, false),
            })
            {
                var s = PlacesTests.Newer();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool here = side == s.Guest;
                    int n = 900;
                    void Blow(double at, string whom, string damage, string from, bool heard, double x, double y)
                    {
                        side.Add(New(at, "hit", whom, damage, "0", from));
                        if (heard) side.Add(New(at, "snd", (n++).ToString(), "ImpactEarth", Session.N(x), Session.N(y), "1", "0", "0", "-1.00", "1.00"));
                    }
                    Stands(side, 801, 100, 99);
                    Stands(side, 802, here ? 100.52 : 100.77, here ? 97.73 - offHere : 97.21);
                    Stands(side, 803, 97.57, 103.67);
                    Blow(50, "e801", "10", "w0", true, 100, 100);
                    if (!here) Blow(50, "e802", "10", "w0", true, 100.77, 98.21);
                    else if (struckHere) Blow(50, "e802", "10", "w0", heardHere, 104.5, 95);
                    if (here) Blow(50.28, "e803", "30", by, true, 97.57, 104.67);
                    else if (heardThere) Blow(50.28, "e803", "30", "w0", true, 90, 110);
                    side.ByTime();
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "snd").Select(m => m.Text).ToList();
                T.Check(c.Excused.Any(e => e.Rule == "OnTwoBodiesOfOneBurst") == clean && found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(", ", c.Excused.Select(e => e.Rule))}");
            }
        }
    }
}
