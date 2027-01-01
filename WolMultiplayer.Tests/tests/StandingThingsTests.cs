// What stands on the floor or around a wizard as somebody joins: how much of it is missing there, and how long its clocks run yet.
using System;
using System.IO;
using WolMultiplayer.Network;
using Clock = WolMultiplayer.Network.StandingThingsMessage.Clock;

namespace WolMultiplayer.Tests
{
    internal static class StandingThingsTests
    {
        private static void Near(float wanted, float got, string what) => T.Check(Math.Abs(wanted - got) < 0.001f, $"{what}: {got}, not {wanted}");

        [Test]
        private static void OnlyWhatIsNotThereYetIsMade()
        {
            T.Equal(6, StandingThingsMessage.Missing(6, 0), "somebody who saw none of the casts");
            T.Equal(1, StandingThingsMessage.Missing(3, 2), "the last two were cast before its eyes");
            T.Equal(0, StandingThingsMessage.Missing(2, 2), "all there");
            T.Equal(0, StandingThingsMessage.Missing(1, 2), "one that is over on the host goes by its own clock");
        }

        [Test]
        private static void AClockLastsForAllItsRounds()
        {
            Near(8f, StandingThingsMessage.Lasts(new Clock { Left = 8f }), "one time");
            Near(5.2f, StandingThingsMessage.Lasts(new Clock { Left = 0.2f, Rounds = 10, Round = 0.5f }), "ten rounds more");
            Near(0f, StandingThingsMessage.Lasts(new Clock { Left = 0f, Rounds = 3, Round = 1f }), "does not run");
        }

        [Test]
        private static void WhatPassedBeforeItsStartIsTakenOff()
        {
            var once = StandingThingsMessage.After(new Clock { Left = 8f, Whole = 10f }, 0.5f);
            Near(7.5f, once.Left, "one time");
            Near(10f, once.Whole, "its whole length stays");
            var rounds = StandingThingsMessage.After(new Clock { Left = 0.2f, Rounds = 3, Round = 0.5f }, 0.9f);
            Near(0.3f, rounds.Left, "two rounds later");
            T.Equal(1, (int)rounds.Rounds, "rounds left");
            var over = StandingThingsMessage.After(new Clock { Left = 0.2f, Rounds = 1, Round = 0.5f }, 5f);
            Near(0f, over.Left, "over");
            T.Equal(0, (int)over.Rounds, "no round left");
            Near(0f, StandingThingsMessage.After(new Clock { Left = 0f, Rounds = 2, Round = 1f }, 1f).Left, "one that does not run does not begin");
            Near(0f, StandingThingsMessage.After(new Clock { Left = 0.1f, Rounds = 2 }, 1f).Left, "rounds of no length end");
        }

        [Test]
        private static void NothingOfAnotherWizardThanThereCanBe()
        {
            var message = new StandingThingsMessage();
            message.Relics.Add(new StandingThingsMessage.Relic { Wizard = 4, Id = "Shield", Left = 3f });
            bool refused = false;
            try { StandingThingsMessage.Deserialize(message.Serialize(), 4); }
            catch (InvalidDataException) { refused = true; }
            T.Check(refused, "a relic of the fifth wizard");
        }
    }
}
