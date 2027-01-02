// Network/FloorLootWire.cs: loot on the floor, and what a guest asks the host to drop.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FloorLootWireTests
    {
        private static FloorDrop Coin() => new FloorDrop
        {
            Id = 0x1234, Kind = FloorDropKind.Gold, Hops = true, X = 1f, Y = -2f, RestX = 3.5f, RestY = 0f, Coin = 2
        };

        private static FloorDrop Card() => new FloorDrop
        {
            Id = 7, Kind = FloorDropKind.Skill, HasLifeTime = true, X = 5f, Y = 6f, RestX = 5f, RestY = 6f, Name = "NewFireballSignature"
        };

        private static FloorLootMessage Message(params FloorDrop[] drops)
        {
            var message = new FloorLootMessage();
            message.Drops.AddRange(drops);
            return message;
        }

        private static bool Same(FloorDrop a, FloorDrop b) =>
            a.Id == b.Id && a.Kind == b.Kind && a.Hops == b.Hops && a.HasLifeTime == b.HasLifeTime && a.X == b.X && a.Y == b.Y &&
            a.RestX == b.RestX && a.RestY == b.RestY && a.Coin == b.Coin && a.Name == b.Name;

        [Test]
        private static void RoundTrip()
        {
            foreach (bool reset in new[] { false, true })
                foreach (bool lying in new[] { false, true })
                {
                    var message = Message(Coin(), Card(),
                        new FloorDrop { Id = 1, Kind = FloorDropKind.Health }, new FloorDrop { Id = 3, Kind = FloorDropKind.Platinum },
                        new FloorDrop { Id = 4, Kind = FloorDropKind.Mana, X = -4.5f, Y = -3.5f, RestX = -4.5f, RestY = -3.5f },
                        new FloorDrop { Id = ushort.MaxValue, Kind = FloorDropKind.Relic, Name = new string('x', FloorLootWire.MaxName) });
                    message.Reset = reset;
                    message.AlreadyLying = lying;
                    message.Gone.Add(new FloorGone { Id = 9, Taker = 3 });
                    message.Gone.Add(new FloorGone { Id = 10, Taker = FloorLootWire.Nobody });
                    var back = FloorLootWire.Read(FloorLootWire.Write(message));
                    T.Check(back.Reset == reset && back.AlreadyLying == lying, "flags");
                    T.Check(back.Gone.SequenceEqual(message.Gone), "gone");
                    T.Equal(message.Drops.Count, back.Drops.Count, "number of drops");
                    for (int i = 0; i < back.Drops.Count; i++) T.Check(Same(message.Drops[i], back.Drops[i]), message.Drops[i].Kind + " changed on the way");
                }
        }

        [Test]
        private static void LayoutIsFixed()
        {
            var message = Message(Coin());
            message.Gone.Add(new FloorGone { Id = 0x0102, Taker = 1 });
            byte[] expected = { 0, 1, 2, 1, 1, 1, 0x34, 0x12, 0x10, 0, 0, 0x80, 0x3F, 0, 0, 0, 0xC0, 0, 0, 0x60, 0x40, 0, 0, 0, 0, 2 };
            T.Check(FloorLootWire.Write(message).SequenceEqual(expected), "bytes differ from the documented format");
            byte[] request = { 1, 1, 0 };
            T.Check(FloorLootWire.WriteRequest(new FloorRequest { Kind = FloorRequestKind.Doctor, Arg = 1 }).SequenceEqual(request), "request");
        }

        [Test]
        private static void FullMessageIsSmall()
        {
            var message = Message(Enumerable.Range(0, FloorLootWire.MaxDrops).Select(_ => Coin()).ToArray());
            for (int i = 0; i < FloorLootWire.MaxGone; i++) message.Gone.Add(new FloorGone { Id = (ushort)i, Taker = 0 });
            byte[] data = FloorLootWire.Write(message);
            T.Check(data.Length < 2200, data.Length + " bytes");
            T.Equal(FloorLootWire.MaxDrops, FloorLootWire.Read(data).Drops.Count, "all drops");
        }

        [Test]
        private static void InvalidContentIsRefused()
        {
            void Refused(FloorLootMessage message, string what)
            {
                byte[] data = FloorLootWire.Write(message);
                T.Throws<InvalidDataException>(() => FloorLootWire.Read(data), what);
            }
            void Spoilt(Action<FloorDrop> spoil, string what)
            {
                var coin = Coin();
                spoil(coin);
                Refused(Message(coin), what);
            }
            Spoilt(d => d.Kind = (FloorDropKind)4, "soul");
            Spoilt(d => d.Kind = (FloorDropKind)7, "unknown kind");
            Spoilt(d => d.Kind = (FloorDropKind)0x40, "unknown flag");
            Spoilt(d => d.X = float.NaN, "NaN");
            Spoilt(d => d.RestY = float.PositiveInfinity, "infinity");
            Spoilt(d => d.Coin = 3, "unknown coin");
            Spoilt(d => d.Kind = FloorDropKind.Relic, "relic without a name");
            Spoilt(d => { d.Kind = FloorDropKind.Relic; d.Name = new string('x', 65); }, "long name");
            Spoilt(d => { d.Kind = FloorDropKind.Relic; d.Name = new string('x', 300); }, "very long name");
            Refused(Message(Enumerable.Range(0, FloorLootWire.MaxDrops + 1).Select(_ => Coin()).ToArray()), "too many drops");
            var gone = new FloorLootMessage();
            gone.Gone.Add(new FloorGone { Taker = 4 });
            Refused(gone, "taker 4");
            T.Throws<InvalidDataException>(() => FloorLootWire.Read(new byte[] { 4, 0, 0 }), "unknown message flag");
            T.Throws<InvalidDataException>(() => FloorLootWire.Read(new byte[] { 0, 0, 0, 0 }), "extra byte");
        }

        [Test]
        private static void Requests()
        {
            var good = new[]
            {
                new FloorRequest { Kind = FloorRequestKind.DropRelic, Relic = "DoctorVial" },
                new FloorRequest { Kind = FloorRequestKind.Doctor, Arg = 1 },
                new FloorRequest { Kind = FloorRequestKind.Banker },
                new FloorRequest { Kind = FloorRequestKind.Tailor }
            };
            foreach (var request in good)
            {
                var back = FloorLootWire.ReadRequest(FloorLootWire.WriteRequest(request));
                T.Check(back.Kind == request.Kind && back.Arg == request.Arg && back.Relic == request.Relic, request.Kind + " changed on the way");
            }
            var bad = new[]
            {
                new FloorRequest { Kind = FloorRequestKind.DropRelic },
                new FloorRequest { Kind = FloorRequestKind.DropRelic, Relic = new string('x', 65) },
                new FloorRequest { Kind = FloorRequestKind.DropRelic, Arg = 1, Relic = "x" },
                new FloorRequest { Kind = FloorRequestKind.Doctor, Arg = 2 },
                new FloorRequest { Kind = FloorRequestKind.Banker, Relic = "x" },
                new FloorRequest { Kind = FloorRequestKind.Banker, Arg = 1 },
                new FloorRequest { Kind = FloorRequestKind.Tailor, Arg = 1 },
                new FloorRequest { Kind = (FloorRequestKind)4 }
            };
            foreach (var request in bad)
                T.Throws<InvalidDataException>(() => FloorLootWire.ReadRequest(FloorLootWire.WriteRequest(request)), $"{request.Kind} {request.Arg}");
            T.Throws<InvalidDataException>(() => FloorLootWire.ReadRequest(new byte[] { 2, 0, 0, 0 }), "extra byte");
        }

        [Test]
        private static void CutOrRandomBytesNeverDoMoreThanThrow()
        {
            byte[] whole = FloorLootWire.Write(Message(Coin(), Card()));
            byte[] request = FloorLootWire.WriteRequest(new FloorRequest { Relic = "DoctorVial" });
            for (int length = 0; length < whole.Length; length++) OnlyIo(() => FloorLootWire.Read(whole.Take(length).ToArray()), true);
            for (int length = 0; length < request.Length; length++) OnlyIo(() => FloorLootWire.ReadRequest(request.Take(length).ToArray()), true);
            var random = new Random(1);
            for (int i = 0; i < 20000; i++)
            {
                var data = new byte[random.Next(80)];
                random.NextBytes(data);
                OnlyIo(() => FloorLootWire.Read(data), false);
                OnlyIo(() => FloorLootWire.ReadRequest(data), false);
            }
        }

        private static void OnlyIo(Action read, bool mustThrow)
        {
            try { read(); }
            catch (Exception e) when (e is IOException || e is InvalidDataException) { T.Checks++; return; }
            catch (Exception e) { T.Check(false, "threw " + e.GetType().Name); return; }
            T.Check(!mustThrow, "a cut message was accepted");
        }
    }
}
