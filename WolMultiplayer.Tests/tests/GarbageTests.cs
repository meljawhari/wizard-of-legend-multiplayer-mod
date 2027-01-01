// What the mod does in every frame or for every input must leave no garbage behind: the game stands still while it is collected.
// Diagnostics/GarbageMeter.cs: who makes it.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class GarbageTests
    {
        private const int Frames = 1000;

        private static long BytesOf(Action frame)
        {
            for (int i = 0; i < 3; i++) frame(); // the first time makes what is kept
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++) frame();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        private static readonly Func<int, bool> Nobody = slot => false, Everybody = slot => true;

        [Test]
        private static void HitsThatNobodyWaitsForCostNothing()
        {
            var none = new HeldHits();
            var waits = new HeldHits();
            waits.Add(new WizardHit { Slot = 1 }, 5f);
            T.Equal(0L, BytesOf(() =>
            {
                if (none.Take(Nobody, 5f, out _) || waits.Take(Everybody, 5.1f, out _)) throw new InvalidOperationException("taken");
            }), "bytes in 1000 frames");
        }

        [Test]
        private static void AnEnemyThatOnlyGoesOnCostsNothing()
        {
            var first = new EnemyStateEntry { Id = 7, State = "Chase", StateSeq = 3, AgeMs = 10 };
            var track = new EnemyTrack(1, first, 5f);
            T.Check(track.NextState(-1, 5.1f, out var shown) && shown.Entry.StateSeq == 3, "its first state");
            var next = first;
            next.State = "Attack";
            next.StateSeq = 4;
            track.Receive(2, next, 5.05f);
            T.Check(track.Awaits(4) && !track.Awaits(5), "the next one waits");
            T.Check(track.Following(3, out var following) && following.State == "Attack" && !track.Following(4, out _), "and follows the first");
            T.Equal(0L, BytesOf(() =>
            {
                if (!track.NextState(3, 5.1f, out _) || track.NextState(4, 5.1f, out _)) throw new InvalidOperationException("another state");
                track.PositionAt(5.1f, out _, out _);
            }), "bytes in 1000 frames");
        }

        [Test]
        private static void PressesThatWereAnsweredCostNothing()
        {
            var presses = new OwnPresses();
            var news = new StunnedInput();
            T.Equal(0L, BytesOf(() =>
            {
                if (presses.Next(news, 9, false, 5f, out _) != OwnPresses.Step.None) throw new InvalidOperationException("a step");
            }), "bytes in 1000 frames");
        }

        [Test]
        private static void NewsThatStillWaitsCostsNothing()
        {
            var news = new EarlyNews<int>();
            for (int i = 0; i < 3; i++) news.Add(i, 5f);
            T.Equal(0L, BytesOf(() =>
            {
                if (news.Take(5.1f, _ => Arrival.ToCome).Count > 0) throw new InvalidOperationException("nobody is here");
                news.Show(5.1f, _ => false);
            }), "bytes in 1000 frames");
            T.Equal(3, news.Count, "all wait on");
        }

        [Test]
        private static void HitNumbersCostNoMoreThanTheirMessage()
        {
            var hits = new List<HitNumber> { new HitNumber { Target = 7, Damage = 300, Size = 9 } };
            var looks = new List<HitLook> { new HitLook { Enemy = 7, Element = 1 } };
            int message = HitNumbersWire.Write(1, hits, looks).Length;
            long bytes = BytesOf(() => HitNumbersWire.Write(1, hits, looks));
            T.Check(bytes <= Frames * (message + 32L), $"{bytes} bytes for 1000 messages of {message}");
        }

        // The message goes to the network thread, so it has to be a new one each time. Nothing else has.
        [Test]
        private static void AnInputCostsNoMoreThanItsMessage()
        {
            var guest = new InputStreams();
            var host = new InputStreams();
            var queue = new PressQueue();
            var wizard = new InputState();
            var input = new InputState { Slot = 1, MoveVector = new Vector2(1f, 0f) };
            input.HeldButtons.Add("Skill0");
            int length = 0;
            long sent = BytesOf(() => { input.Seq++; length = guest.Pack(0, input, false).Length; });
            T.Check(sent <= Frames * (length + 32), $"{sent / Frames} bytes for a message of {length}");

            ushort seq = input.Seq;
            var messages = new Queue<byte[]>(Enumerable.Range(0, Frames + 3).Select(i => { input.Seq = ++seq; return guest.Pack(0, input, false); }));
            T.Equal(0L, BytesOf(() =>
            {
                var news = host.Take(messages.Dequeue(), 1, out var state) ?? throw new InvalidOperationException("old");
                queue.Move(wizard, state, news);
                queue.Add(news, 0);
                queue.Hold(wizard, state.HeldButtons);
            }), "bytes for 1000 that arrive");
            T.Check(wizard.HeldButtons.SetEquals(new[] { "Skill0" }) && wizard.Seq == seq, "and they arrived");
        }

        // The sets of the input are filled anew with the next message, and the wizard must not feel that before its turn.
        [Test]
        private static void WhatAWizardHoldsIsItsOwn()
        {
            var guest = new InputStreams();
            var host = new InputStreams();
            var queue = new PressQueue();
            var wizard = new InputState();
            var input = new InputState { Slot = 1, Seq = 1 };
            input.HeldButtons.Add("Skill0");
            host.Take(guest.Pack(0, input, false), 1, out var state);
            queue.Hold(wizard, state.HeldButtons);
            input.Seq = 2;
            input.HeldButtons.Clear();
            input.HeldButtons.Add("Skill3");
            host.Take(guest.Pack(0, input, false), 1, out state);
            T.Check(wizard.HeldButtons.SetEquals(new[] { "Skill0" }), "until the next is applied");
            queue.Hold(wizard, state.HeldButtons);
            T.Check(wizard.HeldButtons.SetEquals(new[] { "Skill3" }), "then that");
        }

        [Test]
        private static void ABadMessageLeavesNothingBehind()
        {
            var reader = new WireReader();
            var writer = new WireWriter();
            byte[] Text(string text) { writer.Begin().Write(text); return writer.Message(); }
            byte[] whole = Text("na\u00EFve"), cut = whole.Take(4).ToArray(); // ends in the middle of a letter
            for (int i = 0; i < 3; i++)
            {
                T.Throws<System.IO.EndOfStreamException>(() => reader.Over(cut).ReadString(), "cut");
                T.Equal("na\u00EFve", reader.Over(whole).ReadString(), "the next one is read as it is");
                T.Check(reader.AtEnd, "to its end");
                reader.Done();
            }
            writer.Begin().Write("this message failed");
            T.Equal(whole.Length, Text("na\u00EFve").Length, "nothing of the one before is in it");
        }

        [Test]
        private static void TheNameOfTheSceneIsTheNewOneAtOnce()
        {
            string before = UnityEngine.SceneManagement.SceneManager.Active;
            try
            {
                foreach (string scene in new[] { "Hub", "Fire", "Hub" })
                {
                    UnityEngine.SceneManagement.SceneManager.Active = scene;
                    T.Equal(scene, ActiveScene.Name, "at once");
                    T.Equal(scene, ActiveScene.Name, "and again");
                }
            }
            finally { UnityEngine.SceneManagement.SceneManager.Active = before; }
        }

        [Test]
        private static void AFileOfTheTestsIsReadOnlyWhenItMayHaveChanged()
        {
            DateTime now = DateTime.UtcNow; // stands still
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wol-unit-" + Guid.NewGuid() + ".txt");
            void Write(string text, double secondsAgo)
            {
                System.IO.File.WriteAllText(path, text);
                System.IO.File.SetLastWriteTimeUtc(path, now.AddSeconds(-secondsAgo));
            }
            try
            {
                var file = new WolMultiplayer.AutoTest.WatchedFile(path, () => now);
                T.Equal("", file.Read(), "not there yet");
                Write("1", 100);
                T.Equal("1", file.Read(), "there");
                int opened = file.Opened;
                for (int i = 0; i < 100; i++) file.Read();
                T.Equal(opened, file.Opened, "not opened again");
                Write("2", 50);
                T.Equal("2", file.Read(), "another text");

                // Two texts within the same moment carry the same time.
                System.IO.File.WriteAllText(path, "3");
                System.IO.File.SetLastWriteTimeUtc(path, now);
                T.Equal("3", file.Read(), "just written");
                System.IO.File.WriteAllText(path, "4");
                System.IO.File.SetLastWriteTimeUtc(path, now);
                T.Equal("4", file.Read(), "written again in the same moment");

                using (new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Write, System.IO.FileShare.None))
                    T.Equal("4", file.Read(), "while it is being written: what was there before");
                T.Equal("4", file.Read(), "afterwards");
                System.IO.File.Delete(path);
                T.Equal("", file.Read(), "gone");
            }
            finally { System.IO.File.Delete(path); }
        }

        [Test]
        private static void TheMeterSaysWhoMadeIt()
        {
            var meter = new GarbageMeter();
            T.Check(!meter.Due(100, 10, out _), "it begins");
            long used = 1 << 20;
            meter.Turn(used);
            for (int i = 0; i < 10; i++)
            {
                meter.Ran("small", used += 1024);
                meter.Ran("nothing", used);
                meter.Ran("big", used += 4096);
                meter.Turn(used += 5120);
            }
            meter.Ran("big", used = 1000); // collected meanwhile
            meter.Ran("small", used += 1024);
            T.Check(!meter.Due(109, 10, out _), "not yet");
            T.Check(meter.Due(111, 10, out var result), "now");
            T.Check(Math.Abs(result.All - 101 / 11f) < 0.01f && Math.Abs(result.Mod - 51 / 11f) < 0.01f, $"{result.All} and {result.Mod} KB/s");
            T.Equal("big 3.6, small 1", result.Most, "most first");
            T.Check(meter.Due(121, 10, out result) && result.All == 0f && result.Most == "", "and it begins anew");
        }

        [Test]
        private static void WhatTheGameMakesAtATestsBlowIsNotTheTests()
        {
            var meter = new GarbageMeter();
            meter.Due(100, 10, out _);
            long used = 1 << 20;
            meter.Turn(used);
            meter.GamesWork(used += 1024);              // the test, before the blow
            meter.PutAside("the game", used += 8192);
            meter.Ran("autotest", used += 2048);        // and after it
            meter.Ran("next", used += 1024);
            meter.GamesWork(used += 1024);              // a blow outside of every stage: what came before it is the game's
            meter.PutAside("the game", used += 8192);
            meter.Turn(used += 1024);
            T.Check(meter.Due(110, 10, out var result), "now");
            T.Equal("the game 1.6, autotest 0.3, next 0.1", result.Most, "a row of its own, and the test keeps what is its own");
            T.Check(Math.Abs(result.All - 2.2f) < 0.01f && Math.Abs(result.Mod - 0.4f) < 0.01f, $"all {result.All}, the mod's {result.Mod}");
            meter.Ran("autotest", used += 1024);
            T.Check(meter.Due(120, 10, out result) && Math.Abs(result.Mod - 0.1f) < 0.01f, "and it begins anew");
        }

        [Test]
        private static void HowBusyTheComputerWasInALongFrame()
        {
            var seen = new LoadHistory();
            T.Equal(0f, seen.Busy(0, 1), "nothing known yet");
            // Ten answers a second. Busy is 20 %, and 90 % from 1000 to 1300 ms.
            long idle = 0;
            for (int at = 0; at <= 2000; at += 100)
            {
                if (at > 0) idle += at > 1000 && at <= 1300 ? 10 : 80;
                seen.Add(at, idle, at);
            }
            void Is(float wanted, double from, double to, string what)
            {
                float busy = seen.Busy(from, to);
                T.Check(Math.Abs(busy - wanted) < 0.5f, $"{what}: {busy}");
            }
            Is(20, 450, 520, "calm");
            Is(90, 1050, 1250, "full");
            Is(90, 1110, 1170, "within one step");
            Is(20, 1950, 2080, "it has just ended: up to the last answer");
            Is(20, 2010, 2070, "all of it after the last answer: the step before");
            for (int at = 2100; at <= 12000; at += 100) seen.Add(at, idle += 50, at);
            Is(50, 11000, 11100, "old answers are gone");
        }

        // The answers are the watching thread's own: a gap says that it was held up as well.
        [Test]
        private static void HowLongTheWatchingThreadWasHeldUp()
        {
            var seen = new LoadHistory();
            T.Check(seen.LongestGap(0, 5000) == 0, "nothing known yet");
            foreach (int at in new[] { 0, 100, 200, 900, 1000, 1100 }) seen.Add(at, 0, at);
            foreach (var (what, from, to, gap) in new[]
            {
                ("on time", 1000, 1090, 100), ("held up in it", 150, 950, 700), ("it reaches into it", 850, 1050, 700), ("over before", 910, 1050, 100), ("still held up", 1050, 1900, 800),
            })
                T.Check(seen.LongestGap(from, to) == gap, $"{what}: {seen.LongestGap(from, to)}");
        }

        [Test]
        private static void TheMeterSaysWhoTakesTheTime()
        {
            const double TicksPerMs = 10000;
            var meter = new GarbageMeter(TicksPerMs);
            meter.Due(100, 10, out _);
            long clock = 5000000;
            for (int i = 0; i < 600; i++) // ten seconds: a frame of 16 ms, 3 of them the mod's
            {
                meter.Turn(clock);
                meter.Ran("quick", clock += 10000);
                meter.Ran("slow", clock += 20000);
                clock += 130000;
            }
            T.Check(meter.Due(110, 10, out var result), "now");
            T.Check(Math.Abs(result.Mod - 180) < 0.1f, $"{result.Mod} ms a second");
            T.Equal("slow 120, quick 60", result.Most, "most first");
        }
    }
}
