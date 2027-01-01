using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class MotionMeterTests
    {
        private const float Frame = 1f / 120f;

        // sec: how long; speed in units a second; add: what the picture is off its way in frame n.
        private static MotionMeter Walk(float sec, float speed, Func<int, float>? add = null, MotionMeter.Picture picture = MotionMeter.Picture.Walks)
        {
            var meter = new MotionMeter();
            for (int i = 0; i <= sec / Frame; i++) meter.Frame(i * Frame * speed + (add == null ? 0f : add(i)), 0f, Frame, picture);
            return meter;
        }

        [Test]
        private static void AnEvenWalkHasNothingWrong()
        {
            var meter = Walk(2f, 8f);
            T.Check(meter.BackSteps == 0 && meter.Jump == 0f && meter.GlideMs == 0 && meter.TreadMs == 0 && meter.Restarts == 0, "nothing");
            T.Check(meter.Uneven <= 5 /* it sets out */, $"even: {meter.Uneven} %");
            T.Check(Math.Abs(meter.Way - 16f) < 0.1f && meter.SaysSomething, $"way {meter.Way}");
        }

        [Test]
        private static void AMomentOfMovingSaysNothingAboutEvenness()
        {
            var meter = new MotionMeter();
            float x = 0f;
            for (int i = 0; i < 10; i++) meter.Frame(x += 4f * Frame, 0f, Frame, MotionMeter.Picture.Other); // drifts, hardly fast enough to count
            meter.Frame(x += 1f, 0f, Frame, MotionMeter.Picture.Other);                                      // is somewhere else
            meter.Frame(x, 0f, 0.1f, MotionMeter.Picture.Other);                                             // a long frame: no speed goes on
            for (int i = 0; i < 100; i++) meter.Frame(x, 0f, Frame, MotionMeter.Picture.Other);
            T.Check(meter.Uneven == MotionMeter.NotSaid && meter.Way > 1f, $"{meter.Uneven} % over a way of {meter.Way}");
        }

        // relics-duel-15 2026-12-28_03-47-54, 135.2 s: from (0, -1.5) a blow stops the dash after some frames and throws the wizard to (3.1, 0.5).
        private static MotionMeter StoppedInItsDash(int dashFrames)
        {
            const float Sixty = 1f / 60f;
            var meter = new MotionMeter();
            float x = 0f, y = -1.5f, speed = 26f;
            for (int i = 0; i < 20; i++) meter.Frame(x, y, Sixty, MotionMeter.Picture.Stands);
            for (int i = 0; i < dashFrames; i++) meter.Frame(x -= 32f * Sixty, y -= 32f * Sixty, Sixty, MotionMeter.Picture.Other);
            for (int i = 0; i < 40; i++, speed *= 0.86f) meter.Frame(x += speed * Sixty, y += speed * 0.6f * Sixty, Sixty, MotionMeter.Picture.Other);
            return meter;
        }

        [Test]
        private static void OneFrameMoreOfADashThatABlowStopsIsNoShaking()
        {
            MotionMeter original = StoppedInItsDash(1), copy = StoppedInItsDash(2);
            T.Check(original.Way > 4f && copy.Way > 4f, $"ways {original.Way}, {copy.Way}");
            T.Check(original.Uneven == MotionMeter.NotSaid && copy.Uneven > 100, $"{original.Uneven} % and {copy.Uneven} %: nothing to say, and as if it shook, for the same move but for a frame");
            T.Check(original.BackSteps == 0 && copy.BackSteps == 0, "no step back");
        }

        [Test]
        private static void ACopyThatIsPutBackAgainAndAgainIsSeen()
        {
            // Every 12 frames it is put back by 0.2 units, as one that runs ahead of late news.
            var meter = Walk(2f, 8f, i => i % 12 < 6 ? 0f : 0.2f);
            T.Check(meter.BackSteps >= 18 && meter.BackSteps <= 20, $"{meter.BackSteps} steps back");
            T.Check(meter.LongestBack > 0.1f && meter.LongestBack < 0.2f, $"by {meter.LongestBack}");
            T.Check(meter.Uneven > 20, $"{meter.Uneven} % uneven");
        }

        [Test]
        private static void AWalkThatMovesInEverySecondFrameIsUneven()
        {
            var meter = Walk(2f, 8f, i => i % 2 * -Frame * 8f);
            T.Check(meter.BackSteps == 0 && meter.Uneven > 80, $"{meter.BackSteps} back, {meter.Uneven} %");
        }

        [Test]
        private static void ATurnIsNoStepBack()
        {
            var meter = new MotionMeter();
            for (int i = 0; i < 240; i++) meter.Frame(8f * Frame * (i < 120 ? i : 240 - i), 0f, Frame, MotionMeter.Picture.Walks);
            T.Equal(0, meter.BackSteps, "steps back");
        }

        [Test]
        private static void AJumpIsMeasuredButADashIsNone()
        {
            float jump = Walk(1f, 8f, i => i < 60 ? 0f : 1.5f).Jump;
            T.Check(jump > 1.2f && jump < 1.4f, $"{jump}");
            // 200 frames a second, but the body moves only every 0.01 s.
            var fast = new MotionMeter();
            for (int i = 0; i < 200; i++) fast.Frame(i / 2 * 0.12f, 0f, 0.005f, MotionMeter.Picture.Walks);
            T.Equal(0f, fast.Jump, "more frames than steps");
            T.Equal(0f, Walk(0.3f, 50f, null, MotionMeter.Picture.Other).Jump, "a dash");
        }

        [Test]
        private static void GlidingAndTreadingCountOnceTheyLast()
        {
            var slides = Walk(0.25f, 8f, null, MotionMeter.Picture.Stands);
            T.Equal(0, slides.GlideMs, "slides to a stop");
            T.Check(slides.Way > 1f && slides.StoodWay == slides.Way, $"and its way with a standing picture is told: {slides.StoodWay} of {slides.Way}");
            slides.Clear();
            T.Equal(0f, slides.StoodWay, "anew each second");
            T.Equal(0f, Walk(1f, 8f).StoodWay, "a walk has none");
            int ms = Walk(1f, 8f, null, MotionMeter.Picture.Stands).GlideMs;
            T.Check(ms > 900 && ms <= 1010, $"glides for {ms} ms");
            ms = Walk(1f, 0f).TreadMs;
            T.Check(ms > 900 && ms <= 1010, $"treads for {ms} ms");
            T.Equal(0, Walk(1f, 8f).GlideMs + Walk(1f, 0f, null, MotionMeter.Picture.Stands).TreadMs, "as it should be");
        }

        // boss-sync puts the wizards two units aside and back every 0.15 s, in the frame that is due then.
        private static MotionMeter PutToAndFro(int fps, bool told)
        {
            var meter = new MotionMeter();
            float next = 0f, y = 0f;
            for (int i = 0; i < 8 * fps; i++)
            {
                float now = i / (float)fps;
                if (now >= next)
                {
                    next = now + 0.15f;
                    y = (int)(now / 0.15f) % 2 == 0 ? 2f : 0f;
                    if (told) meter.Placed();
                }
                meter.Frame(0f, y, 1f / fps, MotionMeter.Picture.Stands);
            }
            return meter;
        }

        // Walks for a second, eases back at some speed for 0.1 s, walks on.
        [Test]
        private static void EasingBackIsNoStepBackAtAnyRate()
        {
            foreach (int fps in new[] { 30, 60 })
                foreach (var (speed, steps) in new[] { (1.1f, 0), (3f, 1) })
                {
                    var meter = new MotionMeter();
                    float x = 0f;
                    for (int i = 0; i < 2 * fps; i++)
                    {
                        float now = i / (float)fps;
                        x += (now >= 1f && now < 1.09f ? -speed : 8f) / fps;
                        meter.Frame(x, 0f, 1f / fps, MotionMeter.Picture.Walks);
                    }
                    T.Equal(steps, meter.BackSteps, $"{speed} units a second at {fps} frames");
                }
        }

        [Test]
        private static void WhoIsPutSomewhereElseMakesNoStep()
        {
            foreach (int fps in new[] { 30, 60, 144 })
            {
                T.Check(!PutToAndFro(fps, true).SaysSomething, $"{fps} frames: nothing of its own");
                T.Check(PutToAndFro(fps, false).Way > 20f, $"{fps} frames, and nobody says so");
            }
            int slow = PutToAndFro(30, false).BackSteps, fast = PutToAndFro(144, false).BackSteps;
            T.Check(slow != fast, $"the same moves came out as {slow} steps back at 30 frames and {fast} at 144");
            var meter = Walk(1f, 8f);
            meter.Clear();
            meter.Placed();
            for (int i = 0; i < 120; i++) meter.Frame(50f + i * Frame * 8f + (i % 12 < 6 ? 0f : 0.2f), 0f, Frame, MotionMeter.Picture.Walks);
            T.Check(meter.BackSteps >= 8 && meter.Way < 13f, $"it walks on from there and is judged as before: {meter.BackSteps} back, way {meter.Way}");
        }

        [Test]
        private static void ALongFrameAndANewBodySayNothing()
        {
            var meter = Walk(1f, 8f);
            meter.Clear();
            meter.Frame(7.5f, 0f, 0.4f, MotionMeter.Picture.Walks); // back, after a frame of 0.4 s
            meter.Frame(8.5f, 0f, Frame * 10f, MotionMeter.Picture.Walks);
            T.Equal(0, meter.BackSteps, "after a long frame");
            meter.Forget();
            meter.Frame(100f, 50f, Frame, MotionMeter.Picture.Walks);
            T.Check(!meter.SaysSomething, "the first place of another one");
        }
    }
}
