using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // spells-versus-water-host 2027-01-01_22-33-27, 211.7 s: a water minion burst a picture after its death, where the guest's body had gone back to.
    internal static class DeathPlaceTests
    {
        private static bool Counts(DeathPlace place, int frame, out float x) => place.Counts(frame, out x, out _);

        [Test]
        private static void ThePictureOfADeathIsLookedAtInTheSameFrameOrTheNext()
        {
            var place = new DeathPlace();
            place.Told(21.56f, -20.90f, 500);
            T.Check(place.Counts(500, out float x, out float y) && x == 21.56f && y == -20.90f, "the same frame");
            T.Check(place.Counts(501, out x, out y) && x == 21.56f && y == -20.90f, "the next: the stream is shown after the pictures");
        }

        [Test]
        private static void LaterTheBodyIsWhereItGlides()
        {
            var place = new DeathPlace();
            place.Told(21.56f, -20.90f, 500);
            T.Check(!Counts(place, 502, out _) && !Counts(place, 900, out _), "a part of the picture that comes later goes by the body");
        }

        [Test]
        private static void WithoutAWordOfThePlaceTheBodyCounts() => T.Check(!Counts(new DeathPlace(), 0, out _) && !Counts(new DeathPlace(), 1, out _), "nothing was told");
    }
}
