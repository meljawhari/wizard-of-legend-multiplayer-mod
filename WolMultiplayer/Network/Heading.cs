using System;

namespace WolMultiplayer.Network
{
    // Which way something moves, in one byte: 0 = it stands still, else 1 to 255 around the circle (1.4 degrees each).
    // Uses no Unity type.
    internal static class Heading
    {
        internal const int Steps = 255;
        private const double Still = 1e-5; // the game's own limit, Vector2.normalized

        internal static byte Of(float x, float y)
        {
            if (!(Math.Sqrt((double)x * x + (double)y * y) > Still)) return 0;
            int step = (int)Math.Round(Math.Atan2(y, x) / (2 * Math.PI) * Steps);
            return (byte)(1 + (step + Steps) % Steps);
        }

        // Of length 1, or 0 and 0.
        internal static void Read(byte heading, out float x, out float y)
        {
            double angle = (heading - 1) * 2 * Math.PI / Steps;
            x = heading == 0 ? 0f : (float)Math.Cos(angle);
            y = heading == 0 ? 0f : (float)Math.Sin(angle);
        }

        /// <summary>What flew one way by its own reckoning and another by the host's, and has bent round since: turned by as much.</summary>
        internal static void Bend(byte own, byte hosts, float nowX, float nowY, out float x, out float y)
        {
            Read(own, out float ownX, out float ownY);
            Read(hosts, out float hostsX, out float hostsY);
            float cos = ownX * hostsX + ownY * hostsY, sin = ownX * hostsY - ownY * hostsX;
            x = nowX * cos - nowY * sin;
            y = nowX * sin + nowY * cos;
        }

        /// <summary>Which of these lies that way: those by whom a word can name none, as eight boulders of one shield. By the ways to them, each x and y. -1: there is none.
        /// Without a heading (0) it is the first.</summary>
        internal static int Nearest(byte heading, float[] x, float[] y)
        {
            Read(heading, out float wayX, out float wayY);
            int best = -1;
            double most = double.NegativeInfinity;
            for (int i = 0; i < x.Length; i++)
            {
                double length = Math.Sqrt((double)x[i] * x[i] + (double)y[i] * y[i]);
                double along = length > Still ? (x[i] * wayX + y[i] * wayY) / length : 0;
                if (best >= 0 && along <= most) continue;
                best = i;
                most = along;
            }
            return best;
        }
    }
}
