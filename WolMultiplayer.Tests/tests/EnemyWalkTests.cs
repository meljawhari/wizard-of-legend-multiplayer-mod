// How evenly an enemy walks on a guest (Network/StreamClock.cs, EnemyTrack), measured as in the game (MotionMeter).
using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EnemyWalkTests
    {
        private const float Interval = EnemyTrack.SendInterval;

        private struct News { public ushort Tick, SentMs; public float X, Y, At; public byte State; public byte AgeMs; }

        private sealed class Result
        {
            internal readonly MotionMeter Copy = new MotionMeter(), Original = new MotionMeter();
            internal float Behind, Beside, Begins, LongestBegin; // sums, then the most
            internal int Pictures, Begun;
            internal float MeanBehind => Behind / Pictures * 1000f;
            internal float MeanBegin => Begun == 0 ? 0f : Begins / Begun * 1000f;
        }

        // Runs after a wizard in a wide bend, stands, turns round, and begins a new state every 0.7 s.
        private static void Step(ref float x, ref float y, float now, float sec, float speed)
        {
            float lap = now % 8f;
            if (lap > 3f && lap < 3.4f || lap > 7.5f) return;
            double way = lap < 3f ? lap * 0.8 : lap < 5f ? 2.4 + Math.PI : 2.4 + (lap - 5f) * 0.9;
            x += (float)Math.Cos(way) * speed * sec;
            y += (float)Math.Sin(way) * speed * sec;
        }

        private static Result Play(float delay, float jitter, float loss, bool even, int seed, float hostFps, float guestFps, float speed = 6f)
        {
            var random = new Random(seed);
            var result = new Result();
            var line = new Queue<News>();
            var way = new List<News>(); // where the host's was
            var clock = new StreamClock();
            EnemyTrack? track = null;
            var begun = new Dictionary<byte, float>();
            float x = 0f, y = 0f, hostNext = 0f, guestNext = 0.003f, lastSend = -1f, arrives = 0f, stateAt = 0f;
            ushort tick = 0;
            byte state = 1;
            int shown = -1;
            for (float now = 0f; now < 64f; now += 0.0005f)
            {
                if (now >= hostNext)
                {
                    float sec = 1f / hostFps;
                    hostNext += sec;
                    Step(ref x, ref y, now, sec, speed);
                    if (now - stateAt >= 0.7f)
                    {
                        begun[++state] = stateAt = now;
                    }
                    result.Original.Frame(x, y, sec, MotionMeter.Picture.Other);
                    way.Add(new News { X = x, Y = y, At = now });
                    if (EnemyTrack.IsDue(now - lastSend, even ? sec : 0f))
                    {
                        lastSend = now;
                        arrives = Math.Max(arrives, now + delay + (float)(random.NextDouble() * 2 - 1) * jitter);
                        var one = new News { Tick = ++tick, SentMs = (ushort)(long)(now * 1000.0 + 60000), X = x, Y = y, At = arrives, State = state, AgeMs = (byte)Math.Min(255f, (now - stateAt) * 1000f) };
                        if (random.NextDouble() >= loss) line.Enqueue(one);
                    }
                }
                if (now < guestNext) continue;
                guestNext += 1f / guestFps;
                while (line.Count > 0 && line.Peek().At <= now)
                {
                    var one = line.Dequeue();
                    var entry = new EnemyStateEntry { Id = 1, X = one.X, Y = one.Y, Hp = 1, MaxHp = 1, StateSeq = one.State, AgeMs = one.AgeMs, State = one.State % 2 == 0 ? "Chase" : "Attack", Target = EnemyWire.NoTarget };
                    float late = clock.Hear(one.SentMs, now);
                    if (track == null) track = new EnemyTrack(one.Tick, entry, now);
                    else if (even) track.Receive(one.Tick, entry, now, false, now, late, clock.HostSec);
                    else track.Receive(one.Tick, entry, now);
                }
                if (track == null) continue;
                if (track.NextState(shown, now, out var next) && (shown < 0 || next.Due == null || now >= next.Due))
                {
                    if (shown >= 0 && now > 3f && begun.TryGetValue(next.Entry.StateSeq, out float at))
                    {
                        result.Begins += now - at;
                        result.LongestBegin = Math.Max(result.LongestBegin, now - at);
                        result.Begun++;
                    }
                    shown = next.Entry.StateSeq;
                }
                track.PositionAt(now, out float cx, out float cy);
                if (now < 3f) continue;
                result.Copy.Frame(cx, cy, 1f / guestFps, MotionMeter.Picture.Other);
                float near = float.MaxValue, when = now;
                for (int i = way.Count - 1; i >= 0 && now - way[i].At < 0.6f; i--)
                {
                    float dx = way[i].X - cx, dy = way[i].Y - cy, far = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (far < near) { near = far; when = way[i].At; }
                }
                result.Beside = Math.Max(result.Beside, near);
                result.Behind += now - when;
                result.Pictures++;
            }
            return result;
        }

        private static string Say(Result r) => $"{r.Copy.BackSteps} back (longest {r.Copy.LongestBack:F2}), {r.Copy.Uneven} % uneven, jump {r.Copy.Jump:F2}, beside {r.Beside:F2}, "
            + $"behind {r.MeanBehind:F0} ms, states after {r.MeanBegin:F0} ms, at most {r.LongestBegin * 1000f:F0}";

        // Delay and jitter in seconds, share lost: this computer, wan-100, wan-200, jitter-50, lossy-5.
        private static readonly (float Delay, float Jitter, float Loss)[] Lines =
            { (0.012f, 0.004f, 0f), (0.05f, 0.004f, 0.002f), (0.1f, 0.008f, 0.005f), (0.06f, 0.05f, 0f), (0.025f, 0.005f, 0.05f) };

        // In the game before: 96 to 121 steps back a minute with 50 ms of jitter, 1 on the host (smooth, 2026-12-28).
        [Test]
        private static void ItWalksAsEvenlyAsOnTheHost()
        {
            foreach (var (delay, jitter, loss) in Lines)
                foreach (float fps in new[] { 60f, 144f })
                    foreach (float speed in new[] { 6f, 25f }) // a walk; faster than FastestWalk, as in a dash
                        for (int seed = 1; seed <= 3; seed++)
                        {
                            Result before = Play(delay, jitter, loss, false, seed, fps, 120f, speed), now = Play(delay, jitter, loss, true, seed, fps, 120f, speed);
                            string what = $"{delay * 1000f:F0} ms +- {jitter * 1000f:F0}, {loss * 100f:F1} % lost, host {fps:F0} fps, speed {speed}, seed {seed}: {Say(now)} | by arrival: {Say(before)}";
                            bool walks = speed < 15f, shakes = jitter > 0.01f;
                            T.Check(!shakes || !walks || before.Copy.BackSteps > 50, "the measure must see the way before. " + what);
                            T.Check(now.Original.BackSteps == 0 && now.Copy.BackSteps <= (shakes || loss > 0.01f ? 3 : 1), "steps back. " + what);
                            T.Check(now.Copy.Uneven <= (walks ? 10 : shakes ? 45 : 25), "even. " + what);
                            T.Check(now.Copy.Jump <= (shakes ? 0.15f : 0f), "no jump. " + what);
                            T.Check(now.Beside <= (walks ? 0.4f : 0.6f), "on the host's way. " + what);
                            T.Check(now.MeanBehind <= before.MeanBehind + 4f, "the body no later. " + what);
                            T.Check(now.MeanBegin <= before.MeanBegin + 3f && now.LongestBegin <= before.LongestBegin + 0.02f, "attacks no later. " + what);
                        }
        }

        [Test]
        private static void ABlowCountsFromWhenItCame()
        {
            foreach (float late in new[] { 0.04f, -0.04f })
            {
                var track = new EnemyTrack(1, new EnemyStateEntry { Id = 1, StateSeq = 1, AgeMs = EnemyWire.OldState, State = "Chase" }, 0f);
                track.Receive(2, new EnemyStateEntry { Id = 1, StateSeq = 2, AgeMs = 0, State = "Hurt" }, 1f, false, 1f, late, 1.0);
                T.Check(track.NextState(1, 1f, out var next) && Math.Abs(next.Due!.Value - 1f - Interval) < 0.001f, $"{late}: due at {next.Due}");
            }
        }

        [Test]
        private static void TheClockFollowsTheLine()
        {
            var clock = new StreamClock();
            int sent = 65000; // the number starts over on the way
            float now = 10f;
            float Hear(int step, float delay) { sent += step; now += step / 1000f; return clock.Hear(unchecked((ushort)sent), now + delay); }
            for (int i = 0; i < 200; i++) T.Check(Math.Abs(Hear(50, 0.05f)) < 0.001f, "a line without jitter is always in time");
            T.Check(Math.Abs(Hear(50, 0.08f) - 0.03f) < 0.002f, "one that is 30 ms late");
            T.Check(Math.Abs(Hear(50, 0.45f) - StreamClock.MostLate) < 0.001f, "after a jam no later than a body is carried on");
            T.Check(Math.Abs(Hear(50, 0.05f) + StreamClock.MostEarly) < 0.001f, "and then no sooner than one message");
            float late = 1f;
            for (int i = 0; i < 200; i++) late = Hear(50, 0.05f);
            T.Check(Math.Abs(late) < 0.002f, $"after ten seconds as before: {late}");
            float same = clock.Hear(unchecked((ushort)sent), now + 0.05f);
            T.Check(Math.Abs(same - late) < 0.002f, "the second part of one news is as late as the first");
            double before = clock.HostSec;
            now += 70f;
            sent += 70000;
            T.Check(clock.Hear(unchecked((ushort)sent), now + 0.05f) == 0f && Math.Abs(clock.HostSec - before - 70.0) < 0.1, "after a level has loaded it begins anew");
        }

        [Test]
        private static void TheHostSendsInTheNearestFrame()
        {
            foreach (var (fps, rate) in new[] { (30f, 15f), (60f, 20f), (144f, 20.57f), (240f, 20f) })
            {
                double last = 0;
                int sent = 0;
                for (int frame = 1; frame <= fps * 20f; frame++)
                    if (EnemyTrack.IsDue((float)(frame / (double)fps - last), 1f / fps)) { last = frame / (double)fps; sent++; }
                T.Check(Math.Abs(sent / 20f - rate) < 0.2f, $"{fps} fps: {sent / 20f} a second");
            }
        }

        [Test]
        private static void AMessageSaysWhenItWasSent()
        {
            byte[] message = EnemyWire.WithTime(EnemyWire.WriteNobody(7), 0xFE01);
            var read = new List<EnemyStateEntry>();
            T.Check(EnemyWire.ReadState(message, read, out ushort ms) == 7 && read.Count == 0 && ms == 0xFE01, "tick and time");
            T.Throws<System.IO.EndOfStreamException>(() => EnemyWire.ReadState(EnemyWire.WriteNobody(7), read, out _), "without its time");
        }
    }
}
