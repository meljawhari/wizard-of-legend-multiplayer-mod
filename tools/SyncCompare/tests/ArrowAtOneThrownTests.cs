using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // ArrowAtOneThrown.cs: the arrow of a phantom archer and the enemy that a blow was throwing, as recorded in spells-chaos 2027-01-02_04-40-00 from 69.3 s on.
    internal static class ArrowAtOneThrownTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();
        private const string Enemy = "9389";

        private static Ev New(int ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + ms, Kind = kind, Key = key, F = f };
        private static Ev Body(int ms, string x, string y) => New(ms, "ene", Enemy, x, y, "100", "Hurt", "1", "Hurt");

        private static Session Recorded()
        {
            var s = new Session(0);
            s.Host.AddRange(new[]
            {
                New(0, "est", Enemy, "Hurt"), Body(1, "-2.50", "37.82"), New(49, "prj", "9148", "w1", "PhantomArrow", "0.23", "38.61", "2-2-4-2", "Effect"), New(83, "turn", "p9148", "-", "1.00", "unsent"),
                Body(131, "-2.51", "37.82"), Body(149, "-2.52", "37.77"), Body(198, "-2.56", "37.59"), Body(265, "-2.88", "36.33"), New(315, "turn", "p9148", "-157", "1.00"), Body(346, "-3.08", "35.52"), Body(363, "-3.15", "35.46"),
            });
            s.Guest.AddRange(new[]
            {
                New(0, "est", Enemy, "Hurt"), Body(1, "-2.72", "37.53"), New(-2, "prj", "9148", "w1", "PhantomArrow", "0.23", "38.44", "2-2-4-2", "Effect"), New(32, "turn", "p9148", "-", "1.00", "unsent"),
                Body(131, "-2.66", "37.73"), Body(148, "-2.62", "37.76"), Body(231, "-2.55", "37.63"), Body(263, "-2.69", "37.09"), New(263, "turn", "p9148", "179", "1.00"), Body(379, "-3.06", "35.61"), Body(413, "-3.11", "35.54"),
            });
            return s;
        }

        [Test]
        private static void ItGoesAfterTheOneThatIsThrownWhereEachScreenHasIt()
        {
            void Both(Session s, Action<Ev> change) => s.Host.Concat(s.Guest).ToList().ForEach(change);
            foreach (var (what, change, told) in new (string, Action<Session>, bool)[]
            {
                ("as recorded", s => { }, false),
                ("the host's flew elsewhere", s => s.Host.FindLast(e => e.Key == "p9148")!.F[0] = "-130", true),
                ("the guest's flew elsewhere", s => s.Guest.FindLast(e => e.Key == "p9148")!.F[0] = "160", true),
                ("another shot", s => Both(s, e => { if (e.Kind == "prj" && e.Key == "9148") e.F[1] = "AnotherShot"; }), true),
                ("nobody had struck it", s => Both(s, e => { if (e.Kind == "est" && e.Key == Enemy) e.F[0] = "Chase"; }), true),
                ("struck on the host only", s => s.Guest.Find(e => e.Kind == "est" && e.Key == Enemy)!.F[0] = "Chase", true),
                ("the host's had been further down for long", s => s.Host.ForEach(e => { if (e.Kind == "ene" && e.Key == Enemy && e.T < Session.T0 + 50260) { e.F[0] = "-2.88"; e.F[1] = "36.33"; } }), true),
                ("the guest's enemy lay elsewhere", s => s.Guest.ForEach(e => { if (e.Kind == "ene" && e.Key == Enemy) e.F[1] = "36.60"; }), true),
            })
            {
                var s = Recorded();
                change(s);
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null);
                var found = c.Mismatches.Where(m => m.Kind == "prj").ToList();
                T.Check(found.Count == (told ? 1 : 0), $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }
    }
}
