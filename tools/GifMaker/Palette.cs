using System;
using System.Collections.Generic;
using System.Linq;

namespace GifMaker
{
    /// <summary>The colors of one scene: the space is cut into boxes, and then each color moves to the middle of what is nearest to it.</summary>
    internal sealed class Palette
    {
        internal readonly byte[] Rgb; // three bytes each
        internal int Count => Rgb.Length / 3;
        private readonly short[] _known = new short[1 << 24];

        internal Palette(byte[] rgb)
        {
            Rgb = rgb;
            Array.Fill(_known, (short)-1);
        }

        internal static Palette Of(IEnumerable<Picture> pictures, int most)
        {
            var counts = new Dictionary<int, int>();
            foreach (var picture in pictures)
                for (int i = 0; i < picture.Rgb.Length; i += 3)
                {
                    int color = picture.Rgb[i] << 16 | picture.Rgb[i + 1] << 8 | picture.Rgb[i + 2];
                    counts[color] = counts.TryGetValue(color, out int n) ? n + 1 : 1;
                }
            // The root: a small bright thing counts beside a large dark floor. And what is gray and dark counts less: a floor in few shades has even
            // surfaces, which take little room, and the colors are there for the wizards and for what they cast.
            var all = counts.Select(one => (r: one.Key >> 16, g: one.Key >> 8 & 255, b: one.Key & 255, w: Math.Sqrt(one.Value) * Strength(one.Key))).ToArray();
            if (all.Length <= most) return new Palette(all.SelectMany(c => new[] { (byte)c.r, (byte)c.g, (byte)c.b }).ToArray());

            var boxes = new List<(int from, int to)> { (0, all.Length) };
            double[] Spread((int from, int to) box, out double weight)
            {
                double w = 0, r = 0, g = 0, b = 0, rr = 0, gg = 0, bb = 0;
                for (int i = box.from; i < box.to; i++)
                {
                    var c = all[i];
                    w += c.w; r += c.w * c.r; g += c.w * c.g; b += c.w * c.b;
                    rr += c.w * c.r * c.r; gg += c.w * c.g * c.g; bb += c.w * c.b * c.b;
                }
                weight = w;
                return new[] { rr - r * r / w, gg - g * g / w, bb - b * b / w };
            }
            var worth = new List<double> { double.MaxValue };
            while (boxes.Count < most)
            {
                int widest = worth.IndexOf(worth.Max());
                if (worth[widest] <= 0) break;
                var box = boxes[widest];
                var spread = Spread(box, out double weight);
                int axis = Array.IndexOf(spread, spread.Max());
                Array.Sort(all, box.from, box.to - box.from, Comparer<(int r, int g, int b, double w)>.Create((a, b) => axis == 0 ? a.r - b.r : axis == 1 ? a.g - b.g : a.b - b.b));
                double half = 0;
                int cut = box.from;
                while (cut < box.to - 1 && half < weight / 2) half += all[cut++].w;
                cut = Math.Max(cut, box.from + 1);
                boxes[widest] = (box.from, cut);
                boxes.Add((cut, box.to));
                worth[widest] = boxes[widest].to - boxes[widest].from < 2 ? 0 : Spread(boxes[widest], out _).Sum();
                worth.Add(box.to - cut < 2 ? 0 : Spread((cut, box.to), out _).Sum());
            }
            var middles = boxes.Select(box =>
            {
                double w = 0, r = 0, g = 0, b = 0;
                for (int i = box.from; i < box.to; i++) { w += all[i].w; r += all[i].w * all[i].r; g += all[i].w * all[i].g; b += all[i].w * all[i].b; }
                return new[] { r / w, g / w, b / w };
            }).ToArray();
            for (int round = 0; round < 8; round++)
            {
                var sums = middles.Select(_ => new double[4]).ToArray();
                var gate = new object();
                System.Threading.Tasks.Parallel.For(0, 16, part =>
                {
                    var mine = middles.Select(_ => new double[4]).ToArray();
                    for (int i = part; i < all.Length; i += 16)
                    {
                        var c = all[i];
                        int best = 0;
                        double least = double.MaxValue;
                        for (int k = 0; k < middles.Length; k++)
                        {
                            double dr = c.r - middles[k][0], dg = c.g - middles[k][1], db = c.b - middles[k][2], d = 3 * dr * dr + 4 * dg * dg + 2 * db * db;
                            if (d < least) { least = d; best = k; }
                        }
                        mine[best][0] += c.w * c.r; mine[best][1] += c.w * c.g; mine[best][2] += c.w * c.b; mine[best][3] += c.w;
                    }
                    lock (gate) for (int k = 0; k < sums.Length; k++) for (int j = 0; j < 4; j++) sums[k][j] += mine[k][j];
                });
                for (int k = 0; k < middles.Length; k++)
                    if (sums[k][3] > 0) middles[k] = new[] { sums[k][0] / sums[k][3], sums[k][1] / sums[k][3], sums[k][2] / sums[k][3] };
            }
            return new Palette(middles.SelectMany(m => m.Select(v => (byte)Math.Round(v))).ToArray());
        }

        private static double Strength(int color)
        {
            int r = color >> 16, g = color >> 8 & 255, b = color & 255;
            int most = Math.Max(r, Math.Max(g, b)), least = Math.Min(r, Math.Min(g, b));
            double share = (most - least + most / 4.0) / 255;
            return 0.02 + share * share;
        }

        /// <summary>Green counts most to the eye, blue least.</summary>
        internal static int Apart(int r, int g, int b, int r2, int g2, int b2) => 3 * (r - r2) * (r - r2) + 4 * (g - g2) * (g - g2) + 2 * (b - b2) * (b - b2);

        internal int Nearest(int r, int g, int b)
        {
            int key = r << 16 | g << 8 | b;
            if (_known[key] >= 0) return _known[key];
            int best = 0, least = int.MaxValue;
            for (int k = 0; k < Count; k++)
            {
                int d = Apart(r, g, b, Rgb[3 * k], Rgb[3 * k + 1], Rgb[3 * k + 2]);
                if (d < least) { least = d; best = k; }
            }
            return _known[key] = (short)best;
        }
    }
}
