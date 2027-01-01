using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Guest: the host's lists of trap groups that are on, one after the other (HazardRoomSync.cs). A group that goes on and off
    // again within one of this guest's frames has to do so here too: its spikes were out and could hurt. Uses no Unity type.
    internal sealed class TrapNews
    {
        internal const int MostWaiting = 16; // a guest whose game stood still does not play them all

        private readonly Queue<List<TrapGroup>> _later = new Queue<List<TrapGroup>>();

        /// <summary>The list that is to be shown, or was last.</summary>
        internal List<TrapGroup> Wanted { get; private set; } = new List<TrapGroup>();

        /// <summary>Wanted is not shown yet.</summary>
        internal bool IsOpen { get; private set; }

        internal bool HasMore => _later.Count > 0;

        internal void Hear(List<TrapGroup> on)
        {
            _later.Enqueue(on);
            if (_later.Count > MostWaiting) _later.Dequeue();
        }

        /// <summary>The next list, if there is one. Once for each picture.</summary>
        /// <param name="onlyLast">It happened before this guest saw the floor: only how it ended counts.</param>
        internal void Next(bool onlyLast)
        {
            if (_later.Count == 0) return;
            do Wanted = _later.Dequeue();
            while (onlyLast && _later.Count > 0);
            IsOpen = true;
        }

        /// <summary>A new floor: the same list again.</summary>
        internal void Reopen() => IsOpen = true;

        internal void Done() => IsOpen = false;

        internal void Clear()
        {
            _later.Clear();
            Wanted = new List<TrapGroup>();
            IsOpen = false;
        }
    }
}
