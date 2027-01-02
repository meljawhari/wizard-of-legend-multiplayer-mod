// Network/HitNews.cs
using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HitNewsTests
    {
        // Read in the code (O460): the clock of the stronger slow ran out on the host 20 ms before the weaker one came, and here it still ran: the own wizard had no slow for 1.75 s.
        [Test]
        private static void AWeakerStatusDoesHereWhatItDidOnTheHost()
        {
            foreach (var kind in new[] { HitOutcome.Burn, HitOutcome.Slow, HitOutcome.Shock, HitOutcome.Poison, HitOutcome.Chaos, HitOutcome.Root })
            {
                T.Equal(StrongerStatus.Way.InItsPlace, StrongerStatus.Of(kind, HitOutcome.None, 3, 1, true), kind + ": the stronger one is over on the host");
                T.Equal(StrongerStatus.Way.Nothing, StrongerStatus.Of(kind, kind, -1, 1, true), kind + ": the stronger one still runs on the host");
                T.Equal(StrongerStatus.Way.Nothing, StrongerStatus.Of(kind, kind, 3, 1, true), kind + ": it runs on both");
                T.Equal(StrongerStatus.Way.AsUsual, StrongerStatus.Of(kind, HitOutcome.None, 1, 3, true), kind + ": a stronger one comes");
                T.Equal(StrongerStatus.Way.AsUsual, StrongerStatus.Of(kind, HitOutcome.None, -1, 1, true), kind + ": the first");
                T.Equal(StrongerStatus.Way.AsUsual, StrongerStatus.Of(kind, HitOutcome.None, 3, 1, false), kind + ": the stronger one came after it, and its news first");
            }
            T.Equal(StrongerStatus.Way.AsUsual, StrongerStatus.Of(HitOutcome.Slow, HitOutcome.Burn, -1, 1, true), "the burn did nothing, the slow did");
            T.Equal(StrongerStatus.Way.AsUsual, StrongerStatus.Of(HitOutcome.None, HitOutcome.All, 3, 1, true), "a kind that no blow brings by chance");
        }

        [Test]
        private static void EachStatusThatABlowBringsHasItsKind()
        {
            foreach (var kind in new[] { StatusKind.Burn, StatusKind.Slow, StatusKind.Shock, StatusKind.Poison, StatusKind.Chaos, StatusKind.Root })
                T.Equal(kind.ToString(), StrongerStatus.OutcomeOf(kind).ToString(), "the same name");
            T.Equal(HitOutcome.None, StrongerStatus.OutcomeOf(StatusKind.Charm), "a charm comes with no blow");
            T.Equal(HitOutcome.None, StrongerStatus.OutcomeOf(null), "not known");
        }

        [Test]
        private static void ABlowKnowsWhetherALaterOneWasShown()
        {
            var news = new HitNews();
            T.Check(news.IsNewestShown(65535) && news.IsNewestShown(2), "one after the other, past the end of the numbers");
            T.Check(!news.IsNewestShown(65534) && !news.IsNewestShown(1), "late ones");
            news.Clear();
            T.Check(news.IsNewestShown(1), "another session");
        }

        // Ten hits a second for a minute, 60 frames a second. Returns how late each hit was shown.
        private static List<float> Play(Func<float, bool> lost, Func<float> delay, out int shownTwice)
        {
            HitNews host = new HitNews(), guest = new HitNews();
            var way = new List<(float At, byte[] Message)>();
            var sentAt = new Dictionary<int, float>();
            var late = new Dictionary<int, float>();
            shownTwice = 0;
            for (int frame = 0; frame < 3660; frame++)
            {
                float now = frame / 60f;
                void Send(byte[] message) { if (!lost(now)) way.Add((now + delay(), message)); }
                if (frame < 3600 && frame % 6 == 0)
                {
                    sentAt[frame] = now;
                    Send(host.Add(new WizardHit { Damage = frame }, now));
                }
                host.Repeat(now, Send);
                foreach (var (at, message) in way.Where(w => w.At <= now).OrderBy(w => w.At).ToList())
                {
                    way.Remove((at, message));
                    var hit = WizardHitWire.Read(message);
                    if (!guest.IsNew(hit.Number)) continue;
                    if (late.ContainsKey(hit.Damage)) shownTwice++;
                    late[hit.Damage] = now - sentAt[hit.Damage];
                }
            }
            return late.Values.ToList();
        }

        [Test]
        private static void EveryHitArrivesOnceAndSoon()
        {
            var random = new Random(3);
            var late = Play(now => random.Next(100) < 5, () => 0.025f + (float)random.NextDouble() * 0.06f, out int twice);
            T.Equal(600, late.Count, "hits shown");
            T.Equal(0, twice, "shown twice");
            T.Check(late.Max() < 0.25f, $"the latest was shown {late.Max():F2} s after the hit");
        }

        // Lost every time: 1 in 160,000 at 5 % loss. At 20 %, worse than any line one can play on, 1 in 625.
        [Test]
        private static void HardlyAHitIsLostForGood()
        {
            var random = new Random(5);
            int shown = 0, hits = 0;
            for (int minute = 0; minute < 10; minute++)
            {
                shown += Play(now => random.Next(100) < 20, () => 0.05f, out int twice).Count;
                hits += 600;
                T.Equal(0, twice, "shown twice");
            }
            T.Check(hits - shown <= 30, $"{hits - shown} of {hits} never shown");
        }

        [Test]
        private static void AfterABreakOldHitsAreNotShown()
        {
            var late = Play(now => now > 10f && now < 13f, () => 0.05f, out int twice);
            T.Equal(0, twice, "shown twice");
            T.Check(late.Count >= 570 && late.Count < 600, $"{late.Count} hits shown");
            T.Check(late.Max() < 0.4f, $"the latest was shown {late.Max():F2} s after the hit");
        }

        // soak-coop-3p 2026-12-30_16-33-58, 797.8 s: the blow came after the pull on the host, and before it here
        [Test]
        private static void ABlowAndAPullOfOneFrameEndAsOnTheHost()
        {
            var guest = new HitNews();
            WizardHit Hit(int number, int slot, HitFlags flags, HitOutcome effects = HitOutcome.None) =>
                new WizardHit { Number = (ushort)number, Slot = (byte)slot, Flags = flags, Effects = effects };
            T.Check(!guest.PulledAfter(0, 0), "no blow at all: it flies");
            T.Check(guest.StillHolds(Hit(65535, 0, HitFlags.Stunned)), "a blow");
            T.Check(guest.PulledAfter(0, 0), "the host knew of no blow when it pulled: this one came later");
            T.Check(guest.PulledAfter(0, 65534), "it came after the pull");
            T.Check(!guest.PulledAfter(0, 65535), "it was before the pull: the wizard flies");
            T.Check(!guest.PulledAfter(1, 65530), "another wizard");
            T.Check(guest.StillHolds(Hit(1, 0, HitFlags.Stunned)), "the next blow");
            T.Check(!guest.PulledAfter(0, 3), "blow 3 has not come yet, and was before the pull");
            T.Equal((ushort)3, guest.LastBlow(0), "its name is known");
            T.Check(!guest.StillHolds(Hit(3, 0, HitFlags.Stunned)), "it comes after the pull and holds nobody any more");
            T.Check(!guest.StillHolds(Hit(2, 0, HitFlags.None, HitOutcome.Freeze)), "nor an older one");
            T.Check(guest.StillHolds(Hit(4, 0, HitFlags.Stunned)), "a later one does");
            guest.Clear();
            T.Check(guest.StillHolds(Hit(3, 0, HitFlags.Stunned)), "another session");
        }

        // The pull looks at what stops a wizard, and since 955 a parry does too. A hit that breaks the ice is counted by itself.
        [Test]
        private static void APullAndAThawOrAParryWhoseFirstCopyWasLost()
        {
            var guest = new HitNews();
            WizardHit Hit(int number, HitFlags flags, HitOutcome effects = HitOutcome.None) => new WizardHit { Number = (ushort)number, Slot = 0, Flags = flags, Effects = effects };
            T.Check(guest.StillHolds(Hit(5, HitFlags.None, HitOutcome.Freeze)), "frozen by blow 5");
            T.Check(!guest.PulledAfter(0, 7), "blow 7 stopped the host's before the pull, and has not come yet: it flies, out of the ice");
            T.Check(!guest.StillHolds(Hit(6, HitFlags.Thaws)), "the thaw of blow 5 comes late, after a later blow and the pull: nothing is left to break");
            T.Check(!guest.StillHolds(Hit(7, HitFlags.Parried)), "a parry from before the pull would end the flight, that of the host's wizard goes on");
            T.Equal((ushort)7, guest.LastBlow(0), "casts are counted from it all the same");

            T.Check(guest.StillHolds(Hit(8, HitFlags.None, HitOutcome.Freeze)), "frozen again after the pull");
            T.Check(guest.StillHolds(Hit(9, HitFlags.Thaws)), "the pull does not keep the thaw away, whose first copy was lost and which comes now");
            T.Check(guest.PulledAfter(0, 7), "the pull once more, late: a later blow has stopped it since");
            T.Check(guest.StillHolds(Hit(9, HitFlags.Thaws)), "a thaw stops nobody, and the pull has not counted it");

            T.Check(guest.StillHolds(Hit(10, HitFlags.Parried)), "a parry after the pull");
            T.Check(guest.PulledAfter(0, 8), "it overtook the pull that came after blow 8: the wizard stays in its parry");
            T.Check(!guest.PulledAfter(0, 10), "and was before the next pull");
        }

        [Test]
        private static void NumbersPassTheEndOfTheirRange()
        {
            var guest = new HitNews();
            T.Check(guest.IsNew(65534) && guest.IsNew(1) && guest.IsNew(65535) && guest.IsNew(0), "each is new once");
            foreach (ushort number in new ushort[] { 65534, 65535, 0, 1 }) T.Check(!guest.IsNew(number), number + " again");
            T.Check(guest.IsNew(1000), "many were lost");
            T.Check(!guest.IsNew(1), "too old to tell");
            guest.Clear();
            T.Check(guest.IsNew(5), "another session");
        }

        [Test]
        private static void WhoComesBackNamesCastsAsTheHostDoes()
        {
            HitNews host = new HitNews(), back = new HitNews();
            var hit = new WizardHit { Slot = 2, Flags = HitFlags.Stunned };
            for (int i = 0; i < 3; i++) host.Add(hit, 1f);
            ulong Name(HitNews at) => HandWord.NameOf(0, 500, at.LastBlow(2), 1);
            T.Check(Name(host) != Name(back), "the case: it has heard of no blow");
            for (int slot = 0; slot < 4; slot++) back.Told(slot, LastBlows.Read(LastBlows.Write(new ushort[] { 0, 0, host.LastBlow(2), 0 }), 4)[slot]);
            T.Equal(Name(host), Name(back), "the same name");
            T.Equal((ushort)0, back.LastBlow(1), "never stunned");
            host.Add(hit, 2f);
            T.Check(back.StillHolds(hit), "the next blow is shown");
            back.Told(2, (ushort)(hit.Number - 1));
            T.Equal(hit.Number, back.LastBlow(2), "a word that comes late takes nothing back");
        }

        // Swings are counted from the last blow (SwingCount), so every screen has to know it by the same number.
        [Test]
        private static void TheLastBlowHasTheSameNumberEverywhere()
        {
            HitNews host = new HitNews(), guest = new HitNews();
            T.Equal((ushort)0, host.LastBlow(1), "none yet");
            foreach (var (slot, flags, effects) in new[] { (1, HitFlags.Stunned, HitOutcome.None), (2, HitFlags.Stunned, HitOutcome.None),
                                                           (1, HitFlags.None, HitOutcome.Burn), (1, HitFlags.None, HitOutcome.Freeze), (1, HitFlags.Guarded, HitOutcome.None) })
            {
                var hit = new WizardHit { Slot = (byte)slot, Flags = flags, Effects = effects };
                ushort before = host.LastBlow(slot);
                host.Add(hit, 1f);
                T.Check(guest.StillHolds(hit), "in order");
                T.Equal(host.LastBlow(slot), guest.LastBlow(slot), "the same on both");
                bool holds = flags == HitFlags.Stunned || effects == HitOutcome.Freeze;
                T.Equal(holds ? hit.Number : before, host.LastBlow(slot), "only one that stops the wizard");
            }
        }

        // Seen in enemies-super-2: a wizard was frozen and at once hit out of it. The first message was lost, its repeat
        // came after the second hit, and the wizard stayed frozen on that screen.
        [Test]
        private static void ALateStunDoesNotUndoALaterOne()
        {
            var guest = new HitNews();
            WizardHit Hit(int number, int slot, HitFlags flags, HitOutcome effects = HitOutcome.None) =>
                new WizardHit { Number = (ushort)number, Slot = (byte)slot, Flags = flags, Effects = effects };
            T.Check(guest.StillHolds(Hit(65535, 0, HitFlags.Stunned)), "the first one");
            T.Check(!guest.StillHolds(Hit(65534, 0, HitFlags.None, HitOutcome.Freeze)), "an earlier freeze");
            T.Check(!guest.StillHolds(Hit(65533, 0, HitFlags.Stunned)), "an earlier stun");
            T.Check(guest.StillHolds(Hit(65532, 0, HitFlags.None, HitOutcome.Burn)), "one that only burns");
            T.Check(guest.StillHolds(Hit(65534, 1, HitFlags.Stunned)), "another wizard");
            T.Check(guest.StillHolds(Hit(0, 0, HitFlags.None, HitOutcome.Freeze)), "a later one, past the end of the range");
            guest.Clear();
            T.Check(guest.StillHolds(Hit(5, 0, HitFlags.Stunned)), "another session");
        }

        // fault-lossy-5-versus 2027-01-02_12-14-43, 65.2 s: blows 134 and 135 of one frame, the repeat of 134 came 30 ms after 135 and turned the wizard to the other side.
        [Test]
        private static void ABlowThatWasOvertakenTurnsNobody()
        {
            const HitFlags Plain = HitFlags.CanStun | HitFlags.ShowEffect;
            var guest = new HitNews();
            WizardHit Hit(int number, int slot, HitFlags flags, HitOutcome effects = HitOutcome.None) =>
                new WizardHit { Number = (ushort)number, Slot = (byte)slot, Flags = flags, Effects = effects };
            T.Check(guest.StillTurns(Hit(135, 1, Plain | HitFlags.Stunned)), "the second blow, which came first");
            T.Check(!guest.StillTurns(Hit(134, 1, Plain | HitFlags.Stunned)), "the first blow");
            T.Check(!guest.StillTurns(Hit(133, 1, Plain)), "one that stunned nobody");
            T.Check(guest.StillTurns(Hit(133, 0, Plain | HitFlags.Stunned)), "another wizard");
            T.Check(guest.StillTurns(Hit(132, 1, HitFlags.FromStatus)), "a burn turns nobody, and is as before");
            T.Check(guest.StillTurns(Hit(136, 1, Plain)), "a later one that stuns nobody");
            T.Check(!guest.StillTurns(Hit(135, 1, Plain | HitFlags.Stunned)), "the one before it");
            T.Check(guest.StillTurns(Hit(138, 1, HitFlags.None, HitOutcome.Freeze)), "ice says where it looks, too");
            T.Check(!guest.StillTurns(Hit(137, 1, Plain | HitFlags.Stunned)), "a blow from before the ice");
            guest.PulledAfter(1, 140);
            T.Check(!guest.StillTurns(Hit(140, 1, Plain | HitFlags.Stunned)), "the last one before a room pulled it: the pull has said where it looks");
            T.Check(guest.StillTurns(Hit(141, 1, Plain | HitFlags.Stunned)), "one after the pull");
            T.Check(guest.StillTurns(Hit(65535, 2, Plain)) && guest.StillTurns(Hit(1, 2, Plain)) && !guest.StillTurns(Hit(65534, 2, Plain)), "past the end of the numbers");
            guest.Clear();
            T.Check(guest.StillTurns(Hit(5, 1, Plain)), "another session");
        }

        [Test]
        private static void AHitThatBreaksTheIceHasItsPlaceAmongThem()
        {
            var guest = new HitNews();
            WizardHit Hit(int number, HitFlags flags, HitOutcome effects = HitOutcome.None) =>
                new WizardHit { Number = (ushort)number, Slot = 1, Flags = flags, Effects = effects };
            T.Check(guest.StillHolds(Hit(12, HitFlags.Thaws)), "the hit that broke it");
            T.Check(!guest.StillHolds(Hit(11, HitFlags.None, HitOutcome.Freeze)), "the freeze before it, whose first copy was lost");
            T.Equal((ushort)0, guest.LastBlow(1), "it stopped nobody");
            T.Check(guest.StillHolds(Hit(14, HitFlags.None, HitOutcome.Freeze)), "a new freeze");
            T.Check(!guest.StillHolds(Hit(13, HitFlags.Thaws)), "what broke the ice before that one");
            T.Equal((ushort)14, guest.LastBlow(1), "the new freeze");
            guest.Clear();
            T.Check(guest.StillHolds(Hit(5, HitFlags.Thaws)), "another session");
        }

        [Test]
        private static void NothingIsRepeatedIntoTheNextLevel()
        {
            var host = new HitNews();
            host.Add(new WizardHit(), 1f);
            host.StopRepeating();
            host.Repeat(2f, _ => T.Check(false, "repeated"));
        }

        [Test]
        private static void ABlowIsToComeUntilItIsShown()
        {
            foreach (int first in new[] { 10, 65535 })
            {
                var guest = new HitNews();
                ushort old = (ushort)first, next = (ushort)(first + 1);
                T.Check(!guest.IsToCome(1, 0), "there was none");
                T.Check(guest.IsToCome(1, old), "nothing shown yet");
                guest.StillHolds(new WizardHit { Slot = 1, Number = old, Flags = HitFlags.Stunned });
                T.Check(!guest.IsToCome(1, old), "shown");
                T.Check(guest.IsToCome(2, old), "of another wizard");
                if (next == 0) next = 1; // no blow has the number 0
                T.Check(guest.IsToCome(1, next), "the next one");
                guest.StillHolds(new WizardHit { Slot = 1, Number = next, Flags = HitFlags.Stunned });
                T.Check(!guest.IsToCome(1, old), "an older one is no news any more");
            }
        }

        // The line breaks for a second, or the guest loads: it is not thrown out, and all copies of a blow are lost. LastBlows was sent only to who joined.
        [Test]
        private static void AGuestThatMissedABlowNamesTheNextSwingAsTheHost()
        {
            foreach (int before in new[] { 7, 65534, 65535 })
            {
                HitNews host = new HitNews(), guest = new HitNews();
                for (int i = 0; i < before; i++) host.Add(new WizardHit { Slot = 2 }, 0f); // scratches
                guest.StillHolds(WizardHitWire.Read(host.Add(new WizardHit { Slot = 1, Flags = HitFlags.Stunned }, 1f)));
                host.Repeat(5f, _ => { });
                host.ToTell(5f, 4);
                ulong Named(HitNews screen) => new SwingCount().Next(500, screen.LastBlow(1));
                T.Equal(Named(host), Named(guest), "it saw the first");

                host.Add(new WizardHit { Slot = 1, Flags = HitFlags.Stunned }, 10f); // lost
                T.Check(Named(host) != Named(guest), "without it the names differ");
                T.Check(host.ToTell(10f + HitNews.TellSec - 0.01f, 4) == null, "its copies are still under way");
                var numbers = host.ToTell(10f + HitNews.TellSec + 0.01f, 4);
                T.Check(numbers != null, "told once more");
                if (numbers == null) return;
                var told = LastBlows.Read(LastBlows.Write(numbers), 4);
                for (int slot = 0; slot < told.Length; slot++) guest.Told(slot, told[slot]);
                T.Equal(Named(host), Named(guest), $"after {before} hits: by the same name again");
                T.Check(host.ToTell(20f, 4) == null, "once");
            }
        }

        [Test]
        private static void OnlyBlowsThatHoldAreToldAgainEachInItsTime()
        {
            var host = new HitNews();
            host.Add(new WizardHit { Slot = 0 }, 1f);
            T.Check(host.ToTell(9f, 4) == null, "a scratch names nothing");
            host.Add(new WizardHit { Slot = 1, Flags = HitFlags.Stunned }, 10f);
            host.Add(new WizardHit { Slot = 3, Effects = HitOutcome.Freeze }, 10.5f);
            host.StopRepeating();
            var numbers = host.ToTell(10f + HitNews.TellSec + 0.01f, 4);
            T.Check(numbers != null && numbers[1] == host.LastBlow(1) && numbers[0] == 0 && numbers[2] == 0, "the first, also when the host loads");
            T.Check(numbers != null && numbers[3] == 0, "the second may still arrive as a hit");
            numbers = host.ToTell(10.5f + HitNews.TellSec + 0.01f, 4);
            T.Check(numbers != null && numbers[3] == host.LastBlow(3) && numbers[1] == 0, "then the second");
            host.Add(new WizardHit { Slot = 1, Flags = HitFlags.Stunned }, 20f);
            host.Clear();
            T.Check(host.ToTell(30f, 4) == null, "another session");
        }

        [Test]
        private static void ANumberIsToldOnlyWhenNoCopyIsUnderWayAnyMore() =>
            T.Check(HitNews.TellSec > HitNews.RepeatSec[HitNews.RepeatSec.Length - 1] + HeldHits.LongestSec, "after the last copy, and what a guest holds back");
    }
}
