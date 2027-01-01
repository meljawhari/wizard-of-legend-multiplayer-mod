using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // last-shots holds back the shot of the guest's copy by 0.2 s and says so as it orders it (kind "apart", "step": "late" or "late-still"). A copy finishes the shot of the host's enemy before it
    // goes on, so what the host's did after its own shot can be over by then: the copy comes through those states in a frame or two. Three runs at 120 pictures had one row each for that, always for
    // what a wind spirit did between its shot and its next attack: a walk of 42 ms for one of 155 (last-shots-2 2027-01-01_00-45-14, 26.9 s), and the sound of a walk of 72 ms, which comes in its second
    // frame and was never reached (2027-01-01_01-57-58, 24.3 s).
    // So that moment is let off as a whole, for that one enemy: its states, pictures, sounds and effects. It lasts from the end of its attack until its copy is in the state that the host's is in. From then
    // on everything is judged again. That is what the step is there for: a copy that walks while the host's does, and is silent, is told (EnemyStateSync.EndState). Its shots are never let off.
    internal sealed partial class Comparer
    {
        private sealed class LateShot
        {
            internal string Enemy = "";
            internal long HostFrom, HostTo, GuestFrom, GuestTo; // without the ends
        }

        private List<LateShot>? _lateShots;

        private List<LateShot> LateShots => _lateShots ??= _guest.InOrder("apart").Where(r => r.Key == "step" && r.F.Length > 2 && r.F[0] == _guest.Slot && r.F[1] == "1" && r.F[2] is "late" or "late-still")
            .SelectMany(said => _hostSpawns.Select(e => AfterTheLateShot(e.Key, said.T))).OfType<LateShot>().ToList();

        private LateShot? AfterTheLateShot(string enemy, long said)
        {
            const int OrderMs = 500, MostLateMs = 700, FrameMs = 25; // from the order to the attack; 0.2 s and, once more, a standstill or a wait for the shot
            List<Rec> there = _host.InOrder("est", enemy), here = _guest.InOrder("est", enemy);
            int g = here.FindIndex(s => s.T >= said);
            if (g < 0 || here[g].T - said > OrderMs || g + 1 >= here.Count) return null;
            int h = there.FindLastIndex(s => s.F[0] == here[g].F[0] && Math.Abs(s.T - here[g].T) <= SameStepMs && s.T <= here[g].T);
            if (h < 0 || h + 1 >= there.Count || !Shot(_host, there, h) || !Shot(_guest, here, g)) return null;
            long late = here[g + 1].T - there[h + 1].T;
            if (late <= 0 || late > MostLateMs) return null;
            // The same states in the same order, but for those that it never came to.
            int next = h + 1;
            for (int i = g + 1; i < here.Count; i++)
            {
                int now = there.FindLastIndex(s => s.T <= here[i].T);
                if (now > h && there[now].F[0] == here[i].F[0])
                    return now > h + 1 ? new LateShot { Enemy = enemy, HostFrom = there[h + 1].T, HostTo = there[now].T, GuestFrom = here[g + 1].T, GuestTo = here[i].T } : null;
                next = there.FindIndex(next, s => s.F[0] == here[i].F[0]) + 1;
                if (next <= 0 || next > now) return null;
            }
            return null;

            bool Shot(Recording game, List<Rec> states, int at) => Between(game.InOrder("prj"), states[at].T, states[at + 1].T + FrameMs).Any(p => p.F[0] == "e" + enemy);
        }

        // A row about the states or pictures of that enemy, by the time of either screen.
        private bool WhileTheShotWasLate(long t, string about) => LateShots.Exists(l => about.StartsWith("enemy " + l.Enemy + " ", StringComparison.Ordinal) && (t >= l.HostFrom && t < l.HostTo || t >= l.GuestFrom && t < l.GuestTo));

        // A sound or an effect at the body of that enemy, on one screen only.
        private bool WhileTheShotWasLate(Rec r, bool onHost)
        {
            const double AtItsBody = 1;
            return r.F.Length > 2 && LateShots.Exists(l => (onHost ? r.T >= l.HostFrom && r.T < l.HostTo : r.T >= l.GuestFrom && r.T < l.GuestTo)
                && (onHost ? _host : _guest).InOrder("ene", l.Enemy).LastOrDefault(p => p.T <= r.T) is { } at && Off(at, 0, r, 1) <= AtItsBody);
        }
    }
}
