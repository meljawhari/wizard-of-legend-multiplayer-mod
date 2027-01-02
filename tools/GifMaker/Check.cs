using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GifMaker
{
    /// <summary>Reads back what was written, by the rules of the format, and compares every picture with what it was made of.</summary>
    internal static class Check
    {
        internal static int Run()
        {
            var dice = new Random(7);
            int wrong = 0;
            foreach (int loss in new[] { 0, 400 })
                foreach (bool noise in new[] { false, true })
                {
                    const int wide = 97, high = 61;
                    var colors = Enumerable.Range(0, 90).Select(_ => (byte)dice.Next(256)).ToArray(); // thirty of them
                    var pictures = Enumerable.Range(0, 6).Select(n =>
                    {
                        var one = new Picture { Width = wide, Height = high, Rgb = new byte[wide * high * 3] };
                        for (int i = 0; i < wide * high; i++)
                        {
                            int color = noise ? dice.Next(30) : (i % wide / 5 + i / wide / 7 + (i % wide > 20 && i % wide < 40 ? n : 0)) % 30;
                            Array.Copy(colors, 3 * color, one.Rgb, 3 * i, 3);
                        }
                        return one;
                    }).ToList();
                    pictures.Add(pictures[^1]); // one in which nothing changes
                    var gif = new MemoryStream();
                    Gif.Head(gif, wide, high);
                    gif.Write(Gif.Scene(pictures, pictures.Select(_ => 5).ToArray(), Palette.Of(pictures, 255), loss, loss));
                    Gif.End(gif);
                    var back = Read(gif.ToArray());
                    int most = 0;
                    for (int n = 0; n < pictures.Count && n < back.Count; n++)
                        for (int i = 0; i < wide * high; i++)
                            most = Math.Max(most, Palette.Apart(pictures[n].Rgb[3 * i], pictures[n].Rgb[3 * i + 1], pictures[n].Rgb[3 * i + 2], back[n][3 * i], back[n][3 * i + 1], back[n][3 * i + 2]));
                    bool good = back.Count == pictures.Count && most <= loss;
                    if (!good) wrong++;
                    Console.WriteLine($"{(good ? "PASS" : "FAIL")} loss {loss}, {(noise ? "noise" : "shapes")}: {back.Count} of {pictures.Count} pictures, a color is {most} off at most, {gif.Length} bytes");
                }
            return wrong == 0 ? 0 : 1;
        }

        internal static List<byte[]> Read(byte[] gif)
        {
            int Two(int at) => gif[at] | gif[at + 1] << 8;
            int width = Two(6), height = Two(8), i = 13, clear = -1;
            var canvas = new byte[width * height * 3];
            var all = new List<byte[]>();
            while (gif[i] != 0x3B)
            {
                if (gif[i] == 0x21)
                {
                    if (gif[i + 1] == 0xF9) clear = (gif[i + 3] & 1) != 0 ? gif[i + 6] : -1;
                    for (i += 2; gif[i] != 0; i += gif[i] + 1) { }
                    i++;
                    continue;
                }
                int left = Two(i + 1), top = Two(i + 3), wide = Two(i + 5), high = Two(i + 7), table = i + 10;
                i = table + 768;
                int bits = gif[i++];
                var data = new List<byte>();
                for (; gif[i] != 0; i += gif[i] + 1) data.AddRange(gif.Skip(i + 1).Take(gif[i]));
                i++;
                int n = 0;
                foreach (byte color in Unpack(data, bits))
                {
                    int to = ((top + n / wide) * width + left + n % wide) * 3;
                    if (color != clear) Array.Copy(gif, table + 3 * color, canvas, to, 3);
                    n++;
                }
                if (n != wide * high) throw new InvalidDataException($"{n} pixels instead of {wide * high}");
                all.Add((byte[])canvas.Clone());
            }
            return all;
        }

        private static IEnumerable<byte> Unpack(List<byte> data, int bits)
        {
            int clear = 1 << bits, size = bits + 1, at = 0;
            var runs = new List<byte[]>();
            byte[]? last = null;
            while (true)
            {
                int code = 0;
                for (int b = 0; b < size; b++, at++) code |= (data[at >> 3] >> (at & 7) & 1) << b;
                if (code == clear)
                {
                    runs = Enumerable.Range(0, clear + 2).Select(c => new[] { (byte)c }).ToList();
                    size = bits + 1;
                    last = null;
                    continue;
                }
                if (code == clear + 1) yield break;
                byte[] run = code < runs.Count ? runs[code] : last!.Append(last![0]).ToArray();
                if (last != null && runs.Count < 4096) runs.Add(last.Append(run[0]).ToArray());
                if (runs.Count == 1 << size && size < 12) size++;
                last = run;
                foreach (byte color in run) yield return color;
            }
        }
    }
}
