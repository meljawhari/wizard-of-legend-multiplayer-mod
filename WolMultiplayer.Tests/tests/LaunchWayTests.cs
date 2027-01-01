// Diagnostics/LaunchWay.cs
using UnityEngine;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class LaunchWayTests
    {
        // ground-aims 2027-01-01_08-38-15, 364.5 s: an orb had left, and the host's word turned it in the next picture.
        [Test]
        private static void AShotThatTheHostsWordTurnedIsLookedAtAnew()
        {
            foreach (bool told in new[] { true, false })
            {
                var launch = new LaunchWay();
                Vector2 way = new Vector2(1f, 0f), hosts = new Vector2(0.9f, 0.1f);
                launch.Look(ref way, 0.02f);
                if (told) launch.TurnedByTheWord();
                way = hosts;
                bool still = launch.Look(ref way, 0.02f);
                if (told) still = launch.Look(ref way, 0.02f);
                T.Check(still == told && way.x == hosts.x && way.y == hosts.y, $"told {told}: still {still}, {way.x}, {way.y}");
            }
            var met = new LaunchWay();
            Vector2 first = new Vector2(1f, 0f), thrownBack = new Vector2(-1f, 0f);
            met.Look(ref first, 0.02f);
            met.Touches(first);
            met.TurnedByTheWord();
            met.Look(ref thrownBack, 0.02f);
            T.Check(thrownBack.x > 0f && met.Cut, "what it met before the word says enough");
        }

        private const float Frame = 0.02f;
        private static readonly Vector2 East = new Vector2(1f, 0f), West = new Vector2(-1f, 0f), AlmostEast = new Vector2(1f, 0.01f), None = new Vector2(0f, 0f);

        // Two looks. touchAt: it touches somebody before this look (0, 1) and flies west from then on.
        private static string Seen(Vector2 first, Vector2 second, int touchAt = -1, float sec = Frame)
        {
            var launch = new LaunchWay();
            var way = first;
            if (touchAt == 0) { launch.Touches(first); way = West; }
            if (launch.Look(ref way, Frame)) return "said at the first look";
            way = second;
            if (touchAt == 1) launch.Touches(second);
            if (touchAt >= 0) way = West;
            return launch.Look(ref way, sec) ? (way.x > 0f ? "east" : "west") : "-";
        }

        // spells-lightning 2026-12-28_09-32-50, 93.9 s: 172 degrees on the guest, -6 on the host, for the same dart.
        [Test]
        private static void AShotThatTouchedSomebodyBeforeTheLooksStillFlewItsWay()
        {
            T.Check(Seen(East, East) == "east", "nobody touched");
            T.Check(Seen(East, East, 0) == "east", "before the first look");
            T.Check(Seen(East, East, 1) == "east", "between the looks");
        }

        // spells-chaos 2026-12-28_23-11-29, 79.9 s: an eraser touched somebody between the looks on one screen only.
        [Test]
        private static void OneThatWasStoppedStillFlewItsWay()
        {
            T.Check(Seen(East, None) == "east", "stopped between the looks");
        }

        [Test]
        private static void OneThatGoesOnTurningSaysNothing()
        {
            T.Check(Seen(East, AlmostEast) == "east", "less than a degree");
            T.Check(Seen(East, West) == "-", "turned without a touch");
            T.Check(Seen(West, East, 1) == "-", "turned before its touch");
            T.Check(Seen(None, None) == "-", "no way at all");
        }

        // moments-3 2026-12-28_23-26-28, 131.0 s: one step of the slowed game between the looks on the host, two on the guests.
        [Test]
        private static void InSlowMotionACirclingSwordStillTurns()
        {
            foreach (float pace in new[] { 1f, 0.4f, 0.1f })
                foreach (int steps in new[] { 1, 2 })
                {
                    float sec = 0.01f * pace * steps, turned = 3f * sec; // three radians a second
                    T.Check(Seen(East, new Vector2((float)System.Math.Cos(turned), (float)System.Math.Sin(turned)), -1, sec) == "-", $"pace {pace}, {steps} steps");
                    T.Check(Seen(East, East, -1, sec) == "east", $"one that lies still, pace {pace}, {steps} steps");
                }
        }

        // spells-air 2026-12-29_13-43-23, 182.7 s: the last Sonic Booms of a cast turned 1.x degrees between the looks on the guest and less than one on the host.
        [Test]
        private static void AShotThatItsWizardSteersSaysWhereItWasFirst()
        {
            foreach (var (what, second, steered, said, cut) in new[]
            {
                ("steered by two degrees", new Vector2(1f, 0.035f), true, true, true), ("steered by less than one", AlmostEast, true, true, false), ("it turns by itself", new Vector2(1f, 0.035f), false, false, false),
            })
            {
                var launch = new LaunchWay();
                var way = East;
                launch.Look(ref way, Frame);
                if (steered) launch.Steered();
                way = second;
                T.Check(launch.Look(ref way, Frame) == said, what);
                T.Check(!cut || way.y == 0f, what + ": where it was at the first look");
                T.Check(launch.Cut == cut, what + ": marked");
            }
        }

        // step-ways-versus 2026-12-30_10-59-07, 20.1 s: a boom thrown at 0 degrees on both screens, looked at after one frame of the steering here and after four there.
        [Test]
        private static void ASonicBoomSaysWhichWayItWasThrown()
        {
            foreach (float steered in new[] { 0f, 0.2f, 0.87f })
            {
                var launch = new LaunchWay();
                launch.Thrown(East);
                var way = new Vector2(1f, steered);
                launch.Look(ref way, Frame);
                launch.Touches(way); // somebody, later
                way = new Vector2(1f, steered + 0.4f);
                T.Check(launch.Look(ref way, Frame) && way.x == East.x && way.y == East.y, "the way of the throw");
                T.Check(!launch.Cut, "which is the whole truth, so another way on the other screen is a fault");
            }
        }

        // attack-meets-4 2026-12-29_15-00-49, 178.8 s: a small Chaos Ball gets its way between the looks. To the lower left it "went on turning".
        [Test]
        private static void AShotThatIsSentOffBetweenTheLooksIsLookedAtOnceMore()
        {
            foreach (var to in new[] { new Vector2(0.8f, 0.6f), new Vector2(-0.8f, 0.6f), new Vector2(0.8f, -0.6f), new Vector2(-0.8f, -0.6f) })
                foreach (bool turns in new[] { false, true })
                {
                    string what = $"to {to.x}, {to.y}, turns: {turns}";
                    var launch = new LaunchWay();
                    var way = None;
                    launch.Look(ref way, Frame);
                    T.Check(launch.Unsent && !launch.JustSent, what + ": no way yet");
                    way = to;
                    T.Check(!launch.Look(ref way, Frame) && launch.JustSent && !launch.Unsent, what + ": this look is the first");
                    way = turns ? new Vector2(-to.y, to.x) : to;
                    T.Check(launch.Look(ref way, Frame) == !turns && !launch.JustSent && !launch.Cut, what + ": the second");
                }
        }

        [Test]
        private static void AShotWithoutAWayIsMarked()
        {
            var launch = new LaunchWay();
            var way = None;
            launch.Look(ref way, Frame);
            way = None;
            T.Check(!launch.Look(ref way, Frame) && launch.Unsent, "none at both looks");
            var stopped = new LaunchWay();
            way = East;
            stopped.Look(ref way, Frame);
            way = None;
            T.Check(stopped.Look(ref way, Frame) && !stopped.Unsent && stopped.Cut, "one that was stopped had one");
        }

        // The strike of a phantom knight to the side, by the numbers of the game's clip: at full speed the first look comes when it lies still, and in slow motion it waits for that.
        [Test]
        private static void InSlowMotionTheLooksWaitUntilASwingIsOver()
        {
            const float Picture = 1f / 60f, Begins = 0.3375f, Key = 1f / 3f, Slope = 21.21f;
            Vector2 At(float sec)
            {
                float u = System.Math.Min(1f, (sec - Key) / Picture), more = Slope * Picture * u * (1f - u) * (1f - u), z = 0.7071f + more, w = 0.7071f - more * 8.79f / Slope;
                double turned = 2 * System.Math.Atan2(z, w);
                return new Vector2((float)-System.Math.Sin(turned), (float)System.Math.Cos(turned));
            }
            foreach (float pace in new[] { 1f, 0.4f, 0.1f, 0.05f })
            {
                bool Lies(bool waits)
                {
                    var launch = new LaunchWay();
                    float at = 0f;
                    do at += Picture * pace; while (waits && at < LaunchWay.SettledAfterSec);
                    var way = At(Begins + at);
                    launch.Look(ref way, 0f);
                    way = At(Begins + at + Picture * pace);
                    return launch.Look(ref way, Picture * pace) && System.Math.Abs(way.y) < 0.02f; // to the side, within about a degree
                }
                T.Check(Lies(true), $"pace {pace}: it lies still, to the side");
                T.Check(pace == 1f || !Lies(false), $"pace {pace}: without waiting it turns or lies askew, or this test proves nothing");
            }
        }

        [Test]
        private static void WhatMetSomethingIsMarked()
        {
            var launch = new LaunchWay();
            var way = East;
            launch.Look(ref way, Frame);
            T.Check(!launch.Cut, "nothing met it");
            launch.Touches(East);
            T.Check(launch.Cut, "it met something");
        }

        // A dragon that the host's word stopped before its first step (TurnRecorder.WayOf), with somebody at that place.
        [Test]
        private static void WhatWasStoppedBeforeItsFirstStepHasNoWay()
        {
            var launch = new LaunchWay();
            launch.Touches(None);
            Vector2 way = None;
            T.Check(!launch.Look(ref way, Frame) && launch.Unsent, "the first look");
            way = None;
            T.Check(!launch.Look(ref way, Frame) && launch.Unsent && !launch.JustSent, "the second one says no direction");
        }

        [Test]
        private static void OnlyTheFirstTouchCounts()
        {
            var launch = new LaunchWay();
            launch.Touches(East);
            launch.Touches(West);
            Vector2 way = None;
            launch.Look(ref way, Frame);
            way = None;
            T.Check(launch.Look(ref way, Frame) && way.x > 0f, "the way before the first");
        }

        [Test]
        private static void ABallInTheHandIsLookedAtUntilItIsThrown()
        {
            var ball = new LaunchWay();
            Vector2 way;
            for (int i = 0; i < 5; i++)
            {
                way = None;
                T.Check(!ball.Look(ref way, Frame) && ball.Waits, $"look {i}: in the hand");
                if (i == 2) ball.Touches(None); // it brushes somebody there, and nothing comes of it
            }
            way = West;
            T.Check(!ball.Look(ref way, Frame) && ball.JustSent && !ball.Waits, "thrown: one more look has to follow");
            way = West;
            T.Check(ball.Look(ref way, Frame) && way.x < 0f && !ball.Unsent && !ball.Cut, "its way, as of any other shot");
        }

        [Test]
        private static void WhatItMetSentItOff()
        {
            foreach (int looks in new[] { 0, 1, 3 })
            {
                var ball = new LaunchWay();
                Vector2 way;
                for (int i = 0; i < looks; i++)
                {
                    way = None;
                    ball.Look(ref way, Frame);
                }
                ball.SentByWhatItMet();
                for (int i = 0; i < 2; i++)
                {
                    way = East;
                    T.Check(!ball.Look(ref way, Frame), $"after {looks} looks: that is not how it was thrown");
                }
                T.Check(ball.Unsent && !ball.Waits, $"after {looks} looks: nobody waits any more");
            }
            var thrown = new LaunchWay();
            Vector2 west = West;
            thrown.Look(ref west, Frame);
            thrown.SentByWhatItMet();
            west = West;
            T.Check(thrown.Look(ref west, Frame) && west.x < 0f, "one that had its way keeps it");
        }
    }
}
