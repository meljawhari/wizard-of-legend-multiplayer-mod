// How the copy of another player's wizard walks on a guest (Network/CopyPath.cs).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CopyPathTests
    {
        private const float Tick = 0.001f, Input = 1f / 60f, Physics = 0.01f;
        private const float Run = 8.33f, Dash = 45f, DashSec = 0.15f; // run: smooth-versus 2026-12-28_00-04-02, 0.83 units in 100 ms

        private struct Order { public ushort Seq; public Vector2 Move; public bool Dashes; public float At; }
        private struct News { public ushort Applied; public Vector2 Place; public float At; }

        // A wizard as the game moves it: at a speed, in steps of the physics.
        private sealed class Walker
        {
            internal Vector2 Place, Move;
            internal ushort Seq;
            private Vector2 _dash;
            private float _dashesUntil = -1f;

            internal bool Stands(float now) => now >= _dashesUntil && Move.x == 0f && Move.y == 0f;
            internal float Speed(float now) => now < _dashesUntil || Stands(now) ? 0f : Run;

            internal void Take(Order order, float now)
            {
                Seq = order.Seq;
                Move = order.Move;
                if (!order.Dashes) return;
                _dash = order.Move;
                _dashesUntil = now + DashSec;
            }

            internal void Step(float now)
            {
                bool dashes = now < _dashesUntil;
                var way = dashes ? _dash : Move;
                float speed = dashes ? Dash : Run;
                Place += new Vector2(way.x * speed * Physics, way.y * speed * Physics);
            }

            internal MotionMeter.Picture Picture(float now) => Stands(now) ? MotionMeter.Picture.Stands : Speed(now) > 0f ? MotionMeter.Picture.Walks : MotionMeter.Picture.Other;
        }

        // As the scenario smooth: there and back, slanting, dashes, a circle, a rest.
        private static Vector2 Way(float t)
        {
            if (t < 0.7f) return new Vector2(1f, 0f);
            if (t < 1.4f) return new Vector2(-1f, 0f);
            if (t < 1.9f) return new Vector2(0.7071f, 0.7071f);
            if (t < 2.4f) return new Vector2(-0.7071f, -0.7071f);
            if (t < 2.6f) return new Vector2(0f, 0f);
            if (t < 3.3f) return new Vector2(-1f, 0f);
            if (t < 3.6f) return new Vector2(0f, 0f);
            if (t < 4.3f) return new Vector2(1f, 0f);
            if (t < 4.5f || t >= 5.5f) return new Vector2(0f, 0f);
            double turn = 2 * Math.PI * (t - 4.5f);
            return new Vector2((float)Math.Cos(turn), (float)Math.Sin(turn));
        }

        private sealed class Result
        {
            internal readonly MotionMeter Copy = new MotionMeter(), Original = new MotionMeter(), PlayedHere = new MotionMeter(); // the last: the original, looked at in the copy's frames
            internal float Apart, AtRest; // farthest from the host's way of the last 0.4 s; farthest once both have stood for 0.4 s
            internal int Placed;
        }

        // The host's own wizard on a guest. 144 pictures a second there, 120 here; both messages 60 times a second, or once in each of its pictures if they are fewer.
        private static Result Play(float delay, float jitter, float loss, bool oldWay, int seed = 7, float missed = -1f, float hostFps = 144f, float fps = 120f)
        {
            float hostFrame = 1f / hostFps, frame = 1f / fps, sends = Math.Max(Input, hostFrame);
            var random = new Random(seed);
            var result = new Result();
            Walker host = new Walker(), copy = new Walker();
            var orders = new Queue<Order>();
            var news = new Queue<News>();
            var path = new CopyPath();
            var lately = new List<Vector2>();
            float inputAt = 0f, newsAt = 0.004f, hostPicture = 0f, picture = 0f, arrives = 0f, restsSince = 0f, lapBefore = 0f;
            ushort seq = 0;
            Vector2 heard = new Vector2(0f, 0f);
            bool owesDash = false;
            float Arrival(float now) => arrives = Math.Max(arrives, now + Math.Max(0f, delay + (float)(random.NextDouble() * 2 - 1) * jitter));

            for (int tick = 1; tick * Tick < 24f; tick++)
            {
                float now = tick * Tick, lap = now % 6f;
                bool physics = tick % 10 == 0;
                if (now >= inputAt)
                {
                    inputAt += sends;
                    var order = new Order { Seq = ++seq, Move = Way(lap), Dashes = (lapBefore < 2.9f && lap >= 2.9f) || (lapBefore < 3.9f && lap >= 3.9f) };
                    lapBefore = lap;
                    host.Take(order, now);
                    order.Dashes |= owesDash; // a lost press comes with the next message
                    order.At = Arrival(now);
                    bool lost = random.NextDouble() < loss;
                    owesDash = order.Dashes && lost;
                    if (!lost) orders.Enqueue(order);
                }
                if (physics) host.Step(now);
                if (now >= newsAt)
                {
                    newsAt += sends;
                    var one = new News { Applied = host.Seq, Place = host.Place, At = Arrival(now) };
                    if (random.NextDouble() >= loss) news.Enqueue(one);
                }
                if (now >= hostPicture)
                {
                    hostPicture += hostFrame;
                    result.Original.Frame(host.Place.x, host.Place.y, hostFrame, host.Picture(now));
                    lately.Add(host.Place);
                    if (lately.Count > 0.4f * hostFps) lately.RemoveAt(0);
                }

                if (physics)
                {
                    copy.Step(now);
                    if (!oldWay) copy.Place += path.TakeBack(Physics, copy.Speed(now));
                }
                if (now < picture) continue;
                picture += frame;
                while (orders.Count > 0 && orders.Peek().At <= now)
                {
                    var order = orders.Dequeue();
                    if (missed >= 0f && now >= missed && order.Dashes)
                    {
                        missed = -1f;
                        order.Dashes = false;
                    }
                    copy.Take(order, now);
                }
                path.Record(copy.Seq, copy.Place, now, copy.Stands(now), false);
                News? newest = null;
                while (news.Count > 0 && news.Peek().At <= now) newest = news.Dequeue();
                if (newest is News say)
                {
                    bool same = Length(say.Place - heard) < 0.01f;
                    heard = say.Place;
                    if (oldWay) copy.Place = say.Place;
                    else if (path.Hear(say.Applied, say.Place, same, copy.Place, now) == CopyPath.Answer.Place)
                    {
                        copy.Place = say.Place;
                        path.Clear();
                        if (now > 1f) result.Placed++;
                    }
                }
                if (now < 0.5f) continue;
                result.Copy.Frame(copy.Place.x, copy.Place.y, frame, copy.Picture(now));
                result.PlayedHere.Frame(host.Place.x, host.Place.y, frame, host.Picture(now));
                float near = float.MaxValue;
                foreach (var at in lately) near = Math.Min(near, Length(at - copy.Place));
                result.Apart = Math.Max(result.Apart, near);
                if (!host.Stands(now) || !copy.Stands(now)) restsSince = now;
                if (now - restsSince > 0.4f) result.AtRest = Math.Max(result.AtRest, Length(host.Place - copy.Place));
            }
            return result;
        }

        private static float Length(Vector2 v) => (float)Math.Sqrt(v.x * v.x + v.y * v.y);

        private static string Say(Result r) => $"{r.Copy.BackSteps} steps back (longest {r.Copy.LongestBack:F2}), {r.Copy.Uneven} % uneven, jump {r.Copy.Jump:F2}, apart {r.Apart:F2}, at rest {r.AtRest:F2}, placed {r.Placed}"
            + $"; original {r.Original.BackSteps}, {r.Original.Uneven} %";

        // Measured before the repair, walks without enemies: 15 to 21 steps back in half a minute on a good line, 36 at 100 ms, 45 at 200 ms, 131 with 50 ms of jitter; the original none.
        [Test]
        private static void TheCopyWalksAsEvenlyAsTheOriginal()
        {
            // delay and jitter in seconds, share lost: this computer, wan-100, wan-200, jitter-50, lossy-5
            // shows: for wan-100 the news of this computed line always comes at the same moment after the input, and nothing was to be seen; in the game it was
            foreach (var (delay, jitter, loss, apart, shows) in new[] { (0.012f, 0.004f, 0f, 0.4f, true), (0.05f, 0.004f, 0.002f, 0.4f, false),
                         (0.1f, 0.008f, 0.005f, 0.4f, true), (0.06f, 0.05f, 0f, 1f, true), (0.025f, 0.005f, 0.05f, 0.4f, true) })
                for (int seed = 1; seed <= 5; seed++)
                {
                    var now = Play(delay, jitter, loss, false, seed);
                    var before = Play(delay, jitter, loss, true, seed);
                    string what = $"{delay * 1000f:F0} ms +- {jitter * 1000f:F0}, {loss * 100f:F1} % lost, seed {seed}: {Say(now)} | put on every news: {Say(before)}";
                    T.Check(!shows || before.Copy.BackSteps > 0, "the measure must see the way before. " + what);
                    T.Check(now.Original.BackSteps == 0 && now.Copy.BackSteps <= (jitter > 0.01f ? 2 : 0), "steps back. " + what);
                    T.Check(now.Copy.Uneven <= now.Original.Uneven, "as even. " + what);
                    T.Check(now.Apart <= apart, "beside the host's way. " + what);
                    T.Check(now.AtRest < 0.1f && now.Placed == 0, "ends where the host's does. " + what);
                }
        }

        // One of the two computers is slow. The body moves in steps of 0.01 s, none or one of them in a frame at 144, so it is uneven there anywhere and is compared with the original in the same frames.
        // One step in 24 s at 30 frames: a copy takes an input up to a frame late, comes to rest up to 0.4 units beside the host's, eases there, and is counted as it sets out the other way.
        [Test]
        private static void OnASlowComputerTheOthersWalkEvenlyToo()
        {
            foreach (var (hostFps, fps) in new[] { (30f, 144f), (144f, 30f), (30f, 30f), (60f, 144f) })
                foreach (var (delay, jitter, loss) in new[] { (0.012f, 0.004f, 0f), (0.05f, 0.004f, 0.002f), (0.1f, 0.008f, 0.005f) })
                    for (int seed = 1; seed <= 5; seed++)
                    {
                        var now = Play(delay, jitter, loss, false, seed, -1f, hostFps, fps);
                        string what = $"{hostFps} frames on the host, {fps} here, {delay * 1000f:F0} ms, seed {seed}: {Say(now)}";
                        T.Check(now.Original.BackSteps == 0 && now.Copy.BackSteps <= (fps < 60f ? 1 : 0), "steps back. " + what);
                        T.Check(now.Copy.Uneven <= now.PlayedHere.Uneven + 5, $"as even as one that is played here ({now.PlayedHere.Uneven} %). " + what);
                        T.Check(now.Apart <= 0.6f + Dash * 0.5f / hostFps && now.AtRest < 0.1f && now.Placed == 0, "beside the host's way. " + what);
                    }
        }

        // All of the game's own states of a wizard, arcana left out.
        [Test]
        private static void TheSlideAfterADashIsAWayOfItsOwn()
        {
            foreach (string state in new[] { "Idle", "Run", "PlayerSlide" }) T.Check(CopyPath.GoesByItself(state), state);
            foreach (string state in new[] { "Hurt", "Frozen", "PlayerParry", "Dead", "Fall", "TeleToLoc", "Paused", "" }) T.Check(!CopyPath.GoesByItself(state), state);
        }

        [Test]
        private static void ADashThatNeverHappenedHereIsMadeUpFor()
        {
            var r = Play(0.05f, 0.005f, 0f, false, 1, 8f);
            T.Check(r.AtRest < 0.1f, Say(r));
            T.Check(r.Apart < Dash * DashSec, Say(r));
        }

        private static void Close(float want, float is_, float by, string what) => T.Check(Math.Abs(want - is_) <= by, $"{what}: {is_}, expected {want}");

        // versus-match 2026-12-29_06-06-54, 302.8 s: thrown for 0.1 s, 0.75 units behind the host's as that was over, and it ran on at once.
        [Test]
        private static void OneThatRunsOnAfterABlowIsSoonWhereTheHostsIs()
        {
            foreach (bool afterBlow in new[] { false, true })
            {
                var path = new CopyPath();
                var here = new Vector2(0f, 0f);
                for (int i = 0; i < 12; i++) // 0.12 s
                {
                    float now = i * Physics;
                    path.Record((ushort)i, here, now, false, false);
                    if (i > 0) path.Hear((ushort)i, new Vector2(Run * now, 0.75f), false, here, now);
                    here += path.TakeBack(Physics, Run, afterBlow);
                    here.x += Run * Physics;
                }
                T.Check(afterBlow ? 0.75f - here.y < 0.1f : 0.75f - here.y > 0.4f, $"{0.75f - here.y} units beside the host's after 0.12 s, after a blow: {afterBlow}");
            }
        }

        // The host's wizard is taken along at 5 units a second, for instance by an enemy that walks into it. Nobody presses anything.
        [Test]
        private static void OneThatStandsAndIsMovedOnTheHostFollows()
        {
            var path = new CopyPath();
            float here = 0f, most = 0f, back = 0f;
            for (int i = 0; i < 240; i++)
            {
                float now = i * Physics, host = 5f * Math.Min(1f, Math.Max(0f, now - 0.5f));
                path.Record((ushort)(i * 6 / 10), new Vector2(here, 0f), now, true, false);
                if (i % 2 == 0) T.Check(path.Hear((ushort)(i * 6 / 10), new Vector2(host, 0f), now < 0.5f || now > 1.5f, new Vector2(here, 0f), now) == CopyPath.Answer.Fine, "never put there");
                float step = path.TakeBack(Physics, 0f).x;
                back = Math.Min(back, step);
                here += step;
                most = Math.Max(most, host - here);
            }
            T.Check(most < 0.5f && back >= 0f, $"behind by {most} at most, {back}");
            Close(5f, here, 0.05f, "where it is in the end");
        }

        // An enemy pushes the host's wizard, which only stands, for some seconds. moments-random-refused 2026-12-28_15-34-31: 95 % uneven on the guests, 41 on the host.
        [Test]
        private static void OneThatIsPushedGoesAsEvenlyAsOnTheHost()
        {
            // Before: 93, 83, 54 and 19 %, with doubled news 94, 91, 61 and 36. It gets under way within some frames, so it is never quite as even.
            foreach (float speed in new[] { 3f, 5f, 8f, 12f })
                foreach (int doubled in new[] { 0, 7 }) // each seventh news says the same place twice, as if the host's stood
                {
                    var path = new CopyPath();
                    MotionMeter there = new MotionMeter(), copy = new MotionMeter();
                    float here = 0f, host = 0f, told = 0f, most = 0f;
                    int news = 0;
                    for (int i = 0; i < 400; i++)
                    {
                        float now = i * Physics;
                        if (now >= 0.5f) host += speed * Physics;
                        path.Record((ushort)(i * 6 / 10), new Vector2(here, 0f), now, true, false);
                        if (i % 2 == 0)
                        {
                            float place = doubled > 0 && ++news % doubled == 0 ? told : host;
                            path.Hear((ushort)(i * 6 / 10), new Vector2(place, 0f), place == told, new Vector2(here, 0f), now);
                            told = place;
                        }
                        here += path.TakeBack(Physics, 0f).x;
                        most = Math.Max(most, host - here);
                        there.Frame(host, 0f, Physics, MotionMeter.Picture.Stands);
                        copy.Frame(here, 0f, Physics, MotionMeter.Picture.Stands);
                    }
                    T.Check(there.Uneven >= 0 && copy.Uneven <= there.Uneven + 25, $"{speed} units a second, doubled {doubled}: {copy.Uneven} % uneven, {there.Uneven} on the host");
                    T.Check(most < 0.35f + speed * 0.06f, $"{speed} units a second: behind by {most}");
                }
        }

        [Test]
        private static void WhatTheHostPutElsewhereIsThereAtOnce()
        {
            var path = new CopyPath();
            var here = new Vector2(0f, 0f);
            for (ushort seq = 65530; seq != 10; seq++) // over the end of the numbers
            {
                float now = (ushort)(seq + 10) * Input;
                path.Record(seq, here, now, false, false);
                T.Check(path.Hear(seq, here, true, here, now) == CopyPath.Answer.Fine && Length(path.Left) < 0.001f, "all is well");
            }
            T.Check(path.Hear(9, new Vector2(7f, 0f), false, here, 0.4f) == CopyPath.Answer.Place, "7 units");
        }

        // A corner holds the copy: nothing that it takes back brings it nearer.
        [Test]
        private static void OneThatIsHeldHereIsPutThereAfterAMoment()
        {
            var path = new CopyPath();
            int seq = 0;
            for (; seq < 100; seq++)
            {
                float now = seq * Input;
                path.Record((ushort)seq, new Vector2(0f, 0f), now, false, false);
                if (path.Hear((ushort)seq, new Vector2(seq * Run * Input, 0f), false, new Vector2(0f, 0f), now) == CopyPath.Answer.Place) break;
            }
            Close(1.5f / Run + 0.25f, seq * Input, 0.05f, "seconds");
        }

        // A pillar at x = 1 holds the copy, and the host's wizard has gone past it on the other side and runs down. Seconds until the copy is put there, after
        // the host's was 1.5 units off.
        private static float HeldByAWall(bool counted)
        {
            var path = new CopyPath();
            Vector2 here = new Vector2(1f, 0f), host = here;
            float offSince = -1f;
            for (int tick = 1; tick < 300; tick++)
            {
                float now = tick * Physics;
                host += tick < 40 ? new Vector2(-Run * Physics, 0f) : new Vector2(0f, (tick / 40 % 2 == 0 ? -1f : 1f) * Run * Physics);
                if (offSince < 0f && Length(host - here) >= 1.5f) offSince = now;
                var step = path.TakeBack(Physics, 0f);
                var stopped = CopyPath.StoppedPart(step, here.x - 1f, new Vector2(1f, 0f));
                if (counted) path.WasStopped(stopped);
                here += step - stopped;
                T.Check(here.x >= 0.999f, "not through the pillar");
                ushort seq = (ushort)(tick * 6 / 10);
                path.Record(seq, here, now, false, false);
                if (path.Hear(seq, host, false, here, now) == CopyPath.Answer.Place) return now - offSince;
            }
            return 9f;
        }

        [Test]
        private static void WhatAWallStopsIsNoCorrection()
        {
            float before = HeldByAWall(false), now = HeldByAWall(true);
            T.Check(now <= 0.3f, $"put there {now} s after it was 1.5 units off");
            T.Check(before > now + 0.1f, $"the fault shows: {before} s");
        }

        // The corner of a wall: the host's wizard came past it, runs against its side and slides up. The copy was a little lower, runs along below the wall and is
        // pulled back as fast as it runs. Seconds for which it was seen 1.5 units off.
        [Test]
        private static void OneThatRanPastACornerIsPutThereSoon()
        {
            var path = new CopyPath();
            Vector2 here = new Vector2(0f, -0.2f);
            float offFor = 0f;
            int placed = 0;
            for (int tick = 1; tick < 120; tick++)
            {
                float now = tick * Physics;
                var host = new Vector2(0f, 0.8f - 0.8f * (float)Math.Exp(-now / 0.15f));
                here += new Vector2(-Run * Physics, 0f);
                var step = path.TakeBack(Physics, Run);
                var stopped = CopyPath.StoppedPart(step, -0.2f - here.y, new Vector2(0f, -1f));
                if (Length(stopped) > 0f) path.WasStopped(stopped);
                here += step - stopped;
                if (Length(host - here) >= 1.5f) offFor += Physics;
                ushort seq = (ushort)(tick * 6 / 10);
                path.Record(seq, here, now, false, false);
                if (path.Hear(seq, host, false, here, now) != CopyPath.Answer.Place) continue;
                placed++;
                break; // there the same wall stops it
            }
            T.Check(placed == 1 && offFor <= 0.05f, $"put there {placed} times, {offFor} s at 1.5 units or more");
        }

        // The same without a wall in the way: something else keeps it from the host's.
        [Test]
        private static void OneThatIsPulledAsFastAsItWalksIsSeenToBeOff()
        {
            var path = new CopyPath();
            Vector2 here = new Vector2(0f, 0f), host = new Vector2(0f, 1.2f);
            float offSince = -1f, putAfter = -1f;
            for (int tick = 1; tick < 200 && putAfter < 0f; tick++)
            {
                float now = tick * Physics;
                here += new Vector2(-Run * Physics, 0f);
                var step = path.TakeBack(Physics, Run);
                here += new Vector2(step.x, 0f);
                path.WasStopped(new Vector2(0f, step.y * 0.3f));
                if (offSince < 0f && Length(host - here) >= 1.5f) offSince = now;
                ushort seq = (ushort)(tick * 6 / 10);
                path.Record(seq, here, now, false, false);
                if (path.Hear(seq, host, false, here, now) == CopyPath.Answer.Place) putAfter = now - offSince;
            }
            T.Check(putAfter >= 0f && putAfter <= 0.35f, $"put there {putAfter} s after it was 1.5 units off");
        }

        [Test]
        private static void AWallStopsOnlyWhatGoesIntoIt()
        {
            void Is(float x, float y, Vector2 step, float free, string what)
            {
                var part = CopyPath.StoppedPart(step, free, new Vector2(1f, 0f)); // the wall is on the left
                Close(x, part.x, 0.001f, what + ", x");
                Close(y, part.y, 0.001f, what + ", y");
            }
            Is(-0.2f, 0f, new Vector2(-0.2f, 0f), 0f, "against it");
            Is(-0.1f, 0f, new Vector2(-0.2f, 0f), 0.1f, "the first half is free");
            Is(0f, 0f, new Vector2(-0.2f, 0f), 0.3f, "it is farther away");
            Is(0f, 0f, new Vector2(0.2f, 0.1f), 0f, "away from it");
            Is(0f, 0f, new Vector2(0f, 0.2f), 0f, "along it");
            Is(-0.3f, 0f, new Vector2(-0.3f, 0.4f), 0f, "slides on along it");
        }

        private const int DashSteps = 15;

        // The host's wizard dashes once. The guest's frame in which the copy begins to is long, before it takes the input or after that, and the news behind it already
        // has the host's on its way. How much farther than the host's the copy goes; told: the path knows of the dash.
        private static float GoesFarther(float before, float after, bool told, out float beside)
        {
            const float DashAt = 1f, Trip = 0.012f, Frame = 0.016f;
            var way = new Vector2(0.6f, 0.8f);
            Vector2 HostAt(float now)
            {
                float far = Dash * Physics * Math.Max(0, Math.Min(DashSteps, (int)((now - DashAt) / Physics)));
                return new Vector2(way.x * far, way.y * far);
            }
            ushort InputAt(float now) => (ushort)(100 + now / Input);

            var path = new CopyPath();
            var copy = new Vector2(0f, 0f);
            float now = 0f, physics = 0f, farthest = 0f, heardAt = 0f;
            int left = -1; // steps of its dash, -1 = it has not begun
            while (now < 2f)
            {
                for (; physics <= now; physics += Physics)
                {
                    if (left > 0)
                    {
                        copy += new Vector2(way.x * Dash * Physics, way.y * Dash * Physics);
                        left--;
                    }
                    copy += path.TakeBack(Physics, 0f);
                }
                bool begins = left < 0 && now >= DashAt + Trip;
                if (begins) now += before;
                if (begins) left = DashSteps;
                float next = now + Frame;
                if (begins) next = (now += after) + Frame;
                path.Record(InputAt(now - Trip), copy, now, left <= 0, false);
                float at = (float)Math.Floor((now - Trip) / Input) * Input;
                if (at > heardAt)
                {
                    heardAt = at;
                    bool stands = Length(HostAt(at) - HostAt(at - Input)) < 0.01f;
                    T.Check(path.Hear(InputAt(at + 0.001f), HostAt(at), stands, copy, now, told && left > 0 ? way : new Vector2(0f, 0f)) == CopyPath.Answer.Fine, "never put there");
                }
                farthest = Math.Max(farthest, copy.x * way.x + copy.y * way.y);
                now = next;
            }
            beside = Length(HostAt(now) - copy);
            return farthest - DashSteps * Dash * Physics;
        }

        [Test]
        private static void ACopyThatBeginsItsDashLateGoesNoFarther()
        {
            foreach (var (before, after) in new[] { (0f, 0f), (0f, 0.03f), (0f, 0.07f), (0.06f, 0f), (0.1f, 0f), (0.05f, 0.05f) })
            {
                float now = GoesFarther(before, after, true, out float beside), was = GoesFarther(before, after, false, out _);
                string what = $"{before * 1000f:F0} ms before it began, {after * 1000f:F0} after: {now:F2} units farther, {was:F2} without knowing of the dash, {beside:F2} beside it in the end";
                T.Check(now < 0.3f && beside < 0.1f, what);
                T.Check(before + after < 0.06f || was > 0.8f, "the fault shows. " + what);
            }
        }

        // Relics-6 2026-12-29_19-52-24, 130.1 s: one frame of 98 ms, and the news at its end has the press and the host's wizard 3.89 units on its way. The next picture's physics come first,
        // and only then the copy reads the press.
        private static float BeginsItsDashAt(bool told)
        {
            var path = new CopyPath();
            var copy = new Vector2(0f, 0f);
            float now = 0f;
            ushort seq = 100;
            for (; now < 0.5f; now += Input)
            {
                path.Record(++seq, copy, now, true, false);
                path.Hear(seq, copy, true, copy, now);
            }
            now += 0.0976f;
            path.Record(seq += 6, copy, now, true, false);
            T.Check(path.Hear(seq, new Vector2(0f, -3.89f), false, copy, now, default(Vector2), told) == CopyPath.Answer.Fine, "not put there");
            for (float left = 0.0976f; left > 0f; left -= Physics) copy += path.TakeBack(Physics, 0f);
            return Length(copy);
        }

        [Test]
        private static void ACopyBeginsItsDashWhereItStood()
        {
            float now = BeginsItsDashAt(true), was = BeginsItsDashAt(false);
            T.Check(now < 0.01f, $"{now:F2} units from there");
            T.Check(was > 3f, $"the fault shows: {was:F2} units without knowing that a dash comes");
        }

        [Test]
        private static void TheStandstillItselfDoesNotUseUpTheWait()
        {
            // No-aim 2026-12-30_13-36-31, 19.4 s: the guest's game stood still for 255 ms, and its copy was still in a Fireball as the news of the host's dash came, 5.2 units on.
            var path = new CopyPath();
            var copy = new Vector2(0f, 0f);
            ushort seq = 100;
            foreach (float at in new[] { 0f, 0.255f, 0.27f })
            {
                path.Record(++seq, copy, at, false, false);
                var answer = path.Hear(seq, new Vector2(5.2f, 0f), false, copy, at, default(Vector2), true);
                T.Check(answer == CopyPath.Answer.Fine && Length(path.Left) == 0f, $"not led at {at:F3} s: {Length(path.Left):F2} units");
            }
        }

        [Test]
        private static void APressThatNeverGetsItsTurnHoldsNothingUp()
        {
            var path = new CopyPath();
            var copy = new Vector2(0f, 0f);
            float now = 0f, came = -1f;
            for (ushort seq = 100; now < 1f; now += Input)
            {
                path.Record(++seq, copy, now, true, true);
                if (path.Hear(seq, new Vector2(2f, 0f), true, copy, now, default(Vector2), true) == CopyPath.Answer.Place || Length(path.Left) > 0f)
                {
                    came = now;
                    break;
                }
            }
            T.Check(came >= CopyPath.ComesSec && came < CopyPath.ComesSec + 0.1f, $"compared again after {came:F2} s");
        }

        [Test]
        private static void OnlyTheLeadOfADashIsLeftOut()
        {
            var right = new Vector2(2f, 0f);
            void Is(Vector2 want, Vector2 off, Vector2 dash, string what) => T.Check(Length(want - CopyPath.WithoutLead(off, dash)) < 0.001f, what);
            Is(new Vector2(0f, 0.5f), new Vector2(3f, 0.5f), right, "ahead and beside: beside is taken back");
            Is(new Vector2(-1f, 0.5f), new Vector2(-1f, 0.5f), right, "the copy is ahead");
            Is(new Vector2(3f, 0.5f), new Vector2(3f, 0.5f), new Vector2(0f, 0f), "no dash");
        }

        [Test]
        private static void OnlyAfterALongFrameIsOnePutThereThatIsHit()
        {
            foreach (float fps in new[] { 25f, 30f, 60f, 144f }) T.Check(!CopyPath.FollowsAtOnce(1f / fps, false), fps + " frames a second");
            foreach (float sec in new[] { 0.0791f, 0.0708f, 0.3f }) T.Check(CopyPath.FollowsAtOnce(sec, false), sec + " s"); // the first two: relics-duel-7 and -5
        }

        // The place of a copy that is hit, picture by picture, as WizardCopies does it. The steps' unevenness: how much each differs from the one before.
        private static float Uneven(float[] frames, bool remembers, out int changes)
        {
            const float Pushed = 2.6f, Fades = 0.12f, Trip = 0.036f;
            float Host(float at) => at <= 0f ? 0f : Pushed * (1f - (float)Math.Exp(-at / Fades));
            var copy = new Vector2(0f, 0f);
            var host = copy;
            float now = 0f, physics = 0f, step = 0f, uneven = 0f;
            bool put = false;
            changes = 0;
            for (int i = 0; now < 0.6f; i++)
            {
                float frame = frames[i % frames.Length], was = copy.x;
                now += frame;
                for (; physics + Physics <= now; physics += Physics) copy += CopyPath.Follow(copy, host, Physics);
                host = new Vector2(Host(now - Trip), 0f);
                bool puts = CopyPath.FollowsAtOnce(frame, remembers && put);
                if (i > 0 && puts != put) changes++;
                put = puts;
                if (put) copy = host;
                uneven += Math.Abs(copy.x - was - step);
                step = copy.x - was;
            }
            return uneven;
        }

        [Test]
        private static void AtAboutTwentyPicturesASecondItIsNotPutThereByTurns()
        {
            var frames = new[] { 0.055f, 0.045f };
            float now = Uneven(frames, true, out int changes), before = Uneven(frames, false, out int changedBefore);
            T.Check(changes == 0 && changedBefore > 4, $"{changes} changes, {changedBefore} before");
            T.Check(now < 0.7f * before, $"steps differ by {now:F2} in all, {before:F2} before");
            T.Check(!CopyPath.FollowsAtOnce(1f / 60f, true) && !CopyPath.FollowsAtOnce(1f / 30f, true), "after a single long frame it follows again");
        }

        // Then no enemy may hold or push it (BodyOverlaps).
        [Test]
        private static void OnlyOneThatIsClearlyOffIsLedBack()
        {
            foreach (var (off, led) in new[] { (0f, false), (0.25f, false), (0.48f, true), (1.2f, true) })
            {
                var path = new CopyPath();
                for (ushort i = 0; i < 10; i++) path.Record(i, new Vector2(0f, -off), i / 60f, false, false);
                T.Check(!path.IsLed, "nothing heard yet");
                path.Hear(5, new Vector2(0f, 0f), true, new Vector2(0f, -off), 10 / 60f);
                T.Check(path.IsLed == led, $"{off} units off: {path.IsLed}");
            }
        }

        // In slow motion the game's steps are shorter and as many: half a second of the player's takes back as much as at any time.
        [Test]
        private static void InSlowMotionACopyComesBackAsFast()
        {
            foreach (float scale in new[] { 1f, 0.3f, 0.05f })
            {
                Vector2 here = new Vector2(3f, 0f), host = new Vector2(0f, 0f);
                for (int i = 0; i < 50; i++) here += CopyPath.Follow(here, host, PositionHistory.RealSec(0.01f * scale, scale));
                T.Check(Length(here) < 0.1f, $"time at {scale}: {Length(here)} left");
            }
            T.Check(PositionHistory.RealSec(0.01f, 0f) == 0.01f && PositionHistory.RealSec(0.01f, 2f) == 0.01f, "no slow motion");
        }

        // moved-aside-versus 2026-12-28_15-57-04: the scenario looked after 0.7 s, and the copy was still 0.57 units off, on its way.
        [Test]
        private static void AScenarioKnowsHowLongACopyTakesToComeBack()
        {
            foreach (var (from, to) in new[] { (1.4f, 0.4f), (1.4f, 0.2f), (1f, 0.4f), (0.5f, 0.2f), (1.4f, 1.1f) })
            {
                var path = new CopyPath();
                Vector2 here = new Vector2(from, 0f), host = new Vector2(0f, 0f);
                float took = -1f;
                for (int i = 0; i < 600 && took < 0f; i++)
                {
                    float now = i * Physics;
                    path.Record((ushort)(100 + i), here, now, false, false); // it casts
                    T.Check(path.Hear((ushort)(100 + i), host, true, here, now) == CopyPath.Answer.Fine, "never put there");
                    here += path.TakeBack(Physics, 0f);
                    if (Length(here) <= to) took = now;
                }
                float said = CopyPath.SecToComeBack(from, to);
                // The last quick step takes up to a tenth of the unit that is walked off at 0.6 a second.
                const float QuickStep = 0.1f / 0.6f;
                T.Check(took >= 0f && took < said + 0.02f && took > said - QuickStep - 0.02f, $"from {from} to {to}: {took:F2} s, said {said:F2}");
            }
        }

        // playthrough-loop 2026-12-28_07-03-33, 1222.3 s: 0.78 units below the host's for two seconds. With a wall between them it is there after 0.1 s (playthrough-air 2026-12-29_21-23-36, 650.5 s).
        [Test]
        private static void OneThatIsHeldALittleOffIsPutThere()
        {
            foreach (var (what, off, wall, body, stands, soonest, latest) in new[]
            {
                ("a wall holds it", 0.78f, true, false, true, 0.1f, 0.25f), ("something else holds it", 0.78f, false, true, true, 0.4f, 0.7f), ("it comes back by itself", 0.9f, false, false, true, -1f, -1f),
                ("hardly off", 0.4f, true, false, true, -1f, -1f), ("the host's goes on", 0.78f, true, false, false, -1f, -1f),
            })
            {
                const float Step = 1f / 60f;
                var path = new CopyPath();
                var here = new Vector2(0f, -off);
                float at = -1f;
                for (int i = 0; i < 90 && at < 0f; i++)
                {
                    path.Record((ushort)i, here, i * Step, false, false);
                    if (path.Hear((ushort)i, new Vector2(0f, 0f), stands, here, i * Step) == CopyPath.Answer.Place) at = i * Step;
                    var step = path.TakeBack(Step, 0f);
                    if (wall) path.WasStopped(step);
                    else if (!body) here += step;
                }
                T.Check(at >= soonest && at <= latest, $"{what}: put there at {at:F2}");
            }
        }

        // soak-versus-4p 2026-12-30_08-25-10, 834.7 s: the host's is held by a corner and creeps past it, the copy had come round it. Not one that walks on, however slowly the copy is brought after it.
        [Test]
        private static void OneThatCameRoundACornerIsPutBackThoughTheHostsCreeps()
        {
            foreach (var (what, pace, put) in new[] { ("creeps", 0.6f, true), ("creeps by jerks", -0.6f, true), ("slows down to a walk", 4f, false) })
            {
                const float Step = 1f / 60f, Beside = 1.4f; // less than what is put back whatever the host's does
                var path = new CopyPath();
                Vector2 here = new Vector2(0f, 0f), host = here, was = host;
                float at = -1f;
                for (int i = 0; i < 60 && at < 0f; i++)
                {
                    float now = i * Step;
                    path.Record((ushort)i, here, now, false, false);
                    bool stands = (host - was).x == 0f && (host - was).y == 0f && i > 0;
                    if (path.Hear((ushort)i, host, stands, here, now) == CopyPath.Answer.Place) at = now;
                    path.TakeBack(Step, Run);
                    was = host;
                    float goes = pace >= 0f ? pace * Step : i % 3 == 0 ? -3f * pace * Step : 0f;
                    host = new Vector2(0f, host.y + goes);
                    here = new Vector2(-Math.Min(Beside, -here.x + Run * Step), host.y);
                }
                T.Check(put ? at > 0.1f && at < 0.45f : at < 0f, $"{what}: put back at {at:F2}");
            }
        }

        // moments-random 2026-12-29_14-07-22, 228.4 s: the host's ran against a gap that is too narrow, the copy came through it.
        [Test]
        private static void OneThatSlippedThroughAGapIsPutBackSoon()
        {
            foreach (var (what, stands, comesBack, put) in new[] { ("slipped through", true, false, true), ("the host's came through too", false, false, false), ("it comes back", true, true, false) })
            {
                const float Step = 1f / 60f, Corner = 1.65f;
                var path = new CopyPath();
                var here = new Vector2(0f, comesBack ? -Corner : 0f);
                float at = -1f;
                for (int i = 0; i < 40 && at < 0f; i++)
                {
                    path.Record((ushort)i, here, i * Step, false, false);
                    var host = stands ? new Vector2(0f, 0f) : here;
                    if (path.Hear((ushort)i, host, stands, here, i * Step) == CopyPath.Answer.Place) at = i * Step;
                    var step = path.TakeBack(Step, Run);
                    if (comesBack) here += step;
                    else here = new Vector2(0f, Math.Min(Corner, here.y + Run * Step)); // its own run is stronger than what leads it back
                }
                T.Check(put ? at > 0.1f && at < 0.3f : at < 0f, $"{what}: put back at {at:F2}");
            }
        }

        // The inputs do not come, the places do.
        [Test]
        private static void WithoutAnythingToCompareItIsPutThereAfterAMoment()
        {
            var path = new CopyPath();
            path.Record(500, new Vector2(0f, 0f), 0f, false, false);
            T.Check(path.Hear(400, new Vector2(1f, 0f), false, new Vector2(0f, 0f), 0f) == CopyPath.Answer.Fine, "not yet");
            T.Check(path.Hear(401, new Vector2(1f, 0f), false, new Vector2(0f, 0f), 0.2f) == CopyPath.Answer.Fine && Length(path.Left) == 0f, "not yet");
            T.Check(path.Hear(402, new Vector2(1f, 0f), false, new Vector2(0f, 0f), 0.26f) == CopyPath.Answer.Place, "now");
        }

        [Test]
        private static void OneThatIsHeldFollowsWithoutAStepBack()
        {
            var here = new Vector2(0f, 0f);
            for (int i = 1; i <= 100; i++)
            {
                var host = new Vector2(i * Physics / Input >= 1f ? (int)(i * Physics / Input) * Input * 20f : 0f, 0f); // 20 units a second, 60 news
                var step = CopyPath.Follow(here, host, Physics);
                T.Check(step.x >= 0f, "back");
                here += step;
                T.Check(host.x - here.x < 0.8f, $"behind by {host.x - here.x}");
            }
        }

        [Test]
        private static void AnArcanaThatThrowsItsWizardForwardIsADashToo()
        {
            var blitz = new Vector2(48f, 0f);
            var way = CopyPath.WayOf(blitz);
            T.Check(way.x == blitz.x && way.y == blitz.y, "Blazing Blitz");
            T.Check(Length(CopyPath.WithoutLead(new Vector2(0.8f, 0.3f), way) - new Vector2(0f, 0.3f)) < 0.001f, "the host's is a picture ahead; what is beside the way counts");
            T.Check(Length(CopyPath.WayOf(new Vector2(0f, Run + 16f))) == 0f, "Frost Surf: its player steers");
            T.Check(Length(CopyPath.WayOf(new Vector2(0f, 0f))) == 0f, "at a wall");
        }

        // Eight walls round the middle, 8 units away and 2 thick, as shots-apart puts them round the target of the knights.
        private static bool Walls(Vector2 from, Vector2 way, out float distance, out Vector2 normal)
        {
            distance = float.MaxValue;
            normal = new Vector2(0f, 0f);
            float far = Length(way);
            for (int side = 0; side < 8; side++)
            {
                float x = (float)System.Math.Cos(side * System.Math.PI / 4), y = (float)System.Math.Sin(side * System.Math.PI / 4);
                float stands = from.x * x + from.y * y, goes = way.x * x + way.y * y;
                if (stands >= 8f) { distance = 0f; normal = new Vector2(-way.x / far, -way.y / far); return true; } // it begins in there
                if (goes <= 0f || stands + goes < 8f) continue;
                float at = far * (8f - stands) / goes;
                if (at < distance) { distance = at; normal = new Vector2(-x, -y); }
            }
            return distance < float.MaxValue;
        }

        [Test]
        private static void ALongStepEndsBeforeTheSecondWallToo()
        {
            for (int angle = 0; angle < 360; angle += 5)
                for (int side = -6; side <= 6; side++)
                {
                    float x = (float)System.Math.Cos(angle * System.Math.PI / 180), y = (float)System.Math.Sin(angle * System.Math.PI / 180);
                    var from = new Vector2(7f * x, 7f * y);
                    var step = CopyPath.UpToWalls(from, new Vector2(4f * x - side * y, 4f * y + side * x), 0.3f, Walls);
                    var to = from + step;
                    T.Check(!Walls(new Vector2(0f, 0f), to, out _, out _), $"from {angle} degrees, {side} aside: at {to.x:0.0}/{to.y:0.0}, in a wall");
                }
        }

        [Test]
        private static void AStepWithRoomIsWholeAndOneBesideAWallSlides()
        {
            var free = CopyPath.UpToWalls(new Vector2(0f, 0f), new Vector2(3f, 1f), 0.3f, Walls);
            T.Check(free.x == 3f && free.y == 1f, "nothing in the way");
            var slides = CopyPath.UpToWalls(new Vector2(7f, 0f), new Vector2(2f, 1f), 0.3f, Walls);
            T.Check(slides.x < 0.75f && slides.y > 0.9f, $"along the wall: {slides.x:0.00}/{slides.y:0.00}");
            var inside = CopyPath.UpToWalls(new Vector2(9f, 0f), new Vector2(1f, 0f), 0.3f, Walls);
            T.Check(Length(inside) < 0.01f, "one that is in a wall goes no deeper");
        }
    }
}
