// Wire numbers and delivery policy of every message type, written out by hand (PLAN 2.2).
// A MsgType without a row fails: adding a message means adding its row here.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class DeliveryTests
    {
        private const bool Reliable = true, Unreliable = false;

        // name, wire number, delivery
        private static readonly (string Name, byte Id, bool Reliable)[] Table =
        {
            ("InputState", 0x01, Unreliable), ("RoomTransition", 0x02, Reliable),
            ("BiomeOrder", 0x04, Reliable), ("LayoutData", 0x05, Reliable),
            ("SpawnData", 0x06, Reliable), ("TerrainData", 0x07, Reliable),
            ("PlayerState", 0x08, Unreliable), ("PvpMode", 0x09, Reliable),
            ("PvpSkillDrop", 0x0A, Reliable), ("PvpReset", 0x0B, Reliable),
            ("SkillPickup", 0x0C, Reliable), ("PlayerConfig", 0x0D, Reliable),
            ("PvpChoice", 0x0E, Reliable), ("Ping", 0x0F, Unreliable),
            ("Pong", 0x10, Unreliable), ("EnemyState", 0x11, Unreliable),
            ("EnemyDied", 0x12, Reliable), ("EnemySpawn", 0x13, Reliable),
            ("SurvivalCleared", 0x14, Reliable), ("Hello", 0x15, Reliable),
            ("Welcome", 0x16, Reliable), ("Reject", 0x17, Reliable),
            ("LootEvent", 0x18, Reliable), ("DriveGo", 0x19, Reliable),
            ("Leave", 0x1A, Reliable), ("EntitySpawn", 0x1B, Reliable),
        };

        // Protocol v8 additions; they exist once Network/MsgType.cs does.
        private static readonly (string Name, byte Id, bool Reliable)[] V8 =
        {
            ("TutorialEvent", 0x1C, Reliable), ("PauseState", 0x1D, Reliable),
            ("DumpRequest", 0x1E, Reliable), ("ChestKind", 0x1F, Reliable),
            ("HostSettings", 0x22, Reliable), ("KeepAlive", 0x23, Reliable),
            ("BossDuel", 0x25, Reliable),
            ("PingEmote", 0x26, Reliable), ("FallenState", 0x27, Unreliable),
            ("LobbyState", 0x28, Reliable), ("HostLeft", 0x29, Reliable),
            ("WizardHit", 0x2B, Unreliable),
            ("TrapClock", 0x2C, Reliable),
            ("RunStateTaken", 0x30, Reliable), ("PlayerNotice", 0x31, Reliable), ("RelicSpent", 0x32, Reliable),
            ("SurvivalPull", 0x39, Reliable),
            ("StoreStock", 0x24, Reliable),
            ("LevelSummary", 0x2D, Reliable),
            ("ExitPortal", 0x2E, Reliable),
            ("FloorLoot", 0x2F, Reliable),
            ("ArriveTogether", 0x33, Reliable),
            ("CardShuffle", 0x34, Reliable), ("PlatinumBalance", 0x35, Reliable),
            ("CursedRelic", 0x36, Reliable), ("EvadePush", 0x37, Reliable),
            ("PropBroken", 0x38, Reliable), ("HazardRooms", 0x3A, Reliable),
            ("GrassCut", 0x3B, Reliable),
            ("AttackTouch", 0x3C, Reliable), ("TargetCaught", 0x3D, Reliable), ("MinionLasers", 0x3E, Reliable),
            ("BossLamps", 0x42, Reliable), ("HealthReturn", 0x6B, Reliable),
            ("WardShot", 0x3F, Reliable), ("AimRead", 0x5F, Reliable), ("Greeters", 0x60, Reliable), ("SwordTouch", 0x43, Reliable), ("DeadBody", 0x6A, Reliable), ("PictureSide", 0x4E, Reliable), ("ShotTarget", 0x47, Reliable), ("BroomRoam", 0x48, Reliable), ("EnemyStatus", 0x4C, Reliable),
            ("DeathCheated", 0x49, Reliable), ("RelicCount", 0x66, Reliable), ("LetOff", 0x68, Reliable), ("CastRest", 0x6D, Reliable), ("RingWay", 0x6E, Reliable), ("LastBlows", 0x67, Reliable), ("PlatFound", 0x4D, Reliable), ("StandingThings", 0x61, Reliable), ("VortexCatch", 0x4A, Reliable), ("Rebound", 0x4B, Reliable), ("ShotMet", 0x57, Reliable), ("SignatureBonus", 0x50, Reliable), ("ShotPlace", 0x51, Reliable), ("Drill", 0x52, Reliable), ("DecoyFell", 0x58, Reliable), ("Music", 0x59, Reliable), ("TrapSprung", 0x5A, Reliable), ("ArcanaRest", 0x5B, Reliable), ("HitCount", 0x5C, Reliable), ("RunRecord", 0x5D, Reliable), ("KeeperUse", 0x5E, Reliable), ("FallPlace", 0x44, Reliable), ("OutfitRefused", 0x53, Reliable), ("StunRecover", 0x54, Reliable), ("KnockWall", 0x55, Reliable), ("StruckThings", 0x56, Reliable),
            ("HubChoice", 0x40, Reliable), ("RunNumbers", 0x41, Reliable), ("RunDeeds", 0x45, Reliable), ("SecondPress", 0x69, Reliable), ("OwnTouch", 0x6C, Reliable), ("HitNumbers", 0x46, Unreliable), ("DragonFlight", 0x62, Unreliable), ("WaveWay", 0x65, Unreliable), ("WardHealth", 0x63, Reliable), ("GhostEmote", 0x64, Reliable),
        };

        private static IEnumerable<(string Name, byte Id, bool Reliable)> Expected()
        {
            return Table.Concat(V8);
        }

        [Test]
        private static void EveryMsgTypeHasItsWireNumber()
        {
            var rows = Expected().ToDictionary(r => r.Name, r => r.Id);
            foreach (MsgType t in Enum.GetValues(typeof(MsgType)))
                T.Check(rows.ContainsKey(t.ToString()), $"MsgType.{t} has no row in DeliveryTests");
            foreach (var row in rows)
            {
                bool found = Enum.TryParse(row.Key, out MsgType t);
                T.Check(found, $"MsgType.{row.Key} is missing");
                if (found) T.Equal(row.Value, (byte)t, row.Key + " wire number");
            }
        }

        // As text, because these tests are a debug build themselves.
        [Test]
        private static void ReleaseHasNoTestMessages()
        {
            string? file = null;
            for (var folder = new System.IO.DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); folder != null && file == null; folder = folder.Parent)
            {
                string path = System.IO.Path.Combine(folder.FullName, "WolMultiplayer", "Network", "MsgType.cs");
                if (System.IO.File.Exists(path)) file = path;
            }
            if (file == null) { T.Skip("needs the repository"); return; }
            bool debugOnly = false;
            int inDebug = 0;
            foreach (string line in System.IO.File.ReadLines(file))
            {
                if (line.StartsWith("#if DEBUG")) debugOnly = true;
                else if (line.StartsWith("#endif")) debugOnly = false;
                else if (debugOnly) inDebug += line.Contains("= 0x") ? 1 : 0;
                else T.Check(!line.Contains("DriveGo") && !line.Contains("AutoTest"), "in a release: " + line.Trim());
            }
            T.Equal(1, inDebug, "messages of test builds");
        }

        [Test]
        private static void DeliveryForMatchesTable()
        {
            // Looked up by signature so it may live in any linked class.
            var found = typeof(DeliveryTests).Assembly.GetTypes()
                .Select(type => type.GetMethod("DeliveryFor",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(MsgType) }, null))
                .Where(m => m != null)
                .ToList();
            T.Equal(1, found.Count, "number of static DeliveryFor(MsgType) methods");
            if (found.Count != 1) return;

            foreach (var row in Expected())
            {
                if (!Enum.TryParse(row.Name, out MsgType t)) continue; // reported by the test above
                var mode = (DeliveryMode)found[0]!.Invoke(null, new object[] { t })!;
                T.Equal(row.Reliable ? DeliveryMode.ReliableOrdered : DeliveryMode.Unreliable, mode,
                        "DeliveryFor(" + row.Name + ")");
            }
        }
    }
}
