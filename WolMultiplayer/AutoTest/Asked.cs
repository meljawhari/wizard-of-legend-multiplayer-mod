#if DEBUG
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>In how many frames the tests asked for each kind of thing in the scene. Uses no Unity type.</summary>
    internal sealed class Asked
    {
        /// <summary>Who asks in more frames than this waits for something, or looks after it all the time.</summary>
        internal const int Few = 20;
        /// <summary>Ten seconds of a wait that searches in every frame: worth a line in the log.</summary>
        internal const int Many = 600;

        private readonly Dictionary<string, int> _frames = new Dictionary<string, int>(), _last = new Dictionary<string, int>();

        /// <summary>True: this kind is asked for often.</summary>
        internal bool In(string kind, int frame)
        {
            _frames.TryGetValue(kind, out int frames);
            if (_last.TryGetValue(kind, out int last) && last == frame) return frames > Few;
            _last[kind] = frame;
            _frames[kind] = ++frames;
            return frames > Few;
        }

        /// <summary>It is not searched for any more.</summary>
        internal void Forget(string kind)
        {
            _frames.Remove(kind);
            _last.Remove(kind);
        }

        internal string Often => string.Join(", ", _frames.Where(kind => kind.Value >= Many).OrderByDescending(kind => kind.Value)
            .Select(kind => $"{kind.Key} in {kind.Value} frames").ToArray());
    }
}
#endif
