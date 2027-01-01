// The own wizard while the host says that something drags or holds it, or that a hit throws it.
using System;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class GrabFollowTests
    {
        private static bool Near(float a, float b) => Math.Abs(a - b) < 0.001f;

        // spells-air 2026-12-27_21-52-33, 370.4 s: a vacuum shot of about 20 units a second, the pulled knight 0.12 s behind it on the guest's screen.
        [Test]
        private static void AShotHoldsWhomItPullsThoughHeFollowsLate()
        {
            T.Check(GrabFollow.Reach(2f, 20f, 0) > 20f * 0.12f, "a good line");
            T.Check(GrabFollow.Reach(2f, 20f, 200) > 20f * (0.12f + 0.2f), "a slow line");
            T.Check(Near(GrabFollow.Reach(2f, 0f, 200), 2f), "one that stands reaches as far as in the game");
            T.Check(Near(GrabFollow.Reach(2f, 20f, -1), GrabFollow.Reach(2f, 20f, 0)), "no round trip measured yet");
        }

        // 200 ms late and running: 1.6 u from the host's when the grab begins.
        [Test]
        private static void GoesToTheHostWithoutAJump()
        {
            var grab = new GrabFollow();
            float own = 1.6f, host = 0f, longest = 0f;
            for (int i = 0; i <= 12; i++)
            {
                float next = grab.Next(new Vector2(own, 0f), new Vector2(host, 0f), 5f + i / 60f).x;
                longest = Math.Max(longest, Math.Abs(next - own));
                own = next;
            }
            T.Check(longest < 0.3f, $"longest step {longest}");
            T.Check(Near(own, host), "at the host's place");
            grab.Next(new Vector2(own, 0f), new Vector2(0f, 0f), 5.3f);
            own = grab.Next(new Vector2(own, 0f), new Vector2(0.8f, 0f), 5.3f + 1f / 60f).x;
            T.Check(Near(own, 0.8f), "then exactly where the host's is");
        }

        // fault-wan-200, 2026-12-27, 53.7 s: hit on the host at 310.5 and thrown right, while the own one had
        // turned and stood at 309.3. A push of its own went left and ended 4.4 units off.
        [Test]
        private static void ThrownWhereTheHostsWasThrown()
        {
            float[] host = { 310.48f, 311.26f, 312.16f, 312.60f, 312.80f }; // every 0.1 s
            var follow = new GrabFollow();
            float own = 309.35f, longest = 0f;
            for (int i = 0; i <= 24; i++)
            {
                float t = i / 6f; // 60 a second
                int from = Math.Min((int)t, host.Length - 2);
                float there = host[from] + (host[from + 1] - host[from]) * (t - from);
                float next = follow.Next(new Vector2(own, 0f), new Vector2(there, 0f), 5f + i / 60f).x;
                T.Check(next >= own - 0.001f, "never the other way");
                longest = Math.Max(longest, next - own);
                own = next;
            }
            T.Check(longest < 0.35f, $"longest step {longest}");
            T.Check(Near(own, 312.80f), "it ends where the host's ends");
        }

        // versus-match 2026-12-29_20-41-31, 226.1 s: a stun of two pictures was over before the host's places after the blow were there.
        [Test]
        private static void WhatAShortStunLeftOutOfThePushIsMadeUpFor()
        {
            foreach (float came in new[] { 0f, 0.4f })
            {
                var push = new HeldPush();
                push.Take(new Vector2(30f, 0f));
                for (int i = 0; i < 4; i++) push.Step(5f, 1f / 60f);
                Vector2 owed = push.Missing(new Vector2(came, 0f)), off = new Vector2(owed.x + 0.3f, 0.4f); // off for another reason too
                float all = owed.x;
                T.Check(all > 1.2f - came && all < 2f - came, $"{all} are missing of the push");
                for (int i = 0; i < 9; i++) // 0.15 s
                {
                    var step = HeldPush.PayBack(owed, off, 1f / 60f);
                    T.Check(step.x > 0f && step.x < 0.6f && Near(step.y, 0f), $"no jump, and only the way of the push: {step.x}, {step.y}");
                    owed -= step;
                    off -= step;
                }
                T.Check(owed.x < 0.06f * all, $"{owed.x} of {all} left after 0.15 s");
            }
        }

        [Test]
        private static void WhatTheHostsDidNotGoEitherIsNotMadeUpFor()
        {
            var owed = new Vector2(1.5f, 0f);
            T.Check(HeldPush.PayBack(owed, new Vector2(0f, 1f), 1f / 60f).x == 0f, "a wall held the host's");
            T.Check(HeldPush.PayBack(owed, new Vector2(-1f, 0f), 1f / 60f).x == 0f, "the host's is behind");
            T.Check(HeldPush.PayBack(owed, new Vector2(0.2f, 0f), 10f).x <= 0.2f, "never past the host's place");
            T.Check(HeldPush.PayBack(new Vector2(0f, 0f), new Vector2(1f, 0f), 1f / 60f).x == 0f, "nothing is missing");
        }

        // moments-random-versus 2026-12-29_08-34-00, 167.0 s: a signature ended the stun here after 15 ms, on the host 40 ms later. In one slow picture no step is counted at all.
        [Test]
        private static void ACutStunMayMissAsMuchAsThePushGoesOn()
        {
            const float Step = 1f / 60f;
            foreach (int counted in new[] { 0, 1 })
            {
                var host = new HeldPush();
                var own = new HeldPush();
                host.Take(new Vector2(30f, 0f));
                own.Take(new Vector2(30f, 0f));
                for (int i = 0; i < counted; i++) own.Step(5f, Step);
                for (int i = 0; i < 4; i++) host.Step(5f, Step);
                float went = host.Missing(new Vector2(0f, 0f)).x, missing = own.Missing(new Vector2(0f, 0f)).x;
                T.Check(missing < 0.4f * went, $"the stun here had {missing} of {went}");
                T.Check(missing + own.GoesOn(5f, HeldPush.CutSec).x > went, "what goes on covers the rest");
            }
            var push = new HeldPush();
            T.Check(Near(push.GoesOn(5f, 0.1f).x, 0f), "no push");
            push.Take(new Vector2(30f, 0f));
            T.Check(Near(push.GoesOn(0f, 0.1f).x, 3f), "without friction");
        }

        // A stun of 40 ms ends in the middle of the push. The two slide the same way in all: together as far as the host's.
        [Test]
        private static void ThePushGoesOnAfterAShortStun()
        {
            const float Dt = 0.02f, Drag = 10f;
            float Slide(float speed, int steps)
            {
                float way = 0f;
                for (int i = 0; i < steps; i++) { speed *= 1f - Drag * Dt; way += speed * Dt; }
                return way;
            }
            var push = new HeldPush();
            push.Take(new Vector2(0f, 12f));
            for (int i = 0; i < 2; i++) { push.Take(new Vector2(0f, 0f)); push.Step(Drag, Dt); }
            float left = push.GiveBack().y;
            T.Check(Near(Slide(12f, 2) + Slide(left, 50), Slide(12f, 52)), "as far as the host's wizard");
            T.Check(left > 7f, "most of it is still to come");
            T.Check(Near(push.GiveBack().y, 0f), "only once");
            push.Take(new Vector2(3f, 0f));
            for (int i = 0; i < 5; i++) push.Step(100f, Dt);
            T.Check(Near(push.GiveBack().x, 0f), "never backwards");
        }

        // grabs 2026-12-29_21-44-46, shove-smooth: the host's frames took 73 and 54 ms, and each of its steps was taken in one picture.
        [Test]
        private static void AStepOfASlowHostIsNoJump()
        {
            const float Picture = 1f / 60f;
            foreach (int every in new[] { 1, 3, 5, 9 }) // pictures of the guest's for one of the host's
            {
                var follow = new GrabFollow();
                float own = 0f, longest = 0f, host = 0f;
                for (int i = 0; i < 60; i++)
                {
                    float now = 5f + i * Picture;
                    if (i % every == 0)
                    {
                        host = Math.Min(6f, 25f * i * Picture);
                        float heard = follow.Next(new Vector2(own, 0f), new Vector2(host, 0f), now).x;
                        longest = Math.Max(longest, heard - own);
                        own = heard;
                    }
                    else if (follow.Moves(now))
                    {
                        float next = follow.At(now).x;
                        T.Check(next >= own - 0.001f && next <= host + 0.001f, $"{every}: on its way, {own} to {next}");
                        longest = Math.Max(longest, next - own);
                        own = next;
                    }
                }
                // At 25 units a second it is 0.42 in a picture. Of a host that takes 150 ms the wizard goes the way in LongestLateSec.
                T.Check(longest < 0.9f, $"{every}: longest step {longest}");
                T.Check(Near(own, 6f), $"{every}: it ends where the host's ends, {own}");
            }
        }

        [Test]
        private static void EndsByItself()
        {
            var grab = new GrabFollow();
            T.Check(!grab.Active(0f), "free at first");
            grab.Next(new Vector2(0f, 0f), new Vector2(0f, 0f), 1f);
            T.Check(grab.Active(1.2f), "a late state changes nothing");
            T.Check(!grab.Active(1f + GrabFollow.LateSec), "no more states");
            grab.Next(new Vector2(0f, 0f), new Vector2(0f, 0f), 2f);
            grab.End();
            T.Check(!grab.Active(2f), "the host let go");
        }

        // fault-dropout-2s-on-mid-load, 2026-12-27, 49.5 s: the own wizard was put at 278.45 a moment before the news
        // that the host's had been put there too. It went on to 280.25, into a pit.
        [Test]
        private static void HostPutWhereTheOwnOneIsAlready()
        {
            var follow = new GrabFollow();
            float own = 278.45f;
            for (int i = 0; i <= 12; i++)
            {
                float host = i < 3 ? 275.6f : 278.45f;
                own = follow.Next(new Vector2(own, 0f), new Vector2(host, 0f), 5f + i / 60f).x;
                T.Check(own <= 278.451f, $"step {i}: {own}, past both places");
            }
            T.Check(Near(own, 278.45f), $"it ends at {own}");
        }

        [Test]
        private static void APushEndsWithTheFirstSpeedOfItsOwn()
        {
            T.Check(!HeldPush.IsOver(true, false, false), "it slides");
            T.Check(HeldPush.IsOver(false, false, false) && HeldPush.IsOver(true, true, false), "at rest, or it walks");
            T.Check(HeldPush.IsOver(true, false, true), "a dash is compared with the host's again");
        }

        [Test]
        private static void AnotherPlaceIsTakenAtOnce()
        {
            var at = new GrabFollow().Next(new Vector2(0f, 0f), new Vector2(20f, 0f), 1f);
            T.Check(Near(at.x, 20f), "no gliding across the floor");
        }
    }
}
