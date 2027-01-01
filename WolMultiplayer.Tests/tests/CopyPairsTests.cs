using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CopyPairsTests
    {
        private static CopyPairs.Place At(float x, float y, float since = 0f, string key = "BlobMini") =>
            new CopyPairs.Place { Key = key, X = x, Y = y, Since = since };

        private static string Found(List<CopyPairs.Place> announced, List<CopyPairs.Place> copies, float now) =>
            string.Join(" ", CopyPairs.Find(announced, copies, now).Select(p => $"{p.Announced}-{p.Copy}").OrderBy(s => s, System.StringComparer.Ordinal));

        // Run enemies-super-2 of 2026-12-27: fifteen blobs split at once, here with one part each. The guest's copies
        // started one by one, up to 0.2 units off, and each went to the last announcement within 3 units: one was left over.
        private static readonly float[] Host =
        {
            269.08f, -268.22f, 270.33f, -268.12f, 271.08f, -270.11f, 270.58f, -270.16f, 270.39f, -270.91f, 269.95f, -271.17f, 270.09f, -271.65f, 270.04f, -272.57f,
            268.87f, -271.66f, 267.87f, -272.25f, 268.68f, -271.12f, 266.59f, -268.02f, 267.08f, -267.46f, 267.08f, -269.73f, 268.04f, -268.62f,
        };

        // The room gives the last boss his form in the frame after the one in which he starts.
        [Test]
        private static void ACopyIsBoundOnceItsFirstFrameIsOver()
        {
            T.Check(!CopyPairs.HasStarted(100, 100) && !CopyPairs.HasStarted(100, 101), "too early");
            T.Check(CopyPairs.HasStarted(100, 102) && CopyPairs.HasStarted(100, 900), "started");
        }

        [Test]
        private static void AHeapThatSplitsAtOnceIsPairedWhole()
        {
            var announced = new List<CopyPairs.Place>();
            var copies = new List<CopyPairs.Place>();
            for (int i = 0; i < Host.Length; i += 2)
            {
                announced.Add(At(Host[i], Host[i + 1]));
                copies.Add(At(Host[i] + 0.1f, Host[i + 1] + 0.05f));
            }
            T.Equal(string.Join(" ", Enumerable.Range(0, copies.Count).Select(i => $"{i}-{i}").OrderBy(s => s, System.StringComparer.Ordinal)),
                Found(announced, copies, 0f), "all at once");
            foreach (var copy in copies)
            {
                var pairs = CopyPairs.Find(announced, new List<CopyPairs.Place> { copy }, 0f);
                T.Equal(1, pairs.Count, "one copy, one announcement");
                T.Check(System.Math.Abs(announced[pairs[0].Announced].X - copy.X) < 0.11f, "its own place");
                announced.RemoveAt(pairs[0].Announced);
            }
        }

        [Test]
        private static void TheNearestGoFirst()
        {
            // The first announced is also near the second one's copy.
            T.Equal("0-0 1-1", Found(new List<CopyPairs.Place> { At(1f, 0f), At(2f, 0f) }, new List<CopyPairs.Place> { At(-0.5f, 0f), At(2f, 0f) }, 0f), "pairs");
        }

        [Test]
        private static void FarApartOnlyWhenBothHaveWaited()
        {
            var far = At(4f, 0f, 10f);
            foreach (var (since, now, found) in new[] { (10f, 10.99f, ""), (10f, 11f, "0-0"), (10.5f, 11f, ""), (10.5f, 11.5f, "0-0") })
            {
                T.Equal(found, Found(new List<CopyPairs.Place> { far }, new List<CopyPairs.Place> { At(0f, 0f, since) }, now), $"copy since {since}, now {now}");
                T.Equal(found, Found(new List<CopyPairs.Place> { At(0f, 0f, since) }, new List<CopyPairs.Place> { far }, now), $"announced since {since}, now {now}");
            }
            T.Equal("0-0", Found(new List<CopyPairs.Place> { At(CopyPairs.Range, 0f, 10f) }, new List<CopyPairs.Place> { At(0f, 0f, 10f) }, 10f), "at the edge of the range");
        }

        [Test]
        private static void NeverAnotherKindAndNobodyTwice()
        {
            T.Equal("", Found(new List<CopyPairs.Place> { At(0f, 0f) }, new List<CopyPairs.Place> { At(0f, 0f, 0f, "Blob") }, 9f), "another kind");
            T.Equal(1, CopyPairs.Find(new List<CopyPairs.Place> { At(0f, 0f), At(1f, 0f) }, new List<CopyPairs.Place> { At(0f, 0f) }, 9f).Count, "one copy for two");
            T.Equal("", Found(new List<CopyPairs.Place>(), new List<CopyPairs.Place> { At(0f, 0f) }, 9f), "nothing announced");
        }
    }
}
