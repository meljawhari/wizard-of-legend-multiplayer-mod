using System;
using System.IO;
using System.Text;
using System.Threading;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// A file that grows while the game runs. Who writes only leaves the text here; a thread of its own opens, writes, flushes and closes. The game's thread waited for the disk
    /// itself before, up to 2 s on a busy computer (spells-lightning 2026-12-30_17-24-43, 302.2 s).
    /// What went wrong there is thrown at the next write, as an IOException. No Unity or BepInEx types: the unit tests link this file.
    /// </summary>
    internal sealed class WrittenBehind : TextWriter
    {
        private const int PartChars = 1 << 15; // so much is written without being asked to

        private readonly object _lock = new object();
        private readonly bool _log;
        private char[] _text = new char[PartChars * 2], _spare = new char[PartChars * 2];
        private int _length;
        private bool _flush, _close, _working = true; // until the file is open
        private bool _over;
        private Exception? _fault;

        /// <param name="open">Runs on the thread.</param>
        /// <param name="log">Each line goes to the disk as soon as it can, so that a killed game leaves its last ones, Flush waits until all is there, and no fault is thrown:
        /// who only says something must not fail.</param>
        internal WrittenBehind(string name, Func<TextWriter> open, bool log = false)
        {
            _log = log;
            new Thread(() => Work(open)) { IsBackground = true, Name = "WolMultiplayer " + name }.Start();
        }

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value)
        {
            lock (_lock)
            {
                Room(1);
                if (!_over && !_close) _text[_length++] = value;
                Told();
            }
        }

        public override void Write(string value)
        {
            lock (_lock)
            {
                Add(value);
                Told();
            }
        }

        public override void Write(char[] buffer, int index, int count)
        {
            lock (_lock)
            {
                Room(count);
                if (!_over && !_close)
                {
                    Array.Copy(buffer, index, _text, _length, count);
                    _length += count;
                }
                Told();
            }
        }

        // In one: two threads may say something at the same time.
        public override void WriteLine(string value)
        {
            lock (_lock)
            {
                Add(value);
                Add(Environment.NewLine);
                Told();
            }
        }

        private void Add(string text)
        {
            if (text == null || _over || _close) return;
            Room(text.Length);
            text.CopyTo(0, _text, _length, text.Length);
            _length += text.Length;
        }

        private void Room(int more)
        {
            if (_length + more > _text.Length) Array.Resize(ref _text, Math.Max(_text.Length * 2, _length + more));
        }

        private void Told()
        {
            if (_fault != null && !_log) throw new IOException(_fault.GetType().Name);
            if (_log || _length >= PartChars) Monitor.PulseAll(_lock);
        }

        public override void Flush()
        {
            lock (_lock)
            {
                if (_fault != null && !_log) throw new IOException(_fault.GetType().Name);
                _flush = true;
                Monitor.PulseAll(_lock);
            }
            if (_log) IsWritten(2000);
        }

        // Close goes here too.
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                lock (_lock)
                {
                    _close = true;
                    Monitor.PulseAll(_lock);
                }
            base.Dispose(disposing);
        }

        /// <summary>Waits for what was left here before, at most so long. False: it is not all in the file.</summary>
        internal bool IsWritten(int limitMs)
        {
            var until = DateTime.UtcNow.AddMilliseconds(limitMs);
            lock (_lock)
            {
                while (!_over && (_working || _length > 0 || _flush || _close))
                {
                    int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                    if (left <= 0) return false;
                    Monitor.PulseAll(_lock);
                    Monitor.Wait(_lock, left);
                }
                return _fault == null;
            }
        }

        private void Work(Func<TextWriter> open)
        {
            TextWriter? file = null;
            // Anything that got out of here would end the game.
            try
            {
                file = open();
                bool close;
                do
                {
                    Take(out char[] text, out int length, out bool flush, out close);
                    if (length > 0) file.Write(text, 0, length);
                    if (flush) file.Flush();
                } while (!close);
                file.Close();
            }
            catch (Exception e)
            {
                lock (_lock) _fault = e;
                try { file?.Close(); }
                catch (Exception) { } // the same fault once more
            }
            lock (_lock)
            {
                _over = true;
                _length = 0;
                Monitor.PulseAll(_lock);
            }
        }

        private void Take(out char[] text, out int length, out bool flush, out bool close)
        {
            lock (_lock)
            {
                _working = false;
                Monitor.PulseAll(_lock);
                while (!_flush && !_close && _length < (_log ? 1 : PartChars)) Monitor.Wait(_lock);
                text = _text;
                length = _length;
                flush = _flush || _log;
                close = _close;
                _text = _spare;
                _spare = text;
                _length = 0;
                _flush = false;
                _working = true;
            }
        }
    }
}
