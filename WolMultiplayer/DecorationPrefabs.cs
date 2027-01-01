using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // What a decoration of the generated floor placed. Its class does not decide that: the lightning floors
    // give the class for wooden barrels a metal one, a mine track lays pieces that depend on its shape, and
    // wall lava comes in three widths. So the host tells the object itself, by its path in the bundle.
    internal static class DecorationPrefabs
    {
        private const string Extension = ".prefab";

        private static readonly AccessTools.FieldRef<SpikeDecorationBase, bool> AutoSpikes =
            AccessTools.FieldRefAccess<SpikeDecorationBase, bool>("autoSpikes");

        private static readonly Dictionary<GameObject, string> _paths = new Dictionary<GameObject, string>();
        private static Dictionary<string, List<string>>? _byName; // file name without extension, lower case

        // Null if the game's bundle does not have it.
        internal static string? PathOf(GameObject prefab)
        {
            if (_paths.TryGetValue(prefab, out string known)) return known;
            _byName ??= ReadBundle();
            if (!_byName.TryGetValue(prefab.name.ToLowerInvariant(), out List<string> paths)) return null;
            string? path = paths.Count == 1 ? paths[0] : paths.Find(p => ChaosBundle.Get(p) == prefab);
            if (path != null) _paths[prefab] = path;
            return path;
        }

        private static Dictionary<string, List<string>> ReadBundle()
        {
            var byName = new Dictionary<string, List<string>>();
            var bundle = (AssetBundle)AccessTools.Field(typeof(ChaosBundle), "coreBundle").GetValue(null);
            foreach (string path in bundle.GetAllAssetNames())
            {
                string lower = path.ToLowerInvariant();
                if (!lower.EndsWith(Extension)) continue;
                int start = lower.LastIndexOf('/') + 1;
                string name = lower.Substring(start, lower.Length - start - Extension.Length);
                if (!byName.TryGetValue(name, out List<string> paths)) byName[name] = paths = new List<string>();
                paths.Add(path);
            }
            return byName;
        }

        // Two decorations change what they placed: half of the spike lines move by themselves, and a bench
        // at the right wall faces left. 0: as the prefab is.
        internal static byte SettingOf(Decoration decoration)
        {
            if (decoration is SpikeDecorationBase spikes && AutoSpikes(spikes)) return (byte)FloorSpike.FloorSpikeMode.Auto;
            if (decoration is BenchVertRightWallDecoration) return (byte)FacingDirection.Left;
            return 0;
        }

        // Before its Start, as in the game.
        internal static void ApplySetting(GameObject placed, byte setting)
        {
            if (setting == 0) return;
            var spike = placed.GetComponent<FloorSpike>();
            if (spike != null)
            {
                spike.mode = (FloorSpike.FloorSpikeMode)setting;
                return;
            }
            var prop = placed.GetComponent<Destructible>();
            if (prop == null) return;
            prop.facingDirOverride = (FacingDirection)setting;
            prop.useFacingDirOverride = true;
        }

#if DEBUG
        // What stood on this screen's floor when it was made, for the scenarios.
        internal sealed class PlacedObject
        {
            public string Name = "";
            public Vector2 At;
            public GameObject Object = null!;

            public string Describe()
            {
                var spike = Object != null ? Object.GetComponent<FloorSpike>() : null;
                if (spike == null) return Name;
                // Spikes that a wizard sets off may differ for a moment.
                return Name + " " + spike.mode + (spike.mode == FloorSpike.FloorSpikeMode.Auto ? " " + StateOf(spike) : "");
            }
        }

        internal static FloorSpike.FloorSpikeState StateOf(FloorSpike spike) =>
            (FloorSpike.FloorSpikeState)AccessTools.Field(typeof(FloorSpike), "currentState").GetValue(spike);

        internal static readonly List<PlacedObject> Placed = new List<PlacedObject>();

        internal static void Note(GameObject placed) =>
            Placed.Add(new PlacedObject { Name = placed.name.Substring(0, placed.name.IndexOf('(')), At = placed.transform.position, Object = placed });
#endif
    }
}
