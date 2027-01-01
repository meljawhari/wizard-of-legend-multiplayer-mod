using System.Collections.Generic;
using HarmonyLib;

namespace WolMultiplayer.Network
{
    // Shared state for both host-side recording and client-side replay.
    public static class LayoutReplay
    {
        // Host: populated during generation by the PlaceTileGrid postfix.
        private static readonly List<LayoutRecord> _hostRecordings = new List<LayoutRecord>();

        public static void BeginRecording() => _hostRecordings.Clear();

        public static void RecordPlacement(string name, int rowOffset, int colOffset, int direction, bool isRoom)
        {
            _hostRecordings.Add(new LayoutRecord
            {
                Name      = name,
                RowOffset = rowOffset,
                ColOffset = colOffset,
                Direction = direction,
                IsRoom    = isRoom
            });
        }

        public static List<LayoutRecord> GetRecordings() => _hostRecordings;
        public static void ClearRecordings() => _hostRecordings.Clear();

        // Client: set before each replay PlaceRoom/PlaceHallway call; consumed by the transpiler hook.
        public static bool HasPendingOffset;
        public static IntVec2 PendingOffset;

        public static void SetPendingOffset(IntVec2 offset)
        {
            PendingOffset    = offset;
            HasPendingOffset = true;
        }

        // Called by transpiler-injected code immediately after PlaceTileGrid sets roomConnOffset.
        // When in replay mode, overwrites the randomly-computed offset with the host's value.
        public static void OverrideConnOffset()
        {
            if (!HasPendingOffset) return;
            AccessTools.Field(typeof(LayoutGenerator), "roomConnOffset").SetValue(null, PendingOffset);
            HasPendingOffset = false;
        }
    }
}
