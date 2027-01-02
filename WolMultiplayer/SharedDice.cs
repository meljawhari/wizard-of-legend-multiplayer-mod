using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Random = UnityEngine.Random;

namespace WolMultiplayer
{
    // Some things on a floor roll dice when they appear, on each instance for itself: which way they
    // face, which picture they show, and more than looks: a leafy shoot that faces the other way
    // stands one tile further, and an archway may be closed by a barricade. Here the dice of each
    // such thing depend only on what it is and where it stands, so every screen gets the same.
    //
    // This is no shared seed for the whole floor: the order in which things appear does not matter,
    // and the game's own generator goes on afterwards as if nothing had been rolled.
    [ModFeature]
    internal static class SharedDice
    {
        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            var parts = new List<Action>();
            var prefix = new HarmonyMethod(typeof(SharedDice), nameof(Begin));
            var finalizer = new HarmonyMethod(typeof(SharedDice), nameof(End));
            parts.Add(() => h.Patch(AccessTools.Method(typeof(MeshGenerator), nameof(MeshGenerator.GenerateMeshes)),
                prefix: new HarmonyMethod(typeof(SharedDice), nameof(BeginMeshes)), finalizer: finalizer));
            void Share(Type script, string method) =>
                parts.Add(() => h.Patch(AccessTools.Method(script, method), prefix: prefix, finalizer: finalizer));

            Share(typeof(RandomizeXY), nameof(RandomizeXY.Awake)); // rolls in one of the two
            Share(typeof(RandomizeXY), nameof(RandomizeXY.Start));
            Share(typeof(Archway), nameof(Archway.Start));
            Share(typeof(SpawnRandomPrefab), nameof(SpawnRandomPrefab.Start)); // the torch on a pillar
            Share(typeof(SpriteRandomizer), nameof(SpriteRandomizer.Awake));
            Share(typeof(Tree), nameof(Tree.Awake));
            Share(typeof(EarthSprout), nameof(EarthSprout.Awake));
            Share(typeof(TallGrass), nameof(TallGrass.Awake));
            Share(typeof(OutfitDestructible), nameof(OutfitDestructible.Awake));
            Share(typeof(Statue), nameof(Statue.Start)); // which figure, base and floor
            Share(typeof(SpriteColorRandomizer), nameof(SpriteColorRandomizer.Awake));
            Share(typeof(RandomRotation), nameof(RandomRotation.Start));
            Share(typeof(Railing), nameof(Railing.Start)); // to the left or to the right
            Share(typeof(BarricadedDoor), nameof(BarricadedDoor.Awake)); // how its two boards hang
            Share(typeof(Candle), nameof(Candle.Awake)); // which of two flames
            Share(typeof(EarthBossCube), nameof(EarthBossCube.Start)); // how high it rises and how fast: they burst 1.6 units apart (playthrough-hard 2026-12-28_18-30-35, 317.2 s)
            Share(typeof(NpcRandomizer), nameof(NpcRandomizer.Start)); // head and clothes of the people who stand around

            var hat = new HarmonyMethod(typeof(SharedDice), nameof(BeginHat));
            foreach (var each in new[] { typeof(HeadgearItem), typeof(PotionPack) })
            {
                var worn = each;
                parts.Add(() => h.Patch(AccessTools.Method(worn, nameof(PotionPack.Activate)), prefix: hat, finalizer: finalizer));
            }
            return parts;
        }

        // They can nest: the barricade rolls while its archway does.
        private static void Begin(MonoBehaviour __instance, out object? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) return;
            // Made at one place for everybody: BeginHat has seen to it.
            if (__instance is SpriteRandomizer && __instance.GetComponent<Headgear>() != null) return;
            __state = Random.state;
            Vector3 at = __instance.transform.position;
            Random.InitState(PlaceSeed.Of(__instance.GetType().Name, at.x, at.y));
        }

        // What a relic puts on a wizard's head goes by the relic and the wizard, so somebody who joins later sees the same.
        private static void BeginHat(Item __instance, out object? __state)
        {
            __state = null;
            if (!NetManager.SessionActive || !(__instance.parentEntity is Player wizard)) return;
            __state = Random.state;
            Random.InitState(PlaceSeed.Of(__instance.ID, wizard.playerID, 0f));
        }

        // Tiles without a picture of their own (plain floor, wall, pit) get a variant here, one after the
        // other. The tiles are the same on every screen by now (TerrainSyncPatch), so the order is too.
        private static void BeginMeshes(TileGrid tileGrid, out object? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) return;
            __state = Random.state;
            Random.InitState(PlaceSeed.Of("tiles", tileGrid.RowCount, tileGrid.ColCount));
        }

        private static void End(object? __state)
        {
            if (__state != null) Random.state = (Random.State)__state;
        }
    }
}
