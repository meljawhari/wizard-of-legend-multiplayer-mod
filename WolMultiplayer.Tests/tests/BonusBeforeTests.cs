// Network/BonusBefore.cs: the speed of the relic MoveSpeedUpPerCD after a cast that the host's wizard never made
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BonusBeforeTests
    {
        private static CastId Cast(ushort press, byte number = 1) => new CastId { Skill = 0, Press = press, Number = number };

        private static string Without(BonusBefore casts, ushort press, float now) =>
            casts.NeverWas(cast => cast.Press == press, now, out float value, out float left) ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F2} for {1:F1}", value, left) : "no change";

        [Test]
        private static void WithoutTheCastThereIsNone()
        {
            var casts = new BonusBefore();
            casts.Begins(Cast(50), 0.12f, 0f, 10f);
            T.Equal("0.00 for 0.0", Without(casts, 50, 10.1f), "what the relic remembers of a bonus that is over is none");
            T.Equal("no change", Without(casts, 50, 10.2f), "said again");
        }

        [Test]
        private static void TheOneOfAnEarlierCastRunsOnForItsOwnTime()
        {
            var casts = new BonusBefore();
            casts.Begins(Cast(50), 0f, 0f, 10f);
            casts.Begins(Cast(60), 0.24f, 1.5f, 11f);
            T.Equal("0.24 for 1.3", Without(casts, 60, 11.2f), "as if there had been one cast");
        }

        [Test]
        private static void ItEndsIfItsTimeIsUpMeanwhile()
        {
            var casts = new BonusBefore();
            casts.Begins(Cast(60), 0.24f, 0.1f, 11f);
            T.Equal("0.00 for 0.0", Without(casts, 60, 11.2f), "it would be over");
        }

        [Test]
        private static void ALaterCastKeepsItsOwn()
        {
            var casts = new BonusBefore();
            casts.Begins(Cast(50), 0.12f, 1f, 10f);
            casts.Begins(Cast(60), 0.24f, 2.4f, 10.1f);
            T.Equal("no change", Without(casts, 50, 10.2f), "the later cast has set it anew");
            T.Equal("0.12 for 0.7", Without(casts, 60, 10.3f), "that one never was either: what was before both");
        }
    }
}
