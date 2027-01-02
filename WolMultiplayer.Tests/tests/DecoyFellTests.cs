// Network/DecoyFellWire.cs
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class DecoyFellTests
    {
        private static DecoyChoice.One At(byte owner, float x, float y) => new DecoyChoice.One { Owner = owner, X = x, Y = y };

        [Test]
        private static void TheNewsIsChecked()
        {
            var news = new DecoyFell { Owner = 3, X = -5.8f, Y = 39f, Struck = true, FromX = -5.2f, FromY = 38f };
            byte[] good = DecoyFellWire.Write(news);
            T.Equal(news, DecoyFellWire.Read(good), "struck");
            var enemys = new DecoyFell { Owner = DecoyFell.Nobody, X = 1f, Y = 2f };
            T.Equal(enemys, DecoyFellWire.Read(DecoyFellWire.Write(enemys)), "an enemy's, not struck");
            T.Throws<InvalidDataException>(() => DecoyFellWire.Read(DecoyFellWire.Write(new DecoyFell { Owner = 4 })), "no such wizard");
            T.Throws<InvalidDataException>(() => DecoyFellWire.Read(DecoyFellWire.Write(new DecoyFell { X = float.NaN })), "no place");
            T.Throws<InvalidDataException>(() => DecoyFellWire.Read(DecoyFellWire.Write(new DecoyFell { Struck = true, FromY = float.PositiveInfinity })), "struck from nowhere");
            T.Throws<InvalidDataException>(() => DecoyFellWire.Read(good.Concat(new byte[1]).ToArray()), "extra byte");
            T.Throws<EndOfStreamException>(() => DecoyFellWire.Read(good.Take(good.Length - 1).ToArray()), "cut short");
            var stands = new DecoyFell { Owner = 1, X = 8f, Y = 38f, Stands = true };
            T.Equal(stands, DecoyFellWire.Read(DecoyFellWire.Write(stands)), "struck, and it stands");
            good[13] = 3;
            T.Throws<InvalidDataException>(() => DecoyFellWire.Read(good), "neither struck nor not");
        }

        [Test]
        private static void TheNewsSaysWhetherItBurstsToo()
        {
            foreach (bool struck in new[] { true, false })
            {
                var news = new DecoyFell { Owner = 1, X = 2f, Struck = struck, FromX = struck ? 3f : 0f, Bursts = true, BurstsIn = 0.18f };
                T.Equal(news, DecoyFellWire.Read(DecoyFellWire.Write(news)), "struck: " + struck);
            }
            byte[] good = DecoyFellWire.Write(new DecoyFell { Bursts = true });
            good[13] = 6;
            T.Throws<InvalidDataException>(() => DecoyFellWire.Read(good), "it stands and bursts");
            foreach (float never in new[] { -0.1f, LastBurst.Most + 1f, float.NaN })
                T.Throws<InvalidDataException>(() => DecoyFellWire.Read(DecoyFellWire.Write(new DecoyFell { Bursts = true, BurstsIn = never })), "in " + never);
        }

        // clear-view-versus-who 2027-01-01_23-23-08, 23.2 s: the host's clock ran out within the picture, the guest's, begun 0.03 s later, did not.
        [Test]
        private static void ItBurstsIfItsTimeRunsOutWhileItFallsApart()
        {
            const float Picture = 0.2333f;
            T.Check(LastBurst.In(false, 0.1f, Picture) == 0.1f, "the time that it has left");
            T.Check(LastBurst.In(false, 0.27f, Picture) == null, "gone before");
            T.Check(LastBurst.In(false, 1.1f, Picture) == null, "long before its end");
            float? last = LastBurst.In(false, Picture, Picture);
            T.Check(last != null && last <= Picture - LastBurst.Ahead, "at the very end: soon enough that every screen still has it");
            T.Check(LastBurst.In(true, 0f, Picture) == 0f, "it has burst already, and is hit while it goes");
            T.Check(LastBurst.In(false, 0.01f, 0.02f) == 0f, "a picture shorter than the margin");
            T.Check(LastBurst.In(false, 0f, 0f) == 0f, "no picture, and its time is up");
        }

        // spells-water 2026-12-27, 52.4 s: the two stood a tenth of a unit apart.
        [Test]
        private static void ItIsTheOneOfThisOwnerThatStandsThere()
        {
            var here = new List<DecoyChoice.One> { At(1, -5.8f, 39f), At(0, -0.7f, 39f), At(0, -5.71f, 38.99f) };
            T.Equal(2, DecoyChoice.Find(here, new DecoyFell { Owner = 0, X = -5.81f, Y = 38.98f }), "the nearest of this wizard's");
            T.Equal(1, DecoyChoice.Find(here, new DecoyFell { Owner = 0, X = -0.24f, Y = 39f }), "the second of an upgraded dash");
            T.Equal(-1, DecoyChoice.Find(here, new DecoyFell { Owner = 2, X = -5.81f, Y = 38.98f }), "that wizard has none");
            T.Equal(-1, DecoyChoice.Find(here, new DecoyFell { Owner = 0, X = 5f, Y = 39f }), "none stands there");
            T.Equal(-1, DecoyChoice.Find(here, new DecoyFell { Owner = DecoyFell.Nobody, X = -5.8f, Y = 39f }), "a frost rogue's is not a wizard's");
        }
    }
}
