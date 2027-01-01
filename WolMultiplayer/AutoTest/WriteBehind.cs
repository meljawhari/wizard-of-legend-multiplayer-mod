#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Writes and deletes small files on a thread of its own, in the order in which it was asked. A single write held the host's game for 2.5 to 3.2 s, with 0 to 47 ms of computing
    /// (playthrough-air 2026-12-29_21-23-36, 872.5 s; -hard 21-17-38; playthrough 20-57-30). Uses no Unity type.
    /// </summary>
    internal static class WriteBehind
    {
        private struct Job
        {
            public string Path;
            public string? Text; // null: delete it
            public bool Added;
        }

        private static readonly Queue<Job> _jobs = new Queue<Job>();
        private static long _asked, _over;
        private static Thread? _thread;

        /// <returns>A number for IsOver.</returns>
        internal static long Put(string path, string? text, bool added = false)
        {
            lock (_jobs)
            {
                _jobs.Enqueue(new Job { Path = path, Text = text, Added = added });
                if (_thread == null)
                {
                    _thread = new Thread(Work) { IsBackground = true, Name = "test files" };
                    _thread.Start();
                }
                Monitor.PulseAll(_jobs);
                return ++_asked;
            }
        }

        internal static bool IsOver(long job)
        {
            lock (_jobs) return _over >= job;
        }

        /// <summary>Before the game closes, which would take the thread with it.</summary>
        internal static bool Flush(int ms)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            lock (_jobs)
            {
                while (_over < _asked)
                {
                    int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                    if (left <= 0) return false;
                    Monitor.Wait(_jobs, left);
                }
                return true;
            }
        }

        private static void Work()
        {
            while (true)
            {
                Job job;
                lock (_jobs)
                {
                    while (_jobs.Count == 0) Monitor.Wait(_jobs);
                    job = _jobs.Dequeue();
                }
                try { Do(job); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // whoever waits for it says so
                lock (_jobs)
                {
                    _over++;
                    Monitor.PulseAll(_jobs);
                }
            }
        }

        // Fails while another instance reads the file, which takes a moment only.
        private static void Do(Job job)
        {
            for (int tries = 0; ; tries++)
            {
                try
                {
                    if (job.Text == null) File.Delete(job.Path);
                    else if (job.Added) File.AppendAllText(job.Path, job.Text);
                    else File.WriteAllText(job.Path, job.Text);
                    return;
                }
                catch (IOException) when (tries < 1000) { Thread.Sleep(1); }
            }
        }
    }
}
#endif
