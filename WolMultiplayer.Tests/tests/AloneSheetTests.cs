// What the scenarios alone and roles hold side by side: the game with the mod's patches in and taken out.
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class AloneSheetTests
    {
        private static Dictionary<string, string> Whole(bool couch)
        {
            var sheet = new Dictionary<string, string>();
            // Whatever is asked for is said by what an empty sheet lacks; a value that is wanted is named there once it is another one.
            for (int round = 0; round < 3; round++)
                foreach (string line in AloneSheet.Missing(sheet, couch))
                {
                    string key = line.Split(' ')[0];
                    sheet[key] = line.Contains("not \"") ? line.Split('"')[3] : "something";
                }
            return sheet;
        }

        [Test]
        private static void ASheetThatLacksSomethingIsNoProof()
        {
            foreach (bool couch in new[] { false, true })
            {
                var sheet = Whole(couch);
                T.Equal("", string.Join("; ", AloneSheet.Missing(sheet, couch)), "a whole sheet, couch: " + couch);
                foreach (string key in sheet.Keys.ToList())
                {
                    string was = sheet[key];
                    sheet.Remove(key);
                    T.Equal(1, AloneSheet.Missing(sheet, couch).Count, "without " + key);
                    sheet[key] = "0";
                    T.Equal(1, AloneSheet.Missing(sheet, couch).Count, "0 as " + key);
                    sheet[key] = was;
                }
            }
            T.Check(Whole(true).Count > Whole(false).Count, "two at one computer have more to show");
            T.Check(AloneSheet.Missing(Whole(false), true).Count > 5, "the sheet of one player does not do for two");
        }

        [Test]
        private static void OnlyWhatIsOnPurposeMayDiffer()
        {
            var with = new Dictionary<string, string> { { "gold", "50" }, { "hurt", "10" }, { "title.entry-of-the-mod", "there" } };
            var without = new Dictionary<string, string> { { "gold", "50" }, { "hurt", "10" } };
            T.Equal("", string.Join("; ", AloneSheet.Differences(with, without)), "the way into an online game");
            without["hurt"] = "12";
            with["extra"] = "x";
            T.Equal("extra: \"x\", without \"(none)\"; hurt: \"10\", without \"12\"", string.Join("; ", AloneSheet.Differences(with, without)), "a value, and a line that only one has");
        }

        [Test]
        private static void APatchThatStepsInWithoutASessionIsNamed()
        {
            string[] places = { "A.Ran|5|ran", "A.Kept|6|false", "A.Kept|9|false", "B.Gave#2|7|sets.__result", "C.Let|8|true", "InputInjector.Any|9|false", "D.Never|1|false",
                "Spectate.DeathFinalizer|3|sets.__exception" };
            byte[] did = { 1, 1, 1, 1, 1, 1, 0, 1 };
            T.Equal("A.Kept false, B.Gave#2 sets", string.Join(", ", AloneSheet.Interfered(did, places)), "each once, those with a reason not");
        }

        // alone-couch 2026-12-29_18-20-28: the knight's blow was a critical one in one of three rounds, and that line differed.
        [Test]
        private static void TheEnemysBlowIsWithoutDice()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string code = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "WolMultiplayer", "AutoTest", "AloneScript.cs"));
            int At(string what) => code.IndexOf(what, System.StringComparison.Ordinal);
            T.Check(At("AddMod(StatData.critChStr") > 0 && At("AddMod(StatData.critChStr") < At("Enemy.Spawn("), "no critical blows before the enemy is there");
            T.Check(At("RemoveMod(StatData.critChStr") > At("yield return Struck("), "taken off after its blow: the game keeps it for all later enemies");
            T.Check(At("invulnerable = true; // until the bars") > 0 && At("invulnerable = true; // until the bars") < At("couch.bars-after-a-blow"), "the bars show one blow only");
        }

        [Test]
        private static void EveryExceptionHasAReason()
        {
            foreach (var row in AloneSheet.OnPurpose.Concat(AloneSheet.PatchesOnPurpose)) T.Check(row.Value.Length > 20 && row.Key.Contains("."), row.Key);
        }
    }
}
