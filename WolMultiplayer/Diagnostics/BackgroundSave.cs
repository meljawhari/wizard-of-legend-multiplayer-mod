using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Writes files on a thread of its own, one after another, so that a slow disk does not stop the game for a moment.
    /// What a job reads must not change any more. How it ended is told on the game's thread, by Poll.
    /// No Unity or BepInEx types: the unit tests link this file.
    /// </summary>
    internal sealed class BackgroundSave
    {
        private sealed class Job
        {
            public Action Write = null!;
            public Action<string?> Done = null!;
            public string? Error;
        }

        private readonly object _lock = new object();
        private readonly Queue<Job> _waiting = new Queue<Job>();
        private readonly Queue<Job> _done = new Queue<Job>();
        private Thread? _thread; // only while there is work

        /// <param name="done">Gets null, or what went wrong.</param>
        internal void Start(Action write, Action<string?> done)
        {
            lock (_lock)
            {
                _waiting.Enqueue(new Job { Write = write, Done = done });
                if (_thread != null) return;
                _thread = new Thread(Work) { IsBackground = true, Name = "WolMultiplayer save" };
                _thread.Start();
            }
        }

        private void Work()
        {
            while (true)
            {
                Job job;
                lock (_lock)
                {
                    if (_waiting.Count == 0) { _thread = null; return; }
                    job = _waiting.Dequeue();
                }
                // Anything that got out of here would end the game.
                try { job.Write(); }
                catch (Exception e) { job.Error = e.GetType().Name; }
                lock (_lock) _done.Enqueue(job);
            }
        }

        /// <summary>Once per frame, on the game's thread.</summary>
        internal void Poll()
        {
            while (true)
            {
                Job job;
                lock (_lock)
                {
                    if (_done.Count == 0) return;
                    job = _done.Dequeue();
                }
                job.Done(job.Error);
            }
        }

        /// <summary>The game is closing: the files that were begun get this long.</summary>
        internal bool Finish(int limitMs)
        {
            Thread? thread;
            lock (_lock) thread = _thread;
            return thread == null || thread.Join(limitMs);
        }
    }
}
