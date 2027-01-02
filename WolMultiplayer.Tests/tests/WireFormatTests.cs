// One example of every message as bytes, for all wire formats at once.
//   - The bytes are fixed per protocol number: whoever changes a format has to come here.
//   - What is read and written again gives the same bytes, so no field is lost.
//   - Cut anywhere, or with a byte too many, it is refused.
//   - A new MsgType without an example or a reason fails.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WireFormatTests
    {
        internal sealed class Example
        {
            public MsgType Type;
            public string Name = "";
            public byte[] Data = new byte[0];
            public Func<byte[], byte[]> Again = null!; // read and write
            public bool MoreIsFine; // the reader does not look behind the message
        }

        private static byte[] Written(Action<BinaryWriter> write)
        {
            var ms = new MemoryStream();
            write(new BinaryWriter(ms));
            return ms.ToArray();
        }

        // Two packages changed the same row, and the merge that keeps both sides left three of each: which one is right was not to be seen.
        [Test]
        private static void EachMessageHasOneRowInTheTable()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var rows = File.ReadAllLines(Path.Combine(root, "docs/PROGRESS.md"))
                .Select(l => System.Text.RegularExpressions.Regex.Match(l, @"^\| (0x[0-9A-F]{2}) \| \w+ \|")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
            T.Check(rows.Count > 80, "the table is there");
            T.Equal("", string.Join(" ", rows.GroupBy(r => r).Where(g => g.Count() > 1).Select(g => g.Key)), "docs/PROGRESS.md, Message protocol: rows that are there twice, make them one");
        }

        // Every field has a value that is not its default, and no two neighbours of the same size have the same one.
        internal static List<Example> Examples()
        {
            var all = new List<Example>();
            void Add(MsgType type, string name, byte[] data, Func<byte[], byte[]> again, bool moreIsFine = false) =>
                all.Add(new Example { Type = type, Name = name, Data = data, Again = again, MoreIsFine = moreIsFine });

            Add(MsgType.Hello, "Hello", new HelloMsg
            {
                ModVersion = "1.2.0", Password = "pw", TargetKind = JoinKind.SteamHost, JoinSecret = "sec", SessionToken = 0x1122334455667788, GameVersion = "V1.23.4a",
            }.Serialize(Handshake.Protocol), d => HelloMsg.Deserialize(d).Serialize(HelloMsg.ReadProtocol(d)));

            var input = new InputState { Slot = 2, Seq = 777, MoveVector = new UnityEngine.Vector2(0.5f, -0.25f), AimVector = new UnityEngine.Vector2(-0.75f, 0.125f),
                Options = (AimOptions)3, MouseDistance = 1.5f, Casts = 2, Beside = 0xA1, Pulls = 5, Faces = 2, Blow = 0x4567, Shot = 3, ShotMore = 0x52, ShotWay = new UnityEngine.Vector2(0f, -1f), Hand = 0xC5A3, Cut = 0x45, Looks = 4, StopWay = new UnityEngine.Vector2(0f, -1f) };
            input.HeldButtons = InputState.ToSet(0x05);
            input.PressedButtons = InputState.ToSet(0x04);
            input.ReleasedButtons = InputState.ToSet(0x02);
            Add(MsgType.InputState, "InputState", new InputStreams().Pack(0, input, false), d =>
            {
                // Pack writes the presses of its own input behind it, so they are the only ones.
                var edges = new InputStreams().Take(d, 2, out var back);
                back.Casts = edges![0].Casts;
                back.Beside = edges[0].Beside;
                back.Pulls = edges[0].Pulls;
                back.Faces = edges[0].Faces;
                back.Blow = edges[0].Blow;
                return new InputStreams().Pack(0, back, false);
            });

            var row = new PlayerRow
            {
                Slot = 1, X = 1.5f, Y = -2.5f, Heading = 77, Hp = 480, Shield = 60, Dead = false, Held = true, Free = true, Casting = 4, Moves = 2, Faces = 3, MoveX = 0.5f, MoveY = -1f,
                Applied = 0x1234, Charge = 0.25f, Charged = true, Uses = true, Met = 0x2345, MetStunned = 0x80000001, MetByButton = 0x200000000100, Shot = 0x3456,
            };
            byte[] charges = { 255, 2, 255, 0, 255, 9 };
            var falls = row;
            falls.Falling = true;
            falls.FallCut = new CutCast { Cast = new CastId { Skill = 3, Press = 0x4567, Number = 2 }, Made = 5, Held = 6, HeldX = 4.5f, HeldY = -5f, Fired = true, Met = 0x5678, Begun = 0x5432, X = 2.5f, Y = -3f };
            var lies = falls;
            lies.Falling = false;
            lies.Dead = true;
            var pulled = falls;
            pulled.Falling = false;
            pulled.Pulled = true;
            foreach (var one in new[] { row, falls, pulled, lies })
                Add(MsgType.PlayerState, one.Falling ? "PlayerState, falling" : one.Pulled ? "PlayerState, pulled" : one.Dead ? "PlayerState, dead" : "PlayerState", Written(w => { w.Write((ushort)513); w.Write((byte)1); PlayerStateWire.Write(w, one, charges); }), d => Written(w =>
                {
                    var r = new BinaryReader(new MemoryStream(d));
                    int wizards = PlayerStateWire.ReadCount(r, 4);
                    w.Write(BitConverter.ToUInt16(d, 0));
                    w.Write((byte)wizards);
                    var counts = new byte[SkillCharges.Slots];
                    var back = PlayerStateWire.Read(r, counts);
                    PlayerStateWire.Write(w, back, counts);
                }), moreIsFine: true);

            var config = new PlayerConfig { Slot = 3, Outfit = "Hope", OutfitUpgraded = true, OutfitAltered = true, Relic = "Boots", DisplayName = "Ann", Powers = "Hope+", Number = 7, Dragons = 9 };
            config.Arcana[0] = new RunArcana { Id = "Dash", Signature = true };
            config.Arcana[5] = new RunArcana { Id = "Ice", Upgraded = true };
            config.Stock = new RunArcana { Id = "Air", Signature = true, Upgraded = true };
            Add(MsgType.PlayerConfig, "PlayerConfig", config.Serialize(), d => PlayerConfig.Parse(d).Serialize());

            Add(MsgType.OutfitRefused, "OutfitRefused", new OutfitRefused { Outfit = "Hope", Alteration = true }.Write(), d => OutfitRefused.Read(d).Write());

            Add(MsgType.LayoutData, "LayoutData", LayoutSerializer.Serialize(new List<LayoutRecord>
            {
                new LayoutRecord { Name = "Start", RowOffset = -3, ColOffset = 7, IsRoom = true },
                new LayoutRecord { Name = "Hall", RowOffset = 4, ColOffset = -8, Direction = 8 },
            }), d => LayoutSerializer.Serialize(LayoutSerializer.Deserialize(d)), moreIsFine: true);

            var spawn = new SpawnData { TotalEnemyCount = 9 };
            spawn.Enemies.Add(new EnemyRecord { PrefabKey = "Ghoul", X = 1f, Y = 2f, Parent = new ParentRef { Kind = 1, Index = 5, ChildPath = "a/b" } });
            spawn.Props.Add(new PropRecord { PrefabPath = "Pot", Setting = 3, X = 4f, Y = 5f, Parent = new ParentRef { Kind = 2, Index = 6, ChildPath = "" } });
            var fight = new SurvivalRoomRecord { X = 6f, Y = 7f, Order = 1, BoxSizeX = 8f, BoxSizeY = 9f, SpawnTreasureChest = true, TreasureChestLootID = "L",
                Parent = new ParentRef { Kind = 3, Index = 7, ChildPath = "c" } };
            fight.Factories.Add(new FactoryRecord { EnemyPrefabKey = "Blob", X = 1.5f, Y = 2.5f, SpawnTimer = 3.5f, SpawnAreaX = 4.5f, SpawnAreaY = 5.5f,
                SpawnInterval = 6.5f, MaxSpawnCycles = 2, EnemiesPerCycle = 3 });
            spawn.SurvivalRooms.Add(fight);
            Add(MsgType.SpawnData, "SpawnData", spawn.Serialize(), d => SpawnData.Deserialize(d).Serialize(), moreIsFine: true);

            var floor = new FloorTiles(2, 2);
            var tile = new TileLook { Terrain = 2, Overlay = 3, Path = -1, PitOverride = 4, Obstacle = true, PathTileSet = "dirt" };
            tile.Layers.Add(new LayerLook { Layer = 5, TileSet = "Air", Picture = 300, Flags = 6 });
            floor.Add(tile); floor.Add(tile); floor.Add(new TileLook()); floor.Add(tile);
            Add(MsgType.TerrainData, "TerrainData", floor.Write(), d => FloorTiles.Read(d).Write());

            var enemies = new List<EnemyStateEntry>
            {
                new EnemyStateEntry { Id = 0x4001, X = 1.5f, Y = -2.5f, Facing = 3, Hp = 200, MaxHp = 300, Shield = 700, MaxShield = 900, StateSeq = 4, LastedMs = 600, Shots = 2, AgeMs = 20, Ultimate = true,
                    Choice = true, ArmorOff = true, Target = 2, State = "Dash", HasGoal = true, GoalX = 5f, GoalY = -6f, GoalNumber = 7, GoalHeading = 8 },
                new EnemyStateEntry { Id = 0x4002, State = "Dash", AgeMs = EnemyWire.OldState, Target = EnemyWire.NoTarget },
            };
            Add(MsgType.EnemyDied, "EnemyDied, by a wizard", new EnemyDeath { Id = 0x4001, Killed = true, LetOff = true, Element = 3, Killer = 3, Arcana = "Bolt" }.Write(),
                d => EnemyDeath.Read(d).Write());
            Add(MsgType.EnemyDied, "EnemyDied, attacking", new EnemyDeath { Id = 0x4001, Killed = true, Attack = 5, AttackMs = 0x0102, AttackSteps = 6, AttackNotes = 7 }.Write(), d => EnemyDeath.Read(d).Write());
            Add(MsgType.EnemyDied, "EnemyDied, by nobody", new EnemyDeath { Id = 0x0102, Vanished = true, Struck = true, Heading = 9 }.Write(), d => EnemyDeath.Read(d).Write());
            Add(MsgType.EnemyDied, "EnemyDied, in a dash", new EnemyDeath { Id = 0x4001, Killed = true, Placed = true, X = 1f, Y = 2f, SpeedX = 2.58f, SpeedY = -5.16f, Killer = 1, Arcana = "Bolt", Before = enemies[0] }.Write(),
                d => EnemyDeath.Read(d).Write());
            Add(MsgType.EnemyState, "EnemyState", EnemyWire.WithTime(EnemyWire.WriteState(0x0102, enemies)[0], 0x0A0B), d =>
            {
                var back = new List<EnemyStateEntry>();
                ushort tick = EnemyWire.ReadState(d, back, out ushort ms);
                return EnemyWire.WithTime(EnemyWire.WriteState(tick, back).FirstOrDefault() ?? new byte[0], ms);
            }, moreIsFine: true);
            Add(MsgType.EnemySpawn, "EnemySpawn", EnemyWire.WriteSpawn(0x4003, "Ghoul", 1f, 2f, new ParentRef { Kind = 1, Index = 2, ChildPath = "x" }, true), d =>
            {
                EnemyWire.ReadSpawn(d, out int id, out string key, out float x, out float y, out var parent, out bool card, out var thrown);
                return EnemyWire.WriteSpawn(id, key, x, y, parent, card, thrown);
            }, moreIsFine: true);
            Add(MsgType.EnemySpawn, "EnemySpawn, a part", EnemyWire.WriteSpawn(0x4003, "Blob", 1f, 2f, new ParentRef { Kind = EnemyWire.PartOf, Index = 2, ChildPath = "" }, false,
                new EnemyWire.Throw { FromX = 3f, FromY = -4f, Height = 2f }), d =>
            {
                EnemyWire.ReadSpawn(d, out int id, out string key, out float x, out float y, out var parent, out bool card, out var thrown);
                return EnemyWire.WriteSpawn(id, key, x, y, parent, card, thrown);
            }, moreIsFine: true);
            var placed = new ParentRef { Kind = 4, Index = -1, ChildPath = "" };
            Add(MsgType.EnemySpawn, "EnemySpawn, with its state", EnemyWire.WithState(EnemyWire.WriteSpawn(enemies[0].Id, "FinalBoss", 1f, 2f, placed, false), 0x0102, enemies[0]), d =>
            {
                EnemyWire.ReadSpawn(d, out int id, out string key, out float x, out float y, out var parent, out bool card, out _, out var state, out ushort tick);
                byte[] spawn = EnemyWire.WriteSpawn(id, key, x, y, parent, card);
                return state is EnemyStateEntry its ? EnemyWire.WithState(spawn, tick, its) : spawn;
            }, moreIsFine: true);
            Add(MsgType.EnemySpawn, "EnemySpawn, with its health", EnemyWire.WithHealth(EnemyWire.WriteSpawn(0x4003, "Rogue", 1f, 2f, new ParentRef { Kind = 1, Index = 2, ChildPath = "x" }, false), 300, 5), d =>
            {
                EnemyWire.ReadSpawn(d, out int id, out string key, out float x, out float y, out var parent, out bool card, out _, out _, out _, out _, out int max, out int hp);
                byte[] spawn = EnemyWire.WriteSpawn(id, key, x, y, parent, card);
                return max > 0 ? EnemyWire.WithHealth(spawn, max, hp) : spawn;
            }, moreIsFine: true);
            Add(MsgType.EntitySpawn, "EntitySpawn", new MinionSpawn { Id = 0x4004, SummonerId = 0x4005, Prefab = "Seeker", X = 3f, Y = -4f, Hp = -5, Signature = true }.Write(),
                d => MinionSpawn.Read(d).Write());
            Add(MsgType.SkillPickup, "SkillPickup", new SkillTaken { Slot = 2, Skill = "Dash", Empowered = true }.Write(), d => SkillTaken.Read(d).Write());
            Add(MsgType.PvpSkillDrop, "PvpSkillDrop", new ArenaDrop { X = 3f, Y = -4f, Skill = "DashNew", TimesOut = true, FromX = 1f, FromY = 2f, Hops = true, Portal = true }.Write(), d => ArenaDrop.Read(d).Write());
            Add(MsgType.SurvivalPull, "SurvivalPull", new RoomPull { Slot = 3, X = 3f, Y = -4f, Number = 6, Faces = 4, Blow = 65001, FromX = 1.5f, FromY = -2.5f }.Write(), d => RoomPull.Read(d, 4).Write());
            Add(MsgType.FallPlace, "FallPlace", new RoomPull { Slot = 2, X = -3f, Y = 4f }.Write(), d => RoomPull.Read(d, 4).Write());
            Add(MsgType.ExitPortal, "ExitPortal", new PortalTaken { X = 3f, Y = -4f }.Write(), d => PortalTaken.Read(d).Write());
            Add(MsgType.TrapSprung, "TrapSprung", TrapSprungWire.Write(new SprungMessage { Earlier = true, Traps = {
                    new Sprung { Kind = SprungKind.Spikes, X = 3f, Y = -4f } } }), d => TrapSprungWire.Write(TrapSprungWire.Read(d)));
            Add(MsgType.StruckThings, "StruckThings", StruckWire.Write(new StruckMessage { NewFloor = true, Earlier = true, Things = {
                    new Struck { Kind = StruckKind.Chest, State = 3, X = 3f, Y = -4f }, new Struck { Kind = StruckKind.Candle, State = 1, X = -1f },
                    new Struck { Kind = StruckKind.Leaves, State = StruckWire.Leaves(1, true, 2), X = 1f }, new Struck { Kind = StruckKind.Blow, State = StruckWire.Blow(true, 1), Look = 12, X = 1f } } }),
                d => StruckWire.Write(StruckWire.Read(d)));
            Add(MsgType.ShotMet, "ShotMet", ShotMetWire.Write(new ShotMet { Kind = ShotMetKind.Negated, Flight = 0x01020304, X = 3f, Y = -4f, BladeX = 1.5f, BladeY = -2f }), d => ShotMetWire.Write(ShotMetWire.Read(d)));
            Add(MsgType.ShotMet, "ShotMet, thrown back", ShotMetWire.Write(new ShotMet { Kind = ShotMetKind.Reflected, Flight = 5, X = 3f, Y = -4f, Way = 9, Wizard = 2 }),
                d => ShotMetWire.Write(ShotMetWire.Read(d)));
            Add(MsgType.ShotMet, "ShotMet, a shield", ShotMetWire.Write(new ShotMet { Kind = ShotMetKind.ShieldBreaks, Wizard = ShotMet.Enemy, EnemyId = 0x4001, BackSec = 1.5f }),
                d => ShotMetWire.Write(ShotMetWire.Read(d)));
            Add(MsgType.ShotMet, "ShotMet, a wave", ShotMetWire.Write(new ShotMet { Kind = ShotMetKind.WaveTaken, Flight = 5, X = 3f, Y = -4f, Step = 6 }),
                d => ShotMetWire.Write(ShotMetWire.Read(d)));
            Add(MsgType.HazardRooms, "HazardRooms", HazardRoomWire.Write(new List<TrapGroup> { new TrapGroup { Room = 0x0102, Index = 3, Rounds = 0x0201 } }),
                d => HazardRoomWire.Write(HazardRoomWire.Read(d)));
            Add(MsgType.AttackTouch, "AttackTouch", AttackTouchWire.Write(new AttackTouch { Slot = 1, X = 3f, Y = -4f, Skill = "Fan", Arrow = 5, Number = 0x0102, Owner = 0x0304, State = 9 }),
                d => AttackTouchWire.Write(AttackTouchWire.Read(d)));
            Add(MsgType.TargetCaught, "TargetCaught", TargetCaughtWire.Write(new TargetCaught { Caster = 1, By = Catcher.Ball, Target = TargetCaught.Enemy, EnemyId = 0x4001, X = 3f, Y = -4f }),
                d => TargetCaughtWire.Write(TargetCaughtWire.Read(d)));
            Add(MsgType.TargetCaught, "TargetCaught, pillar", TargetCaughtWire.Write(new TargetCaught { Caster = 1, By = Catcher.ChaosPillar, Target = TargetCaught.Enemy, EnemyId = 0x4001, X = 3f, Y = -4f, Thing = 0x01020304 }),
                d => TargetCaughtWire.Write(TargetCaughtWire.Read(d)));
            Add(MsgType.TargetCaught, "TargetCaught, circle", TargetCaughtWire.Write(new TargetCaught { Caster = 1, By = Catcher.ChaosCircle, Target = TargetCaught.Enemy, EnemyId = 0x4001, X = 3f, Y = -4f, Thing = 0x01020304 }),
                d => TargetCaughtWire.Write(TargetCaughtWire.Read(d)));
            Add(MsgType.TargetCaught, "TargetCaught, lunge", TargetCaughtWire.Write(new TargetCaught { Caster = 1, By = Catcher.FreezingLunge, Target = TargetCaught.Enemy, EnemyId = 0x4001, X = 2f, Y = -4f, Cast = new CastId { Skill = 2, Press = 0x0506, Number = 7 }, Thing = 3 }),
                d => TargetCaughtWire.Write(TargetCaughtWire.Read(d)));
            Add(MsgType.TargetCaught, "TargetCaught, scales", TargetCaughtWire.Write(new TargetCaught { Caster = 1, By = Catcher.ScalesHelp, Target = 2, X = 3f, Y = -4f, Thing = 0x01020304, Rests = 0x24, RestOf = new ushort[] { 0, 0, 0x0207, 0, 0, 0x0309 } }),
                d => TargetCaughtWire.Write(TargetCaughtWire.Read(d)));
            Add(MsgType.TargetCaught, "TargetCaught, spike", TargetCaughtWire.Write(new TargetCaught { Caster = 1, By = Catcher.IonSpike, Target = TargetCaught.Enemy, EnemyId = 0x4001, X = 3f, Y = -4f, Thing = 0x01020304 }),
                d => TargetCaughtWire.Write(TargetCaughtWire.Read(d)));
            Add(MsgType.HitNumbers, "HitNumbers", HitNumbersWire.Write(0x0102, new List<HitNumber>
                {
                    new HitNumber { Target = 0x4001, Damage = 300, Color = NumberColor.Boosted, Shielded = true, Critical = true, Icon = 1, Size = 7 },
                    new HitNumber { Target = HitNumber.OfWizard(2), Guard = true, Color = NumberColor.Grey, FromLeft = true }
                }, new List<HitLook> { new HitLook { Enemy = 0x4001, Element = 3, Critical = true, FromStatus = true, Spark = SparkSize.Medium, From = 33, X = 0x0102, Y = -2 } }),
                d => { var hits = HitNumbersWire.Read(d, out ushort number, out var looks); return HitNumbersWire.Write(number, hits, looks); });
            Add(MsgType.HitNumbers, "HitNumbers, with a fire", HitNumbersWire.Write(0x0102, new List<HitNumber>(), new List<HitLook> { new HitLook { Enemy = 0x4001, Element = 3, Burst = BlowBurst.Of(BlowBurst.FireArc, 1f, -2f, 0x03040506, 2) } }),
                d => { var hits = HitNumbersWire.Read(d, out ushort number, out var looks); return HitNumbersWire.Write(number, hits, looks); });
            Add(MsgType.DragonFlight, "DragonFlight", DragonFlightWire.Write(new List<DragonPlace> { new DragonPlace { Caster = 3, Cast = 4, Number = 5, AgeMs = 0x0102, X = 1f, Y = -2f, Way = 6, CriedMs = 0x0708 } }),
                d => DragonFlightWire.Write(DragonFlightWire.Read(d)));
            Add(MsgType.DragonFlight, "DragonFlight, burst", DragonFlightWire.WriteEnd(new DragonEnd { Caster = 3, Cast = 4, Number = 5, At = new[] { 1f, -2f, 3f, 0.5f } }),
                d => DragonFlightWire.WriteEnd(DragonFlightWire.ReadEnd(d)));
            Add(MsgType.WaveWay, "WaveWay", WaveWayWire.Write(new WavePlace { Number = 0x01020304, Step = 0x0506, X = 1f, Y = -2f, Way = 6, Pace = 7 }), d => WaveWayWire.Write(WaveWayWire.Read(d)));
            Add(MsgType.PictureSide, "PictureSide", PictureSideWire.Write(new PictureSide { Enemy = 0x4001, State = 9, Number = 63, Side = PictureSides.Left, Name = 0x7A }),
                d => PictureSideWire.Write(PictureSideWire.Read(d)));
            Add(MsgType.DeadBody, "DeadBody", new DeadBody { Id = 0x4001, X = 1f, Y = -2f, SpeedX = 2.56f, SpeedY = -0.01f }.Write(), d => DeadBody.Read(d).Write());
            Add(MsgType.SwordTouch, "SwordTouch", SwordTouchWire.Write(new SwordTouch { Caster = 1, Index = 6, Target = SwordTouch.Enemy, EnemyId = 0x4001, X = 1.5f, Y = -2f }),
                d => SwordTouchWire.Write(SwordTouchWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.OrbBursts, By = ShotPlace.Boss, Number = 7, X = 1.5f, Y = -2f, AtWall = true, State = 2 }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a sword", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.SwordGoesOff, By = 1, Number = 2, Enemy = 0x4001, X = 1.5f, Y = -2f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a lance", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.LanceBursts, By = ShotPlace.Boss, Enemy = 0x4001, X = 1.5f, Y = -2f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of an aim", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.EnemyAims, By = ShotPlace.Boss, Number = 4, Enemy = 0x4001, State = 9, X = 1.5f, Y = -2f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of an aim at nobody", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.EnemyAimsAtNobody, By = ShotPlace.Boss, Number = 4, Enemy = 0x4001, State = 9, X = 1.5f, Y = -2f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a boss's aim", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.BossAims, By = 2, Number = 4, Enemy = 0x4001, State = 9, Heading = 3, X = 1.5f, Y = -2f, DirX = 3f, DirY = -4f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a stream", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.StreamGoesOn, By = ShotPlace.Boss, Enemy = 0x4001, X = 1.5f, Y = -2f, DirX = -0.6f, DirY = 0.8f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a turret's ball", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.TurretShoots, By = ShotPlace.Boss, Enemy = 0x4001, X = 0.6f, Y = -0.8f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a dragon", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.DragonDrops, By = 1, Number = 2, Enemy = 0x4001, X = 1.5f, Y = -2f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a dummy", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.DummyGoesHome, By = ShotPlace.Boss, Enemy = 0x4001, X = 1.5f, Y = -2f, DirX = 40f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of an aura", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.AuraStrikes, By = 1, Number = 2, Enemy = 0x4001, X = 0.5f, Y = -0.25f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a mimic", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.MimicShakes, By = ShotPlace.Boss, Enemy = 0x4001 }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a caltrop", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.CaltropLands, By = ShotPlace.Boss, Number = 6, Enemy = 0x4001, State = 9, X = 1.5f, Y = -2f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.ShotPlace, "ShotPlace of a leap", ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.SeekerLeaps, By = ShotPlace.Boss, X = 1.5f, Y = -2f, DirX = 2f, DirY = 1f }),
                d => ShotPlaceWire.Write(ShotPlaceWire.Read(d)));
            Add(MsgType.Drill, "Drill", DrillWire.Write(new List<DrillNews> { new DrillNews { Drill = 0x01020304, Ends = true, X = 1.5f, Y = -2f } }), d => DrillWire.Write(DrillWire.Read(d)));
            Add(MsgType.ShotTarget, "ShotTarget", ShotTargetWire.Write(new ShotTarget { Caster = 1, Kind = ShotTarget.Missile, Index = 5, Target = ShotTarget.Enemy, EnemyId = 0x4001 }),
                d => ShotTargetWire.Write(ShotTargetWire.Read(d)));
            Add(MsgType.ShotTarget, "ShotTarget of a knight that is over", ShotTargetWire.Write(new ShotTarget { Caster = 3, Kind = ShotTarget.KnightOver, Index = 4, Round = 11 }),
                d => ShotTargetWire.Write(ShotTargetWire.Read(d)));
            Add(MsgType.ShotTarget, "ShotTarget of a knight's side", ShotTargetWire.Write(new ShotTarget { Caster = 3, Kind = ShotTarget.KnightSide, Index = 4, Round = 6, Target = 2 }),
                d => ShotTargetWire.Write(ShotTargetWire.Read(d)));
            Add(MsgType.ShotTarget, "ShotTarget of a dragon", ShotTargetWire.Write(new ShotTarget { Caster = 2, Kind = ShotTarget.Dragon, Index = 200, Round = 1, Target = ShotTarget.Enemy, EnemyId = 0x4001 }),
                d => ShotTargetWire.Write(ShotTargetWire.Read(d)));
            Add(MsgType.ShotTarget, "ShotTarget of an orb that finds nobody", ShotTargetWire.Write(new ShotTarget { Caster = 1, Kind = ShotTarget.Orb, Index = 2, Cast = 7, Round = 2, Target = ShotTarget.Nobody, X = 5.09f, Y = 11.35f, Way = 64 }),
                d => ShotTargetWire.Write(ShotTargetWire.Read(d)));
            Add(MsgType.ShotTarget, "ShotTarget of a mage", ShotTargetWire.Write(new ShotTarget { Caster = 1, Kind = ShotTarget.Mage, Index = 1, Cast = 7, Target = 1, X = -4.25f, Y = 39.5f, Way = 200 }),
                d => ShotTargetWire.Write(ShotTargetWire.Read(d)));
            Add(MsgType.ShotTarget, "ShotTarget of a wave", ShotTargetWire.Write(new ShotTarget { Caster = 6, Kind = ShotTarget.WaveHunts, Index = 200, Round = 12, Target = 2, EnemyId = 0x4001 }),
                d => ShotTargetWire.Write(ShotTargetWire.Read(d)));
            Add(MsgType.Rebound, "Rebound", ReboundWire.Write(new Rebound { Flight = 0x01020304, Nth = 2, Target = Rebound.Enemy, EnemyId = 0x4001, X = 1.5f, Y = -2f, Way = 7 }),
                d => ReboundWire.Write(ReboundWire.Read(d)));
            Add(MsgType.KnockWall, "KnockWall that was struck", KnockWallWire.Write(new KnockWall { What = WallEvent.Struck, Enemy = 0x4001, Number = 4, Age = 1f, SincePunch = 0.5f, X = 1.5f, Y = -2f, DirX = -0.6f, DirY = 0.8f, Category = "Player1", Damage = 12, Force = 100f }),
                d => KnockWallWire.Write(KnockWallWire.Read(d)));
            Add(MsgType.KnockWall, "KnockWall that met somebody", KnockWallWire.Write(new KnockWall { What = WallEvent.Met, Enemy = 0x4001, Number = 4, Age = 1f, SincePunch = 0.5f, X = 1.5f, Y = -2f, DirX = -0.6f, DirY = 0.8f }),
                d => KnockWallWire.Write(KnockWallWire.Read(d)));
            Add(MsgType.KnockWall, "KnockWall that bursts", KnockWallWire.Write(new KnockWall { What = WallEvent.Bursts, Enemy = 0x4001, Number = 4, Age = 1.5f, X = 1.5f, Y = -2f }),
                d => KnockWallWire.Write(KnockWallWire.Read(d)));
            Add(MsgType.KnockWall, "KnockWall that breaks", KnockWallWire.Write(new KnockWall { What = WallEvent.Broken, Enemy = 0x4001, Number = 4, Age = 1.5f, X = 1.5f, Y = -2f, Dust = true }),
                d => KnockWallWire.Write(KnockWallWire.Read(d)));
            Add(MsgType.KnockWall, "KnockWall on its way", KnockWallWire.Write(new KnockWall { What = WallEvent.Course, Enemy = 0x4001, Number = 4, Age = 1f, SincePunch = 0.5f, X = 1.5f, Y = -2f, DirX = -0.6f, DirY = 0.8f }),
                d => KnockWallWire.Write(KnockWallWire.Read(d)));
            Add(MsgType.DecoyFell, "DecoyFell", DecoyFellWire.Write(new DecoyFell { Owner = 1, X = 1.5f, Y = -2f, Struck = true, FromX = 2f, FromY = 3f, Blows = new Blows { HasNumber = true, Number = new HitNumber { Damage = 20, Color = NumberColor.Boosted, Critical = true, Size = 9 }, Looks = new List<ushort> { 0x123C } } }), d => DecoyFellWire.Write(DecoyFellWire.Read(d)));
            Add(MsgType.DecoyFell, "DecoyFell that bursts", DecoyFellWire.Write(new DecoyFell { Owner = 1, X = 1.5f, Y = -2f, Struck = true, FromX = 2f, FromY = 3f, Bursts = true, BurstsIn = 0.125f }), d => DecoyFellWire.Write(DecoyFellWire.Read(d)));
            Add(MsgType.WardHealth, "WardHealth", WardHealthWire.Write(new WardLeft { Owner = 1, X = 1.5f, Y = -2f, Number = 7, Health = 300, Blows = new Blows { HasNumber = true, Number = new HitNumber { Damage = 20, Color = NumberColor.Boosted, Critical = true, Size = 9 }, Looks = new List<ushort> { 0x123C } } }), d => WardHealthWire.Write(WardHealthWire.Read(d)));
            Add(MsgType.StunRecover, "StunRecover", StunRecoverWire.Write(new StunRecover { Enemy = 0x4001, X = 1.5f, Y = -2f }), d => StunRecoverWire.Write(StunRecoverWire.Read(d)));
            Add(MsgType.StunRecover, "StunRecover of ice", StunRecoverWire.Write(new StunRecover { Enemy = 0x4001, Ice = true, State = 7, StoodMs = 33 }), d => StunRecoverWire.Write(StunRecoverWire.Read(d)));
            Add(MsgType.BroomRoam, "BroomRoam", BroomRoamWire.Write(new BroomRoam { Broom = 7, X = 1.5f, Y = -2f, Seed = 42, WayX = 1f }),
                d => BroomRoamWire.Write(BroomRoamWire.Read(d)));
            Add(MsgType.DeathCheated, "DeathCheated", SlotNewsWire.WriteDeath(2, true),
                d => SlotNewsWire.WriteDeath(SlotNewsWire.ReadDeath(d, out bool crown), crown));
            Add(MsgType.PlatFound, "PlatFound", SlotNewsWire.Write(1), d => SlotNewsWire.Write(SlotNewsWire.Read(d)));
            Add(MsgType.SignatureBonus, "SignatureBonus", new SignatureBonus { Slot = 2, Relic = 1, Bonus = 0.125f }.Write(), d => SignatureBonus.Read(d).Write());
            Add(MsgType.CastRest, "CastRest", new CastRest { Slot = 2, Cast = new CastId { Skill = 3, Press = 40000, Number = 2 }, WentOff = true }.Write(), d => CastRest.Read(d).Write());
            Add(MsgType.RingWay, "RingWay", RingWayWire.Write(2, 200), d => { byte way = RingWayWire.Read(d, out int slot); return RingWayWire.Write(slot, way); });
            Add(MsgType.LetOff, "LetOff", new LetOff { Enemy = 0x4001, State = 7, Part = 2, X = 1f, Y = -2f, At = 0x0506 }.Write(), d => LetOff.Read(d).Write());
            Add(MsgType.LastBlows, "LastBlows", LastBlows.Write(new ushort[] { 0, 7, 65535, 256 }), d => LastBlows.Write(LastBlows.Read(d, 4)));
            Add(MsgType.RelicCount, "RelicCount", new RelicCount { Slot = 2, Relic = "HalfGlass", Memory = "17" }.Write(), d => RelicCount.Read(d).Write());
            Add(MsgType.EnemyStatus, "EnemyStatus", EnemyStatusWire.Write(new EnemyStatus { Enemy = 0x4001, Kind = StatusKind.Burn, Level = 3, By = 1, Category = "Player1" }),
                d => EnemyStatusWire.Write(EnemyStatusWire.Read(d)));
            Add(MsgType.EnemyStatus, "EnemyStatus, a root", EnemyStatusWire.Write(new EnemyStatus { Enemy = 2, Kind = StatusKind.Root, Level = 1, By = EnemyStatus.NoWizard, Category = "Enemy", RootSec = 1.5f }),
                d => EnemyStatusWire.Write(EnemyStatusWire.Read(d)));
            Add(MsgType.EnemyStatus, "EnemyStatus, runs on a wizard", EnemyStatusWire.Write(new EnemyStatus { Enemy = 3, OnWizard = true, Kind = StatusKind.Poison, Level = 2, By = EnemyStatus.NoWizard, Category = "Enemy", Runs = true, Ticks = 4, Sec = 0.5f }),
                d => EnemyStatusWire.Write(EnemyStatusWire.Read(d)));
            Add(MsgType.EnemyStatus, "EnemyStatus, burns on", EnemyStatusWire.Write(new EnemyStatus { Enemy = 0x4001, Kind = StatusKind.Burn, Again = true, Level = 3, By = 1, Category = "Player1" }),
                d => EnemyStatusWire.Write(EnemyStatusWire.Read(d)));
            Add(MsgType.EnemyStatus, "EnemyStatus, a tendril's hold on a wizard", EnemyStatusWire.Write(new EnemyStatus { Enemy = 1, OnWizard = true, Kind = StatusKind.Tendril, Level = 3, By = 0, Category = "Player0" }),
                d => EnemyStatusWire.Write(EnemyStatusWire.Read(d)));
            Add(MsgType.VortexCatch, "VortexCatch", VortexCatchWire.Write(new VortexCatch { Slot = 3, Enemy = 0x4082, State = 5 }), d => VortexCatchWire.Write(VortexCatchWire.Read(d)));
            Add(MsgType.AimRead, "AimRead", AimReadWire.Write(new AimRead { Slot = 1, Kind = AimReadWire.Jump, Nth = 2, X = 1f, Reach = 2.5f }),
                d => AimReadWire.Write(AimReadWire.Read(d)));
            Add(MsgType.WardShot, "WardShot", WardShotWire.Write(new WardShot { Owner = 2, X = 3f, Y = 1f, TargetX = -4f, TargetY = -0.5f }),
                d => WardShotWire.Write(WardShotWire.Read(d)));
            Add(MsgType.MinionLasers, "MinionLasers", MinionLasersWire.Write(0x4001, new ushort[] { 0x0102, 0xFFFE }), d =>
            {
                var directions = MinionLasersWire.Read(d, out int minion);
                return MinionLasersWire.Write(minion, directions);
            });
            Add(MsgType.BossLamps, "BossLamps", LampsWire.Write(0x0105), d => LampsWire.Write(LampsWire.Read(d)));

            Add(MsgType.HubChoice, "HubChoice, from the host", RunChoiceWire.Write(new RunChoiceNews { Answer = RunAnswer.Taken, Choice = RunChoice.Gold, Slot = 3, Taken = 0x15 }),
                d => RunChoiceWire.Write(RunChoiceWire.Read(d)));
            Add(MsgType.HubChoice, "HubChoice, a yes", RunChoiceWire.WriteYes(RunChoice.Loop), d => RunChoiceWire.WriteYes(RunChoiceWire.ReadGuest(d, out _)));
            Add(MsgType.HubChoice, "HubChoice, a relic", RunChoiceWire.WriteRelic("Boots"), d =>
            {
                RunChoiceWire.ReadGuest(d, out string relic);
                return RunChoiceWire.WriteRelic(relic);
            });
            var numbers = new RunNumbers { ClockStopped = true, OnFloor = true, CurseSold = true, LevelTime = 2f, RunTime = 3f, PotionsBought = 1, Deeds = 9, Perfect = new byte[] { 0, 1, 2, 3 },
                Defeated = 2, Enemies = 0x0104, Found = 0x0003, FoundByMap = 0x0002,
                WayBack = true, WayBackX = 3f, WayBackY = -4f,
                Open = new[] { true, true, true, true, true, true, true, true, true, false }, Walked = new[] { true, false, false, false, false, false, false, false, true, false } };
            numbers.FloorTimes.Add(new RunNumbers.FloorTime { Scene = "Fire", Time = "1:02" });
            Add(MsgType.RunDeeds, "RunDeeds", RunDeeds.Write(RunDeeds.Doctor | RunDeeds.Tailor), d => RunDeeds.Write(RunDeeds.Read(d)));
            Add(MsgType.HealthReturn, "HealthReturn", HealthReturnWire.Write(2, HealthReturnWire.Through), d =>
            {
                HealthReturnWire.Read(d, out int slot, out byte step);
                return HealthReturnWire.Write(slot, step);
            });
            Add(MsgType.HealthReturn, "HealthReturn of a glow that runs", HealthReturnWire.Write(2, HealthReturnWire.Glows), d =>
            {
                HealthReturnWire.Read(d, out int slot, out byte step);
                return HealthReturnWire.Write(slot, step);
            });
            Add(MsgType.Greeters, "Greeters", Greeters.Write(Greeters.Ward), d => Greeters.Write(Greeters.Read(d)));
            Add(MsgType.RunNumbers, "RunNumbers", RunNumbersWire.Write(numbers), d => RunNumbersWire.Write(RunNumbersWire.Read(d)));

            var run = new RunState { Floor = 0x0102, Scene = "Ice1", Gold = 10, Debt = 20, LevelGold = 30, TotalGold = 40 };
            var wizard = new RunWizard { Slot = 1, MaxHealth = 500, OutfitUpgraded = true, OutfitAltered = true, OutfitLevel = 0.5f, Served = RunWizard.ByDoctor | RunWizard.ByBanker, Stock = new RunArcana { Id = "Ice", Upgraded = true } };
            wizard.Arcana[0] = new RunArcana { Id = "Dash", Signature = true };
            wizard.Relics.Add(new RunRelic { Id = "Boots", Group = "Set", Memory = "3" });
            run.Wizards.Add(wizard);
            run.Memories.Add(new RunMemory { Slot = 1, Which = 7, Value = 1f });
            Add(MsgType.LootEvent, "LootEvent, the run", run.Serialize(), d => RunState.Deserialize(d, 4).Serialize());
            byte[] Trade(int paid, int given, int number)
            {
                var message = new MemoryStream();
                BankerTrade.Write(new BinaryWriter(message), paid, given, number);
                return new byte[] { 6, 1 }.Concat(message.ToArray()).ToArray();
            }
            Add(MsgType.LootEvent, "LootEvent, a trade with the banker", Trade(28, 300, 2), d =>
            {
                var r = new BinaryReader(new MemoryStream(d));
                byte kind = r.ReadByte(), slot = r.ReadByte();
                BankerTrade.Read(r, out int paid, out int given, out int number);
                return new[] { kind, slot }.Concat(Trade(paid, given, number).Skip(2)).ToArray();
            });
            Add(MsgType.LootEvent, "LootEvent, relics", RunState.SerializeRelics(wizard), d => RunState.SerializeRelics(RunState.DeserializeRelics(d, 4)));

            Add(MsgType.ChestKind, "ChestKind", ChestWire.Write(new ChestInfo { Kind = ChestKind.Elemental, Dropped = true, X = 3f, Y = -4f, LootTable = "L", Elements = new byte[] { 4, 1 } }),
                d => ChestWire.Write(ChestWire.Read(d)!));
            Add(MsgType.StoreStock, "StoreStock", StoreStockWire.Write(3f, -4f, new StoreGoods { Sale = true, Price = 120, Id = "Boots" }), d =>
            {
                var news = StoreStockWire.Read(d);
                return StoreStockWire.Write(news.X, news.Y, news.Goods);
            });
            Add(MsgType.CardShuffle, "CardShuffle", CardShuffleWire.Write(new CardShuffleNews
                { Kind = CardShuffleKind.Shuffle, X = 3f, Y = -4f, Slot = 2, Over = true, Picks = 1, Order = new byte[] { 3, 0, 4, 1, 2 }, Paid = "Dash" }),
                d => CardShuffleWire.Write(CardShuffleWire.Read(d)));
            Add(MsgType.PlatinumBalance, "PlatinumBalance", PurchaseWire.WriteOwn(0x01020304, 5, 6), d => PurchaseWire.WriteOwn(PurchaseWire.ReadOwn(d, out int paid, out int account), paid, account));
            Add(MsgType.PlatinumBalance, "PlatinumBalance, a bill", PurchaseWire.WriteBill(0x01020304, 5, true), d => PurchaseWire.WriteBill(PurchaseWire.ReadBill(d, out int charged, out bool settled), charged, settled));
            Add(MsgType.CursedRelic, "CursedRelic", PurchaseWire.WriteFlag(true), d => PurchaseWire.WriteFlag(PurchaseWire.ReadFlag(d)));
            Add(MsgType.CursedRelic, "CursedRelic, a wish", PurchaseWire.WriteWish(40), d => PurchaseWire.WriteWish(PurchaseWire.ReadWish(d)));
            Add(MsgType.EvadePush, "EvadePush, evaded", EvadePushWire.Write(new EvadePush { Target = EvadePush.Enemy, EnemyId = 0x4001, ByWizard = true, X = 1.5f, Y = -2.5f }), d => EvadePushWire.Write(EvadePushWire.Read(d)));
            Add(MsgType.EvadePush, "EvadePush, evaded, the shield stands", EvadePushWire.Write(new EvadePush { Target = EvadePush.Enemy, EnemyId = 0x4001, ByWizard = true, X = 1.5f, Y = -2.5f, ShieldStands = true }), d => EvadePushWire.Write(EvadePushWire.Read(d)));
            Add(MsgType.EvadePush, "EvadePush, pushed", EvadePushWire.Write(new EvadePush { Push = true, Target = 3, X = 3f, Y = -4f }), d => EvadePushWire.Write(EvadePushWire.Read(d)));
            Add(MsgType.EvadePush, "EvadePush, left by a pull", EvadePushWire.Write(new EvadePush { Left = true, Target = 2, X = 3f, Y = -4f }), d => EvadePushWire.Write(EvadePushWire.Read(d)));
            Add(MsgType.WizardHit, "WizardHit", WizardHitWire.Write(new WizardHit
            {
                Number = 0x0102, Slot = 1, Attacker = WizardHit.EnemyAttacker, EnemyId = 0x4001, Met = 0x0304, Begun = 0x0203, Basics = 7, Cut = 2, Made = 1, Held = 4, HeldX = 13f, HeldY = -14f, Cast = 3, Press = 0x0506, CutX = 11f, CutY = -12f, Flags = HitFlags.Stunned | HitFlags.Parried,
                Effects = HitOutcome.Root, Without = HitOutcome.Root, SetOff = 9, Element = 6, SubElement = 9, EffectLevel = 3, SkillLevel = 2, Faces = 1, Damage = -7, FromX = 1f, FromY = 2f, PushX = 3f, PushY = 4f,
                Push = 5f, Stun = 6f, RootSec = 7f, FreezeSec = 8f, ParryX = 9f, ParryY = 10f, Category = "Enemy", Skill = "Slash",
            }), d => WizardHitWire.Write(WizardHitWire.Read(d)));
            Add(MsgType.WizardHit, "WizardHit, with a fire", WizardHitWire.Write(new WizardHit { Number = 0x0102, Slot = 1, Faces = 1, Burst = BlowBurst.Of(BlowBurst.FireOrb, 1f, -2f, 0x03040506, 2), Category = "Player0", Skill = "Orb" }),
                d => WizardHitWire.Write(WizardHitWire.Read(d)));
            var cut = new GrassCutMessage { Earlier = true };
            cut.Spots.Add(new GrassSpot { X = 3f, Y = -4f });
            Add(MsgType.GrassCut, "GrassCut", GrassCutWire.Write(cut), d => GrassCutWire.Write(GrassCutWire.Read(d)));
            var broken = new PropBrokenMessage { NewFloor = true };
            broken.Props.Add(new PropBroken { End = PropEnd.Killed, Type = 0x0102, HomeX = 3f, HomeY = -4f, X = 5f, Y = 6f, PushX = 7f, PushY = -8f, Count = 3, Look = 0x0708, OfLook = 2, Shot = 0x03040506, ShotX = 9f, ShotY = -10f, Blow = 0x0B0C });
            Add(MsgType.PropBroken, "PropBroken", PropBrokenWire.Write(broken), d => PropBrokenWire.Write(PropBrokenWire.Read(d)));
            Add(MsgType.PingEmote, "PingEmote", PingEmoteCodec.Encode(1, 4, 3f, -4f), d =>
            {
                if (!PingEmoteCodec.TryDecode(d, out byte slot, out byte kind, out float x, out float y)) throw new InvalidDataException();
                return PingEmoteCodec.Encode(slot, kind, x, y);
            });
            var fallen = new FallenState { Number = 1, RunOver = true, RunTime = 90f, Taken = 0x0304 };
            fallen.Wizards.Add(new FallenWizard { Slot = 1, How = Fallen.GettingUp, X = 3f, Y = -4f, Souls = 0x0102, Watched = 2 });
            fallen.Souls.Add(new SoulSpot { Number = 5, X = 6f, Y = -7f });
            Add(MsgType.FallenState, "FallenState", fallen.Serialize(), d => FallenState.Deserialize(d).Serialize());
            var lobby = new LobbyList { HostPlaying = true };
            lobby.Players.Add(new LobbyPlayer { Slot = 0, Ready = true, RttMs = -1 });
            lobby.Players.Add(new LobbyPlayer { Slot = 2, Away = true, RttMs = 258 });
            Add(MsgType.LobbyState, "LobbyState, from the host", lobby.Serialize(), d => LobbyList.Deserialize(d, 4).Serialize());
            Add(MsgType.LobbyState, "LobbyState, from a guest", LobbyList.Ready(true), d => LobbyList.Ready(LobbyList.ParseReady(d)));
            Add(MsgType.PlayerNotice, "PlayerNotice", new PlayerNotice { News = PlayerNews.Returned, Slot = 3, Seconds = 0x0102 }.Serialize(), d => PlayerNotice.Deserialize(d, 4).Serialize());
            Add(MsgType.ArriveTogether, "ArriveTogether", new ArrivalWire { Step = ArrivalStep.Go, Load = 0x01020304, Lost = 1.25f }.Serialize(), d => ArrivalWire.Deserialize(d).Serialize());
            var loot = new FloorLootMessage { Reset = true };
            loot.Gone.Add(new FloorGone { Id = 0x0102, Taker = 3 });
            loot.Drops.Add(new FloorDrop { Id = 0x0103, Kind = FloorDropKind.Gold, Hops = true, X = 1f, Y = 2f, RestX = 3f, RestY = 4f, Coin = 2 });
            loot.Drops.Add(new FloorDrop { Id = 0x0104, Kind = FloorDropKind.Relic, HasLifeTime = true, X = 5f, Y = 6f, Name = "Boots" });
            Add(MsgType.FloorLoot, "FloorLoot, from the host", FloorLootWire.Write(loot), d => FloorLootWire.Write(FloorLootWire.Read(d)));
            Add(MsgType.FloorLoot, "FloorLoot, from a guest", FloorLootWire.WriteRequest(new FloorRequest { Kind = FloorRequestKind.DropRelic, Relic = "Boots" }),
                d => FloorLootWire.WriteRequest(FloorLootWire.ReadRequest(d)));
            var resting = new ArcanaRestMessage { Wizard = 2, Lost = 1.5f };
            resting.Rests.Add(new ArcanaRestMessage.Rest { Arcana = "Dash", Sec = 3f, Cast = 7 });
            resting.Rests.Add(new ArcanaRestMessage.Rest { Arcana = "Frost", Sec = 4.5f });
            resting.Buffs.Add(new KeyValuePair<string, float>("Aura", 2.5f));
            Add(MsgType.ArcanaRest, "ArcanaRest", resting.Serialize(), d => ArcanaRestMessage.Deserialize(d, 4).Serialize());
            var refusedPress = new ArcanaRestMessage { Wizard = 1, Refused = 4711 };
            refusedPress.Rests.Add(new ArcanaRestMessage.Rest { Arcana = "Frost", Sec = 0.23f });
            Add(MsgType.ArcanaRest, "ArcanaRest, a refused press", refusedPress.Serialize(), d => ArcanaRestMessage.Deserialize(d, 4).Serialize());
            var plainDash = new ArcanaRestMessage { Wizard = 1, Refused = 4711, Plain = true };
            plainDash.Rests.Add(new ArcanaRestMessage.Rest { Arcana = "Dash", Sec = 0.23f, Cast = 2 });
            Add(MsgType.ArcanaRest, "ArcanaRest, a plain dash", plainDash.Serialize(), d => ArcanaRestMessage.Deserialize(d, 4).Serialize());
            var standing = new StandingThingsMessage();
            var sword = new StandingThingsMessage.Thing { Kind = "Sword", Prefab = "Blade", Whose = 0xFF02, Arcana = "Use", Held = "row#3", X = 1f, Y = 2f, Angle = 90f, Scale = 1f, Summon = true };
            sword.Numbers.AddRange(new[] { 0.5f, float.NaN });
            sword.Texts.Add("Player2");
            sword.Clocks.Add(new StandingThingsMessage.Clock { Left = 1.5f, Rounds = 3, Round = 0.5f, Whole = 10f });
            sword.Parts.Add(new StandingThingsMessage.Part { Who = 0xFF02, What = 3 });
            sword.Strikes.Add(new StandingThingsMessage.Strike { Category = "Player2", Id = "Use", Level = 2, Signature = true });
            standing.Things.Add(sword);
            standing.Relics.Add(new StandingThingsMessage.Relic { Wizard = 1, Id = "Shield", Left = 0f, Second = 16f });
            Add(MsgType.StandingThings, "StandingThings", standing.Serialize(), d => StandingThingsMessage.Deserialize(d, 4).Serialize());
            Add(MsgType.HitCount, "HitCount", new HitCount { What = HitCount.Over, Blows = 300 }.Write(), d => HitCount.Read(d).Write());
            Add(MsgType.OwnTouch, "OwnTouch", OwnTouchWire.Write(new OwnTouch { Slot = 2, By = Catcher.FrostSurf, Target = TargetCaught.Enemy, EnemyId = 0x0109, Cast = new CastId { Skill = 2, Press = 0x1234, Number = 7 } }),
                d => OwnTouchWire.Write(OwnTouchWire.Read(d)));
            Add(MsgType.SecondPress, "SecondPress", SecondPressWire.Write(2, 1), d => SecondPressWire.Write(2, SecondPressWire.Read(d, 4, out int whose)));
            Add(MsgType.GhostEmote, "GhostEmote", GhostEmoteWire.Write(2, 9), d => GhostEmoteWire.Write(2, GhostEmoteWire.Read(d, 4, out int whose)));
            foreach (var use in new[] { new KeeperUse { Keeper = Keeper.Book, Stage = KeeperStage.Page }, new KeeperUse { Keeper = Keeper.Chest, Stage = KeeperStage.Talk, Greets = true } })
                Add(MsgType.KeeperUse, use.Greets ? "KeeperUse, a greeting" : "KeeperUse", use.Write(use.Greets ? 1 : 2), d => KeeperUse.Read(d, 4, out int slot).Write(slot));
            var record = new RunRecord { Seconds = 90f };
            record.Wizards.Add(new RunRecord.Wizard { Slot = 1, OutfitUpgraded = true, Outfit = "Hope", Relic = "Boots", Basic = "A", Dash = "B", Standard = "C", Signature = "D", Spare = "E",
                Arcana = new List<string> { "F" }, Relics = new List<string> { "G", "H" } });
            Add(MsgType.RunRecord, "RunRecord", RunRecordWire.Write(record), d => RunRecordWire.Write(RunRecordWire.Read(d)));
            return all;
        }

        // Written and read next to the game code that uses them, or without anything to read.
        private static readonly Dictionary<MsgType, string> WithoutExample = new Dictionary<MsgType, string>
        {
            { MsgType.KeepAlive, "empty" }, { MsgType.Leave, "empty" }, { MsgType.HostLeft, "empty" }, { MsgType.PvpReset, "empty" }, { MsgType.DriveGo, "empty" },
            { MsgType.Welcome, "a slot, NetManager" }, { MsgType.Reject, "a reason, NetManager and HandshakeTests" },
            { MsgType.Ping, "a time, NetManager" }, { MsgType.Pong, "two times, NetManager" },
            { MsgType.RunStateTaken, "a floor, RunRestore" }, { MsgType.DumpRequest, "a number, FeelKey" },
            { MsgType.RoomTransition, "text, RoomTransitionPatch" }, { MsgType.BiomeOrder, "text, BiomeOrderPatch" }, { MsgType.RelicSpent, "text, RunRestore" },
            { MsgType.PvpChoice, "0 or 1, MsgPolicyTests" }, { MsgType.PauseState, "slot and yes or no, PauseSyncPatch; the world: WorldClockTests" },
            { MsgType.SurvivalCleared, "SurvivalWireTests" }, { MsgType.HostSettings, "SettingsTests" }, { MsgType.TrapClock, "TrapClock, WizardHitWireTests" }, { MsgType.Music, "MusicFollowerTests" },
            { MsgType.PvpMode, "game values, PvpModePatch and RunProgress" }, { MsgType.BossDuel, "game values, BossDuelPatch" },
            { MsgType.TutorialEvent, "game values, TutorialSyncPatch" }, { MsgType.LevelSummary, "game values, LevelSummarySync" },
        };

        // What a protocol number stands for. While that protocol is in no release, a change of a format changes its entry
        // here. Once it is released, the entry stays, and the change needs a new Handshake.Protocol with an entry of its own:
        // ReleasedWireTests says so, by the checksum that the release left in coverage/released-wire.tsv.
        internal static string? Entry(ushort protocol) => Formats.TryGetValue(protocol, out string? known) ? known : null;
        private static readonly Dictionary<ushort, string> Formats = new Dictionary<ushort, string>
        {
            { 8, WireFormats.Protocol8 },
            { 9, WireFormats.Protocol9 },
            { 10, WireFormats.Protocol10 },
            { 11, WireFormats.Protocol11 },
        };

        private static string FormatsNow()
        {
            var lines = Enum.GetValues(typeof(MsgType)).Cast<MsgType>().OrderBy(t => (byte)t).Select(t => $"{(byte)t:X2} {t}")
                .Concat(Examples().Select(e => $"{e.Name}: {BitConverter.ToString(e.Data).Replace("-", "")}"))
                .Concat(Kinds());
            return string.Join("\n", lines);
        }

        // A new value of such an enum is a change of the wire too, and no example shows it: the mana orb (FloorDropKind 2) came after 1.9.2, and its guests would
        // have refused the message. Some of these enums never leave the game; a number too many harms nobody.
        private static IEnumerable<string> Kinds() => typeof(MsgType).Assembly.GetTypes()
            .Where(t => t.IsEnum && t != typeof(MsgType) && Enum.GetUnderlyingType(t) == typeof(byte) && t.Namespace == typeof(MsgType).Namespace)
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .Select(t => "values of " + t.FullName!.Substring(t.Namespace!.Length + 1) + ": " + string.Join(" ", Enum.GetValues(t).Cast<object>().Select(v => $"{v}={(byte)v}")));

        [Test]
        private static void FormatsBelongToTheProtocolNumber()
        {
            if (!Formats.TryGetValue(Handshake.Protocol, out string? known))
            {
                T.Check(false, $"protocol {Handshake.Protocol} has no entry in WireFormats.cs; now it is\n{FormatsNow()}");
                return;
            }
            string[] was = known.Replace("\r", "").Trim().Split('\n'), now = FormatsNow().Split('\n');
            foreach (string gone in was.Except(now))
                T.Check(false, $"protocol {Handshake.Protocol} had: {gone}");
            foreach (string added in now.Except(was))
                T.Check(false, $"protocol {Handshake.Protocol} has now: {added}");
        }

        [Test]
        private static void EveryMessageHasAnExampleOrAReason()
        {
            var types = new HashSet<MsgType>(Examples().Select(e => e.Type));
            foreach (MsgType t in Enum.GetValues(typeof(MsgType)))
                T.Check(types.Contains(t) != WithoutExample.ContainsKey(t), $"MsgType.{t} needs an example or a reason why there is none, and not both");
        }

        [Test]
        private static void ReadAndWrittenAgainIsTheSame()
        {
            foreach (var e in Examples())
                T.Equal(BitConverter.ToString(e.Data), BitConverter.ToString(e.Again(e.Data)), e.Name);
        }

        [Test]
        private static void CutAnywhereOrTooLongIsRefused()
        {
            foreach (var e in Examples())
            {
                bool Refuses(byte[] data)
                {
                    try { e.Again(data); return false; }
                    catch (InvalidDataException) { return true; }
                    catch (EndOfStreamException) { return true; }
                }
                for (int length = 0; length < e.Data.Length; length++)
                    T.Check(Refuses(Hostile.Cut(e.Data, length)), $"{e.Name} cut to {length} of {e.Data.Length} bytes");
                T.Equal(!e.MoreIsFine, Refuses(e.Data.Concat(new byte[1]).ToArray()), e.Name + " with a byte too many is refused");
            }
        }

        [Test]
        private static void ChangedBytesNeverDoMoreThanThrow()
        {
            foreach (var e in Examples())
            {
                var bad = new Hostile();
                foreach (var (data, what) in Hostile.Mutated(77, 400, e.Data).Concat(Hostile.Random(78, 200, 80)))
                    bad.Run(() => e.Again(data), what);
                T.Check(!bad.Any, $"{e.Name}: {bad}");
            }
        }

        [Test]
        private static void HostAndGuestMessagesFitTheirLimits()
        {
            foreach (var e in Examples())
                if (MsgPolicy.Allow(e.Type, true, Sender.Guest, 0, false))
                    T.Check(e.Data.Length <= MsgPolicy.HostInboundMax, e.Name + " is too long for the host");
        }
    }
}
