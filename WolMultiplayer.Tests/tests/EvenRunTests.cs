// Network/EvenRun.cs
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EvenRunTests
    {
        private const float Speed = 9.4f, Drag = 8f, StepSec = 0.01f;

        // How far a runner comes in a second: the game gives it its speed once a picture, and the body loses some of it in each step. kept: how often this kept its speed up.
        private static float Way(float perSec, bool evenly, out int kept)
        {
            var run = new EvenRun();
            float way = 0f, speed = 0f, picture = 0f;
            kept = 0;
            for (int step = 0; step < 100; step++)
            {
                if (step * StepSec >= picture - 0.0001f)
                {
                    speed = Speed;
                    run.Begin(new Vector2(speed, 0f));
                    while (step * StepSec >= picture - 0.0001f) picture += 1f / perSec;
                }
                if (evenly && run.Step(new Vector2(speed, 0f), Drag, StepSec, out Vector2 keeps))
                {
                    speed = keeps.x;
                    kept++;
                }
                speed /= 1f + Drag * StepSec;
                way += speed * StepSec;
            }
            return way;
        }

        // moments-random 2026-12-30_16-17-16, 311.4 s: 2.9 units on the host with pictures of 98 to 137 ms, 5.3 on its player's own screen.
        [Test]
        private static void AWizardRunsAsFarInLongPictures()
        {
            float usual = Way(60f, true, out int kept);
            T.Equal(0, kept, "nothing changes at 60 pictures a second");
            Way(144f, true, out kept);
            T.Equal(0, kept, "nor at 144");
            foreach (float perSec in new[] { 30f, 20f, 12f, 8f })
            {
                float way = Way(perSec, true, out kept), games = Way(perSec, false, out _);
                T.Check(kept > 0 && System.Math.Abs(way - usual) < 0.04f * usual, $"{perSec} pictures a second: {way:F2} units, {usual:F2} at 60");
                T.Check(games < way, $"{perSec} pictures a second, by the game alone: {games:F2}");
            }
            T.Check(Way(8f, false, out _) < 0.75f * usual, "the game alone loses more than a quarter at 8");
        }

        [Test]
        private static void WhatAWallOrABlowDoesToItStays()
        {
            foreach (var other in new[] { new Vector2(0f, 0f), new Vector2(0f, Speed), new Vector2(3f * Speed, 0f) })
            {
                var run = new EvenRun();
                run.Begin(new Vector2(Speed, 0f));
                float speed = Speed;
                for (int i = 0; i < 4; i++)
                {
                    if (run.Step(new Vector2(speed, 0f), Drag, StepSec, out Vector2 keeps)) speed = keeps.x;
                    speed /= 1f + Drag * StepSec;
                }
                T.Check(!run.Step(other, Drag, StepSec, out Vector2 left) && left.x == other.x && left.y == other.y, $"{other.x}, {other.y} is left alone");
                T.Check(!run.Step(new Vector2(speed, 0f), Drag, StepSec, out _), "until the game gives it a speed again");
            }
        }

        [Test]
        private static void InAStandstillItComesToRest()
        {
            var run = new EvenRun();
            run.Begin(new Vector2(Speed, 0f));
            float speed = Speed, way = 0f;
            for (int i = 0; i < 100; i++)
            {
                if (run.Step(new Vector2(speed, 0f), Drag, StepSec, out Vector2 keeps)) speed = keeps.x;
                speed /= 1f + Drag * StepSec;
                way += speed * StepSec;
            }
            T.Check(speed < 0.05f && way < Speed * (EvenRun.LongestSec + 1f / Drag), $"it went {way:F2} units");
            run.Clear();
            T.Check(!run.Step(new Vector2(speed, 0f), Drag, StepSec, out _), "over");
        }
    }
}
