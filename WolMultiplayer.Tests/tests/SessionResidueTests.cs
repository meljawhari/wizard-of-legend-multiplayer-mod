// How the memory of the mod before a session is compared with that after it (SessionResidue). The game asks the same at the title screen (TitleTwice).
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class SessionResidueTests
    {
        private static Dictionary<string, string> One(string value) => new Dictionary<string, string> { { "PropSync._news", value } };

        [Test]
        private static void WhatIsNeitherAsBeforeNorAsWithThePatchesIsLeft()
        {
            T.Equal(0, SessionResidue.Of(One("0[]"), One("0[]"), One("3[a,b,c]")).Count, "as before the session");
            T.Equal(0, SessionResidue.Of(One("3[a,b,c]"), One("0[]"), One("3[a,b,c]")).Count, "filled once, as the patches came in");
            T.Equal("PropSync._news: 0[] -> 1[News]", SessionResidue.Of(One("1[News]"), One("0[]"), One("3[a,b,c]")).Single(), "news of the last floor");
            T.Equal(1, SessionResidue.Of(One("1[News]"), One("0[]")).Count, "without patches");
        }

        // roles 2026-12-29_17-21-35: the look with the patches came when the guest was in already.
        [Test]
        private static void WhatHasNothingInItIsNotLeftBehind()
        {
            foreach (string value in new[] { "False", "0", "none", "0[]", "", "4[-1,-1,-1,-1]", "2[LoadoutClaim{_picked=0[];_relic=;_swaps=False;},LoadoutClaim{_picked=0[];_relic=;_swaps=False;}]" })
                T.Check(SessionResidue.IsBlank(value), value);
            foreach (string value in new[] { "True", "7", "3", "1[News]", "PlayerStart", "4[0,0,12,0]", "LoadoutClaim{_picked=0[];_relic=PlayerStart;_swaps=False;}" })
                T.Check(!SessionResidue.IsBlank(value), value);
        }

        // Of two long lists that began alike, the log showed the same 150 letters twice.
        [Test]
        private static void ALongOneIsShownWhereItDiffers()
        {
            string alike = new string('a', 400);
            string line = SessionResidue.Of(One(alike + "_due=True;"), One(alike + "_due=False;")).Single();
            T.Check(line.Contains("_due=False;") && line.Contains("_due=True;") && line.Length < 400, line);
        }

        [Test]
        private static void ATimeThatIsOverIsNothingButOneToComeIs()
        {
            T.Check(SessionResidue.Same("Wait{At=-1;On=False;}", "Wait{At=past;On=False;}"), "begun in the session");
            T.Check(!SessionResidue.Same("Wait{At=-1;On=False;}", "Wait{At=past;On=True;}"), "but it still waits");
            T.Check(!SessionResidue.Same("0[]", "1[past]"), "a list with a time in it is not empty");
            T.Check(!SessionResidue.Same("-1", "812.5"), "a time to come");
            var span = new SessionResidue.Span { From = 40, To = 90 };
            T.Check(span.Has(40) && span.Has(90) && !span.Has(39.9) && !span.Has(90.1), "from the first look to the last");
        }

        [Test]
        private static void ItSeesWhatHangsOnAStaticAndLeavesOutWhatHasAReason()
        {
            var memory = SessionResidue.Memory(typeof(SessionResidueTests).Assembly);
            T.Check(memory.Count > 100, $"{memory.Count} statics of the classes that are tested here");
            T.Check(!memory.Keys.Any(SessionResidue.Harmless.ContainsKey), "those with a reason are not looked at");
            T.Check(memory.Values.Any(value => value.Contains("{")), "objects are looked into");
        }
    }
}
