// Network/SisterShots.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SisterShotsTests
    {
        // spells-water 2026-12-29_02-57-16, 173.2 s: shard 313 broke at the knight on the guest, 312 on the host. Both fly 30 units a second.
        private const int Hosts = 312, Here = 313;
        private const float Speed = 30f, At = 10f;

        private static SisterShots Knight(int id = Here, string kind = "FrostWingProjectile", float x = 7.31f, float at = At, int wizard = -1)
        {
            var shots = new SisterShots();
            shots.Ended(new SisterShots.Met { Id = id, Kind = kind, Wizard = wizard, X = x, Y = 39.13f, WayX = -0.88f, WayY = 0.47f, Speed = Speed, Turned = 152f, At = at });
            return shots;
        }

        // The host's own one has flown on for so long since it passed the knight.
        private static SisterShots.Met? Ask(SisterShots shots, float now, float past, out bool isTime, int wizard = -1) =>
            shots.InsteadOf(Hosts, "FrostWingProjectile", wizard, 7.32f, 38.79f, 7.32f - past * Speed, 38.79f, Speed, now, out isTime);

        [Test]
        private static void TheOtherShardChangesPlaces()
        {
            var shots = Knight();
            shots.Told(Hosts, At + 0.05f);
            T.Check(Ask(shots, At + 0.05f, 0.05f, out bool isTime) is { Id: Here } && !isTime, "the word about the other one could still come");
            var met = Ask(shots, At + 0.1f, 0.1f, out isTime);
            T.Check(met is { Id: Here, Turned: 152f } && isTime, "it did not");
            shots.Taken(Here);
            T.Check(Ask(shots, At + 0.12f, 0.12f, out _) == null, "one takes its place, no more");
        }

        // spells-versus-water-guest 2026-12-29_19-01-23, 37.9 s.
        [Test]
        private static void AtAWizardTheyChangePlacesToo()
        {
            SisterShots.Met? At0(int met)
            {
                var shots = Knight(wizard: met);
                shots.Told(Hosts, At + 0.05f);
                return Ask(shots, At + 0.1f, 0.1f, out _, wizard: 0);
            }
            T.Check(At0(0) is { Id: Here }, "both came to the same wizard");
            T.Check(At0(2) == null, "it ended at another wizard");
            T.Check(At0(-1) == null, "it ended at an enemy beside the wizard");
        }

        [Test]
        private static void NoOtherShotIsTakenForOne()
        {
            bool Trades(SisterShots shots, float past = 0.1f)
            {
                shots.Told(Hosts, At + 0.05f);
                return Ask(shots, At + 0.1f, past, out _) != null;
            }
            T.Check(Trades(Knight()), "as above");
            var both = Knight();
            both.Told(Here, At + 0.05f);
            T.Check(!Trades(both), "the host's ended both");
            T.Check(!Trades(Knight(Hosts)), "it is that one itself");
            T.Check(!Trades(Knight(kind: "IceDagger")), "of another arcana");
            T.Check(!Trades(Knight(x: 3f)), "at another enemy");
            T.Check(!Trades(Knight(at: At - 0.3f)), "of a cast before");
            T.Check(!Trades(Knight(), 0.4f), "it passed there long before");
            var over = Knight();
            over.Clear();
            T.Check(!Trades(over), "on another floor");
        }
    }
}
