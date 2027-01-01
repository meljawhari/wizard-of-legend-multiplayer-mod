using System;

namespace WolMultiplayer.Network
{
    internal enum FloodVerdict { Pass, Drop, End }

    // So much at once, and so much per second after that.
    internal sealed class Allowance
    {
        private readonly double _perMs, _most;
        private double _left;
        private long _lastMs;

        internal Allowance(double perSecond, double most, long nowMs)
        {
            _perMs = perSecond / 1000;
            _left = _most = most;
            _lastMs = nowMs;
        }

        internal bool Take(double amount, long nowMs)
        {
            _left = Math.Min(_most, _left + Math.Max(0, nowMs - _lastMs) * _perMs);
            _lastMs = nowMs;
            if (_left < amount) return false;
            _left -= amount;
            return true;
        }
    }

    // Host, one for each connection: a guest that sends far more than the mod ever does must not use up the
    // line of the others, who get every input passed on. Input beyond the first limits is dropped (presses are repeated
    // until confirmed), beyond the second ones the connection ends.
    //
    // An honest guest sends 60 inputs a second, up to 128 while it flicks the aim that steers Sonic Booms (SteeredAim), and one more at each press, release, start or stop, in all never
    // more than one per frame. An input has some 40 bytes, with 32 unconfirmed presses 883. All the rest is
    // a few messages a second, or one per frame while it cuts grass. After a stall everything held back comes at once:
    // the amounts allowed at once hold more than 30 seconds of that, and a silent guest is dropped after 5.
    internal sealed class FloodGuard
    {
        internal const int InputsPerSec = 300, InputsAtOnce = 3000;
        internal const int InputBytesPerSec = 128 * 1024, InputBytesAtOnce = 2 * 1024 * 1024;
        internal const int MessagesPerSec = 1500, MessagesAtOnce = 15000;
        internal const int BytesPerSec = 1024 * 1024, BytesAtOnce = 8 * 1024 * 1024;
        // Each one makes every other player's copy write a file (FeelKey.cs).
        internal const int RecordingsAtOnce = 10;
        private const double RecordingsPerSec = 1.0 / 600;

        private readonly Allowance _inputs, _inputBytes, _messages, _bytes, _recordings;

        internal FloodGuard(long nowMs)
        {
            _inputs = new Allowance(InputsPerSec, InputsAtOnce, nowMs);
            _inputBytes = new Allowance(InputBytesPerSec, InputBytesAtOnce, nowMs);
            _messages = new Allowance(MessagesPerSec, MessagesAtOnce, nowMs);
            _bytes = new Allowance(BytesPerSec, BytesAtOnce, nowMs);
            _recordings = new Allowance(RecordingsPerSec, RecordingsAtOnce, nowMs);
        }

        internal FloodVerdict Look(MsgType type, int bytes, long nowMs)
        {
            if (!_messages.Take(1, nowMs) || !_bytes.Take(bytes, nowMs)) return FloodVerdict.End;
            bool pass = type == MsgType.InputState ? _inputs.Take(1, nowMs) && _inputBytes.Take(bytes, nowMs)
                : type != MsgType.DumpRequest || _recordings.Take(1, nowMs);
            return pass ? FloodVerdict.Pass : FloodVerdict.Drop;
        }
    }
}
