// Network/CloudCount.cs: the missiles of a homing ultimate's cloud, counted from the same cast on every screen.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CloudCountTests
    {
        private static int? In(CloudCount own, CloudCount host, int made) => own.InOwn(host.First, host.Last, host.AtLast, (byte)made);

        private static CloudCount Cloud(ushort cast, ushort longerBy = 0, byte at = 0)
        {
            var cloud = CloudCount.BeganBy(cast);
            if (longerBy != 0) cloud.GoesOnBy(longerBy, at);
            return cloud;
        }

        [Test]
        private static void TheSameCloudCountsAsItIs()
        {
            T.Equal(9, In(Cloud(1), Cloud(1), 9), "one cast");
            T.Equal(30, In(Cloud(1, 2, 19), Cloud(1, 2, 21), 30), "a second one made it last longer on both, two missiles apart");
            T.Equal(22, In(Cloud(1), Cloud(1, 2, 21), 22), "that one is still to come here");
        }

        [Test]
        private static void AnotherCloudIsNotMeant()
        {
            T.Check(In(Cloud(2), Cloud(1), 21) == null, "the host's cloud before this one: 21 missiles were made at once");
            T.Check(In(Cloud(1), Cloud(2), 1) == null, "the host's next one");
        }

        // A cloud is there for longer than 256 inputs. In one byte the cast that many inputs later had the name of the one that began it, and its missiles were counted into the old cloud.
        [Test]
        private static void ACast256InputsLaterIsAnother()
        {
            ushort first = HunterNumbers.Cast(4931, 1), later = HunterNumbers.Cast(4931 + 256, 1);
            T.Check(In(Cloud(first), Cloud(later), 5) == null, "another cloud");
            T.Check(In(Cloud(first, 5000, 19), Cloud(later, 5000 + 256, 21), 30) == null, "nor by the casts that made them last longer");
        }

        [Test]
        private static void ACastNearTheEndIsCountedFromThere()
        {
            T.Equal(6, In(Cloud(2), Cloud(1, 2, 20), 26), "it went on there, and a new cloud began here");
            T.Equal(26, In(Cloud(1, 2, 20), Cloud(2), 6), "the other way round");
            T.Equal(6, In(Cloud(2, 3, 9), Cloud(1, 2, 20), 26), "a third cast is here already");
            T.Equal(15, In(Cloud(2, 3, 9), Cloud(1, 3, 30), 36), "and there: from the last one that both had");
        }
    }
}
