using System.Collections.Generic;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class TitleTurnsTests
    {
        // The game's mark, picture by picture: a text that comes while another one stands takes it back for three pictures.
        [Test]
        private static void EachTextGetsItsOwnEnd()
        {
            foreach (int secondAt in new[] { 5, 9, 10, 11, 20 }) // while the first stands, as it ends, and after it
            {
                var turns = new TitleTurns();
                var over = new List<string>();
                const int stands = 10;
                int gap = -1, endsAt = stands;
                bool mark = false;
                for (int picture = 0; picture < 60; picture++)
                {
                    if (picture == endsAt) mark = false;
                    if (gap >= 0 && picture == gap) { mark = true; gap = -1; endsAt = picture + stands; }
                    if (picture == 0) { mark = true; Note(turns.Asked("1", mark, false)); }
                    if (picture == secondAt)
                    {
                        if (mark) { mark = false; gap = picture + 3; endsAt = -1; }
                        else { mark = true; endsAt = picture + stands; }
                        Note(turns.Asked("2", mark, false));
                    }
                    if (picture == 40) { mark = true; endsAt = 50; Note(turns.Asked("3", mark, false)); }
                    Note(turns.Look(mark));
                    if (picture == 39) T.Check(string.Join(" ", over.ToArray()) == "1 2", $"second at {secondAt}: {string.Join(" ", over.ToArray())}");
                }
                T.Check(string.Join(" ", over.ToArray()) == "1 2 3", $"second at {secondAt}: {string.Join(" ", over.ToArray())}");
                void Note(string one) { if (one != "") over.Add(one); }
            }
        }

        // soak-versus-4p 2026-12-30_15-26-47, 749.4 s: "Ready" ended "You win", and "Round 1" came within the three pictures.
        [Test]
        private static void AThirdOneWithinThePicturesOfTheChange()
        {
            foreach (int thirdAt in new[] { 1, 2, 3 })
            {
                var turns = new TitleTurns();
                var over = new List<string>();
                void Note(string one) { if (one != "") over.Add(one); }
                Note(turns.Asked("win", true, false));
                Note(turns.Look(true));
                Note(turns.Asked("ready", false, false));
                for (int picture = 0; picture < 20; picture++)
                {
                    if (picture == thirdAt) Note(turns.Asked("1", true, false));
                    Note(turns.Look(picture >= thirdAt));
                }
                Note(turns.Look(false));
                T.Equal("win 1 ready", string.Join(" ", over.ToArray()), $"the third in picture {thirdAt}: 'ready' takes its turn over it");
                // The next round: nothing is left over.
                Note(turns.Asked("win", true, false));
                Note(turns.Look(true));
                Note(turns.Asked("next ready", false, false));
                for (int picture = 0; picture < 10; picture++) Note(turns.Look(picture >= 3));
                Note(turns.Look(false));
                T.Equal("win 1 ready win next ready", string.Join(" ", over.ToArray()), "each gets its own end again");
            }
        }

        [Test]
        private static void OneThatComesLaterEndsNobodyYet()
        {
            var turns = new TitleTurns();
            turns.Asked("1", true, false);
            T.Check(turns.Asked("2", true, true) == "", "the first one still stands");
            T.Check(turns.Look(true) == "" && turns.Look(false) == "1", "and ends by itself");
            T.Check(turns.Look(true) == "" && turns.Look(false) == "2", "then the second");
        }
    }
}
