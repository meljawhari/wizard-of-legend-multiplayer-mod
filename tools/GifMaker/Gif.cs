using System;
using System.Collections.Generic;
using System.IO;

namespace GifMaker
{
    /// <summary>
    /// Writes a looping GIF. What has not changed since the picture before is left out. loss: how far a color may be from the right one (Palette.Apart) so that a longer run of
    /// known colors goes on; 0 = none but by the palette. keep: the same for a color of the picture before that stays; smaller, for what stays behind a moving camera looks like dust. What is really shown is kept, so small faults never add up.
    /// </summary>
    internal static class Gif
    {
        private const int None = 255; // the palette has 255 colors at most; this one lets the old picture show

        internal static void Head(Stream to, int width, int height)
        {
            to.Write(System.Text.Encoding.ASCII.GetBytes("GIF89a"));
            Short(to, width);
            Short(to, height);
            to.Write(new byte[] { 0x70, 0, 0 });
            to.Write(new byte[] { 0x21, 0xFF, 11 });
            to.Write(System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"));
            to.Write(new byte[] { 3, 1, 0, 0, 0 });
        }

        internal static void End(Stream to) => to.WriteByte(0x3B);

        /// <summary>One scene. The first picture is whole. hundredths: how long each stays.</summary>
        internal static byte[] Scene(IReadOnlyList<Picture> pictures, IReadOnlyList<int> hundredths, Palette palette, int loss, int keep)
        {
            var to = new MemoryStream();
            int width = pictures[0].Width, height = pictures[0].Height;
            var shown = new byte[width * height * 3];
            var wanted = new byte[width * height]; // the nearest color, or None where the old one is right
            for (int n = 0; n < pictures.Count; n++)
            {
                byte[] rgb = pictures[n].Rgb;
                int left = width, right = -1, top = height, bottom = -1;
                for (int i = 0; i < wanted.Length; i++)
                {
                    int near = palette.Nearest(rgb[3 * i], rgb[3 * i + 1], rgb[3 * i + 2]);
                    bool same = n > 0 && shown[3 * i] == palette.Rgb[3 * near] && shown[3 * i + 1] == palette.Rgb[3 * near + 1] && shown[3 * i + 2] == palette.Rgb[3 * near + 2];
                    wanted[i] = (byte)(same ? None : near);
                    if (same || n > 0 && loss > 0 && Off(rgb, i, shown, i) <= keep) continue;
                    left = Math.Min(left, i % width); right = Math.Max(right, i % width);
                    top = Math.Min(top, i / width); bottom = Math.Max(bottom, i / width);
                }
                if (right < 0) { left = right = top = bottom = 0; }
                to.Write(new byte[] { 0x21, 0xF9, 4, (byte)(1 << 2 | 1) });
                Short(to, hundredths[n]);
                to.Write(new byte[] { None, 0, 0x2C });
                Short(to, left); Short(to, top); Short(to, right - left + 1); Short(to, bottom - top + 1);
                to.WriteByte(0x87);
                var table = new byte[768];
                palette.Rgb.CopyTo(table, 0);
                to.Write(table);
                new Lzw(palette, rgb, shown, wanted, width, left, top, right - left + 1, bottom - top + 1, n > 0, loss, keep).Write(to);
            }
            return to.ToArray();
        }

        private static int Off(byte[] a, int i, byte[] b, int j) => Palette.Apart(a[3 * i], a[3 * i + 1], a[3 * i + 2], b[3 * j], b[3 * j + 1], b[3 * j + 2]);

        internal static void Short(Stream to, int value)
        {
            to.WriteByte((byte)value);
            to.WriteByte((byte)(value >> 8));
        }

        private sealed class Lzw
        {
            private const int Clear = 256, Stop = 257, Most = 4096;
            private readonly Palette _palette;
            private readonly byte[] _rgb, _shown, _wanted;
            private readonly int _width, _left, _top, _wide, _pixels, _loss, _keep;
            private readonly bool _mayKeep;
            // The tree of known runs: the color of each, its first child and its next sister.
            private readonly int[] _child = new int[Most], _sister = new int[Most];
            private readonly byte[] _color = new byte[Most];
            private readonly int[] _way = new int[Most], _bestWay = new int[Most];
            private int _bestLength, _bestCode, _looks;
            private long _bestOff;

            internal Lzw(Palette palette, byte[] rgb, byte[] shown, byte[] wanted, int width, int left, int top, int wide, int high, bool mayKeep, int loss, int keep)
            {
                (_palette, _rgb, _shown, _wanted, _width, _left, _top, _wide, _pixels, _mayKeep, _loss, _keep) = (palette, rgb, shown, wanted, width, left, top, wide, wide * high, mayKeep, loss, keep);
            }

            private int Place(int n) => (_top + n / _wide) * _width + _left + n % _wide;

            private int Off(int place, int color)
            {
                if (color == None) return _mayKeep ? Gif.Off(_rgb, place, _shown, place) : int.MaxValue;
                return color >= _palette.Count ? int.MaxValue : Palette.Apart(_rgb[3 * place], _rgb[3 * place + 1], _rgb[3 * place + 2], _palette.Rgb[3 * color], _palette.Rgb[3 * color + 1], _palette.Rgb[3 * color + 2]);
            }

            private bool Fits(int place, int color, out int off)
            {
                off = 0;
                if (_wanted[place] == color) return true;
                if (_loss == 0) return false;
                off = Off(place, color);
                return off <= (color == None ? _keep : _loss);
            }

            // The longest run from here on, and of two as long the truer one.
            private void Search(int code, int at, int length, long off)
            {
                _way[length - 1] = _color[code];
                if (length > _bestLength || length == _bestLength && off < _bestOff)
                {
                    _bestLength = length; _bestCode = code; _bestOff = off;
                    Array.Copy(_way, _bestWay, length);
                }
                if (at + 1 >= _pixels || ++_looks > 4000) return;
                int place = Place(at + 1);
                for (int next = _child[code]; next > 0; next = _sister[next])
                    if (Fits(place, _color[next], out int more)) Search(next, at + 1, length + 1, off + more);
            }

            internal void Write(Stream to)
            {
                to.WriteByte(8);
                var bits = new Bits(to);
                int size = 9, count = 258;
                void Begin()
                {
                    Array.Clear(_child);
                    Array.Clear(_sister);
                    for (int i = 0; i < 256; i++) _color[i] = (byte)i;
                    count = 258;
                }
                Begin();
                bits.Add(Clear, size);
                for (int at = 0; at < _pixels;)
                {
                    _bestLength = 0;
                    _bestOff = long.MaxValue;
                    _looks = 0;
                    int place = Place(at);
                    Search(_wanted[place], at, 1, 0);
                    if (_loss > 0 && _mayKeep && _wanted[place] != None && Fits(place, None, out int kept)) Search(None, at, 1, kept);
                    bits.Add(_bestCode, size);
                    for (int i = 0; i < _bestLength; i++)
                    {
                        if (_bestWay[i] == None) continue;
                        int there = Place(at + i);
                        for (int j = 0; j < 3; j++) _shown[3 * there + j] = _palette.Rgb[3 * _bestWay[i] + j];
                    }
                    at += _bestLength;
                    if (at >= _pixels) break;
                    if (count < Most)
                    {
                        _color[count] = _wanted[Place(at)];
                        _child[count] = 0;
                        _sister[count] = _child[_bestCode];
                        _child[_bestCode] = count;
                        if (count == 1 << size && size < 12) size++;
                        count++;
                    }
                    else
                    {
                        bits.Add(Clear, size);
                        size = 9;
                        Begin();
                    }
                }
                bits.Add(Stop, size);
                bits.End();
            }
        }

        private sealed class Bits
        {
            private readonly Stream _to;
            private readonly byte[] _block = new byte[255];
            private int _filled, _have;
            private uint _rest;

            internal Bits(Stream to) { _to = to; }

            internal void Add(int code, int size)
            {
                _rest |= (uint)code << _have;
                _have += size;
                while (_have >= 8) { Put((byte)_rest); _rest >>= 8; _have -= 8; }
            }

            private void Put(byte one)
            {
                _block[_filled++] = one;
                if (_filled == 255) Flush();
            }

            private void Flush()
            {
                if (_filled == 0) return;
                _to.WriteByte((byte)_filled);
                _to.Write(_block, 0, _filled);
                _filled = 0;
            }

            internal void End()
            {
                if (_have > 0) Put((byte)_rest);
                Flush();
                _to.WriteByte(0);
            }
        }
    }
}
