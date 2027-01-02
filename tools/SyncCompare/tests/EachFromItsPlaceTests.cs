using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // EachFromItsPlace.cs: two phantom archers of one wizard that let go at nearly the same time, as recorded in spells-chaos 2027-01-02_07-09-17 from 72.3 s on.
    internal static class EachFromItsPlaceTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static void Shot(List<Ev> to, int ms, string key, double x, double y, string way, string owner = "w1", string name = "PhantomArrow")
        {
            to.Add(new() { T = Session.T0 + 50000 + ms, Kind = "prj", Key = key, F = new[] { owner, name, Num(x), Num(y), "2-2-4-2", "Effect" } });
            to.Add(new() { T = Session.T0 + 50200 + ms, Kind = "turn", Key = "p" + key, F = new[] { way, "1.00" } });
        }

        private static string Num(double x) => x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

        private static List<string> Told(Session s)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null).Mismatches.Where(m => m.Text.Contains("another way")).Select(m => m.Text).ToList();
        }

        [Test]
        private static void EachOfTwoArchersArrowsGoesWithItsOwn()
        {
            foreach (var (what, guestLeft, guestRight, leftX, lateMs, owner, name, told) in new (string, string, string, double, int, string, string, int)[]
            {
                ("as recorded", "-157", "-26", -2.03, 13, "w1", "PhantomArrow", 0),
                ("the shots of two sentries", "-157", "-26", -2.03, 13, "w1", "SentryShot", 0),
                ("those of an enemy", "-157", "-26", -2.03, 13, "e7", "SomeShot", 0),
                ("archers that stand one unit apart", "-157", "-26", 0.73, 13, "w1", "PhantomArrow", 0),
                ("the left one's flew elsewhere", "-120", "-26", -2.03, 13, "w1", "PhantomArrow", 1),
                ("the right one's flew elsewhere", "-157", "10", -2.03, 13, "w1", "PhantomArrow", 1),
                ("each flew the other's way", "-26", "-157", -2.03, 13, "w1", "PhantomArrow", 2),
                ("the left one began elsewhere", "-157", "-26", -4.50, 13, "w1", "PhantomArrow", 2),
                ("they are a second apart", "-157", "-26", -2.03, 1000, "w1", "PhantomArrow", 2),
            })
            {
                var s = new Session(0);
                Shot(s.Host, 0, "9152", leftX == 0.73 ? 0.70 : -2.16, leftX == 0.73 ? 41.97 : 40.55, "-158", owner, name);
                Shot(s.Host, 0, "9153", 1.73, 41.97, "-27", owner, name);
                Shot(s.Guest, -71, "9152", 1.73, 41.98, guestRight, owner, name);
                Shot(s.Guest, lateMs, "9153", leftX, leftX == 0.73 ? 41.97 : 40.44, guestLeft, owner, name);
                var found = Told(s);
                T.Check(found.Count == told, $"{what}: {string.Join(" | ", found)}");
            }
        }

        [Test]
        private static void ThreeInARoundFindTheirsAndOneHandKeepsItsOrder()
        {
            var places = new[] { (X: -4.0, Way: "170"), (X: 0.0, Way: "80"), (X: 4.0, Way: "-10") };
            foreach (var (what, wrong, told) in new[] { ("three archers", false, 0), ("one of them wrongly", true, 1) })
            {
                var s = new Session(0);
                for (int i = 0; i < 3; i++) Shot(s.Host, 70 * i, "915" + i, places[i].X, 40, places[i].Way);
                for (int i = 0; i < 3; i++) Shot(s.Guest, 70 * i, "915" + i, places[(i + 1) % 3].X + 0.1, 40, wrong && i == 0 ? "120" : places[(i + 1) % 3].Way);
                var found = Told(s);
                T.Check(found.Count == told, $"{what}: {string.Join(" | ", found)}");
            }

            // A volley from one hand, 70 ms from shot to shot: the second and the third were thrown the other way round on the guest.
            var hand = new Session(0);
            for (int i = 0; i < 3; i++) Shot(hand.Host, 70 * i, "915" + i, 0.1 * i, 40, (30 * i).ToString());
            foreach (var (i, of) in new[] { (0, 0), (1, 2), (2, 1) }) Shot(hand.Guest, 70 * i, "915" + i, 0.1 * of, 40, (30 * of).ToString());
            T.Check(Told(hand).Count == 2, $"one hand: {string.Join(" | ", Told(hand))}");
        }
    }
}
