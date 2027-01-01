using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class HeldUpTests
    {
        private const float Frame = 0.02f;

        // The host's frames from..to, with the guest's report of what it lost every 0.1 s unless it is silent. When the wait of 1 s is over.
        private static float Over(float hostStands = 0f, float guestStands = 0f, bool onPurpose = false, bool leaves = false)
        {
            var games = new HeldUp();
            games.Frame(0f);
            games.Heard(1, 0f, 0f, false);
            var wait = games.Begin(0f, 1f);
            float now = 0f, report = 0.1f, lost = 0f;
            for (int i = 0; i < 1000; i++)
            {
                bool stands = i == 20;
                if (stands && hostStands > 0f)
                {
                    if (onPurpose) games.Meant(hostStands);
                    now += hostStands;
                }
                now += Frame;
                games.Frame(now);
                bool silent = guestStands > 0f && now > 0.41f && now < 0.41f + guestStands || leaves && now > 0.41f;
                if (now >= report && !silent)
                {
                    if (guestStands > 0f && now > 0.41f && !onPurpose) lost = guestStands - HeldUp.FrameSec;
                    games.Heard(1, now, lost, false);
                    report = now + 0.1f;
                }
                else if (silent && onPurpose) games.Heard(1, now, lost, true); // said before it began
                if (wait.Over(now)) return now;
            }
            return float.PositiveInfinity;
        }

        [Test]
        private static void AWaitIsAsLongAsItSaysWhileTheGamesRun()
        {
            float calm = Over();
            T.Check(calm >= 0.99f && calm <= 1f + 2f * Frame, $"{calm}");
        }

        [Test]
        private static void AWaitGetsLongerByWhatAGameStoodStill()
        {
            float host = Over(hostStands: 1.6f), guest = Over(guestStands: 1.6f);
            T.Check(host > 2.4f && host < 2.8f, $"the host stood still: {host}");
            T.Check(guest > 2.4f && guest < 2.8f, $"the guest stood still: {guest}");
        }

        [Test]
        private static void WhatTheTestDoesOnPurposeDoesNotCount()
        {
            float host = Over(hostStands: 0.5f, onPurpose: true), guest = Over(guestStands: 1.6f, onPurpose: true);
            T.Check(host <= 1f + 2f * Frame, $"the host's nap: {host}");
            T.Check(guest <= 1f + 2f * Frame, $"the guest's nap: {guest}");
        }

        // swing-turn plays a stage again if a game stood still for long in it (swing-turn-versus 2026-12-30_00-48-33).
        // tap-edge 2026-12-30_12-20-31: the host slept for 2.6 s and then waited for two. It asked in the next frame.
        [Test]
        private static void AWaitAfterANapBeginsWhenTheNapIsOver()
        {
            var games = new HeldUp();
            games.Frame(10f);
            games.Meant(2.6f);
            var wait = games.Begin(10f, 2f);
            games.Frame(12.62f);
            T.Check(!wait.Over(12.62f), "the frame after the nap");
            T.Check(!wait.Over(14.5f) && wait.Over(14.61f), "two seconds after it");
            T.Check(games.Begin(20f, 2f).Over(22f), "later waits are as long as they say");
        }

        [Test]
        private static void HowLongAGameStoodStillIsKnownAfterwards()
        {
            foreach (int who in new[] { 0, 1, 2 })
            {
                var games = new HeldUp();
                games.Frame(0f);
                games.Heard(1, 0f, 0f, false);
                var since = games.Begin(0f, 0f);
                if (who == 2) games.Meant(7f);
                float now = who == 1 ? Frame : 7f;
                games.Frame(now);
                games.Heard(1, now, who == 1 ? 7f : 0f, false);
                float still = since.Longest(now + Frame);
                T.Check(who == 2 ? still == 0f : still > 6.9f && still < 7.1f, $"{(who == 0 ? "the host" : who == 1 ? "a guest" : "on purpose")}: {still}");
                T.Check(games.Begin(now, 0f).Longest(now + Frame) == 0f, "what was before does not count");
            }
        }

        [Test]
        private static void AGuestThatIsGoneHoldsNobodyUpForLong()
        {
            float gone = Over(leaves: true);
            T.Check(gone <= 1f + HeldUp.MostSec + Frame, $"{gone}");
        }

        [Test]
        private static void KindsThatAreAskedForInManyFramesAreNoticed()
        {
            var asked = new Asked();
            for (int look = 0; look < 1000; look++) T.Check(!asked.In("Portal", 5), "many times in one frame is one look at the scene");
            int frame = 0;
            while (!asked.In("Enemy", frame)) frame++;
            T.Equal(Asked.Few, frame, "the frame after a few");
            T.Check(asked.In("Enemy", frame), "and again in the same frame");
            T.Equal("", asked.Often, "not yet worth a word");
            for (; frame < Asked.Many; frame++) asked.In("Enemy", frame);
            T.Check(asked.Often.StartsWith("Enemy in ") && !asked.Often.Contains("Portal"), asked.Often);
            asked.Forget("Enemy");
            T.Check(!asked.In("Enemy", 9999) && asked.Often == "", "noted now");
        }

        // A test that sleeps by itself would make the waits of all others longer.
        [Test]
        private static void ScenariosWithALinkSleepThroughIt()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var wrong = Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs")
                .Where(file => File.ReadAllText(file) is string code && Regex.IsMatch(code, @": (Soak|Sweep)Session\b|\bpartial class \w+Proof\b") && Regex.IsMatch(code, @"\bThread\.Sleep\("))
                .Select(file => Path.GetFileName(file));
            T.Equal("", string.Join(", ", wrong.ToArray()), "use LaneLink.Nap");
        }
    }
}
