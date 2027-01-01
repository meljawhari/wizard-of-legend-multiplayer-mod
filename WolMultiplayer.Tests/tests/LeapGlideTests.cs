using System;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LeapGlideTests
    {
        [Test]
        private static void ItGlidesAndEndsWhereTheHostsLands()
        {
            foreach (float picture in new[] { 1 / 144f, 1 / 60f, 1 / 30f, 0.3f })
            {
                var glide = new LeapGlide();
                T.Check(glide.Begin(new Vector2(2f, 1f), new Vector2(6f, -1f), false), "four and a half units are worth it");
                float x = 2f, y = 1f, sec = 0f, fastest = 0f;
                while (glide.Active)
                {
                    var by = glide.Step(picture);
                    x += by.x;
                    y += by.y;
                    sec += picture;
                    fastest = Math.Max(fastest, (float)Math.Sqrt(by.x * by.x + by.y * by.y) / picture);
                    T.Check(sec < 1f, "it comes to an end");
                }
                T.Check(Math.Abs(x - 6f) < 0.001f && Math.Abs(y + 1f) < 0.001f, $"it lands at {x}, {y}");
                T.Check(sec <= LeapGlide.GlideSec + picture + 0.001f, $"after {sec} s");
                T.Check(fastest < 25f, $"slower than a dash (39): {fastest}");
            }
        }

        [Test]
        private static void AtTheEdgeOfAPitALittleCountsToo()
        {
            Vector2 host = new Vector2(0.48f, 33.36f), here = new Vector2(0.67f, 33.36f); // moments-random-fight 2026-12-30_09-21-49, 248.1 s
            var glide = new LeapGlide();
            T.Check(!glide.Begin(here, host, false), "on firm ground it is put right after the landing");
            T.Check(glide.Begin(here, host, true), "the host's falls there, and this one would strike");
            float x = here.x;
            while (glide.Active) x += glide.Step(1 / 60f).x;
            T.Check(Math.Abs(x - host.x) < 0.001f, $"it lands at {x}");
            T.Check(!glide.Begin(host, host, true), "the same place");
        }

        // slam-lands+fps120 2026-12-31_07-19-20, 79.5 s: the copy came down at 4.75 where the host's did, and struck 5 to 15 ms before the news of the fall.
        [Test]
        private static void ACopyOverThePitFallsBeforeTheNews()
        {
            T.Check(LeapGlide.FallsBeforeTheNews(true, 0f, true, false), "the host's comes down over the pit there");
            T.Check(!LeapGlide.FallsBeforeTheNews(true, 0f, false, true), "the host's stands on firm ground and strikes, whatever is under the copy");
            T.Check(!LeapGlide.FallsBeforeTheNews(true, LeapGlide.Least, true, true), "the copy is elsewhere: it waits for the news");
            T.Check(LeapGlide.FallsBeforeTheNews(false, 0f, false, true) && !LeapGlide.FallsBeforeTheNews(false, 0f, true, false), "nobody told of it: only with the pit all around");
        }

        [Test]
        private static void NothingToDoAndStandstill()
        {
            var glide = new LeapGlide();
            T.Check(!glide.Begin(new Vector2(0f, 0f), new Vector2(0.05f, 0f), false) && !glide.Active, "nobody sees that");
            T.Check(!glide.Begin(new Vector2(0f, 0f), new Vector2(100f, 0f), false) && !glide.Active, "no leap goes that far");
            T.Check(glide.Begin(new Vector2(0f, 0f), new Vector2(3f, 0f), false), "begins");
            T.Check(glide.Step(0f).x == 0f && glide.Active, "the game stands still, and so does the wizard");
            glide.Clear();
            T.Check(!glide.Active && glide.Step(0.1f).x == 0f, "cleared");
        }
    }
}
