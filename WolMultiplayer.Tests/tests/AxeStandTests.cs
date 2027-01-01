// Network/AxeStand.cs: a whirling axe that a wall holds
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class AxeStandTests
    {
        private const float Dt = 0.02f, Thrown = 32f, Back = 20f;

        [Test]
        private static void OneThatIsHeldFromTheStartIsToldOnce()
        {
            var watch = new AxeWatch();
            T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Begins, -6.4f, 47.6f, 0f, Dt), "it is put behind its wizard");
            T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Flies, -6.3f, 48f, Thrown, Dt), "thrown");
            int told = 0;
            for (int i = 1; i <= 11; i++)
                if (watch.Step(AxePhase.Flies, -6.26f, 47.99f, Thrown, Dt) is var says && says != AxeSays.Nothing)
                {
                    T.Equal(AxeSays.HeldInFlight, says, "step " + i);
                    T.Check(i >= 3 && i <= 5, "after three steps, not " + i);
                    told++;
                }
            T.Equal(1, told, "once");
            T.Equal(AxeSays.Down, watch.Step(AxePhase.Lies, -6.26f, 47.99f, 0f, Dt), "its flight is over");
            for (int i = 0; i < 12; i++) T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Lies, -6.26f, 47.99f, 0f, Dt), "it lies, as each does");
            T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Returns, -6.26f, 47.99f, Back, Dt), "it starts back");
            told = 0;
            for (int i = 0; i < 100; i++)
                if (watch.Step(AxePhase.Returns, -6.26f, 47.99f, Back, Dt) is var says && says != AxeSays.Nothing) { T.Equal(AxeSays.HeldOnWay, says, "back"); told++; }
            T.Equal(1, told, "held on its way back, once");
            T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Returns, -6f, 47.99f, Back, Dt), "it trembles");
            T.Equal(AxeSays.Free, watch.Step(AxePhase.Returns, -5.6f, 47.99f, Back, Dt), "it goes on");
            T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Circles, -5.4f, 47.9f, 3f, Dt), "back");
        }

        [Test]
        private static void OneThatFliesFreelyIsToldWhereItCameDown()
        {
            var watch = new AxeWatch();
            float x = 0f;
            watch.Step(AxePhase.Begins, x, 0f, 0f, Dt);
            for (int i = 0; i < 12; i++, x += Thrown * Dt) T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Flies, x, 0f, Thrown, Dt), "step " + i);
            T.Equal(AxeSays.Down, watch.Step(AxePhase.Lies, x, 0f, 0f, Dt), "down");
            for (int i = 0; i < 18; i++, x -= Back * Dt) T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Returns, x, 0f, Back, Dt), "back " + i);
            for (int i = 0; i < 50; i++) T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Circles, x, 0f, 3f, Dt), "a wall holds one that circles: every screen's");
        }

        [Test]
        private static void ACornerThatOneSlidesAlongDoesNotHoldIt()
        {
            var watch = new AxeWatch();
            float x = 0f;
            watch.Step(AxePhase.Begins, x, 0f, 0f, Dt);
            for (int i = 0; i < 12; i++)
            {
                if (i % 3 == 0) x += Thrown * Dt * 0.3f; // two steps of three it stands
                T.Equal(AxeSays.Nothing, watch.Step(AxePhase.Flies, x, 0f, Thrown, Dt), "step " + i);
            }
        }

        [Test]
        private static void ItIsFreeAsSoonAsItCircles()
        {
            var watch = new AxeWatch();
            for (int i = 0; i < 8; i++) watch.Step(AxePhase.Returns, 1f, 1f, Back, Dt);
            T.Equal(AxeSays.Free, watch.Step(AxePhase.Circles, 1f, 1f, 0f, Dt), "its wizard came to it");
        }

        [Test]
        private static void ACopyFliesBackToWhereTheHostsIsHeld()
        {
            var lead = new AxeLead();
            T.Check(!lead.Step(AxePhase.Flies, 0f, 0f, Dt, out _, out _), "without a word as the game does it");
            lead.Hear(AxeSays.HeldInFlight, -6.26f, 47.99f, AxePhase.Flies, -2f, 47.6f);
            float x = -2f, y = 47.6f;
            for (int i = 0; i < 10; i++)
            {
                T.Check(lead.Step(AxePhase.Flies, x, y, Dt, out float vx, out float vy), "led");
                x += vx * Dt;
                y += vy * Dt;
            }
            T.Check(AxeWatch.Far(x, y, -6.26f, 47.99f) < 0.06f, $"it is there, at {x}, {y}");
            T.Check(lead.Step(AxePhase.Lies, x, y, Dt, out float stands, out _) && stands == 0f, "and stands");
            lead.Hear(AxeSays.Down, -6.26f, 47.99f, AxePhase.Lies, x, y);
            lead.Hear(AxeSays.HeldOnWay, -6.26f, 47.99f, AxePhase.Returns, x + 1f, y);
            T.Check(lead.IsHeld && lead.Step(AxePhase.Circles, x + 1f, y, Dt, out float back, out _) && back < 0f, "it is held also if it was with its wizard");
            lead.Hear(AxeSays.Free, -5.6f, 48f, AxePhase.Returns, x, y);
            T.Check(!lead.IsHeld && lead.PassesWalls && !lead.Step(AxePhase.Returns, x, y, Dt, out _, out _), "it goes back by itself, and nothing here stops it");
            lead.Step(AxePhase.Circles, x, y, Dt, out _, out _);
            T.Check(!lead.PassesWalls, "walls count again");
        }

        // throws-land 2026-12-30_15-35-04, 25.2 s: held at -1.2 on the guest, down at 6.68 on the host, whose word came 35 ms after the guest's was down.
        [Test]
        private static void TheCraterIsWhereTheHostsComesDown()
        {
            var lead = new AxeLead();
            T.Check(lead.Lands(-1f, 6.68f) == AxeLands.Here, "one that flew as it should lands as in the game");
            lead.IsHeldHere = true;
            T.Check(lead.Lands(-1f, -1.2f) == AxeLands.WhereTheWordSays, "one that a wall held here waits for the word");
            lead.Hear(AxeSays.HeldInFlight, -1f, -1.2f, AxePhase.Flies, -1f, -1.2f);
            T.Check(lead.Lands(-1f, -1.2f) == AxeLands.Here, "the host's is held there too");
            lead = new AxeLead { IsHeldHere = true };
            lead.Hear(AxeSays.Down, -1f, 6.68f, AxePhase.Flies, -1f, -1.2f);
            T.Check(lead.Lands(-1f, 2f) == AxeLands.AtTheHosts, "the word was first, and it is not there yet");
            T.Check(lead.Lands(-1f, 6.5f) == AxeLands.Here, "it is there");
        }

        [Test]
        private static void ACopyThatIsHeldHereOnlyGoesOn()
        {
            var lead = new AxeLead();
            lead.Hear(AxeSays.Down, 8f, 0f, AxePhase.Lies, 0f, 0f);
            T.Check(lead.PassesWalls && lead.Step(AxePhase.Lies, 0f, 0f, Dt, out float speed, out _) && speed > 0f, "to where the host's lies");
            T.Check(!lead.Step(AxePhase.Returns, 5f, 0f, Dt, out _, out _) && lead.PassesWalls, "and back with its own clock");
            lead = new AxeLead();
            lead.Hear(AxeSays.Down, 8f, 0f, AxePhase.Returns, 0f, 0f);
            T.Check(lead.PassesWalls && !lead.HasGoal, "a late word: it only gets free");
            lead = new AxeLead();
            lead.Hear(AxeSays.Down, 8f, 0f, AxePhase.Circles, 0f, 0f);
            T.Check(!lead.PassesWalls && !lead.HasGoal, "later still: it is back");
            lead = new AxeLead();
            lead.Hear(AxeSays.Down, 8f, 0f, AxePhase.Lies, 8.4f, 0f);
            T.Check(!lead.PassesWalls && !lead.HasGoal, "the usual one is left alone");
        }
    }
}
