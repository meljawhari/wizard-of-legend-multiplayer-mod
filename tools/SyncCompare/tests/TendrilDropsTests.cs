using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare.Tests
{
    // The drops of a Creeping Tendril (TendrilDrops.cs), as recorded in spells-water 2026-12-29_02-57-16 at 159.8 s.
    internal static class TendrilDropsTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        // One that catches somebody so many units off; none if null.
        private static IEnumerable<Ev> Cast(double from, double? caught, string wizard = "w0")
        {
            yield return New(from, "atk", "7810", wizard, "UseCreepingTendril", "-5.50", "38.90");
            if (caught is double off)
                yield return New(from + 16, "atk", "7811", wizard, "UseCreepingTendril", (-5.5 + off).ToString("F2", CultureInfo.InvariantCulture), "38.90");
        }

        private static Ev Drops(double at, string x = "-4.52") => New(at, "cos", "7642", "WaterDropTrailEmitter", x, "38.87");

        private static bool IsTold(IEnumerable<Ev> host, IEnumerable<Ev> guest)
        {
            var s = new Session(0);
            s.Host.AddRange(host);
            s.Guest.AddRange(guest);
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                var sorted = screen.OrderBy(e => e.T).ToList();
                screen.Clear();
                screen.AddRange(sorted);
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            return c.Mismatches.Any(m => m.Text.Contains("WaterDropTrailEmitter"));
        }

        [Test]
        private static void NoDropsWhereItWasShorterThanAUnit()
        {
            T.Check(!IsTold(Cast(0, 0.97), Cast(29, 1.08).Append(Drops(293))), "on the guest only");
            T.Check(!IsTold(Cast(0, 1.25).Append(Drops(250)), Cast(29, 0.57)), "on the host only");
        }

        [Test]
        private static void AnyOtherDropsAreTold()
        {
            var shown = Cast(29, 1.08).Append(Drops(293)).ToList();
            T.Check(IsTold(Cast(0, 1.2), shown), "the host's was long enough");
            T.Check(IsTold(Cast(0, null), shown), "the host's caught nobody");
            T.Check(IsTold(Cast(0, 0.97, "w1"), shown), "another wizard's");
            T.Check(IsTold(new Ev[0], shown), "the host had none");
            T.Check(IsTold(Cast(0, 0.97), Cast(29, 0.97).Append(Drops(293))), "the guest's was too short as well");
            T.Check(IsTold(Cast(0, 0.3), Cast(29, 2.5).Append(Drops(293))), "they caught somebody far apart");
            T.Check(IsTold(Cast(0, 0.97), Cast(29, 1.08).Append(Drops(293, "3.00"))), "drops elsewhere");
            T.Check(IsTold(Cast(0, 0.97), Cast(29, 1.08).Append(Drops(900))), "drops long after");
        }
    }
}
