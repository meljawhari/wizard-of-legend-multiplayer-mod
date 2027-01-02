using System;
using System.Linq;

namespace SyncCompare
{
    // The hum of Volt Splinter that began again between the end of one splinter and that of the last (O1293).
    internal sealed partial class Comparer
    {
        // All splinters of a screen share one hum (VoltSplinterProjectile.spinAudio is static). Each that ends stops it (ResetProjectile), and the next step of one that still circles begins it again (PlaySpinAudio).
        // That is the game's own way, on every screen and without the mod too. On the host five ended in one picture and the sixth in the next: 14 ms after the five the hum began, and 2 ms later the sixth stopped it.
        // The guest's six ended in one picture (spells-lightning 2027-01-02_08-01-27, 337.5 s, 5.2 s after the cast). Only if a splinter of the same wizard ended a picture before at most, the one that is left ends within a
        // picture, and the other screen had the hum of that cast. One that circles on is still told.
        private static bool HumBetweenTheLastTwoSplinters(Recording shown, Recording other, string hum, Rec sound)
        {
            const int LongestFlightMs = 10000; // one that flies longer is told all the same
            var flying = Between(shown.InOrder("prj"), sound.T - LongestFlightMs, sound.T).Where(p => p.F[1] == "VoltSplinterProjectile").Select(p => (Made: p, End: EndOf(shown, p))).ToList();
            var left = flying.Where(p => p.End == null || p.End.T >= sound.T).ToList();
            if (left.Count == 0 || !left.All(p => p.End != null && shown.AtMostAFrame(sound.T, p.End.T))) return false;
            return left.Any(last => flying.Any(p => p.Made.F[0] == last.Made.F[0] && p.End != null && p.End.T <= sound.T && p.End.T > last.Made.T && shown.AtMostAFrame(p.End.T, sound.T))
                && Between(shown.InOrder("snd"), last.Made.T - SameStepMs, sound.T - 1).Any(s => s.F[0] == hum && Between(other.InOrder("snd"), s.T - SameStepMs, s.T + SameStepMs).Any(o => o.F[0] == hum)));
        }
    }
}
