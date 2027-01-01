using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: how much later than usual a message of the enemy stream came. Each says when the host sent it, so what the line does differently from
    /// message to message can be told from what an enemy did. The bodies go by this even time. They went by the time of arrival, and with 50 ms of jitter
    /// they stepped back 96 to 121 times a minute: carried on for a late message, and then put back to where the host had them (smooth, 2026-12-28).
    /// No more delay than before: on the average a message counts from when it came.
    /// No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class StreamClock
    {
        private const float SettleSec = 2f; // 40 messages: with 50 ms of jitter up and down, the average is right to 3 ms
        // Later than that a body had stopped at its last known place (EnemyTrack.MaxExtrap). It goes on from there, and the average moves.
        internal const float MostLate = EnemyTrack.MaxExtrap;
        internal const float MostEarly = EnemyTrack.SendInterval; // earlier: the line has become faster, or a jam is over
        private const float PauseSec = 5f; // nothing is sent while a level loads, and the number of the host's time starts over after 65 s

        private bool _known;
        private ushort _last;
        private double _host, _offset;
        private float _heardAt;
        private int _heard;

        // Of a frame, until the messages are read. Up to there "now" is right enough.
        private const float UsualWork = 0.02f;
        private const float ClocksDrift = 0.0005f; // a message
        private float _apart; // the least that the real clock was ahead of the frame's as messages were read
        private bool _together;

        /// <summary>
        /// The same for news that is read in the middle of a frame. The game's time stands still in a frame: if the game hangs in one before the messages are read, it
        /// reads those of all that time with the time of its beginning. They seemed to have come 0.1 s early, the clock moved, and for two seconds after it every body was
        /// shown up to 50 ms ahead of what was known of it: thrown by a blow, it shot past its place and came back with each message (late-dash 2026-12-29_15-25-15, 39 s).
        /// </summary>
        /// <param name="frame">The time of this frame, by which the bodies are shown.</param>
        /// <param name="real">By a clock that goes on during a frame, from any beginning.</param>
        internal float HearIn(ushort sent, float frame, float real)
        {
            float apart = real - frame;
            _apart = _together ? Math.Min(apart, _apart + ClocksDrift) : apart;
            _together = true;
            float into = Math.Max(0f, apart - _apart - UsualWork);
            return Hear(sent, frame + into) - into;
        }

        /// <summary>When the host sent the last message: seconds, from any beginning.</summary>
        internal double HostSec => _host;

        /// <summary>The same for other news of the host that names its time in milliseconds, the last 16 bits: from half a minute before the last message to half a minute after.</summary>
        internal double At(ushort hostMs) => _host + unchecked((short)(hostMs - _last)) / 1000.0;

        internal void Clear()
        {
            _known = _together = false;
            _heard = 0;
        }

        /// <param name="sent">The host's time in milliseconds, its last 16 bits.</param>
        /// <returns>Seconds; negative: it came sooner than usual.</returns>
        internal float Hear(ushort sent, float now)
        {
            if (!_known || now - _heardAt > PauseSec)
            {
                _host = _known ? _host + (now - _heardAt) : 0;
                _offset = now - _host;
                _known = true;
                _heard = 1;
                _last = sent;
                _heardAt = now;
                return 0f;
            }
            float step = unchecked((short)(sent - _last)) / 1000f;
            if (step <= 0f) return (float)(now - (_host + step) - _offset); // another part of the same news, or one that was overtaken
            _last = sent;
            _heardAt = now;
            _host += step;
            double late = now - _host - _offset;
            _offset += late * Math.Max(1.0 / ++_heard, 1.0 - Math.Exp(-step / SettleSec));
            late = now - _host - _offset;
            if (late > MostLate) _offset += late - MostLate;
            else if (late < -MostEarly) _offset += late + MostEarly;
            return (float)(now - _host - _offset);
        }
    }
}
