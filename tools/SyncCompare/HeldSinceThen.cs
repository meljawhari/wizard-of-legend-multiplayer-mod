// What is late because of something before it: a state that follows one whose news a test held back, and a picture that the one before it flows into.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A test held the news of a state back (kinds "news" and "held"), and what the enemy did after it comes as much later on the guest, each state by itself: the last boss was hit out
        // of his grab 366 ms later than on the host, and the grab itself had begun 366 ms late (attack-meets-4 2026-12-30_11-24-05, 363.9 s). Back from this state, the same states on both
        // screens and each as late as this one, to one that was held; one that is late by itself ends it.
        private bool LateSinceAHeldState(string id, Rec host, Rec guest, int framesMs)
        {
            const int StatesBack = 3;
            var (hosts, guests) = (_host.InOrder("est", id), _guest.InOrder("est", id));
            int h = hosts.IndexOf(host), g = guests.IndexOf(guest);
            long late = guest.T - host.T;
            for (int back = 0; back <= StatesBack && h >= back && g >= back; back++)
            {
                var (there, here) = (hosts[h - back], guests[g - back]);
                if (there.F[0] != here.F[0] || Math.Abs(here.T - there.T - late) > framesMs) return false;
                if (WhileNewsIsHeld(here.T) && _guest.InOrder("held", id).Exists(r => r.F[0] == here.F[0] && r.T <= here.T && WhileNewsIsHeld(r.T))) return true;
            }
            return false;
        }

        // last-shots holds a lancer's leap back on the guest, and its host strikes and is stunned right after the throw. In a frame of 93 ms that strike came to its blow. The copy was
        // stunned as soon as it had thrown, 0.32 s after the host's: the strike would have been next, and the blow was there first (last-shots-2 2026-12-31_20-20-45, 324.6 s). Only if the
        // test named the state before the strike as held, the copy began that late and was hit out of it by the time the host's went on to strike, and the strike was over at once.
        private bool StrikeBehindAHeldState(Rec attack)
        {
            const int StruckMs = 120, LongestHoldMs = 500, LateMs = 1000;
            if (!attack.F[0].StartsWith('e')) return false;
            string id = attack.F[0][1..];
            var (hosts, guests) = (_host.InOrder("est", id), _guest.InOrder("est", id));
            int h = hosts.FindLastIndex(s => s.T < attack.T);
            if (h < 1 || h + 1 >= hosts.Count || hosts[h].F[0] != "Attack" || hosts[h + 1].T - hosts[h].T > StruckMs) return false;
            var (before, strike, after) = (hosts[h - 1], hosts[h], hosts[h + 1]);
            if (!_guest.InOrder("held", id).Exists(r => r.F[0] == before.F[0] && r.T >= before.T - SameStepMs && r.T <= before.T + LongestHoldMs)) return false;
            int g = guests.FindIndex(s => s.F[0] == before.F[0] && s.T > before.T && s.T <= before.T + LateMs);
            if (g < 0 || g + 1 >= guests.Count || guests[g + 1].F[0] != after.F[0] || guests[g + 1].T < after.T) return false;
            long due = guests[g].T + strike.T - before.T; // when the copy would have gone on to strike
            return guests[g + 1].T <= due || _guest.AtMostAFrame(due, guests[g + 1].T);
        }

        // The game's animator goes from the end of one picture into the next by itself, and in a long frame that far into it: the lightning boss's bats had come after 350 ms, and a frame of
        // 87 ms of the host went on into BatIdle, first seen at 0.24 (attack-meets-4 2026-12-30_11-24-05, 233.5 s). Only after the same picture on both screens, played to its end on
        // both, and no further than that frame was long.
        private bool FlowedOnInALongFrame(string key, Shown h, Shown g, double length)
        {
            const double ToItsEnd = 0.9;
            var (on, game) = h.From > g.From ? (h, _host) : (g, _guest);
            Rec? Before(Shown one, Recording its) => its.InOrder("pic", one.R.Key).FindLast(r => r != one.R && r.T <= one.Began + ClipJoinMs);
            if (key[0] != 'e' || !h.Follows || !g.Follows || Before(h, _host) is not { } there || Before(g, _guest) is not { } here) return false;
            return there.F[0] == here.F[0] && WithoutSide(there.F[0]) != on.Clip && there.Num(2) is >= ToItsEnd and <= 1 && here.Num(2) is >= ToItsEnd and <= 1
                && game.Hitches(on.Began - StillMs, on.Began + StillMs).Any(r => Math.Abs(r.T - on.Began) <= StillMs && on.From * length <= r.Num(1));
        }

        // The last boss takes his armour off as his row of attacks is over, and with nobody to aim at he gets ready again in that same frame, armoured. The host shows the burst of it; the
        // guest hears of what he is after that frame (attack-meets-4 2026-12-30_11-24-05, 372.6 s). In a game he aims at somebody and dashes on, and that is judged as ever.
        private bool ArmourOffAndOnAtOnce(Rec effect)
        {
            const double OnTheBody = 2;
            const int HeardMs = 500;
            return effect.F[0] == "ArmorDissipateEffect" && _hostSpawns.Any(boss =>
            {
                var states = _host.InOrder("est", boss.Key);
                int idle = states.FindIndex(s => s.F[0] == "Idle" && _host.SameFrame(s.T, effect.T));
                return idle > 0 && states[idle - 1].F[0] == "Dash" && idle + 1 < states.Count && states[idle + 1].F[0] == "Ready" && _host.SameFrame(states[idle + 1].T, effect.T)
                    && _host.InOrder("ene", boss.Key).FindLast(e => e.T <= effect.T) is { } body && Math.Abs(body.Num(0) - effect.Num(1)) + Math.Abs(body.Num(1) - effect.Num(2)) <= OnTheBody * 2
                    && Between(_guest.InOrder("est", boss.Key), effect.T, effect.T + HeardMs) is var heard && heard.Any(s => s.F[0] == "Ready") && !heard.Any(s => s.F[0] == "Idle");
            });
        }
    }
}
