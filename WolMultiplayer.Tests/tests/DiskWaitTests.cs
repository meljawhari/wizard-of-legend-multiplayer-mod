using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using WolMultiplayer.AutoTest;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    // The game's thread stood still for up to 2 s while it waited for the disk (spells-lightning 2026-12-30_17-24-43, 302.2 s).
    internal static class DiskWaitTests
    {
        // A disk that does not answer before it is let go.
        private sealed class SlowDisk : StringWriter
        {
            internal readonly ManualResetEvent Answers = new ManualResetEvent(false);
            internal string Lying = ""; // what is there if the game is killed now
            internal bool Closed, Full;

            public override void Write(char[] buffer, int index, int count)
            {
                Answers.WaitOne();
                if (Full) throw new IOException("full");
                base.Write(buffer, index, count);
            }

            public override void Flush() => Lying = ToString();

            protected override void Dispose(bool disposing)
            {
                Lying = ToString();
                Closed = true;
            }
        }

        [Test]
        private static void WhoWritesDoesNotWaitForTheDisk()
        {
            var disk = new SlowDisk();
            var file = new WrittenBehind("test", () => disk);
            for (int i = 0; i < 20000; i++) file.Write(i + "\n"); // more than its room
            file.Flush();
            file.Write("end\n");
            file.Close();
            T.Check(!file.IsWritten(20), "the disk still holds it");
            disk.Answers.Set();
            T.Check(Wait.Until(() => file.IsWritten(20), 10000), "all is written");
            T.Equal(string.Concat(Enumerable.Range(0, 20000).Select(i => i + "\n")) + "end\n", disk.Lying, "all of it, in order");
            T.Check(disk.Closed, "closed");
        }

        [Test]
        private static void EachLineOfTheLogIsThereWithoutAFlush()
        {
            var disk = new SlowDisk();
            var log = new WrittenBehind("test", () => disk, log: true);
            disk.Answers.Set();
            log.WriteLine("the last words");
            T.Check(Wait.Until(() => disk.Lying == "the last words" + Environment.NewLine, 10000), "a game that is killed now leaves them");
            // Flush itself waits two seconds, which can be too short on a full computer; one that did not wait would come back long before the disk is free.
            Wait.IsQuick(1, "a Flush that came back before all was there", () =>
            {
                disk.Answers.Reset();
                log.WriteLine("and more");
                var frees = new Thread(() => { Thread.Sleep(50); disk.Answers.Set(); }) { IsBackground = true };
                string before = disk.Lying;
                frees.Start();
                log.Flush();
                string after = disk.Lying;
                T.Check(Wait.End(frees, 10000), "the disk is free again");
                T.Check(Wait.Until(() => disk.Lying == before + "and more" + Environment.NewLine, 10000), "it is there in the end");
                return after == disk.Lying ? 0 : 1;
            });
            T.Equal("the last words" + Environment.NewLine + "and more" + Environment.NewLine, disk.Lying, "Flush comes back once all is there");
            log.Close();
        }

        [Test]
        private static void AFullDiskIsToldToWhoWritesARecordingAndNotToWhoSaysSomething()
        {
            foreach (bool log in new[] { false, true })
            {
                var disk = new SlowDisk { Full = true };
                disk.Answers.Set();
                var file = new WrittenBehind("test", () => disk, log);
                file.Write("a");
                try { file.Flush(); } catch (IOException) when (!log) { }
                T.Check(!file.IsWritten(10000), "not written");
                bool thrown = false;
                bool Thrown()
                {
                    try { file.Write("b"); } catch (IOException) { thrown = true; }
                    return thrown;
                }
                if (log) for (int i = 0; i < 20; i++) { Thrown(); Thread.Sleep(5); }
                else Wait.Until(Thrown, 10000); // its thread may not have come to the disk yet
                T.Equal(!log, thrown, log ? "the log" : "a recording");
            }
        }

        [Test]
        private static void AFileThatCannotBeOpenedIsToldToo()
        {
            var file = new WrittenBehind("test", () => throw new UnauthorizedAccessException());
            T.Check(!file.IsWritten(10000), "not written");
            string reason = "";
            Wait.Until(() =>
            {
                try { file.Write("b"); } catch (IOException e) { reason = e.Message; }
                return reason != "";
            }, 10000);
            T.Equal("UnauthorizedAccessException", reason, "with its reason");
        }

        private static bool Written(string path, string text)
        {
            try { File.WriteAllText(path, text); return true; }
            catch (IOException) { return false; }
        }

        [Test]
        private static void WhatAnotherGameWroteIsReadAsBefore()
        {
            string path = Path.GetTempFileName();
            File.Delete(path);
            try
            {
                var file = new ReadBehind(path);
                T.Equal("", file.Read(), "not there yet");
                // A Read waits 20 ms for the other thread, which a full computer now and then does not let run for that long. One that gives the text of the frame before gives it every time.
                Wait.IsQuick(25, "texts of 50 that came a Read later", () =>
                {
                    int late = 0;
                    for (int i = 0; i < 50; i++)
                    {
                        string text = "text " + i;
                        T.Check(Wait.Until(() => Written(path, text), 10000), "written"); // the other thread may still have it open
                        if (file.Read() == text) continue;
                        late++;
                        T.Check(Wait.Until(() => file.Read() == text, 10000), text + " is read");
                    }
                    return late;
                });
                file.Forget("own");
                T.Check(Wait.Until(() => file.Read() == "text 49", 10000), "looked at anew");
                File.Delete(path);
                T.Check(Wait.Until(() => file.Read() == "", 10000), "deleted");
            }
            finally { File.Delete(path); }
        }

        // One that answers until it is told not to. The thread of ReadBehind may come to it later than the test ends, also when that failed: it is let go then and never disposed.
        // Disposed, it ended the process and with it whichever test ran next (merge checks of 969 and 970).
        private sealed class SilentDisk : IDisposable
        {
            internal readonly ManualResetEvent Answers = new ManualResetEvent(true);
            public void Dispose() => Answers.Set();
        }

        [Test]
        private static void WhoAsksInEveryFrameDoesNotStandStillWithTheDisk()
        {
            using var disk = new SilentDisk();
            var answers = disk.Answers;
            string there = "1";
            var file = new ReadBehind(() => { answers.WaitOne(); return there; });
            T.Equal("1", file.Read(), "the disk answers");
            answers.Reset();
            there = "2";
            long shortest = long.MaxValue; // the computer may be full, so the best of some
            for (int i = 0; i < 10; i++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                T.Equal("1", file.Read(), "what the last look found");
                shortest = Math.Min(shortest, clock.ElapsedMilliseconds);
            }
            T.Check(shortest < 250, $"{shortest} ms");
            answers.Set();
            T.Check(Wait.Until(() => file.Read() == "2", 10000), "it answers again");
        }

        // Without the fix every one of these reads waited half a second: a read after a pause does so once, and by its own length the next one came after a pause too
        // (merge check of 961: the best of ten took 523 ms).
        [Test]
        private static void AReadAfterAPauseWaitsForASilentDiskOnlyOnce()
        {
            using var disk = new SilentDisk();
            var answers = disk.Answers;
            var file = new ReadBehind(() => { answers.WaitOne(); return "1"; });
            T.Check(Wait.Until(() => file.Read() == "1", 10000), "the disk answers");
            answers.Reset();
            Thread.Sleep(300);
            file.Read(); // this one may wait
            T.Check(BestOfTen(file) < 250, "the next ones after a pause");
            answers.Set();
        }

        // The same for who has read something newer from another file: what he gets here is older until this file has been looked at.
        [Test]
        private static void WhoHasReadSomethingNewerElsewhereWaitsForASilentDiskOnlyOnce()
        {
            using var disk = new SilentDisk();
            var answers = disk.Answers;
            var file = new ReadBehind(() => { answers.WaitOne(); return "1"; });
            T.Check(Wait.Until(() => file.Read() == "1", 10000), "the disk answers");
            var other = new ReadBehind(() => "2");
            T.Check(Wait.Until(() => other.Read() == "2", 10000), "read later, from another file");
            answers.Reset();
            file.Read();
            T.Check(BestOfTen(file) < 250, "the next ones");
            answers.Set();
        }

        private static long BestOfTen(ReadBehind file)
        {
            long shortest = long.MaxValue; // the computer may be full
            for (int i = 0; i < 10; i++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                file.Read();
                shortest = Math.Min(shortest, clock.ElapsedMilliseconds);
            }
            return shortest;
        }

        // Each fault but a refused access got out of the thread and ended the game.
        [Test]
        private static void AFaultOfTheDiskEndsNothingAndIsToldOnce()
        {
            var told = new List<string>();
            var before = ReadBehind.Told;
            ReadBehind.Told = what => { lock (told) told.Add(what); throw new InvalidOperationException("one who listens and fails"); };
            int Count(string what) { lock (told) return told.Count(t => t.Contains(what)); }
            try
            {
                foreach (var (fault, lasts) in new (Exception, bool)[]
                {
                    (new ObjectDisposedException("fault-1"), false), (new IOException("fault-2"), false), (new NotSupportedException("fault-3"), false),
                    (new UnauthorizedAccessException("fault-4"), true), // that is told only if it lasts
                })
                {
                    Exception? now = null;
                    string there = "1";
                    var file = new ReadBehind(() => now == null ? there : throw now);
                    T.Check(Wait.Until(() => file.Read() == "1", 10000), "it can be read");
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    Volatile.Write(ref now, fault);
                    T.Check(Wait.Until(() => { T.Equal("1", file.Read(), "what was found last"); return Count(fault.Message) == 1; }, 10000), fault.GetType().Name + " is told");
                    if (lasts) T.Check(clock.ElapsedMilliseconds >= 990, "not at once: it may be being deleted");
                    for (int i = 0; i < 5; i++) file.Read();
                    T.Equal(1, Count(fault.Message), "once");
                    there = "2";
                    Volatile.Write(ref now, null);
                    T.Check(Wait.Until(() => file.Read() == "2", 10000), "and read again");
                }
            }
            finally { ReadBehind.Told = before; }
        }

        // Each of these reaches the disk on the thread of the game. A new one goes through WrittenBehind, WriteBehind, ReadBehind or BackgroundSave, or stands here with its reason.
        private static readonly Dictionary<string, string> Allowed = new Dictionary<string, string>
        {
            ["Diagnostics/PatchMarks.cs"] = "as the test ends", ["Diagnostics/SyncRecorder.cs"] = "on the threads of WrittenBehind and BackgroundSave",
            ["ConnectionHud.cs"] = "four small pictures, once", ["Plugin.cs"] = "as the game starts", ["SaveCopy.cs"] = "as the game starts",
            ["AutoTest/CastAfterStunProof.cs"] = "the game stands still there on purpose", ["AutoTest/LobbyProof.cs"] = "the game stands still there on purpose",
            ["AutoTest/CatalogDump.cs"] = "no play", ["AutoTest/ChestProof.cs"] = "deletes as the test begins", ["AutoTest/JoinStateProof.cs"] = "deletes as the test begins",
            ["AutoTest/StoreStockProof.cs"] = "deletes as the test begins", ["AutoTest/GuardsProof.cs"] = "reads a recording of its own once",
            ["AutoTest/MenuMomentsProof.cs"] = "its plan, before and after play", ["AutoTest/MomentsRandomProof.cs"] = "its plan, before and after play",
            ["AutoTest/ClearViewProof.cs"] = "on the thread of BackgroundSave", ["AutoTest/ClearViewWhoProof.cs"] = "on the thread of BackgroundSave", ["AutoTest/GameplayClips.cs"] = "on the thread of BackgroundSave", ["AutoTest/FeelProof.cs"] = "a list in the program itself", ["AutoTest/Picture.cs"] = "before the first picture", ["AutoTest/SaveLedger.cs"] = "the save is judged at the end",
            ["AutoTest/SaveSandbox.cs"] = "before and after play", ["AutoTest/SceneSkipProof.cs"] = "the time of the save, between scenes", ["AutoTest/SettingsSmokeProof.cs"] = "no play",
            ["AutoTest/StageFile.cs"] = "the last words of a game that failed", ["AutoTest/WatchedFile.cs"] = "on the thread of ReadBehind", ["AutoTest/WriteBehind.cs"] = "on its thread",
        };

        [Test]
        private static void NobodyWaitsForTheDiskInPlay()
        {
            string mod = Path.Combine(HarnessTests.Repository(), "WolMultiplayer");
            var asks = new Regex(@"(?<![\w.])(System\.IO\.)?(File|Directory)\.[A-Z]\w+\(|StageFile\.Remove\(|new (System\.IO\.)?(FileStream|StreamWriter|StreamReader|FileInfo|DirectoryInfo|WatchedFile)\(");
            var found = Directory.GetFiles(mod, "*.cs", SearchOption.AllDirectories)
                .Select(f => new { Name = f.Substring(mod.Length + 1).Replace('\\', '/'), Path = f })
                .Where(f => !f.Name.StartsWith("bin/") && !f.Name.StartsWith("obj/") && !f.Name.StartsWith("lib/"))
                .Where(f => File.ReadAllLines(f.Path).Any(line => asks.IsMatch(line.Split(new[] { "//" }, StringSplitOptions.None)[0])))
                .Select(f => f.Name).ToList();
            T.Equal("", string.Join(", ", found.Where(f => !Allowed.ContainsKey(f) && f != "AutoTest/ReadBehind.cs")), "files that may wait for the disk in play");
            T.Equal("", string.Join(", ", Allowed.Keys.Where(f => !found.Contains(f))), "allowed, and they do not any more");
        }
    }
}
