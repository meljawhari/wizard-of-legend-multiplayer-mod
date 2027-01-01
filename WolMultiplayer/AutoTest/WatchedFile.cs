#if DEBUG
using System;
using System.IO;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// A small text file that another instance writes and this one asks for in every frame. Opening and reading it takes the
    /// game's Mono 0.4 ms and leaves 36 KB of garbage, so that is done only while it may have changed; asking when it was written
    /// leaves 0.3 KB. Uses no Unity type.
    /// </summary>
    internal sealed class WatchedFile
    {
        // Two writes shortly after each other may carry the same time.
        private static readonly TimeSpan Settled = TimeSpan.FromSeconds(1);

        private readonly string _path;
        private readonly Func<DateTime> _utcNow;
        private string _text = "";
        private DateTime _written; // when what was read last was written; default = read again

        internal WatchedFile(string path, Func<DateTime>? utcNow = null) { _path = path; _utcNow = utcNow ?? (() => DateTime.UtcNow); }

        internal int Opened { get; private set; }

        internal void Forget() => _written = default(DateTime);

        /// <summary>
        /// "" = nothing there. While it is being written, the text from before: the other one writes the same answer again and again, and a check that looked once in
        /// that moment took an answer it had for none (arcana-meets-versus-1 2026-12-29_13-43-38, "the guest did not see the cast"; three times in two days).
        /// </summary>
        internal string Read()
        {
            try
            {
                DateTime written = File.GetLastWriteTimeUtc(_path);
                if (written == _written) return _text;
                Opened++;
                _text = File.Exists(_path) ? File.ReadAllText(_path) : "";
                // Never one from the future: the clock may have been set back.
                TimeSpan age = _utcNow() - written;
                _written = age > Settled ? written : default(DateTime);
            }
            catch (IOException)
            {
                Forget();
            }
            return _text;
        }
    }
}
#endif
