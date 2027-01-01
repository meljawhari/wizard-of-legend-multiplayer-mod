using System.Collections.Generic;
using UnityEngine;

namespace WolMultiplayer.Network
{
    public static class SpawnSync
    {
        // Host: currently accumulating spawn records during level generation.
        public static SpawnData? Recording;

        // Host: true while EnemyDecorator.DecorateTupleList is running — gates
        // Enemy.Spawn recording to generation-time spawns only.
        public static bool EnemyRecordWindow;

        // Host: true between StartGenerator and levelGeneratedEventHandlers.
        public static bool HostGenActive;

        // Client: true between StartGenerator and levelGeneratedEventHandlers —
        // gates Decoration.SpawnPrefab suppression to generation only.
        public static bool ClientGenActive;

        // Client: set by the levelGenerated event; spawn data may only be applied
        // to a fully generated level.
        public static bool ClientLevelReady;

        public static void BeginRecording()
        {
            Recording = new SpawnData();
#if DEBUG
            DecorationPrefabs.Placed.Clear();
#endif
        }

        public static void Reset()
        {
            Recording = null;
            EnemyRecordWindow = false;
            HostGenActive = false;
            ClientGenActive = false;
            ClientLevelReady = false;
        }

        // Encode a parent transform as room/hall index + child path.
        public static ParentRef EncodeParent(Transform parent)
        {
            var result = new ParentRef { Kind = 3, Index = -1, ChildPath = string.Empty };
            if (parent == null) return result;

            // Walk up looking for a known room/hall root or the level container.
            var pathParts = new List<string>();
            Transform current = parent;
            while (current != null)
            {
                for (int i = 0; i < Level.GridRoomTupleList.Count; i++)
                {
                    var room = Level.GridRoomTupleList[i].Second;
                    if (room != null && current == room.transform)
                        return new ParentRef { Kind = 0, Index = i, ChildPath = JoinPath(pathParts) };
                }
                for (int i = 0; i < Level.GridHallTupleList.Count; i++)
                {
                    var hall = Level.GridHallTupleList[i].Second;
                    if (hall != null && current == hall.transform)
                        return new ParentRef { Kind = 1, Index = i, ChildPath = JoinPath(pathParts) };
                }
                if (Level.levelContainer != null && current == Level.levelContainer)
                    return new ParentRef { Kind = 2, Index = -1, ChildPath = JoinPath(pathParts) };

                pathParts.Insert(0, current.name);
                current = current.parent;
            }
            return result;
        }

        public static Transform? DecodeParent(ParentRef p)
        {
            Transform? root = null;
            switch (p.Kind)
            {
                case 0:
                    if (p.Index >= 0 && p.Index < Level.GridRoomTupleList.Count)
                        root = Level.GridRoomTupleList[p.Index].Second?.transform;
                    break;
                case 1:
                    if (p.Index >= 0 && p.Index < Level.GridHallTupleList.Count)
                        root = Level.GridHallTupleList[p.Index].Second?.transform;
                    break;
                case 2:
                    root = Level.levelContainer;
                    break;
            }
            if (root == null) return null;
            if (string.IsNullOrEmpty(p.ChildPath)) return root;
            var child = root.Find(p.ChildPath);
            return child != null ? child : root;
        }

        static string JoinPath(List<string> parts) =>
            parts.Count == 0 ? string.Empty : string.Join("/", parts.ToArray());
    }
}
