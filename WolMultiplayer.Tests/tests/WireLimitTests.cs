// The largest and smallest value that each format takes, and the first one it refuses. Found by changing the product
// code one comparison at a time (tools/UnitCoverage): these changes had gone unnoticed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WireLimitTests
    {
        private static void Taken(Action read, string text)
        {
            try { read(); T.Check(true, text); }
            catch (Exception e) { T.Check(false, $"{text}: {e.GetType().Name} {e.Message}"); }
        }

        private static void Refused(Action read, string text) => T.Throws<InvalidDataException>(read, text);

        private static byte[] With(byte[] valid, int offset, byte value)
        {
            var data = (byte[])valid.Clone();
            data[offset] = value;
            return data;
        }

        private static BinaryReader Reader(params byte[] data) => new BinaryReader(new MemoryStream(data));

        // As BinaryWriter writes it.
        private static byte[] Text(string text)
        {
            var ms = new MemoryStream();
            new BinaryWriter(ms).Write(text);
            return ms.ToArray();
        }

        [Test]
        private static void AttackTouch()
        {
            byte[] Of(int slot, int skill, int arrow) =>
                AttackTouchWire.Write(new AttackTouch { Slot = (byte)slot, Skill = new string('a', skill), Arrow = (byte)arrow });
            Taken(() => AttackTouchWire.Read(Of(3, 64, AttackTouchWire.MostArrows)), "all at their limits");
            Refused(() => AttackTouchWire.Read(Of(4, 1, 1)), "slot 4");
            Refused(() => AttackTouchWire.Read(Of(0, 65, 1)), "skill of 65 bytes");
            Refused(() => AttackTouchWire.Read(Of(0, 1, AttackTouchWire.MostArrows + 1)), "one arrow too many");
            T.Check(AttackTouchWire.IsThere(0.5f, 0f, 1f, 0f, 0.5f, out _), "exactly one step away is there");
        }

        [Test]
        private static void CaughtTargets()
        {
            Taken(() => TargetCaughtWire.Read(TargetCaughtWire.Write(new TargetCaught { Caster = 3, By = Catcher.StormSword, Target = 3 })), "slot 3 twice");
            Refused(() => TargetCaughtWire.Read(TargetCaughtWire.Write(new TargetCaught { By = Catcher.VineTrap + 1 })), "one arcana too many");
            Refused(() => TargetCaughtWire.Read(TargetCaughtWire.Write(new TargetCaught { Caster = 4, Target = 3 })), "caster 4");
            Taken(() => TargetCaughtWire.Read(TargetCaughtWire.Write(new TargetCaught { By = Catcher.ScalesHelp, Target = 1, Rests = 0x3F })), "scales, all six");
            Refused(() => TargetCaughtWire.Read(TargetCaughtWire.Write(new TargetCaught { By = Catcher.ScalesHelp, Target = 1, Rests = 0x40 })), "scales, a seventh arcana");
        }

        [Test]
        private static void CardShuffle()
        {
            CardShuffleNews Of(int slot, int picks, string paid = "") => new CardShuffleNews
                { Kind = CardShuffleKind.Shuffle, Slot = (byte)slot, Picks = (byte)picks, Order = new byte[] { 4, 3, 2, 1, 0 }, Paid = paid };
            Taken(() => CardShuffleWire.Read(CardShuffleWire.Write(Of(3, CardShuffleNews.Cards, new string('a', CardShuffleWire.MaxName)))), "all at their limits");
            Refused(() => CardShuffleWire.Read(CardShuffleWire.Write(Of(4, 0))), "slot 4");
            Refused(() => CardShuffleWire.Read(CardShuffleWire.Write(Of(0, CardShuffleNews.Cards + 1))), "six picks");
            T.Equal(CardShuffleKind.NewFloor, CardShuffleWire.Read(CardShuffleWire.Write(new CardShuffleNews { Kind = CardShuffleKind.NewFloor })).Kind, "a new floor");
            foreach (bool token in new[] { false, true })
                foreach (bool over in new[] { false, true })
                {
                    var news = Of(1, 2);
                    news.Token = token;
                    news.Over = over;
                    var back = CardShuffleWire.Read(CardShuffleWire.Write(news));
                    T.Check(back.Token == token && back.Over == over, $"token {token}, over {over}: {back.Token}, {back.Over}");
                }
        }

        [Test]
        private static void Chest()
        {
            byte[] mimic = ChestWire.Write(new ChestInfo { Kind = ChestKind.Mimic, Dropped = true, OwnMimic = true, LootTable = new string('a', ChestWire.MaxLootTable) });
            Taken(() => ChestWire.Read(mimic), "mimic with both flags and the longest table");
            Refused(() => ChestWire.Read(With(mimic, 0, 4)), "kind 4");
            Refused(() => ChestWire.Read(With(mimic, 1, 4)), "flag 4");
            Refused(() => ChestWire.Read(ChestWire.Write(new ChestInfo { LootTable = new string('a', ChestWire.MaxLootTable + 1) })), "table too long");
            Taken(() => ChestWire.Read(ChestWire.Write(new ChestInfo { Kind = ChestKind.Elemental, Elements = new byte[] { 0, 1, 2, 3, 4 } })), "all elements");
            Refused(() => ChestWire.Read(ChestWire.Write(new ChestInfo { Kind = ChestKind.Elemental, Elements = new byte[] { 0, 1, 2, 3, 4, 0 } })), "six elements");
            Refused(() => ChestWire.Read(ChestWire.Write(new ChestInfo { Kind = ChestKind.Elemental })), "elemental without an element");
            Refused(() => ChestWire.Read(ChestWire.Write(new ChestInfo { Kind = ChestKind.Plain, Elements = new byte[] { 1 } })), "plain with an element");
            Taken(() => ChestWire.Read(ChestWire.Write(new ChestInfo { Kind = ChestKind.Elemental, Elements = new byte[] { 1 } })), "one element");
        }

        [Test]
        private static void EvadeBy()
        {
            byte[] evade = EvadePushWire.Write(new EvadePush { Target = 1, EnemyId = 7, ByWizard = true });
            T.Check(EvadePushWire.Read(evade).ByWizard, "by a wizard");
            const int Notes = 4, X = 5; // after what it is, whom, and the enemy's id; then where the blow was
            Refused(() => EvadePushWire.Read(With(evade, Notes, 4)), "notes 4");
            Refused(() => EvadePushWire.Read(evade.Take(X).Concat(BitConverter.GetBytes(float.NaN)).Concat(evade.Skip(X + 4)).ToArray()), "a blow that is nowhere");
        }

        [Test]
        private static void FloorSizes()
        {
            byte[] Floor(int rows, int cols, params byte[] rest) => BitConverter.GetBytes(rows).Concat(BitConverter.GetBytes(cols)).Concat(rest).ToArray();
            var largest = new FloorTiles(2000, 2000);
            largest.Looks.Add(new TileLook());
            largest.Runs.Add(new FloorTiles.Run { Look = 0, Count = 4000000 });
            byte[] written = largest.Write();
            T.Equal(4000000, FloorTiles.Read(written).Runs.Single().Count, "the largest floor");
            Refused(() => FloorTiles.Read(Floor(1, 4000001, written.Skip(8).ToArray())), "one tile more");
            foreach (var size in new[] { new[] { 0, 1 }, new[] { 1, 0 }, new[] { -1, -1 }, new[] { 0, 0 } })
                Refused(() => FloorTiles.Read(Floor(size[0], size[1], 0, 0)), $"{size[0]} x {size[1]}");
            // names, looks, the look, then runs of (look, count)
            Taken(() => FloorTiles.Read(Floor(1, 1, 0, 1, 0, 0, 1)), "one tile");
            Refused(() => FloorTiles.Read(Floor(1, 1, 0, 1, 0, 1, 1)), "a look that is not there");
            Refused(() => FloorTiles.Read(Floor(1, 1, 0, 1, 0, 0, 0, 0, 1)), "a run of no tiles");
            Refused(() => FloorTiles.Read(Floor(1, 1, 0, 1, 0, 0, 2)), "a run too long");
            Taken(() => FloorTiles.Read(Floor(1, 1, 0, 1, 0, 0, 0x81, 0x80, 0x80, 0x80, 0x00)), "a number in five bytes");
            Refused(() => FloorTiles.Read(Floor(1, 1, 0, 1, 0, 0, 0x81, 0x80, 0x80, 0x80, 0x80, 0x00)), "a number in six bytes");
        }

        [Test]
        private static void LooksOfATile()
        {
            byte[] Of(bool obstacle, int layer)
            {
                var floor = new FloorTiles(1, 1);
                var look = new TileLook { Terrain = 1, Obstacle = obstacle, PathTileSet = "" };
                look.Layers.Add(new LayerLook { Layer = (byte)layer, TileSet = "" });
                floor.Add(look);
                return floor.Write();
            }
            byte[] no = Of(false, 0), yes = Of(true, 0);
            int at = Enumerable.Range(0, no.Length).Single(i => no[i] != yes[i]);
            Refused(() => FloorTiles.Read(With(yes, at, 2)), "obstacle 2");
            Taken(() => FloorTiles.Read(Of(true, FloorTiles.Layers - 1)), "the last layer");
            Refused(() => FloorTiles.Read(Of(true, FloorTiles.Layers)), "a layer that is not there");
        }

        // A picture is an int, a name number is one that grows with the floor.
        [Test]
        private static void FloorWithManyNamesAndEveryFlag()
        {
            var floor = new FloorTiles(1, 200);
            for (int i = 0; i < 200; i++)
            {
                var look = new TileLook { Terrain = FloorTiles.MaxTerrain, Overlay = FloorTiles.MaxOverlay, Obstacle = i % 2 == 0, PathTileSet = "set " + i };
                look.Layers.Add(new LayerLook { Layer = FloorTiles.Layers - 1, TileSet = "set " + (199 - i), Picture = i, Flags = LayerLook.FlipX | LayerLook.FlipY | LayerLook.HasDoodad });
                floor.Add(look);
            }
            byte[] written = floor.Write();
            var back = FloorTiles.Read(written);
            T.Check(floor.Looks.SequenceEqual(back.Looks), "200 looks with 200 names");
            T.Check(back.Looks[0].Obstacle && !back.Looks[1].Obstacle, "obstacle or not");
            T.Equal(BitConverter.ToString(written), BitConverter.ToString(back.Write()), "written again");
        }

        [Test]
        private static void GrassAndProps()
        {
            var grass = new GrassCutMessage { NewFloor = true, Earlier = true };
            for (int i = 0; i < GrassCutWire.MaxSpots; i++) grass.Spots.Add(new GrassSpot { X = i });
            byte[] full = GrassCutWire.Write(grass);
            var back = GrassCutWire.Read(full);
            T.Check(back.NewFloor && back.Earlier && back.Spots.Count == GrassCutWire.MaxSpots, "both flags, most spots");
            Refused(() => GrassCutWire.Read(With(full, 0, 4)), "grass flag 4");
            grass.Spots.Add(new GrassSpot());
            Refused(() => GrassCutWire.Read(GrassCutWire.Write(grass)), "a spot too many");
            grass.Spots.Clear();
            grass.Earlier = false;
            T.Check(!GrassCutWire.Read(GrassCutWire.Write(grass)).Earlier, "not earlier");
            T.Check(!GrassCutWire.Read(GrassCutWire.Write(new GrassCutMessage())).NewFloor, "no new floor");

            var props = new PropBrokenMessage { NewFloor = true, Earlier = true };
            for (int i = 0; i < PropBrokenWire.MaxProps; i++) props.Props.Add(new PropBroken { X = i, Count = 1 });
            T.Check(PropBrokenWire.Read(PropBrokenWire.Write(props)).Earlier, "props with both flags");
            Refused(() => PropBrokenWire.Read(With(PropBrokenWire.Write(props), 0, 4)), "prop flag 4");
            // What a game of another build would send for the same class. From the published FNV-1a constants.
            T.Equal((ushort)62765, PropBrokenWire.TypeOf("Crate"), "number of a crate");
            T.Equal((ushort)39557, PropBrokenWire.TypeOf("ExplosiveBarrel"), "number of a barrel");
        }

        [Test]
        private static void HelloBeginsWithTheProtocol()
        {
            T.Equal(0x0201, (int)HelloMsg.ReadProtocol(new byte[] { 1, 2 }), "two bytes are enough");
            T.Throws<EndOfStreamException>(() => HelloMsg.ReadProtocol(new byte[] { 1 }), "one byte");
        }

        [Test]
        private static void LengthsOfText()
        {
            foreach (int length in new[] { 0, 1, 127, 128, 129, 200, 16383, 16384 })
            {
                string text = new string('a', length);
                T.Equal(text, WireText.Read(Reader(Text(text)), length), $"WireText of {length}");
                if (length > 0) Refused(() => WireText.Read(Reader(Text(text)), length - 1), $"WireText of {length}, one less allowed");
                if (length < 16384) T.Equal(text, PlayerConfig.ReadCapped(Reader(Text(text)), length), $"ReadCapped of {length}");
            }
            Refused(() => WireText.Read(Reader(0x80, 0x80, 0x80, 0x00), 100), "a length in four bytes");
            string widest = new string('\u20AC', 32); // three bytes each
            T.Equal(widest, PlayerConfig.ReadCapped(Reader(Text(widest)), 32), "32 wide letters");
            string pairs = string.Concat(Enumerable.Repeat("\U0001F600", 16)); // four bytes, two chars each
            T.Equal(pairs, PlayerConfig.ReadCapped(Reader(Text(pairs)), 32), "16 letters of two chars");
            Refused(() => PlayerConfig.ReadCapped(Reader(Text(new string('a', 33))), 32), "33 letters");
            Taken(() => WireRead.Name(Reader(Text(new string('a', 64))), 64), "name of 64");
            Refused(() => WireRead.Name(Reader(Text(new string('a', 65))), 64), "name of 65");
            // The bytes are counted before they are read: a claim of 129 for 32 letters is refused, not waited for.
            Refused(() => PlayerConfig.ReadCapped(Reader(0x81, 0x01), 32), "129 bytes for 32 letters");
            T.Throws<EndOfStreamException>(() => PlayerConfig.ReadCapped(Reader(0x80, 0x01), 32), "128 bytes, none there");
        }

        [Test]
        private static void Lobby()
        {
            var full = new LobbyList();
            foreach (int slot in new[] { 0, 1, 2, 3 }) full.Players.Add(new LobbyPlayer { Slot = (byte)slot, RttMs = new[] { -1, 0, 65534, 70000 }[slot] });
            byte[] data = full.Serialize();
            var back = LobbyList.Deserialize(data, 4);
            T.Equal("-1 0 65534 65534", string.Join(" ", back.Players.Select(p => p.RttMs)), "round trips");
            T.Check(!back.HostPlaying && back.Players.All(p => !p.Ready && !p.Away), "no flag was set");
            Refused(() => LobbyList.Deserialize(data, 3), "four players for three places");
            full.Players.Clear();
            full.Players.Add(new LobbyPlayer { Slot = 0 });
            full.Players.Add(new LobbyPlayer { Slot = 0 });
            Refused(() => LobbyList.Deserialize(full.Serialize(), 4), "the same slot twice");
        }

        [Test]
        private static void PingPlaces()
        {
            bool Ok(float x, float y) => PingEmoteCodec.TryDecode(PingEmoteCodec.Encode(0, 0, x, y), out _, out _, out _, out _);
            T.Check(Ok(100000f, -100000f) && Ok(-100000f, 100000f), "at the limit");
            T.Check(!Ok(100001f, 0f) && !Ok(0f, 100001f) && !Ok(-100001f, 0f) && !Ok(0f, -100001f), "beyond it");
        }

        [Test]
        private static void NamesInNotices()
        {
            var notice = new PlayerNotice { News = PlayerNews.Returned };
            T.Equal(new string('a', 20) + " is back.", notice.Text(new string('a', 20)), "20 letters");
            T.Equal(new string('a', 17) + "... is back.", notice.Text(new string('a', 21)), "21 letters");
        }

        [Test]
        private static void Money()
        {
            foreach (int platinum in new[] { 0, 1, int.MaxValue })
                T.Equal(platinum, PurchaseWire.ReadOwn(PurchaseWire.WriteOwn(platinum, platinum, 1), out _, out _), "platinum");
            foreach (int wrong in new[] { -1, int.MinValue })
                Refused(() => PurchaseWire.ReadOwn(PurchaseWire.WriteOwn(wrong, 0, 1), out _, out _), "platinum " + wrong);
            Refused(() => PurchaseWire.ReadOwn(new byte[11], out _, out _), "eleven bytes");
            T.Equal(0x01020304, PurchaseWire.ReadBalanceOf(PurchaseWire.WriteBalanceOf(0, 0x01020304), 1, out _), "platinum of a player");
            Refused(() => PurchaseWire.ReadOwn(new byte[13], out _, out _), "thirteen bytes");

            StoreGoods Shelf(StoreGoods goods) => StoreStockWire.Read(StoreStockWire.Write(1f, 2f, goods)).Goods;
            for (int flags = 0; flags < 8; flags++)
            {
                var goods = new StoreGoods { Sold = (flags & 1) != 0, Sale = (flags & 2) != 0, Empowered = (flags & 4) != 0, Price = StoreStockWire.MaxPrice, Id = "" };
                T.Equal(goods, Shelf(goods), "shelf with flags " + flags);
            }
            Refused(() => Shelf(new StoreGoods { Price = StoreStockWire.MaxPrice + 1, Id = "" }), "too dear");
            Refused(() => Shelf(new StoreGoods { Price = -1, Id = "" }), "below nothing");
            Refused(() => StoreStockWire.Read(With(StoreStockWire.Write(1f, 2f, new StoreGoods { Id = "" }), 9, 8)), "shelf flag 8");
        }

        [Test]
        private static void Run()
        {
            var run = new RunState { Scene = "" };
            for (int slot = 0; slot < 4; slot++) run.Wizards.Add(new RunWizard { Slot = (byte)slot });
            byte[] data = run.Serialize();
            var back = RunState.Deserialize(data, 4);
            T.Check(back.Wizards.Count == 4 && back.Gold == 0 && back.Debt == 0 && back.LevelGold == 0 && back.TotalGold == 0, "four wizards without any gold");
            Refused(() => RunState.Deserialize(data, 3), "four wizards for three places");
            run.Wizards[1].Slot = 0;
            Refused(() => RunState.Deserialize(run.Serialize(), 4), "the same slot twice");
            run.Wizards.Clear();
            run.Gold = -1;
            Refused(() => RunState.Deserialize(run.Serialize(), 4), "gold below nothing");
        }

        [Test]
        private static void FightsOnAFloor()
        {
            byte[] With(int factories)
            {
                var room = new SurvivalRoomRecord { TreasureChestLootID = "", Parent = new ParentRef { ChildPath = "" } };
                for (int i = 0; i < factories; i++) room.Factories.Add(new FactoryRecord { EnemyPrefabKey = "" });
                var spawn = new SpawnData();
                spawn.SurvivalRooms.Add(room);
                return spawn.Serialize();
            }
            foreach (int count in new[] { 0, 1, 512 })
                T.Equal(count, SpawnData.Deserialize(With(count)).SurvivalRooms[0].Factories.Count, "factories");
            Refused(() => SpawnData.Deserialize(With(513)), "513 factories");
        }

        [Test]
        private static void WizardHits()
        {
            byte[] With(HitFlags flags, HitOutcome effects, int element, int sub, int name) => WizardHitWire.Write(new WizardHit
                { Flags = flags, Effects = effects, Without = effects, Element = (byte)element, SubElement = (byte)sub, Category = new string('a', name), Skill = new string('b', name), Cut = (byte)(name > 0 ? 0 : WizardHit.NoCast) });
            Taken(() => WizardHitWire.Read(With(HitFlags.All, HitOutcome.All, 9, 9, WizardHitWire.MaxName)), "all at their limits");
            Refused(() => WizardHitWire.Read(With(0, 0, 10, 0, 0)), "element 10");
            Refused(() => WizardHitWire.Read(WizardHitWire.Write(new WizardHit { Effects = HitOutcome.Burn, Without = HitOutcome.Slow })), "a slow that did nothing, and none came");
            Refused(() => WizardHitWire.Read(With(0, 0, 0, 10, 0)), "second element 10");
        }

        [Test]
        private static void Events()
        {
            Taken(() => RoomPull.Read(new RoomPull { Slot = 3 }.Write(), 4), "slot 3");
            Refused(() => RoomPull.Read(new RoomPull { Slot = 4 }.Write(), 4), "slot 4");
            Refused(() => RoomPull.Read(new RoomPull { Faces = 5 }.Write(), 4), "a way that the game does not know");
            Taken(() => RoomPull.Read(new RoomPull { X = 99999f, Y = -99999f }.Write(), 4), "far away");
            foreach (var far in new[] { new RoomPull { X = 100000f }, new RoomPull { X = -100000f }, new RoomPull { Y = 100000f }, new RoomPull { Y = -100000f },
                                    new RoomPull { FromX = 100000f }, new RoomPull { FromY = -100000f } })
                Refused(() => RoomPull.Read(far.Write(), 4), $"no room is at {far.X}, {far.Y}");
            foreach (float no in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Refused(() => PortalTaken.Read(new PortalTaken { X = no }.Write()), $"a portal at x {no}");
                Refused(() => PortalTaken.Read(new PortalTaken { Y = no }.Write()), $"a portal at y {no}");
            }
            string longest = new string('a', EnemyWire.MaxKey);
            Taken(() => SkillTaken.Read(new SkillTaken { Skill = longest }.Write()), "longest arcana");
            Refused(() => SkillTaken.Read(new SkillTaken { Skill = longest + "a" }.Write()), "arcana too long");
            foreach (bool signature in new[] { false, true })
            {
                var back = SkillTaken.Read(new SkillTaken { Slot = 1, Skill = "Dash", Signature = signature, Empowered = !signature }.Write());
                T.Check(back.Signature == signature && back.Empowered != signature, $"signature {signature}");
            }
            // It went out in two bytes: 40000 arrived as -25536. The enemies of a run that goes round again and again gain health without an end.
            foreach (int hp in new[] { 0, short.MaxValue, 40000, int.MaxValue })
                T.Equal(hp, MinionSpawn.Read(new MinionSpawn { Prefab = "", Hp = hp }.Write()).Hp, "health of a minion");
        }

        [Test]
        private static void Wizards()
        {
            byte[] Head(byte count) => new byte[] { 1, 0, count };
            T.Equal(4, PlayerStateWire.ReadCount(Reader(Head(4)), 4), "four wizards");
            Refused(() => PlayerStateWire.ReadCount(Reader(Head(5)), 4), "five wizards");
            for (int bits = 0; bits < 32; bits++)
                for (int casting = -1; casting < SkillCharges.Slots; casting++)
                {
                    var row = new PlayerRow { Shield = bits * 2114, Dead = (bits & 1) != 0, Held = (bits & 2) != 0, Free = (bits & 4) != 0, Falling = (bits & 8) != 0, Shoved = (bits & 16) != 0, Casting = casting, Charged = (bits & 1) != 0, Moves = (byte)(bits % 4), Faces = (byte)(bits % 5), Pulled = bits % 3 == 0, Uses = bits % 2 == 0 };
                    var ms = new MemoryStream();
                    PlayerStateWire.Write(new BinaryWriter(ms), row, SkillCharges.NewCounts());
                    T.Equal(row, PlayerStateWire.Read(Reader(ms.ToArray()), SkillCharges.NewCounts()), $"flags {bits}, casting {casting}");
                }
            for (int button = 0; button < InputState.Skills; button++)
                foreach (int behind in new[] { 0, StunnedInput.LetGoKnown - 1 })
                {
                    var row = new PlayerRow { MetByButton = (ulong)(behind + 1) << 8 * button | (button == 0 ? 0UL : 1UL) };
                    var ms = new MemoryStream();
                    PlayerStateWire.Write(new BinaryWriter(ms), row, SkillCharges.NewCounts());
                    T.Equal(row, PlayerStateWire.Read(Reader(ms.ToArray()), SkillCharges.NewCounts()), $"button {button}, {behind} inputs ago");
                }
            var alone = new MemoryStream();
            PlayerStateWire.Write(new BinaryWriter(alone), new PlayerRow { MetByButton = 1 }, SkillCharges.NewCounts());
            byte[] wrong = alone.ToArray();
            int which = Array.FindIndex(wrong, one => one == 1); // the mask; every other byte of this row is 0 up to there, but for the casting and the charges
            wrong[which + 1] = StunnedInput.LetGoKnown;
            Refused(() => PlayerStateWire.Read(Reader(wrong), SkillCharges.NewCounts()), "a press of too long ago");
            wrong[which] = 1 << InputState.Skills;
            Refused(() => PlayerStateWire.Read(Reader(wrong), SkillCharges.NewCounts()), "a button that there is not");
            foreach (bool fired in new[] { false, true })
                for (int kind = 0; kind < 3 * SkillCharges.Slots; kind++)
                {
                    int skill = kind / 3;
                    var row = new PlayerRow { Falling = kind % 3 == 0, Dead = kind % 3 == 1, Pulled = kind % 3 == 2, FallCut = new CutCast { Fired = fired, Met = 0x6789, Begun = 0x5432, Made = 4, Held = (byte)(fired ? 0 : 1), HeldX = fired ? 0f : 3.5f, HeldY = fired ? 0f : -4.5f, X = -7.5f, Y = 12f, Cast = new CastId { Skill = skill, Press = 0xABCD, Number = 9 } } };
                    var ms = new MemoryStream();
                    PlayerStateWire.Write(new BinaryWriter(ms), row, SkillCharges.NewCounts());
                    byte[] data = ms.ToArray();
                    T.Equal(row, PlayerStateWire.Read(Reader(data), SkillCharges.NewCounts()), $"a fall, a death or a pull cut arcana {skill}, fired {fired}");
                    byte[] nowhere = (byte[])data.Clone();
                    for (int at = 1; at <= 4; at++) nowhere[nowhere.Length - at] = 0xFF;
                    Refused(() => PlayerStateWire.Read(Reader(nowhere), SkillCharges.NewCounts()), "a place that is no number");
                    data[data.Length - (fired ? 14 : 22)] = SkillCharges.Slots;
                    Refused(() => PlayerStateWire.Read(Reader(data), SkillCharges.NewCounts()), "an arcana that there is not");
                }
            T.Check(new PlayerRow { Slot = 3 }.IsUsable(4) && !new PlayerRow { Slot = 4 }.IsUsable(4), "slot 3 of four, slot 4 not");
            T.Check(new PlayerRow { Faces = 4 }.IsUsable(4) && !new PlayerRow { Faces = 5 }.IsUsable(4), "five directions, not six");
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                foreach (var row in new[] { new PlayerRow { X = bad }, new PlayerRow { Y = bad }, new PlayerRow { MoveX = bad }, new PlayerRow { MoveY = bad }, new PlayerRow { Charge = bad } })
                    T.Check(!row.IsUsable(4), $"{bad} somewhere");
        }

        [Test]
        private static void InputsForTheLastPlayer()
        {
            byte[] Input(int confirmations, int player)
            {
                var ms = new MemoryStream();
                var w = new BinaryWriter(ms);
                new InputState { Seq = 9 }.Write(w, 0xFFFF);
                w.Write((byte)0); // life
                w.Write((byte)confirmations);
                for (int i = 0; i < confirmations; i++) { w.Write((byte)player); w.Write((byte)0); w.Write((ushort)5); }
                w.Write((byte)0); // presses
                return ms.ToArray();
            }
            Taken(() => new InputStreams().Take(Input(InputStreams.Slots, 3), 1, out _), "four confirmations");
            Taken(() => new InputStreams().Take(Input(1, InputStreams.Slots), 1, out _), "one for a player who cannot be");
            Refused(() => new InputStreams().Take(Input(InputStreams.Slots + 1, 3), 1, out _), "five confirmations");
        }

        [Test]
        private static void EnemyMessages()
        {
            List<EnemyStateEntry> Of(int count, string state, ushort lasted = ushort.MaxValue, byte target = EnemyWire.NoTarget) => Enumerable.Range(0, count).Select(i => new EnemyStateEntry
            {
                Id = (ushort)i, X = -300f, Y = 300f, Hp = int.MaxValue, MaxHp = -1, Shield = int.MaxValue, MaxShield = -1, LastedMs = lasted, Shots = 255, AgeMs = 5, HasGoal = true, GoalX = 1f, GoalY = -1f,
                State = state + (state.Length > 10 ? i.ToString("D4") : ""), Target = target, TargetId = (ushort)(target == EnemyWire.NamedTarget ? 65535 - i : 0),
                TargetX = target == EnemyWire.PlaceTarget ? 300f : 0f, TargetY = target == EnemyWire.PlaceTarget ? -300f : 0f,
            }).ToList();
            // All fields at their longest: the size that WriteState counts with is never too small.
            foreach (byte target in new[] { EnemyWire.NoTarget, EnemyWire.NamedTarget, EnemyWire.PlaceTarget })
            foreach (string state in new[] { "Dash", new string('a', 60), new string('\u20AC', 60) })
            {
                var sent = Of(300, state, target: target);
                var messages = EnemyWire.WriteState(7, sent);
                T.Check(messages.All(m => m.Length <= EnemyWire.MaxMessage), $"longest message {messages.Max(m => m.Length)}");
                var back = new List<EnemyStateEntry>();
                var one = new List<EnemyStateEntry>();
                foreach (byte[] message in messages) { EnemyWire.ReadState(message, one); back.AddRange(one); }
                T.Check(sent.SequenceEqual(back), $"300 enemies in {messages.Count} messages");
            }
            // A line that takes only small packets gets smaller messages, and one enemy fits any of them.
            foreach (byte target in new[] { EnemyWire.NoTarget, EnemyWire.PlaceTarget })
            foreach (int room in new[] { 506, 300, 0 })
            {
                var sent = Of(40, new string('\u20AC', 60), target: target);
                var messages = EnemyWire.WriteState(7, sent, room);
                T.Check(messages.All(m => m.Length <= Math.Max(room, EnemyWire.LeastMessage)), $"longest message {messages.Max(m => m.Length)} of {room}");
                var back = new List<EnemyStateEntry>();
                var one = new List<EnemyStateEntry>();
                foreach (byte[] message in messages) { EnemyWire.ReadState(message, one); back.AddRange(one); }
                T.Check(sent.SequenceEqual(back), $"40 enemies in messages of {room}");
            }
            // And not much too large, or more messages go out than needed.
            T.Equal(23, (int)EnemyWire.WriteState(7, Of(300, "Dash", EnemyWire.LongMs - 1))[0][2], "enemies in a full message");
            // Only one that aims at something other than a wizard is longer, by 2 or 6 bytes, and takes the room of nobody else.
            T.Equal(22, (int)EnemyWire.WriteState(7, Of(300, "Dash", EnemyWire.LongMs - 1, EnemyWire.NamedTarget))[0][2], "enemies in a full message, all after a helper");
            T.Equal(20, (int)EnemyWire.WriteState(7, Of(300, "Dash", EnemyWire.LongMs - 1, EnemyWire.PlaceTarget))[0][2], "enemies in a full message, all after a wall or a decoy");
            // An enemy stays frozen for 11 s, and one attacked for 15: guests heard 8.2. Two bytes more only for those.
            foreach (int ms in new[] { 0, EnemyWire.LongMs - 1, EnemyWire.LongMs, 15200, ushort.MaxValue })
            {
                var lasted = new List<EnemyStateEntry>();
                byte[] message = EnemyWire.WriteState(7, Of(1, "Dash", (ushort)ms)).Single();
                EnemyWire.ReadState(message, lasted);
                T.Equal(ms, (int)lasted[0].LastedMs, "how long the state before lasted");
                T.Equal(EnemyWire.WriteState(7, Of(1, "Dash", 0)).Single().Length + (ms >= EnemyWire.LongMs ? 2 : 0), message.Length, $"size with {ms} ms");
            }
            Refused(() => EnemyWire.WriteState(7, Of(1, new string('a', 61))), "state name of 65");

            byte[] Health(params byte[] number) => new byte[] { 0, 0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0 }.Concat(number).Concat(new byte[] { 1, 0, 0, 0, 0, 0, 1, 65 }).ToArray();
            var read = new List<EnemyStateEntry>();
            EnemyWire.ReadState(Health(0xFF, 0xFF, 0xFF, 0xFF, 0x07), read);
            T.Equal(int.MaxValue, read[0].Hp, "a number in five bytes");
            Refused(() => EnemyWire.ReadState(Health(0x80, 0x80, 0x80, 0x80, 0x80, 0x00), read), "a number in six bytes");

            string path = new string('p', EnemyWire.MaxPath);
            byte[] Spawn(string childPath) => EnemyWire.WriteSpawn(1, "a", 0f, 0f, new ParentRef { Kind = 1, ChildPath = childPath }, false);
            Taken(() => EnemyWire.ReadSpawn(Spawn(path), out _, out _, out _, out _, out _, out _, out _), "longest path");
            Refused(() => EnemyWire.ReadSpawn(Spawn(path + "p"), out _, out _, out _, out _, out _, out _, out _), "path too long");
        }

        [Test]
        private static void AnyDifferenceOfAnEnemyIsSent()
        {
            var one = new EnemyStateEntry { State = "Idle", HasGoal = true };
            var others = new Dictionary<string, EnemyStateEntry>();
            void Other(string name, Func<EnemyStateEntry, EnemyStateEntry> change) => others[name] = change(one);
            Other("x", e => { e.X = 1f; return e; });
            Other("y", e => { e.Y = 1f; return e; });
            Other("facing", e => { e.Facing = 1; return e; });
            Other("health", e => { e.Hp = 1; return e; });
            Other("full health", e => { e.MaxHp = 1; return e; });
            Other("full shield", e => { e.MaxShield = 1; return e; });
            Other("shield", e => { e.Shield = 1; return e; });
            Other("state number", e => { e.StateSeq = 1; return e; });
            Other("time of the state before", e => { e.LastedMs = 1; return e; });
            Other("shots of the state before", e => { e.Shots = 1; return e; });
            Other("stronger variant", e => { e.Ultimate = true; return e; });
            Other("armor", e => { e.ArmorOff = true; return e; });
            Other("choice", e => { e.Choice = true; return e; });
            Other("target", e => { e.Target = 1; return e; });
            Other("state", e => { e.State = "Dash"; return e; });
            Other("pick", e => { e.GoalNumber = 1; return e; });
            Other("heading", e => { e.GoalHeading = 1; return e; });
            Other("goal x", e => { e.GoalX = 1f; return e; });
            Other("goal y", e => { e.GoalY = 1f; return e; });
            foreach (var other in others)
                T.Check(!EnemyWire.LooksSame(one, other.Value) && !EnemyWire.LooksSame(other.Value, one), other.Key);
            T.Check(EnemyWire.LooksSame(one, one), "the same");
            T.Check(EnemyWire.LooksSame(one, new EnemyStateEntry { State = "Idle", GoalX = 5f, GoalY = 5f }), "a goal that is no longer sent is no news");
            one.X = 0.001f; // less than a step on the wire
            T.Check(EnemyWire.LooksSame(one, new EnemyStateEntry { State = "Idle", HasGoal = true }), "as good as the same");
        }

        [Test]
        private static void NobodyLeftToAimAt()
        {
            var entry = new EnemyStateEntry { HasGoal = true, StateSeq = 4, GoalNumber = 3 };
            T.Check(entry.IsAimOf(4, 3, false) && !entry.IsAimOf(4, 2, false) && !entry.IsAimOf(5, 3, false), "that pick only");
            T.Check(entry.IsAimOf(4, 2, true) && entry.IsAimOf(4, 3, true) && !entry.IsAimOf(4, 4, true), "or a later one of the host");
        }

        [Test]
        private static void TextForTheLog()
        {
            T.Equal(" a~", ThrottledLog.Printable(" a~"), "first and last letter that can be shown");
            T.Equal("???", ThrottledLog.Printable("\u001f\u007f\n"), "others");
            T.Equal("aaaa", ThrottledLog.Printable("aaaa", 4), "as long as allowed");
            T.Equal("aaaa...", ThrottledLog.Printable("aaaaa", 4), "longer");
            ThrottledLog.Error("limits", "first");
            ThrottledLog.Error("limits", "second");
            ThrottledLog.Info("limits-3", "a", 2);
            ThrottledLog.Info("limits-3", "b", 2);
            ThrottledLog.Info("limits-3", "c", 2);
            var lines = Plugin.Log.Drain();
            T.Check(lines.Count(l => l.Contains("first")) == 1 && !lines.Any(l => l.Contains("second") || l.Contains("similar")), string.Join(" / ", lines));
            T.Equal(2, lines.Length - 1, "two of three");
        }
    }
}
