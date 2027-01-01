using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        private const string EraserCrackle = "ChaosLightningCrackle", EraserBurst = "ChaosLightningBurst";

        // The game gives a Chaos Eraser number 0 for the clock of its flicker until that has begun. Once in 65536 clocks a real clock has that number, and while it runs every eraser that
        // comes is mute and without sparks: it flies and strikes as always. Screens count their clocks each for themselves. The last boss's ten were so on one of two guests, and all
        // of them began in one frame, 1.5 s later (playthrough-hard 2026-12-28_18-30-35, 1082.6 s: 125 crackles on the host, 72 there). A fault of the original game.
        // Known by this: several come in one frame, none flickers at its place in the next frames, as each does, and then several begin in one frame. Those that never do, and one that is mute beside others that are not, stay a difference,
        // and so do erasers that are missing: those are the shots' own rules.
        private List<(long From, long To)> MuteErasers(Recording screen)
        {
            const int FlickersWithinMs = 100, LongestMs = 2000, Several = 3;
            const double AtItsPlace = 1.0;
            var spans = new List<(long From, long To)>();
            var erasers = screen.InOrder("prj").Where(p => p.F[1] == "ChaosEraser").ToList();
            var crackles = screen.InOrder("snd").Where(s => s.F[0] == EraserCrackle).ToList();
            for (int i = 0; i < erasers.Count;)
            {
                var together = erasers.Skip(i).TakeWhile(p => screen.AtMostAFrame(erasers[i].T, p.T)).ToList();
                i += together.Count;
                long from = together[0].T;
                if (together.Count < Several || together.Any(p => crackles.Exists(c => c.T >= p.T && c.T - p.T <= FlickersWithinMs && Apart(c, p) <= AtItsPlace))) continue;
                var again = crackles.Find(c => c.T > from && crackles.Count(o => o.T >= c.T && screen.AtMostAFrame(c.T, o.T)) >= Several);
                if (again != null && again.T <= from + LongestMs) spans.Add((from, again.T));
            }
            return spans;

            static double Apart(Rec sound, Rec shot) => Math.Sqrt(Math.Pow(sound.Num(1) - shot.Num(2), 2) + Math.Pow(sound.Num(2) - shot.Num(3), 2));
        }

        /// <summary>A flicker of an eraser while the other screen's, or this one's, were mute: how many there were then says nothing.</summary>
        private static bool OfMuteErasers(Rec r, List<(long From, long To)> mute) => mute.Exists(m => r.T >= m.From && r.T < m.To);
    }
}
