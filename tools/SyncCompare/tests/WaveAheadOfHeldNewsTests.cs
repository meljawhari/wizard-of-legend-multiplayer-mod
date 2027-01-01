using System.Linq;

namespace SyncCompare.Tests
{
    internal static class WaveAheadOfHeldNewsTests
    {
        // attack-meets-1+fps120 2027-01-01_09-39-50, 239.8 s, as recorded.
        [Test]
        private static void PiecesThatCameWhileATestHeldTheNewsOfTheBlow()
        {
            const string Dash = "EarthRogueEarthDash";
            foreach (var (what, held, gone, hostsNext, guestsNext, owner, clean) in new[]
            {
                ("as it was", true, 2, "Hurt", "Hurt", "-", true),
                ("no test held the news", false, 2, "Hurt", "Hurt", "-", false),
                ("one of the two stayed", true, 1, "Hurt", "Hurt", "-", false),
                ("none went", true, 0, "Hurt", "Hurt", "-", false),
                ("nobody struck the host's", true, 2, "Chase", "Hurt", "-", false),
                ("another end here", true, 2, "Dead", "Hurt", "-", false),
                ("the wave of a minion", true, 2, "Hurt", "Hurt", "m3", false),
            })
            {
                var s = new Session { TripMs = 7 };
                long t = Session.T0 + 50000;
                void Add(bool host, int at, string kind, string key, params string[] f) => (host ? s.Host : s.Guest).Add(new Ev { T = t + at, Kind = kind, Key = key, F = f });
                void Piece(bool host, int at, int nth, string y) => Add(host, at, "again", (120 + nth).ToString(), owner, Dash, "0.00", y, nth.ToString());
                Add(true, -302, "est", "16436", Dash);
                Piece(true, -32, 1, "2.72");
                Add(true, -31, "est", "16436", hostsNext);
                Add(true, 1493, "est", "16436", "Dead");
                Add(false, -134, "est", "16436", Dash);
                if (held) { Add(false, -126, "apart", "news", "0", "1"); Add(false, 155, "apart", "news", "0", "0"); }
                Piece(false, 129, 1, "2.72");
                Piece(false, 153, 2, "3.00");
                Piece(false, 170, 3, "2.89");
                Add(false, 170, "est", "16436", guestsNext);
                for (int i = 0; i < gone; i++) Add(false, 170, "gone", "-", "EarthFloorSpike", Dash, "0.02", "1", "0.00", "3.50");
                Add(false, 1500, "est", "16436", "Dead");
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Select(m => m.Text).Where(m => m.Contains("pieces on the host")).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "WaveAheadOfHeldNews") == clean, $"{what}: counted");
            }
        }
    }
}
