using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class RanWhileItsPlayerStoodTests
    {
        private sealed class Moment
        {
            internal (int At, string State)[] Host = Array.Empty<(int, string)>(), Guest = Array.Empty<(int, string)>();
            internal (int At, string X, string Seq)[] HostStick = Array.Empty<(int, string, string)>(), GuestStick = Array.Empty<(int, string, string)>();
            internal (int At, double Ms)[] Long = Array.Empty<(int, double)>(); // the guest's long pictures, by their ends
            internal string Slot = "1";

            internal Moment With(Action<Moment> change)
            {
                var m = (Moment)MemberwiseClone();
                change(m);
                return m;
            }
        }

        // versus-match-chaos 2027-01-01_22-02-21, client3, as recorded. 0 = the end of the stun on the host, 56.437 s.
        private static readonly Moment ACast = new Moment
        {
            Host = new[] { (-221, "Hurt"), (0, "Idle"), (19, "Run"), (124, "ShockTouchBasic"), (420, "Idle") },
            Guest = new[] { (-207, "Hurt"), (69, "Idle"), (88, "ShockTouchBasic"), (400, "Idle") },
            HostStick = new[] { (-58, "0.46", "2622"), (73, "0.45", "2623"), (108, "0.00", "2624") },
            GuestStick = new[] { (-71, "0.46", "2622"), (70, "0.45", "2623"), (92, "0.00", "2624") },
            Long = new[] { (68, 127.08) },
        };

        // spells-versus-water-host 2027-01-01_21-29-39, 29.631 s: the picture begins as the ice breaks, the release comes with the next one.
        private static readonly Moment ARelease = new Moment
        {
            Host = new[] { (-889, "Frozen"), (0, "Idle"), (8, "Run"), (198, "Idle") },
            Guest = new[] { (-879, "Frozen"), (9, "Idle") },
            HostStick = new[] { (-74, "-1.00", "1043"), (198, "0.00", "1049") },
            GuestStick = new[] { (-81, "-1.00", "1043"), (193, "0.00", "1049") },
            Long = new[] { (192, 183.0) },
        };

        private static Comparer Judge(Moment m)
        {
            var s = new Session { TripMs = 7 };
            long t = Session.T0 + 50000;
            foreach (var (side, all, sticks) in new[] { (s.Host, m.Host, m.HostStick), (s.Guest, m.Guest, m.GuestStick) })
            {
                side.RemoveAll(e => (e.Kind is "wst" or "stick" && e.Key == m.Slot || e.Kind == "pic" && e.Key == "w" + m.Slot) && e.T >= t - 1500 && e.T < t + 2500);
                side.AddRange(all.Select(x => new Ev { T = t + x.At, Kind = "wst", Key = m.Slot, F = new[] { x.State, x.State.EndsWith("Basic") ? x.State : "-" } }));
                side.AddRange(sticks.Select(x => new Ev { T = t + x.At, Kind = "stick", Key = m.Slot, F = new[] { x.X, "0.00", x.Seq } }));
            }
            s.Guest.AddRange(m.Long.Select(l => new Ev { T = t + l.At, Kind = "feel", Key = "-", F = new[] { "hitchMs", Session.N(l.Ms) } }));
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
        }

        private static bool Ruled(Comparer c) => c.Excused.Any(e => e.Rule == "RanWhileItsPlayerStood");
        private static List<string> Found(Comparer c) => c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();

        [Test]
        private static void ARunWhileItsPlayersGameStoodOverTheEndOfTheStunIsNoFault()
        {
            foreach (var (what, m) in new[]
            {
                ("ended by a cast", ACast),
                ("ended by the release", ARelease),
                ("two long pictures on end", ARelease.With(x => x.Long = new[] { (100, 91.0), (192, 92.0) })),
                ("a cast out of the ice", ACast.With(x => (x.Host, x.Guest) = (Frozen(x.Host), Frozen(x.Guest)))),
            })
            {
                var c = Judge(m);
                T.Check(Found(c).Count == 0, $"{what}: {string.Join(" | ", Found(c))}");
                T.Check(Ruled(c), $"{what}: clean without the rule");
            }

            static (int, string)[] Frozen((int At, string State)[] all) => all.Select(x => x.State == "Hurt" ? (x.At, "Frozen") : x).ToArray();
        }

        [Test]
        private static void EveryOtherRunThatOnlyTheHostHasIsTold()
        {
            static (int, string)[] Put((int At, string State)[] all, int at, int to, string? state = null) => all.Select(x => x.At == at ? (to, state ?? x.State) : x).ToArray();
            foreach (var (what, m) in new[]
            {
                ("a cast, no long picture", ACast.With(x => x.Long = new (int, double)[0])),
                ("a release, no long picture", ARelease.With(x => x.Long = new (int, double)[0])),
                ("the long picture was over well before the stun", ACast.With(x => x.Long = new[] { (-60, 127.08) })),
                ("the long picture came after the cast", ACast.With(x => x.Long = new[] { (300, 127.08) })),
                ("the run went on long after the cast", ACast.With(x => x.Host = Put(x.Host, 124, 290))),
                ("the run went on long after the release", ARelease.With(x => x.Host = Put(x.Host, 198, 330))),
                ("the release came long after the picture", ARelease.With(x => { x.Long = new[] { (100, 91.0) }; })),
                ("no stun on the host", ACast.With(x => x.Host = Put(x.Host, -221, -221, "Dash"))),
                ("no stun on the guest", ACast.With(x => x.Guest = Put(x.Guest, -207, -207, "Dash"))),
                ("the host lost the cast", ACast.With(x => x.Host = Put(x.Host, 124, 124, "Idle").Take(4).ToArray())),
                ("the guest never cast", ACast.With(x => { x.Guest = x.Guest.Take(2).ToArray(); x.GuestStick = x.GuestStick.Take(2).ToArray(); })),
                ("another cast", ACast.With(x => x.Host = Put(x.Host, 124, 124, "WindSlashBasic"))),
                ("a blow ended it", ACast.With(x => x.Host = Put(x.Host, 124, 124, "Hurt"))),
                ("it stopped at another input", ARelease.With(x => x.HostStick = new[] { (-74, "-1.00", "1043"), (198, "0.00", "1046") })),
                ("no release", ARelease.With(x => { x.HostStick = x.HostStick.Take(1).ToArray(); x.GuestStick = x.GuestStick.Take(1).ToArray(); })),
                ("another player's wizard", ACast.With(x => x.Slot = "0")),
            })
            {
                var c = Judge(m);
                T.Check(!Ruled(c), $"{what}: the rule let it pass");
                T.Check(Found(c).Count > 0, $"{what}: not told");
            }
        }
    }
}
