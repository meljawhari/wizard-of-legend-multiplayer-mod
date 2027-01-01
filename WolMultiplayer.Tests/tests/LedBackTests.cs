// A guest's own wizard and an enemy's body that stood in its way on one screen only (Network/LedBack.cs). The game's part is computed: a run in
// steps of the physics, states 60 times a second, a round trip. The code that decides and moves is the mod's.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LedBackTests
    {
        private const float Tick = 0.001f, Input = 1f / 60f, Physics = 0.01f, Run = 8.33f, Limit = 1.5f;

        private sealed class Result
        {
            internal float Longest, Most, End; // step in one frame, difference at equal inputs, difference at last
            internal float Lost;               // while something holds the host's wizard: units that this one goes to and fro
        }

        private static float Length(Vector2 v) => (float)Math.Sqrt(v.x * v.x + v.y * v.y);

        // The guest runs to the right for three seconds and lets go. From second 0.5 on, for held seconds, something holds the wizard on the host (or, carried,
        // takes it to the left there), or on the guest.
        private static Result Play(float roundTrip, float held, float carried = 0f, bool body = true, bool guestHeld = false)
        {
            const float From = 0.5f;
            var history = new PositionHistory();
            var led = new LedBack();
            var toHost = new Queue<KeyValuePair<float, ushort>>();
            var news = new Queue<KeyValuePair<float, KeyValuePair<ushort, Vector2>>>();
            Vector2 host = new Vector2(0f, 0f), own = host, drift = host, shown = host;
            ushort seq = 0, applied = 0;
            var result = new Result();
            for (int i = 0; i < 5000; i++)
            {
                float now = i * Tick, hostTime = now - roundTrip / 2f;
                if (i % 17 == 0)
                {
                    seq++;
                    history.Record(seq, own, now < 3f, now >= 3f);
                    toHost.Enqueue(new KeyValuePair<float, ushort>(now + roundTrip / 2f, seq));
                    while (toHost.Count > 0 && toHost.Peek().Key <= now) applied = toHost.Dequeue().Value;
                    news.Enqueue(new KeyValuePair<float, KeyValuePair<ushort, Vector2>>(now + roundTrip / 2f, new KeyValuePair<ushort, Vector2>(applied, host)));
                }
                while (news.Count > 0 && news.Peek().Key <= now)
                {
                    var state = news.Dequeue().Value;
                    if (!history.TryGet(state.Key, out var then)) continue;
                    var off = state.Value - then;
                    result.Most = Math.Max(result.Most, Length(off));
                    if (led.Hear(off, body, false, true, false, roundTrip, now) || Length(off) <= Limit)
                    {
                        drift = off;
                        continue;
                    }
                    own += off; // as Correct: a jump
                    history.Corrected(off);
                    drift = new Vector2(0f, 0f);
                }
                if (i % 10 == 0)
                {
                    bool hostHolds = !guestHeld && hostTime >= From && hostTime < From + held, ownHolds = guestHeld && now >= From && now < From + held;
                    host += new Vector2((hostHolds ? -carried : hostTime >= 0f && hostTime < 3f ? Run : 0f) * Physics, 0f);
                    var run = new Vector2(now < 3f && !(ownHolds && !led.Active) ? Run : 0f, 0f);
                    var step = led.Active ? led.Step(drift, Physics) : Small(drift, PositionHistory.WalkedOffPerSec(run.x) * Physics);
                    drift -= step;
                    history.Corrected(step);
                    own += new Vector2(run.x * Physics, 0f) + step;
                }
                if (i % 16 != 0) continue;
                if (!guestHeld && now >= From + roundTrip && now < From + held) result.Lost += Length(own - shown);
                result.Longest = Math.Max(result.Longest, Length(own - shown));
                shown = own;
            }
            result.End = Length(own - host);
            return result;
        }

        private static Vector2 Small(Vector2 left, float most)
        {
            float far = Length(left);
            return far <= most ? left : new Vector2(left.x / far * most, left.y / far * most);
        }

        private const float Smooth = 0.4f; // the longest step in a frame; a run has 0.17 units, a dash 0.7

        // smooth 2026-12-28_00-22-40, 71.6 s: 5.05 units; 00-02-09, 65.7 s: 2.13.
        [Test]
        private static void HeldOnTheHostOnly()
        {
            foreach (float trip in new[] { 0.016f, 0.06f, 0.1f, 0.2f })
                foreach (float held in new[] { 0.1f, 0.3f, 0.6f, 2.4f })
                {
                    var now = Play(trip, held);
                    T.Check(now.Longest < Smooth && now.End <= 0.3f && now.Most <= LedBack.From + 0.15f && now.Lost < 1f + held, // it comes to rest; trembling went 5 units a second
                        $"round trip {trip}, held {held} s: longest step {now.Longest:F2}, most {now.Most:F2}, at last {now.End:F2}, to and fro {now.Lost:F2}");
                }
        }

        [Test]
        private static void HeldOnTheGuestOnly()
        {
            foreach (float trip in new[] { 0.016f, 0.1f, 0.2f })
            {
                var now = Play(trip, 0.4f, guestHeld: true);
                T.Check(now.Longest < Smooth && now.End <= 0.3f, $"round trip {trip}: longest step {now.Longest:F2}, at last {now.End:F2}");
            }
        }

        // 00-22-40, 97.0 s: a ghoul took the host's wizard along, and slipped off the guest's.
        [Test]
        private static void TakenAlongOnTheHostOnly()
        {
            foreach (float trip in new[] { 0.016f, 0.1f, 0.2f })
            {
                var now = Play(trip, 0.4f, carried: 5f);
                T.Check(now.Longest < Smooth && now.End <= 0.3f, $"round trip {trip}: longest step {now.Longest:F2}, at last {now.End:F2}");
            }
        }

        [Test]
        private static void WithoutABodyNothingChanges()
        {
            T.Check(Play(0.06f, 0.6f, body: false).Longest > 1.4f, "the computed line shows the jump");
            var led = new LedBack();
            for (int i = 0; i < 100; i++) T.Check(!led.Hear(new Vector2(3f, 0f), false, false, true, false, 0f, i * Input), "no body");
        }

        [Test]
        private static void ASmallDifferenceIsNoneOfItsBusiness()
        {
            var led = new LedBack();
            T.Check(!led.Hear(new Vector2(0.7f, 0f), true, false, true, false, 0f, 1f), "0.7");
            T.Check(led.Hear(new Vector2(0.9f, 0f), true, false, true, false, 0f, 1.1f), "0.9");
            T.Check(led.Hear(new Vector2(0.3f, 0f), false, false, true, false, 0f, 1.2f), "on its way");
            T.Check(!led.Hear(new Vector2(0.1f, 0f), false, false, true, false, 0f, 1.3f) && !led.Active, "there");
        }

        [Test]
        private static void ADashIsWaitedFor()
        {
            var led = new LedBack();
            var off = new Vector2(2f, 0f);
            T.Check(!led.Hear(off, true, false, true, true, 0.1f, 1f), "it dashes");
            T.Check(!led.Hear(off, true, false, true, false, 0.1f, 1.3f), "the host's answer to the dash is still on its way");
            T.Check(led.Hear(off, true, false, true, false, 0.1f, 1.4f), "the difference stayed");
        }

        [Test]
        private static void NotThroughAWallAndNotForEver()
        {
            var led = new LedBack();
            var off = new Vector2(2f, 0f);
            T.Check(!led.Hear(off, true, false, false, false, 0f, 1f), "a wall or a pit in between");
            float until = 0f;
            for (float now = 2f; now < 6f; now += Input)
                if (led.Hear(off, true, false, true, false, 0f, now)) until = now;
            T.Check(until > 2.4f && until < 2.6f, $"something holds it: given up after {until - 2f:F1} s, and not begun again");
        }

        [Test]
        private static void ItDoesNotOvershoot()
        {
            var led = new LedBack();
            var left = new Vector2(3f, 4f);
            led.Hear(left, true, false, true, false, 0f, 1f);
            for (int i = 0; i < 40; i++) left -= led.Step(left, Physics);
            T.Check(Length(left) < 0.0001f, $"{Length(left)} left");
        }

        // A player who runs there and back. All that a bad line and a slow computer do: lost messages, a line that is silent for a while (Wi-Fi), one long
        // frame of the guest's game. Nobody stands in the way. As the mod does it: OwnActionPrediction.Correct, with or without LedBack.
        private static Result Line(bool leads, int seed, float loss, float silentSec = 0f, float frozenSec = 0f, bool body = false)
        {
            const float trip = 0.06f, Settle = 0.25f, At = 1.35f, MostCaughtUp = 0.1f;
            var dice = new Random(seed);
            var history = new PositionHistory();
            var led = new LedBack();
            var played = new PlayedTime();
            var moves = new Dictionary<ushort, float>();
            var toHost = new List<KeyValuePair<float, ushort>>();
            var news = new List<KeyValuePair<float, KeyValuePair<ushort, float>>>();
            float host = 0f, own = 0f, drift = 0f, offSince = -1f, frame = 0f, rest = 0f;
            ushort seq = 0, applied = 0;
            var result = new Result();
            for (int i = 0; i < 6000; i++)
            {
                float now = i * Tick;
                // The player turns 0.15 s later.
                bool silent = now >= At && now < At + silentSec;
                foreach (var one in toHost)
                    if (one.Key <= now && unchecked((short)(one.Value - applied)) > 0) applied = one.Value;
                toHost.RemoveAll(one => one.Key <= now);
                if (i % 10 == 0 && moves.TryGetValue(applied, out float hostRuns)) host += hostRuns * Physics;
                if (i % 16 == 5 && !silent && dice.NextDouble() >= loss)
                    news.Add(new KeyValuePair<float, KeyValuePair<ushort, float>>(now + trip / 2f, new KeyValuePair<ushort, float>(applied, host)));

                if (now - frame < 0.016f || (now >= At && now < At + frozenSec)) continue; // the guest's next frame
                float took = now - frame, before = own;
                frame = now;
                played.Frame(took, now);
                float time = leads ? played.Now : now;
                foreach (var one in news)
                {
                    if (one.Key > now || !history.TryGet(one.Value.Key, out var then)) continue;
                    var off = new Vector2(one.Value.Value - then.x, 0f);
                    float far = Length(off);
                    bool stays = far > Limit && offSince >= 0f && time - offSince >= Settle;
                    if (leads && led.Hear(off, body, stays, true, false, trip, time)) { drift = off.x; offSince = -1f; continue; }
                    if (far <= Limit) { drift = off.x; offSince = -1f; continue; }
                    drift = 0f;
                    if (offSince < 0f) offSince = time;
                    if (!stays) continue;
                    own += off.x;
                    history.Corrected(off);
                    offSince = -1f;
                }
                news.RemoveAll(one => one.Key <= now);
                float runs = now >= 4f ? 0f : now % 1f < 0.5f ? Run : -Run;
                moves[++seq] = runs;
                history.Record(seq, new Vector2(own, 0f), runs != 0f, runs == 0f);
                if (!silent && dice.NextDouble() >= loss) toHost.Add(new KeyValuePair<float, ushort>(now + trip / 2f, seq));
                for (rest += Math.Min(took, MostCaughtUp); rest >= Physics; rest -= Physics)
                {
                    var step = led.Active ? led.Step(new Vector2(drift, 0f), Physics) : Small(new Vector2(drift, 0f), PositionHistory.WalkedOffPerSec(Math.Abs(runs)) * Physics);
                    drift -= step.x;
                    history.Corrected(step);
                    own += runs * Physics + step.x;
                }
                if (took < 0.03f) result.Longest = Math.Max(result.Longest, Math.Abs(own - before)); // a picture that stood still jumps anyway
            }
            result.End = Math.Abs(own - host);
            return result;
        }

        private const float ADash = 1f; // in a frame with two steps: 0.8 units at LedBack.Fastest and 0.17 of the own run; a dash has 0.9

        [Test]
        private static void LostMessagesAloneMoveNobody()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var now = Line(true, seed, 0.05f);
                T.Check(now.Longest < Smooth && now.End <= 0.3f, $"5 % lost, seed {seed}: longest step {now.Longest:F2}, at last {now.End:F2}");
            }
        }

        [Test]
        private static void ASilentLineOrALongFrameEndsInAGlide()
        {
            foreach (float sec in new[] { 0.1f, 0.2f, 0.3f, 0.5f })
                foreach (bool frozen in new[] { false, true })
                    foreach (bool body in new[] { false, true })
                    {
                        var now = Line(true, 1, 0.05f, frozen ? 0f : sec, frozen ? sec : 0f, body);
                        T.Check(now.Longest < ADash && now.End <= 0.3f, $"{(frozen ? "frozen" : "silent")} for {sec} s, body {body}: longest step {now.Longest:F2}, at last {now.End:F2}, "
                            + $"without it {Line(false, 1, 0.05f, frozen ? 0f : sec, frozen ? sec : 0f, body).Longest:F2}");
                    }
            T.Check(Line(false, 1, 0.05f, silentSec: 0.3f).Longest > Limit && Line(false, 1, 0.05f, frozenSec: 0.5f).Longest > Limit, "the computed line shows the jumps");
        }

        [Test]
        private static void AFrozenFrameIsNoTimeToWaitIn()
        {
            var played = new PlayedTime();
            played.Frame(0.016f, 1f);
            played.Frame(0.8f, 1.8f);
            T.Check(played.Now < 0.07f, $"{played.Now} s");
            var led = new LedBack();
            var off = new Vector2(4f, 0f);
            T.Check(led.Hear(off, true, false, true, false, 0f, played.Now), "led");
            played.Frame(0.8f, 2.6f);
            T.Check(led.Hear(off, true, false, true, false, 0f, played.Now), "not given up because of one long frame");
        }

        [Test]
        private static void WhatStaysIsLedWithoutABody()
        {
            var led = new LedBack();
            var off = new Vector2(3f, 0f);
            T.Check(!led.Hear(off, false, false, true, false, 0f, 1f), "not yet");
            T.Check(led.Hear(off, false, true, true, false, 0f, 1.25f), "it stays");
            T.Check(led.Hear(new Vector2(1f, 0f), false, false, true, false, 0f, 1.3f), "on its way");
            T.Check(!led.Hear(new Vector2(0.1f, 0f), false, false, true, false, 0f, 1.4f), "there");
            T.Check(!led.Hear(off, false, true, false, false, 0f, 2f), "a wall in between");
        }
    }
}
