#if DEBUG
using System;
using System.Diagnostics;
using System.Threading;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The network thread of this game stops in the middle of a message, as on a computer that is busy, until LetGo. What comes after that message waits in the connection. A nap of
    // the game does not do that: the network thread reads on meanwhile.
    internal sealed class SlowReader
    {
        private const int LongestMs = 3000; // then it reads on by itself: a session gives up on a silent line after 5 s

        private readonly ManualResetEvent _goesOn = new ManualResetEvent(false);
        private int _heldMs;

        internal SlowReader()
        {
            var line = (ITransport)AccessTools.Field(typeof(NetManager), "_transport").GetValue(null);
            Action<int, MsgType, byte[]>? read = line.OnMessage;
            line.OnMessage = (conn, type, data) =>
            {
                read?.Invoke(conn, type, data);
                var clock = Stopwatch.StartNew();
                _goesOn.WaitOne(LongestMs, false);
                Interlocked.Add(ref _heldMs, (int)clock.ElapsedMilliseconds);
            };
        }

        internal void LetGo() => _goesOn.Set();

        /// <summary>For how long it read nothing. Known once it reads on.</summary>
        internal int HeldMs => Interlocked.CompareExchange(ref _heldMs, 0, 0);
    }
}
#endif
