using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // SteeredAtTheOwnWizard.cs: a flame rogue's shuriken steers at the guest's own wizard, as recorded in fault-wan-200+fps120 2027-01-02_12-56-19 from 56.1 s on.
    internal static class SteeredAtTheOwnWizardTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static Ev New(int ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + ms, Kind = kind, Key = key, F = f };
        private static Ev Wizard(int ms, string slot, double y, double x = 298.25) => New(ms, "wiz", slot, Session.N(x), Session.N(y), "357", "Run", "2", "RunDown");
        private static Ev Burst(int ms, double y) => New(ms, "cos", "612", "HitSparkEmitter", "298.13", Session.N(y), "4.00", "90", "4-4-4-4", "Effect");

        private static Session Recorded()
        {
            var s = PlacesTests.Newer(); // with the layers of its effects: places are compared only then
            foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wiz" && e.T >= Session.T0 + 49500 && e.T <= Session.T0 + 51500);
            foreach (var side in new[] { s.Host, s.Guest })
                foreach (int ms in new[] { 0, 100, 200, 300, 400, 500, 600, 700, 800 }) side.Add(New(ms, "ene", "16415", "303.75", "-295.02", "228", "FlameRogueFireShuriken", "3", "Attack"));
            s.Host.AddRange(new[]
            {
                New(154, "prj", "113", "e16415", "FireShuriken", "303.75", "-294.27", "4-2-0-4", "Effect"), New(177, "turn", "p113", "153", "1.00"), Burst(595, -293.57), New(602, "went", "p113", "298.23", "-293.48"),
                Wizard(30, "1", -293.00), Wizard(132, "1", -293.00), Wizard(237, "1", -293.24), Wizard(346, "1", -294.59), Wizard(452, "1", -295.75), Wizard(569, "1", -297.11), Wizard(666, "1", -298.24),
                Wizard(30, "0", -295.92), Wizard(132, "0", -297.05), Wizard(237, "0", -298.20), Wizard(346, "0", -299.56), Wizard(452, "0", -300.72), Wizard(569, "0", -302.08), Wizard(666, "0", -303.21),
            });
            s.Guest.AddRange(new[]
            {
                New(312, "prj", "117", "e16415", "FireShuriken", "303.75", "-294.27", "4-2-0-4", "Effect"), New(333, "turn", "p117", "154", "1.00"), Burst(788, -295.16), New(790, "went", "p117", "298.19", "-295.04"),
                Wizard(173, "1", -293.91), Wizard(275, "1", -295.07), Wizard(378, "1", -296.24), Wizard(480, "1", -297.40), Wizard(587, "1", -298.63), Wizard(689, "1", -299.76), Wizard(790, "1", -300.93),
                Wizard(173, "0", -296.48), Wizard(275, "0", -297.64), Wizard(378, "0", -298.81), Wizard(480, "0", -299.97), Wizard(587, "0", -301.25), Wizard(689, "0", -302.41), Wizard(790, "0", -303.57),
            });
            return s;
        }

        [Test]
        private static void ItEndsFurtherToWhereTheOwnWizardWasAhead()
        {
            static void Each(List<Ev> side, string kind, string key, Action<Ev> change) => side.Where(e => e.Kind == kind && (key == "" || e.Key == key)).ToList().ForEach(change);
            static void Lower(Ev e, int field, double by) => e.F[field] = Session.N(double.Parse(e.F[field], System.Globalization.CultureInfo.InvariantCulture) + by);
            foreach (var (what, change, told) in new (string, Action<Session>, bool)[]
            {
                ("as recorded", s => { }, false),
                ("another shot", s => { Each(s.Host, "prj", "", e => e.F[1] = "AnotherShot"); Each(s.Guest, "prj", "", e => e.F[1] = "AnotherShot"); }, true),
                ("another enemy's on the guest", s => Each(s.Guest, "prj", "", e => e.F[0] = "e16416"), true),
                ("the guest's was thrown from elsewhere", s => Each(s.Guest, "prj", "", e => Lower(e, 3, -1)), true),
                ("the guest's was thrown another way", s => Each(s.Guest, "turn", "", e => e.F[0] = "170"), true),
                ("thrown at the host's wizard", s => { Each(s.Host, "turn", "", e => e.F[0] = "-168"); Each(s.Guest, "turn", "", e => e.F[0] = "-168"); }, true),
                ("the own wizard was where the host's was", s => { s.Guest.RemoveAll(e => e.Kind == "wiz" && e.Key == "1"); s.Guest.AddRange(s.Host.Where(e => e.Kind == "wiz" && e.Key == "1").Select(e => New((int)(e.T - Session.T0 - 50000) + 158, "wiz", "1", e.F.ToArray()))); }, true),
                ("the own wizard was behind", s => Each(s.Guest, "wiz", "1", e => Lower(e, 1, 7)), true),
                ("it ended further aside than the wizard was ahead", s => { Each(s.Guest, "cos", "612", e => Lower(e, 2, -3)); Each(s.Guest, "went", "", e => Lower(e, 1, -3)); }, true),
                ("it ended to the other side", s => { Each(s.Guest, "cos", "612", e => Lower(e, 2, 3.2)); Each(s.Guest, "went", "", e => Lower(e, 1, 3.2)); }, true),
                ("it met a wizard on the guest", s => Each(s.Guest, "wiz", "0", e => e.F[1] = "-296.00"), true),
                ("it met a wizard on the host", s => Each(s.Host, "wiz", "0", e => e.F[1] = "-294.40"), true),
                ("it flew much longer on the guest", s => { Each(s.Guest, "prj", "", e => e.T -= 120); Each(s.Guest, "turn", "", e => e.T -= 120); }, true),
                ("the burst was not the shuriken's", s => Each(s.Guest, "went", "", e => Lower(e, 1, 1)), true),
            })
            {
                var s = Recorded();
                change(s);
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null);
                var found = c.Mismatches.Where(m => m.Kind == "cos").ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }
    }
}
