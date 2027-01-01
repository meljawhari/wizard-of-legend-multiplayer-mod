// Network/TrapSprungWire.cs
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class TrapSprungTests
    {
        [Test]
        private static void TheNewsIsChecked()
        {
            var news = new SprungMessage { NewFloor = true, Traps = { new Sprung { Kind = SprungKind.Trap, X = 35f, Y = -28f }, new Sprung { Kind = SprungKind.IceTrap, X = -1f, Y = 2f } } };
            byte[] good = TrapSprungWire.Write(news);
            var read = TrapSprungWire.Read(good);
            T.Check(read.NewFloor && !read.Earlier, "flags");
            T.Check(read.Traps.SequenceEqual(news.Traps), "traps");
            T.Throws<InvalidDataException>(() => TrapSprungWire.Read(good.Concat(new byte[1]).ToArray()), "extra byte");
            T.Throws<InvalidDataException>(() => TrapSprungWire.Read(good.Take(good.Length - 1).ToArray()), "cut short");
            T.Throws<InvalidDataException>(() => TrapSprungWire.Read(TrapSprungWire.Write(new SprungMessage { Traps = { new Sprung { X = float.NaN } } })), "no place");
            T.Throws<InvalidDataException>(() => TrapSprungWire.Read(TrapSprungWire.Write(new SprungMessage { Traps = { new Sprung { Kind = (SprungKind)3 } } })), "no such kind");
            good[0] = 4;
            T.Throws<InvalidDataException>(() => TrapSprungWire.Read(good), "no such flag");
            var many = new SprungMessage();
            for (int i = 0; i <= TrapSprungWire.MaxTraps; i++) many.Traps.Add(new Sprung());
            T.Throws<InvalidDataException>(() => TrapSprungWire.Read(TrapSprungWire.Write(many)), "too many");
        }

        [Test]
        private static void ATrapGoesOffAgainWhenItsLastTurnIsOverHere()
        {
            T.Equal(SprungTrap.Step.Show, SprungTrap.Next(SprungKind.Trap, true, false, 0f), "at once");
            T.Equal(SprungTrap.Step.Wait, SprungTrap.Next(SprungKind.Trap, true, true, 0.1f), "it still gasses");
            T.Equal(SprungTrap.Step.Show, SprungTrap.Next(SprungKind.Trap, true, true, SprungTrap.BusySec), "it starts anew all the same");
            T.Equal(SprungTrap.Step.Forget, SprungTrap.Next(SprungKind.Trap, true, false, SprungTrap.LostSec), "heard of while the floor was loading");
            T.Equal(SprungTrap.Step.Wait, SprungTrap.Next(SprungKind.Trap, false, false, 0.1f), "not there yet");
            T.Equal(SprungTrap.Step.Forget, SprungTrap.Next(SprungKind.Trap, false, false, SprungTrap.LostSec), "not there at all");
        }

        [Test]
        private static void NewsThatWaitsHasALimit()
        {
            var waiting = new System.Collections.Generic.List<int>();
            for (int i = 0; i < 10 * SprungTrap.MostKept; i++) SprungTrap.Keep(waiting, i);
            T.Equal(SprungTrap.MostKept, waiting.Count, "no more than that");
            T.Equal(9 * SprungTrap.MostKept, waiting[0], "the oldest went");
            T.Equal(10 * SprungTrap.MostKept - 1, waiting[waiting.Count - 1], "the newest stayed");
            T.Check(SprungTrap.MostKept >= TrapSprungWire.MaxTraps, "a whole message has room");
        }

        [Test]
        private static void SpikesAreWaitedForAndComeOutOnce()
        {
            T.Equal(SprungTrap.Step.Wait, SprungTrap.Next(SprungKind.Spikes, false, false, 5f), "the floor is still being made");
            T.Equal(SprungTrap.Step.Show, SprungTrap.Next(SprungKind.Spikes, true, false, 5f), "there they are");
            T.Equal(SprungTrap.Step.Forget, SprungTrap.Next(SprungKind.Spikes, true, true, 0f), "out already");
            T.Equal(SprungTrap.Step.Forget, SprungTrap.Next(SprungKind.Spikes, false, false, SprungTrap.SpikesSec), "never came");
            T.Equal(SprungTrap.Step.Show, SprungTrap.Next(SprungKind.IceTrap, true, false, 0f), "an ice trap");
        }
    }
}
