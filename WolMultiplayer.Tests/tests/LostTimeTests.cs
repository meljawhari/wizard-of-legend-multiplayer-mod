// What a game that stood still does not count, and what its clocks have to make up for.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LostTimeTests
    {
        private const float CountedSec = 1f / 3f; // of a frame, at most: the engine's maximumDeltaTime

        private static void Near(float wanted, float got, string what) => T.Check(Math.Abs(wanted - got) < 0.001f, $"{what}: {got}, not {wanted}");

        // The box of the lightning boss: its posts go out for 0.6 s, and 0.8 s after that it strikes. Wherever a standstill falls, it strikes as if there had been none.
        [Test]
        private static void TheSecondClockTakesWhatTheFirstHadNoTimeFor()
        {
            const float first = 0.6f, second = 0.8f, frame = 0.02f;
            foreach (float stoodAt in new[] { 0.1f, 0.4f, 0.55f })
                foreach (float lost in new[] { 0.2f, 0.7f, 1.2f, 3f })
                {
                    float over = first - lost;                                          // the first is set on, in the time of the game's clocks
                    float begins = over < stoodAt ? stoodAt + frame : over;
                    float strikes = begins + second - (over < stoodAt ? LostTime.OfTheNext(over, begins, second) : 0f);
                    Near(Math.Max(first + second - lost, begins), strikes, $"at {stoodAt} s, {lost} s lost");
                }
            Near(0f, LostTime.OfTheNext(5f, 4.9f, second), "nothing is taken off that it has not lost");

            // The host's game stood: the box here goes on for longer by all of it, if it has been there for so long.
            Near(0.9f, LostTime.Longer(LostTime.RanInAll(0.3f, first, true), 1.2f), "in the pause: the first belongs to it");
            Near(0.3f, LostTime.Longer(LostTime.RanInAll(0.3f, first, false), 1.2f), "the posts still go out");
        }

        // moments-1 2026-12-28_13-24-09, 311.6 s: 1550 ms in one frame, and the cooldowns were 1.2 s behind.
        [Test]
        private static void OnlyWhatTheGameDidNotCountIsLost()
        {
            Near(1.217f, LostTime.Of(1.55f, 1f, 0.333f), "as seen");
            Near(0.469f, LostTime.Of(0.802f, 1f, 0.333f), "moments-random 2026-12-28_13-38-09, 203.4 s");
            Near(0f, LostTime.Of(0.3f, 1f, 0.3f), "a long frame that was counted");
            Near(0f, LostTime.Of(0.38f, 1f, 0.333f), "too little to speak of");
            Near(0f, LostTime.Of(5f, 0f, 0f), "everybody pauses");
            Near(0.2f, LostTime.Of(1f, 0.3f, 0.1f), "in slow motion");
            Near(LostTime.MostSec, LostTime.Of(500f, 1f, 0.333f), "never more than one waits for");
        }

        // moments-2 2026-12-29_20-35-16, 266.8 s: a knight was slowed for 2.25 s, and on the guest whose game had just stood still for 0.75 s.
        // One long frame of 1.55 s, of which the game counts a third of a second. A status begins on the host at some time, and its word is read there or after the standstill.
        [Test]
        private static void WhatIsReadAfterTheStandstillInTheSameFrameIsNotSetOnByAllOfIt()
        {
            const float Real = 1.55f, Counted = CountedSec, Lost = Real - Counted, Lasts = 2.25f, Rest = 0.02f; // Rest: of that frame, after the standstill
            foreach (float told in new[] { -5f, -0.5f, 0f, 0.4f, 1f, Real - Rest, Real })
            {
                bool before = told <= 0f;
                float begins = before ? told : 0f; // in the game's time, which stands during the frame
                float left = begins + Lasts - Counted - LostTime.Since(Lost, Real - told, Counted - begins);
                Near(told + Lasts - Real, left, $"told at {told}");
            }
            Near(Lost, LostTime.Since(Lost, 1.6f, 0.383f), "one that ran for 50 ms before");
        }

        // stood-clocks 2026-12-29_23-02-55: a status 7.50 s here and 7.16 s on the host. The host's game begins it at the end of a frame of so many seconds, and its word is here at once.
        [Test]
        private static void WhatBeginsLateInALongFrameOfTheHostEndsTogether()
        {
            const float Lasts = 8f, Rest = 0.01f; // Rest: of that frame, after it began
            foreach (float frame in new[] { 0.12f, 0.195f, 0.3f, 1.5f })
            {
                float counted = Math.Min(frame, CountedSec), lost = LostTime.Of(frame, 1f, counted);
                float host = Lasts - counted - LostTime.Since(0f, Rest, counted), guest = Lasts - Rest; // as the next frame begins
                Near(guest, host, $"a frame of {frame} s");
                T.Check(LostTime.Longer(Rest, lost) <= Rest, "and the guest, who hears that the host's stood still, sets back no more than it has run");
                Near(0f, LostTime.Since(0f, frame, counted), "one that began as the frame did");
            }
        }

        // stood-clocks 2026-12-30_06-19-09: 7.17 s on the host, 7.52 s here. The mod looks after the game's own work of a frame, and reads the words after that. A clock may begin in any
        // of these places, before or after the standstill in its frame, and long frames may follow one another. It has to run as long as a watch says.
        [Test]
        private static void AClockIsRightWhereverInAFrameItBegins()
        {
            const float Work = 0.002f;
            foreach (bool guest in new[] { false, true })
                foreach (float after in new[] { 0.017f, 0.2f, 0.3f }) // the frame after the long one
                    foreach (float stall in new[] { 0.017f, 0.15f, 0.3f, 1.5f })
                        foreach (bool beforeTheLook in new[] { true, false })
                        {
                            var fresh = new NewOnes<string>();
                            float began = beforeTheLook ? stall : stall + Work, real = 0f, game = 0f, moved = 0f, last = 0.017f; // the standstill comes first in its frame, at 0 of the game's time
                            foreach (float frame in new[] { stall + 2f * Work, after, 0.017f, 0.017f })
                            {
                                if (real == 0f && beforeTheLook) fresh.Add("clock");
                                Look(real == 0f ? stall + Work : real + Work, last);
                                if (real == 0f && !beforeTheLook) fresh.Add("clock");
                                real += frame;
                                last = frame;
                                game += Math.Min(frame, CountedSec);
                            }
                            Look(real + Work, last);
                            T.Check(Math.Abs(real - began - (game + moved)) < 0.03f, $"{(guest ? "guest" : "host")}, stood {stall}, then {after}, {(beforeTheLook ? "before" : "after")} the look: ran {game + moved}, not {real - began}");

                            void Look(float now, float frame)
                            {
                                float counted = Math.Min(frame, CountedSec), lost = guest ? LostTime.Of(frame, 1f, counted) : 0f;
                                if (now > began && frame >= LostTime.LeastSec && fresh.Has("clock")) moved += LostTime.Since(lost, now - began, game, moved);
                                fresh.Looked();
                            }
                        }
        }

        // tap-edge-versus 2026-12-29_23-43-02, 156.6 s. The cast should have ended at some time in the host's long frame, and there ends after it. The guest presses the moment its own is ready.
        [Test]
        private static void ALongFrameOfTheHostLosesNoPressOfAGuest()
        {
            const float Rests = 0.6f, Waits = PressQueue.ColdMs / 1000f;
            foreach (float frame in new[] { 0.017f, 0.05f, 0.09f, 0.12f, 0.195f, 0.3f })
                foreach (float due in new[] { 0f, 0.5f, 1f }) // of the frame
                {
                    float host = frame + Rests - LostTime.SoonerFor(frame), guest = due * frame + Rests;
                    T.Check(host - guest <= Waits, $"a frame of {frame} s, due at {due}: the host's is ready {host - guest:F3} s later");
                }
            Near(0f, LostTime.SoonerFor(0.034f), "an ordinary picture changes nothing");
        }

        // Whose game stands still from Still on for Lost: the host's, the guest's own or a friend's. The guest casts, and the cooldown begins some time into the cast, on each screen by
        // its own clock. On the guest's screen it has to be over when it is on the host.
        [Test]
        private static void EveryCooldownEndsWithTheHostsWhoeverStoodStill()
        {
            const float Still = 10f, Lost = 1.2f, Back = Still + Lost, Rest = 8f;
            float After(float from, float sec, bool stood) =>
                !stood ? from + sec : from >= Still && from < Back ? Back + sec : from < Still && from + sec > Still ? from + sec + Lost : from + sec;
            foreach (string whose in new[] { "host", "own", "friend" })
                foreach (float cast in new[] { 1f, 5f, 9f, 9.7f, 9.95f, 10.1f, 10.6f, 11.15f, 11.5f })
                    foreach (float into in new[] { 0f, 0.1f, 0.5f, 1f, 1.5f, 3f })
                    {
                        bool own = whose == "own", hosts = whose == "host";
                        if (own && cast >= Still && cast < Back) continue; // nobody casts there meanwhile
                        float there = After(After(cast, into, hosts), Rest, hosts);
                        float begins = After(cast, into, own), here = After(begins, Rest, own);
                        if (whose != "friend" && cast < Back && here > Back)
                            here -= LostTime.OfACooldown(hosts, Lost, Back - cast, begins < Back ? Back - begins : (float?)null, false);
                        if (hosts && here <= Back) here = there; // over here before the host's news: that says how long it rests yet, and it begins anew (ArcanaRest)
                        if (there > Back) Near(there, here, $"{whose}, cast at {cast}, its cooldown {into} s into it");
                    }
        }

        [Test]
        private static void ACooldownThatBeginsAsItsPlayerLetsGo()
        {
            Near(0f, LostTime.OfACooldown(true, 1.2f, 3f, null, true), "still held, the host's");
            Near(0f, LostTime.OfACooldown(false, 1.2f, 3f, null, true), "still held, the own");
            Near(-0.4f, LostTime.OfACooldown(true, 1.2f, 3f, 0.4f, true), "let go while the host's game stood still");
            Near(-0.4f, LostTime.OfACooldown(true, 1.2f, null, 0.4f, false), "no cast is known of it");
            Near(1.2f, LostTime.OfACooldown(false, 1.2f, 3f, 0.4f, true), "let go before the own game stood still");
        }

        // stood-clocks 2026-12-29_05-13-11 and 05-37-29.
        [Test]
        private static void WhatTheHostSaysOfACooldownCountsForThatCastOnly()
        {
            T.Equal(LostTime.Told.Counts, LostTime.WhatTheHostSays(true, false, false, 5.2f, 3.9f), "seekers: the cooldown began here by the host's word and was set back by its standstill as well");
            T.Equal(LostTime.Told.Counts, LostTime.WhatTheHostSays(true, false, false, 4.7f, 5f), "the host's cast lost more, in the long frame");
            T.Equal(LostTime.Told.OnceItBegins, LostTime.WhatTheHostSays(true, true, true, 0f, 5f), "the host's cast is over, and here it goes on");
            T.Equal(LostTime.Told.NotMet, LostTime.WhatTheHostSays(false, true, true, 0f, 0.2f), "cast anew here, which the host has not met: the number is the last cast's");
            T.Equal(LostTime.Told.NotMet, LostTime.WhatTheHostSays(false, false, false, 5f, 0.2f), "the same, and its cooldown runs from the beginning");
            T.Equal(LostTime.Told.Counts, LostTime.WhatTheHostSays(false, false, true, 0f, 3f), "a new wizard, for one that comes back");
            T.Equal(LostTime.Told.Counts, LostTime.WhatTheHostSays(false, false, false, 1f, 3f), "the host's rests for longer");
        }

        // stood-clocks 2026-12-29_14-47-59: the host said 3.3 s, and the guest showed the whole 4.23. Frame by frame as in the game: the mod pays what is owed, then it hears the
        // word, and after that the game begins the cooldown, if the thing has been gone since the beginning of that frame.
        [Test]
        private static void TheWordMayComeInAnyFrame()
        {
            const int GoneAt = 5;
            const float Whole = 4.3f, HostsEnd = 3.4f, Frame = 0.016f;
            for (int word = 0; word < 12; word++)
            {
                int clock = 0, clocks = 0, said = 0;
                float end = 0f, until = 0f;
                bool owed = false;
                for (int frame = 0; frame < 30; frame++)
                {
                    float now = frame * Frame;
                    if (owed && LostTime.TakesOff(clock != 0, clock, said, end - now, HostsEnd - now, 0f) is float off)
                    {
                        end -= off;
                        owed = false;
                    }
                    if (owed && said != 0 && now > until) owed = false;
                    if (frame == word)
                    {
                        bool ready = clock == 0;
                        var told = LostTime.WhatTheHostSays(true, ready && frame < GoneAt, ready, ready ? 0f : end - now, HostsEnd - now);
                        T.Check(told != LostTime.Told.NotMet, $"word in frame {word}: it is about this cast");
                        said = 0;
                        if (told == LostTime.Told.Counts)
                        {
                            clock = ++clocks;
                            end = HostsEnd;
                            said = clock;
                            until = now + 0.2f;
                        }
                        owed = ready;
                    }
                    if (frame == GoneAt)
                    {
                        clock = ++clocks;
                        end = now + Whole;
                    }
                }
                Near(HostsEnd, end, $"word in frame {word}, gone in frame {GoneAt}");
            }
        }

        [Test]
        private static void WhatIsOwedIsTakenOffTheGamesOwnClock()
        {
            T.Check(LostTime.TakesOff(false, 7, 0, 0f, 3f, 0f) == null, "it has not begun");
            T.Check(LostTime.TakesOff(true, 7, 7, 3f, 3f, 0f) == null, "that is the one which the host's word began");
            Near(1.2f, LostTime.TakesOff(true, 7, 0, 4.2f, null, 1.2f) ?? -1f, "the host said nothing");
            Near(4.2f, LostTime.TakesOff(true, 8, 7, 4.2f, -0.5f, 0f) ?? -1f, "on the host it is ready again");
        }

        [Test]
        private static void AStandstillOfAGuestShowsInItsInputs()
        {
            T.Check(LostTime.GuestsGameStood(1500, 1), "one frame of 1.5 s");
            T.Check(!LostTime.GuestsGameStood(1500, 90), "a line that lost them all for so long");
            T.Check(!LostTime.GuestsGameStood(330, 1), "the engine counts all of that");
            var queue = new PressQueue();
            ushort seq = 0;
            int now = 1000;
            for (int i = 0; i < 20; i++) queue.Heard(now += 16, ++seq);
            T.Check(!queue.TakeStood(), "it runs");
            queue.Heard(now += 1500, ++seq);
            queue.Heard(now += 16, ++seq);
            T.Check(queue.TakeStood(), "it goes on");
            T.Check(!queue.TakeStood(), "said once");
        }

        [Test]
        private static void AClockWaitsForTheHostsNoLongerThanItRan()
        {
            Near(1.2f, LostTime.Longer(3f, 1.2f), "begun before the host stood still");
            Near(0.4f, LostTime.Longer(0.4f, 1.2f), "begun meanwhile: the host begins it now");
            Near(0f, LostTime.Longer(-0.1f, 1.2f), "just begun");
        }

        [Test]
        private static void ABurnLeavesOutTheTicksThatItMissed()
        {
            foreach (var (lost, left, missed, next) in new[] { (0.2f, 5, 0, 0.1f), (0.5f, 5, 1, 0.3f), (1.2f, 5, 2, 0.1f), (1.2f, 1, 1, 0f), (1.2f, 0, 0, 0f), (9f, 5, 5, 0f) })
            {
                float until = 0.3f;
                T.Equal(missed, LostTime.MissedTicks(lost, 0.5f, left, ref until), $"{lost} s, {left} left");
                Near(next, until, $"{lost} s, {left} left, until the next");
            }
            float never = 0.3f;
            T.Equal(0, LostTime.MissedTicks(1f, 0f, 3, ref never), "one without a beat");
        }

        [Test]
        private static void AfterALoadOnlyTheDifferenceToTheHostCounts()
        {
            // The host is in first, this one after it, and between them a frame more of this game.
            var clocks = new LoadClocks();
            clocks.Begin();
            clocks.Add(2f);
            clocks.HostGoesIn(1, 1.5f);
            Near(0f, clocks.Behind(), "not in yet: a buff would end for what only this game lost");
            clocks.Add(0.5f);
            clocks.GoesIn(1);
            Near(1f, clocks.Behind(), "2.5 s here, 1.5 s there");
            clocks.HostGoesIn(1, 1.5f);
            Near(0f, clocks.Behind(), "the host says it more than once");

            // The other way round, and the host's computer was the slower one.
            clocks.Begin();
            clocks.Add(0.4f);
            clocks.GoesIn(2);
            Near(0f, clocks.Behind(), "the host has not said it");
            clocks.HostGoesIn(1, 1.5f);
            Near(0f, clocks.Behind(), "a late word of the load before");
            clocks.HostGoesIn(2, 3f);
            Near(-2.6f, clocks.Behind(), "back");
        }

        [Test]
        private static void WhoJoinsInTheMiddleHasNothingToMakeUpFor()
        {
            var clocks = new LoadClocks();
            clocks.Begin();
            clocks.Add(4f);
            clocks.GoesIn(0);
            Near(0f, clocks.Behind(), "a load that nobody announced");
            // On the way back to the title screen the newest number is still the one of the last level.
            clocks.HostGoesIn(1, 1f);
            clocks.GoesIn(1);
            Near(3f, clocks.Behind(), "the next one counts");
            clocks.Begin();
            clocks.Add(4f);
            clocks.GoesIn(1);
            Near(0f, clocks.Behind(), "the same number again");
        }
    }
}
