// CoilsOfTheLastBoss.cs: two plays of 2027-01-01 as they were recorded, and near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class CoilsOfTheLastBossTests
    {
        private static Ev At(long ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50_000 + ms, Kind = kind, Key = key, F = f };

        private static void Judge(string what, int told, Session s, string kind, string words, string rule, int letOff = 0)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains(words)).Select(m => m.Text).ToList();
            T.Check(found.Count == told, $"{what}: {found.Count} rows, {told} expected: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == (told == 0 || letOff > 0), $"{what}: by that rule, of {string.Join(" ", c.Excused.Select(e => e.Rule))}");
        }

        // boss-sync-last2 2027-01-01_14-31-21, second recording: the host's clock said 53933 as he left the attack there, 54102 on the guest.
        private static readonly (string FromX, string FromY, string HostX, string HostY, string GuestX, string GuestY)[] Ends =
        {
            ("-16.03", "147.16", "13.31", "141.32", "2.57", "141.22"), ("-16.03", "147.16", "20.93", "143.75", "-5.97", "143.95"),
            ("-17.16", "141.15", "21.56", "140.44", "-6.62", "140.48"), ("-13.47", "152.71", "19.52", "146.81", "-4.49", "147.15"),
        };

        private static void Turn(string what, int told, string before = "3", string after = "0", string guestAfter = "0", string state = "FinalBossChaosGrab", string next = "Dash", string boss = "FinalBoss",
            string shot = "MortalCoilProjectile", string lastX = "19.52", string lastY = "146.81", string guestLastX = "-4.49", long endsAfter = 0, bool ended = true, int letOff = 0)
        {
            var s = new Session(0);
            foreach (var (side, left) in new[] { (s.Host, 0L), (s.Guest, 169L) })
            {
                bool host = side == s.Host;
                side.Add(At(-9000, "esp", "16389", boss, "0.00", "147.00"));
                side.Add(At(-9000, "est", "16389", "Ready"));
                side.Add(At(left - 2616, "est", "16389", state));
                side.Add(At(left - 65, "ene", "16389", "7.79", "138.56", "222", state, before, "BackhandRight"));
                side.Add(At(left, "ene", "16389", "7.79", "138.56", "222", state, host ? before : guestAfter, "BackhandRight"));
                side.Add(At(left, "est", "16389", next));
                side.Add(At(left + 17, "ene", "16389", "7.78", "138.57", "222", next, host ? after : guestAfter, "DashUp"));
                for (int i = 0; i < Ends.Length; i++)
                {
                    var e = Ends[i];
                    var (x, y) = host ? (e.HostX, e.HostY) : (e.GuestX, e.GuestY);
                    if (i == Ends.Length - 1) (x, y) = host ? (lastX, lastY) : (guestLastX, y);
                    side.Add(At(left - (i == 0 ? 926 : 678), "prj", (9060 + i).ToString(), "e16389", shot, e.FromX, e.FromY, "4-4-4-4", "Effect"));
                    side.Add(At(left + endsAfter + 1, "snd", (9216 + i).ToString(), "EnemyDead", x, y, "1", "0", "0", "-1.00", "1.16"));
                    if (ended) side.Add(At(left + endsAfter + 17, "went", "p" + (9060 + i), x, y));
                }
            }
            Judge(what, told, s, "snd", "sound EnemyDead: at (", "CoilsMirroredAsTheLastBossTurned", letOff);
        }

        [Test]
        private static void TheHostsCoilsEndMirroredAsHeTurns() => Turn("as in the run", 0);

        [Test]
        private static void OtherPlacesOfTheSoundAreTold()
        {
            Turn("no turn on either", 4, after: "3", guestAfter: "3");
            Turn("no turn on the guest", 4, guestAfter: "3");
            Turn("a turn, but not from the left", 4, before: "2");
            Turn("he left another attack", 4, state: "FinalBossSuperBeam");
            Turn("he had left it a while ago", 4, endsAfter: 120);
            Turn("another enemy", 4, boss: "ChaosBoss");
            Turn("another shot of his", 4, shot: "ChaosOrbProjectile");
            Turn("no coil ended there", 4, ended: false);
        }

        [Test]
        private static void OneThatIsNotMirroredIsTold()
        {
            const int Others = 3; // those stay let off
            Turn("a unit beside the mirrored place", 1, lastX: "20.90", letOff: Others);
            Turn("another height", 1, lastY: "148.00", letOff: Others);
            // Two rows: each stands nearest to another coil's.
            Turn("the guest's on the far side and the host's where it flew", 2, lastX: "-4.49", guestLastX: "19.52", letOff: Others);
        }

        // boss-sync-last2+fps120 2027-01-02_06-06-10, second recording: the coil set out at 53087 on the host and at 53242 on the guest, he left at 54114 and 54173.
        private static void Cut(string what, int told, long guestFrom = 155, long guestLeft = 1086, string state = "FinalBossChaosGrab", string guestState = "FinalBossChaosGrab", string next = "Dash", string guestNext = "Dash", string boss = "FinalBoss",
            string shot = "MortalCoilProjectile", string guestStartY = "145.62", string hostX = "0.48", string hostY = "137.37", string guestX = "3.16", string guestY = "138.41", long endsAfter = 0, bool ended = true)
        {
            var s = new Session(0);
            foreach (var (side, from, left) in new[] { (s.Host, 0L, 1027L), (s.Guest, guestFrom, guestLeft) })
            {
                bool host = side == s.Host;
                var (x, y) = host ? (hostX, hostY) : (guestX, guestY);
                side.Add(At(-9000, "esp", "16389", boss, "0.00", "147.00"));
                side.Add(At(-9000, "est", "16389", "Ready"));
                side.Add(At(host ? -1931 : -1777, "est", "16389", host ? state : guestState));
                side.Add(At(from, "prj", "9021", "e16389", shot, "21.65", host ? "145.61" : guestStartY, "4-4-4-4", "Effect"));
                side.Add(At(left, "est", "16389", host ? next : guestNext));
                side.Add(At(left + endsAfter + 1, "snd", "9110", "EnemyDead", x, y, "1", "0", "0", "-1.00", "1.16"));
                if (ended) side.Add(At(left + endsAfter + 9, "went", "p9021", x, y));
            }
            Judge(what, told, s, "snd", "sound EnemyDead: at (", "CoilCutOnItsWayAsTheLastBossLeft");
        }

        [Test]
        private static void ACoilCutOnItsWayIsHeardWhereItWas()
        {
            Cut("as in the run", 0);
            Cut("the host's flew shorter", 0, guestFrom: -155, guestLeft: 970, hostX: "3.16", hostY: "138.41", guestX: "0.48", guestY: "137.37");
        }

        [Test]
        private static void OtherSoundsOfACoilAreTold()
        {
            // Set out within 150 ms of each other they are let off by JudgedWithWhatItBelongsTo already.
            Cut("both flew as long", 1, guestLeft: 1182);
            Cut("the one that flew longer is behind", 1, guestLeft: 1200);
            Cut("further behind than the difference explains", 1, guestX: "5.02", guestY: "139.14");
            Cut("off the line", 1, guestY: "139.20");
            Cut("from another start", 1, guestStartY: "145.90");
            Cut("he left another attack", 1, state: "FinalBossSuperBeam", guestState: "FinalBossSuperBeam");
            Cut("another attack on the guest", 1, guestState: "FinalBossSuperCoil");
            Cut("he went on to something else there", 1, guestNext: "Ready");
            Cut("he had left it a while ago", 1, endsAfter: 120);
            Cut("another enemy", 1, boss: "ChaosBoss");
            Cut("another shot of his", 1, shot: "ChaosOrbProjectile");
            Cut("no coil ended there", 1, ended: false);
        }

        // boss-sync-last3 2027-01-01_14-32-00, second recording: the coil set out at 67242 on the host and at 67370 on the guest, he died at 67674 and 67693.
        private static void Death(string what, int told, long guestFrom = 128, string next = "Dead", string guestNext = "Dead", string boss = "FinalBoss", string shot = "MortalCoilProjectile",
            string guestStartY = "151.33", string guestX = "-8.21", string guestY = "151.38", long endsAfter = 0)
        {
            var s = new Session(0);
            foreach (var (side, from, died) in new[] { (s.Host, 0L, 432L), (s.Guest, guestFrom, 451L) })
            {
                bool host = side == s.Host;
                side.Add(At(-9000, "esp", "16389", boss, "0.00", "147.00"));
                side.Add(At(-9000, "est", "16389", "Ready"));
                side.Add(At(from - 331, "est", "16389", "FinalBossSuperCoil"));
                side.Add(At(from, "prj", "9045", "e16389", shot, "-13.97", host ? "151.34" : guestStartY, "4-4-4-4", "Effect"));
                side.Add(At(died, "est", "16389", host ? next : guestNext));
                side.Add(At(died + endsAfter + (host ? 25 : 30), "went", "p9045", host ? "-4.37" : guestX, host ? "151.41" : guestY));
            }
            Judge(what, told, s, "prj", shot + " of e16389 ended at", "CoilBehindAsTheLastBossDied");
        }

        [Test]
        private static void TheGuestsCoilIsBehindAsHeDies() => Death("as in the run", 0);

        [Test]
        private static void OtherEndsOfACoilAreTold()
        {
            Death("he did not die", 1, next: "Dash", guestNext: "Dash");
            Death("he died on the host only", 1, guestNext: "Dash");
            Death("they ended long after his death", 1, endsAfter: 120);
            Death("off the line", 1, guestY: "152.20");
            Death("further behind than the delay explains", 1, guestX: "-9.40");
            Death("as old as the host's", 1, guestFrom: 19);
            Death("ahead of the host's", 1, guestX: "-0.50");
            Death("from another start", 1, guestStartY: "151.80");
            Death("another enemy", 1, boss: "ChaosBoss");
            Death("another shot of his", 1, shot: "ChaosOrbProjectile");
        }
    }
}
