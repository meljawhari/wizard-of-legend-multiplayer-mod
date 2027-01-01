// Network/HangWatch.cs
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HangWatchTests
    {
        private const float Step = 8.6f / 60f; // of a run, in one state of the host

        // As in fault-bandwidth-256k of 2026-12-27: the host's stood at 226.01, the own one slid past at 225.98. It was put
        // back after 5.8 units.
        [Test]
        private static void FoundAfterATenthOfASecond()
        {
            foreach (bool hostHangs in new[] { true, false })
            {
                var watch = new HangWatch();
                for (int i = 0; i < 60; i++) T.Check(!watch.Hear(new Vector2(226f, i * Step), new Vector2(225.98f, i * Step), true, (ushort)i), "both run");
                float corner = 59 * Step;
                int states = 0;
                Vector2 stands = new Vector2(226.01f, corner), goes;
                do goes = new Vector2(225.98f, corner + ++states * Step);
                while (!watch.Hear(hostHangs ? stands : goes, hostHangs ? goes : stands, true, (ushort)(59 + states)) && states < 60);
                T.Check(states >= 6 && states <= 9, $"after {states} states");
            }
        }

        [Test]
        private static void OtherDifferencesAreNotAHang()
        {
            var watch = new HangWatch();
            // The line stood still for 0.3 s when the own wizard began to run: then 18 inputs count at once.
            for (int i = 0; i < 18; i++) T.Check(!watch.Hear(new Vector2(0f, 0f), new Vector2(0f, 0f), true, (ushort)i), "both stand");
            for (int i = 0; i < 60; i++) T.Check(!watch.Hear(new Vector2(i * Step, 0f), new Vector2((18 + i) * Step, 0f), true, (ushort)(35 + i)), "the host's starts late");
            // A dash or a blow.
            watch.Clear();
            for (int i = 0; i < 60; i++) T.Check(!watch.Hear(new Vector2(0f, 0f), new Vector2(i * 0.5f, 0f), false, (ushort)i), "moved by something else");
            for (int i = 0; i < 6; i++) T.Check(!watch.Hear(new Vector2(0f, 0f), new Vector2(i * Step, 0f), true, (ushort)(60 + i)), "what came before does not count");
            // Both hang.
            watch.Clear();
            for (int i = 0; i < 60; i++) T.Check(!watch.Hear(new Vector2(0f, 0f), new Vector2(0.03f * (i % 2), 0f), true, (ushort)i), "both hang");
        }

        // versus-match 2026-12-31_04-29-45, the lower left corner of a statue: 165.5 s one up its side, one along below it; 166.5 s one held at its right side and
        // sliding down slowly, one past it to the left.
        [Test]
        private static void TwoThatSlideAlongTwoWallsAreFoundSoon()
        {
            foreach (bool swap in new[] { false, true })
                foreach (int every in new[] { 1, 2 }) // a state of the host at each input, or at every second
                    foreach (var (one, other) in new[] { (new Vector2(0f, 0.77f * Step), new Vector2(0.64f * Step, 0f)), (new Vector2(0f, -1.2f / 60f), new Vector2(-Step, -0.15f * Step)) })
                    {
                        var watch = new HangWatch();
                        Vector2 a = new Vector2(31.8f, -17.9f), b = new Vector2(31.94f, -18f);
                        ushort input = 65500; // it goes round
                        for (int i = 0; i < 30; i++, input++)
                        {
                            a += new Vector2(0.7f * Step, 0.7f * Step);
                            b += new Vector2(0.7f * Step, 0.7f * Step);
                            if (i % every == 0) T.Check(!watch.Hear(swap ? b : a, swap ? a : b, true, input), "both run");
                        }
                        var from = a - b;
                        int inputs = 0;
                        do
                        {
                            for (int i = 0; i < every; i++, input++, inputs++)
                            {
                                a += one;
                                b += other;
                            }
                        }
                        while (!watch.Hear(swap ? b : a, swap ? a : b, true, (ushort)(input - 1)) && inputs < 60);
                        float apart = (float)System.Math.Sqrt(System.Math.Pow(a.x - b.x - from.x, 2) + System.Math.Pow(a.y - b.y - from.y, 2));
                        T.Check(inputs >= HangWatch.StandsInputs && apart < 1.5f, $"after {inputs} inputs and {apart:F2} units, a state at every {every}");
                        T.Check(watch.Found.StartsWith("both slid, two ways, found after "), watch.Found);
                    }
        }

        [Test]
        private static void OneThatIsSlowerOrTurnsAMomentLaterDoesNotSlideAnotherWay()
        {
            var watch = new HangWatch();
            for (int i = 0; i < 120; i++) T.Check(!watch.Hear(new Vector2(i * 0.3f * Step, 0f), new Vector2(i * Step, 0f), true, (ushort)i), "slow motion on one screen");
            foreach (int late in new[] { 1, 2, 3 })
            {
                watch.Clear();
                Vector2 At(int i) => i < 30 ? new Vector2(i * Step, 0f) : new Vector2(30 * Step, (i - 30) * Step);
                for (int i = 0; i < 90; i++) T.Check(!watch.Hear(At(System.Math.Max(0, i - late)), At(i), true, (ushort)i), $"turned {late} inputs later");
            }
            // The same difference, but slowly: no corner. And one step, as after a pause of the line.
            watch.Clear();
            for (int i = 0; i < 120; i++) T.Check(!watch.Hear(new Vector2(0f, i * 0.02f), new Vector2(i * 0.02f, 0f), true, (ushort)i), "slowly");
            watch.Clear();
            for (int i = 0; i < 60; i++) T.Check(!watch.Hear(new Vector2(i * Step, i < 30 ? 0f : 2f), new Vector2(i * Step, 0f), true, (ushort)i), "put aside in one step");
            // Before a cast or a blow does not count.
            watch.Clear();
            for (int i = 0; i < 5; i++) T.Check(!watch.Hear(new Vector2(i * Step, 0f), new Vector2(0f, i * Step), true, (ushort)i), "not yet far");
            watch.Hear(new Vector2(0f, 0f), new Vector2(0f, 0f), false, 5);
            for (int i = 6; i < 11; i++) T.Check(!watch.Hear(new Vector2(i * Step, 0f), new Vector2(0f, i * Step), true, (ushort)i), "begun anew");
        }

        // 16 units a second faster than a run (coverage/moves.tsv).
        // roles 2026-12-31_18-14-47: the places of the last run stayed in it after the session.
        [Test]
        private static void NothingStaysInItOnceItIsCleared()
        {
            const System.Reflection.BindingFlags Own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var watch = new HangWatch();
            for (int i = 0; i < 20; i++) watch.Hear(new Vector2(i * 0.15f, 0f), new Vector2(0f, i * 0.15f), true, (ushort)i);
            watch.Clear();
            foreach (var field in typeof(HangWatch).GetFields(Own))
                T.Check(field.GetValue(watch)!.Equals(field.GetValue(new HangWatch())), field.Name + " is as in a new one");
        }

        [Test]
        private static void AFastCastThatStartsLateDoesNotHangButOneAtACornerDoes()
        {
            const float surf = (8.6f + 16f) / 60f;
            foreach (int late in new[] { 1, 2, 3 })
            {
                var watch = new HangWatch();
                for (int i = 0; i < 40; i++)
                    T.Check(!watch.Hear(new Vector2(System.Math.Max(0, i - late) * surf, 0f), new Vector2(i * surf, 0f), true, (ushort)(65530 + i)), $"{late} inputs late");
            }
            var hung = new HangWatch();
            int states = 0;
            while (!hung.Hear(new Vector2(0f, 0f), new Vector2(states * surf, 0f), true, (ushort)(65530 + states)) && states < 60) states++;
            T.Equal(4, states, "inputs until it is found");
            // A Whirlwind, 12 units a second faster than a run: no later than by the distance alone.
            const float whirl = (8.6f + 12f) / 60f;
            hung.Clear();
            states = 0;
            while (!hung.Hear(new Vector2(0f, 0f), new Vector2(states * whirl, 0f), true, (ushort)(65530 + states)) && states < 60) states++;
            T.Equal(4, states, "inputs until a Whirlwind is found");
            // As fast as in grabs 2026-12-29_20-29-05, and a state of the host at every second input.
            foreach (int first in new[] { 0, 1 })
            {
                hung.Clear();
                states = first;
                while (!hung.Hear(new Vector2(0f, 0f), new Vector2(states * 0.22f, 0f), true, (ushort)states) && states < 60) states += 2;
                T.Check(states - first <= 6, $"after {states - first} inputs");
                T.Check(hung.Found.StartsWith($"the host's hung, found after {states - first} inputs (the longest wait 2) and "), hung.Found);
            }
        }

        // grabs, hung-in-cast, for a Whirlwind. The others that walk are known by what they do.
        [Test]
        private static void ACastWalksIfItGoesOnAtEveryStep()
        {
            object surf = new object(), blow = new object();
            var walk = new SteadyWalk();
            T.Check(!walk.Walks(null, 0f), "nothing yet");
            walk.Step(blow, 1f);
            T.Check(walk.Walks(blow, 1.01f) && !walk.Walks(blow, 1.06f), "one step forward counts for a moment");
            T.Check(HangWatch.StandsInputs / 60f > SteadyWalk.StepSec, "which is too short to be taken for a hang");
            for (int i = 0; i <= 20; i++) walk.Step(surf, 2f + i * 0.01f);
            T.Check(walk.Walks(surf, 2.2f), "steps of the physics");
            T.Check(!walk.Walks(blow, 2.2f), "another cast");
            T.Check(!walk.Walks(surf, 2.3f), "it has stopped");
            for (int i = 0; i <= 5; i++) walk.Step(surf, 3f + i / 30f); // a charge walks once a picture
            T.Check(walk.Walks(surf, 3f + 5 / 30f), "pictures, 30 a second");
            walk.Step(null, 4f);
            walk.Step(null, 4.05f);
            T.Check(!walk.Walks(null, 4.05f), "no cast");
            walk.Clear();
            T.Check(!walk.Walks(surf, 3.2f), "another wizard");
        }

        [Test]
        private static void OwnWayIsWithoutCorrections()
        {
            var history = new PositionHistory();
            history.Record(1, new Vector2(1f, 0f), true);
            history.Corrected(new Vector2(5f, 0f));
            history.Record(2, new Vector2(6.2f, 0f), true);
            history.Record(3, new Vector2(6.4f, 0f));
            T.Check(history.TryGetRun(1, out var first) & history.TryGetRun(2, out var second), "ran");
            T.Check(System.Math.Abs(second.x - first.x - 0.2f) < 0.001f, $"{second.x - first.x} units");
            T.Check(!history.TryGetRun(3, out _) && !history.TryGetRun(4, out _), "did something else, not known");
        }
    }
}
