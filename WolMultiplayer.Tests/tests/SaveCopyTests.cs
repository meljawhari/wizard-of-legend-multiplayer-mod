using System;
using System.IO;

namespace WolMultiplayer.Tests
{
    internal static class SaveCopyTests
    {
        private static void InFolder(Action<string, string, string> test)
        {
            string root = Path.Combine(Path.GetTempPath(), "wol-save-copy-" + Guid.NewGuid().ToString("N"));
            string source = Path.Combine(root, "save");
            Directory.CreateDirectory(source);
            try { test(source, Path.Combine(root, "copy"), Path.Combine(root, "done.txt")); }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        private static void TheSaveIsCopiedOnceAndStaysAsItWas() => InFolder((source, target, marker) =>
        {
            File.WriteAllText(Path.Combine(source, "a.dat"), "one");
            File.WriteAllText(Path.Combine(source, "b.dat"), "two");
            T.Equal(target, SaveCopy.Once(source, target, marker), "where the copy is");
            T.Equal("one two", File.ReadAllText(Path.Combine(target, "a.dat")) + " " + File.ReadAllText(Path.Combine(target, "b.dat")), "the copy");
            T.Equal("one", File.ReadAllText(Path.Combine(source, "a.dat")), "the save itself");
            File.WriteAllText(Path.Combine(source, "a.dat"), "later");
            T.Equal(null, SaveCopy.Once(source, target + "2", marker), "a second session");
            T.Check(!Directory.Exists(target + "2"), "no second copy");
        });

        [Test]
        private static void AReturnIsNoSessionOfItsOwn()
        {
            bool done = false;
            T.Check(!SaveCopy.IsDue(ref done, false, false), "at the title screen");
            T.Check(SaveCopy.IsDue(ref done, true, false), "a session begins");
            T.Check(!SaveCopy.IsDue(ref done, true, false), "once");
            for (int drop = 0; drop < 5; drop++)
            {
                T.Check(!SaveCopy.IsDue(ref done, false, true), "dials again");
                T.Check(!SaveCopy.IsDue(ref done, true, true) && !SaveCopy.IsDue(ref done, true, false), "is back");
            }
            T.Check(!SaveCopy.IsDue(ref done, false, false), "over");
            T.Check(SaveCopy.IsDue(ref done, true, false), "the next session");
        }

        // A save that was damaged after the first session had only the copy of before that one: all progress since was lost.
        [Test]
        private static void EveryLaterSessionHasItsCopyAndTheFirstStays() => InFolder((source, first, marker) =>
        {
            string save = Path.Combine(source, "a.dat"), later = first + "-session-";
            File.WriteAllText(save, "0");
            SaveCopy.Once(source, first, marker);
            T.Equal(null, SaveCopy.Again(source, later, "0", marker, 2), "as in the first copy");
            File.WriteAllText(save, "1");
            T.Equal(later + "1", SaveCopy.Again(source, later, "1", marker, 2), "progress since");
            T.Equal(null, SaveCopy.Again(source, later, "2", marker, 2), "nothing new: no older one is pushed out for it");
            File.WriteAllText(Path.Combine(later + "1", "mine.txt"), "the player's own");
            foreach (string time in new[] { "3", "4", "5" })
            {
                File.WriteAllText(save, time);
                T.Equal(later + time, SaveCopy.Again(source, later, time, marker, 2), "a copy");
            }
            T.Equal("0", File.ReadAllText(Path.Combine(first, "a.dat")), "the copy of before the first session");
            T.Check(!Directory.Exists(later + "3"), "only the newest two stay");
            T.Equal("4 5", File.ReadAllText(Path.Combine(later + "4", "a.dat")) + " " + File.ReadAllText(Path.Combine(later + "5", "a.dat")), "those");
            T.Check(File.Exists(Path.Combine(later + "1", "mine.txt")) && !File.Exists(Path.Combine(later + "1", "a.dat")), "what the player put there stays");
        });

        [Test]
        private static void HalfALaterCopyPushesNothingOut() => InFolder((source, first, marker) =>
        {
            string save = Path.Combine(source, "a.dat"), later = first + "-session-";
            File.WriteAllText(save, "1");
            SaveCopy.Again(source, later, "1", marker, 1);
            File.WriteAllText(save, "2");
            using (new FileStream(save, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                T.Throws<IOException>(() => SaveCopy.Again(source, later, "2", marker, 1), "a file that the game holds open");
            T.Equal("1", File.ReadAllText(Path.Combine(later + "1", "a.dat")), "the whole one stays");
            T.Check(!Directory.Exists(later + "2") && !Directory.Exists(later + "2.part"), "and no half one");
        });

        [Test]
        private static void NothingToCopyIsNotTakenForDone() => InFolder((source, target, marker) =>
        {
            T.Equal(null, SaveCopy.Once(source, target, marker), "an empty folder");
            T.Equal(null, SaveCopy.Once(source + "-none", target, marker), "no folder");
            T.Check(!File.Exists(marker) && !Directory.Exists(target), "the next session tries again");
        });

        [Test]
        private static void ACopyThatBreaksOffIsTriedAgain() => InFolder((source, target, marker) =>
        {
            string file = Path.Combine(source, "a.dat");
            File.WriteAllText(file, "one");
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                T.Throws<IOException>(() => SaveCopy.Once(source, target, marker), "a file that the game holds open");
            T.Check(!File.Exists(marker), "not done");
            T.Equal(target + "2", SaveCopy.Once(source, target + "2", marker), "the next session");
        });
    }
}
