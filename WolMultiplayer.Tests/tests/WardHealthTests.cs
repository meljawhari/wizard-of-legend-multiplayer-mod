// Network/WardHealthWire.cs
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WardHealthTests
    {
        [Test]
        private static void WhatIsLeftOfAWardComesAcross()
        {
            var news = new WardLeft { Owner = 3, X = -5.8f, Y = 39f, Number = -7, Health = 30 };
            byte[] good = WardHealthWire.Write(news);
            T.Equal(news, WardHealthWire.Read(good), "struck");
            var fell = new WardLeft { Owner = 0, X = 1f };
            T.Equal(fell, WardHealthWire.Read(WardHealthWire.Write(fell)), "it falls");
            T.Throws<InvalidDataException>(() => WardHealthWire.Read(WardHealthWire.Write(new WardLeft { Owner = 4 })), "no such wizard");
            T.Throws<InvalidDataException>(() => WardHealthWire.Read(WardHealthWire.Write(new WardLeft { Y = float.NaN })), "no place");
            T.Throws<InvalidDataException>(() => WardHealthWire.Read(good.Concat(new byte[1]).ToArray()), "extra byte");
            T.Throws<EndOfStreamException>(() => WardHealthWire.Read(good.Take(good.Length - 1).ToArray()), "cut short");
        }

        // At the end of both messages: of a ward and of a likeness of ice.
        [Test]
        private static void TheNumberAndTheLookOfTheBlowsGoWithIt()
        {
            ushort Look(byte element) => new HitLook { Element = element, Critical = true, Spark = SparkSize.Large, From = 40 }.Bits;
            var number = new HitNumber { Damage = 70000, Color = NumberColor.Reduced, Shielded = true, Critical = true, FromLeft = true, Icon = 2, Size = 200 };
            var blows = new Blows { HasNumber = true, Number = number, Looks = new List<ushort> { Look(2), Look(9) } };
            byte[] good = WardHealthWire.Write(new WardLeft { Owner = 1, Health = 30, Blows = blows });
            foreach (var read in new[] { WardHealthWire.Read(good).Blows, DecoyFellWire.Read(DecoyFellWire.Write(new DecoyFell { Owner = 1, Struck = true, Blows = blows })).Blows })
            {
                T.Check(read.HasNumber, "it has a number");
                T.Equal(number, read.Number, "the number");
                T.Equal("2 9", string.Join(" ", read.Looks!.Select(look => HitLook.Of(look).Element.ToString()).ToArray()), "the looks");
            }
            T.Check(!WardHealthWire.Read(WardHealthWire.Write(new WardLeft { Health = 30 })).Blows.HasNumber, "none");
            byte[] Of(Blows some) => WardHealthWire.Write(new WardLeft { Blows = some });
            T.Throws<InvalidDataException>(() => WardHealthWire.Read(Of(new Blows { HasNumber = true, Number = new HitNumber { Color = NumberColor.Heal } })), "a heal");
            T.Throws<InvalidDataException>(() => WardHealthWire.Read(Of(new Blows { HasNumber = true, Number = new HitNumber { Icon = 3 } })), "no such icon");
            T.Throws<InvalidDataException>(() => WardHealthWire.Read(Of(new Blows { HasNumber = true, Number = new HitNumber { Damage = -1 } })), "less than nothing");
            T.Throws<InvalidDataException>(() => WardHealthWire.Read(Of(new Blows { Looks = new List<ushort> { (ushort)(HitLook.MostElement + 1 ^ 15) } })), "no such element");
            T.Throws<EndOfStreamException>(() => WardHealthWire.Read(good.Take(good.Length - 1).ToArray()), "cut short");
            var many = Enumerable.Repeat(Look(2), BlowsWire.MostLooks + 5).ToList();
            byte[] full = Of(new Blows { Looks = many });
            T.Equal(BlowsWire.MostLooks, WardHealthWire.Read(full).Blows.Looks!.Count, "no more than so many");
            full[full.Length - 2 * BlowsWire.MostLooks - 1]++;
            T.Throws<InvalidDataException>(() => WardHealthWire.Read(full.Concat(new byte[2]).ToArray()), "too many");
        }

        // Two wards of one wizard: with less cooldown the second is set down beside the first. Somebody who came back has wards without a number.
        [Test]
        private static void ItIsTheWardWithThatNumber()
        {
            DecoyChoice.One Ward(float x, int number, byte owner = 1) => new DecoyChoice.One { Owner = owner, X = x, Number = number };
            var two = new List<DecoyChoice.One> { Ward(0f, 11), Ward(1f, 12) };
            T.Equal(1, DecoyChoice.Find(two, new DecoyFell { Owner = 1, Number = 12 }), "the second, though the first stands at the place");
            T.Equal(-1, DecoyChoice.Find(two, new DecoyFell { Owner = 1, Number = 13 }), "one that is over here");
            var back = new List<DecoyChoice.One> { Ward(0f, 0), Ward(0f, 0, 2) };
            T.Equal(1, DecoyChoice.Find(back, new DecoyFell { Owner = 2, X = 0.3f, Number = 12 }), "without a number: the one of its owner");
        }
    }
}
