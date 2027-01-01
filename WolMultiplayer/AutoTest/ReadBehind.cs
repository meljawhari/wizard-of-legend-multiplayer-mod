#if DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// A WatchedFile that a thread of its own looks at: even asking when a file was written waits for the disk, and the games ask in every frame (spells-lightning 2026-12-30_17-24-43,
    /// 302.2 s: 2 s). Read gives what stands there now, as from the file itself; only while the disk does not answer, who asks in every frame gets what the last look found.
    /// Uses no Unity type.
    /// </summary>
    internal sealed class ReadBehind
    {
        private const int UsualMs = 20;      // a look takes a fraction of one
        private const int SeldomMs = 500;    // for who has not asked just now, or would get something older than what he has read from another file: he may ask only once
        private const long JustNowMs = 250;
        private const long LastingMs = 1000; // a file that is being deleted refuses for a moment

        /// <summary>Told once, on the thread of the looks, when a file cannot be read; and again if it could be meanwhile.</summary>
        internal static Action<string>? Told;

        private static readonly Queue<ReadBehind> _asked = new Queue<ReadBehind>(); // also the lock of everything here
        private static readonly Stopwatch _clock = Stopwatch.StartNew();
        private static Thread? _thread;
        private static long _looks, _newest; // number of the look that found the newest text somebody has read

        private readonly string _name;
        private readonly Func<string> _look;
        private readonly Action _again;
        private string _text = "";
        private long _lookOf = -1, _changedBy, _readAt = -JustNowMs; // the look that saw the text last (-1: none that counts), and the one that found it
        private bool _waits, _forget;
        private long _refusedAt = -1; // since when every look has failed; -1: the last one did not
        private bool _told;
        private bool _inVain; // somebody has waited for the look that is still to come, and got what was there: the next one does not wait as long for it again

        internal ReadBehind(string path)
        {
            _name = path;
            var file = new WatchedFile(path);
            _look = file.Read;
            _again = file.Forget;
        }

        /// <summary>For the unit tests: a disk that does not answer.</summary>
        internal ReadBehind(Func<string> look)
        {
            _name = "a file";
            _look = look;
            _again = () => { };
        }

        /// <summary>What was found up to now may be over. now: what the caller knows to stand there.</summary>
        internal void Forget(string now)
        {
            lock (_asked)
            {
                _text = now;
                _lookOf = -1;
                _forget = true;
                _inVain = false;
            }
        }

        /// <summary>"" = nothing there.</summary>
        internal string Read()
        {
            lock (_asked)
            {
                long now = _clock.ElapsedMilliseconds, before = _looks;
                bool usual = _inVain || now - _readAt < JustNowMs && _lookOf >= _newest;
                Ask();
                for (long until = now + (usual ? UsualMs : SeldomMs), left = until - now; _lookOf <= before && left > 0; left = until - _clock.ElapsedMilliseconds) Monitor.Wait(_asked, (int)left);
                // After the wait: from its beginning a wait of 500 ms was over 250 ms ago by itself, and the next picture waited as long again, until the disk answered.
                _readAt = _clock.ElapsedMilliseconds;
                _inVain = _lookOf <= before;
                _newest = Math.Max(_newest, _changedBy);
                return _text;
            }
        }

        /// <summary>What the last look found, however old. Never waits.</summary>
        internal string Last()
        {
            lock (_asked)
            {
                Ask();
                return _text;
            }
        }

        private void Ask()
        {
            if (_waits) return;
            _waits = true;
            _asked.Enqueue(this);
            if (_thread == null)
            {
                _thread = new Thread(Work) { IsBackground = true, Name = "test files, read" };
                _thread.Start();
            }
            Monitor.PulseAll(_asked);
        }

        private static void Work()
        {
            // The game waits for each look, on a computer that is full. Mono's own Priority does nothing.
            SetThreadPriority(GetCurrentThread(), Highest);
            while (true)
            {
                ReadBehind one;
                long look;
                lock (_asked)
                {
                    while (_asked.Count == 0) Monitor.Wait(_asked);
                    one = _asked.Dequeue();
                    one._waits = false;
                    if (one._forget) one._again();
                    one._forget = false;
                    look = ++_looks;
                }
                string? text = null, say = null;
                // Anything that got out of here would end the game.
                try { text = one._look(); }
                catch (Exception e) { say = one.Refused(e); }
                if (say != null)
                {
                    try { Told?.Invoke(say); }
                    catch (Exception) { } // who listens must not end it either
                }
                lock (_asked)
                {
                    if (text != null)
                    {
                        one._refusedAt = -1;
                        one._told = false;
                    }
                    // Forgotten meanwhile: the next look counts.
                    if (!one._forget)
                    {
                        if (text != null && text != one._text)
                        {
                            one._text = text;
                            one._changedBy = look;
                        }
                        one._lookOf = look;
                        one._inVain = false;
                    }
                    Monitor.PulseAll(_asked);
                }
            }
        }

        // Access is refused while a file is being deleted, so that is told only if it lasts. Only the thread of the looks comes here.
        private string? Refused(Exception fault)
        {
            long now = _clock.ElapsedMilliseconds;
            if (_refusedAt < 0) _refusedAt = now;
            if (_told || fault is UnauthorizedAccessException && now - _refusedAt < LastingMs) return null;
            _told = true;
            return $"{_name} cannot be read: {fault.GetType().Name}, {fault.Message}";
        }

        private const int Highest = 2;
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] private static extern bool SetThreadPriority(IntPtr thread, int priority);
    }
}
#endif
