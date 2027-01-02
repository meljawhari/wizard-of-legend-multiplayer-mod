using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: whether the own wizard and the body of an enemy pass through each other. Uses no Unity type.
    /// </summary>
    internal static class Overlap
    {
        // An enemy that walks into a wizard gets 0.1 units deep in a frame; one that appears, is thrown or is landed on, more.
        internal const float Deep = 0.3f;

        // Before the solver of the game pushes them apart, which would hold up a wizard that is led.
        internal const float Touches = 0.1f;

        /// <param name="led">The own wizard is led to the host's place (LedBack), on whichever side of the enemy that is.</param>
        /// <param name="passes">They do already.</param>
        /// <param name="apart">Between the edges of the two bodies; below 0 = that deep in each other.</param>
        /// <param name="glides">The enemy is dead, and its body only catches up with the host's (LastWay).</param>
        internal static bool Passes(bool passes, float apart, bool glides = false, bool led = false) =>
            glides || (led && apart < Touches) || (passes ? apart < 0f : apart < -Deep);

        // Less deep than this nobody sees that the physics moves it out. Two that only rest against each other are about 0.01 deep: one that still passed then would walk right through.
        internal const float ThingSlop = 0.05f;

        /// <summary>A solid thing that is neither an enemy nor the level: only who is led passes, and whoever is still deep in it as that ends goes on until it is nearly out.</summary>
        internal static bool PassesThing(bool passes, float apart, bool led) => led ? apart < Touches : passes && apart < -ThingSlop;

        /// <summary>
        /// Who still passes through such a thing does not walk further into it than the host's wizard, which it holds up: what goes straight against its edge is taken away from the speed.
        /// One whose middle is inside is let alone, as nothing says which way out the host's takes. True: x and y are what is left.
        /// </summary>
        /// <param name="feetX">Where the host's wizard is.</param>
        /// <param name="minX">The box around the thing. At the corners of a round one it stops up to 0.4 of its radius too early.</param>
        internal static bool StopsAtBox(ref float x, ref float y, float feetX, float feetY, float minX, float minY, float maxX, float maxY, float radius)
        {
            float toX = Math.Max(minX, Math.Min(maxX, feetX)) - feetX, toY = Math.Max(minY, Math.Min(maxY, feetY)) - feetY;
            float far2 = toX * toX + toY * toY, into = x * toX + y * toY;
            if (far2 <= 0f || into <= 0f || far2 > (radius + Touches) * (radius + Touches)) return false;
            x -= toX * into / far2;
            y -= toY * into / far2;
            return true;
        }

        // The host's wizard may stand a little nearer to the pillar than the one here, and in the middle of a ring all eight are 0.25 away.
        internal const float RiseNear = 0.3f;
        internal const float RiseSec = 0.1f; // it grows meanwhile

        /// <summary>A guest's wizard passes through a solid pillar that rises by it, and through the ones beside it, until it is clear of them (RisingPillars).</summary>
        /// <param name="another">It passes through another one already.</param>
        /// <param name="risenSec">Since the pillar became solid.</param>
        internal static bool PassesRising(bool passes, bool another, float apart, float risenSec) =>
            apart < RiseNear && (passes || another || risenSec <= RiseSec);

        /// <summary>
        /// Who passes through a pillar follows the host's, and does not walk on into it: the host's wizard is held up by the very same pillar, for a walk as for a lunge.
        /// Without this a friend's ran into the ring, was put back 1.6 units and ran in again, three times a second for as long as it stood
        /// (fault-dropout-8s-on-death-rejoin 2026-12-29_15-26-45, 35.4 s). Of two pillars side by side the first turns the way into the second: who can go along
        /// neither stands, as in the notch between them on the host. The two were asked by turns before, twice, and what was left went on beside the second at 2.5 units a second
        /// (fault-lossy-5 2026-12-30_00-18-43, 69.8 s).
        /// </summary>
        /// <param name="toX">From the host's place of the wizard to the middle of each pillar that it passes through and touches there.</param>
        /// <param name="reach">From middle to middle when the two just touch.</param>
        internal static bool StopsAtPillars(ref float x, ref float y, float[] toX, float[] toY, float[] reach, int count)
        {
            float fromX = x, fromY = y;
            bool stopped = false;
            for (int i = 0; i < count && !stopped; i++) stopped = Into(x, y, toX[i], toY[i]) && Stops(ref x, ref y, toX[i], toY[i], reach[i], Creep);
            if (!stopped) return false;
            // Along one of them, if no other is in that way. Else it is in the notch and stands.
            float wayX = fromX, wayY = fromY;
            x = y = 0f;
            for (int i = 0; i < count; i++)
            {
                float alongX = wayX, alongY = wayY;
                if (!Stops(ref alongX, ref alongY, toX[i], toY[i], reach[i], Creep)) continue;
                bool free = true;
                for (int j = 0; j < count; j++) free &= j == i || !Into(alongX, alongY, toX[j], toY[j]);
                if (!free) continue;
                x = alongX;
                y = alongY;
                break;
            }
            return true;
        }

        // By more than its rounding: along the edge is not into it.
        private static bool Into(float x, float y, float toX, float toY)
        {
            float into = x * toX + y * toY;
            return into > 0f && into * into > 0.0025f * (x * x + y * y) * (toX * toX + toY * toY);
        }

        private const float Creep = 0.05f; // units a second: slower is standing

        internal const float Lunge = 12f; // units a second; a run has 8, an arcana that throws its wizard forward 30 and more

        internal const float Step = 1f; // of a cast. Below it a wizard stands

        /// <summary>From which speed on the body stops a wizard; how it then slides along is the same at any (Stops). In a cast the arcana moves it and not the stick: a swing steps forward
        /// with 8 to 10, went through the air boss and a coffin that held up the host's, and the copy slid back 0.7 to 0.9 units as it stood (playthrough-rush 2026-12-28_23-44-41,
        /// 313.4 s, and _22-56-34, 64.1 s). And a run: the lightning boss came down on a wizard that ran at him, and its copies ran on into him, were put back 1.6 units and ran in again
        /// for as long as he stood (soak-coop-3p 2026-12-29_07-31-13, 1740.3 s, both guests). Then only if the host's touches that body: a copy that lags behind may still have the way to go that the host's went.</summary>
        internal static float StopsFrom(bool castsOrRuns, float hostsApart) => castsOrRuns && hostsApart <= Touches ? Step : Lunge;

        /// <summary>
        /// They pass so that nothing pushes the wizard to the other side. But the host's is stopped by that body when an arcana throws it against it, and here it
        /// flew through: the copy of a friend stood 1.7 units further for a tenth of a second and slid back for one (spells-water 2026-12-28_17-18-59, 166.2 s).
        /// So from a certain speed on, what goes against the enemy is taken away. True: x and y are what is left.
        /// The bodies are circles without friction (read in the prefabs), and the host's wizard comes against the edge from outside: how it slides along depends on
        /// how far its way goes past the middle, not on how deep the two are here. Taken from the place here, a copy that was deep in the knight slid round it four times
        /// as fast as the host's and was 1.25 units off (moved-aside 2026-12-28_23-18-31, 106 s).
        /// </summary>
        /// <param name="reach">From middle to middle when the two just touch.</param>
        /// <param name="least">A slower one is left alone, see StopsFrom.</param>
        internal static bool Stops(ref float x, ref float y, float toX, float toY, float reach, float least = Lunge)
        {
            float speed2 = x * x + y * y, into = x * toX + y * toY;
            if (speed2 < least * least || into <= 0f || reach <= 0f) return false;
            float besideX = toX - x * into / speed2, besideY = toY - y * into / speed2; // the middle of the enemy, from the nearest point of its way
            float past2 = (besideX * besideX + besideY * besideY) / (reach * reach);
            if (past2 >= 1f) return false; // it goes by
            float slides = (float)(Math.Sqrt(speed2) * Math.Sqrt(1f - past2)) / reach;
            x = x * past2 - besideX * slides;
            y = y * past2 - besideY * slides;
            return true;
        }

        /// <summary>The same for two wizards. However deep they are in each other, they push each other apart as the host's do, unless one of them is led.</summary>
        internal static bool WizardsPass(bool passes, float apart, bool led) => (led && apart < Touches) || (passes && apart < 0f);
    }
}
