using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    // The words between the games of a scenario waited for the disk, and orders were lost (shots-apart 2026-12-30_21-03-30 L0 and -versus 21-04-48 L1).
    internal static class GamesShareTests
    {
        private static string NewName() => "wol-unit-" + Guid.NewGuid().ToString("N");

        [Test]
        private static void WhatOneGameWritesTheOtherReadsAtOnce()
        {
            string name = NewName();
            GamesShare writes = new GamesShare(name), reads = new GamesShare(name), another = new GamesShare(NewName());
            T.Check(!reads.Read(out string text) && text == "", "nobody has written yet: the file is asked");
            foreach (string said in new[] { "80|arm|0.51|243end", "", "gr\u00fcn \u5c71", new string('x', GamesShare.Room - 8) })
            {
                T.Check(writes.Write(said), "it fits");
                T.Check(reads.Read(out text) && text == said, $"{said.Length} letters are read as they were written");
                T.Check(reads.Read(out text) && text == said, "and once more");
            }
            T.Check(!another.Read(out _), "another name has nothing of it");
        }

        [Test]
        private static void ATextThatIsTooLongIsLeftToTheFile()
        {
            string name = NewName();
            GamesShare writes = new GamesShare(name), reads = new GamesShare(name);
            writes.Write("before");
            T.Check(reads.Read(out _), "read");
            T.Check(!writes.Write(new string('x', GamesShare.Room)), "too long");
            T.Check(!reads.Read(out string text) && text == "", "and not taken for the text before");
            T.Check(writes.Write("after") && reads.Read(out text) && text == "after", "the next one fits");
        }

        [Test]
        private static void NobodyReadsHalfAText()
        {
            string name = NewName();
            GamesShare writes = new GamesShare(name), reads = new GamesShare(name);
            string[] texts = Enumerable.Range(0, 7).Select(i => new string((char)('a' + i), 1 + i * 900)).ToArray();
            writes.Write(texts[0]);
            T.Check(reads.Read(out _), "the first one is read"); // from now on it always has one. A first look that met a writer put aside in the middle of it was counted as half a text here (3 of 20000)
            bool over = false;
            var writer = new Thread(() => { for (int i = 0; !Volatile.Read(ref over); i++) writes.Write(texts[i % texts.Length]); }) { IsBackground = true };
            writer.Start();
            int torn = 0, none = 0;
            for (int i = 0; i < 20000; i++)
                if (!reads.Read(out string text)) none++;
                else if (Array.IndexOf(texts, text) < 0) torn++;
            Volatile.Write(ref over, true);
            T.Check(Wait.End(writer, 10000), "the writer ends");
            T.Equal(0, torn, "texts of 20000 that nobody had written");
            T.Equal(0, none, "looks of 20000 that found nothing");
        }

        [Test]
        private static void AWriterThatStopsInTheMiddleIsNotRead()
        {
            string name = NewName();
            GamesShare writes = new GamesShare(name), reads = new GamesShare(name);
            writes.Write("before");
            T.Check(reads.Read(out string text) && text == "before", "read");
            writes.Begin();
            T.Check(reads.Read(out text) && text == "before", "whoever has read one keeps it");
            T.Check(!new GamesShare(name).Read(out text) && text == "", "for whoever looks for the first time there is none yet, and the file is asked");
            writes.Write("after");
            T.Check(reads.Read(out text) && text == "after", "the next one is whole again");
        }

        // With the file alone an order came as late as the disk.
        [Test]
        private static void TheWordsOfAScenarioDoNotWaitForTheDisk()
        {
            string code = File.ReadAllText(Path.Combine(Sources(), "StageFile.cs")), read = code.Substring(code.IndexOf("internal string Read()", StringComparison.Ordinal));
            T.Check(read.IndexOf("_shared.Read(", StringComparison.Ordinal) is int at && at > 0 && at < read.IndexOf("_file.Read()", StringComparison.Ordinal), "Read asks the memory first");
            T.Equal(2, Regex.Matches(code, @"_shared\.Write\(").Count, "Clear and Write write to it");
            T.Check(!code.Contains("Flush("), "and nobody waits for the disk");
        }

        // The step tries again, and the first try counted against it all the same: "proves nothing" for a step that had passed (orbs-alone-guest, mages-guest, gap-chess-guest).
        [Test]
        private static void AWaitThatIsTriedAgainIsNoneInVain()
        {
            var again = new Regex(@"Within\([^,]+, \(\) => (?<what>.+?)(?<not>, orNot: .*)?\);\r?\n\s*if \((?<then>.+)\) break;");
            T.Check(again.Match("Within(1f, () => A());\n if (A()) break;") is { Success: true } bad && Counts(bad), "the guard finds one");
            foreach (string file in Directory.GetFiles(Sources(), "*.cs"))
                foreach (Match wait in again.Matches(File.ReadAllText(file)))
                    T.Check(!Counts(wait), $"{Path.GetFileName(file)}: Within(.., () => {wait.Groups["what"].Value}) is tried again if it does not come: say so with orNot, and let the last try be judged");

            static bool Counts(Match wait) => !wait.Groups["not"].Success && wait.Groups["what"].Value == wait.Groups["then"].Value;
        }

        private static string Sources()
        {
            string? root = SuiteTests.Root();
            if (root == null) T.Skip("needs the repository");
            return Path.Combine(root!, "WolMultiplayer", "AutoTest");
        }
    }
}
