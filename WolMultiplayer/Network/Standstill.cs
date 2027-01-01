namespace WolMultiplayer.Network
{
    /// <summary>
    /// Whether the other side's game stands still while its line is fine: its window is being dragged, a disk is slow, or it hangs.
    /// Its network thread then goes on answering, but nothing comes that the game itself has to send. A dead line is another
    /// thing: there neither comes, and NetManager ends the connection after 5 s. Over Steam everything goes through the game's
    /// main thread, so there silence says nothing and Steam is asked about the line (ITransport.LineIsUp).
    /// Times are NetManager's, in ms. The network thread writes and the main thread reads. No Unity type: the unit tests link it.
    /// </summary>
    internal sealed class Standstill
    {
        internal const int TellMs = 2000;    // a running game sends something at least twice a second
        internal const int GiveUpMs = 60000; // longer than anybody drags a window or a disk loads: it hangs
        // After a gap in the line an answer can be here a moment before the first news of the game.
        private const int AnswersMs = 1000, FreshMs = 1500;

        private readonly object _gate = new object();
        private int _game, _firstAnswer, _lastAnswer;
        private bool _answered; // since the last news of the game
        private int _gapMs, _gapEnd; // the last time that nothing of the game came for GapMs or longer

        /// <summary>The connection has just begun, or this game itself stood still: what was before is no silence of the other one.</summary>
        internal void Begins(int now)
        {
            lock (_gate)
            {
                _game = now;
                _gapMs = 0;
                _answered = false;
            }
        }

        /// <summary>The game itself has sent something.</summary>
        internal void FromGame(int now)
        {
            lock (_gate)
            {
                if (now - _game >= FriendTouch.SilentMs)
                {
                    _gapMs = now - _game;
                    _gapEnd = now;
                }
                _game = now;
                _answered = false;
            }
        }

        /// <summary>Something that the network thread sends by itself.</summary>
        internal void FromThread(int now)
        {
            lock (_gate)
            {
                if (!_answered) _firstAnswer = now;
                _answered = true;
                _lastAnswer = now;
#if DEBUG
                Answers++;
#endif
            }
        }

#if DEBUG
        // For the tests: how many answers have come, and as if this much time had gone by.
        internal int Answers { get; private set; }
        internal void Age(int ms)
        {
            lock (_gate)
            {
                _game -= ms;
                _firstAnswer -= ms;
                _lastAnswer -= ms;
            }
        }
#endif

        internal int SinceGame(int now) { lock (_gate) return now - _game; }

        /// <summary>How long the last silence of the game was, and how long ago it ended. 0: there was none.</summary>
        internal int LastGap(int now, out int sinceMs)
        {
            lock (_gate)
            {
                sinceMs = now - _gapEnd;
                return _gapMs;
            }
        }

        /// <summary>How long the game has stood still, 0 = it runs, or nothing is known. lineIsUp: the transport itself says that the line is fine.</summary>
        internal int For(int now, bool lineIsUp)
        {
            lock (_gate)
            {
                bool answers = _answered && now - _firstAnswer >= AnswersMs && now - _lastAnswer < FreshMs;
                int sinceMs = now - _game;
                return (answers || lineIsUp) && sinceMs >= TellMs ? sinceMs : 0;
            }
        }

        /// <summary>Whether this only shows that the network thread of the other side lives. fromHost, slot: of an input, whose it is.</summary>
        internal static bool IsFromThread(MsgType type, bool fromHost, int slot) =>
            type == MsgType.KeepAlive || type == MsgType.Pong
            || (type == MsgType.InputState && fromHost && slot != 0); // the host's thread passes on the other guests' inputs
    }
}
