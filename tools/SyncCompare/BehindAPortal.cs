using System;
using System.Linq;

namespace SyncCompare
{
    // A portal inside a floor brings up the loading screen on every screen for some 0.4 s, and the host sends nothing of its enemies behind it (EnemyStateSync.HostTick, on purpose).
    // An enemy that leaves its attack as the wizards go does so unheard: its copy goes on until the host's screen has lifted. A frost archer whose target had left through the portal made
    // three arrows on the host and five on the guest, the last two behind the guest's loading screen, and let four of them go there (by-hand at 120 pictures a second 2027-01-02_12-30-13, 243.8 s).
    internal sealed partial class Comparer
    {
        // 20 messages a second (EnemyTrack.SendInterval): what the host's did in the last 50 ms before its screen may have gone out in none.
        private const int EnemyNewsMs = 50;

        // Only behind the guest's own screen, in an attack that both had begun before it; the host's was over by then, and the copy heard of no end before the host's screen lifted. Beside a level load nothing is judged anyway (Timeline.Steady).
        private bool WentOnBehindTheLoadingScreen(string enemy, long t)
        {
            foreach (var g in _coveredGuest.Value.Where(c => _guest.NotBefore(t, c.From) && t <= c.From + c.Ms))
                foreach (var h in _coveredHost.Value.Where(c => c.From <= g.From + g.Ms && c.From + c.Ms >= g.From))
                {
                    long lifted = h.From + h.Ms;
                    var mine = _guest.InOrder("est", enemy);
                    var its = _host.InOrder("est", enemy);
                    int here = mine.FindLastIndex(s => s.T <= t);
                    if (here < 0 || mine[here].T > g.From || here + 1 < mine.Count && mine[here + 1].T < lifted) continue;
                    int there = its.FindIndex(s => s.F[0] == mine[here].F[0] && Math.Abs(s.T - mine[here].T) <= SameStepMs);
                    if (there >= 0 && there + 1 < its.Count && its[there + 1].T >= h.From - EnemyNewsMs && its[there + 1].T <= t) return true;
                }
            return false;
        }

        private bool ShotBehindTheLoadingScreen(Rec shot) => shot.F[0].StartsWith('e') && WentOnBehindTheLoadingScreen(shot.F[0][1..], shot.T);

        // The sound has no owner: it is that of a shot of such an enemy, which ended where it sounded.
        private bool SoundedBehindTheLoadingScreen(Rec sound)
        {
            const int FliesMs = 2000;
            const double AtTheShot = 0.5;
            return _coveredGuest.Value.Any(c => _guest.NotBefore(sound.T, c.From) && sound.T <= c.From + c.Ms)
                && Between(_guest.InOrder("prj"), sound.T - FliesMs, sound.T).Any(p => p.F[0].StartsWith('e')
                    && _guest.InOrder("went", "p" + p.Key).Find(w => w.T >= p.T) is { } went && went.T >= sound.T && Off(sound, 1, went, 0) <= AtTheShot
                    && WentOnBehindTheLoadingScreen(p.F[0][1..], sound.T));
        }
    }
}
