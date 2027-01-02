// SwordsDueAtTheCast.cs, with what was recorded in spells-versus-chaos-host at 120 pictures, 2027-01-02_09-17-18, from 87.3 s (here 48.3), and with near ones that must still be told.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SwordsDueAtTheCastTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // When each of the old storm's swords fell on the guest, and where; the host's fell 23 ms sooner.
        private static readonly (double At, double X, double Y)[] Old = { (50.190, 23.88, -24), (50.231, 30.63, -22), (50.266, 25, -24), (50.317, 28.38, -21), (50.361, 25, -22), (50.394, 28.38, -24), (50.427, 28.38, -23) };
        private static readonly (double X, double Y)[] Places = { (27.25, -21), (30.63, -21), (29.50, -25), (25, -23), (25, -21), (29.50, -24), (27.25, -23), (23.88, -22) };

        [Test]
        private static void SwordsThatWereDueInTheLongPictureOfTheNextCast()
        {
            const double Behind = 0.023;
            // lacks: which of the old swords did not fall on the other screen. long: how long the picture was that ended there with the new cast.
            void Case(string what, bool clean, int[] lacks, double ms = 72.5, double ends = 50.411, int lacksNew = -1, bool swapped = false)
            {
                var s = new Session(0);
                var (with, without) = swapped ? (s.Host, s.Guest) : (s.Guest, s.Host);
                foreach (var list in new[] { with, without })
                {
                    bool all = list == with;
                    double late = all ? 0 : -Behind, cast = all ? 50.427 : 50.412;
                    int number = 900;
                    void Strike(double t, double x, double y) => list.Add(New(t, "atk", number++.ToString(), "w1", "UseChaosSwordStorm", Session.N(x), Session.N(y)));
                    foreach (double at in new[] { 48.3, cast })
                    {
                        list.Add(New(at, "wst", "1", "UseChaosSwordStorm", "UseChaosSwordStorm"));
                        list.Add(New(at + 0.4, "wst", "1", "Idle", "-"));
                    }
                    for (int i = 0; i < Old.Length; i++)
                        if (all || !lacks.Contains(i)) Strike(Old[i].At + late, Old[i].X, Old[i].Y);
                    for (int i = 0; i < 60; i++)
                        if (all || i != lacksNew) Strike(51.35 + i * 0.03 + late, Places[i * 5 % 8].X, Places[i * 5 % 8].Y);
                    if (!all && ms > 0) list.Add(New(ends, "feel", "-", "hitchMs", Session.N(ms)));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                string found = string.Join(" | ", c.Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text));
                what += swapped ? ", the other way round" : "";
                T.Check(found == "" == clean, $"{what}: clean should be {clean}: {found}");
                if (clean) T.Check(c.Excused.Any(e => e.Rule == "ForgottenByTheNextStorm"), $"{what}: counted");
            }
            int[] both = { 5, 6 };
            foreach (bool swapped in new[] { false, true })
            {
                Case("as recorded", true, both, swapped: swapped);
                Case("no long picture", false, both, ms: 0, swapped: swapped);
                Case("the long picture was over before the cast", false, both, ends: 50.330, swapped: swapped);
                Case("one more was due before that picture", false, new[] { 4, 5, 6 }, ms: 55, swapped: swapped);
                Case("one in the middle of the old storm is missing too", false, new[] { 2, 5, 6 }, swapped: swapped);
                Case("one of the new storm is missing too", false, both, lacksNew: 30, swapped: swapped);
            }
        }
    }
}
