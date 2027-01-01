using System;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        private const double LooksEveryMs = 250; // the game's: Player.RunState.animStopwatch
        private const long NumbersEveryMs = 290; // the recorder looks at the numbers of a wizard every 265 ms, and a frame

        // How fast the legs of a running wizard go follows its speed, but the game looks at that only every 0.25 s (Player.RunState.HandleAnimSpeed). A slow ended on every screen after the
        // same 1.75 s; the host looked just after it and the guests just before, so there the legs went at the slow pace until the next look, or until it ran no more (versus-match-air
        // 2027-01-01_05-02-59, 83.2 s: 1.12 and 1.67 times through in a second, for 0.22 s). Only if the same slow came or went on both screens then, and only for what one look can make up:
        // the part by which it slows, for 0.25 s at most.
        private bool LookedAtItsSpeedApart(string key, Shown h, Shown g)
        {
            if (key[0] != 'w' || g.Clip != "Run" || h.From != g.From) return false;
            if (SlowThen(_host, key, h) is not { } there || SlowThen(_guest, key, g) is not { } here || there != here) return false;
            double slower = 1 - Math.Min(here.Before, here.After) / Math.Max(here.Before, here.After), most = Math.Max(h.PerSec, g.PerSec), ms = Math.Min(h.GameMs, g.GameMs);
            return Math.Abs(h.PerSec - g.PerSec) * ms <= most * slower * Math.Min(ms, LooksEveryMs);
        }

        // The speed before and after a slow that came or went so short a time before this picture, or during it, that the legs may not go by it yet.
        private static (double Before, double After)? SlowThen(Recording game, string key, Shown one)
        {
            var numbers = game.InOrder("num", key);
            var turn = numbers.FindLast(n => n.F[0] == "sts.SlowDotEffect.SlowStatus" && n.T >= one.Began - LooksEveryMs - 20 && n.T <= one.R.T + NumbersEveryMs);
            if (turn == null) return null;
            var speeds = numbers.FindAll(n => n.F[0] == "Movement.moveSpeedStat");
            int after = speeds.FindLastIndex(n => game.SameFrame(n.T, turn.T));
            return after > 0 && speeds[after - 1].Num(1) > 0 && speeds[after].Num(1) > 0 ? (speeds[after - 1].Num(1), speeds[after].Num(1)) : null;
        }
    }
}
