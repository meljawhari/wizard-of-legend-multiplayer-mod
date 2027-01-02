// Network/FlightEnd.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FlightEndTests
    {
        // rebound-1 2026-12-30_19-01-29: the host's dart touched a wizard 1.5 units before the end of its flight, the guest's own was over when that word came.
        [Test]
        private static void AWizardsDartWaitsForTheHostsWordWhenItsTimeIsUp()
        {
            T.Check(FlightEnd.WaitsForWord(isWizards: true, touch: false, lost: false, stopped: false, hasMore: true), "its time is up: the host's may have touched somebody at the last moment");
            T.Check(!FlightEnd.WaitsForWord(false, false, false, false, true), "an enemy's does not wait");
            T.Check(!FlightEnd.WaitsForWord(true, true, false, false, true), "its last touch waits for its own word");
            T.Check(!FlightEnd.WaitsForWord(true, false, true, false, true), "no word came for half a second");
            T.Check(!FlightEnd.WaitsForWord(true, false, false, true, true), "a wall ended it, or the host's is over");
            T.Check(!FlightEnd.WaitsForWord(true, false, false, false, false), "it had touched as many as it can");
        }

        // spells-water 2026-12-29_00-44-04, 242.7 s: the guest's had counted one more and was over 0.9 s early.
        // soak-coop-3p 2026-12-30_08-35-52, 1321.3 s: the host's orb ran out of time at (267.46, -243.55), a guest's had met an enemy at (268.00, -246.48).
        [Test]
        private static void AnOrbThatRunsOutOfTimeIsToldAndShownWhereTheGuestsMetSomebody()
        {
            T.Check(FlightEnd.TellsOrbsEnd(hasBurstAtWall: false, lastTouchTold: false), "its time was up, or it had no upgrade: no other word says where");
            T.Check(!FlightEnd.TellsOrbsEnd(hasBurstAtWall: true, lastTouchTold: false), "the word about the wall is out");
            T.Check(!FlightEnd.TellsOrbsEnd(hasBurstAtWall: false, lastTouchTold: true), "the word about whom it touched is out");
            T.Check(FlightEnd.BurstsThereToo(metSomething: true, 267.46f - 268.00f, -243.55f + 246.48f), "the guest's was over at another one");
            T.Check(!FlightEnd.BurstsThereToo(metSomething: true, 0.3f, 0.5f), "both at the same one: one burst");
            T.Check(!FlightEnd.BurstsThereToo(metSomething: false, 0f, 1.4f), "both ran out of time, a long frame apart: one burst");
        }

        // moments-random-fight 2026-12-31_02-18-57, 249.5 s: time up at (-0.63, 36.60), 2 ms later the word of a touch at (-0.68, 36.58), and it burst twice.
        [Test]
        private static void AnOrbWhoseTimeWasUpWhereTheHostsBurstDoesNotBurstAgain()
        {
            T.Check(FlightEnd.IsThatBurst(byTime: true, -0.68f + 0.63f, 36.58f - 36.60f), "the same burst");
            T.Check(!FlightEnd.IsThatBurst(byTime: false, 0.05f, 0.02f), "a touch or a wall ended it: that burst was another word's");
            T.Check(!FlightEnd.IsThatBurst(byTime: true, 2f, 1f), "it was over elsewhere: the host's is still to be shown");
        }

        // soak-versus-4p 2026-12-30_15-26-47, 1161.4 s: the host's orb flew past a wizard, and burst at him on all three guests.
        [Test]
        private static void AFriendsOrbBurstsByTheHostsWordAndTheOwnOneAtOnce()
        {
            T.Check(FlightEnd.OrbAsksFirst(isGuest: true, castBy: 1, ownSlot: 2), "a friend's: it flies on");
            T.Check(FlightEnd.OrbAsksFirst(isGuest: true, castBy: 0, ownSlot: 1), "the host's wizard is a friend too");
            T.Check(!FlightEnd.OrbAsksFirst(isGuest: true, castBy: 2, ownSlot: 2), "the own one waits for nothing");
            T.Check(!FlightEnd.OrbAsksFirst(isGuest: false, castBy: 1, ownSlot: 0), "on the host it bursts where it bursts");
        }

        // spells-versus-water-host 2027-01-02_09-35-23: over here at about 198.12 s, and given up at 198.633; the host's was over at 198.690.
        [Test]
        private static void OneThatIsOverFirstWaitsForAsLongAsTheHostsCanFly()
        {
            const float Born = 195.363f, Over = 198.12f, AnswerBy = Over + 0.51f, FlyTime = 5f;
            float until = FlightEnd.WaitsUntil(AnswerBy, Over, Born, FlyTime);
            T.Check(until >= Born + FlyTime + 0.5f && until < Born + FlyTime + 0.6f, $"until the host's time is up and its word is here, not {until}");
            var end = new FlightEnd();
            T.Check(!end.MayEnd(until) && end.Waits(198.690f), "the word of this run finds it waiting");
            T.Equal(AnswerBy, FlightEnd.WaitsUntil(AnswerBy, Over, Born, 2f), "its time is up: only for the word");
        }

        [Test]
        private static void OneThatIsOverFirstWaitsForTheHostsWord()
        {
            var end = new FlightEnd();
            T.Check(!end.MayEnd(10.5f), "it waits");
            T.Check(end.Waits(10.4f) && !end.Waits(10.6f), "for so long and no longer");
            end.GoesOn();
            T.Check(!end.Waits(10.1f), "the host's bounced once more: it flies on");
            T.Check(!end.MayEnd(11f) && end.Waits(10.9f), "and waits again at its next end");
            end.Told(3f, 4f, 10.9f);
            T.Check(end.IsTold && !end.Waits(10.9f) && end.MayEnd(12f), "with the word it ends");
            T.Check(end.X == 3f && end.Y == 4f, "where the host's did");
        }

        [Test]
        private static void OneThatStillFliesEndsAsItComesBy()
        {
            var end = new FlightEnd();
            T.Check(!end.IsDue(0f, 0f, 10f), "no word yet");
            end.Told(3f, 0f, 10f);
            T.Check(!end.IsDue(0f, 0f, 10.02f), "still on its way");
            T.Check(!end.IsDue(1.4f, 0f, 10.05f), "nearer");
            T.Check(end.IsDue(3.2f, 0f, 10.08f), "there");
        }

        [Test]
        private static void OneThatFliesElsewhereEndsSoonAllTheSame()
        {
            var end = new FlightEnd();
            end.Told(3f, 0f, 10f);
            T.Check(!end.IsDue(20f, 0f, 10.1f), "it could still come by");
            T.Check(end.IsDue(30f, 0f, 10f + FlightEnd.ComesBySec), "its time is up");
            end.Told(9f, 9f, 11f);
            T.Equal(3f, end.X, "the first word counts");
        }

        // spells-water 2026-12-29_02-07-45, 232.0 s: the word ended it just before the wall, and no splash was seen.
        [Test]
        private static void ItsSplashAtTheLastWallIsSeenOnce()
        {
            T.Check(FlightEnd.StruckItself(0.6f, 0.5f, 0.1f), "it struck that wall by itself");
            T.Check(!FlightEnd.StruckItself(1.8f, 1.2f, 0.1f), "it struck elsewhere");
            T.Check(!FlightEnd.StruckItself(0f, 0f, 0.6f), "that was a bounce before");
            T.Check(FlightEnd.StruckItself(0.11f, 1.54f, 0.02f), "the own shot's splash has been seen: not twice");
            T.Check(!FlightEnd.StruckItself(0.11f, 1.54f, 0.02f, waits: true), "a friend's waits for this word: it is shown at the host's place");
            T.Check(FlightEnd.StruckItself(0.1f, 0.2f, 0.02f, waits: true), "at the host's place: as it was");
            T.Check(!FlightEnd.StruckItself(0f, 0f, 10f - float.MinValue), "it has struck nothing yet");
        }

        // rebound 2026-12-29_07-22-31, 309.4 s: the guest's spear was over at a knight, the host's flew on to the wall, and no spark was seen there.
        [Test]
        private static void AWallThatTheCopyNeverMeetsIsShown()
        {
            T.Check(FlightEnd.ShowsWall(false, true, false), "it was over at somebody whom the host's never touched");
            T.Check(FlightEnd.ShowsWall(false, false, true), "it still flies, but another way");
            T.Check(!FlightEnd.ShowsWall(false, false, false), "it flies there by itself");
            T.Check(!FlightEnd.ShowsWall(true, true, false) && !FlightEnd.ShowsWall(true, true, true), "it has met a wall itself: once is enough");
        }
    }
}
