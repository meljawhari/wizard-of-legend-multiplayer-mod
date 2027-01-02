// Makes a GIF of the pictures that the scenarios gameplay-* write.
//
//   GifMaker <list> <out.gif> [loss=300] [keep=loss/4] [wide=pixels] [colors=200] [every=1] [parts=<folder>]
//     list: one scene a line, <folder>|<beginning of the names>|<from ms>|<to ms>; # = comment. The names end with -<number>-<ms>.png.
//     parts: each scene by itself as well. every=2: every second picture.
//   GifMaker sheet <folder> <beginning of the names> <from ms> <to ms> <columns>x<rows> <out.png>     pictures side by side, to choose from
//   GifMaker frames <gif> <every n-th> <folder>     what somebody sees of the GIF, as PNG
//   GifMaker check     its own test
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GifMaker
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "check") return Check.Run();
            if (args.Length == 7 && args[0] == "sheet") { Sheet(args); return 0; }
            if (args.Length == 4 && args[0] == "frames")
            {
                byte[] gif = File.ReadAllBytes(args[1]);
                Directory.CreateDirectory(args[3]);
                int n = 0;
                foreach (byte[] rgb in Check.Read(gif))
                    if (n++ % int.Parse(args[2]) == 0) Png.Write(Path.Combine(args[3], $"{n - 1:000}.png"), new Picture { Width = gif[6] | gif[7] << 8, Height = gif[8] | gif[9] << 8, Rgb = rgb });
                return 0;
            }
            if (args.Length < 2) { Console.Error.WriteLine("GifMaker <list> <out.gif> [loss=n] [colors=n] [every=n] [parts=folder] | GifMaker check"); return 2; }
            string Option(string name, string other) => args.Skip(2).Where(a => a.StartsWith(name + "=")).Select(a => a[(name.Length + 1)..]).FirstOrDefault() ?? other;
            int loss = int.Parse(Option("loss", "300")), colors = Math.Min(255, int.Parse(Option("colors", "200"))), every = int.Parse(Option("every", "1"));
            int keep = int.Parse(Option("keep", (loss / 4).ToString())), wide = int.Parse(Option("wide", "0"));
            string parts = Option("parts", "");
            var lines = File.ReadAllLines(args[0]).Select(l => l.Split('#')[0].Trim()).Where(l => l != "").Select(l => l.Split('|')).ToList();
            var scenes = new byte[lines.Count][];
            var sizes = new (int Width, int Height)[lines.Count];
            Parallel.For(0, lines.Count, i =>
            {
                string[] line = lines[i];
                int from = int.Parse(line[2]), to = int.Parse(line[3]);
                var files = Directory.GetFiles(line[0], line[1] + "-*.png").Select(f => (File: f, Ms: int.Parse(Path.GetFileNameWithoutExtension(f).Split('-').Last())))
                    .Where(f => f.Ms >= from && f.Ms <= to).OrderBy(f => f.Ms).Where((_, n) => n % every == 0).ToList();
                if (files.Count < 2) throw new InvalidDataException($"{line[0]} {line[1]}: {files.Count} pictures");
                var pictures = files.AsParallel().AsOrdered().Select(f => Smaller(Png.Read(f.File), wide)).ToList();
                // The times of the game, on the even steps in which they were meant to be.
                const int step = 6; // hundredths, as GameplayClips.StepSec
                var stay = new int[files.Count];
                for (int n = 0; n < stay.Length; n++)
                    stay[n] = n + 1 < stay.Length ? Math.Max(1, (int)Math.Round((files[n + 1].Ms - files[n].Ms) / (10.0 * step))) * step : step * every;
                var palette = Palette.Of(pictures.Where((_, n) => n % 3 == 0), colors);
                scenes[i] = Gif.Scene(pictures, stay, palette, loss, keep);
                sizes[i] = (pictures[0].Width, pictures[0].Height);
                Console.WriteLine($"{line[1]}: {pictures.Count} pictures, {stay.Sum() / 100.0:0.00} s, {scenes[i].Length / 1024} KB, longest stay {stay.Max()}0 ms");
                if (parts != "") Write(Path.Combine(parts, line[1] + ".gif"), sizes[i], new[] { scenes[i] });
            });
            if (sizes.Distinct().Count() > 1) throw new InvalidDataException("the scenes are not of one size");
            Write(args[1], sizes[0], scenes);
            Console.WriteLine($"{args[1]}: {new FileInfo(args[1]).Length / 1024} KB");
            return 0;
        }

        // Each new pixel is the mean of what it covers.
        private static Picture Smaller(Picture big, int wide)
        {
            if (wide == 0 || wide >= big.Width) return big;
            int high = (int)Math.Round((double)big.Height * wide / big.Width);
            var small = new Picture { Width = wide, Height = high, Rgb = new byte[wide * high * 3] };
            double step = (double)big.Width / wide, down = (double)big.Height / high;
            for (int y = 0; y < high; y++)
                for (int x = 0; x < wide; x++)
                {
                    double r = 0, g = 0, b = 0, all = 0;
                    for (int v = (int)(y * down); v < Math.Min(big.Height, (y + 1) * down); v++)
                        for (int u = (int)(x * step); u < Math.Min(big.Width, (x + 1) * step); u++)
                        {
                            double part = (Math.Min(v + 1, (y + 1) * down) - Math.Max(v, y * down)) * (Math.Min(u + 1, (x + 1) * step) - Math.Max(u, x * step));
                            if (part <= 0) continue;
                            int i = (v * big.Width + u) * 3;
                            r += part * big.Rgb[i]; g += part * big.Rgb[i + 1]; b += part * big.Rgb[i + 2];
                            all += part;
                        }
                    int to = (y * wide + x) * 3;
                    small.Rgb[to] = (byte)Math.Round(r / all); small.Rgb[to + 1] = (byte)Math.Round(g / all); small.Rgb[to + 2] = (byte)Math.Round(b / all);
                }
            return small;
        }

        private static void Sheet(string[] args)
        {
            int from = int.Parse(args[3]), to = int.Parse(args[4]), wide = int.Parse(args[5].Split('x')[0]), high = int.Parse(args[5].Split('x')[1]);
            var files = Directory.GetFiles(args[1], args[2] + "-*.png").Select(f => (File: f, Ms: int.Parse(Path.GetFileNameWithoutExtension(f).Split('-').Last())))
                .Where(f => f.Ms >= from && f.Ms <= to).OrderBy(f => f.Ms).ToList();
            var chosen = Enumerable.Range(0, wide * high).Select(n => files[(int)((long)n * (files.Count - 1) / Math.Max(1, wide * high - 1))]).ToList();
            var all = chosen.Select(f => Png.Read(f.File)).ToList();
            int w = all[0].Width, h = all[0].Height;
            var sheet = new Picture { Width = wide * w, Height = high * h, Rgb = new byte[wide * w * high * h * 3] };
            for (int n = 0; n < all.Count; n++)
                for (int y = 0; y < h; y++) Array.Copy(all[n].Rgb, y * w * 3, sheet.Rgb, ((n / wide * h + y) * sheet.Width + n % wide * w) * 3, w * 3);
            Png.Write(args[6], sheet);
            Console.WriteLine(string.Join(" ", chosen.Select(f => f.Ms)));
        }

        private static void Write(string path, (int Width, int Height) size, IEnumerable<byte[]> scenes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            using var to = File.Create(path);
            Gif.Head(to, size.Width, size.Height);
            foreach (byte[] scene in scenes) to.Write(scene);
            Gif.End(to);
        }
    }
}
