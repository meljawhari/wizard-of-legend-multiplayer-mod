// Network/WashedOff.cs: a status that a cast washed off a guest's wizard, when the host's wizard never made that cast
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WashedOffTests
    {
        private const int Fire = 0, Water = 1, Air = 2, Lightning = 3, Earth = 4, Neutral = 5, Chaos = 6, Ice = 7;

        private static CastId Cast(ushort press, byte number = 1) => new CastId { Skill = 1, Press = press, Number = number };
        private static EnemyStatus Poison(byte ticks = 4, float sec = 0.3f) => new EnemyStatus { Kind = StatusKind.Poison, Ticks = ticks, Sec = sec, RootSec = 0.5f, Runs = true };
        private static EnemyStatus Slow(float sec) => new EnemyStatus { Kind = StatusKind.Slow, Sec = sec, RootSec = 2f, Runs = true };
        private static List<EnemyStatus> Runs(params EnemyStatus[] all) => all.ToList();

        private static string Back(WashedOff off, ushort press, float now) =>
            string.Join(", ", off.NeverWas(cast => cast.Press == press, now).Select(s => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1} {2:F2}", s.Kind, s.Ticks, s.Sec)).ToArray());

        [Test]
        private static void ThePoisonThatARefusedDashWashedOffComesBackWithWhatIsLeft()
        {
            var off = new WashedOff();
            off.Ends(Cast(4174), Air, Runs(Poison()), 10f);
            string back = Back(off, 4174, 10.1f);
            T.Check(back == "Poison 4 0.20", back);
            T.Check(Back(off, 4174, 10.1f) == "", "only once");
            off.Ends(Cast(5), Air, Runs(Poison()), 20f);
            back = Back(off, 5, 21f);
            T.Check(back == "Poison 2 0.30", "a second later two of its hits are over: " + back);
        }

        [Test]
        private static void WhatWouldBeOverByThenStaysAway()
        {
            var off = new WashedOff();
            off.Ends(Cast(5), Air, Runs(Poison(ticks: 1)), 10f);
            T.Check(Back(off, 5, 10.4f) == "", "its last hit would have come");
            off.Ends(Cast(6), Fire, Runs(Slow(0.2f)), 20f);
            T.Check(Back(off, 6, 20.3f) == "", "a slow has no hits, only an end");
            off.Ends(Cast(7), Fire, Runs(Slow(1f)), 30f);
            T.Check(Back(off, 7, 30.25f) == "Slow 0 0.75", "and comes back before that");
        }

        // The host's wizard made one of the two: it is washed off there too.
        [Test]
        private static void ACastThatWasThereKeepsItAway()
        {
            var off = new WashedOff();
            off.Ends(Cast(5), Air, Runs(Poison()), 10f);
            off.Ends(Cast(6), Air, Runs(), 10.1f);
            T.Check(Back(off, 5, 10.2f) == "", "the later one counts");
            T.Check(Back(off, 6, 10.2f) == "Poison 4 0.10", "neither was there");
            off.Ends(Cast(7), Air, Runs(Poison()), 20f);
            off.Ends(Cast(8), Air, Runs(), 20.1f);
            T.Check(Back(off, 8, 20.2f) == "", "the earlier one counts");
            off.Clear();
            off.Ends(Cast(9), Air, Runs(Poison()), 30f);
            off.Ends(Cast(10), Water, Runs(), 30.1f);
            T.Check(Back(off, 9, 30.1f) == "Poison 4 0.20", "one of another element has nothing to do with it");
            off.Ends(Cast(11), Air, Runs(Poison()), 40f);
            off.Ends(default(CastId), Air, Runs(), 40.1f);
            T.Check(Back(off, 11, 40.1f) == "", "a buff that a joiner was given washes it off on the host too");
        }

        [Test]
        private static void ANewerOneOrTheHostsWordTakesThePlace()
        {
            var off = new WashedOff();
            off.Ends(Cast(5), Air, Runs(Poison()), 10f);
            off.Ends(Cast(6), Air, Runs(Poison(ticks: 6)), 11f); // a blow had brought another
            T.Check(Back(off, 5, 11f) == "", "the first is over");
            T.Check(Back(off, 6, 11f) == "Poison 6 0.30", "the second is not");
            off.Ends(Cast(7), Air, Runs(Poison()), 20f);
            off.IsOver(StatusKind.Poison);
            T.Check(off.IsEmpty && Back(off, 7, 20f) == "", "over on the host");
            off.Ends(Cast(8), Air, Runs(Poison(ticks: 200)), 30f);
            T.Check(Back(off, 8, 36f) == "", "no word comes so late");
        }

        [Test]
        private static void EachElementEndsItsOwn()
        {
            var ended = new Dictionary<int, string>();
            for (int element = Fire; element <= Ice; element++)
                ended[element] = string.Join(" ", System.Enum.GetValues(typeof(StatusKind)).Cast<StatusKind>().Where(kind => WashedOff.Ends(element, kind)).Select(kind => kind.ToString()).ToArray());
            T.Check(ended[Fire] == "Slow" && ended[Water] == "Burn" && ended[Air] == "Poison" && ended[Earth] == "Shock" && ended[Chaos] == "Burn Slow Shock Poison"
                && ended[Lightning] + ended[Neutral] + ended[Ice] == "", string.Join("; ", ended.Values.ToArray()));
        }
    }
}
