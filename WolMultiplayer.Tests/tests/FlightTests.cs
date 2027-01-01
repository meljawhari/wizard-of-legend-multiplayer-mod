// A wizard on a way that the game reckons by the clock: a correction in the same step would take the step's place.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FlightTests
    {
        [Test]
        private static void NothingMovesItWhileItFlies()
        {
            var flight = new Flight();
            object leap = new object();
            T.Check(!flight.Goes(leap, 5f) && !flight.Goes(null, 5f) && !flight.Covers(leap, 5f, 5f), "it never flew");
            for (float now = 5f; now < 5.5f; now += 0.01f)
            {
                flight.Step(leap, now);
                T.Check(flight.Goes(leap, now + 0.01f) && flight.Goes(leap, now + 0.02f) && flight.Covers(leap, now + 0.01f, now + 0.01f), "in the next steps");
            }
            T.Check(!flight.Goes(leap, 5.6f), "down");
        }

        [Test]
        private static void TheHostsComesDownLater()
        {
            var flight = new Flight();
            object slam = new object(), run = new object();
            flight.Step(slam, 5f);
            T.Check(flight.Covers(run, 5.08f, 5.08f), "the host's can still fly");
            T.Check(!flight.Covers(run, 5.15f, 5.15f), "compared again");
            T.Check(flight.Covers(slam, 5.35f, 5.35f), "between the flights of one cast");
            T.Check(!flight.Covers(slam, 5.45f, 5.45f), "a long cast is compared again");
            T.Check(flight.Covers(null, 5.05f, 5.05f) && !flight.Covers(null, 5.2f, 5.2f), "in no state");
            flight.Clear();
            T.Check(!flight.Goes(slam, 5f) && !flight.Covers(slam, 5f, 5f), "a new wizard");
        }

        // spells-water 2026-12-29_00-44-04: a body had pushed the host's aside as it came down, and nothing led the one here after it for 0.4 s.
        [Test]
        private static void AfterTheLastFlightOfACastItIsComparedSoon()
        {
            var flight = new Flight();
            object slam = new object();
            flight.Step(slam, 5f);
            T.Check(flight.Covers(slam, 5.08f, 5.08f, true), "the host's can still fly");
            T.Check(!flight.Covers(slam, 5.12f, 5.12f, true), "it stands, though the cast goes on");
            T.Check(flight.Covers(slam, 5.12f, 5.12f, false), "one that flies again waits");
            T.Check(!flight.Covers(new object(), 5.12f, 5.12f, true), "in another state as ever");
        }

        // The time of the game in the slow motion of a death or a signature (TimeScaleController): 0.35 s at a hundredth, and 0.5 s in which it gets faster.
        private static float Slowed(float real)
        {
            float game = System.Math.Min(real, 0.35f) * 0.01f;
            for (float sec = 0.35f; sec < real; sec += 0.001f) game += 0.001f * (sec >= 0.85f ? 1f : 1f - 0.99f * (float)System.Math.Sqrt((0.85f - sec) / 0.5f));
            return game;
        }

        // stun-edge 2026-12-30_08-05-53: a blow cut the dash, and the signature came one or two pictures later. Nothing led the wizard home for up to 0.6 s of the real time.
        [Test]
        private static void ACutFlightIsOverInTheSlowMotionToo()
        {
            foreach (float stunned in new[] { 0f, 0.01f, 0.02f, 0.03f })
            {
                var flight = new Flight();
                object dash = new object(), stun = new object(), signature = new object();
                flight.Step(dash, 5f);
                T.Check(!flight.Goes(stun, 5f + stunned) && !flight.Goes(null, 5f + stunned), $"{stunned} s after its last step it is stunned");
                float dashes = 0f;
                for (float real = 0f; real < 1f; real += 0.01f)
                {
                    T.Check(!flight.Goes(signature, 5f + stunned + Slowed(real)), $"stunned for {stunned} s, {real:F2} s after the signature began");
                    if (flight.Goes(dash, 5f + stunned + Slowed(real))) dashes = real;
                }
                T.Check(dashes > 0.3f && dashes < 0.65f, $"one that somebody else's signature slows still flies: {dashes:F2} s");
                flight.Step(signature, 5.05f);
                T.Check(flight.Goes(signature, 5.06f), "a signature that flies itself");
            }
        }

        // The seconds of the real time for which it is not compared, after a flight that ended 0.02 s before the slow motion.
        private static float NotCompared(bool ownSignature)
        {
            var flight = new Flight();
            object dash = new object(), signature = new object();
            flight.Step(dash, 5f);
            if (ownSignature) flight.SignatureBegins(100f);
            float real = 0f;
            while (real < 3f && flight.Covers(signature, 5.02f + Slowed(real), 100f + real)) real += 0.01f;
            return real;
        }

        [Test]
        private static void ItsOwnSignatureSlowsTheTimeButNotTheWait()
        {
            float own = NotCompared(true), others = NotCompared(false);
            T.Check(own >= 0.09f && own <= 0.12f, $"the host's flight is over before it casts: {own:F2} s");
            // As in the recording (0.72 to 0.83 s): the wizard stood 1.8 units beside the host's for so long.
            T.Check(others > 0.65f && others < 0.85f, $"somebody else's: the host's may still fly, and as slowly: {others:F2} s");
            var flight = new Flight();
            object slam = new object();
            flight.Step(slam, 5f);
            flight.SignatureBegins(100f);
            flight.Step(slam, 5.01f);
            T.Check(flight.Covers(new object(), 5.05f, 100.8f), "a flight of the signature itself counts anew");
            flight.SignatureBegins(101f);
            flight.Clear();
            flight.Step(slam, 6f);
            T.Check(flight.Covers(new object(), 6.05f, 109f), "nothing is left of the one before");
        }
    }
}
