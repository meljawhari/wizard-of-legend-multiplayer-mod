using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // An open pause menu stops the wizard of its player, and only on that player's screen: it stays in its cast until the menu closes, and the copies of it
        // are free when the cast is over (moments-3 2026-12-28_13-36-38, 275.1 s). Only a wizard that is free as the menu closes, and was on the
        // other screen while it was open.
        private void LeaveOutHeldByTheMenu(List<Rec> host, List<Rec> guest)
        {
            const int ClosesMs = 100;
            void Look(List<Rec> own, List<Rec> other, Recording screen)
            {
                foreach (var free in own.FindAll(r => r.Key == screen.Slot && r.F[0] == "Idle"))
                {
                    var menu = screen.InOrder("apart", "menu").Where(m => m.F[0] == free.Key).ToList();
                    int closed = menu.FindLastIndex(m => m.F[1] == "0" && Math.Abs(m.T - free.T) <= ClosesMs);
                    if (closed < 1 || menu[closed - 1].F[1] != "1") continue;
                    var there = other.Find(r => r.Key == free.Key && r.F[0] == "Idle" && r.T >= menu[closed - 1].T - ClosesMs && r.T <= free.T);
                    if (there == null || !By(free, true, "HeldByTheMenu")) continue;
                    own.Remove(free);
                    other.Remove(there);
                }
            }
            Look(host, guest, _host);
            Look(guest, host, _guest);
        }

        // A beaten boss goes once the player has read its farewell, each player on the own screen, and under the own pause menu nobody reads: on one screen it went with its dust and its
        // sound at 261.3 s, on the other, where the menu was open from 259.1 to 265.9 s, at 265.9 s (moments-random-menus 2026-12-31_21-12-43). Only after the title of a victory on both
        // screens, only the same thing at the same place, and only if the later one came as the menu of its screen closed.
        private HashSet<Rec> HeldFarewells(string kind)
        {
            const int ReadMs = 2000;
            const double SamePlace = 0.1;
            var held = new HashSet<Rec>();
            foreach (var (late, early) in new[] { (_guest, _host), (_host, _guest) })
            {
                var menu = late.InOrder("apart", "menu").Where(m => m.F[0] == late.Slot).ToList();
                for (int i = 1; i < menu.Count; i++)
                {
                    if (menu[i].F[1] != "0" || menu[i - 1].F[1] != "1") continue;
                    long opened = menu[i - 1].T, closed = menu[i].T;
                    if (WonAt(late, closed) is not { } here || WonAt(early, closed) is not { } there) continue;
                    foreach (var one in Between(late.InOrder(kind), closed, closed + ReadMs))
                    {
                        if (one.F.Length < 3 || held.Contains(one)) continue;
                        bool Same(Rec o) => o.F[0] == one.F[0] && Math.Abs(o.Num(1) - one.Num(1)) <= SamePlace && Math.Abs(o.Num(2) - one.Num(2)) <= SamePlace;
                        // Not if this screen showed it in time as well: then the later one is one too many.
                        var twin = Between(early.InOrder(kind), Math.Max(there, opened - ReadMs), closed).FirstOrDefault(o => Same(o) && !held.Contains(o));
                        if (twin == null || Between(early.InOrder(kind), closed, closed + 2 * ReadMs).Any(Same) || Between(late.InOrder(kind), Math.Max(here, twin.T - ReadMs), closed).Any(Same)) continue;
                        if (!By(one, true, "FarewellUnderTheMenu")) continue;
                        held.Add(one);
                        held.Add(twin);
                    }
                }
            }
            return held;

            // When the title of the last victory was shown, if it was on this floor.
            static long? WonAt(Recording screen, long t)
            {
                long floor = screen.Of("scene").Where(s => s.T <= t).Select(s => s.T).DefaultIfEmpty(long.MinValue).Max();
                return Between(screen.InOrder("cos"), Math.Max(floor, t - 120000), t).LastOrDefault(c => c.F[0] == "VictoryTitle")?.T;
            }
        }
    }
}
