using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PingEmoteTests
    {
        [Test]
        private static void RoundTrip()
        {
            var data = PingEmoteCodec.Encode(2, 4, -12.5f, 340f);
            T.Equal(PingEmoteCodec.Length, data.Length, "length");
            T.Check(PingEmoteCodec.TryDecode(data, out byte slot, out byte kind, out float x, out float y), "decodes");
            T.Check(slot == 2 && kind == 4 && x == -12.5f && y == 340f, "same values");
        }

        [Test]
        private static void BadPayloadsRefused()
        {
            T.Check(!Decodes(new byte[0]), "empty");
            T.Check(!Decodes(new byte[PingEmoteCodec.Length - 1]), "short");
            T.Check(!Decodes(new byte[PingEmoteCodec.Length + 1]), "long");
            T.Check(!Decodes(PingEmoteCodec.Encode(1, PingEmoteCodec.EmoteCount + 1, 0f, 0f)), "unknown kind");
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e9f })
            {
                T.Check(!Decodes(PingEmoteCodec.Encode(1, 0, bad, 0f)), "x " + bad);
                T.Check(!Decodes(PingEmoteCodec.Encode(1, 0, 0f, bad)), "y " + bad);
            }
        }

        [Test]
        private static void LimitAllowsABurstThenOneAtATime()
        {
            var limit = new RateLimit(3, 1f);
            int taken = 0;
            for (int i = 0; i < 100; i++) if (limit.TryTake(10f)) taken++;
            T.Equal(3, taken, "burst");
            T.Check(!limit.TryTake(10.5f), "nothing after half a refill");
            T.Check(limit.TryTake(11.01f), "one after a refill");
            T.Check(!limit.TryTake(11.02f), "only one");
            taken = 0;
            for (int i = 0; i < 100; i++) if (limit.TryTake(1000f)) taken++;
            T.Equal(3, taken, "saving up never exceeds the burst");
        }

        private static bool Decodes(byte[] data) =>
            PingEmoteCodec.TryDecode(data, out _, out _, out _, out _);
    }
}
