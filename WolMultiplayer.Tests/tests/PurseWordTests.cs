// Network/PurseWord.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PurseWordTests
    {
        // moments-random 2026-12-29_13-49-11, 146.3 s: both guests lost two gold that the host never lost, and kept that for the rest of the run.
        [Test]
        private static void AGuestWhoseGoldAloneChangedIsPutRight()
        {
            var host = new PurseWord();
            var guest = new PurseWord();
            int onGuest = 338, told = 0;
            float rightAt = 0f;
            for (float now = 100f; now < 130f; now += 0.05f)
            {
                if (now >= 105f && onGuest == 338 && rightAt == 0f && told > 0) { onGuest = 336; told = -1; }
                host.See(338, 0, false, now);
                guest.See(onGuest, 0, false, now);
                if (!host.Tells(now, out bool repeated)) continue;
                if (told == 0) told = 1;
                if (!guest.Takes(repeated, now) || onGuest == 338) continue;
                onGuest = 338;
                rightAt = now;
            }
            T.Check(rightAt > 105f && rightAt < 105f + PurseWord.RepeatSec + PurseWord.LeftAloneSec, $"right again at {rightAt}");
        }

        // The guest paid, and the host will hear of it: what it said before does not give the gold back.
        [Test]
        private static void ARepeatedWordDoesNotUndoWhatWasJustPaid()
        {
            var guest = new PurseWord();
            guest.See(50, 0, false, 10f);
            guest.See(40, 0, false, 20f);
            T.Check(!guest.Takes(true, 20.2f), "just paid");
            T.Check(guest.Takes(false, 20.2f), "a new word counts at once");
            T.Check(guest.Takes(true, 20f + PurseWord.LeftAloneSec), "left alone since");
            guest.See(40, 0, true, 30f);
            T.Check(!guest.Takes(true, 31f), "just after a loading screen");
        }

        [Test]
        private static void TheHostSaysItOnceItHasSettledAndThenFromTimeToTime()
        {
            var host = new PurseWord();
            T.Check(!host.Tells(0f, out _), "nothing is known yet");
            host.See(10, 0, false, 1f);
            T.Check(!host.Tells(1.2f, out _), "not settled");
            T.Check(host.Tells(1.6f, out bool repeated) && !repeated, "settled");
            T.Check(!host.Tells(5f, out _), "said already");
            host.TellAgain();
            T.Check(host.Tells(5.1f, out repeated) && !repeated, "asked for");
            T.Check(host.Tells(5.2f + PurseWord.RepeatSec, out repeated) && repeated, "from time to time");
            host.See(10, 3, false, 20f);
            T.Check(host.Tells(20.6f, out repeated) && !repeated, "the debt changed");
        }
    }
}
