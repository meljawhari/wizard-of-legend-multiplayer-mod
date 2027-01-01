using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace WolMultiplayer.Network
{
    // The transports' own threads, by name, so that a game that hangs while closing can say which
    // were still there. No Unity or BepInEx types: the unit tests link this file.
    internal static class NetThread
    {
        private static readonly List<string> _alive = new List<string>();

        internal static Thread Start(string name, ThreadStart body)
        {
            lock (_alive) _alive.Add(name);
            var thread = new Thread(() =>
            {
                RaisePriority();
                try { body(); }
                finally { lock (_alive) _alive.Remove(name); }
            }) { IsBackground = true, Name = name };
            thread.Start();
            return thread;
        }

        // A thread of the line sleeps nearly all the time and has a moment's work when it wakes. At the game's priority it still waits its turn on a full
        // computer: on 4 processors with 16 busy threads one message in ten was 100 ms late or later, above that priority none (package SILENCE).
        // The game's Mono ignores Thread.Priority (its setter is empty), so Windows is asked. Elsewhere nothing happens.
        private const int AboveNormal = 1;

        /// <summary>Of the thread that asks.</summary>
        internal static bool RaisePriority()
        {
            try { return SetThreadPriority(GetCurrentThread(), AboveNormal); }
            catch (Exception) { return false; } // not Windows
        }

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] private static extern bool SetThreadPriority(IntPtr thread, int priority);

        internal static string Alive
        {
            get { lock (_alive) return _alive.Count == 0 ? "none" : string.Join(", ", _alive.ToArray()); }
        }
    }
}
