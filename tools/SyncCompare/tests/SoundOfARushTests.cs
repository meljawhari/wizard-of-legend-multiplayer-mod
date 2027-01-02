// The sound with which a summoner's rushing familiar ends, in a long frame of one screen (EndOfAChargeInALongFrame in Places.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SoundOfARushTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static string Text(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        // enemies-people-2+fps120 2027-01-02_07-49-49, 80.0 s, the third screen: three rush at once, two of them one behind the other. Times and places as recorded, 30 s earlier; the places with 100 and 400 added.
        [Test]
        private static void ThreeRushesThatEndInALongFrameAreHeardFurtherBack()
        {
            foreach (var (what, prefab, sound, frameMs, astray, told) in new[]
            {
                ("as recorded", "OrbChargeFamiliar", "TornadoEnd", 171.44, 0.0, false), ("no long frame", "OrbChargeFamiliar", "TornadoEnd", 22.0, 0.0, true),
                ("a frame too short for that", "OrbChargeFamiliar", "TornadoEnd", 55.0, 0.0, true), ("beside its way", "OrbChargeFamiliar", "TornadoEnd", 171.44, 2.0, true),
                ("another enemy", "Knight", "TornadoEnd", 171.44, 0.0, true), ("another sound", "OrbChargeFamiliar", "ChaosFormShort", 171.44, 0.0, true),
            })
            {
                var s = new Session(0);
                var rushes = new[] { (Key: "904", X0: 373.96, Y0: 130.00, X1: 362.85, Y1: 130.00, X: 367.28, Y: 130.00), ("905", 371.96, 128.00, 363.25, 133.62, 366.43, 131.74), ("906", 369.96, 130.00, 358.85, 130.00, 363.28, 130.00) };
                foreach (var (key, x0, y0, x1, y1, x, y) in rushes)
                {
                    foreach (var (side, began, ended) in new[] { (s.Host, 49.739, 50.002), (s.Guest, 49.791, 50.140) })
                    {
                        side.Add(New(48, "esp", key, prefab, Text(x0), Text(y0)));
                        side.Add(New(48.99, "est", key, "Attack"));
                        for (double t = 49; t < began; t += 0.1) side.Add(New(t, "ene", key, Text(x0), Text(y0), "25", "Attack", "2", "ChargeWindup"));
                        for (double part = 0; part < 1; part += 0.2) side.Add(New(began + part * 0.263, "ene", key, Text(x0 + part * (x1 - x0)), Text(y0 + part * (y1 - y0)), "25", "Attack", "2", "ChargeWindup"));
                        for (double t = ended; t < 50.5; t += 0.1) side.Add(New(t, "ene", key, Text(x1), Text(y1), "25", "Attack", "2", "ChargeWinddown"));
                        side.Add(New(50.51, "est", key, "Idle"));
                    }
                    s.Host.Add(New(50.002, "snd", "8" + key, sound, Text(x1), Text(y1), "1", "0", "0", "0.15", "1.14"));
                    s.Guest.Add(New(50.122, "snd", "8" + key, sound, Text(x), Text(y + astray), "1", "0", "0", "0.15", "1.13"));
                }
                s.Guest.Add(New(50.140, "feel", "-", "hitchMs", Text(frameMs)));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Kind == "snd").Select(m => m.Text).ToList();
                T.Check(found.Any(f => f.Contains("units apart")) == told, $"{what}: {string.Join(" | ", found)}");
            }
        }
    }
}
