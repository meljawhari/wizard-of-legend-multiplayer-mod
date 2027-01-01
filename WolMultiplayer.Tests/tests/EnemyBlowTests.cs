// A blow throws an enemy: it sets off fast and slows down (Entity.HurtState). How the guest's copy goes that way, measured as in the game (MotionMeter).
using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EnemyBlowTests
    {
        // late-dash 2026-12-29_15-25-15_L1, both dummies, off the recordings of both screens: 1.8 units, of which 9.2 parts a second of what is left.
        private const float Far = 1.8f, Slows = 9.2f, Blow = 1f;
        private static float At(float now) => now < Blow ? 0f : Far * (1f - (float)Math.Exp(-Slows * (now - Blow)));


        private struct News { public float X, At, Sent; }

        internal static MotionMeter Play(float hostFrame, float delay, float jitter, int seed, out float beyond, string state = "Hurt", bool guestHangs = false, bool readsTheTime = true)
        {
            var random = new Random(seed);
            var line = new Queue<News>();
            var clock = new StreamClock();
            var meter = new MotionMeter();
            EnemyTrack? track = null;
            float hostNext = 0f, guestNext = 0.003f, lastSend = -1f, arrives = 0f;
            ushort tick = 0;
            bool hung = false;
            float began = 0f;
            beyond = 0f;
            for (float now = 0f; now < 3f; now += 0.0005f)
            {
                if (now >= hostNext)
                {
                    float sec = now > Blow - 0.1f && now < Blow + 0.3f ? hostFrame : 1f / 60f;
                    hostNext += sec;
                    if (EnemyTrack.IsDue(now - lastSend, sec))
                    {
                        lastSend = now;
                        arrives = Math.Max(arrives, now + delay + (float)(random.NextDouble() * 2 - 1) * jitter);
                        line.Enqueue(new News { X = At(now), At = arrives, Sent = now });
                    }
                }
                if (now < guestNext) continue;
                // A picture begins at "frame", and the news that came until its end are read at "now": in a long one, those of all the time that it stood still.
                float frame = began, ends = now;
                began = now;
                guestNext += guestHangs && now > Blow - 0.15f && !hung ? 0.12f : 1f / 60f;
                hung |= guestHangs && now > Blow - 0.15f;
                while (line.Count > 0 && line.Peek().At <= ends)
                {
                    var one = line.Dequeue();
                    bool hit = one.Sent >= Blow;
                    var entry = new EnemyStateEntry { Id = 1, X = one.X, Hp = 1, MaxHp = 1, StateSeq = (byte)(hit ? 2 : 1), AgeMs = (byte)Math.Min(255f, (hit ? one.Sent - Blow : one.Sent) * 1000f), State = hit ? state : "Idle", Target = EnemyWire.NoTarget };
                    ushort sent = (ushort)(long)(one.Sent * 1000.0 + 60000);
                    float late = readsTheTime ? clock.HearIn(sent, frame, ends + 7f) : clock.Hear(sent, frame); // the two clocks begin at different times
                    if (track == null) track = new EnemyTrack(++tick, entry, frame);
                    else track.Receive(++tick, entry, frame, false, frame, late, clock.HostSec);
                }
                if (track == null) continue;
                track.PositionAt(frame, out float x, out _);
                beyond = Math.Max(beyond, x - At(frame));
                meter.Frame(x, 0f, 1f / 60f, MotionMeter.Picture.Other);
            }
            return meter;
        }

        [Test]
        private static void ALongFrameDoesNotMoveTheClock()
        {
            int before = 0, now = 0;
            string all = "";
            foreach (float frame in new[] { 1f / 60f, 0.031f, 0.05f })
                foreach (var (delay, jitter) in new[] { (0.012f, 0.004f), (0.02f, 0.015f) })
                    for (int seed = 1; seed <= 20; seed++)
                    {
                        before += Play(frame, delay, jitter, seed, out float was, guestHangs: true, readsTheTime: false).BackSteps;
                        var meter = Play(frame, delay, jitter, seed, out float beyond, guestHangs: true);
                        now += meter.BackSteps;
                        if (meter.BackSteps > 0) all += $"host's pictures of {frame * 1000f:F0} ms, line {delay * 1000f:F0} +- {jitter * 1000f:F0}, seed {seed}: {meter.BackSteps} back, longest {meter.LongestBack:F2}; ";
                    }
            T.Check(before > 100, $"the measure must see the way before: {before} steps back");
            T.Check(now == 0, $"{now} steps back: {all}");
        }

        [Test]
        private static void AFrameOfUsualLengthIsHeardAsBefore()
        {
            StreamClock one = new StreamClock(), other = new StreamClock();
            float now = 10f;
            for (int i = 0; i < 400; i++)
            {
                now += 0.05f;
                float work = 0.004f + 0.002f * (i % 6);
                T.Check(Math.Abs(one.Hear((ushort)(i * 50), now) - other.HearIn((ushort)(i * 50), now, now + work - 3f)) < 0.0001f, $"message {i}");
            }
        }
    }
}
