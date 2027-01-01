using System;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The finished tiles of a generated floor: what is wall, floor or pit, and the pictures on it.
    // Decorations change both with their own dice (a pit in a hallway, a statue on a wall pillar,
    // rubble, cracks, paths). Instead of syncing each decoration, the host sends the final grid
    // and the guest takes it over. What a decoration places as an object comes with SpawnData.
    //
    // This must happen right before TileGrid.InitLayerVertices, the first of the steps that build
    // the floor (vertices, wall colliders, meshes, pits). Decorations are done by then. Later is
    // too late: the vertices would belong to the old tiles, and the floor would be invisible.
    //
    // Tiles that nothing decorated get their variant while the meshes are built (SharedDice).
    [HarmonyPatch(typeof(TileGrid), "InitLayerVertices")]
    internal static class TerrainSyncPatch
    {
        // A layer's own tile set name is mostly empty, which stands for the floor's. The property never says so,
        // and a layer with a name counts as touched for good, on one side only if the name was filled in.
        private static readonly AccessTools.FieldRef<TileLayerData, string?> OwnTileSet =
            AccessTools.FieldRefAccess<TileLayerData, string?>("_tileSetName");

        [HarmonyPrefix]
        static void Prefix(TileGrid __instance)
        {
            // Single rooms build their own small grids with the same call.
            if (!ReferenceEquals(__instance, Level.tileGrid)) return;

            if (NetManager.IsHost && SpawnSync.HostGenActive)
            {
                var floor = ReadFloor(__instance);
                byte[] data = floor.Write();
                WorldReplay.RetainTerrain(data); // the same bytes for a later joiner
                NetManager.SendMsg(MsgType.TerrainData, data);
                Plugin.Log.LogInfo($"[TerrainSync] TerrainData sent: {floor.Rows}x{floor.Cols} tiles, " +
                    $"{floor.Looks.Count} different, {data.Length} bytes");
            }
            else if (SpawnSync.ClientGenActive && NetManager.PendingTerrainData != null)
            {
                Apply(__instance, FloorTiles.Read(NetManager.ConsumePendingTerrainData()));
            }
        }

        private static FloorTiles ReadFloor(TileGrid grid)
        {
            var floor = new FloorTiles(grid.RowCount, grid.ColCount);
            var look = new TileLook();
            for (int row = 0; row < floor.Rows; row++)
                for (int col = 0; col < floor.Cols; col++)
                {
                    ReadTile(grid[row, col], look);
                    floor.Add(look);
                }
            return floor;
        }

        private static void ReadTile(Tile tile, TileLook look)
        {
            look.Clear();
            if (tile == null) return;
            look.Terrain = (byte)((int)tile.terrain + 1);
            look.Overlay = (byte)tile.overlay;
            look.Path = (sbyte)tile.path;
            look.PitOverride = (sbyte)tile.pitOverrideType;
            look.Obstacle = tile.obstacle;
            look.PathTileSet = tile.pathTileSetID ?? "";
            foreach (var kv in tile.layers)
            {
                var layer = kv.Value;
                if (layer.IsDefault()) continue;
                look.Layers.Add(new LayerLook
                {
                    Layer = (byte)Array.IndexOf(Tile.tileLayerNames, kv.Key),
                    TileSet = OwnTileSet(layer) ?? "",
                    Picture = layer.tileSetID,
                    Flags = (byte)((layer.flipX ? LayerLook.FlipX : 0) | (layer.flipY ? LayerLook.FlipY : 0)
                                   | (layer.hasDoodad ? LayerLook.HasDoodad : 0))
                });
            }
        }

        private static void Apply(TileGrid grid, FloorTiles floor)
        {
            if (floor.Rows != grid.RowCount || floor.Cols != grid.ColCount)
            {
                Plugin.Log.LogWarning($"[TerrainSync] Grid size mismatch: host {floor.Rows}x{floor.Cols} " +
                    $"vs local {grid.RowCount}x{grid.ColCount}, skipping");
                return;
            }

            int terrain = 0, pictures = 0, structure = 0, at = 0;
            var mine = new TileLook();
            foreach (var run in floor.Runs)
            {
                var look = floor.Looks[run.Look];
                for (int i = 0; i < run.Count; i++, at++)
                {
                    Tile tile = grid[at / floor.Cols, at % floor.Cols];
                    // The layout is synced, so a tile on one side only is a fault of its own.
                    if (tile == null || look.Terrain == 0)
                    {
                        if (tile != null || look.Terrain != 0) structure++;
                        continue;
                    }
                    ReadTile(tile, mine);
                    if (mine.Equals(look)) continue;
                    if (mine.Terrain != look.Terrain) terrain++;
                    else pictures++;
                    WriteTile(tile, look);
                }
            }
            Plugin.Log.LogInfo($"[TerrainSync] Applied: {terrain} tiles had another terrain, {pictures} another look, " +
                $"{structure} structural mismatches");
        }

        private static void WriteTile(Tile tile, TileLook look)
        {
            tile.terrain = (Tile.TerrainType)(look.Terrain - 1);
            tile.overlay = (Tile.OverlayType)look.Overlay;
            tile.path = (Tile.FloorType)look.Path;
            tile.pitOverrideType = (Tile.FloorType)look.PitOverride;
            tile.obstacle = look.Obstacle;
            tile.pathTileSetID = look.PathTileSet;
            tile.InitLayersDict(true);
            foreach (var from in look.Layers)
            {
                var layer = tile.layers[Tile.tileLayerNames[from.Layer]];
                layer.tileSetName = from.TileSet;
                layer.tileSetID = from.Picture;
                layer.flipX = (from.Flags & LayerLook.FlipX) != 0;
                layer.flipY = (from.Flags & LayerLook.FlipY) != 0;
                layer.hasDoodad = (from.Flags & LayerLook.HasDoodad) != 0;
            }
        }
    }
}
