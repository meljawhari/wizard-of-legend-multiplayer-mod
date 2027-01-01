using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // own-kicks lets the copy of an enemy wind up longer on the guest, and says for which one and how long (kind "apart", "windup"). Its attack then goes off that much later there, while its
    // body goes with the host's. Two things follow, and only they are left out, for that enemy and that attack:
    //   - what it leaves on its way it leaves further on: a trail of fire, its smoke and the sound of it;
    //   - what comes at the very end of the attack does not come, for the host's next state is there before.
    internal sealed partial class Comparer
    {
        private const int LateFrameMs = 40; // two frames: the recorder writes a state and what it made at either end of one

        private readonly struct LateWindUp
        {
            public readonly string Enemy;
            public readonly long From, To, Late; // of the host's attack
            public LateWindUp(string enemy, long from, long to, long late) { Enemy = enemy; From = from; To = to; Late = late; }
        }

        private List<LateWindUp>? _lateWindUps;

        private List<LateWindUp> LateWindUps()
        {
            if (_lateWindUps != null) return _lateWindUps;
            const int ToldMs = 250; // so long after the host's a state can begin on the guest
            _lateWindUps = new List<LateWindUp>();
            foreach (var said in _guest.InOrder("apart").Where(r => r.Key == "windup" && r.F.Length > 1))
            {
                string enemy = said.Num(0).ToString("0");
                List<Rec> there = _host.InOrder("est", enemy), here = _guest.InOrder("est", enemy);
                int g = here.FindLastIndex(s => s.T <= said.T + LateFrameMs);
                int h = g < 0 ? -1 : there.FindLastIndex(s => s.F[0] == here[g].F[0] && s.T <= here[g].T + LateFrameMs && here[g].T - s.T <= ToldMs);
                if (h >= 0 && h + 1 < there.Count) _lateWindUps.Add(new LateWindUp(enemy, there[h].T, there[h + 1].T, (long)said.Num(1)));
            }
            return _lateWindUps;
        }

        // The flame rogue's rush burns a trail whose marks smoke as they go out: 6.0 units further on, for its copy had stood 0.18 s longer (2026-12-29_17-11-39, 30.3 s); the sound of
        // the fire boss's wall of fire, 3.8 units (55.3 s). Both on the way of the body in that attack, the guest's later and further on, and no further than the body goes in that time.
        private bool FurtherOnItsWayAsItWoundUpLonger(Rec h, Rec g, int place, double distance)
        {
            const int LastsMs = 1000; // marks and flames go out after it
            const double Beside = 1;
            return LateWindUps().Any(late =>
            {
                if (h.T < late.From || h.T > late.To + LastsMs || g.T < h.T - LateFrameMs || g.T > late.To + LastsMs + late.Late) return false;
                var way = Between(_host.InOrder("ene", late.Enemy), late.From, late.To).ToList();
                if (!(AlongThe(way, h.Num(place), h.Num(place + 1), Beside) is double first && AlongThe(way, g.Num(place), g.Num(place + 1), Beside) is double second)) return false;
                return second >= first && second - first <= LongestWayIn(way, late.Late) + distance;
            });
        }

        // The flame rogue's rush ends in an explosion with a burn and a sound, 17 ms before its next state (30.8 s). Only what stands at the body, in the last moment of the attack that the
        // copy had no time for any more, and only if the guest has none of it.
        private bool AtTheEndOfAnAttackThatWoundUpLonger(Rec h, int place) => LateWindUps().Any(late =>
        {
            const double Beside = 1.5;
            return h.T >= Math.Max(late.From, late.To - late.Late - LateFrameMs) && h.T <= late.To + LateFrameMs
                && Between(_host.InOrder("ene", late.Enemy), late.To - late.Late - 2 * SampleMs, late.To + LateFrameMs).LastOrDefault() is { } body
                && Stretch(body.Num(0) - h.Num(place), body.Num(1) - h.Num(place + 1)) <= Beside;
        });

        private static double Stretch(double x, double y) => Math.Sqrt(x * x + y * y);

        // wind-shield holds back the copy's air shield, which has no wind-up in the game: the state puts its picture to the start and in its first Update, as the shield goes up, to the half.
        // So the host's is never seen from its start, and the held copy's is (2026-12-30_20-34-55, 22.2 s). Only the step does that: a copy that is late in a game
        // begins the whole state later, and its shield is up a frame after that too. So only this picture in this state, of the enemy and at the moment that the step has named.
        private bool SeenFromItsStartInALongerWindUp(string key, Shown host, Shown guest)
        {
            const double AtItsStart = 0.02;
            return key[0] == 'e' && guest.Clip == "ChargeAlt" && guest.State == "WindKnightAirShield" && guest.From <= AtItsStart && host.From > guest.From && host.State == guest.State
                && host.AfterState >= 0 && host.AfterState <= LateFrameMs && guest.AfterState >= 0 && guest.AfterState <= LateFrameMs
                && _guest.InOrder("apart").Exists(r => r.Key == "windup" && "e" + r.Num(0).ToString("0") == key && Math.Abs(guest.Began - r.T) <= LateFrameMs);
        }

        // How far along the way that point is, null if it is not beside it.
        private static double? AlongThe(List<Rec> way, double x, double y, double beside)
        {
            double gone = 0, nearest = beside;
            double? found = null;
            for (int i = 1; i < way.Count; i++)
            {
                double ax = way[i - 1].Num(0), ay = way[i - 1].Num(1), dx = way[i].Num(0) - ax, dy = way[i].Num(1) - ay, length = Stretch(dx, dy);
                double part = length < 0.001 ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / (length * length), 0, 1);
                double off = Stretch(x - ax - part * dx, y - ay - part * dy);
                if (off < nearest || found == null && off <= nearest) (nearest, found) = (off, gone + part * length);
                gone += length;
            }
            return found;
        }

        // The body is written down ten times a second, so one more such step counts.
        private static double LongestWayIn(List<Rec> way, long ms)
        {
            double longest = 0;
            for (int i = 0; i < way.Count; i++)
            {
                double gone = 0;
                for (int j = i + 1; j < way.Count && way[j - 1].T - way[i].T < ms; j++)
                {
                    gone += Stretch(way[j].Num(0) - way[j - 1].Num(0), way[j].Num(1) - way[j - 1].Num(1));
                    longest = Math.Max(longest, gone);
                }
            }
            return longest;
        }
    }
}
