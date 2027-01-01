using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The sound of a cast comes with the press, on the screen of its player and on a friend's that the press was passed on to. The test kept that press back on the host until a blow had come, and the
        // host refused it: a sound that was heard cannot be taken back. Each is excused one by one, and so it is in the count (stun-edge 2027-01-01_09-17-43, five laps: six such presses, FireballCast
        // 5 and 11 times). Only the sound in the frame in which such a cast began, at its wizard, and only if the host's wizard was struck while the press waited and never cast it.
        private bool SoundOfACastThatTheTestHadRefused(Rec sound)
        {
            const double AtTheWizard = 1.5;
            foreach (var wizard in _guest.ByKey("wst"))
            {
                var states = _guest.InOrder("wst", wizard.Key);
                int at = LastAt(states, sound.T);
                if (at < 0 || at + 1 >= states.Count || !IsCast(states[at]) || !_guest.AtMostAFrame(states[at].T, sound.T) || !IsBlow(states[at + 1]) || !HeldByTheTest(states[at])) continue;
                var said = _host.InOrder("apart").FindAll(r => r.Key == "press" && r.Num(0).ToString("0") == wizard.Key);
                int begin = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= states[at].T + _rules["wst"].GlimpseMs);
                long from = said[begin].T, to = said[begin + 1].T + _rules["wst"].GlimpseMs;
                var there = Between(_host.InOrder("wst", wizard.Key), from, to).ToList();
                var bodies = _guest.InOrder("wiz", wizard.Key);
                int body = LastAt(bodies, sound.T);
                if (there.Exists(IsBlow) && !there.Exists(s => s.F[0] == states[at].F[0]) && body >= 0
                    && Math.Abs(bodies[body].Num(0) - sound.Num(1)) <= AtTheWizard && Math.Abs(bodies[body].Num(1) - sound.Num(2)) <= AtTheWizard) return true;
            }
            return false;
        }
    }
}
