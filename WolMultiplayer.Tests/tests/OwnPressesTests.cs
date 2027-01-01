// The guest's own wizard must end up with the casts of the host's, although every stun begins and ends
// later on the guest's screen.
using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class OwnPressesTests
    {
        private sealed class Result
        {
            public readonly List<int> Host = new List<int>(), Guest = new List<int>(); // presses that worked
            public readonly List<int> Paid = new List<int>(); // cast on the host only, which was hit out of it
            public int GivenBack, Repeated;
            public int LatestAfterStun; // frames from the end of the own stun to a repeated press
        }

        // One input a frame. The way to the host takes `there` frames and back `back`; news that `lost`
        // names never arrives. stuns: begin and end on the host.
        private static Result Play(int there, int back, int[][] stuns, int[] presses, Func<int, bool> lost, int first = 1000)
        {
            bool OnHost(int frame) => Array.Exists(stuns, s => frame >= s[0] && frame < s[1]);
            bool OnGuest(int frame) => OnHost(frame - back);

            var result = new Result();
            var host = new StunnedInput();
            var heard = new Dictionary<int, KeyValuePair<ushort, uint>>();
            var news = new StunnedInput();
            var own = new OwnPresses();
            bool freed = false;
            for (int frame = 0; frame < 400; frame++)
            {
                // Host: meets the input sent `there` frames ago.
                if (frame >= there)
                {
                    host.Record((ushort)(first + frame - there), OnHost(frame));
                    if (Array.IndexOf(presses, frame - there) >= 0 && !OnHost(frame)) result.Host.Add(frame - there);
                }
                if (!lost(frame)) heard[frame + back] = new KeyValuePair<ushort, uint>(host.Newest, host.Stunned);

                // Guest: the wizard sees its buttons, then the news is applied, as in the game.
                if (!OnGuest(frame)) freed = false;
                bool stunned = OnGuest(frame) && !freed;
                if (Array.IndexOf(presses, frame) >= 0)
                {
                    own.Add(new OwnPresses.Press { Seq = (ushort)(first + frame), Skill = frame, Cast = !stunned, At = frame, ReleasedAt = frame + 1 });
                    if (!stunned) result.Guest.Add(frame);
                }
                own.FrameOver(frame);
                if (Array.Exists(stuns, s => s[0] + back == frame)) { news.Hit((ushort)(first + frame - back - there - 1)); freed = false; }
                if (frame >= back && heard.TryGetValue(frame, out var latest) && frame >= there + back) news.Hear(latest.Key, latest.Value);
                while (true)
                {
                    stunned = OnGuest(frame) && !freed;
                    var step = own.Next(news, (ushort)(first + frame), stunned, frame, out var press);
                    if (step == OwnPresses.Step.None) break;
                    if (step == OwnPresses.Step.GiveBack)
                    {
                        T.Check(result.Guest.Remove(press.Skill), "only a cast is given back");
                        result.GivenBack++;
                        continue;
                    }
                    if (step == OwnPresses.Step.Pay)
                    {
                        int met = press.Skill + there;
                        T.Check(!OnHost(met) && Array.Exists(stuns, s => s[0] > met && s[0] + back <= frame && frame < s[1] + back), "a blow after the cast, still shown");
                        result.Paid.Add(press.Skill);
                        continue;
                    }
                    if (step == OwnPresses.Step.EndStunAndRepeat) freed = true;
                    T.Check(own.IsDown(press.Skill) && own.IsHeld(press.Skill), "the wizard sees the button");
                    result.Guest.Add(press.Skill);
                    own.RepeatWorked();
                    result.Repeated++;
                    foreach (var stun in stuns)
                        if (press.Skill < stun[1] + back) { result.LatestAfterStun = Math.Max(result.LatestAfterStun, frame - stun[1] - back); break; }
                }
            }
            result.Host.Sort();
            result.Guest.Sort();
            return result;
        }

        private static string List(List<int> presses) => string.Join(",", presses.ConvertAll(p => p.ToString()).ToArray());

        // The news of the free moment comes together with the second blow, because the message before it was lost.
        [Test]
        private static void ABlowAfterTheCastKeepsItsStun()
        {
            foreach (int way in new[] { 1, 3, 6 })
            {
                var stuns = new[] { new[] { 100, 118 }, new[] { 119, 136 } };
                int press = 118 - way; // met in the one free frame
                var result = Play(way, way, stuns, new[] { press }, frame => frame == 118);
                T.Equal(List(new List<int> { press }), List(result.Host), "cast on the host");
                T.Equal(List(result.Host), List(result.Paid), $"{way} frames each way: only its cooldown begins");
                T.Equal(0, result.Repeated, "the stun goes on");
                result = Play(way, way, stuns, new[] { 136 + way }, frame => frame == 118);
                T.Equal(0, result.Paid.Count, "a press after the last stun");
                T.Equal(List(result.Host), List(result.Guest), "works on both");
            }
        }

        private static readonly int[][] OneStun = { new[] { 100, 118 } };
        private static bool Never(int frame) => false;

        // 1, 3, 6 and 12 frames each way: up to 400 ms there and back.
        [Test]
        private static void EveryPressAroundAStunEndsAsOnTheHost()
        {
            foreach (int way in new[] { 1, 3, 6, 12 })
                foreach (int first in new[] { 1000, 65430 }) // the number wraps
                    for (int press = 80; press < 150; press++)
                    {
                        var result = Play(way, way, OneStun, new[] { press }, Never, first);
                        T.Equal(List(result.Host), List(result.Guest), $"{way} frames each way, pressed at {press}");
                        T.Check(result.GivenBack + result.Repeated <= 1, "never twice");
                        T.Equal(0, result.Paid.Count, "no second blow");
                    }
        }

        [Test]
        private static void AStunnedPressIsRepeatedWhenTheOwnStunEnds()
        {
            foreach (int way in new[] { 1, 3, 6 })
            {
                var result = Play(way, way, OneStun, new[] { 118 }, Never); // stunned here, free there on arrival
                T.Equal(1, result.Repeated, $"{way} frames each way");
                T.Check(result.LatestAfterStun <= 1, $"{result.LatestAfterStun} frames after the own stun");
            }
        }

        [Test]
        private static void ACastThatTheHostNeverSawIsGivenBack()
        {
            var result = Play(6, 6, OneStun, new[] { 98 }, Never); // before the hit here, in the stun there
            T.Equal(1, result.GivenBack, "given back");
            T.Equal("", List(result.Guest), "nothing is left of it");
        }

        // Repeated because the host's wizard was free, but the next hit is there before the press.
        [Test]
        private static void ARepeatedPressCanStillBeGivenBack()
        {
            var result = Play(6, 6, new[] { new[] { 58, 75 }, new[] { 85, 101 } }, new[] { 80 }, Never);
            T.Equal(1, result.Repeated, "repeated");
            T.Equal(1, result.GivenBack, "given back");
            T.Equal("", List(result.Host) + List(result.Guest), "no cast on either side");
        }

        // Known limit: two presses within a round trip, the first in the last moment of the own stun, the
        // second after it. The second has been cast here before the host's answer to the first; the first
        // does not follow it, that would be one cast too many.
        [Test]
        private static void AnOlderPressNeverComesAfterANewerCast()
        {
            var result = Play(6, 6, OneStun, new[] { 117, 125 }, Never);
            T.Equal("117,125", List(result.Guest), "the second a frame after it");
            result = Play(6, 6, new[] { new[] { 85, 101 } }, new[] { 100, 107 }, Never);
            T.Equal("107", List(result.Guest), "the second in the very frame in which the own stun ends");
        }

        // A whole fight, with stuns in a row and lost news. The presses are further apart than a round trip.
        [Test]
        private static void AWholeFightAgrees()
        {
            var random = new Random(7);
            for (int fight = 0; fight < 300; fight++)
            {
                var stuns = new List<int[]>();
                for (int at = 40 + random.Next(20); at < 300; at += 25 + random.Next(40)) stuns.Add(new[] { at, at + 12 + random.Next(10) });
                var presses = new List<int>();
                for (int at = 20; at < 320; at += 14 + random.Next(12)) presses.Add(at);
                int way = 1 + random.Next(6);
                var losses = new Random(fight);
                var missing = new HashSet<int>();
                for (int frame = 0; frame < 330; frame++) if (losses.Next(20) == 0) missing.Add(frame);
                var result = Play(way, way, stuns.ToArray(), presses.ToArray(), missing.Contains);
                result.Guest.AddRange(result.Paid);
                result.Guest.Sort();
                T.Equal(List(result.Host), List(result.Guest), $"fight {fight}, {way} frames each way");
            }
        }

        // Tapped during the stun, long released when it is repeated: the release must follow, or a held spell
        // would never end and a basic arcana could not be used again.
        [Test]
        private static void TheReleaseFollowsAtTheSameDistance()
        {
            var news = new StunnedInput();
            news.Hear(10, 0);
            news.Hit(10);
            var own = new OwnPresses();
            own.Add(new OwnPresses.Press { Seq = 12, Skill = 2, At = 1f });
            own.Released(2, 1.1f);
            T.Equal(OwnPresses.Step.None, own.Next(news, 12, true, 1.1f, out _), "the host has not said yet");
            news.Hear(12, 2); // 11 met a stun, 12 did not
            T.Equal(OwnPresses.Step.EndStunAndRepeat, own.Next(news, 13, true, 1.2f, out _), "free there");
            T.Check(own.IsDown(2) && own.IsHeld(2) && !own.IsUp(2) && !own.IsDown(1), "down");
            own.FrameOver(1.25f);
            T.Check(!own.IsDown(2) && own.IsHeld(2) && !own.IsUp(2), "held");
            own.FrameOver(1.31f);
            T.Check(!own.IsHeld(2) && own.IsUp(2), "released");
            own.FrameOver(1.33f);
            T.Check(!own.IsHeld(2) && !own.IsUp(2), "over");
        }

        // A press at input 10 that met the last moment of a cooldown here. news: input met and arcana that the host casts.
        private static int RepeatedAt(int skill, int[][] news, Func<int, int> ready, Func<int, bool> stunned, int castAt = -1, int first = 1000)
        {
            var own = new OwnPresses();
            var stuns = new StunnedInput();
            ushort Seq(int n) => (ushort)(first + n);
            for (int frame = 1; frame < 120; frame++)
            {
                if (frame == 10) own.Add(new OwnPresses.Press { Seq = Seq(10), Skill = skill, Cold = true, At = frame / 60f });
                if (frame == castAt) own.Add(new OwnPresses.Press { Seq = Seq(castAt), Skill = 0, Cast = true, At = frame / 60f });
                own.FrameOver(frame / 60f);
                foreach (var one in news)
                {
                    if (one[0] != frame) continue;
                    stuns.Hear(Seq(one[1]), 0);
                    own.HostCasts(Seq(one[1]), one[2], frame / 60f);
                }
                var step = own.Next(stuns, Seq(frame), stunned(frame), frame / 60f, out var press, ready(frame));
                if (step == OwnPresses.Step.None) continue;
                T.Equal(OwnPresses.Step.Repeat, step, "step");
                T.Check(own.IsDown(skill) && own.RepeatedCold && own.RepeatedSeq == Seq(10) && press.Skill == skill, "the same press");
                own.RepeatWorked();
                T.Equal(OwnPresses.Step.None, own.Next(stuns, Seq(frame), false, frame / 60f, out press, ready(frame)), "once");
                return frame;
            }
            return -1;
        }

        [Test]
        private static void APressInTheLastMomentOfACooldownFollowsTheHost()
        {
            int[] N(int frame, int met, int casts) => new[] { frame, met, casts };
            Func<int, int> always = f => 1 << 2;
            Func<int, bool> never = f => false;
            foreach (int first in new[] { 1000, 65530 })
            {
                int At(int[][] news, Func<int, int> ready, Func<int, bool> stunned, int castAt = -1) => RepeatedAt(2, news, ready, stunned, castAt, first);
                var cast = new[] { N(20, 9, -1), N(21, 10, 2), N(22, 11, 2) };
                T.Equal(21, At(cast, always, never), "the host cast");
                T.Equal(25, At(cast, f => f >= 25 ? 1 << 2 : 0, never), "ready a little later here");
                T.Equal(-1, At(cast, f => f >= 50 ? 1 << 2 : 0, never), "much too late");
                T.Equal(-1, At(cast, f => 1 << 1, never), "another arcana is ready");
                T.Equal(-1, At(cast, always, f => f == 15), "hit meanwhile");
                T.Equal(-1, At(cast, always, never, 15), "the player went on with another cast");
                foreach (int other in new[] { 1, 2 })
                {
                    var own = new OwnPresses();
                    own.Add(new OwnPresses.Press { Seq = (ushort)(first + 10), Skill = 2, Cold = true, InCast = true });
                    own.Add(new OwnPresses.Press { Seq = (ushort)(first + 15), Skill = other, Cast = true });
                    own.HostCasts((ushort)(first + 11), 2, 0.3f);
                    T.Equal(other == 1, own.Next(new StunnedInput(), (ushort)(first + 20), false, 0.3f, out var again, 1 << 2) == OwnPresses.Step.Repeat && again.Skill == 2,
                        "pressed during a cast, and the host's wizard cast it although the player went on with another; not the same arcana twice");
                }
                T.Equal(-1, At(new[] { N(20, 9, -1), N(21, 10, -1), N(30, 19, 2) }, always, never), "refused there too");
                T.Equal(-1, At(new[] { N(20, 9, -1), N(21, 10, 1) }, always, never), "another arcana");
                T.Equal(-1, At(new[] { N(20, 9, 2), N(21, 10, 2) }, always, never), "still the cast before");
                T.Equal(22, At(new[] { N(20, 8, 2), N(21, 9, -1), N(22, 10, 2) }, always, never), "through with it there, and the same arcana again");
                T.Equal(24, At(new[] { N(20, 8, -1), N(24, 13, 2) }, always, never), "some news lost");
                T.Equal(-1, At(new int[0][], always, never), "no answer");
                T.Equal(85, At(new[] { N(84, 9, -1), N(85, 10, 2) }, always, never), "however late the answer");
            }
        }

        // The own wizard is still in the middle of a cast when the host's, through with it already, casts another arcana with this press.
        [Test]
        private static void APressDuringAnotherCastFollowsTheHost()
        {
            Func<int, int> freeAt20 = f => f >= 20 ? 1 << 2 : 0;
            Func<int, bool> never = f => false;
            foreach (int first in new[] { 1000, 65530 })
            {
                T.Equal(20, RepeatedAt(2, new[] { new[] { 8, 5, 0 }, new[] { 14, 10, 2 }, new[] { 15, 11, 2 } }, freeAt20, never, 5, first), "the host cast it");
                T.Equal(-1, RepeatedAt(2, new[] { new[] { 8, 5, 0 }, new[] { 14, 10, 0 }, new[] { 18, 14, -1 } }, freeAt20, never, 5, first), "the host was busy too");
            }
        }

        [Test]
        private static void AnArcanaThatWasNotReadyFollowsTheHost()
        {
            const float Long = 9f;
            T.Check(OwnPresses.MetRefusal(true, false, true, 0f, Long), "a dash in a root");
            T.Check(OwnPresses.MetRefusal(true, false, true, 3f, Long), "during its cooldown it is a plain one, so it was the root");
            T.Check(OwnPresses.MetRefusal(true, false, false, 0f, Long), "an arcana whose vortex is still about");
            T.Check(OwnPresses.MetRefusal(true, false, false, 0.2f, 0.1f), "one that is almost ready");
            T.Check(!OwnPresses.MetRefusal(true, false, false, 3f, Long), "one that is not");
            T.Check(!OwnPresses.MetRefusal(true, false, false, 0f, 0.2f), "just cast here: the host's cast is that one");
            T.Check(!OwnPresses.MetRefusal(true, true, true, 0f, Long), "ready: something else took the press, on every screen");
            T.Check(!OwnPresses.MetRefusal(false, false, true, 0f, Long), "in a cast or a slide: other rules");

            // The root ends at frame 20 here. The host dashed with the press, or was rooted too.
            Func<int, int> free = frame => frame < 20 ? 0 : 1 << 1;
            T.Equal(20, RepeatedAt(1, new[] { new[] { 13, 11, 1 } }, free, _ => false), "the host dashed: as soon as the root is over");
            T.Equal(-1, RepeatedAt(1, new[] { new[] { 13, 11, -1 } }, free, _ => false), "the host was rooted too: never");
        }

        // The own wizard's cast could be cut short, but that arcana does not let another one follow yet: the press is tried again, for ColdSec, and only one that met a cast.
        [Test]
        private static void APressDuringAnotherCastIsTriedUntilItWorks()
        {
            foreach (bool inCast in new[] { true, false })
                foreach (int worksAt in new[] { 0, 5, 40 })
                {
                    var own = new OwnPresses();
                    own.Add(new OwnPresses.Press { Seq = 10, Skill = 2, Cold = true, InCast = inCast, At = 1f, ReleasedAt = 1.03f });
                    own.HostCasts(10, 2, 1.05f);
                    int tries = 0, worked = 0;
                    for (int frame = 0; frame < 60; frame++)
                    {
                        float now = 1.05f + frame / 60f;
                        own.FrameOver(now);
                        if (own.Next(new StunnedInput(), 20, false, now, out _, 1 << 2) != OwnPresses.Step.Repeat) continue;
                        tries++;
                        if (frame < worksAt) continue;
                        worked++;
                        own.RepeatWorked();
                        own.Began(2);
                    }
                    T.Equal(worksAt == 0 || inCast && worksAt == 5 ? 1 : 0, worked, $"works from frame {worksAt} on, in a cast: {inCast}");
                    T.Check(tries >= 1 && tries <= (inCast ? 16 : 1), $"{tries} tries");
                }
        }

        // refused-sweep keeps a press back for 54 inputs and then lets the host meet the rest one after the other, as on a slow line.
        [Test]
        private static void ARefusedCastIsGivenBackHoweverLateTheAnswer()
        {
            foreach (int first in new[] { 1000, 65530 })
            {
                T.Equal(0, Play(54, 1, new[] { new[] { 70, 95 } }, new[] { 20 }, f => false, first).Guest.Count, "55 inputs later");
                // Three waits of the host in a row and 200 ms of way: it was forgotten after 60 inputs, and the cast stayed.
                T.Equal(0, Play(60, 1, new[] { new[] { 75, 95 } }, new[] { 20 }, f => false, first).Guest.Count, "61 inputs later");
                T.Equal(0, Play(90, 1, new[] { new[] { 105, 140 } }, new[] { 20 }, f => false, first).Guest.Count, "all the waits of the host's queue, and the way");
            }
        }

        [Test]
        private static void APressAtTheEndOfTheSameArcanaIsKept()
        {
            T.Check(OwnPresses.CanMeet(true, false, 1.57f), "the signature of whirling axes, and the arcana again at its end");
            T.Check(!OwnPresses.CanMeet(true, false, 0.2f), "the host's cast that is heard next would be this one");
            T.Check(!OwnPresses.CanMeet(true, true, 1f), "a basic arcana goes on with its next blow");
            T.Check(OwnPresses.CanMeet(false, true, 0.1f), "another arcana");
        }

        // Met by the host's wizard in another cast that goes on and on: the press is over in the end.
        [Test]
        private static void APressThatIsAnsweredIsForgottenInTheEnd()
        {
            foreach (int castAt in new[] { OwnPresses.Forgotten - 1, OwnPresses.Forgotten + 1 })
            {
                var own = new OwnPresses();
                var stuns = new StunnedInput();
                own.HostCasts(9, 1, 0f);
                own.Add(new OwnPresses.Press { Seq = 10, Skill = 2, Cold = true, InCast = true });
                bool again = false;
                for (int n = 11; n < 200; n++)
                {
                    stuns.Hear((ushort)n, 0);
                    own.HostCasts((ushort)n, n < 10 + castAt ? 1 : 2, n / 60f);
                    again |= own.Next(stuns, (ushort)n, false, n / 60f, out _, 1 << 2) == OwnPresses.Step.Repeat;
                }
                T.Equal(castAt < OwnPresses.Forgotten, again, $"the host's cast begins {castAt} inputs after the press");
            }
        }

        // Pressed in the last moment of another cast: nothing here, and the host's wizard was through with that one when the press came.
        [Test]
        private static void APressInAnotherCastFollowsTheHost()
        {
            OwnPresses Pressed()
            {
                var presses = new OwnPresses();
                presses.Pressed(3);
                presses.Add(new OwnPresses.Press { Skill = 3, Seq = 100, At = 1f, Cold = true });
                return presses;
            }
            var stuns = new StunnedInput();
            stuns.Hear(120, 0);
            OwnPresses.Step Next(OwnPresses presses) => presses.Next(stuns, 120, false, 1.1f, out _, 1 << 3);

            var own = Pressed();
            own.HostCasts(110, 3, 1.1f);
            T.Equal(OwnPresses.Step.Repeat, Next(own), "the host's casts with it");
            own = Pressed();
            own.HostCasts(105, 1, 1.05f);
            own.HostCasts(110, 3, 1.1f);
            T.Equal(OwnPresses.Step.Repeat, Next(own), "it was still in the other one at first");
            own = Pressed();
            own.HostCasts(105, -1, 1.05f);
            own.HostCasts(110, 3, 1.1f);
            T.Equal(OwnPresses.Step.None, Next(own), "it did nothing with it");
            own = Pressed();
            own.Began(3);
            own.HostCasts(110, 3, 1.1f);
            T.Equal(OwnPresses.Step.None, Next(own), "it was still down here at the end of the other cast, and that was the cast");
        }

        // moments-random 2026-12-28_22-25-18, 151.6 s: pressed in the middle of a swing. The own wizard was through with it and cast from the button that was
        // still down; the host's was hit in the last frame of the swing, long after it had met the press.
        [Test]
        private static void ACastFromAHeldButtonThatTheHostNeverCameToIsGivenBack()
        {
            var host = new StunnedInput();
            var news = new StunnedInput();
            var own = new OwnPresses();
            host.Record(100, false);
            host.Record(110, false);
            news.Hear(host.Newest, host.Stunned);
            own.Began(3, 100, 1f);
            T.Equal(OwnPresses.Step.None, own.Next(news, 112, false, 1f, out _), "nothing is known yet");
            host.BeganNothing(100); // the blow
            host.Record(112, true);
            news.Hear(host.Newest, host.Stunned);
            T.Equal(OwnPresses.Step.GiveBack, own.Next(news, 114, true, 1.03f, out var press), "it never cast it");
            T.Check(press.Skill == 3 && press.Seq == 100, "that press");
            T.Equal(OwnPresses.Step.None, own.Next(news, 115, true, 1.05f, out _), "once");
        }

        [Test]
        private static void ACastFromAHeldButtonThatTheHostMakesTooStays()
        {
            var host = new StunnedInput();
            var news = new StunnedInput();
            var own = new OwnPresses();
            own.Began(3, 100, 1f);
            for (ushort seq = 100; seq < 160; seq++)
            {
                host.Record(seq, false);
                news.Hear(host.Newest, host.Stunned);
                T.Equal(OwnPresses.Step.None, own.Next(news, seq, false, 1f, out _), "kept at input " + seq);
            }
            host.BeganNothing(100);
            T.Equal(0, (int)host.Stunned, "too long ago to be told");
            host.BeganNothing(161);
            T.Equal(0, (int)host.Stunned, "not met yet: Record says it");
        }

        [Test]
        private static void ASecondDashInTheSlideIsKept()
        {
            foreach (var (what, dash, since, itself) in new[] { ("61.1 s", true, 0.46f, false), ("in the dash", true, 0.2f, true), ("just after it", true, 0.3f, true), ("another arcana", false, 0.46f, true),
                ("another arcana, later", false, 0.6f, false) })
                T.Equal(itself, OwnPresses.IsThatCast(dash, since), what);
        }

        // 60 inputs a second: after 18 minutes the numbers start over, and one from more than 9 minutes ago looks like a later one.
        [Test]
        private static void APressOfTenMinutesAgoIsNotTheNextOne()
        {
            foreach (int press in new[] { 100, 40000, 65500 })
            {
                ushort At(int inputs) => unchecked((ushort)(press + inputs));
                foreach (int minutes in new[] { 1, 8, 10, 14, 17 })
                    T.Equal((ushort)0, OwnPresses.FirstAfter(At(0), At(20), new[] { At(-60 * 60 * minutes), (ushort)0, At(0) }), $"{minutes} minutes ago, press {press}");
                T.Equal(At(5), OwnPresses.FirstAfter(At(0), At(20), new[] { At(12), At(-36000), At(5), At(-3) }), "the first of two after it");
                T.Equal(At(20), OwnPresses.FirstAfter(At(0), At(20), new[] { At(20) }), "one of this very input");
            }
        }

        // moments-random-fight 2026-12-30_09-21-49, slot 2 (s): its stun ends on the host at 56.565 and on its own screen at 56.582. Earth Dash (button 1) is input 2363, in the stun
        // here; Tele Strike (button 4) is input 2365, at 56.607. The host's wizard dashes at 56.637. Before, the own one struck at 56.607 and never dashed.
        private const int DashButton = 1, StrikeButton = 4;
        private const float DashAt = 56.574f, StrikeAt = 56.607f, HostDashes = 56.637f;

        private static OwnPresses TwoButtons(StunnedInput news)
        {
            var own = new OwnPresses();
            news.Hear(2350, 0);
            news.Hit(2345); // the newest news is from before its end: the wizard there was stunned at input 2350
            news.Hear(2358, 0x1ff);
            own.Add(new OwnPresses.Press { Seq = 2363, Skill = DashButton, At = DashAt });
            T.Check(own.Next(news, 2363, false, DashAt + 0.01f, out _) == OwnPresses.Step.None, "nobody knows yet whether the host's wizard dashes");
            return own;
        }

        private static void Strikes(OwnPresses own, StunnedInput news)
        {
            T.Check(own.MustWait(StrikeButton, news, false, StrikeAt), "the strike waits for the word about the dash");
            own.Add(new OwnPresses.Press { Seq = 2365, Skill = StrikeButton, At = StrikeAt, Waits = true });
            T.Check(own.Hides(StrikeButton) && !own.Hides(DashButton), "and the wizard does not feel its button");
            T.Check(own.Next(news, 2365, false, StrikeAt + 0.01f, out _) == OwnPresses.Step.None && own.Hides(StrikeButton), "until something is known");
        }

        [Test]
        private static void TwoButtonsAroundTheEndOfAStunFollowEachOtherAsOnTheHost()
        {
            var news = new StunnedInput();
            var own = TwoButtons(news);
            Strikes(own, news);
            float now = HostDashes + 0.017f;
            news.Hear(2363, 0x3e0); // stunned up to input 2358, free at the dash
            T.Check(own.Next(news, 2366, false, now, out var first) == OwnPresses.Step.Repeat && first.Seq == 2363 && own.Repeating == DashButton, "the dash comes first, as on the host");
            own.RepeatWorked();
            own.FrameOver(now);
            T.Check(own.Next(news, 2367, false, now + 0.017f, out _) == OwnPresses.Step.None && own.Hides(StrikeButton), "the strike has no answer yet");
            news.Hear(2365, 0xf80);
            now = StrikeAt + (now - DashAt) + 0.001f; // at the player's own pace
            T.Check(own.Next(news, 2370, false, now, out var second) == OwnPresses.Step.Repeat && second.Seq == 2365, "then the strike");
            T.Check(!own.Hides(StrikeButton) && own.IsDown(StrikeButton), "its button is felt from here on");
            // It meets the dash: kept as any press in a cast, and gone once the host's wizard stands without it.
            own.RepeatMetCast();
            own.FrameOver(now);
            own.HostCasts(2366, StrikeButton, now);
            T.Check(own.Next(news, 2371, false, now + 0.02f, out second, 1 << StrikeButton) == OwnPresses.Step.Repeat && second.Seq == 2365, "the strike follows as the host's wizard strikes");
        }

        [Test]
        private static void TheSecondButtonWorksAtOnceIfTheHostRefusedTheFirst()
        {
            var news = new StunnedInput();
            var own = TwoButtons(news);
            Strikes(own, news);
            news.Hear(2365, 0x3fc); // stunned up to the dash and the input after it
            T.Check(own.Next(news, 2368, false, StrikeAt + 0.05f, out var press) == OwnPresses.Step.Repeat && press.Seq == 2365, "the dash came to nothing, and the strike works");
        }

        [Test]
        private static void TheSecondButtonDoesNotWaitForEver()
        {
            var news = new StunnedInput();
            var own = TwoButtons(news);
            Strikes(own, news);
            T.Check(own.Next(news, 2390, false, StrikeAt + OwnPresses.WaitSec - 0.02f, out _) == OwnPresses.Step.None, "it still waits");
            T.Check(own.Next(news, 2400, false, StrikeAt + OwnPresses.WaitSec + 0.01f, out var press) == OwnPresses.Step.Repeat && press.Seq == 2365, "no word comes: the strike works");
            T.Check(!own.Hides(StrikeButton), "and the button is felt again");
        }

        [Test]
        private static void OnlyAnotherButtonBehindAnUnansweredOneWaits()
        {
            var news = new StunnedInput();
            var own = TwoButtons(news);
            T.Check(!own.MustWait(DashButton, news, false, StrikeAt), "the same button again is the same cast");
            T.Check(!own.MustWait(StrikeButton, news, false, DashAt + OwnPresses.WaitSec + 0.01f), "nor behind one that nobody answers any more");
            news.Hear(2363, 0x3f);
            T.Check(!own.MustWait(StrikeButton, news, false, StrikeAt), "nor behind one that the host has answered");
            news = new StunnedInput();
            own = TwoButtons(news);
            news.Hear(2365, 0xfe0); // free at the dash
            T.Check(own.Next(news, 2370, false, StrikeAt, out _) == OwnPresses.Step.Repeat && own.Repeating == DashButton, "which is down again in the next frame");
            T.Check(own.MustWait(StrikeButton, news, false, StrikeAt), "but behind it in that frame, or both are down at once");
            T.Check(!own.MustWait(DashButton, news, false, StrikeAt), "not the same one");
            T.Check(!own.MustWait(StrikeButton, news, false, StrikeAt, 0) && own.MustWait(StrikeButton, news, false, StrikeAt, 1 << DashButton), "the signature only behind one in the air");
            T.Check(!new OwnPresses().MustWait(StrikeButton, news, false, StrikeAt), "nor with nothing before it");
            own.Clear();
            T.Check(!own.Hides(StrikeButton), "nothing is hidden after a session");
        }

        // stun-edge 2026-12-30_19-21-31, 56.9 s: the dash came 150 ms late, and the ball pressed behind it counts only if its button is still down as the dash is over.
        // It is held for as long as the player held it, from the moment on in which the wizard felt it.
        [Test]
        private static void TheSecondButtonIsHeldForAsLongAsThePlayerHeldIt()
        {
            const float frame = 1f / 60f;
            foreach (var (what, held, ends, castsAt, stunAt, again) in new[]
            {
                ("held on", 0.5f, 0.5f, 9f, 9f, false), ("a tap that was over before", 0.03f, 0.03f, 9f, 9f, false), ("a tap that ends after it", 0.1f, 0.1f, 9f, 9f, false),
                ("its cast begins in the rest", 0.5f, 0.43f, 0.43f, 9f, false), ("its cast begins before the button is up", 0.5f, 0.4f, 0.2f, 9f, false),
                ("a stun in the rest", 0.5f, 0.45f, 9f, 0.45f, false), ("pressed again in the rest", 0.5f, 0.42f, 9f, 9f, true)
            })
            {
                var news = new StunnedInput();
                var own = TwoButtons(news);
                Strikes(own, news);
                news.Hear(2365, 0xfe0); // free at the dash and at the strike
                float felt = 0f, up = 0f, let = StrikeAt + held;
                bool released = false, cast = false;
                for (float now = StrikeAt + frame; now < StrikeAt + 1.2f; now += frame)
                {
                    if (!released && now >= let)
                    {
                        released = true;
                        own.Released(StrikeButton, now);
                    }
                    if (again && felt > 0f && now >= felt + 0.42f)
                    {
                        own.Pressed(StrikeButton);
                        up = now;
                        T.Check(!own.IsHeld(StrikeButton), what + ": the real button counts");
                        break;
                    }
                    bool stunned = felt > 0f && now >= felt + stunAt;
                    // The host's news comes 60 ms after the strike.
                    // As the game asks: again and again, until there is nothing to do in this frame.
                    var step = OwnPresses.Step.None;
                    OwnPresses.Press press = default;
                    if (now >= StrikeAt + 0.06f)
                        for (var next = own.Next(news, 2370, stunned, now, out var one); next != OwnPresses.Step.None; next = own.Next(news, 2370, stunned, now, out one)) (step, press) = (next, one);
                    if (step == OwnPresses.Step.Repeat)
                    {
                        if (press.Skill == DashButton) own.RepeatWorked();
                        else
                        {
                            felt = now;
                            own.RepeatMetCast();
                        }
                    }
                    if (felt > 0f && !cast && now >= felt + castsAt)
                    {
                        cast = true;
                        own.Began(StrikeButton);
                    }
                    bool down = !released || own.IsHeld(StrikeButton);
                    own.FrameOver(now);
                    if (felt > 0f && !down)
                    {
                        up = now;
                        break;
                    }
                }
                T.Check(felt > StrikeAt + 0.05f, what + ": the wizard feels it late");
                T.Check(up > 0f && Math.Abs(up - felt - ends) < 2.6f * frame, $"{what}: held for {up - felt:F3} s, {ends} expected");
            }
        }
    }
}
