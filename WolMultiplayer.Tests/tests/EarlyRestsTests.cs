// The host's word of a cooldown for a wizard that has just been made here.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EarlyRestsTests
    {
        private static EarlyRests.Word Rests(int wizard, string arcana, float endsAt, bool works = false) =>
            new EarlyRests.Word { Wizard = wizard, Arcana = arcana, EndsAt = endsAt, Works = works };

        private static string Taken(EarlyRests words, float now, params string[] there)
        {
            var all = new List<string>();
            while (words.Take(w => there.Contains(w.Wizard + w.Arcana), now, out var word)) all.Add($"{word.Wizard}{word.Arcana}{(word.Works ? "+" : "")} {(word.EndsAt - now).ToString("F1", CultureInfo.InvariantCulture)}");
            return string.Join(", ", all);
        }

        // ping-emote-3p 2026-12-29_16-16-09: the wizards were made in the frame in which the word came.
        [Test]
        private static void AWordForAWizardThatHasNotBegunWaitsForIt()
        {
            var words = new EarlyRests();
            words.Hold(Rests(1, "Fireball", 15f));
            words.Hold(Rests(1, "Dash", 12f));
            words.Hold(Rests(2, "Fireball", 13f));
            T.Equal("", Taken(words, 10f), "nobody is there");
            T.Equal("1Fireball 4.5, 1Dash 1.5", Taken(words, 10.5f, "1Fireball", "1Dash"), "with what is left by then");
            T.Equal("", Taken(words, 10.6f, "1Fireball", "1Dash"), "once");
            T.Equal("2Fireball 2.0", Taken(words, 11f, "2Fireball"), "each wizard for itself");
        }

        [Test]
        private static void WhatIsOverIsNotSaidAnyMore()
        {
            var words = new EarlyRests();
            words.Hold(Rests(1, "Fireball", 11f));
            words.Hold(Rests(1, "Dash", 20f));
            T.Equal("1Dash 9.0", Taken(words, 11f, "1Fireball", "1Dash"), "the first is ready on the host by now");
            words.Hold(Rests(1, "Dash", 20f));
            words.Clear();
            T.Equal("", Taken(words, 12f, "1Dash"), "another floor or session");
        }

        [Test]
        private static void TheNewestWordCounts()
        {
            var words = new EarlyRests();
            words.Hold(Rests(1, "Berserk", 14f, works: true));
            words.Hold(Rests(1, "Berserk", 30f));
            words.Hold(Rests(1, "Berserk", 32f));
            T.Equal("1Berserk+ 4.0, 1Berserk 22.0", Taken(words, 10f, "1Berserk"), "the buff first, and its cooldown as last said");
        }
    }
}
