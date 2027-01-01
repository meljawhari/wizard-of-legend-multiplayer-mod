// A signature that was used must not be given back by news from before that.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SpentMeterTests
    {
        [Test]
        private static void AMeterFilledBeforeTheHostsWizardWasReadyCountsAsFilled()
        {
            var meter = new SpentMeter();
            T.Check(!meter.IsOld(false, 100, 90), "nothing spent");
            meter.Took(100f, 90); // full, though the news did not yet call it ready
            T.Check(meter.IsOld(false, 101, 91), "spent at once: the news from before the press says nothing");
            var other = new SpentMeter();
            other.IsOld(false, 100, 90);
            other.Took(60f, 90);
            T.Check(!other.IsOld(false, 101, 91), "a meter that was not full has not been spent");
        }

        // spells-versus-air-guest 2026-12-29_23-34-34, 66.1 s: a new place had cleared the meter a frame before.
        [Test]
        private static void AMeterUsedBeforeAnyNewsIsSpentToo()
        {
            var meter = new SpentMeter();
            meter.IsOld(true, 100, 95);
            meter.Clear();
            meter.Used();
            T.Check(meter.IsOld(false, 101, 98), "news from before the use say nothing");
            T.Check(!meter.IsOld(false, 130, (ushort)(101 + SpentMeter.ActedOnAfter)), "and later ones do");
        }

        // moments-4 2026-12-28_19-35-15, 128.2 s: the ice came first on the host, so its wizard kept the signature that the guests' copies had used.
        [Test]
        private static void ASignatureThatTheHostNeverUsedIsGivenBack()
        {
            foreach (var (what, usedThere, ranOut, again, givenBack) in new[]
            {
                ("the host's was never used", false, false, 30, true), ("the host used it and it is full again", true, false, 30, false),
                ("the host's ran out by itself and is full again", false, true, 100, false),
                ("long after", false, false, 400, false),
            })
            {
                var meter = new SpentMeter();
                void Hears(bool uses, float charge, bool full, int input)
                {
                    if (!meter.IsOld(full, (ushort)input, (ushort)input) && !meter.MissedFull(uses, full)) meter.Took(charge, (ushort)input);
                }
                Hears(false, 40f, false, 80);
                T.Check(!meter.IsGivenBack(80), $"{what}: nothing was used yet");
                Hears(false, 100f, false, 90);
                Hears(false, 100f, true, 95);
                Hears(usedThere, usedThere ? 0f : 100f, false, 100); // used here
                Hears(usedThere, usedThere ? 0f : 100f, false, 105);
                if (usedThere) Hears(true, 60f, false, 120);
                if (ranOut) Hears(false, 0f, false, 120);
                ushort then = (ushort)(100 + again);
                meter.IsOld(false, then, then);
                meter.MissedFull(usedThere, false);
                T.Check(meter.IsGivenBack(then) == givenBack, $"{what}: {givenBack} was right");
            }
        }

        // relics-12 2026-12-31_09-08-51, 132.4 s: both ran out in one moment, and all news that the host's was empty came in the quarter of a second in which news are left aside.
        [Test]
        private static void AMeterFilledAnewRightAfterItRanOutIsNoneGivenBack()
        {
            foreach (bool ranOut in new[] { true, false })
            {
                var meter = new SpentMeter();
                meter.IsOld(false, 90, 90);
                meter.Took(100f, 90);
                T.Check(!meter.IsOld(true, 95, 95), "it is full on both");
                for (ushort input = 100; input < 110; input++)
                {
                    T.Check(meter.IsOld(false, input, input), "left aside");
                    meter.LeftAside(!ranOut);
                }
                meter.IsOld(false, 116, 116);
                T.Check(meter.IsGivenBack(116) == !ranOut, ranOut ? "the host's was empty meanwhile: this one is new" : "the host's was full all the time: it is the same");
            }
        }

        // refused-sweep-air 2026-12-28_10-13-25, 41.0 s: the full meter and the press for the signature came in one frame.
        [Test]
        private static void APressAfterTheMeterWasFullIsForTheSignature()
        {
            foreach (ushort full in new ushort[] { 500, 65534 })
            {
                ushort After(int inputs) => (ushort)(full + inputs);
                var meter = new SpentMeter();
                T.Check(!meter.IsForSignature(After(1)), "no meter was full yet");
                meter.IsOld(false, full, full);
                meter.Took(100f, full);
                T.Check(meter.IsForSignature(After(2)), "pressed two inputs later");
                T.Check(!meter.IsForSignature(full), "pressed before the host's was ready: there it was an ordinary cast");
                T.Check(!meter.IsForSignature(After(-30)), "an old press");
                meter.Took(100f, After(2)); // the next news in the same frame
                T.Check(meter.IsForSignature(After(2)), "the first news counts");
                T.Check(!meter.IsForSignature(After(SpentMeter.FarApart)), "another count");
                meter.Took(0f, After(9));
                meter.Took(100f, After(40));
                T.Check(!meter.IsForSignature(After(30)), "full anew: a press before that is not for it");
                meter.Clear();
                T.Check(!meter.IsForSignature(After(41)), "a new wizard");
            }
        }

        // slam-lands-versus 2026-12-28_12-10-51: the meter was full on the host for two frames, and the guest read only the news after them.
        [Test]
        private static void ASignatureUsedBeforeItsFullMeterWasSeenIsMadeUpFor()
        {
            foreach (bool first in new[] { false, true })
            {
                var meter = new SpentMeter();
                bool Hears(bool uses, bool full, ushort input)
                {
                    meter.IsOld(full, input, input);
                    return meter.MissedFull(uses, full);
                }
                T.Check(!Hears(first, false, 100), "the first news only says how it stands");
                T.Check(!Hears(first, false, 101), "nothing used");
                T.Check(Hears(!first, false, 110), "used, and never full here");
                T.Check(!meter.IsForSignature(109), "not full yet");
                meter.FilledForUse();
                T.Check(meter.IsForSignature(109) && meter.IsForSignature(40), "the press, also of a button that was down before");
                T.Check(!Hears(!first, true, 111), "once only");
                T.Check(!Hears(!first, false, 112) && meter.IsOld(false, 113, 113), "used here too: the news from before says nothing");
                T.Check(!Hears(!first, false, 200), "over");
                meter.Took(100f, 210);
                T.Check(!meter.IsForSignature(205), "the next one is an ordinary one again");

                T.Check(!Hears(first, true, 220), "the news of the use comes before the press: this meter is full, nothing was missed");
                T.Check(!Hears(first, false, 221), "used here");
                T.Check(!Hears(first, false, 300), "over");
                meter.Took(100f, 310);
                T.Check(!Hears(first, false, 312), "used here before that news comes");
                T.Check(!Hears(!first, false, 313), "the news of it: nothing was missed");
                meter.Clear();
                T.Check(!Hears(first, false, 400), "a new wizard");
            }
        }

        [Test]
        private static void NewsFromBeforeTheCastIsOld()
        {
            foreach (ushort cast in new ushort[] { 500, 65530, 3 })
            {
                var meter = new SpentMeter();
                T.Check(!meter.IsOld(true, cast, (ushort)(cast - 4)), "nothing spent yet");
                T.Check(meter.IsOld(false, cast, (ushort)(cast - 3)), "from before the cast");
                T.Check(meter.IsOld(false, cast, cast), "the host may cast a moment later");
                T.Check(meter.IsOld(false, cast, (ushort)(cast + SpentMeter.ActedOnAfter - 1)), "still");
                T.Check(!meter.IsOld(false, cast, (ushort)(cast + SpentMeter.ActedOnAfter)), "now the host knows");
                T.Check(!meter.IsOld(false, cast, (ushort)(cast + SpentMeter.ActedOnAfter + 1)), "and from then on");
            }
        }

        [Test]
        private static void AMeterThatWasNotFullIsNeverSpent()
        {
            var meter = new SpentMeter();
            for (ushort seq = 0; seq < 50; seq++) T.Check(!meter.IsOld(false, seq, seq), "news counts");
            T.Check(!meter.IsOld(true, 50, 50), "full");
            T.Check(!meter.IsOld(true, 51, 51), "stays full");
        }

        // spells-lightning 2026-12-27_12-28-38, 202.7 s: a cast in the frame after the meter became full, before the next news.
        [Test]
        private static void SpentBeforeTheNextNews()
        {
            var meter = new SpentMeter();
            T.Check(!meter.IsOld(false, 300, 298), "charging");
            meter.Filled();
            T.Check(meter.IsOld(false, 302, 299), "from before the cast");
            T.Check(!meter.IsOld(false, 330, (ushort)(302 + SpentMeter.ActedOnAfter)), "now the host knows");
            T.Check(meter.IsSoonAfterSpent(330) && !meter.IsSoonAfterSpent(500), "soon after");
        }

        // spells-versus-fire-guest 2026-12-27_13-25-38, 220.8 s: ready on the guest's screen only, and used there a second time.
        [Test]
        private static void ReadyOnlyHereIsTakenBackAfterAWhile()
        {
            var meter = new SpentMeter();
            T.Check(!meter.IsMistaken(true, false, 10f), "the press may be on its way");
            T.Check(!meter.IsMistaken(true, false, 10.45f), "still");
            T.Check(meter.IsMistaken(true, false, 10.55f), "a mistake");
            T.Check(!meter.IsMistaken(false, false, 10.6f), "taken back");
            T.Check(!meter.IsMistaken(true, false, 20f), "counts anew");
            T.Check(!meter.IsMistaken(true, true, 20.3f), "the host agrees");
            T.Check(!meter.IsMistaken(true, false, 20.6f), "anew again");
            meter.Clear();
            T.Check(!meter.IsMistaken(true, false, 30f), "a new wizard");
        }

        [Test]
        private static void SomebodyWhoJoinedAgainCountsFromTheStart()
        {
            var meter = new SpentMeter();
            meter.IsOld(true, 9000, 9000);
            T.Check(meter.IsOld(false, 9000, 9000), "spent");
            T.Check(!meter.IsOld(false, 9000, 1), "another count");
        }
    }
}
