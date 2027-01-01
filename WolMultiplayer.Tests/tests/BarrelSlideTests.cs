// Network/BarrelSlide.cs: a broken barrel slides on until it explodes, on every screen to the same place.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BarrelSlideTests
    {
        private const float Explodes = 0.25f;

        // A guest's copy, begun so much later than the host's, whose speed goes another way. How far beside the host's it explodes.
        private static float Beside(float frame, float latency, bool told, float startsBeside = 0f, float guestFirst = 0f)
        {
            var host = new BarrelSlide();
            var guest = new BarrelSlide();
            const float HostX = 12f, HostY = 3f; // speed
            float x = startsBeside, y = 0f, vx = 8f, vy = -4f;
            var words = new System.Collections.Generic.Queue<float[]>();
            for (float age = 0f; age < Explodes; age += frame)
            {
                float hostAge = age + latency - guestFirst;
                for (float h = frame; h <= hostAge && h < Explodes; h += frame)
                    if (host.ToTell(h)) words.Enqueue(new[] { h, HostX * h, HostY * h });
                while (told && words.Count > 0 && words.Peek()[0] + latency <= hostAge)
                {
                    var word = words.Dequeue();
                    guest.Told(word[0], word[1], word[2], HostX, HostY);
                }
                guest.Was(age, x, y, vx, vy);
                if (guest.Shifts(out float dx, out float dy, out float sx, out float sy))
                {
                    x += dx; y += dy; vx += sx; vy += sy;
                }
                x += vx * frame;
                y += vy * frame;
            }
            float ex = x - HostX * Explodes, ey = y - HostY * Explodes;
            return (float)Math.Sqrt(ex * ex + ey * ey);
        }

        [Test]
        private static void ItExplodesWhereTheHostsDoes()
        {
            foreach (float frame in new[] { 1f / 30f, 1f / 60f, 1f / 144f })
            {
                T.Check(Beside(frame, 0.02f, told: false) > 1.5f, "without a word it is far beside");
                float beside = Beside(frame, 0.02f, told: true);
                T.Check(beside < 0.6f, $"at {1f / frame:F0} pictures a second {beside} units beside");
                T.Check(Beside(frame, 0.02f, told: true, startsBeside: 3f) < 0.6f, "one that broke elsewhere");
            }
        }

        [Test]
        private static void OneThatBrokeHereFirstIsStillPutRight() =>
            T.Check(Beside(1f / 60f, 0.03f, told: true, guestFirst: 0.06f) < 0.6f, "the word is about an earlier moment of the copy");

        [Test]
        private static void ASmallDifferenceIsLeft()
        {
            var slide = new BarrelSlide();
            slide.Was(0f, 0f, 0f, 1f, 0f);
            slide.Was(0.1f, 0.1f, 0f, 1f, 0f);
            slide.Told(0.05f, 0.05f, 0.09f, 1f, 0f);
            T.Check(!slide.Shifts(out _, out _, out _, out _), "nobody sees it");
        }

        [Test]
        private static void AWordWaitsUntilTheCopyIsSoOld()
        {
            var slide = new BarrelSlide();
            slide.Told(0.06f, 1f, 0f, 0f, 0f);
            slide.Was(0f, 0f, 0f, 0f, 0f);
            T.Check(!slide.Shifts(out _, out _, out _, out _), "not yet");
            slide.Was(0.08f, 0f, 0f, 0f, 0f);
            T.Check(slide.Shifts(out float x, out _, out _, out _) && Math.Abs(x - 1f) < 0.001f, "now");
            slide.Was(0.1f, 1f, 0f, 0f, 0f);
            T.Check(!slide.Shifts(out _, out _, out _, out _), "once");
        }

        [Test]
        private static void AWordAboutTheTimeBeforeItWasPutElsewhereIsPassedOver()
        {
            var slide = new BarrelSlide();
            slide.Was(0.05f, 5f, 0f, 0f, 0f);
            slide.PutElsewhere();
            slide.Was(0.1f, 0f, 0f, 0f, 0f);
            slide.Told(0.06f, 1f, 0f, 0f, 0f);
            T.Check(!slide.Shifts(out _, out _, out _, out _), "it would be shifted twice");
            slide.Told(0.12f, 1f, 0f, 0f, 0f);
            slide.Was(0.12f, 0f, 0f, 0f, 0f);
            T.Check(slide.Shifts(out _, out _, out _, out _), "a later one counts");
        }

        [Test]
        private static void ALongFrameIsOneWord()
        {
            var slide = new BarrelSlide();
            T.Check(!slide.ToTell(0.05f) && slide.ToTell(0.2f) && !slide.ToTell(0.21f) && slide.ToTell(0.25f), "0.2 s: three were due");
        }
    }
}
