using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A guest strikes at once, and its friends' screens hear of the press by themselves. The host was in one long frame as the first press of the combo came, so its wizard began the
        // combo that much later, and the blow that ended it on all screens came before the last strokes were due there (versus-match 2026-12-31_03-21-30, 21.5 s: a frame of 58 ms, 86 ms
        // behind, two strokes against four; versus-match-air 2026-12-29_20-36-03, 235.1 s: 41 and 59 ms). Such strokes showed sparks and sounds, and took no health.
        // Or the long frame came within the combo: 110 ms between the host's first two strokes, which were 194 ms apart, and the blow fell before the third (versus-match
        // 2026-12-31_04-23-59, 227.4 s: two against three on the friends' screens and four on the player's own).
        // Only strokes that the host's wizard, by its own last one, would have begun after the blow or less than a glimpse before it. How late it began, and each step from one stroke
        // to the next that took it longer than here, has to be explained by its slow frames in that very time.
        private bool AheadInItsCombo(List<Rec> shown, Rec step, List<Rec> other, Recording otherGame, Dictionary<Rec, Rec> pairOf)
        {
            if (!IsCast(step)) return false;
            int first = IndexIn(shown, step), next = first + 1;
            while (first > 0 && shown[first - 1].F[0] == step.F[0]) first--;
            while (next < shown.Count && shown[next].F[0] == step.F[0]) next++;
            if (next == shown.Count || !IsBlow(shown[next]) || !pairOf.TryGetValue(shown[next], out var blow)) return false;
            int hit = other.IndexOf(blow), its = hit;
            while (its > 0 && other[its - 1].F[0] == step.F[0]) its--;
            if (hit - its < 1 || hit - its >= next - first) return false; // it struck at least once, and fewer times
            long late = other[its].T - shown[first].T;
            double slow = late > 0 ? otherGame.InSlowFrames(shown[first].T, other[its].T) : 0;
            if (late > RoundTrip(step.T) + TwoOfThemMs + slow) return false;
            for (int nth = 1; nth < hit - its; nth++)
            {
                long from = other[its + nth - 1].T, longer = other[its + nth].T - from - (shown[first + nth].T - shown[first + nth - 1].T);
                double hung = otherGame.InSlowFrames(from, other[its + nth].T);
                if (longer > TwoOfThemMs + hung) return false;
                if (longer > TwoOfThemMs) slow += hung;
            }
            late = other[hit - 1].T - shown[first + hit - its - 1].T;
            return slow > 0 && step.T + late > blow.T - _rules["wst"].GlimpseMs;
        }
    }
}
