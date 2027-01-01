// OnACircle.cs: what lies on a circle around a wizard at a moment that a blow, a dash or the end of its time chose.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class OnACircleTests
    {
        private const string Him = "3"; // a wizard that the made-up session does not have
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static void Add(List<Ev> to, double sec, string kind, string key, params string[] f) => to.Add(new Ev { T = Session.T0 + (long)Math.Round(sec * 1000), Kind = kind, Key = key, F = f });
        private static void Wizard(List<Ev> to, double sec, double x, double y) => Add(to, sec, "wiz", Him, Session.N(x), Session.N(y), "500", "Idle", "2", "IdleDown");
        private static void Effect(List<Ev> to, double sec, string name, double x, double y) => Add(to, sec, "cos", "900", name, Session.N(x), Session.N(y), "1.00", "90", "4-4-4-4", "Default");
        private static void Sound(List<Ev> to, double sec, string name, double x, double y) => Add(to, sec, "snd", "900", name, Session.N(x), Session.N(y), "1", "0", "0");

        private static int Told(Session s, string name)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null).Mismatches.Count(m => m.Text.Contains(name));
        }

        // soak-versus-4p 2026-12-30_08-25-10, 1184.1 s.
        [Test]
        private static void ThePuffsOfASwirlThatABlowEndedLieAsItWasTurned()
        {
            foreach (var (what, turn, middle, apart, struck, cast, told) in new[]
            {
                ("turned further", 71, 0.0, 2.0, true, true, false), ("turned so far that the pairs cross", 40, 0.0, 2.0, true, true, false), ("turned back", -71, 0.0, 2.0, true, true, false), ("elsewhere", 71, 3.0, 2.0, true, true, true),
                ("not struck here", 71, 0.0, 2.0, false, true, true), ("no swirl", 71, 0.0, 2.0, true, false, true), ("not those two", 71, 0.0, 2.3, true, true, true),
            })
            {
                var s = PlacesTests.Newer();
                Put(s.Host, 0, 24, 0, 2, true, true);
                Put(s.Guest, 0.008, 24 + turn, middle, apart, struck, cast);
                int found = Told(s, "SmokeEmitter");
                T.Check(found > 0 == told, $"{what}: {found}");
            }

            static void Put(List<Ev> to, double late, double degrees, double aside, double apart, bool struck, bool cast)
            {
                double way = degrees * Math.PI / 180, x = 300 + aside, y = 300;
                foreach (double sec in new[] { 49.7, 49.9, 50.0, 50.1 }) Wizard(to, sec + late, x, y);
                Add(to, 49.8 + late, "wst", Him, "UseFlameSwirl", "UseFlameSwirl");
                if (cast) Add(to, 49.82 + late, "atk", "901", "w" + Him, "UseFlameSwirl", Session.N(x), Session.N(y));
                if (struck) Add(to, 50 + late, "wst", Him, "Hurt", "-");
                foreach (double far in new[] { 2, 2 + apart }) Effect(to, 50 + late, "SmokeEmitter", x + far * Math.Cos(way) - Math.Sin(way), y + far * Math.Sin(way) + Math.Cos(way));
            }
        }

        // The same run, 953.6 s: he dashes 40 units a second.
        [Test]
        private static void TheRocksFallToPiecesWhereTheirWizardDashes()
        {
            foreach (var (what, down, rocks, wizard, speed, turned, told) in new[]
            {
                ("on his way", 1.9, 4, 0.0, 40.0, 0.0, false), ("he was not there", 1.9, 4, -4.0, 40.0, 0.0, true), ("he stood", 1.9, 4, 0.0, 0.0, 0.0, true),
                ("another shape", 1.9, 4, 0.0, 40.0, 45.0, true), ("one rock less", 1.9, 3, 0.0, 40.0, 0.0, true),
            })
            {
                var s = PlacesTests.Newer();
                Put(s.Host, 0, 4, 0, 40, 0);
                Put(s.Guest, down, rocks, wizard, speed, turned);
                int found = Told(s, "EarthPebble");
                T.Check(found > 0 == told, $"{what}: {found}");
            }

            static void Put(List<Ev> to, double down, int rocks, double at, double speed, double turned)
            {
                Add(to, 46, "atk", "902", "w" + Him, "SummonBoulderShield", "300.00", "300.00");
                // Written down every tenth of a second, he can be anywhere between two entries: his own place in that moment does not say where the rocks were.
                foreach (double ms in new[] { -200, -50, 50, 200 }) Wizard(to, 50 + ms / 1000, 300, 300 - at - speed * Math.Max(-50, Math.Min(50, ms)) / 1000);
                for (int i = 0; i < rocks; i++)
                {
                    double way = (15.6 + turned + 90 * i) * Math.PI / 180; // as they were then: the nearest one on the other screen is the next of the ring
                    Sound(to, 50, "EarthPebble", 300 + 1.75 * Math.Cos(way), 300 - down + 1.75 * Math.Sin(way));
                }
            }
        }

        // spells-lightning 2026-12-30_10-44-02, 165.3 s.
        [Test]
        private static void ASplinterEndsSomewhereOnItsCircle()
        {
            foreach (var (what, degrees, circle, began, lived, shot, told) in new[]
            {
                ("further round", 170, 2.8, 0.0, 9.77, "VoltSplinterProjectile", false), ("not round him", 170, 5.0, 0.0, 9.77, "VoltSplinterProjectile", true), ("begun elsewhere", 170, 2.8, 3.0, 9.77, "VoltSplinterProjectile", true),
                ("over long before", 170, 2.8, 0.0, 6.0, "VoltSplinterProjectile", true), ("another shot", 170, 2.8, 0.0, 9.77, "ShockDart", true),
            })
            {
                var s = PlacesTests.Newer();
                Put(s.Host, 90, 2.8, 0, 9.7, "VoltSplinterProjectile");
                Put(s.Guest, degrees, circle, began, lived, shot);
                int found = Told(s, "LightningHitEffect");
                T.Check(found > 0 == told, $"{what}: {found}");
            }

            static void Put(List<Ev> to, double degrees, double circle, double began, double lived, string shot)
            {
                double way = degrees * Math.PI / 180, x = 300 + circle * Math.Cos(way), y = 300.9 + circle * Math.Sin(way);
                foreach (double sec in new[] { 59.6, 59.9, 60.1 }) Wizard(to, sec, 300, 300);
                Add(to, 60 - lived, "prj", "903", "w" + Him, shot, Session.N(301 + began), "300.00", "4-4-4-4", "Effect");
                Add(to, 60, "went", "p903", Session.N(x), Session.N(y));
                Effect(to, 60, "LightningHitEffect", x, y);
            }
        }

        // versus-match-air at 120 pictures a second, 2026-12-31_16-35-49, 160.9 s: the host's spinner lived 108 ms longer and ended on the other side of its circle.
        [Test]
        private static void ASpinnerEndsSomewhereOnItsCircle()
        {
            foreach (var (what, degrees, circle, longerMs, shot, whose, thrown, stoodMs, told) in new[]
            {
                ("as recorded", 149.0, 1.2, -108, "AirSpinner", Him, 0.0, 0, false), ("the guest's lived longer", 211.0, 1.2, 108, "AirSpinner", Him, 0.0, 0, false), ("a blow, 87 ms later", -68.0, 1.6, 87, "AirSpinner", Him, 0.0, 0, false),
                ("it lived as long", 149.0, 1.2, 0, "AirSpinner", Him, 0.0, 0, true), ("the other way round", -120.0, 1.2, -108, "AirSpinner", Him, 0.0, 0, true), ("further round than it had time for", 149.0, 1.2, -40, "AirSpinner", Him, 0.0, 0, true),
                ("off its circle", 149.0, 3.2, -108, "AirSpinner", Him, 0.0, 0, true), ("another shot", 149.0, 1.2, -108, "AirBall", Him, 0.0, 0, true), ("another wizard's", 149.0, 1.2, -108, "AirSpinner", "2", 0.0, 0, true),
                ("much later", 149.0, 1.2, -200, "AirSpinner", Him, 0.0, 0, true),
                ("the blow threw its wizard", 149.0, 1.2, -108, "AirSpinner", Him, 3.0, 0, false), ("that screen stood still at the end", 170.0, 2.3, 288, "AirSpinner", Him, 0.0, 506, false),
                ("it stood for less", 170.0, 2.3, 288, "AirSpinner", Him, 0.0, 200, true),
            })
            {
                var s = PlacesTests.Newer();
                Put(s.Host, 0, 1.12, 0, "AirSpinner", Him, 0, 0);
                Put(s.Guest, degrees, circle, longerMs / 1000.0, shot, whose, thrown, stoodMs);
                int found = Told(s, "WindTwirlSmallEffect");
                T.Check(found > 0 == told, $"{what}: {found}");
            }

            static void Put(List<Ev> to, double degrees, double circle, double longer, string shot, string whose, double thrown, int stoodMs)
            {
                double way = degrees * Math.PI / 180, x = 300 + circle * Math.Cos(way), y = 300 + circle * Math.Sin(way), end = 60 + longer;
                foreach (double sec in new[] { 59.6, 59.8, end - 0.05 }) Wizard(to, sec, 300, 300);
                foreach (double sec in new[] { end + 0.003, end + 0.1 }) Wizard(to, sec, 300 + thrown, 300);
                if (stoodMs > 0) Add(to, end + 0.01, "feel", "-", "hitchMs", stoodMs + ".00");
                Add(to, 58.8, "prj", "903", "w" + whose, shot, "301.00", "300.00", "4-4-4-2", "Actor");
                Add(to, end, "went", "p903", Session.N(x), Session.N(y));
                Effect(to, end, "WindTwirlSmallEffect", x, y);
            }
        }
    }
}
