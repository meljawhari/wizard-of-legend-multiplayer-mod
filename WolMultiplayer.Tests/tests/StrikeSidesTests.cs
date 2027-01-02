// To which side a phantom knight strikes, as in spells-chaos 2026-12-28_07-10-15.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StrikeSidesTests
    {
        [Test]
        private static void TheSideIsTheGames()
        {
            T.Equal(StrikeSides.Right, StrikeSides.Of(2f, 1.9f), "right");
            T.Equal(StrikeSides.Left, StrikeSides.Of(-2f, 1.9f), "left");
            T.Equal(StrikeSides.Up, StrikeSides.Of(1.9f, 2f), "up");
            T.Equal(StrikeSides.Down, StrikeSides.Of(1.9f, -2f), "down");
            T.Equal(StrikeSides.Up, StrikeSides.Of(1f, 1f), "on the diagonal it is not to the side");
        }

        [Test]
        private static void NearADiagonalAKnightWaitsForTheHostsSide()
        {
            // The same knight, its target 0.35 units elsewhere.
            T.Check(StrikeSides.Of(1.6f, 1.75f) != StrikeSides.Of(1.85f, 1.5f), "another side here");
            var sides = new StrikeSides();
            T.Check(sides.Waits(4, 1.85f, 1.5f, 0f, 20), "it waits");
            T.Check(!sides.Waits(4, 1.85f, 1.5f, SharedRun.Patience(20), 20), "not forever");
            T.Check(!sides.Waits(4, 2.9f, 2.8f, 0f, 20), "it is not there yet: it dashes on");
            foreach (var (x, y) in new[] { (2.4f, 0f), (0f, -2.4f), (-2.2f, 0.9f) }) T.Check(!sides.Waits(4, x, y, 0f, 20), $"{x} {y}: it strikes at once");
            T.Check(sides.Waits(4, 2.4f, 0f, 0f, 20, dead: true) && !sides.Waits(4, 2.4f, 0f, SharedRun.Patience(20), 20, dead: true), "of a dead one it cannot know");
            sides.Told(4, StrikeSides.Up, 0);
            T.Check(!sides.Waits(4, 2.4f, 0f, 0f, 20, dead: true), "told");
            T.Check(!sides.Waits(4, 1.85f, 1.5f, 0f, 20), "the word is here");
            T.Check(sides.IsTold(4, out byte side) && side == StrikeSides.Up, "and says up");
            T.Check(!sides.IsTold(3, out _) && sides.Waits(3, 1.85f, 1.5f, 0f, 20), "only for this strike");
        }

        // spells-chaos 2026-12-29_18-17-01, 184.8 s: how the host's knight and the guest's ran on after the last strike. Nothing puts them together after that.
        [Test]
        private static void AfterItsLastStrikeAKnightRunsOnTheHostsWay()
        {
            const float hostX = 1.81f, hostY = -4.19f, ownX = -3.06f, ownY = -3.39f; // how far
            float far = (float)System.Math.Sqrt(ownX * ownX + ownY * ownY);
            T.Check(Apart(ownX - hostX, ownY - hostY) > 4.5f, "by its own way it vanishes far off");
            var sides = new StrikeSides();
            T.Check(!sides.RunsOn(1, out _, out _), "not told: its own way");
            sides.Told(1, StrikeSides.Down, SharedRun.Way(hostX, hostY));
            T.Check(sides.RunsOn(1, out float x, out float y) && Apart(far * x - hostX, far * y - hostY) < 0.2f, $"the host's: {x} {y}");
            T.Check(!sides.RunsOn(2, out _, out _) && !sides.RunsOn(-1, out _, out _) && !sides.RunsOn(8, out _, out _), "only after this strike");
        }

        // moments-random-versus 2026-12-31_17-06-40, 82.97 s: the target was thrown away at 16 to 20 units a second, 30 ms before the guest's knight had it in reach.
        [Test]
        private static void AtATargetThatIsThrownAwayAKnightStrikesOnceTheHostsHas()
        {
            const float step = 0.0167f;
            FleeingTarget Target(float speedX, float speedY, int stood, int flew)
            {
                var it = new FleeingTarget();
                float x = 0f, y = -2f;
                for (int i = 0; i < stood + flew; i++)
                {
                    it.Sees(i * step, x, y);
                    if (i < stood) continue;
                    x += speedX * step;
                    y += speedY * step;
                }
                return it;
            }
            T.Check(Target(-9f, -15f, 5, 4).Flees(0f, 0f), "thrown away three steps ago");
            T.Check(!Target(0f, 0f, 9, 0).Flees(0f, 0f), "it stands");
            T.Check(!Target(0f, -6f, 0, 9).Flees(0f, 0f), "it runs");
            T.Check(!Target(0f, 18f, 0, 3).Flees(0f, 0f), "it comes nearer");
            T.Check(!Target(18f, 0f, 9, 3).Flees(0f, 0f), "it flies past");
            T.Check(!Target(0f, -18f, 0, 1).Flees(0f, 0f) && !new FleeingTarget().Flees(0f, 0f), "seen once, or never");
            // Struck 15 ms after the blow: no place shows the throw yet (moments-random-versus 2027-01-02_11-02-09, 78.5 s).
            bool FleesAfterABlow(float speedX, float speedY, float after, float? nextX = null)
            {
                var it = new FleeingTargets();
                it.Sees(3, 1f, 22.49f, -16.87f);
                it.Thrown(3, 1f, speedX, speedY);
                if (nextX is float x) it.Thrown(3, 1f, x, 0f);
                it.Sees(3, 1f + after, 22.49f, -16.87f);
                return it.Flees(3, 22.71f, -14.54f);
            }
            T.Check(FleesAfterABlow(-7f, -16f, 0.015f), "a blow has just thrown it away");
            T.Check(!FleesAfterABlow(0f, -6f, 0.015f), "a small push");
            T.Check(!FleesAfterABlow(0f, 18f, 0.015f), "towards the knight");
            T.Check(!FleesAfterABlow(18f, 0f, 0.015f), "past it");
            T.Check(!FleesAfterABlow(-7f, -16f, 0.1f), "long ago, and it has not moved: something held it");
            T.Check(!FleesAfterABlow(-7f, -16f, 0.015f, 1f), "the next blow stopped it");
            // Three knights of a cast watch the same one, each once a step; a fourth asks as it sets out.
            var all = new FleeingTargets();
            for (int i = 0; i < 8; i++)
                for (int knight = 0; knight < 3; knight++) all.Sees(7, i * step, 0f, i < 5 ? -2f : -2f - 18f * step * (i - 4));
            T.Check(all.Flees(7, 0f, 0f), "what the others saw is enough for one that has only set out");
            all.Sees(8, 8 * step, 0f, -9f);
            T.Check(!all.Flees(8, 0f, 0f) && !all.Flees(9, 0f, 0f), "another target elsewhere has not fled");
            all.Clear();
            T.Check(!all.Flees(7, 0f, 0f), "forgotten");
            var sides = new StrikeSides();
            T.Check(sides.Waits(1, 0f, -2.4f, 0f, 20, flees: true) && !sides.Waits(1, 0f, -2.4f, 0f, 20), "it waits only for one that flees");
            T.Check(!sides.Waits(1, 0f, -2.6f, 0f, 20, flees: true), "out of reach: it goes after it");
            T.Check(!sides.Waits(1, 0f, -2.4f, SharedRun.Patience(20), 20, flees: true), "not forever");
            sides.Told(1, StrikeSides.Down, 0);
            T.Check(!sides.Waits(1, 0f, -2.4f, 0f, 20, flees: true), "the host's has struck");
        }

        private static float Apart(float x, float y) => (float)System.Math.Sqrt(x * x + y * y);

        [Test]
        private static void ASideThatCannotBeSaysNothing()
        {
            var sides = new StrikeSides();
            sides.Told(8, StrikeSides.Up, 0);
            sides.Told(-1, StrikeSides.Up, 0);
            sides.Told(2, 4, 0);
            foreach (int left in new[] { -1, 2, 8 }) T.Check(!sides.IsTold(left, out _), left + " strikes left");
        }
    }
}
