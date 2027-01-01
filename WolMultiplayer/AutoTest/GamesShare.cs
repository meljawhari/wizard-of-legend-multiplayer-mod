#if DEBUG
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// A short text in memory that the games of a lane share: one writes, the others see it in their next picture, whatever the disk does. As files the words of a scenario waited for it: a host
    /// that had stood still for a step's 1.2 s stood three times as long as it was meant to, and an order was overwritten before the guest had read it (shots-apart 2026-12-30_21-03-30 L0,
    /// 277.9 s; -versus 21-04-48 L1, gap-beam-guest). It lasts as long as a game that knows it. Uses no Unity type.
    /// </summary>
    internal sealed class GamesShare
    {
        internal const int Room = 1 << 16;
        private const int Head = 8; // the number of the writing, odd while somebody writes; then the length: the bytes of the text and one more, or one of these two
        private const int None = 0, Longer = -1; // nobody has written yet, and too long for the room
        private const int Looks = 1000; // whoever was ended in the middle of a writing leaves it odd

        private static readonly Dictionary<string, GamesShare> _all = new Dictionary<string, GamesShare>();
        private readonly IntPtr _at;
        private int _number;
        private string _text = "";
        private bool _known;

        /// <summary>The same one for the same name: the handle stays open until the game ends.</summary>
        internal static GamesShare Of(string name)
        {
            lock (_all)
            {
                if (!_all.TryGetValue(name, out var one)) _all[name] = one = new GamesShare(name);
                return one;
            }
        }

        internal GamesShare(string name)
        {
            IntPtr handle = CreateFileMapping(new IntPtr(-1), IntPtr.Zero, ReadWrite, 0, Room, "Local\\" + name.Replace('\\', '/'));
            if (handle == IntPtr.Zero) throw new Win32Exception();
            _at = MapViewOfFile(handle, AllAccess, 0, 0, IntPtr.Zero);
            if (_at == IntPtr.Zero) throw new Win32Exception();
        }

        /// <returns>False: too long for the room, and whoever reads is told so.</returns>
        internal bool Write(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            bool fits = bytes.Length <= Room - Head;
            int number = Begin();
            if (fits) Marshal.Copy(bytes, 0, After(Head), bytes.Length);
            Marshal.WriteInt32(_at, 4, fits ? bytes.Length + 1 : Longer);
            Thread.MemoryBarrier();
            Marshal.WriteInt32(_at, unchecked(number + 1));
            return fits;
        }

        /// <summary>The first half of a writing: from here on nobody takes what stands there for a text.</summary>
        internal int Begin()
        {
            int number = Marshal.ReadInt32(_at) | 1;
            Marshal.WriteInt32(_at, number);
            Thread.MemoryBarrier();
            return number;
        }

        /// <returns>False: nobody has written yet, it did not fit, or the writer has been standing still in the middle of it since before the first look. Then the file has it.</returns>
        internal bool Read(out string text)
        {
            for (int look = 0; look < Looks; look++)
            {
                int number = Marshal.ReadInt32(_at);
                if (_known && number == _number) break;
                Thread.MemoryBarrier();
                int length = Marshal.ReadInt32(_at, 4);
                if ((number & 1) == 0 && (length == None || length == Longer) && Marshal.ReadInt32(_at) == number)
                {
                    _known = false;
                    text = "";
                    return false;
                }
                if ((number & 1) == 0 && length > 0 && length <= Room - Head + 1)
                {
                    var bytes = new byte[length - 1];
                    Marshal.Copy(After(Head), bytes, 0, bytes.Length);
                    Thread.MemoryBarrier();
                    if (Marshal.ReadInt32(_at) == number)
                    {
                        _text = Encoding.UTF8.GetString(bytes);
                        _number = number;
                        _known = true;
                        break;
                    }
                }
                Thread.Sleep(0);
            }
            text = _text;
            return _known;
        }

        private IntPtr After(int bytes) => new IntPtr(_at.ToInt64() + bytes);

        private const uint ReadWrite = 4, AllAccess = 0xF001F;
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFileMapping(IntPtr file, IntPtr security, uint protect, uint sizeHigh, uint sizeLow, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr MapViewOfFile(IntPtr mapping, uint access, uint offsetHigh, uint offsetLow, IntPtr bytes);
    }
}
#endif
