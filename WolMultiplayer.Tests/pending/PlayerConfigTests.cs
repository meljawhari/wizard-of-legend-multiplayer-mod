// PlayerConfig v8 (PLAN 2.2 item 6, Network/PlayerConfigCodec.cs from W1-B), built in once W1-B
// is merged: [u8 slot][str outfit<=64][u8 upgraded][u8 n<=8]{[str skillId<=64][u8 signature, upgraded]}[spare arcana][str relicId<=64][str name<=32][u8 number][str powers<=64][u8 dragons<=31].
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PlayerConfigTests
    {
        private static byte[] Wire(string outfit, int skills, string skill, string relic, string name, bool upgraded = false, string powers = "Hope+", byte dragons = 5)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((byte)2);
            w.Write(outfit);
            w.Write(upgraded);
            w.Write((byte)skills);
            for (int i = 0; i < skills; i++) { w.Write(skill); w.Write((byte)(i == 3 ? 1 : i == 4 ? 2 : 0)); }
            w.Write("Spare");
            w.Write((byte)2);
            w.Write(relic);
            w.Write(name);
            w.Write((byte)200);
            w.Write((ushort)40000);
            w.Write(powers);
            w.Write(dragons);
            w.Flush();
            return ms.ToArray();
        }

        private static string Long(int n) => new string('x', n);

        private static void Same(PlayerConfig a, PlayerConfig b, string what)
        {
            T.Equal(a.Slot, b.Slot, what + " slot");
            T.Check(a.Outfit == b.Outfit && a.OutfitUpgraded == b.OutfitUpgraded, what + " outfit");
            T.Check(a.Arcana.SequenceEqual(b.Arcana), what + " arcana");
            T.Equal(a.Stock, b.Stock, what + " spare arcana");
            T.Equal(a.Relic, b.Relic, what + " relic");
            T.Equal(a.DisplayName, b.DisplayName, what + " name");
            T.Equal(a.Number, b.Number, what + " number");
            T.Equal(a.After, b.After, what + " last input before it");
            T.Equal(a.Powers, b.Powers, what + " powers");
            T.Equal(a.Dragons, b.Dragons, what + " dragons");
        }

        [Test]
        private static void WireLayout()
        {
            var want = Wire("Hope", 6, "Dash", "Relic", "", upgraded: true);
            var c = PlayerConfig.Parse(want);
            T.Equal((byte)2, c.Slot, "slot");
            T.Check(c.Outfit == "Hope" && c.OutfitUpgraded, "outfit");
            T.Equal("Dash", c.Arcana[5].Id, "skill 5");
            T.Equal("Dash|Dash|Dash|Dash!|Dash+|Dash", string.Join("|", c.Arcana), "flags");
            T.Equal("Spare+", c.Stock.ToString(), "spare arcana");
            T.Equal("Relic", c.Relic, "relic");
            T.Equal((byte)200, c.Number, "number");
            T.Equal("Hope+", c.Powers, "powers");
            T.Equal((byte)5, c.Dragons, "dragons");
            T.Throws<InvalidDataException>(() => PlayerConfig.Parse(Wire("Hope", 6, "Dash", "Relic", "", dragons: 32)), "a sixth dragon");
            T.Check(want.SequenceEqual(c.Serialize()), "re-encoded frame differs");
        }

        // The others are told only of what differs from the last word (PlayerConfigSync.SendOwn).
        [Test]
        private static void AnotherDragonIsNews() =>
            T.Check(new PlayerConfig { Dragons = 1 }.ToString() != new PlayerConfig().ToString() && new PlayerConfig { Dragons = 1 }.ToString() != new PlayerConfig { Dragons = 3 }.ToString(), "dragons");

        [Test]
        private static void RoundTrips()
        {
            var empty = new PlayerConfig();
            Same(empty, PlayerConfig.Parse(empty.Serialize()), "empty");
            var max = new PlayerConfig { Slot = 255, Outfit = Long(64), OutfitUpgraded = true, Relic = new string('\u20ac', 64), DisplayName = Long(32), Powers = Long(64), Dragons = DragonNames.All };
            for (int i = 0; i < PlayerConfig.SkillSlots; i++) max.Arcana[i] = new RunArcana { Id = Long(64), Signature = true, Upgraded = true };
            max.Stock = max.Arcana[0];
            var bytes = max.Serialize();
            T.Check(bytes.Length <= MsgPolicy.HostInboundMax, $"largest config is {bytes.Length} bytes, the gate takes {MsgPolicy.HostInboundMax}");
            Same(max, PlayerConfig.Parse(bytes), "max");
            // Up to 8 skills may arrive; the ones past the wizard's slots are dropped.
            T.Equal("Dash", PlayerConfig.Parse(Wire("o", 8, "Dash", "", "")).Arcana[5].Id, "8 skills");
            T.Equal("", PlayerConfig.Parse(Wire("o", 0, "", "", "")).Arcana[0].Id, "no skills");
        }

        [Test]
        private static void BadInput()
        {
            foreach (var (what, data) in new[]
            {
                ("outfit of 65", Wire(Long(65), 0, "", "", "")), ("9 skills", Wire("o", 9, "s", "", "")),
                ("skill of 65", Wire("o", 1, Long(65), "", "")), ("relic of 65", Wire("o", 0, "", Long(65), "")),
                ("name of 33", Wire("o", 0, "", "", Long(33))), ("trailing byte", Wire("o", 0, "", "", "").Concat(new byte[1]).ToArray()),
                ("powers of 65", Wire("o", 0, "", "", "", powers: Long(65))),
                ("endless string length", new byte[] { 1, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F }),
            })
                T.Throws<InvalidDataException>(() => PlayerConfig.Parse(data), what);

            var valid = Wire("Hope", 4, "Dash", "Relic", "name");
            for (int len = 0; len < valid.Length; len++)
            {
                var cut = Hostile.Cut(valid, len);
                T.Throws<EndOfStreamException>(() => PlayerConfig.Parse(cut), $"cut to {len}/{valid.Length}");
            }

            var bad = new Hostile();
            foreach (var (data, what) in Hostile.Random(901, 3000, 300).Concat(Hostile.Mutated(902, 5000, valid)))
                bad.Run(() => PlayerConfig.Parse(data), what);
            T.Check(!bad.Any, "PlayerConfig noise: " + bad);
        }
    }
}
