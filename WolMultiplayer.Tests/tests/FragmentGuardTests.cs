using System;
using System.Linq;
using System.Net;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // ISSUES 163. With the library itself: UdpTransportTests.
    internal static class FragmentGuardTests
    {
        private static byte[] Part(int group, int part, int parts, int size = 40)
        {
            var packet = new byte[size];
            packet[0] = 0x80 | 1 | 1 << 5;
            packet[1] = 9; // sequence
            packet[3] = 2; // channel
            BitConverter.GetBytes((ushort)group).CopyTo(packet, 4);
            BitConverter.GetBytes((ushort)part).CopyTo(packet, 6);
            BitConverter.GetBytes((ushort)parts).CopyTo(packet, 8);
            return packet;
        }

        private static byte[] Merge(params byte[][] packets) =>
            new byte[] { 12 }.Concat(packets.SelectMany(p => BitConverter.GetBytes((ushort)p.Length).Concat(p))).ToArray();

        private static void IsHarmless(byte[] d, int at, string what)
        {
            T.Check((d[at] & 0x80) == 0 && d[at + 4] == 0xFF, what + ": a single message that nothing accepts");
            T.Check((d[at] & 0x7F) == (1 | 1 << 5) && d[at + 1] == 9 && d[at + 3] == 2, what + ": the library can still confirm it");
        }

        [Test]
        private static void OnlyTheLargestClaimsAreTamed()
        {
            var honest = Part(3, 2, 3);
            var before = (byte[])honest.Clone();
            T.Check(FragmentGuard.Tame(honest, honest.Length) && honest.SequenceEqual(before), "an honest part is as it was");
            foreach (int parts in new[] { FragmentGuard.MostParts + 1, 65535 })
            {
                var claim = Part(3, 0, parts);
                T.Check(FragmentGuard.Tame(claim, claim.Length), "passed on");
                IsHarmless(claim, 0, parts + " parts");
            }
            var late = Part(0x1234, 0, 2);
            FragmentGuard.Tame(late, late.Length);
            T.Equal((ushort)4, BitConverter.ToUInt16(late, 4), "few groups");
        }

        [Test]
        private static void PacketsInsideAPacketToo()
        {
            var single = new byte[] { 1, 0, 0, 0, 5, 6 };
            var merged = Merge(single, Part(1, 0, 65535), single);
            T.Check(FragmentGuard.Tame(merged, merged.Length), "passed on");
            IsHarmless(merged, 1 + 2 + single.Length + 2, "inside");
            T.Check(!FragmentGuard.Tame(Merge(Merge(Part(1, 0, 65535))), 45), "one inside the other: not the library's");
        }

        [Test]
        private static void NoiseIsNoTrouble()
        {
            var random = new Random(163);
            for (int i = 0; i < 50000; i++)
            {
                var noise = new byte[random.Next(0, 60)];
                random.NextBytes(noise);
                if (noise.Length > 0 && i % 2 == 0) noise[0] = 12;
                FragmentGuard.Tame(noise, noise.Length);
            }
            T.Check(!FragmentGuard.Tame(new byte[0], 0), "empty");
            T.Check(!FragmentGuard.Tame(new byte[] { 12, 9, 0, 1 }, 4), "claims more than there is");
            T.Check(!FragmentGuard.Tame(new byte[] { 12, 0, 0 }, 3), "nothing inside");
        }

        [Test]
        private static void AProofIsForOneAddressAndAWhile()
        {
            var proof = new AddressProof();
            var a = IPAddress.Parse("10.0.0.1");
            byte[] p = proof.For(a, 1000);
            T.Check(proof.IsRight(p, a, 1000) && proof.IsRight(p, a, 31000), "its own address, for at least half a minute");
            T.Check(!proof.IsRight(p, a, 61000), "not for ever");
            T.Check(!proof.IsRight(p, IPAddress.Parse("10.0.0.2"), 1000), "another address");
            T.Check(!proof.IsRight(new byte[0], a, 1000) && !proof.IsRight(new byte[8], a, 1000), "none, or made up");
            T.Check(!new AddressProof().IsRight(p, a, 1000), "another host");
        }
    }
}
