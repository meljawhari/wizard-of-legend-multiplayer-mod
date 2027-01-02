using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // The places where a thing in flight begins its sound anew (BeadsOnAFlight.cs).
    internal static class BeadsOnAFlightTests
    {
        private const string Spin = "FireSpinLoop";
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        // enemies-flame 2027-01-01_13-44-48, the way back of a fire boomerang on the host and on the first guest; the third of the guest's is the one that was told.
        private static readonly (int Ms, double X, double Y)[]
            Hosts = { (36703, 266.31, -270.63), (36868, 266.44, -273.27), (37033, 268.33, -274.92), (37216, 271.32, -274.94), (37381, 273.56, -273.73), (37563, 275.47, -271.59) },
            Guests = { (36783, 266.13, -271.88), (36949, 267.18, -274.15), (37131, 269.82, -275.12), (37330, 272.84, -274.21), (37512, 274.97, -272.29), (37612, 275.85, -270.96) },
            // enemies-flame+fps120 2026-12-31_11-34-49, before the word of the turn said which way (O731): the guest's came home on another curve.
            OldHosts = { (40964, 266.03, -269.51), (41131, 265.67, -271.98), (41301, 267.30, -274.06), (41471, 269.94, -274.40), (41640, 272.29, -273.11), (41812, 273.73, -270.83), (41927, 273.69, -269.42) },
            OldGuests = { (41030, 265.22, -269.53), (41195, 263.65, -271.70), (41359, 263.81, -274.20), (41536, 265.97, -275.96), (41706, 268.65, -275.79), (41876, 270.91, -274.33) };

        private static string Text(double number) => number.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        private static Ev New(int ms, string kind, string key, params string[] f) => new Ev { T = Session.T0 + ms, Kind = kind, Key = key, F = f };
        private static Ev Sound(string name, int ms, double x, double y) => New(ms, "snd", "900", name, Text(x), Text(y), "1", "0", "0", "-1.00", "1.00");

        private static Comparer Compare(Session s, Dictionary<string, Rule>? rules = null)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), rules ?? Default, null);
        }

        private static bool Apart(IEnumerable<(int Ms, double X, double Y)> host, IEnumerable<(int Ms, double X, double Y)> guest, string sound = Spin)
        {
            var s = PlacesTests.Newer();
            foreach (var (ms, x, y) in host) s.Host.Add(Sound(sound, ms, x, y));
            foreach (var (ms, x, y) in guest) s.Guest.Add(Sound(sound, ms, x, y));
            return Compare(s).Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("units apart"));
        }

        [Test]
        private static void ABoomerangMaySoundMidwayBetweenTwoOfTheHosts()
        {
            T.Check(!Apart(Hosts, Guests), "as it was recorded");
            T.Check(Apart(Hosts, Guests, "RockFormTest"), "a sound that is no trail");
            T.Check(Apart(OldHosts, OldGuests), "home on another curve");
            T.Check(Apart(Hosts, Guests.Select(g => (g.Ms, g.X, g.Y - 2.5))), "beside its way");
            T.Check(Apart(Hosts, Guests.Select(g => (g.Ms, g.X + 20, g.Y))), "further than it ever flew");
        }

        [Test]
        private static void AfterTheHostsLastSoundItMayFlyOnAsFarAsTheTimeAllows()
        {
            // The host's flies to the right at 16 units a second and sounds last at 50.34 s, at 105.44.
            var host = new[] { (50000, 100.0, 100.0), (50170, 102.72, 100.0), (50340, 105.44, 100.0) };
            foreach (var (what, ms, x, y, told) in new[]
            {
                ("as far as it flew", 50450, 107.20, 100.0, false), ("a little beside", 50450, 107.10, 100.4, false), ("further than it can have flown", 50450, 108.00, 100.0, true),
                ("beside the way", 50450, 107.00, 101.0, true), ("straight beside the last one", 50450, 105.44, 102.0, true),
                ("before the host's last one", 50330, 107.20, 100.0, true), ("a whole sound later", 50520, 108.30, 100.0, true),
            })
                T.Check(Apart(host, new[] { (50010, 100.0, 100.0), (50180, 102.72, 100.0), (ms, x, y) }) == told, what);
            T.Check(Apart(host.Append((50510, 108.16, 103.0)), new[] { (50010, 100.0, 100.0), (50180, 102.72, 100.0), (50450, 107.20, 100.0), (50515, 108.16, 103.0) }) == false
                && Apart(host.Append((50510, 106.00, 104.0)), new[] { (50010, 100.0, 100.0), (50180, 102.72, 100.0), (50450, 107.20, 100.0), (50515, 106.00, 104.0) }), "once the host's sounded again, the line to that one counts");
        }

        [Test]
        private static void TheComparisonSaysWhereTheHostsOwnSoundsLieTooFarApart()
        {
            foreach (var (what, sound, shot, step, second, elsewhere, trail, told) in new[]
            {
                ("far apart", "StandardSpin", "PoisonBolasProjectile", 7.0, false, false, false, true), ("close enough", "StandardSpin", "PoisonBolasProjectile", 2.5, false, false, false, false),
                ("just under twice the limit", "StandardSpin", "PoisonBolasProjectile", 2.9, false, false, false, true), ("two flew at once", "StandardSpin", "PoisonBolasProjectile", 7.0, true, false, false, false),
                ("another thing sounded in between", "StandardSpin", "PoisonBolasProjectile", 2.5, false, true, false, false), ("judged along its way", Spin, "FireBoomerang", 2.9, false, false, true, false),
                ("the boomerang before it was a trail", Spin, "FireBoomerang", 2.9, false, false, false, true), ("a shot that is not listed", "StandardSpin", "RockTest", 7.0, false, false, false, false),
            })
            {
                var s = PlacesTests.Newer();
                foreach (var game in new[] { s.Host, s.Guest })
                {
                    game.Add(New(50000, "prj", "901", "e5", shot, "100.00", "100.00"));
                    for (int i = 0; i < 3; i++) game.Add(Sound(sound, 50100 + i * 500, 100 + i * step, 100));
                    game.Add(New(51300, "went", "p901", Text(100 + 2 * step), "100.00"));
                    if (second) game.Add(New(50050, "prj", "902", "e5", shot, "100.00", "120.00"));
                    if (second) game.Add(New(51350, "went", "p902", Text(100 + 2 * step), "120.00"));
                    if (elsewhere) game.Add(Sound(sound, 50300, 100, 110));
                    if (elsewhere) game.Add(Sound(sound, 53000, 100, 110));
                }
                var rules = Rules.Load();
                if (!trail) rules["snd"].Trails = new[] { "DrillLoop" };
                var c = Compare(s, rules);
                T.Check(c.Warnings.Any(w => w.Contains("the host's own lie up to")) == told && !c.Mismatches.Any(m => m.Text.Contains(sound)), what);
            }
        }

        // The table of LoopSounds.cs has every sound that the game begins anew so. The names here are only those of shots.
        [Test]
        private static void EachOfTheSoundsIsJudgedOneWayOnly() =>
            T.Check(Default["snd"].Beads.All(b => b.Split('/').Length == 2) && Default["snd"].Beads.Select(b => b.Split('/')[0]).Distinct().Count() == Default["snd"].Beads.Length, "sound/shot, each sound once");
    }
}
