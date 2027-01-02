// The own wizard's past positions, which the host's late answers are compared with.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PositionHistoryTests
    {
        private static bool Near(float a, float b) => Math.Abs(a - b) < 0.001f;

        // Running at 8.25 u/s, answers 12 inputs (200 ms) late: 1.65 u behind, but not wrong.
        [Test]
        private static void DelayIsNotAnError()
        {
            var history = new PositionHistory();
            const float step = 8.25f / 60f;
            float worst = 0f;
            for (int seq = 1; seq < 200; seq++)
            {
                history.Record((ushort)seq, new Vector2(seq * step, 0f));
                if (seq <= 12) continue;
                T.Check(history.TryGet((ushort)(seq - 12), out var then), "the answered input is known");
                worst = Math.Max(worst, Math.Abs((seq - 12) * step - then.x));
            }
            T.Check(worst < 0.001f, "no error while the host agrees");
        }

        // So old was a cast on the host as its wizard had met that input, also over a slow picture here (moments-1 2027-01-01_23-47-40, 65.3 s).
        [Test]
        private static void HowOldACastWasAtAnInput()
        {
            var history = new PositionHistory();
            T.Check(!history.TryGetAge(3, 5, out _), "nothing is known yet");
            for (int seq = 1; seq <= 5; seq++) history.Record((ushort)seq, new Vector2(0f, 0f), sec: seq / 60f);
            history.Record(6, new Vector2(0f, 0f), sec: 5 / 60f + 0.1f, late: 0.01f);
            T.Check(history.TryGetAge(3, 5, out float sec) && Near(sec, 2 / 60f), "two inputs: " + sec);
            T.Check(history.TryGetAge(5, 6, out sec) && Near(sec, 0.11f), "a slow picture: " + sec);
            T.Check(history.TryGetAge(5, 4, out sec) && sec == 0f, "a blow in the picture of the press");
            T.Check(!history.TryGetAge(0, 5, out _) && !history.TryGetAge(3, 0, out _), "0 is none");
            T.Check(!history.TryGetAge(3, 7, out _), "not sent yet");
        }

        // The wizard came to rest 0.13 u beside the host's: at a step of 1/60 s nobody sees it go there, and it ends in the same place.
        [Test]
        private static void OneThatStandsGoesTheLastBitToo()
        {
            float off = 0.13f, largest = 0f;
            for (int step = 0; step < 60 && off > PositionHistory.Tolerance(true); step++)
            {
                float by = Math.Min(off, PositionHistory.WalkedOffStanding(off) / 60f);
                largest = Math.Max(largest, by);
                off -= by;
            }
            T.Check(off <= 0.03f, "still off by " + off);
            T.Check(largest <= 1f / 64f, "a quarter of a pixel at most: " + largest);
            T.Check(PositionHistory.Tolerance(false) > 8.25f / 60f, "a step of a run is no difference");
        }

        // A dash at 39 u/s. The picture after input 5 takes 71 ms, so input 6 goes out late and the host's wizard dashes on under input 5 (moments-versus 2026-12-29_13-06-24, 99.5 s).
        private static PositionHistory Dash(float slowSec)
        {
            var history = new PositionHistory();
            for (int seq = 1; seq <= 5; seq++) history.Record((ushort)seq, new Vector2(seq * 0.65f, 0f), sec: seq / 60f);
            history.Record(6, new Vector2(5 * 0.65f + 39f * slowSec, 0f), sec: 5 / 60f + slowSec);
            return history;
        }

        private static float Off(PositionHistory history, float x, float y = 0f)
        {
            T.Check(history.TryGetNear(5, new Vector2(x, y), false, out var then), "the input is known");
            return (float)Math.Sqrt((x - then.x) * (x - then.x) + (y - then.y) * (y - then.y));
        }

        [Test]
        private static void ADashInASlowPictureIsNoDifference()
        {
            var history = Dash(0.071f);
            for (float since = 0f; since <= 0.071f; since += 0.01f) T.Check(Off(history, 3.25f + 39f * since) < 0.001f, $"the host's wizard {since} s into the input");
            var last = new PositionHistory();
            last.Record(ushort.MaxValue, new Vector2(0f, 0f), sec: 1f);
            last.Record(1, new Vector2(2f, 0f), sec: 1.07f); // no input has the number 0
            T.Check(last.TryGetNear(ushort.MaxValue, new Vector2(1.5f, 0f), false, out var then) && Near(then.x, 1.5f), "where the numbers begin again");
            history.Corrected(new Vector2(1f, 0f));
            T.Check(Off(history, 1f + 3.25f + 39f * 0.05f) < 0.001f, "a correction moves the whole way");
        }

        [Test]
        private static void ARealDifferenceIsStillSeenInASlowPicture()
        {
            var history = Dash(0.071f);
            T.Check(Near(Off(history, 1.25f), 2f), "the host's wizard stayed behind");
            T.Check(Near(Off(history, 4f, 2f), 2f), "beside the way");
            T.Check(Near(Off(history, 3.25f + 39f * 0.071f + 2f), 2f), "beyond it");
        }

        // The other slow picture, as own-dash 2026-12-29_14-33-25 has it at 38.4 s: 72 ms pass between the press of a dash and its input, 75 more before the next one. The own dash
        // is over when input 9 goes out, and the host's has only begun.
        private const float DashSpeed = 39f, DashSec = 0.13f, PressedAt = 1f, LateSec = 0.072f;

        private static float DashedFor(float sec) => DashSpeed * Math.Max(0f, Math.Min(DashSec, sec));

        // ends: when the last input is recorded. clocks: how far the two clocks are apart, which must not matter.
        private static PositionHistory LateDash(float ends, float clocks, out float[] sent)
        {
            var history = new PositionHistory();
            sent = new float[64];
            float at = PressedAt - 5 / 60f;
            for (int seq = 2; seq < sent.Length && at <= ends; seq++)
            {
                float late = seq == 7 ? LateSec : seq == 8 ? 0.075f : 0.002f;
                history.Record((ushort)seq, new Vector2(DashedFor(at - PressedAt), 0f), sec: at, late: late + clocks);
                sent[seq] = at + late;
                at += Math.Max(1f / 60f, late);
            }
            return history;
        }

        [Test]
        private static void ADashWhosePressWentOutLateIsNoDifference()
        {
            foreach (float clocks in new[] { 0f, -3.7f, 12f })
            {
                var history = LateDash(PressedAt + 0.6f, clocks, out var sent);
                float worst = 0f;
                for (int seq = 7; sent[seq + 1] > 0f; seq++)
                    for (float t = sent[seq]; t < sent[seq + 1]; t += 0.004f)
                    {
                        float host = DashedFor(t - sent[7]);
                        T.Check(history.TryGetNear((ushort)seq, new Vector2(host, 0f), false, out var then), "the input is known");
                        worst = Math.Max(worst, Math.Abs(host - then.x));
                    }
                T.Check(worst < 0.1f, $"the host's wizard is where the own one was a moment ago, found {worst} apart (clocks {clocks} s)");
            }
        }

        // The host refused that dash: its wizard stands where the own one began. For as long as the picture was late that could still be the start of a dash.
        [Test]
        private static void ARefusedDashIsSeenAMomentAfterASlowPicture()
        {
            var history = LateDash(PressedAt + 0.6f, 0f, out var sent);
            for (int seq = 9; sent[seq + 1] > 0f; seq++)
            {
                if (sent[seq] < PressedAt + DashSec + LateSec + 0.02f) continue;
                T.Check(history.TryGetNear((ushort)seq, new Vector2(0f, 0f), false, out var then) && Near(then.x, DashSpeed * DashSec), $"input {seq}: all of the dash is the difference, {then.x}");
            }
            history = LateDash(PressedAt + 0.6f, 0f, out sent);
            T.Check(history.TryGetNear(9, new Vector2(2f, 3f), false, out var beside) && beside.y == 0f, "beside the way it is one too");
        }

        // A host at sixty pictures a second whose picture that begins at slowAt takes slowSec, all of it before its news goes out. Its news has the place from the beginning of the
        // picture and the newest input from its end. The own pictures are all in order. Gives the largest difference that the guest finds.
        private static float WorstWithASlowHost(float slowAt, float slowSec, bool tells, float lineSec = 0.005f, int release = 0)
        {
            var history = new PositionHistory();
            var sent = new float[200];
            for (int seq = 1; seq < sent.Length; seq++)
            {
                sent[seq] = seq / 60f + 0.002f;
                history.Record((ushort)seq, new Vector2(DashedFor(seq / 60f - PressedAt), 0f), stands: seq < 60 || seq / 60f > PressedAt + DashSec, sec: seq / 60f, late: 0.002f);
            }
            const int press = 60; // at PressedAt
            float begun = float.MaxValue, worst = 0f;
            int arrived = 0, applied = 0;
            var lies = new Queue<int>(); // as PressQueue: a press or release is taken as a picture begins, one a picture, and meanwhile what comes after it does not count
            for (float at = 0.5f; at < 2f;)
            {
                if (lies.Count > 0)
                {
                    applied = lies.Dequeue();
                    if (applied == press) begun = at;
                }
                bool slow = at <= slowAt && slowAt < at + 1f / 60f;
                float ends = at + (slow ? slowSec : 0.003f);
                for (; arrived + 1 < sent.Length && sent[arrived + 1] + lineSec <= ends; arrived++)
                    if (arrived + 1 == press || arrived + 1 == release) lies.Enqueue(arrived + 1);
                    else if (lies.Count == 0) applied = arrived + 1;
                if (tells) history.HostHas((ushort)applied, 1, ends + lineSec);
                T.Check(history.TryGetNear((ushort)applied, new Vector2(DashedFor(at - begun), 0f), at < begun || at > begun + DashSec, out var then), "the input is known");
                worst = Math.Max(worst, Math.Abs(DashedFor(at - begun) - then.x));
                at = Math.Max(at + 1f / 60f, ends);
            }
            return worst;
        }

        // The wizard is put to the host's place from 1.5 units on.
        [Test]
        private static void ASlowPictureOfTheHostsIsNoDifference()
        {
            float usual = WorstWithASlowHost(0f, 0f, true);
            T.Check(usual < 1.5f, "without a slow picture " + usual);
            foreach (float slowSec in new[] { 0.06f, 0.077f, 0.12f, 0.3f, 0.5f })
                for (float slowAt = PressedAt - slowSec; slowAt < PressedAt + 0.12f; slowAt += 0.004f)
                {
                    float worst = WorstWithASlowHost(slowAt, slowSec, true);
                    T.Check(worst < 1.5f, $"{slowSec} s from {slowAt - PressedAt} s after the press on: {worst}");
                }
            T.Check(WorstWithASlowHost(PressedAt + 0.03f, 0.077f, false) > 1.5f, "in the middle of the dash it would be one");
            float pressed = WorstWithASlowHost(PressedAt - 0.01f, 0.077f, false);
            T.Check(pressed > 1.5f, "and with the press in it too: " + pressed);
        }

        // The stick is let go in the middle of the dash, and that input lies until the host's next picture (own-dash 2026-12-29_16-34-54: 2.8 units, there and back).
        [Test]
        private static void AReleaseInASlowPictureOfTheHostsIsNoDifference()
        {
            foreach (int release in new[] { 61, 62, 64, 67 })
            {
                foreach (float slowSec in new[] { 0f, 0.06f, 0.077f, 0.12f, 0.3f, 0.5f })
                    for (float slowAt = PressedAt - slowSec; slowAt < PressedAt + 0.12f; slowAt += 0.004f)
                    {
                        float worst = WorstWithASlowHost(slowAt, slowSec, true, release: release);
                        T.Check(worst < 1.5f, $"let go at input {release}, {slowSec} s from {slowAt - PressedAt} s after the press on: {worst}");
                    }
            }
        }

        // Both run, and the host's game stands still: its wizard has lost that way for good (soak-versus-4p 2026-12-29_22-02-09, 1866 s: four units for 1.4 s, and the mod found 0.1).
        // From the first news after the picture to the end of the way home: the difference must be seen by 0.15 s, lasts SettleSec (OwnActionPrediction), and is led home by LedBack.
        [Test]
        private static void ARunIsPutRightSoonAfterAHostThatStoodStill()
        {
            const float speed = 12f, settleSec = 0.25f, within = 0.6f;
            foreach (bool turns in new[] { false, true })
                foreach (float slowSec in new[] { 0.3f, 0.4f, 0.5f, 0.6f })
                {
                    var history = new PositionHistory();
                    var led = new LedBack();
                    // A turn every 0.7 s, or straight on.
                    Vector2 Way(float sec) => turns && (int)(sec / 0.7f) % 2 == 1 ? new Vector2(0f, speed / 60f) : new Vector2(speed / 60f, 0f);
                    Vector2 own = new Vector2(0f, 0f), host = own;
                    float slowAt = 2f, news = slowAt + slowSec, seenAt = -1f, offSince = -1f, homeAt = -1f;
                    for (int seq = 1; seq <= 240; seq++)
                    {
                        float now = seq / 60f;
                        bool stood = now > slowAt && now <= news;
                        own = new Vector2(own.x + Way(now).x, own.y + Way(now).y);
                        if (!stood) host = new Vector2(host.x + Way(now).x, host.y + Way(now).y);
                        history.Record((ushort)seq, own, runs: true, sec: now, late: 0.002f);
                        if (stood) continue;
                        history.HostHas((ushort)seq, 1, now);
                        T.Check(history.TryGetNear((ushort)seq, host, true, out var then), "the input is known");
                        var off = new Vector2(host.x - then.x, host.y - then.y);
                        float far = Length(off), real = Length(new Vector2(host.x - own.x, host.y - own.y));
                        if (now <= slowAt) T.Check(far < 0.01f, $"{far} units before anything happened");
                        if (far < 1.5f) offSince = -1f; else if (offSince < 0f) offSince = now;
                        if (far >= 1.5f && seenAt < 0f) seenAt = now - news;
                        if (led.Hear(off, false, offSince >= 0f && now - offSince >= settleSec, true, false, 0.03f, now))
                        {
                            var step = led.Step(off, 1f / 60f);
                            own = new Vector2(own.x + step.x, own.y + step.y);
                            history.Corrected(step);
                        }
                        if (now > news && real < 0.3f && homeAt < 0f) homeAt = now - news;
                    }
                    T.Check(seenAt >= 0f && seenAt < 0.15f, $"{slowSec} s, turns {turns}: seen {seenAt} s after the picture");
                    T.Check(homeAt >= 0f && homeAt < within, $"{slowSec} s, turns {turns}: home {homeAt} s after the picture, at most {within}");
                }
        }

        private static float Length(Vector2 v) => (float)Math.Sqrt(v.x * v.x + v.y * v.y);

        // The host refused the dash and had a slow picture: its wizard stands where the dash began, and that is seen as soon as the dash is over by that much.
        [Test]
        private static void ARefusedDashIsSeenAfterASlowPictureOfTheHosts()
        {
            var history = LateDash(PressedAt + 0.6f, 0f, out var sent);
            int last = 0;
            for (int seq = 10; seq < 40 && sent[seq] > 0f; last = seq++)
                if (seq == 10 || seq >= 15) history.HostHas((ushort)seq, 1, sent[seq]); // 11 to 14 lay there until 15 came
            T.Check(history.TryGetNear((ushort)last, new Vector2(0f, 0f), false, out var then) && Near(then.x, DashSpeed * DashSec), $"all of the dash is the difference, {then.x}");
        }

        // stun-edge-versus 2026-12-29_16-39-04 (home-lunge): the inputs lie at the host until the cast is over here, and then it refuses the press. All of the way is the difference then,
        // at every input. Without the word that it went alone a part of it is taken for lateness, and the wizard goes home in pieces.
        [Test]
        private static void AWizardThatWentAloneIsNotLate()
        {
            const int press = 60, taken = 84;
            float dashed = DashSpeed * DashSec;
            foreach (bool told in new[] { true, false })
            {
                var history = new PositionHistory();
                float least = float.MaxValue;
                for (int seq = 1; seq <= 140; seq++)
                {
                    history.Record((ushort)seq, new Vector2(DashedFor((seq - press) / 60f), 0f), stands: seq > press + 8, sec: seq / 60f, late: 0.002f);
                    history.HostHas((ushort)(seq < press || seq >= taken ? seq : press - 1), 1, seq / 60f);
                    if (seq == taken && told)
                    {
                        history.WentAlone(press, 0);
                        history.AloneNoMore();
                    }
                    if (seq < taken) continue;
                    T.Check(history.TryGetNear((ushort)seq, new Vector2(0f, 0f), false, out var then), "the input is known");
                    least = Math.Min(least, then.x);
                }
                T.Check(told ? Near(least, dashed) : least < 1f, $"told {told}: {least} of {dashed} units seen");
            }
        }

        // The refused cast is one thing, the dash after it another: that one the host may have begun late.
        [Test]
        private static void TheDashAfterARefusedCastMayBeLate()
        {
            foreach (bool known in new[] { true, false }) // whether it had begun here as the refusal came
            {
                const int refused = 40, press = 60;
                var history = new PositionHistory();
                for (int seq = 1; seq <= 70; seq++)
                {
                    history.Record((ushort)seq, new Vector2(DashedFor((seq - press) / 60f), 0f), sec: seq / 60f, late: 0.002f);
                    if (seq < 59 || seq >= 64) history.HostHas((ushort)seq, 1, seq / 60f); // 59 to 63 lay there
                    if (seq == (known ? 62 : 50)) history.WentAlone(refused, known ? (ushort)press : (ushort)0);
                    if (seq == 52) history.AloneNoMore();
                }
                float behind = DashedFor(1 / 60f);
                T.Check(history.TryGetNear(64, new Vector2(behind, 0f), false, out var then) && Near(then.x, behind), $"known {known}: {then.x} for {behind}");
            }
        }

        // News that is lost, or that comes twice in one picture, is no slow picture of the host's.
        [Test]
        private static void LostNewsIsNoSlowPicture()
        {
            foreach (int news in new[] { 1, 6 })
            {
                var history = new PositionHistory();
                for (int seq = 1; seq <= 30; seq++) history.Record((ushort)seq, new Vector2(seq * 0.65f, 0f), sec: seq / 60f);
                history.HostHas(20, 1, 1f);
                history.HostHas(26, news, 1f + news / 60f);
                T.Check(history.TryGetNear(26, new Vector2(23 * 0.65f, 0f), false, out var then) && Near(then.x, (news == 1 ? 23 : 26) * 0.65f), $"{news} news: {then.x}");
            }
        }

        // A slow picture that is long over says nothing about the next dash.
        [Test]
        private static void ASlowPictureIsForgottenAfterOneMove()
        {
            var history = new PositionHistory();
            for (int seq = 1; seq <= 60; seq++) history.Record((ushort)seq, new Vector2(seq * 0.65f, 0f), sec: seq / 60f, late: seq == 5 ? 0.1f : 0f);
            T.Check(history.TryGetNear(20, new Vector2(18 * 0.65f, 0f), false, out var then) && Near(then.x, 18 * 0.65f), "within the same move");
            T.Check(history.TryGetNear(50, new Vector2(48 * 0.65f, 0f), false, out then) && Near(then.x, 50 * 0.65f), "0.75 s later");
        }

        // At thirty pictures a second and more an input is one place, as it was before.
        [Test]
        private static void AtNormalPicturesAnInputIsOnePlace()
        {
            foreach (float sec in new[] { 1f / 144f, 1f / 60f, 1f / 30f }) T.Check(Near(Off(Dash(sec), 3.25f + 0.2f), 0.2f), $"pictures of {sec} s");
            var last = new PositionHistory();
            last.Record(5, new Vector2(3.25f, 0f), sec: 1f);
            T.Check(Near(Off(last, 4.25f), 1f), "nothing was sent since");
        }

        // The host pushed the wizard 2 u aside: one correction, although later answers are old too.
        [Test]
        private static void OneCorrectionIsEnough()
        {
            var history = new PositionHistory();
            float own = 0f;
            int corrections = 0;
            for (int seq = 1; seq < 100; seq++)
            {
                history.Record((ushort)seq, new Vector2(own, 0f));
                if (seq <= 12) continue;
                int answered = seq - 12;
                float host = answered < 30 ? 0f : 2f;
                history.TryGet((ushort)answered, out var then);
                float off = host - then.x;
                if (Math.Abs(off) < 0.01f) continue;
                own += off;
                history.Corrected(new Vector2(off, 0f));
                corrections++;
            }
            T.Equal(1, corrections, "corrections");
            T.Check(Near(own, 2f), "ends where the host is");
        }

        // Both are thrown 3 u by the same hit, the guest 12 inputs after the host. Without the wait
        // the guest would be moved those 3 u a second time.
        [Test]
        private static void PushFromAHitIsNotCorrected()
        {
            var history = new PositionHistory();
            float Thrown(int since) => Math.Min(Math.Max(since, 0) * 0.25f, 3f);
            int skipped = 0;
            for (int seq = 1; seq < 200; seq++)
            {
                history.Record((ushort)seq, new Vector2(Thrown(seq - 62), 0f));
                if (seq > 62 && seq <= 80) history.Reacted((ushort)seq); // stunned
                if (seq <= 12) continue;
                ushort answered = (ushort)(seq - 12);
                history.TryGet(answered, out var then);
                float off = Thrown(answered - 50) - then.x;
                if (seq > 62 && !history.Comparable(answered)) skipped++;
                else if (seq > 62) T.Check(Near(off, 0f), $"input {answered}: off by {off}");
            }
            T.Equal(80 - 50, skipped, "answers skipped");
            T.Check(history.Comparable(187), "compared again afterwards");
        }

        // boss-sync 2026-12-27: thrown by one hit, stopped by the next one a little later than on the host,
        // then frozen for 1.7 s and 1.66 u off. Only the push counts as reacting, so this is noticed.
        [Test]
        private static void RestAfterAPushIsCompared()
        {
            var history = new PositionHistory();
            const float hostRest = 7.75f, ownRest = 9.41f;
            int noticed = 0;
            for (int seq = 1; seq < 160; seq++)
            {
                history.Record((ushort)seq, new Vector2(Math.Min(seq * 0.3f, ownRest), 0f));
                if (seq * 0.3f < ownRest) history.Reacted((ushort)seq); // still moving
                if (seq <= 12) continue;
                ushort answered = (ushort)(seq - 12);
                history.TryGet(answered, out var then);
                if (!history.Comparable(answered)) continue;
                T.Check(Near(hostRest - then.x, hostRest - ownRest), $"input {answered}: off by {hostRest - then.x}");
                if (noticed == 0) noticed = seq;
            }
            T.Equal(32 + 12, noticed, "one round trip after it came to rest");
        }

        // Both run the same way; the own one started a round trip later. The host's news is 12 inputs old.
        [Test]
        private static void ALateStartAfterAStunIsCaughtUpWhileRunning()
        {
            const float Run = 8.6f / 60f, Start = 0.7f;
            var history = new PositionHistory();
            float own = 0f, caughtUpAfter = 0f;
            for (ushort seq = 1; seq < 120 && caughtUpAfter == 0f; seq++)
            {
                own += Run;
                history.Record(seq, new Vector2(own, 0f));
                if (seq <= 12) continue;
                ushort answered = (ushort)(seq - 12);
                history.TryGet(answered, out var then);
                float off = Start + answered * Run - then.x;
                T.Check(off > -0.01f, $"input {seq}: ran past the host's, {off}");
                if (off < 0.15f) caughtUpAfter = seq / 60f;
                float step = System.Math.Min(off, PositionHistory.WalkedOffPerSec(8.6f) / 60f);
                own += step;
                history.Corrected(new Vector2(step, 0f));
            }
            T.Check(caughtUpAfter > 0f && caughtUpAfter < 0.6f, $"caught up after {caughtUpAfter} s");
            T.Check(Near(PositionHistory.WalkedOffPerSec(0f), 0.6f), "a wizard that stands must not be seen to slide");
        }

        // versus-match 2026-12-27, 296 s: a blow every 0.2 s, 1.1 units off, and still off 1.7 s later.
        [Test]
        private static void UnderManyBlowsTheOwnWizardComesBack()
        {
            float Left(Func<float, float> speed)
            {
                float off = 1.1f;
                for (int step = 0; step < 100; step++) // 1.7 s
                    if (step % 12 > 4 && off > 0.15f) off -= speed(off) / 60f; // stun and a round trip of 70 ms
                return off;
            }
            T.Check(Left(_ => PositionHistory.WalkedOffPerSec(0f)) > 0.5f, "too slow without the blow's rule");
            float left = Left(off => PositionHistory.WalkedOffAfterBlow(new Vector2(off, 0f), new Vector2(0f, 0f)));
            T.Check(left < 0.2f, $"left {left}");
        }

        // spells-water 2026-12-27, 149 s: a knight took the standing wizard along at 5 units a second, and on its own screen the
        // wizard had slipped off. Every second it jumped 2.5 units and more.
        [Test]
        private static void AWizardThatIsTakenAlongWhileItStandsFollows()
        {
            float FarthestBehind(System.Func<float, float> speed)
            {
                var history = new PositionHistory();
                float host = 0f, own = 0f, farthest = 0f;
                for (ushort seq = 1; seq < 120; seq++) // 2 s
                {
                    host += 5f / 60f;
                    history.Record(seq, new Vector2(own, 0f), stands: true);
                    if (seq <= 12) continue;
                    ushort answered = (ushort)(seq - 12);
                    T.Check(history.StandsSince(answered) && history.TryGet(answered, out _), $"input {answered}: it only stood");
                    history.TryGet(answered, out var then);
                    float off = answered * 5f / 60f - then.x;
                    farthest = System.Math.Max(farthest, off);
                    float step = System.Math.Min(off, speed(off) / 60f);
                    own += step;
                    history.Corrected(new Vector2(step, 0f));
                }
                return farthest;
            }
            T.Check(FarthestBehind(_ => PositionHistory.WalkedOffPerSec(0f)) > 1.5f, "walked off slowly it is left behind and jumps");
            float behind = FarthestBehind(PositionHistory.WalkedOffStanding);
            T.Check(behind < 1.3f, $"up to {behind} behind"); // it jumps from 1.5
            T.Check(Near(PositionHistory.WalkedOffStanding(0.4f), 0.6f), "a small difference is not seen to go");
        }

        // A dash that began a moment later on the host is far off, and right again after it.
        [Test]
        private static void OnlyAWizardThatStoodAllTheTimeFollows()
        {
            var history = new PositionHistory();
            for (ushort seq = 1; seq <= 30; seq++) history.Record(seq, new Vector2(0f, 0f), stands: seq < 10 || seq >= 20);
            T.Check(!history.StandsSince(5) && !history.StandsSince(19), "it moved since then");
            T.Check(history.StandsSince(20) && history.StandsSince(30), "it stood");
            history.Record(31, new Vector2(0f, 0f), stands: false);
            T.Check(!history.StandsSince(25), "it moves now");
            history.Record(32, new Vector2(0f, 0f), stands: true);
            history.Clear();
            T.Check(!history.StandsSince(32), "it was put somewhere else");
        }

        [Test]
        private static void AfterABlowNothingIsFeltWhenNothingIsWrong()
        {
            var run = new Vector2(8.6f, 0f);
            T.Check(Near(PositionHistory.WalkedOffAfterBlow(new Vector2(1.4f, 0.2f), run), 1.72f), "a late start is caught up as before");
            T.Check(Near(PositionHistory.WalkedOffAfterBlow(new Vector2(-1f, 0f), run), 5f), "but not a place it never was at");
            T.Check(Near(PositionHistory.WalkedOffAfterBlow(new Vector2(0f, 1f), run), 5f), "nor beside its way");
            T.Check(PositionHistory.WalkedOffAfterBlow(new Vector2(0.2f, 0f), new Vector2(0f, 0f)) <= 1.001f, "a small one glides slowly");
        }

        [Test]
        private static void CounterWrapsAndOldInputsAreUnknown()
        {
            var history = new PositionHistory();
            T.Check(!history.TryGet(0, out _), "empty");
            history.Record(65535, new Vector2(1f, 2f));
            history.Record(0, new Vector2(3f, 4f));
            T.Check(history.TryGet(65535, out var a) && Near(a.x, 1f), "before the wrap");
            T.Check(history.TryGet(0, out var b) && Near(b.y, 4f), "after the wrap");
            history.Record(1024, new Vector2(5f, 6f));
            T.Check(!history.TryGet(0, out _), "overwritten");
            history.Clear();
            T.Check(!history.TryGet(1024, out _), "cleared");
        }
    }
}
