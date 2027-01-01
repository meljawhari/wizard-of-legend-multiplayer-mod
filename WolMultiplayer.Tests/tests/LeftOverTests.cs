// AutoTest/LeftOver.cs
using System.Collections.Generic;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class LeftOverTests
    {
        private static Dictionary<string, string> Wears(string dash, string relics = "-") =>
            new Dictionary<string, string> { { "P0 arcana 1", dash }, { "P0 relics", relics } };

        [Test]
        private static void AStepSaysWhatAnEarlierOneLeft()
        {
            LeftOver.Forget();
            T.Check(LeftOver.Begins(Wears("Dash")) == "", "what it says");
            T.Check(LeftOver.Beside("made 3") == "made 3", "what it says");
            T.Check(LeftOver.Begins(Wears("BubbleDash")) == "P0 arcana 1 BubbleDash (at first Dash)", "what it says");
            T.Check(LeftOver.Beside("made 3") == "made 3 [the step began with P0 arcana 1 BubbleDash (at first Dash)]", "what it says");
            T.Check(LeftOver.Begins(Wears("Dash", "StunShield")) == "P0 relics StunShield (at first -)", "what it says");
            T.Check(LeftOver.Begins(Wears("Dash")) == "", "what it says");
            LeftOver.Forget();
        }

        [Test]
        private static void AWizardThatComesLaterIsTakenAsItIs()
        {
            LeftOver.Forget();
            LeftOver.Begins(Wears("Dash"));
            var both = Wears("Dash");
            both["P1 arcana 1"] = "";
            T.Check(LeftOver.Begins(both) == "", "what it says");
            both["P1 arcana 1"] = "ChaosDash";
            T.Check(LeftOver.Begins(both) == "P1 arcana 1 ChaosDash (at first none)", "what it says");
            LeftOver.Forget();
        }

        private static Dictionary<string, float[]> Stand(float x0, float x1) => new Dictionary<string, float[]> { ["P0"] = new[] { x0, 5f }, ["P1"] = new[] { x1, 5f } };

        // held-casts-versus 2027-01-01_01-45-00
        [Test]
        private static void AWizardThatAStepMovedAndLeftThereIsNamedWithThatStep()
        {
            LeftOver.Forget();
            T.Equal("", LeftOver.Stand("beats", "Arena", Stand(0f, 9f)), "the first step");
            T.Equal("", LeftOver.Stand("beside", "Arena", Stand(1f, 9f)), "a step or two is no other place");
            const string moved = "P1 at 1.2|5.0, 1.2 from P0 (at first 9.0|5.0; moved in beside)";
            T.Equal(moved, LeftOver.Stand("in-hand", "Arena", Stand(0f, 1.2f)), "right after it");
            T.Equal(moved, LeftOver.Stand("after", "Arena", Stand(0f, 1.2f)), "still the step that moved it, not the last one");
            T.Equal($"made 3 [the step began with {moved}]", LeftOver.Beside("made 3"), "a check that failed");
            LeftOver.Begins(Wears("Dash"));
            LeftOver.Begins(Wears("BubbleDash"));
            T.Equal($"made 3 [the step began with P0 arcana 1 BubbleDash (at first Dash); {moved}]", LeftOver.Beside("made 3"), "with what it wears");
            T.Equal("", LeftOver.Stand("last", "Arena", Stand(0f, 9f)), "put back");
            LeftOver.Forget();
        }

        [Test]
        private static void AnotherLevelHasPlacesOfItsOwn()
        {
            LeftOver.Forget();
            LeftOver.Stand("one", "Arena", Stand(0f, 9f));
            T.Equal("", LeftOver.Stand("two", "Fire", Stand(100f, 109f)), "a new level");
            T.Equal("P0 at 108.0|5.0, 1.0 from P1 (at first 100.0|5.0; moved in two)", LeftOver.Stand("three", "Fire", Stand(108f, 109f)), "and in it");
            LeftOver.Forget();
        }
    }
}
