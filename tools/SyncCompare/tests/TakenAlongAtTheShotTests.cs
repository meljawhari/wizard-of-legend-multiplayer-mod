using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // TakenAlongAtTheShot.cs: the second Fire Arc of a wizard that the air boss takes along, by the numbers of fault-dropout-on-death 2027-01-02_08-25-27 at 120, client3, from 76.819 s on.
    internal static class TakenAlongAtTheShotTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();
        private const long At = Session.T0 + 50000 - 76000;

        private static readonly (int Ms, double X, double Y)[]
            HostWizard = { (76712, 4.16, 46.31), (76819, 3.73, 46.25), (76841, 3.76, 46.15), (76928, 3.68, 45.98), (76977, 3.01, 44.43), (77029, 2.55, 43.26), (77134, 1.99, 41.83), (77259, 1.75, 41.21) },
            GuestWizard = { (76696, 4.45, 45.71), (76791, 4.43, 45.42), (76805, 4.36, 45.49), (76910, 4.33, 45.53), (77030, 3.14, 44.16), (77086, 2.45, 42.79), (77133, 2.14, 42.21), (77239, 1.84, 41.43) },
            GuestStaysBehind = { (76696, 4.45, 45.71), (76791, 4.43, 45.42), (76805, 4.36, 45.49), (76910, 4.33, 45.53), (77030, 3.14, 44.16), (77086, 3.90, 44.90), (77133, 3.90, 44.90), (77239, 3.90, 44.90) },
            Boss = { (76819, 4.39, 47.14), (76918, 4.39, 47.14), (76928, 3.96, 46.54), (77029, 1.78, 43.55), (77060, 1.57, 43.25), (77134, 1.10, 43.66) };

        private static void Path(List<Ev> to, string kind, string key, (int Ms, double X, double Y)[] way, double aside = 0)
        {
            foreach (var (ms, x, y) in way)
                to.Add(new() { T = At + ms, Kind = kind, Key = key, F = kind == "wiz" ? new[] { Session.N(x), Session.N(y), "40", "ShootFireArc", "2" } : new[] { Session.N(x + aside), Session.N(y), "1989", "AirBossAirRail", "2" } });
        }

        private static void Arc(List<Ev> to, int ms, double x, double y, string who) =>
            to.Add(new() { T = At + ms, Kind = "atk", Key = "9125", F = new[] { who, "ShootFireArc", Session.N(x), Session.N(y) } });

        private static List<string> Told((int, double, double)[] guest, bool boss = true, double bossAside = 0, double x = 3.80, double y = 47.65, int guestMs = 77006, string who = "w1")
        {
            var s = new Session(0);
            foreach (var list in new[] { s.Host, s.Guest })
                list.RemoveAll(e => (e.Kind == "wiz" && e.Key == who[1..] || e.Kind == "atk") && e.T >= At + 75500 && e.T <= At + 78500);
            Path(s.Host, "wiz", who[1..], HostWizard);
            Path(s.Guest, "wiz", who[1..], guest);
            if (boss) Path(s.Host, "ene", "9443", Boss, bossAside);
            Arc(s.Host, 77045, 2.47, 45.03, who);
            Arc(s.Guest, guestMs, x, y, who);
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null)
                .Mismatches.Where(m => m.Text.Contains("attack ShootFireArc at")).Select(m => m.Text).ToList();
        }

        private static void Check(string what, int told, List<string> found) => T.Check(found.Count == told, $"{what}: {string.Join(" | ", found)}");

        [Test]
        private static void AShotLetGoAsABossTookTheWizardAlong() => Check("as recorded", 0, Told(GuestWizard));

        [Test]
        private static void AnyOtherShotThatBeganElsewhereIsTold()
        {
            Check("no boss", 1, Told(GuestWizard, boss: false));
            Check("the boss rushed by four units aside", 1, Told(GuestWizard, bossAside: 4));
            Check("the guest's wizard never came after it", 1, Told(GuestStaysBehind));
            Check("it left two units beside the guest's wizard", 1, Told(GuestWizard, x: 5.80));
            Check("it left further back than the host's wizard had been", 1, Told(GuestWizard, y: 49.65));
            Check("another player's wizard", 1, Told(GuestWizard, who: "w0"));
        }
    }
}
