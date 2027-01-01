// Network/RunChoiceWire.cs: who may change the run for the party, and how it travels.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RunChoiceTests
    {
        private static readonly RunChoice[] Choices = Enum.GetValues(typeof(RunChoice)).Cast<RunChoice>().Where(c => c != RunChoice.None).ToArray();

        [Test]
        private static void NewsRoundTrip()
        {
            foreach (RunChoice choice in Choices)
                foreach (RunAnswer answer in new[] { RunAnswer.Done, RunAnswer.Taken, RunAnswer.Closed, RunAnswer.Busy, RunAnswer.Agreed })
                {
                    var back = RunChoiceWire.Read(RunChoiceWire.Write(new RunChoiceNews { Answer = answer, Choice = choice, Slot = 3, Taken = 41 }));
                    T.Check(back.Answer == answer && back.Choice == choice && back.Slot == 3 && back.Taken == 41, $"{answer} {choice} changed on the way");
                }
            T.Equal((byte)RunChoices.All, RunChoiceWire.Read(RunChoiceWire.Write(new RunChoiceNews { Taken = RunChoices.All })).Taken, "state for somebody who joins");
        }

        [Test]
        private static void GuestRoundTrip()
        {
            foreach (RunChoice choice in Choices)
                T.Check(RunChoiceWire.ReadGuest(RunChoiceWire.WriteYes(choice), out string none) == choice && none == "", $"{choice} changed on the way");
            T.Check(RunChoiceWire.ReadGuest(RunChoiceWire.WriteRelic("Boots"), out string relic) == RunChoice.None && relic == "Boots", "relic changed on the way");
        }

        [Test]
        private static void BadDataIsRefused()
        {
            void News(params byte[] data) => T.Throws<InvalidDataException>(() => RunChoiceWire.Read(data), "news " + BitConverter.ToString(data));
            News();
            News(1, 1, 0);
            News(1, 1, 0, 1, 0);
            News(7, 1, 0, 1);
            News(1, 12, 0, 1);
            News(1, 1, 4, 1);
            News(1, 1, 0, 64);
            News(0, 1, 0, 1);  // a state is about no choice
            News(1, 0, 0, 1);  // an answer is about one
            void Guest(params byte[] data) => T.Throws<InvalidDataException>(() => RunChoiceWire.ReadGuest(data, out _), "guest " + BitConverter.ToString(data));
            Guest(12);
            Guest(1, 0);
            Guest(0, 0);
            Guest(0, 1, 65, 65);
            T.Throws<InvalidDataException>(() => RunChoiceWire.ReadGuest(RunChoiceWire.WriteRelic(new string('x', 65)), out _), "long relic");
        }

        [Test]
        private static void OnlyTheFirstYesCounts()
        {
            foreach (RunChoice choice in Choices)
            {
                T.Equal(RunAnswer.Done, RunChoices.Decide(0, choice, open: true, near: true, busy: false, pays: true), choice + " is free");
                RunAnswer second = RunChoices.Decide(RunChoices.Flag(choice), choice, open: true, near: true, busy: false, pays: true);
                T.Equal(choice == RunChoice.Tutorial ? RunAnswer.Done : RunAnswer.Taken, second, choice + " again");
                foreach (RunChoice other in Choices)
                {
                    bool sameSeller = choice == other || (RunChoices.Area(choice) != null && RunChoices.Area(other) != null);
                    if (sameSeller) continue;
                    T.Equal(RunAnswer.Done, RunChoices.Decide(RunChoices.Flag(choice), other, true, true, false, true), $"{other} after {choice}");
                }
            }
            T.Equal(RunAnswer.Taken, RunChoices.Decide(RunChoices.Flag(RunChoice.IceFirst), RunChoice.FireFirst, true, true, false, true), "a second first area");
        }

        [Test]
        private static void TheHostsGameDecides()
        {
            T.Equal(RunAnswer.Closed, RunChoices.Decide(0, RunChoice.BossRush, open: false, near: false, busy: false, pays: true), "the host has no boss rush");
            T.Equal(RunAnswer.Busy, RunChoices.Decide(0, RunChoice.BossRush, open: true, near: false, busy: false, pays: true), "too far away");
            T.Equal(RunAnswer.Busy, RunChoices.Decide(0, RunChoice.BossRush, open: true, near: true, busy: true, pays: true), "the next level loads");
        }

        [Test]
        private static void WhoCannotPayGetsNothing()
        {
            T.Equal(RunAnswer.Short, RunChoices.Decide(0, RunChoice.Gold, open: true, near: true, busy: false, pays: false), "too little platinum");
            T.Equal(RunAnswer.Taken, RunChoices.Decide(RunChoices.Flag(RunChoice.Gold), RunChoice.Gold, true, true, false, false), "nothing to pay for any more");
            T.Check(RunChoices.Text(new RunChoiceNews { Answer = RunAnswer.Short, Choice = RunChoice.Gold }, "Ann").Contains("not have enough"), "it says why");
        }

        [Test]
        private static void EveryAreaIsNamedOnce()
        {
            string?[] areas = Choices.Select(RunChoices.Area).Where(a => a != null).ToArray();
            T.Check(areas.SequenceEqual(new[] { "Ice", "Earth", "Fire", "Air", "Lightning" }), "areas " + string.Join(",", areas));
        }

        [Test]
        private static void FlagsFillTheMask()
        {
            T.Equal((byte)RunChoices.All, (byte)Choices.Aggregate(0, (sum, c) => sum | RunChoices.Flag(c)), "all flags");
        }

        [Test]
        private static void NewStartForgetsTheChoices()
        {
            foreach (string scene in new[] { "TitleScreen", "InitialLoad", "Tutorial", "PlayerRoomTutorial", "Epilogue" })
                T.Check(RunChoices.NewStart(scene, "Hub"), scene);
            T.Check(RunChoices.NewStart("PlayerRoom", "Ice") && RunChoices.NewStart("PlayerRoom", "TitleScreen"), "back in the own room after a run");
            T.Check(!RunChoices.NewStart("PlayerRoom", "Hub"), "only a step back from the hub");
            foreach (string scene in new[] { "Hub", "Ice", "IceBossLevel", "FinalBossLevel", "Ending" })
                T.Check(!RunChoices.NewStart(scene, "PlayerRoom"), scene);
        }

        [Test]
        private static void EveryNewsHasItsOwnText()
        {
            var texts = Choices.Select(c => RunChoices.Text(new RunChoiceNews { Answer = RunAnswer.Done, Choice = c }, "Ann")).ToList();
            T.Equal(Choices.Length, texts.Distinct().Count(), "different texts");
            T.Check(texts.All(t => t.StartsWith("Ann ")), "who did it");
            T.Equal("Ann starts the run over", RunChoices.Text(new RunChoiceNews { Answer = RunAnswer.Agreed, Choice = RunChoice.Loop }, "Ann"), "agreed");
            foreach (RunAnswer no in new[] { RunAnswer.Taken, RunAnswer.Closed, RunAnswer.Busy })
                T.Check(RunChoices.Text(new RunChoiceNews { Answer = no, Choice = RunChoice.Gold }, "Ann").Contains("keep your gems"), no + " says that nothing was paid");
        }
    }
}
