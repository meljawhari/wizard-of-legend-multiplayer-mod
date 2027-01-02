using System;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        private const double LooksEveryMs = 250; // the game's: Player.RunState.animStopwatch
        private const double OneHundredth = 0.01;    // how far a picture is through is written in hundredths of a round
        private const long NumbersEveryMs = 290; // the recorder looks at the numbers of a wizard every 265 ms, and a frame

        // How fast the legs of a running wizard go follows its speed, but the game looks at that only every 0.25 s (Player.RunState.HandleAnimSpeed). A slow ended on every screen after the
        // same 1.75 s; the host looked just after it and the guests just before, so there the legs went at the slow pace until the next look, or until it ran no more (versus-match-air
        // 2027-01-01_05-02-59, 83.2 s: 1.12 and 1.67 times through in a second, for 0.22 s). Only if the same slow came or went on both screens then, and only for what one look can make up:
        // the part by which it slows, for 0.25 s at most. In clear-view-versus-4p 2027-01-02_02-15-08, 63.6 s, both pictures had a part of each pace, so the quicker of the two is not yet the
        // full pace: that is the one at which the picture goes through in the time that the recorder wrote down with it. And neither may have gone slower than the slow makes it.
        private bool LookedAtItsSpeedApart(string key, Shown h, Shown g)
        {
            if (key[0] != 'w' || g.Clip != "Run" || h.From != g.From) return false;
            if (SlowThen(_host, key, h) is not { } there || SlowThen(_guest, key, g) is not { } here || !IsTheSameSlow(there, here)) return false;
            double slower = 1 - Math.Min(here.Before, here.After) / Math.Max(here.Before, here.After), ms = Math.Min(h.GameMs, g.GameMs), full = Math.Max(h.PerSec, g.PerSec);
            if (h.WholeMs > 0 && g.WholeMs > 0) full = Math.Max(full, 1000 / Math.Min(h.WholeMs, g.WholeMs));
            return Math.Min(h.PerSec, g.PerSec) * ms >= full * (1 - slower) * ms - OneHundredth * 1000 && Math.Abs(h.PerSec - g.PerSec) * ms <= full * slower * Math.Min(ms, LooksEveryMs);
        }

        // The speed before and after a slow that came or went so short a time before this picture, or during it, that the legs may not go by it yet. A swing makes a wizard slower too, and the
        // recorder may not have looked between its end and the end of the slow: 2.00 on the host and 2.25 on the guest for the same slow. The speed of a dash changes by the slow and not by a
        // swing, so how much the slow takes off is read there, if it was written down with it.
        // In fault-wan-200 at 120 frames 2027-01-02_08-28-29, 97.1 s, it was the other way about: the guest's own wizard, ahead by the way of the line, was in its next swing at the first look after the
        // slow, which said 4.00 and not 9.00. By how much the slow takes off is the same then, and the speed of walking is the run's only on the other screen.
        private static bool IsTheSameSlow((double Before, double After, bool InASwing) there, (double Before, double After, bool InASwing) here)
        {
            if (!there.InASwing && !here.InASwing) return there == here;
            return Math.Abs(there.Before / there.After - here.Before / here.After) < OneHundredth;
        }

        // InASwing: the speed after it is that of a swing, and the speed of a dash says what the slow took off.
        private static (double Before, double After, bool InASwing)? SlowThen(Recording game, string key, Shown one)
        {
            var numbers = game.InOrder("num", key);
            var turn = numbers.FindLast(n => n.F[0] == "sts.SlowDotEffect.SlowStatus" && n.T >= one.Began - LooksEveryMs - 20 && n.T <= one.R.T + NumbersEveryMs);
            if (turn == null) return null;
            return Turned("Movement.moveSpeedStat") is not { } walk ? null : Turned("Movement.dashSpeedStat") is { } dash
                ? (walk.After * dash.Before / dash.After, walk.After, game.InOrder("wst", key[1..]).FindLast(s => s.T <= turn.T)?.F[0].EndsWith("Basic", StringComparison.Ordinal) == true)
                : (walk.Before, walk.After, false);

            (double Before, double After)? Turned(string stat)
            {
                var speeds = numbers.FindAll(n => n.F[0] == stat);
                int after = speeds.FindLastIndex(n => game.SameFrame(n.T, turn.T));
                return after > 0 && speeds[after - 1].Num(1) > 0 && speeds[after].Num(1) > 0 ? (speeds[after - 1].Num(1), speeds[after].Num(1)) : null;
            }
        }
    }
}
