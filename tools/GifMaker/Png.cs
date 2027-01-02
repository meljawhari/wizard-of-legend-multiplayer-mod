using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace GifMaker
{
    /// <summary>A picture, three bytes a pixel, row after row from the top.</summary>
    internal sealed class Picture
    {
        internal int Width, Height;
        internal byte[] Rgb = new byte[0];
    }

    /// <summary>The kind of PNG that the game writes: 8 bits a channel, with or without alpha, not interlaced.</summary>
    internal static class Png
    {
        internal static Picture Read(string path)
        {
            byte[] file = File.ReadAllBytes(path);
            var packed = new MemoryStream();
            int width = 0, height = 0, channels = 3;
            for (int at = 8; at + 8 <= file.Length;)
            {
                int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
                string kind = System.Text.Encoding.ASCII.GetString(file, at + 4, 4);
                if (kind == "IHDR")
                {
                    width = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at + 8));
                    height = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at + 12));
                    if (file[at + 16] != 8 || file[at + 20] != 0 || file[at + 17] != 2 && file[at + 17] != 6) throw new InvalidDataException(path + ": another kind of PNG");
                    channels = file[at + 17] == 6 ? 4 : 3;
                }
                if (kind == "IDAT") packed.Write(file, at + 8, length);
                at += length + 12;
            }
            packed.Position = 0;
            int row = width * channels;
            var raw = new byte[(row + 1) * height];
            using (var z = new ZLibStream(packed, CompressionMode.Decompress)) z.ReadExactly(raw);
            var flat = new byte[row * height];
            for (int y = 0; y < height; y++)
            {
                int filter = raw[y * (row + 1)];
                for (int x = 0; x < row; x++)
                {
                    int left = x >= channels ? flat[y * row + x - channels] : 0, up = y > 0 ? flat[(y - 1) * row + x] : 0;
                    int corner = x >= channels && y > 0 ? flat[(y - 1) * row + x - channels] : 0;
                    int add = filter switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Paeth(left, up, corner), _ => throw new InvalidDataException(path) };
                    flat[y * row + x] = (byte)(raw[y * (row + 1) + 1 + x] + add);
                }
            }
            var picture = new Picture { Width = width, Height = height, Rgb = new byte[width * height * 3] };
            for (int i = 0; i < width * height; i++) Array.Copy(flat, i * channels, picture.Rgb, i * 3, 3);
            return picture;
        }

        internal static void Write(string path, Picture picture)
        {
            var raw = new MemoryStream();
            using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true))
                for (int y = 0; y < picture.Height; y++) { z.WriteByte(0); z.Write(picture.Rgb, y * picture.Width * 3, picture.Width * 3); }
            using var to = File.Create(path);
            to.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            void Part(string kind, byte[] data)
            {
                var all = new byte[data.Length + 4];
                System.Text.Encoding.ASCII.GetBytes(kind).CopyTo(all, 0);
                data.CopyTo(all, 4);
                uint crc = uint.MaxValue;
                foreach (byte one in all) { crc ^= one; for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1; }
                var number = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(number, data.Length); to.Write(number);
                to.Write(all);
                BinaryPrimitives.WriteUInt32BigEndian(number, ~crc); to.Write(number);
            }
            var head = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(head, picture.Width);
            BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), picture.Height);
            head[8] = 8; head[9] = 2;
            Part("IHDR", head); Part("IDAT", raw.ToArray()); Part("IEND", new byte[0]);
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }
}
