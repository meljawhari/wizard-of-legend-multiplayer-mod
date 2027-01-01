using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // SpawnData records + wire codec. No Unity, BepInEx or Harmony types: the unit tests link
    // this file.

    // Parent transform reference that survives serialization: rooms and halls are
    // identical on both sides after layout replay, so an index into the tuple lists
    // plus a child path below the room root identifies any parent transform.
    public struct ParentRef
    {
        public byte Kind;       // 0 = room, 1 = hall, 2 = levelContainer, 3 = none
        public int Index;       // into GridRoomTupleList / GridHallTupleList
        public string ChildPath; // transform path below the root ("" = the root itself)
    }

    public struct EnemyRecord
    {
        public string PrefabKey;
        public float X, Y;
        public ParentRef Parent;
    }

    public struct PropRecord
    {
        // Which object it is, as its path in the game's bundle. The class that placed it does not say:
        // the same one places wooden or metal barrels, or the different pieces of a mine track.
        public string PrefabPath;
        public byte Setting;    // what was set on the object afterwards, see DecorationPrefabs
        public float X, Y;
        public ParentRef Parent;
    }

    public struct FactoryRecord
    {
        public string EnemyPrefabKey;
        public float X, Y;
        public float SpawnTimer;
        public float SpawnAreaX, SpawnAreaY;
        public float SpawnInterval;
        public int MaxSpawnCycles;
        public int EnemiesPerCycle;
    }

    public class SurvivalRoomRecord
    {
        public ParentRef Parent;
        public float X, Y;
        public int Order;
        public float BoxSizeX, BoxSizeY; // only meaningful when Order == 0
        public bool SpawnTreasureChest;
        public string TreasureChestLootID = string.Empty;
        public List<FactoryRecord> Factories = new List<FactoryRecord>();
    }

    public class SpawnData
    {
        public int TotalEnemyCount;
        public List<EnemyRecord> Enemies = new List<EnemyRecord>();
        public List<PropRecord> Props = new List<PropRecord>();
        public List<SurvivalRoomRecord> SurvivalRooms = new List<SurvivalRoomRecord>();

        public byte[] Serialize()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(TotalEnemyCount);

                w.Write(Enemies.Count);
                foreach (var e in Enemies)
                {
                    w.Write(e.PrefabKey);
                    w.Write(e.X); w.Write(e.Y);
                    WriteParent(w, e.Parent);
                }

                w.Write(Props.Count);
                foreach (var p in Props)
                {
                    w.Write(p.PrefabPath);
                    w.Write(p.Setting);
                    w.Write(p.X); w.Write(p.Y);
                    WriteParent(w, p.Parent);
                }

                w.Write(SurvivalRooms.Count);
                foreach (var s in SurvivalRooms)
                {
                    WriteParent(w, s.Parent);
                    w.Write(s.X); w.Write(s.Y);
                    w.Write(s.Order);
                    w.Write(s.BoxSizeX); w.Write(s.BoxSizeY);
                    w.Write(s.SpawnTreasureChest);
                    w.Write(s.TreasureChestLootID);
                    w.Write(s.Factories.Count);
                    foreach (var f in s.Factories)
                    {
                        w.Write(f.EnemyPrefabKey);
                        w.Write(f.X); w.Write(f.Y);
                        w.Write(f.SpawnTimer);
                        w.Write(f.SpawnAreaX); w.Write(f.SpawnAreaY);
                        w.Write(f.SpawnInterval);
                        w.Write(f.MaxSpawnCycles);
                        w.Write(f.EnemiesPerCycle);
                    }
                }

                w.Flush();
                return ms.ToArray();
            }
        }

        public static SpawnData Deserialize(byte[] data)
        {
            try { return Read(data); }
            catch (EndOfStreamException) { throw; }
            // What BinaryReader throws for a broken string.
            catch (IOException e) { throw new InvalidDataException(e.Message); }
            catch (System.FormatException e) { throw new InvalidDataException(e.Message); }
        }

        private static SpawnData Read(byte[] data)
        {
            var result = new SpawnData();
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                result.TotalEnemyCount = r.ReadInt32();

                int enemyCount = r.ReadInt32();
                if (enemyCount < 0 || enemyCount > 10000)
                    throw new InvalidDataException($"SpawnData enemy count out of range: {enemyCount}");
                for (int i = 0; i < enemyCount; i++)
                {
                    var e = new EnemyRecord();
                    e.PrefabKey = WireRead.Text(r);
                    e.X = ReadFinite(r); e.Y = ReadFinite(r);
                    e.Parent = ReadParent(r);
                    result.Enemies.Add(e);
                }

                int propCount = r.ReadInt32();
                if (propCount < 0 || propCount > 10000)
                    throw new InvalidDataException($"SpawnData prop count out of range: {propCount}");
                for (int i = 0; i < propCount; i++)
                {
                    var p = new PropRecord();
                    p.PrefabPath = WireRead.Text(r);
                    p.Setting = r.ReadByte();
                    p.X = ReadFinite(r); p.Y = ReadFinite(r);
                    p.Parent = ReadParent(r);
                    result.Props.Add(p);
                }

                int survCount = r.ReadInt32();
                if (survCount < 0 || survCount > 512)
                    throw new InvalidDataException($"SpawnData survival-room count out of range: {survCount}");
                for (int i = 0; i < survCount; i++)
                {
                    var s = new SurvivalRoomRecord();
                    s.Parent = ReadParent(r);
                    s.X = ReadFinite(r); s.Y = ReadFinite(r);
                    s.Order = r.ReadInt32();
                    s.BoxSizeX = ReadFinite(r); s.BoxSizeY = ReadFinite(r);
                    s.SpawnTreasureChest = r.ReadBoolean();
                    s.TreasureChestLootID = WireRead.Text(r);
                    int fCount = r.ReadInt32();
                    if (fCount < 0 || fCount > 512)
                        throw new InvalidDataException($"SpawnData factory count out of range: {fCount}");
                    for (int j = 0; j < fCount; j++)
                    {
                        var f = new FactoryRecord();
                        f.EnemyPrefabKey = WireRead.Text(r);
                        f.X = ReadFinite(r); f.Y = ReadFinite(r);
                        f.SpawnTimer = ReadFinite(r);
                        f.SpawnAreaX = ReadFinite(r); f.SpawnAreaY = ReadFinite(r);
                        f.SpawnInterval = ReadFinite(r);
                        f.MaxSpawnCycles = r.ReadInt32();
                        f.EnemiesPerCycle = r.ReadInt32();
                        s.Factories.Add(f);
                    }
                    result.SurvivalRooms.Add(s);
                }
            }
            return result;
        }

        private static float ReadFinite(BinaryReader r)
        {
            float v = r.ReadSingle();
            if (float.IsNaN(v) || float.IsInfinity(v))
                throw new InvalidDataException("SpawnData number is not finite");
            return v;
        }

        public static void WriteParent(BinaryWriter w, ParentRef p)
        {
            w.Write(p.Kind);
            w.Write(p.Index);
            w.Write(p.ChildPath ?? string.Empty);
        }

        public static ParentRef ReadParent(BinaryReader r)
        {
            var p = new ParentRef();
            p.Kind      = r.ReadByte();
            p.Index     = r.ReadInt32();
            p.ChildPath = WireRead.Text(r);
            return p;
        }
    }
}
