// Network/TimeOffs.cs
using System.Collections.Generic;
using WolMultiplayer.Network;
using Step = WolMultiplayer.Network.TimeOffs.Step;

namespace WolMultiplayer.Tests
{
    internal static class TimeOffsTests
    {
        private const int None = TimeOffs.None;

        private static void Is(Step expected, int onHost, int here, int now, string what, bool oneClock = false) =>
            T.Equal(expected.ToString(), TimeOffs.Next(onHost, here, now, oneClock).ToString(), what);

        // The round trip told it before: at 120 pictures a second a cast some pictures after the help was old enough to count.
        [Test]
        private static void OneBegunAfterTheHostsHelpKeepsItsCooldown()
        {
            Is(Step.Nothing, None, None, 5, "it did not run on the host");
            Is(Step.Wait, 4, None, 5, "the host's was of the cast before, which is over here");
        }

        [Test]
        private static void WhatTheHostShortenedIsShortenedOnce()
        {
            Is(Step.Take, 5, None, 5, "by the word");
            Is(Step.Nothing, 5, 5, 5, "by the own touch already");
            Is(Step.Nothing, 5, 5, None, "by the own touch, and it is over");
            Is(Step.Nothing, 5, 5, 6, "by the own touch, and the next cast rests by now");
        }

        [Test]
        private static void WhatOnlyTheOwnTouchShortenedIsGivenBack()
        {
            Is(Step.GiveBack, None, 5, 5, "it did not run on the host");
            Is(Step.Nothing, None, 5, 6, "the next cast rests by now: nothing was taken from that one");
            Is(Step.Nothing, None, 5, None, "it is over");
            Is(Step.GiveBack | Step.Wait, 6, 5, 5, "a copy that runs behind: the host's was of the next cast");
            Is(Step.Take, 6, 5, 6, "and that one rests here by now");
        }

        [Test]
        private static void WithChargesOrWithoutANumberWhatRunsIsTheHosts()
        {
            Is(Step.Take, 4, None, 5, "one clock for all charges", true);
            Is(Step.Nothing, 4, 5, 5, "one clock, shortened already", true);
            Is(Step.Take, 0, None, 5, "the host does not know the cast");
            Is(Step.Take, 5, None, 0, "this screen does not: it joined after that");
        }

        [Test]
        private static void OneThatIsYetToBeginIsPaidOnceAndNotForever()
        {
            var owed = new TimeOffs();
            var paid = new List<int>();
            bool begun = false;
            owed.Wait(new TimeOffs.Owed { Skill = 2, Cast = 5, Sec = 2f, Until = 1f });
            owed.Tick(0.1f, _ => begun, one => paid.Add(one.Skill));
            T.Equal(0, paid.Count, "not begun yet");
            begun = true;
            owed.Tick(0.2f, _ => begun, one => paid.Add(one.Skill));
            owed.Tick(0.3f, _ => begun, one => paid.Add(one.Skill));
            T.Equal("2", string.Join(" ", paid), "once");
            owed.Wait(new TimeOffs.Owed { Skill = 3, Cast = 5, Sec = 2f, Until = 1f });
            owed.Tick(1f, _ => begun, one => paid.Add(one.Skill));
            T.Equal(1, paid.Count, "too late");
            T.Equal(0, owed.Count, "forgotten");
        }
    }
}
