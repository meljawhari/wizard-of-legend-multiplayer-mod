// Which part of the room sweep visits which room, and when two floors count as the same.
using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class RoomSweepTests
    {
        [Test]
        private static void EveryRoomInOnePartWhoseFloorCanHaveIt()
        {
            var all = Enumerable.Range(0, 162).Select(i => "st_ge_ew_r" + i).Concat(new[] { "StartRoom", "ge_NS_hall" }).ToList();
            foreach (var area in RoomSweepPlan.Areas) all.AddRange(Enumerable.Range(0, 47).Select(i => "sv" + area[1] + "ew_r" + i));
            var parts = Enumerable.Range(0, RoomSweepPlan.Parts).Select(p => RoomSweepPlan.Part(all, p)).ToList();
            T.Equal(string.Join(" ", all.OrderBy(n => n, StringComparer.Ordinal)),
                string.Join(" ", parts.SelectMany(p => p).OrderBy(n => n, StringComparer.Ordinal)), "all parts together, each room once");
            for (int part = 0; part < parts.Count; part++)
            {
                var area = RoomSweepPlan.Areas.First(a => a[0] == RoomSweepPlan.FloorOf(part));
                T.Check(!parts[part].Any(n => RoomSweepPlan.Areas.Any(a => a != area && n.Contains(a[1]))), "no room of another area");
            }
            T.Check(parts.Max(p => p.Count) - parts.Min(p => p.Count) <= 2, "parts of the same size");
        }

        // rooms-ice-1 15-32-06: the generator got the same twelve rooms at every attempt and never finished.
        [Test]
        private static void AnImpossibleFloorGetsTheGamesOwnRooms()
        {
            var left = new[] { "c", "a", "b", "e", "d" };
            T.Equal("a b c d e", string.Join(" ", RoomSweepPlan.Offer(left, 1)), "first all of them");
            T.Equal("a c e", string.Join(" ", RoomSweepPlan.Offer(left, 2)), "then half");
            T.Equal(0, RoomSweepPlan.Offer(left, 3).Count + RoomSweepPlan.Offer(left, 4).Count, "then none");
        }

        // rooms-lightning-2 2026-12-27_22-53-27: three orbs whose summoner died before their card had opened. On the host they were up for 8 ms.
        [Test]
        private static void AnEnemyThatFallsAsItsCardOpensCountsOnBothScreens()
        {
            RoomSweepPlan.Seen Screen(float opens, float falls)
            {
                var seen = new RoomSweepPlan.Seen();
                for (float now = 0f; now < 2f; now += 0.004f) seen.Look(7, "OrbChargeFamiliar", now >= falls, now >= opens && now < falls, now);
                return seen;
            }
            RoomSweepPlan.Seen host = Screen(0.994f, 1.002f), guest = Screen(1.018f, 1.018f);
            T.Equal("OrbChargeFamiliar", string.Join(" ", host.Kinds.Values), "the host");
            T.Equal("OrbChargeFamiliar", string.Join(" ", guest.Kinds.Values), "the guest");
            T.Check(host.AnyLived && !guest.AnyLived, "up only on the host");
            T.Equal(0, Screen(0f, 0.3f).Kinds.Count, "one that fell too soon for the other screen");
            T.Check(!Screen(9f, 9f).AnyLived, "one that never gets up is no fight");
        }

        private static List<string> Compare(string[] host, string[] guest) => RoomSweepPlan.Differences(host, guest, 0.3f);

        [Test]
        private static void FloorsAreComparedThingByThing()
        {
            string crate = RoomSweepPlan.Line("0 crate", 1f, 2f), near = RoomSweepPlan.Line("0 crate", 1.2f, 1.9f), far = RoomSweepPlan.Line("0 crate", 1.5f, 2f);
            T.Equal(0, Compare(new[] { crate }, new[] { near }).Count, "a rounding apart");
            T.Equal("only host: 0 crate at 1.0,2.0; only guest: 0 crate at 1.5,2.0",
                string.Join("; ", Compare(new[] { crate }, new[] { far })), "somewhere else");
            T.Equal(1, Compare(new[] { crate, crate }, new[] { near }).Count, "two are not one");
            T.Equal(2, Compare(new[] { crate }, new[] { RoomSweepPlan.Line("0 pot", 1f, 2f) }).Count, "another thing");
            T.Equal(0, Compare(new[] { far, crate }, new[] { crate, far }).Count, "in any order");
        }
    }
}
