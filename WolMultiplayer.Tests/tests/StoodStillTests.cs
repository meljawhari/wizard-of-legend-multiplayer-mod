// What a step of the game's tests takes for its moment: AutoTest/StoodStill.cs, and the last 25 ms before something, which one long frame can swallow.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class StoodStillTests
    {
        private const float Frame = 1f / 60f;

        // Put behind the wall in frame 10, which the host's place says too; then as own and host say. Counts from the frame after that as 0.
        private static StoodStill Played(Func<int, float> own, Func<int, float> hosts, bool led, int frames, out int ended)
        {
            var control = new StoodStill();
            ended = -1;
            for (int f = 0; f < 10; f++) control.Look(f == 0, f * Frame, 0f, 4f, led, 0f, 4f, 0);
            for (int f = 0; f < frames; f++)
                if (!control.Look(false, (10 + f) * Frame, 2f, own(f), led, 2f, hosts(f), 1) && ended < 0) ended = f;
            return control;
        }

        // attack-meets-2 2026-12-29_14-08-13: the guest's wizard followed the host's word by 0.38 units two frames before its own walls flew.
        [Test]
        private static void AGuestThatTheHostsWordMovesHasStoodStillUntilThen()
        {
            var control = Played(f => f < 61 ? 0.3f : -0.08f, f => f < 60 ? 0.3f : -0.08f, true, 62, out int ended);
            T.Check(ended == 60 && control.By <= StoodStill.Still && control.For >= 0.3f, $"by {control.By}, for {control.For}, ended in {ended}");
        }

        [Test]
        private static void WhatMovesItOnOneScreenAloneCounts()
        {
            var guest = Played(f => f < 40 ? 0.3f : -0.08f, f => 0.3f, true, 62, out int ended);
            T.Check(ended == -1 && guest.By > 0.3f, "on the guest alone");
            guest = Played(f => f < 40 ? 0.3f : -0.08f, f => f < 45 ? 0.3f : -0.08f, true, 62, out ended);
            T.Check(guest.By > 0.3f, "on the guest before the host said so");
            var host = Played(f => f < 40 ? 0.3f : -0.08f, f => f < 40 ? 0.3f : -0.08f, false, 62, out ended);
            T.Check(ended == -1 && host.By > 0.3f, "the host's own control");
        }

        [Test]
        private static void ToBePutSomewhereElseIsNoPush()
        {
            var control = Played(f => 0.3f, f => 0.3f, true, 62, out int ended);
            T.Check(ended == -1 && control.By == 0f && control.For > 0.6f, "the way behind the wall");
            // A guest's own place may be off by up to 0.15 without being led.
            control = Played(f => 0.42f, f => 0.3f, true, 62, out ended);
            T.Check(ended == -1 && control.By == 0f, "two places that differ, and nobody moves");
        }

        // ground-aims 2026-12-29_15-01-54: a summoner was sent off in the middle of its own attack.
        [Test]
        private static void NobodyIsSentOffInAnAttackOfItsOwn()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string all = File.ReadAllText(Path.Combine(root, "WolMultiplayer", "AutoTest", "GroundAimsProof.cs")).Replace("\r", "");
            var steps = Regex.Split(all, @"\n(?=        private )").Where(part => part.StartsWith("        private IEnumerator ") && part.Contains("Enemy.Spawn(")).ToList();
            var orders = new Regex(@"fsm\.ChangeState\(|\bBeginAsInGame\("); // the second gives the order itself
            T.Equal("", string.Join(", ", steps.Where(step => step.IndexOf("EnemyKept.Attacks(") is int asks && (asks < 0 || asks > orders.Match(step).Index)).Select(step => step.Trim().Split('(')[0])),
                "orders an enemy about without a look whether it is in an attack of its own");
            T.Check(steps.Count >= 3, $"finds only {steps.Count} such steps: a name has changed");
            // Every other test that makes enemies and orders them about knows one of the ways: harmless, or asked first. EnemyKindsProof has a list of its own (Free).
            var knows = new Regex(@"HarmlessEnemy\.Make\(|EnemyKept\.Attacks\(|\bMayBegin\(|\bFree\.Contains\(");
            T.Equal("", string.Join(", ", Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs").Select(file => (Path.GetFileName(file), File.ReadAllText(file)))
                .Where(file => file.Item2.Contains("Enemy.Spawn(") && file.Item2.Contains("fsm.ChangeState(") && !knows.IsMatch(file.Item2)).Select(file => file.Item1)),
                "orders enemies about that may be in an attack of their own (EnemyKept.Attacks, HarmlessEnemy)");
        }

        // A frame of 41 ms swallowed the 25 ms before a part (EarthZoneEnemy-waves-late), one of up to 67 those before a coffin comes down (2026-12-29_14-20-22).
        [Test]
        private static void AStepThatMissesTheLastMomentTriesAgain()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var wait = new Regex(@"\b(JustBefore|IsAboutToLand\(|IsAboutToComeDown\()");
            var bad = new List<string>();
            int steps = 0;
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "AttackMeets*.cs"))
                foreach (string step in Regex.Split(File.ReadAllText(file).Replace("\r", ""), @"\n(?=        private )").Where(part => part.StartsWith("        private IEnumerator ") && wait.IsMatch(part)))
                {
                    steps++; // UntilMet plays it again. PatchCheck (InTime.cs) looks at all tests
                    if (!Regex.IsMatch(step, @"\bAttempt attempt\b") || !step.Contains("attempt.Miss(")) bad.Add(step.Trim().Split('(')[0]);
                }
            T.Equal("", string.Join(", ", bad), "waits for the last 25 ms before something and gives up if a long frame swallows them");
            T.Check(steps >= 3, $"finds only {steps} such steps: a name has changed");
        }

        // shots-apart-versus 2027-01-01_22-21-52, knights-thrown-guest: a picture of 74 ms on the host, and the guest's fifth knight, which knew nothing yet, struck 2.0 units aside.
        // Without the repair in KnightRuns the first two are 3.7 and 4.1 units aside in every cast, and no picture is long.
        [Test]
        private static void OnlyALongPictureExcusesWhatKnewNothingOfTheWord()
        {
            T.Check(Attempt.PictureMadeIt(0.074f, 0.045f, new[] { true }), "the picture of that run");
            T.Check(!Attempt.PictureMadeIt(0.018f, 0.045f, new[] { true, true }), "no picture was long: the mod's fault");
            T.Check(!Attempt.PictureMadeIt(0.074f, 0.045f, new[] { true, false }), "one had heard the word and struck aside all the same");
            T.Check(!Attempt.PictureMadeIt(0.074f, 0.045f, new bool[0]), "nothing is apart: something else is wrong");
            T.Check(!new Attempt(3, 3).Again("x"), "the last try is judged as it is");
        }

        // attack-meets-1 2026-12-29_17-54-13: the mage's first wave went on for 3.1 s, a spike every 0.15 s, and each new try took the next spike of it for its own.
        [Test]
        private static void ATryBeginsOnlyWhenThePartsOfTheOneBeforeAreOver()
        {
            var last = new LastPart();
            float began = -1f;
            for (float now = 0f; now < 10f && began < 0f; now += Frame)
                if (last.IsOver(System.Math.Min(19, (int)(now / 0.15f)), now)) began = now;
            T.Check(began >= 19 * 0.15f + LastPart.QuietSec - Frame && began < 19 * 0.15f + LastPart.QuietSec + 0.1f, $"after {began} s");
            T.Check(!new LastPart().IsOver(0, 5f), "what has just been looked at for the first time is not over yet");
        }

        [Test]
        private static void AStepOfPartsWaitsForThemBeforeItTriesAgain()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string all = File.ReadAllText(Path.Combine(root, "WolMultiplayer", "AutoTest", "AttackMeetsProof.cs")).Replace("\r", "");
            string step = Regex.Split(all, @"\n(?=        private )").Single(part => part.StartsWith("        private IEnumerator TryPart("));
            int again = step.IndexOf("attempt.Miss(", StringComparison.Ordinal), waits = step.IndexOf(".IsOver(_parts,", StringComparison.Ordinal), deaf = step.IndexOf("_madeIn = null;", StringComparison.Ordinal);
            T.Check(waits > 0 && waits < again, "it tries again while the attack before still goes on");
            T.Check(deaf > waits, "and what counts them is put off before that wait");
        }
    }
}
