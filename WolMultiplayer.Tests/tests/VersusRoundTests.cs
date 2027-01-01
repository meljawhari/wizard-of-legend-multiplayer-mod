// Network/VersusNews.cs and Network/RoundFollower.cs.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class VersusRoundTests
    {
        private static VersusNews Won(int winner, params int[] wins) =>
            new VersusNews { Kind = VersusNewsKind.Result, Winner = winner, Wins = wins };

        [Test]
        private static void NewsComesBackAsWritten()
        {
            for (int winner = VersusNews.Draw; winner < 4; winner++)
            {
                VersusNews result = VersusNews.Read(Won(winner, 2, 0, 1, 3).Write());
                T.Check(result.Kind == VersusNewsKind.Result, "kind");
                T.Equal(winner, result.Winner, "winner");
                T.Equal("2,0,1,3", string.Join(",", result.Wins), "wins");
            }
            VersusNews score = VersusNews.Read(new VersusNews { Kind = VersusNewsKind.Score, Wins = new[] { 0, 2, 1 } }.Write());
            T.Check(score.Kind == VersusNewsKind.Score && score.Winner == VersusNews.Draw, "score");
            T.Equal("0,2,1", string.Join(",", score.Wins), "wins so far");
            foreach (var kind in new[] { VersusNewsKind.Rematch, VersusNewsKind.NextRound })
            {
                VersusNews reset = VersusNews.Read(new VersusNews { Kind = kind, LastState = 65535 }.Write());
                T.Check(reset.Kind == kind, "kind");
                T.Equal(65535, reset.LastState, "last state");
            }
            VersusNews begin = VersusNews.Read(new VersusNews { Kind = VersusNewsKind.Begin, HostMs = -123456789, Round = 4 }.Write());
            T.Check(begin.Kind == VersusNewsKind.Begin && begin.HostMs == -123456789 && begin.Round == 4, "a countdown");
            for (int how = 0; how < 4; how++)
            {
                VersusNews running = VersusNews.Read(new VersusNews
                {
                    Kind = VersusNewsKind.Running, HostMs = 77, Round = 3, Over = (how & 1) != 0, Plays = (how & 2) != 0, Wizards = 5
                }.Write());
                T.Check(running.Kind == VersusNewsKind.Running && running.HostMs == 77 && running.Round == 3 && running.Wizards == 5, "a running round");
                T.Check(running.Over == ((how & 1) != 0) && running.Plays == ((how & 2) != 0), "how");
            }
        }

        [Test]
        private static void RefusesWhatIsNotValid()
        {
            T.Throws<EndOfStreamException>(() => VersusNews.Read(new byte[0]), "empty");
            T.Throws<InvalidDataException>(() => VersusNews.Read(new byte[] { 7, 0, 0 }), "unknown kind");
            foreach (byte slot in new byte[] { 1, 3 }) T.Equal(slot, VersusNews.Read(new VersusNews { Kind = VersusNewsKind.Freed, Slot = slot }.Write()).Slot, "a free place");
            foreach (byte slot in new byte[] { 0, 4 }) T.Throws<InvalidDataException>(() => VersusNews.Read(new byte[] { 6, slot }), "no guest's place");
            T.Throws<EndOfStreamException>(() => VersusNews.Read(new byte[] { 4, 0, 0, 0, 0 }), "cut countdown");
            T.Throws<EndOfStreamException>(() => VersusNews.Read(new byte[] { 5, 0, 0, 0, 0, 1, 0 }), "cut round");
            T.Throws<InvalidDataException>(() => VersusNews.Read(new byte[] { 5, 0, 0, 0, 0, 1, 4, 5 }), "unknown flag");
            T.Throws<InvalidDataException>(() => VersusNews.Read(new byte[] { 5, 0, 0, 0, 0, 1, 0, 16 }), "a fifth wizard");
            T.Throws<InvalidDataException>(() => VersusNews.Read(new byte[] { 3, 5, 0, 0, 0, 0, 0 }), "score of five");
            T.Throws<EndOfStreamException>(() => VersusNews.Read(new byte[] { 3, 2, 1 }), "cut score");
            T.Throws<EndOfStreamException>(() => VersusNews.Read(new byte[] { 2, 0 }), "cut number");
            T.Throws<InvalidDataException>(() => VersusNews.Read(new byte[] { 0, 0, 0, 0 }), "bytes left over");
            T.Throws<InvalidDataException>(() => VersusNews.Read(new byte[] { 1, 0, 5, 0, 0, 0, 0, 0 }), "five players");
            T.Throws<InvalidDataException>(() => VersusNews.Read(new byte[] { 1, 2, 2, 0, 0 }), "the winner has no wins");
            T.Throws<EndOfStreamException>(() => VersusNews.Read(new byte[] { 1, 0, 2, 1 }), "cut wins");
        }

        // When each step of the game's countdown is due: begun here at 10 s, looked at every 10 ms.
        // playthrough-lightning 2026-12-29_20-55-26, 1067.4 s, in ms after the title "fight": the host's bell at 607, that of the other guest at 613. Guest 1 stood still from 581 to 775,
        // knew at 769 that friendly fire was on, and rang at 1205. That it waited for 0.8 of the picture after the title (430 ms) is concluded from these times.
        private static int DuelBellAt(int standsFrom, int standsMs, int hostsBellAt, bool gamesOwn)
        {
            const int WaitsFrom = 250, FrameMs = 17, TitleOver = 607, TitleGone = 759, NextPictureMs = 430;
            var wait = new TitleWait();
            int gone = -1;
            for (int at = WaitsFrom, before = at; ; before = at)
            {
                if (at >= TitleGone && gone < 0) gone = at;
                bool played = gone < 0 ? at >= TitleOver : before >= TitleOver && before < TitleGone || at - gone >= NextPictureMs;
                if (played || !gamesOwn && wait.IsOver(at >= hostsBellAt, false)) return at;
                int frame = at <= standsFrom && standsFrom < at + FrameMs ? standsMs : FrameMs;
                at += frame;
                wait.Passed(frame / 1000f);
            }
        }

        [Test]
        private static void AGuestsBellOfTheDuelWaitsForTheHosts()
        {
            var wait = new TitleWait();
            wait.Passed(1.2f);
            T.Check(!wait.IsOver(false, true), "the host's bell has not rung yet, however long its title took");
            T.Check(wait.IsOver(true, true), "with it the wait is over");
            wait.Passed(TitleWait.LongestForTheHostSec);
            T.Check(wait.IsOver(false, true), "without any word nobody stands still for good");
        }

        [Test]
        private static void TheBellOfTheDuelAfterABoss()
        {
            const int Never = int.MaxValue;
            int late = DuelBellAt(581, 194, 769, true), now = DuelBellAt(581, 194, 769, false), alone = DuelBellAt(581, 194, Never, false);
            T.Check(late >= 1150 && late <= 1250, $"the game's own wait rings at 1205 as recorded: {late}");
            T.Check(now <= 800, $"with the host's bell it is over as the game is back: {now}");
            T.Check(alone <= 800, $"and without it too, as on the host: {alone}");
            foreach (bool gamesOwn in new[] { true, false })
            {
                int usual = DuelBellAt(Never, 0, Never, gamesOwn);
                T.Check(usual >= 607 && usual <= 624, $"without a standstill the title's end counts: {usual}");
            }
        }

        private static string Steps(RoundCountdown countdown, float hostBeganAt, float heardAt, float pausedFrom = 99f, float pausedTo = 99f)
        {
            var at = new System.Collections.Generic.List<string>();
            int step = 1;
            bool heard = false, begun = false;
            for (int i = 0; i < 1000 && step <= RoundCountdown.Bell; i++)
            {
                float now = 8f + i * 0.01f;
                countdown.Advance(now, now > pausedFrom && now <= pausedTo);
                if (!heard && now >= heardAt) { heard = true; countdown.HostBegan(now - hostBeganAt); }
                if (!begun && now >= 9.999f) { begun = true; countdown.Begin(); }
                if (begun && countdown.Due(step)) { at.Add(now.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)); step++; }
            }
            return string.Join(" ", at);
        }

        // The host's picture in which "ready" comes takes longPicture seconds, and what it tells then is on its way for trip seconds. When the bell rings on both, by one clock.
        private static (float Host, float Guest) Bells(float longPicture, float trip, float guestsLongPicture = 0f, float guestLoaded = 0f)
        {
            const float ReadyAt = 1f, FrameSec = 1f / 60f, GuestsReadyAt = 1.03f;
            RoundCountdown host = new RoundCountdown(), guest = new RoundCountdown();
            float begun = -1f, hostsBell = -1f, guestsBell = -1f;
            int told = 0;
            host.Advance(ReadyAt, false);
            host.Begin();
            host.ReadyShown();
            int step = 1;
            for (float now = ReadyAt + longPicture + FrameSec; hostsBell < 0f; now += FrameSec)
            {
                host.Advance(now, false);
                if (host.CountsFromNow()) { begun = now; told++; }
                host.HostBegan(now - begun);
                if (host.Due(step) && step++ == RoundCountdown.Bell) hostsBell = now;
            }
            T.Equal(1, told, "told once");
            guest.Advance(GuestsReadyAt - guestLoaded, false); // the beginning of the picture in which "ready" comes
            bool heard = begun + trip <= GuestsReadyAt;
            if (heard) guest.HostBegan(GuestsReadyAt - begun);
            guest.Begin();
            step = 1;
            for (float now = GuestsReadyAt + guestsLongPicture + FrameSec; guestsBell < 0f; now += FrameSec)
            {
                guest.Advance(now, false);
                if (!heard && now >= begun + trip) { heard = true; guest.HostBegan(now - begun); }
                if (heard) guest.StandsAt(now - begun);
                if (guest.Due(step) && step++ == RoundCountdown.Bell) guestsBell = now;
            }
            return (hostsBell, guestsBell);
        }

        // versus-match+fps120 2026-12-31_22-23-26: the guests' bell rang 0.65 s before the host's, whose first picture after "ready" was a long one.
        [Test]
        private static void TheHostCountsByTheSameClockFromItsPictureAfterReady()
        {
            foreach (float longPicture in new[] { 0f, 0.6f, 1.2f })
                foreach (float trip in new[] { 0.01f, 0.1f, 0.4f })
                    foreach (float guests in new[] { 0f, 0.9f })
                    {
                        var (host, guest) = Bells(longPicture, trip, guests);
                        string what = $"the host's long picture {longPicture}, the guest's {guests}, the word {trip} s on its way: {host:0.000} and {guest:0.000}";
                        T.Check(System.Math.Abs(host - guest) <= 0.035f, what);
                        T.Check(host >= 1f + longPicture + RoundCountdown.LengthSec, "\"ready\" stands its full time after the long picture: " + what);
                    }
        }

        // round-bell 2027-01-01_01-02-04: the guest's picture with "ready" had begun more than a second before it, and its bell rang 1.4 s before the host's.
        [Test]
        private static void ThePictureBeforeReadyDoesNotCount()
        {
            foreach (float trip in new[] { 0.01f, 0.1f, 0.4f })
                foreach (float guests in new[] { 0f, 0.9f })
                {
                    var (host, guest) = Bells(0f, trip, guests, 1.3f);
                    T.Check(System.Math.Abs(host - guest) <= 0.035f, $"the word {trip} s on its way, a long picture of {guests}: {host:0.000} and {guest:0.000}");
                }
            var alone = new RoundCountdown();
            alone.Advance(8.5f, false);
            alone.Begin();              // at 10
            alone.Advance(10.02f, false);
            T.Check(!alone.Due(1), "nothing heard: the 1.5 s of that picture were before the beginning, and the host's word is waited for");
            alone.Advance(11.6f, false);
            T.Check(alone.Due(1), "not for good");
        }

        [Test]
        private static void TheBellRingsWithTheHosts()
        {
            T.Equal("13.0 15.0 15.3", Steps(new RoundCountdown(), 0f, 99f), "nothing heard: as the game does it, two seconds later, as the word may still come");
            T.Equal("10.5 12.5 12.8", Steps(new RoundCountdown(), 9.51f, 10.05f), "begun half a second late");
            T.Equal("10.0 10.3 10.6", Steps(new RoundCountdown(), 7.31f, 8.5f), "2.7 s late: over the first steps at once");
            T.Equal("11.5 12.0 12.3", Steps(new RoundCountdown(), 9.01f, 11.5f), "heard in the middle of it: no number before the word");
            T.Equal("12.0 14.0 14.3", Steps(new RoundCountdown(), 10.01f, 10.05f, 10.5f, 11.5f), "a pause of a second is one for all");
            T.Equal("10.0 10.0 10.0", Steps(new RoundCountdown(), 5f, 9f), "the host fights already");
            T.Equal("13.0 15.0 15.3", Steps(new RoundCountdown(), 8f - RoundCountdown.StaleSec, 9f), "that was another round");
            T.Equal("13.0 15.0 15.3", Steps(new RoundCountdown(), 300f, 9f), "five minutes ahead: not a time");
            T.Equal("11.3 13.3 13.6", Steps(new RoundCountdown(), 10.31f, 9.95f), "a little ahead: the clocks are not exact");

            var next = new RoundCountdown();
            next.HostBegan(4f);
            next.Clear();
            T.Equal("13.0 15.0 15.3", Steps(next, 0f, 99f), "the round before says nothing");
            T.Check(next.AfterBell == null, "nor when the bell rang");
            next.HostBegan(4f);
            next.HostBegan(-300f);
            T.Check(next.Hosts == null, "a wrong time does not leave an older one standing");
            next.Advance(20f, false);
            next.HostBegan(3f);
            next.Advance(20.35f, false);
            T.Check(next.AfterBell is float late && late > 0.05f && late < 0.15f, "a tenth of a second after the host's");
            next.HostBegan(4f);
            T.Check(next.AfterBell == null, "the host's had rung before this guest heard of it: nothing to be on time for");
        }

        [Test]
        private static void NothingEndsWithoutTheHost()
        {
            var round = new RoundFollower();
            T.Check(!round.EndDue(true, 10f) && !round.BellDue(false, 10f) && !round.ResetDue(true, true, 10f), "no news");
            T.Check(!round.MayReset(), "own reset waits");
            T.Check(!round.ResetDue(true, true, 99f), "however long it takes");
        }

        [Test]
        private static void ShowsTheLastBlowFirst()
        {
            var round = new RoundFollower();
            round.HearResult(Won(3, 0, 0, 0, 1), 10f);
            T.Check(!round.EndDue(false, 10.1f), "somebody still stands here");
            T.Check(round.EndDue(true, 10.1f), "all is as the host says");
            T.Check(round.EndDue(false, 10f + RoundFollower.ShowSec), "but it does not wait for long");
            T.Equal(3, round.TakeResult()!.Winner, "the host's winner");
            T.Check(!round.EndDue(true, 11f), "a result ends one round only");
        }

        [Test]
        private static void ResetsOnceAndNotBeforeTheHost()
        {
            // The guest is first, as in the run in which it then gave the round to somebody again.
            var round = new RoundFollower();
            round.HearResult(Won(3, 0, 0, 0, 1), 10f);
            round.TakeResult();
            T.Check(!round.MayReset(), "40 ms before the host");
            T.Check(!round.ResetDue(true, true, 15f), "nothing heard");
            round.HearReset();
            T.Check(round.ResetDue(true, true, 15.05f), "now");
            T.Check(!round.ResetDue(true, true, 15.06f), "once");

            // The host is first.
            round.HearResult(Won(3, 0, 0, 0, 2), 40f);
            round.TakeResult();
            round.HearReset();
            T.Check(round.ResetDue(true, true, 45f), "the host's countdown runs: no waiting for the rest of the own result");
            T.Check(!round.ResetDue(false, false, 60f), "and is not reset again");
            T.Check(round.TakeMissed() == null, "the result was shown");
        }

        [Test]
        private static void CatchesUp()
        {
            var round = new RoundFollower();
            round.HearResult(Won(1, 0, 1), 10f);
            T.Check(!round.BellDue(false, 10.5f) && !round.BellDue(true, 20f), "the bell is about to ring, or has");
            T.Check(round.BellDue(false, 10f + RoundFollower.BellSec), "a round that never began here");

            round.TakeResult();
            round.HearReset();
            T.Check(round.ResetDue(true, true, 15f), "a result that hangs here");

            round.HearReset();
            T.Check(round.ResetDue(true, false, 30f), "the result was missed: the old round still runs here");
            round.HearReset();
            T.Check(!round.ResetDue(false, false, 40f), "joined between two rounds: the wizards here are the new ones");
            T.Check(!round.ResetDue(true, false, 41f), "nor later, in the middle of the next round");
        }

        [Test]
        private static void ABreakInTheConnectionHidesNoResult()
        {
            // The first result came 3 s late, and the reset while it is shown.
            var round = new RoundFollower();
            round.HearResult(Won(VersusNews.Draw, 0, 0), 13f);
            round.TakeResult();
            round.HearReset();
            round.HearResult(Won(1, 0, 1), 16.5f);
            T.Check(round.ResetDue(true, true, 16.5f), "at once");
            T.Check(round.TakeMissed() == null, "the first one was seen, the second one comes");
            T.Check(!round.BellDue(false, 17f) && round.BellDue(false, 16.5f + RoundFollower.BellSec), "then the second round");
            T.Check(round.EndDue(true, 17.6f), "and its result");
            T.Equal(1, round.TakeResult()!.Winner, "winner");
            T.Check(!round.MayReset(), "which waits for its own reset");
            round.HearReset();
            T.Check(round.ResetDue(true, true, 21f), "and gets it");

            // All of it at once.
            round.HearResult(Won(0, 1, 1), 50f);
            round.HearReset();
            round.HearResult(Won(0, 2, 1), 50f);
            round.HearReset();
            T.Check(round.ResetDue(true, false, 50f), "one reset is enough");
            T.Check(round.Result == null && !round.ResetDue(false, false, 60f), "and nothing is left over");
            T.Equal("2,1", string.Join(",", round.TakeMissed()!.Wins), "the wins count, though nobody saw them");
            T.Check(round.TakeMissed() == null, "once");

            // Two results before the first was shown: its token is hung up, and the second is shown.
            round.HearResult(Won(0, 1, 0), 70f);
            round.HearReset();
            round.HearResult(Won(1, 1, 1), 70f);
            T.Equal("1,0", string.Join(",", round.TakeMissed()!.Wins), "the first");
            T.Equal(1, round.Result!.Winner, "the second");
        }

        [Test]
        private static void ARematchForgetsTheMatch()
        {
            var round = new RoundFollower();
            round.HearResult(Won(1, 0, 2), 10f);
            round.HearReset();
            round.MayReset();
            round.MayReset();
            round.Clear();
            T.Check(round.Result == null && !round.Waiting, "clean");
            T.Check(!round.ResetDue(true, true, 50f), "no reset is left over");
        }

        [Test]
        private static void StatesOfTheOldRoundAreRefused()
        {
            var applied = new StreamOrder();
            byte[] State(int number) => new[] { (byte)number, (byte)(number >> 8), (byte)0 };
            T.Check(applied.IsNewer(State(100)), "a state");
            applied.IsNewer(State(105)); // the host's reset names its last one
            T.Check(!applied.IsNewer(State(103)) && !applied.IsNewer(State(105)), "the old wizards");
            T.Check(applied.IsNewer(State(106)), "the new ones");
        }
    }
}
