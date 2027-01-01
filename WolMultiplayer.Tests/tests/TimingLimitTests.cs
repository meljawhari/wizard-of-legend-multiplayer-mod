// The edges of everything that counts inputs, messages or time: exactly at the limit, and one beyond.
// Found like those in WireLimitTests.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class TimingLimitTests
    {
        // Every sequence number is tried over the end of its counter too.
        private static readonly ushort[] Starts = { 1000, 65530, 32760, 5 };

        private static byte[] Numbered(int number) => new[] { (byte)number, (byte)(number >> 8), (byte)9 };

        // A full computer does not let another thread run for seconds. Whoever waits for one asks until it is there, with Wait.Until, Take or End (Patience.cs), whose time stands still meanwhile.
        // Found so far: one Read that wanted the new text within 20 ms set a good package aside (DiskWaitTests, 2026-12-30).
        // Not seen here: a wait inside of what a test calls, as that very Read has one. Whoever calls such a thing asks it again until it is there.
        // What only looks as if: file, the words of the line, and why it may.
        private static readonly (string File, string Words, string Why)[] MayCountRealTime =
        {
            ("Workers.cs", "_over.Wait(5000)", "the worker has ended, and only its last words may be missing; the tests of the tools take this file in without Patience.cs"),
            ("tests/DiskWaitTests.cs", "T.Check(!file.IsWritten(10000)", "comes back with the fault, and what follows asks until it is told"),
            ("tests/RunnerTests.cs", "while (!there.WaitOne(100))", "one look of many"),
            ("tests/RunnerTests.cs", "Wait.ForProgram(() => run.Join(200)", "one look of many"),
            ("tests/TcpTransportTests.cs", "early.Wait(1000)", "time for what must not come"),
            ("tests/UdpTransportTests.cs", "while (Answers == before && clock", "asks 40 times"),
        };

        [Test]
        private static void NobodyGivesAnotherThreadAMomentOfRealTime()
        {
            string tests = System.IO.Path.Combine(HarnessTests.Repository(), "WolMultiplayer.Tests");
            var asks = new System.Text.RegularExpressions.Regex(
                @"\.(Join|Wait|WaitOne|IsWritten)\(\d{3,}\)" // one wait, and what it says is believed
                + @"|(while|until).*\b(Elapsed\w*|TickCount\w*)\s*<" // a clock of its own
                + @"|using \(var \w+ = new UdpClient\(.*, 0\)\)\).*\.Port;"); // a port that is given back before it is used
            var used = new HashSet<string>();
            foreach (string path in System.IO.Directory.GetFiles(tests, "*.cs", System.IO.SearchOption.AllDirectories))
            {
                string name = path.Substring(tests.Length + 1).Replace('\\', '/');
                if (name.StartsWith("bin/") || name.StartsWith("obj/") || name == "tests/TimingLimitTests.cs") continue;
                foreach (string line in System.IO.File.ReadAllLines(path))
                {
                    if (!asks.IsMatch(line.Split(new[] { "//" }, StringSplitOptions.None)[0])) continue;
                    var may = MayCountRealTime.FirstOrDefault(m => m.File == name && line.Contains(m.Words));
                    T.Check(may.File != null, $"{name}: ask with Wait.Until, Take or End (Patience.cs), or say in MayCountRealTime why not: {line.Trim()}");
                    if (may.File != null) used.Add(may.Words);
                }
            }
            T.Equal("", string.Join(", ", MayCountRealTime.Where(m => !used.Contains(m.Words)).Select(m => m.Words)), "in the list and not there any more");
        }

        [Test]
        private static void OrderOfAStream()
        {
            foreach (ushort start in Starts)
            {
                foreach (var (step, newer) in new[] { (1, true), (255, true), (256, true), (300, true), (0, false), (-1, false), (-256, false), (-599, false), (-600, true) })
                {
                    var order = new StreamOrder();
                    T.Check(order.IsNewer(Numbered(start)), "the first");
                    T.Equal(newer, order.IsNewer(Numbered(start + step)), $"{start}, then {step} on");
                }
                var again = new StreamOrder();
                again.IsNewer(Numbered(start));
                again.Clear();
                T.Check(again.IsNewer(Numbered(start)), "after Clear anything is new");
            }
            var two = new StreamOrder();
            T.Check(two.IsNewer(new byte[] { 7, 0 }) && !two.IsNewer(new byte[] { 7, 0 }), "two bytes are a number");
            T.Check(two.IsNewer(new byte[] { 7 }), "one byte is for the reader to refuse");
        }

        [Test]
        private static void StunsAreKnownForThirtyTwoInputs()
        {
            foreach (ushort start in Starts)
            {
                var host = new StunnedInput();
                host.Record(start, true);
                host.Record(start, false);
                T.Equal(1u, host.Stunned, "the same input again changes nothing");
                host.Record((ushort)(start + 31), false);
                T.Equal(StunnedInput.Fate.Ignored, host.Of(start, false), "31 inputs ago");
                T.Equal(StunnedInput.Fate.Works, host.Of((ushort)(start + 1), false), "the one after it");
                T.Equal(StunnedInput.Fate.Works, host.Of((ushort)(start - 1), false), "32 inputs ago nothing is known");

                host = new StunnedInput();
                host.Record(start, true);
                host.Record((ushort)(start + 32), false);
                T.Equal(0u, host.Stunned, "32 further is another life");
                host.Record((ushort)(start + 31), true);
                T.Equal(1u, host.Stunned, "and so is one back");
                T.Equal((ushort)(start + 31), host.Newest, "newest");

                host = new StunnedInput();
                host.Record(start, false);
                host.Record((ushort)(start + 3), true);
                T.Equal(7u, host.Stunned, "inputs that were not met count as the one after them");
            }
        }

        [Test]
        private static void ThePlaceOfABlowAmongTheInputs()
        {
            foreach (ushort start in Starts)
            {
                ushort At(int inputs) => (ushort)(start + inputs);
                var guest = new StunnedInput();
                guest.Hear(start, 0);
                guest.Hit(At(-2));
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(At(-2), true), "met with the blow");
                T.Equal(StunnedInput.Fate.EndsStun, guest.Of(At(-1), true), "met after it");
                T.Equal(StunnedInput.Fate.CutShort, guest.OfOwn(At(-2), 1, true), "own, met with the blow");
                T.Equal(StunnedInput.Fate.EndsStun, guest.OfOwn(At(-1), 1, true), "own, met after it");
                T.Equal(StunnedInput.Fate.Works, guest.OfOwn(At(-1), 1, false), "own and free");
                guest.Hit(At(-1));
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(At(-1), true), "a blow one input later");
                T.Equal(StunnedInput.Fate.EndsStun, guest.OfOwn(At(1), 1, true), "own, and one input followed it");
                guest.Hit(At(-5));
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(At(-2), true), "an older blow that comes later moves nothing");
                T.Equal(StunnedInput.Fate.Wait, guest.Of(At(1), true), "not met yet, stunned here");
                T.Equal(StunnedInput.Fate.Works, guest.Of(At(1), false), "not met yet, free on both");
                guest.Hear(start, 1);
                T.Equal(StunnedInput.Fate.Wait, guest.Of(At(1), false), "not met yet, stunned there");
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(start, false), "the newest one was stunned");
                T.Equal(StunnedInput.Fate.Wait, guest.OfOwn(At(1), 1, true), "own, stunned there");
                guest.Hear(start, 2);
                T.Equal(StunnedInput.Fate.Works, guest.Of(At(1), false), "only the one before was stunned");
                T.Equal(StunnedInput.Fate.EndsStun, guest.OfOwn(At(1), 1, true), "own, free there again");
                T.Equal(StunnedInput.Fate.Works, guest.OfOwn(At(1), 1, false), "own, free on both");
                guest.Hit(start);
                T.Equal(StunnedInput.Fate.Wait, guest.OfOwn(At(1), 1, true), "own, a blow that no input followed yet");
                T.Equal(StunnedInput.Fate.Works, guest.OfOwn(At(-32), 1, true), "own, too long ago to know");

                // 31 inputs after the blow it still counts, 32 after it does not.
                guest = new StunnedInput();
                guest.Hear(start, 0);
                guest.Hit(start);
                guest.Hear(At(31), 0);
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(start, true), "31 inputs after the blow");
                guest = new StunnedInput();
                guest.Hear(start, 0);
                guest.Hit(start);
                guest.Hear(At(32), 0);
                T.Equal(StunnedInput.Fate.EndsStun, guest.Of(At(1), true), "32 inputs after it");
            }
            T.Equal(StunnedInput.Fate.Works, new StunnedInput().Of(5, true), "nothing heard at all");
        }

        [Test]
        private static void HitsAreToldApartForSixtyFour()
        {
            foreach (ushort start in Starts)
            {
                ushort At(int hits) => (ushort)(start + hits);
                var news = new HitNews();
                T.Check(news.IsNew(start) && !news.IsNew(start), "once");
                T.Check(news.IsNew(At(63)) && !news.IsNew(start), "63 later the first is still known");
                T.Check(news.IsNew(At(1)) && !news.IsNew(At(1)), "a late one, once");
                T.Check(news.IsNew(At(64)) && !news.IsNew(start), "64 before the newest is too old");
                news.Clear();
                T.Check(news.IsNew(At(-30)), "after Clear anything is new");
                T.Check(news.IsNew(At(34)) && !news.IsNew(At(-30)), "64 at once: the old ones are forgotten");
                T.Check(news.IsNew(At(-29)), "but 63 before was never there");
            }
        }

        [Test]
        private static void AHitIsRepeatedThreeTimes()
        {
            var news = new HitNews();
            news.Add(new WizardHit(), 10f);
            news.Add(new WizardHit(), 10f);
            int Sent(float now) { int sent = 0; news.Repeat(now, _ => sent++); return sent; }
            T.Equal(0, Sent(10.02f), "too soon");
            T.Equal(2, Sent(10f + HitNews.RepeatSec[0] + 0.001f), "first time");
            T.Equal(0, Sent(10.06f), "not again yet");
            T.Equal(2, Sent(10.101f), "second time");
            T.Equal(0, Sent(10.29f), "not again yet");
            T.Equal(2, Sent(10.301f), "third time");
            T.Equal(0, Sent(20f), "no more");
            news.Add(new WizardHit(), 0f);
            T.Equal(1, Sent(HitNews.RepeatSec[0]), "at the very moment");
            news.StopRepeating();
            T.Equal(0, Sent(20f), "stopped");
        }

        [Test]
        private static void AimsOfShots()
        {
            foreach (ushort start in Starts)
            {
                var aims = new ShotAims();
                bool Of(int skill, byte count, float now, out float x)
                {
                    bool known = aims.Of(skill, count, now, out var aim);
                    x = aim.x;
                    return known;
                }
                for (int i = 0; i < 100; i++) aims.Arrived((ushort)(start + i), new Vector2(i, 0f));
                byte[] Count(byte count) { var all = SkillCharges.NewCounts(); all[2] = count; return all; }
                aims.Hear(Count(16), (ushort)(start + 99), 1f);
                aims.Hear(Count(15), (ushort)(start + 90), 1.5f);
                T.Check(!Of(2, 16, 1.5f, out _), "more charges than the game has");
                aims.Hear(Count(14), (ushort)(start + 95), 2f);
                T.Check(Of(2, 15, 2f, out float x) && x == 95f, $"the shot from 15: input 95, not {x}");
                T.Check(Of(2, 15, 2f + ShotAims.FreshSec, out _), "as old as allowed");
                T.Check(!Of(2, 15, 2.501f, out _), "older");
                T.Check(!Of(2, 14, 2f, out _), "no shot from 14 yet");
                aims.Hear(Count(12), (ushort)(start + 97), 3f);
                T.Check(Of(2, 14, 3f, out x) && x == 97f && Of(2, 13, 3f, out x) && x == 97f, "two shots in one message");
                aims.Hear(Count(13), (ushort)(start + 98), 3.1f);
                T.Check(!Of(2, 13, 3.1f, out _) && Of(2, 14, 3.1f, out _), "a charge that came back is no shot");
                // Input 36 is the oldest that is remembered.
                aims.Hear(Count(12), (ushort)(start + 36), 4f);
                T.Check(Of(2, 13, 4f, out x) && x == 36f, "the oldest input");
                aims.Hear(Count(11), (ushort)(start + 35), 4f);
                T.Check(!Of(2, 12, 4f, out _), "an older one is forgotten");
                // One that never arrived: the aim of the one before it, if that is less than 64 inputs older.
                aims.Hear(Count(10), (ushort)(start + 162), 5f);
                T.Check(Of(2, 11, 5f, out x) && x == 99f, "63 inputs later");
                aims.Hear(Count(9), (ushort)(start + 163), 5f);
                T.Check(!Of(2, 10, 5f, out _), "64 inputs later");
            }
            var full = new ShotAims();
            full.Arrived(1, new Vector2(3f, 0f));
            var one = SkillCharges.NewCounts();
            one[0] = 2;
            full.Hear(one, 1, 1f);
            T.Check(full.Of(0, SkillCharges.Full, 1f, out var first) && first.x == 3f, "the first shot from full");
            T.Check(!full.Of(1, SkillCharges.Full, 1f, out _), "another arcana did not shoot");

            var last = new LastShot();
            T.Equal((ushort)0, last.Input, "no shot yet");
            last.Note(one, 5);
            last.Note(one, 6);
            T.Equal((ushort)5, last.Input, "the input of the shot, not a later one");
        }

        [Test]
        private static void CountsOfCharges()
        {
            T.Equal((byte)0, SkillCharges.Count(-1, 3), "below nothing");
            T.Equal((byte)0, SkillCharges.Count(0, 3), "none");
            T.Equal((byte)1, SkillCharges.Count(1, 3), "one");
            T.Equal(SkillCharges.Full, SkillCharges.Count(3, 3), "all");
            T.Equal((byte)254, SkillCharges.Count(254, 300), "most that can be told");
            T.Equal(SkillCharges.Full, SkillCharges.Count(255, 300), "more");
            T.Equal(SkillCharges.Full, SkillCharges.Count(400, 500), "many more");

            byte[] Of(byte count) { var all = SkillCharges.NewCounts(); all[0] = count; return all; }
            // A shot 0.25 s after another belongs to the same cast.
            var charges = new SkillCharges();
            charges.Hear(Of(3), 1f);
            charges.Hear(Of(2), 2f);
            charges.Hear(Of(1), 2.25f);
            T.Equal((byte)3, charges.AtCastStart(0, 2.25f), "shots of one cast");
            T.Equal((byte)1, charges.AtCastStart(0, 2.6f), "the cast is over");
            charges.Hear(Of(0), 2.6f);
            T.Equal((byte)1, charges.AtCastStart(0, 2.6f), "another cast");
            // Whether a charge came back can only be said when no news was missing.
            charges.Hear(Of(1), 2.64f);
            T.Check(charges.Regained(0), "came back, 0.04 s after the news before");
            charges.Hear(Of(1), 2.7f);
            T.Check(!charges.Regained(0), "nothing new");
            charges.Hear(Of(2), 2.8f);
            T.Check(!charges.Regained(0), "news was missing");

            // A difference is settled after 0.15 s.
            var other = new SkillCharges();
            other.Hear(Of(2), 1f);
            T.Check(!other.MustTake(0, 1, false, 1f), "differs since now");
            T.Check(!other.MustTake(0, 1, false, 1.125f), "for a moment");
            T.Check(other.MustTake(0, 1, false, 1.1875f), "for long");
            T.Check(!other.MustTake(0, 1, false, 1.2f), "told once, then counted anew");
            T.Check(!other.MustTake(0, 1, false, 1.4f, 0.25f), "with a guest's lead");
            T.Check(other.MustTake(0, 1, false, 1.65f, 0.25f), "and beyond it");
            T.Check(other.OwnCastCount(1, true, 2, 2, 10, 9, true, 1f) == null, "the host has not met the press");
            T.Equal(1, other.OwnCastCount(1, true, 1, 2, 11, 10, false, 1.1f) ?? -1, "met: one is left, one was shot here");
            T.Check(!other.MustTake(0, 1, true, 9f) && !other.MustTake(0, 2, false, 9f), "while casting, or the same");
        }

        [Test]
        private static void HeldPressesWait()
        {
            var queue = new PressQueue();
            var wizard = new InputState { Seq = 100 };
            InputStreams.Edge Edge(int seq, ushort pressed, ushort released, byte casts = 0) =>
                new InputStreams.Edge { Seq = (ushort)seq, Pressed = pressed, Released = released, Casts = casts };
            T.Check(queue.Count == 0 && queue.Met(50) == 50, "nothing waits");
            foreach (int start in new[] { 1000, 65535, 32767 })
            {
                queue.Clear();
                queue.Add(new List<InputStreams.Edge> { Edge(start, 0, 1), Edge(start + 1, 1, 0) }, 0);
                T.Equal((ushort)start, queue.NextSeq, "the oldest");
                T.Check(!queue.NextPresses, "it only lets go");
                T.Equal((ushort)(start - 1), queue.Met((ushort)(start + 5)), "met: all before the first that waits");
                T.Equal((ushort)(start - 1), queue.Met((ushort)start), "met: it is the newest itself");
                T.Equal((ushort)(start - 1), queue.Met((ushort)(start - 1)), "met: the newest is older");
                queue.Next(wizard, false);
                T.Check(queue.NextPresses, "then it presses");
            }
            // Casts are owed from the moment a button is let go until it is pressed again.
            queue.Clear();
            var all = new List<InputStreams.Edge> { Edge(2000, 2, 0), Edge(2001, 0, 2, 3) };
            queue.Add(all, 100);
            T.Equal(0, queue.CastsOwed(1, 100), "the wizard has not seen the press");
            queue.Next(wizard, false);
            T.Equal(3, queue.CastsOwed(1, 100), "seen");
            T.Equal(0, queue.CastsOwed(0, 100), "of that button only");
            queue.Add(new List<InputStreams.Edge> { Edge(2002, 1, 0) }, 100);
            T.Equal(3, queue.CastsOwed(1, 100), "another button is pressed");
            queue.Add(new List<InputStreams.Edge> { Edge(2003, 2, 0) }, 100);
            T.Equal(0, queue.CastsOwed(1, 100), "the button is pressed again");
            queue.Next(wizard, false);
            queue.Hold(wizard, InputState.ToSet(4));
            T.Check(!wizard.HeldButtons.SetEquals(InputState.ToSet(4)), "the newest buttons count after what waits");
            while (queue.Count > 0) queue.Next(wizard, false);
            T.Check(wizard.HeldButtons.SetEquals(InputState.ToSet(4)), "now they do");
            T.Equal(0, queue.CastsOwed(1, 100), "seen, and nothing owed for the new press");
            queue.Add(new List<InputStreams.Edge> { Edge(2010, 1, 0), Edge(2011, 0, 1, 2), Edge(2012, 1, 0) }, 100);
            while (queue.Count > 0) queue.Next(wizard, false);
            T.Equal(0, queue.CastsOwed(0, 100), "the first button too");
        }

        [Test]
        private static void PressesInACooldown()
        {
            var queue = new PressQueue();
            void Press(int seq) => queue.Add(new List<InputStreams.Edge> { new InputStreams.Edge { Seq = (ushort)seq, Pressed = 1, Casts = 1 } }, 0);
            Press(10);
            T.Equal(0, queue.NextCast, "the first button");
            T.Check(!queue.WaitsForCooldown(PressQueue.ColdMs + 1, 0) && queue.WaitsForCooldown(PressQueue.ColdMs, 0), "the longest rest");
            T.Check(queue.WaitsForCooldown(1, 149) && !queue.WaitsForCooldown(1, 150), "and the longest wait");
            T.Check(!queue.WaitsForCooldown(50, 151) && !queue.WaitsForCooldown(50, 1000), "over for this press, whatever else holds it");
            queue.Next(new InputState(), false);
            Press(11);
            T.Check(queue.WaitsForCooldown(50, 1200), "the next press has a time of its own");
        }

        [Test]
        private static void OneMinionOnEitherSide()
        {
            var pairs = new MinionPairs<string>();
            T.Check(!pairs.Any, "none");
            pairs.Summoned("a", 1, "Water", 1f);
            T.Check(pairs.Any, "one here");
            pairs.Clear();
            pairs.Name(new MinionPairs<string>.Named { Id = 1, Slot = 1, Prefab = "Water" });
            T.Check(pairs.Any, "one from the host");
        }

        // The game waits for its reset, or shows a result, or fights: each alone needs the host's reset.
        [Test]
        private static void EachReasonForAResetCounts()
        {
            foreach (var (waits, live, over) in new[] { (false, false, false), (true, false, false), (false, true, false), (false, false, true) })
            {
                var round = new RoundFollower();
                if (waits) round.MayReset();
                round.HearReset();
                T.Equal(waits || live || over, round.ResetDue(live, over, 1f), $"waits {waits}, live {live}, over {over}");
            }
        }

        // A move that is older is not taken, unless it is so much older that the player joined again.
        [Test]
        private static void MovesComeInOrder()
        {
            foreach (ushort start in Starts)
                foreach (var (behind, taken) in new[] { (-1, true), (0, true), (1, false), (59, false), (60, true) })
                {
                    var wizard = new InputState { Seq = start };
                    new PressQueue().Move(wizard, new InputState { Seq = (ushort)(start - behind), MoveVector = new Vector2(1f, 0f) }, new List<InputStreams.Edge>());
                    T.Equal(taken, wizard.MoveVector.x == 1f, $"{behind} behind {start}");
                }
        }

        [Test]
        private static void OwnPressesAtTheirLimits()
        {
            foreach (ushort start in Starts)
            {
                OwnPresses.Press Cold(int seq, int skill) => new OwnPresses.Press { Seq = (ushort)(start + seq), Skill = skill, Cold = true, At = 1f };
                var free = new StunnedInput();
                free.Hear((ushort)(start + 20), 0);
                var own = new OwnPresses();
                T.Check(own.Repeating == -1 && !own.WaitsForCooldown, "nothing pressed");
                own.HostCasts(start, -1, 1f);
                own.Add(Cold(1, 0));
                T.Check(!own.WaitsForCooldown, "nobody knows of a cast yet");
                own.HostCasts(start, 0, 1f);
                T.Check(!own.WaitsForCooldown, "a cast before the press was met is another one");
                own.HostCasts((ushort)(start + 1), -1, 1f);
                T.Check(!own.WaitsForCooldown, "met, and no cast: forgotten");

                own.Clear();
                own.Add(Cold(1, 0));
                own.HostCasts((ushort)(start + 1), 0, 1f);
                T.Check(own.WaitsForCooldown, "met, and it casts");
                T.Equal(OwnPresses.Step.None, own.Next(free, (ushort)(start + 2), false, 1.1f, out _, 2), "another arcana is ready");
                T.Equal(OwnPresses.Step.Repeat, own.Next(free, (ushort)(start + 2), false, 1f + OwnPresses.ColdSec, out var press, 1), "ready at the last moment");
                T.Check(press.Skill == 0 && own.Repeating == 0 && own.RepeatedCold && own.RepeatedSeq == (ushort)(start + 1), "it is down again");
                T.Check(own.IsDown(0) && own.IsHeld(0) && !own.IsUp(0) && !own.IsDown(1), "and no other");
                own.FrameOver(1.3f);
                T.Check(!own.IsUp(0), "nothing was let go");
                T.Check(own.Repeating == -1 && !own.IsHeld(0), "for one frame: the real button is still held");

                own.Clear();
                own.Add(Cold(1, 0));
                own.HostCasts((ushort)(start + 1), 0, 1f);
                T.Equal(OwnPresses.Step.None, own.Next(free, (ushort)(start + 2), false, 1.26f, out _, 1), "too late");
                T.Check(!own.WaitsForCooldown, "and forgotten");

                // Without an answer a press is kept, however long the queue of the host takes.
                var silent = new StunnedInput();
                silent.Hear(start, 1);
                foreach (int later in new[] { 59, 60, 2 * OwnPresses.Forgotten })
                {
                    own.Clear();
                    own.Add(new OwnPresses.Press { Seq = (ushort)(start + 1), Skill = 1, At = 1f });
                    own.Next(silent, (ushort)(start + 1 + later), true, 1f, out _);
                    var answer = new StunnedInput();
                    answer.Hear((ushort)(start + 1), 0);
                    bool kept = own.Next(answer, (ushort)(start + 1 + later), false, 1f, out _) != OwnPresses.Step.None;
                    T.Check(kept, $"{later} inputs without an answer");
                }

                // The answer comes with the input of the press itself.
                own.Clear();
                own.Add(new OwnPresses.Press { Seq = (ushort)(start + 1), Skill = 1, Cast = true, At = 1f });
                var stunned = new StunnedInput();
                stunned.Hear(start, 1);
                T.Equal(OwnPresses.Step.None, own.Next(stunned, (ushort)(start + 2), false, 1f, out _), "one input before it");
                stunned.Hear((ushort)(start + 1), 1);
                T.Equal(OwnPresses.Step.GiveBack, own.Next(stunned, (ushort)(start + 2), false, 1f, out _), "with it: the host was stunned");
            }
        }

        // A button that was let go again is held for as long as it was, and then let go.
        [Test]
        private static void ARepeatedPressIsHeldAsLongAsTheFirst()
        {
            var free = new StunnedInput();
            free.Hear(20, 0);
            var own = new OwnPresses();
            own.Add(new OwnPresses.Press { Seq = 10, Skill = 3, At = 1f });
            own.Add(new OwnPresses.Press { Seq = 11, Skill = 4, At = 1.125f });
            own.Released(3, 1.25f);
            own.Released(3, 1.5f); // the second time is another press
            T.Equal(OwnPresses.Step.Repeat, own.Next(free, 12, false, 2f, out var press), "the first");
            T.Check(press.Skill == 3 && press.ReleasedAt == 1.25f, $"let go at {press.ReleasedAt}");
            own.FrameOver(2f);
            T.Check(own.IsHeld(3) && !own.IsUp(3), "held");
            T.Equal(OwnPresses.Step.None, own.Next(free, 12, false, 2.12f, out _), "the second keeps its distance");
            own.FrameOver(2.25f);
            T.Check(!own.IsHeld(3) && own.IsUp(3), "let go as long after as the first time");
            T.Equal(OwnPresses.Step.Repeat, own.Next(free, 12, false, 2.25f, out press), "the second");
            T.Equal(0f, press.ReleasedAt, "which is still down");
            own.Pressed(3);
            T.Check(own.IsHeld(4), "another button is not touched");

            own = new OwnPresses();
            own.Add(new OwnPresses.Press { Seq = 10, Skill = 3, At = 1f, ReleasedAt = 1.5f });
            own.Next(free, 12, false, 2f, out _);
            own.FrameOver(2.1f);
            own.Pressed(4);
            T.Check(own.IsHeld(3), "pressing another button leaves it held");
            own.Pressed(3);
            T.Check(!own.IsHeld(3), "pressing it again: the real one counts");

            // The distance is forgotten once nothing waits.
            own.Next(free, 13, false, 2.5f, out _);
            own.HostCasts(12, -1, 3f);
            own.Add(new OwnPresses.Press { Seq = 14, Skill = 5, At = 3f });
            own.HostCasts(14, -1, 3f); // only a press in a cooldown waits for a cast
            T.Equal(OwnPresses.Step.Repeat, own.Next(free, 15, false, 3f, out _), "a later press waits for nothing");
        }

        [Test]
        private static void ArrivingTogether()
        {
            var gate = new ArrivalGate();
            gate.Begin(0xF);
            T.Equal(0xF, gate.Awaited, "slots 0 to 3");
            for (int slot = 0; slot < 3; slot++) gate.Ready(slot, gate.Load);
            T.Equal(8, gate.Awaited, "only slot 3");
            T.Check(!gate.MayArrive(ArrivalGate.LimitSec - 0.01f) && gate.MayArrive(ArrivalGate.LimitSec), "until the limit");
            gate.Arrive();
            gate.Begin(0xF);
            gate.Ready(0, gate.Load);
            T.Equal(0xE, gate.Awaited, "one level without an answer is allowed");
            gate.Arrive();
            gate.Begin(0xF);
            T.Equal(7, gate.Awaited, "slot 3 did not answer twice, slots 1 and 2 once");
            gate.Left(3);
            gate.Begin(0xF);
            T.Equal(0xF, gate.Awaited, "somebody new in slot 3");
            gate.Joined(2, true);
            gate.Joined(1, false);
            T.Equal(0xB, gate.Awaited, "slot 2 came in the middle");
            gate.Begin(0xF);
            T.Equal(0xB, gate.Awaited, "and is not in a level yet");
            gate.Left(2);
            gate.Begin(0xF);
            T.Equal(0xF, gate.Awaited, "and has left");
            gate.Left(0);
            T.Equal(0xE, gate.Awaited, "slot 0 has left");
            gate.Begin(1 << 31 | 1);
            T.Equal(1 << 31 | 1, gate.Awaited, "the last bit");
        }

        // Host and guests of different builds must roll the same. The numbers come from a second program.
        [Test]
        private static void RollsAreTheSameInEveryBuild()
        {
            var enemy = AttackRolls.OfEnemy(0x4001, 7, "Dash");
            T.Equal(982196319, enemy.SeedFor("x"), "enemy");
            enemy.Rolled("x");
            T.Equal(-629658519, enemy.SeedFor("x"), "second roll");
            T.Equal(-1520718421, AttackRolls.OfWizard(3, 500, 1, "Ice").SeedFor("x"), "wizard");
            T.Equal(-1438262061, AttackRolls.OfThing(77, 2).SeedFor("x"), "thing");
            T.Equal(621755450, AttackRolls.RankOf(0x4001, 7, 2, 1), "rank of a wizard");
            T.Equal(-376740041, AttackRolls.RankOf(77, 5), "rank of a target");
            T.Equal(-659503822, PlaceSeed.Of("Barrel", 12.5f, -3.25f), "place");
        }

        [Test]
        private static void GlidingAlongWithAGrab()
        {
            Vector2 At(float x, float y) => new Vector2(x, y);
            void Near(float x, float y, Vector2 got, string text) => T.Check(Math.Abs(got.x - x) < 0.001f && Math.Abs(got.y - y) < 0.001f, $"{text}: {got.x}, {got.y}");
            var grab = new GrabFollow();
            T.Check(!grab.Active(0f), "free");
            Near(1f, 3f, grab.Next(At(1f, 3f), At(0f, 0f), 0f), "begins where the wizard is");
            T.Check(grab.Active(0f) && grab.Active(0.249f) && !grab.Active(GrabFollow.LateSec), "until news is late");
            Near(0.5f, 1.5f, grab.Next(At(9f, 9f), At(0f, 0f), 0.075f), "half way");
            Near(0f, 0f, grab.Next(At(9f, 9f), At(0f, 0f), 0.15f), "there");
            grab.End();
            T.Check(!grab.Active(0.15f), "let go");
            // 3.6 and 4.8 units are 6: too far to glide.
            Near(0f, 0f, grab.Next(At(3.6f, 4.8f), At(0f, 0f), 1f), "from too far");
            grab.End();
            Near(3.5f, 4.8f, grab.Next(At(3.5f, 4.8f), At(0f, 0f), 2f), "from just near enough");
            // The host's wizard was put 1.5 units away: begin again from the own place.
            Near(5f, 5f, grab.Next(At(5f, 5f), At(0.9f, 1.2f), 2.01f), "put elsewhere");
            grab.End();
            grab.Next(At(1f, 0f), At(0f, 0f), 3f);
            Near(0.5f, 0f, grab.Next(At(5f, 5f), At(1.4f, 0f), 3.075f), "a step of the host that comes 75 ms after the last takes as long as that");
            T.Check(grab.Moves(3.1f), "on its way");
            Near(0.25f + 0.7f, 0f, grab.At(3.1125f), "half of the step, and of what was left");
            Near(1.4f, 0f, grab.At(3.1501f), "there");
            T.Check(!grab.Moves(3.1501f), "at rest");
            grab.Next(At(5f, 5f), At(1.4f, 0f), 3.155f);
            Near(1.4f + 0.4f, 0f, grab.Next(At(5f, 5f), At(1.8f, 0f), 3.17f), "one that comes with the next picture is taken at once");
        }

        [Test]
        private static void ThingsThatWaitForASecond()
        {
            var shown = new ShownHits();
            shown.Add(1, "Dash", 1f);
            T.Check(!shown.Take(2, "Dash", 1f) && !shown.Take(1, "Ice", 1f), "another wizard, another arcana");
            T.Check(shown.Take(1, "Dash", 1f + ShownHits.NewsSec) && !shown.Take(1, "Dash", 1f), "at the last moment, once");
            shown.Add(1, "Dash", 5f);
            shown.Add(2, "Dash", 6f);
            T.Check(shown.Take(1, "Dash", 5.5f), "not forgotten at exactly a second");

            var rolls = new RelicRolls();
            rolls.Arrive("a", 1f, 0.25f);
            T.Check(rolls.Use("a", 1f + RelicRolls.KeepSec, () => { }, out float roll) && roll == 0.25f, "a roll at the last moment");
            rolls.Arrive("a", 1f, 0.25f);
            T.Check(!rolls.Use("a", 2.01f, () => { }, out _), "too late");
            T.Check(rolls.Arrive("a", 2.5f, 0.5f) != null, "what waited since then");

            var held = new HeldHits();
            held.Add(new WizardHit { Slot = 1, Damage = 7 }, 1f);
            // Asked in every frame, as the game does: one long frame counts for a tenth of a second (HeldHitsTests.ALongFrameLosesNoBlow), so a blow is not too old for a standstill alone.
            for (int frame = 0; frame <= 24; frame++) T.Check(!held.Take(_ => true, 1f + 0.02f * frame, out _), "still dead");
            T.Check(held.Take(_ => false, 1f + HeldHits.LongestSec - 0.01f, out var hit) && hit.Damage == 7, "risen at the last moment");
            held.Add(new WizardHit(), 2f);
            for (int frame = 0; frame <= 25; frame++) T.Check(!held.Take(_ => true, 2f + 0.02f * frame, out _), "still dead");
            T.Check(!held.Take(_ => false, 2.02f + HeldHits.LongestSec, out _), "a blow from before the death");
            held.Add(new WizardHit(), 1f);
            held.Clear();
            T.Check(!held.Take(_ => false, 1f, out _), "cleared");

            var cast = new object();
            var copied = new CopiedCast();
            copied.IsOver(false, cast, 1f);
            T.Check(!copied.IsOver(true, cast, 1.249f) && copied.IsOver(true, cast, 1f + CopiedCast.LateSec), "a cast that is over on the host");
        }

        [Test]
        private static void FreePlacesAndClocks()
        {
            var tokens = new ulong[4];
            T.Equal(1, SlotChoice.Free(new[] { 0 }, tokens, 4), "the first guest");
            T.Equal(2, SlotChoice.Free(new[] { 0, 1 }, tokens, 4), "the second");
            tokens[2] = 5;
            T.Equal(3, SlotChoice.Free(new[] { 0, 1 }, tokens, 4), "a kept place stays free");
            T.Equal(-1, SlotChoice.Free(new[] { 0, 1 }, tokens, 3), "three players at most");
            T.Equal(-1, SlotChoice.Free(new[] { 0 }, tokens, 1), "the host alone");
            T.Equal(2, SlotChoice.Of(tokens, 5), "its owner is back");
            T.Equal(-1, SlotChoice.Of(tokens, 6), "a stranger");
            T.Equal(-1, SlotChoice.Of(tokens, 0), "no token belongs to nobody, not to the empty slots");

            var clock = new ClockOffset();
            T.Equal(0, clock.Ms, "nothing measured");
            foreach (var (sample, middle) in new[] { (100L, 100), (300L, 300), (200L, 200), (9000L, 300), (210L, 210), (220L, 220), (230L, 220) })
            {
                clock.Add(sample);
                T.Equal(middle, clock.Ms, "after " + sample);
            }
            for (int i = 0; i < 5; i++) clock.Add((long)int.MaxValue + 1);
            for (int i = 0; i < 5; i++) clock.Add(-(long)int.MaxValue - 1);
            T.Equal(220, clock.Ms, "no clock is that far off");
            clock.Clear();
            T.Equal(0, clock.Ms, "forgotten");
            clock.Add(int.MaxValue);
            T.Equal(int.MaxValue, clock.Ms, "the furthest");
            clock.Clear();
            clock.Add(-int.MaxValue);
            T.Equal(-int.MaxValue, clock.Ms, "the furthest behind");
        }

        // The table of wrong passwords is full: only those whose time is up make room.
        [Test]
        private static void WrongPasswordsAreForgottenInTime()
        {
            var guard = new PasswordGuard<int>();
            for (int address = 0; address < 256; address++) T.Check(guard.CountWrong(address, address), "noted");
            T.Check(!guard.CountWrong(1000, PasswordGuard<int>.WindowMs - 1), "full, and nobody's time is up");
            T.Check(guard.CountWrong(1000, PasswordGuard<int>.WindowMs), "the first one's is");
            T.Check(!guard.CountWrong(1001, PasswordGuard<int>.WindowMs), "but only that one's");
            for (int i = 0; i < 4; i++) guard.CountWrong(255, PasswordGuard<int>.WindowMs);
            T.Check(guard.IsBlocked(255, PasswordGuard<int>.WindowMs), "a later one is still counted");
        }

        [Test]
        private static void WhereAnEnemyIsShown()
        {
            const float Tick = EnemyTrack.SendInterval;
            EnemyStateEntry At(float x, float y, byte seq = 0, string state = "Chase") =>
                new EnemyStateEntry { X = x, Y = y, StateSeq = seq, State = state, AgeMs = EnemyWire.OldState };
            void Is(EnemyTrack track, float now, float x, float y, string text)
            {
                track.PositionAt(now, out float gotX, out float gotY);
                T.Check(Math.Abs(gotX - x) < 0.002f && Math.Abs(gotY - y) < 0.002f, $"{text}: {gotX}, {gotY}, not {x}, {y}");
            }
            var walk = new EnemyTrack(10, At(0f, 0f), 1f);
            Is(walk, 1.3f, 0f, 0f, "one message");
            for (int i = 1; i <= 12; i++) walk.Receive((ushort)(10 + i), At(0.1f * i, -0.2f * i), 1f + i * Tick);
            Is(walk, 1.65f, 1.2f, -2.4f, "one interval behind");
            Is(walk, 1.625f, 1.15f, -2.3f, "half a message");
            Is(walk, 1.6f, 1.1f, -2.2f, "at the message before");
            Is(walk, 1.575f, 1.05f, -2.1f, "further back");
            Is(walk, 1.5f, 0.9f, -1.8f, "three back");
            Is(walk, 1.0f, 0.3f, -0.6f, "no further than is remembered");
            Is(walk, 1.70f, 1.3f, -2.6f, "one message is late");
            Is(walk, 1.75f, 1.4f, -2.8f, "two are");
            Is(walk, 9f, 1.4f, -2.8f, "and then it stands");
            walk.Receive(22, At(1.2f, -2.4f, 3), 1.6f);
            T.Equal((byte)3, walk.Entry.StateSeq, "the same number again counts");

            // Sets off after a rest: from the last interval on, not since the last message.
            var rest = new EnemyTrack(0, At(0f, 0f), 0f);
            rest.Receive(8, At(0f, 0f), 0.4f);
            rest.Receive(12, At(0f, 1f), 0.6f);
            Is(rest, 0.6f, 0f, 0f, "still there");
            Is(rest, 0.625f, 0f, 0.5f, "on its way");

            // Messages that came further apart than they were sent, along one axis: evenly between them.
            var late = new EnemyTrack(0, At(0f, 0f), 1f);
            late.Receive(1, At(1f, 0f), 1.05f);
            late.Receive(2, At(2f, 0f), 1.15f);
            Is(late, 1.15f, 1.5f, 0f, "half way");

            // At 15 units a second a late message is made up for, beyond that it is a dash.
            foreach (var (step, y) in new[] { (0.74f, 0.74f * 3f), (0.76f, 0.76f * 2f) })
            {
                var fast = new EnemyTrack(0, At(0f, 0f), 0f);
                fast.Receive(1, At(0f, step), Tick);
                fast.Receive(2, At(0f, 2f * step), 2f * Tick);
                Is(fast, 4f * Tick, 0f, y, $"{step} units a message, one late");
            }
        }

        [Test]
        private static void StatesThatWait()
        {
            EnemyStateEntry In(byte seq, string state, byte age = 0) => new EnemyStateEntry { StateSeq = seq, State = state, AgeMs = age };
            var track = new EnemyTrack(0, In(5, "Idle"), 1f);
            T.Check(track.NextState(-1, 1f, out var next) && next.Entry.StateSeq == 5, "a new copy takes what there is");
            T.Check(!track.NextState(5, 1f, out _), "nothing new");
            track.Receive(1, In(6, "Chase"), 2f);
            track.Receive(2, In(7, "Dash"), 2.05f);
            T.Check(track.NextState(5, 2.05f, out next) && next.Entry.StateSeq == 6, "one after the other");
            T.Check(track.NextState(6, 2.05f, out next) && next.Entry.StateSeq == 7, "then the next");
            T.Check(track.NextState(-1, 2.05f, out next) && next.Entry.StateSeq == 7, "a new copy begins with the last");

            track = new EnemyTrack(0, In(0, "Idle"), 1f);
            track.Receive(1, In(1, "Chase"), 2f);
            track.Receive(2, In(2, "Dash"), 2.05f);
            T.Check(track.NextState(0, 2.3f, out next) && next.Entry.StateSeq == 1, "state 1 is over for less than 0.25 s");
            T.Check(track.NextState(0, 2.36f, out next) && next.Entry.StateSeq == 2, "now it is left out");
            T.Check(!track.NextState(2, 2.4f, out _), "all shown");
        }

        [Test]
        private static void EnemiesAtRestTakeTurns()
        {
            var stream = new EnemyStream();
            List<EnemyStateEntry> All() => Enumerable.Range(0, 16).Select(id => new EnemyStateEntry { Id = (ushort)id, State = "Idle" }).ToList();
            for (int tick = 0; tick < 20; tick++) stream.KeepDue((ushort)tick, All());
            for (int tick = 20; tick < 36; tick++)
            {
                var due = All();
                stream.KeepDue((ushort)tick, due);
                T.Equal(string.Join(",", Enumerable.Range(0, 16).Where(id => (tick + id) % EnemyStream.RestTicks == 0)), string.Join(",", due.Select(e => (int)e.Id)), "tick " + tick);
            }
        }

        [Test]
        private static void StartPlaces()
        {
            Vector2 first = new Vector2(2f, 1f), second = new Vector2(-2f, -1f);
            string Show(IEnumerable<Vector2> places) => string.Join(" ", places.Select(p => $"{p.x:F2},{p.y:F2}"));
            var tried = new List<string>();
            var none = FairPlaces.Around(first, second, 3, (_, place) => { tried.Add(Show(new[] { place })); return false; });
            T.Equal(Show(new[] { first, second, first }), Show(none), "no room: the game's own places in turn");
            T.Equal(4 * 7, tried.Count, "every ring was tried");
            // The first place of each ring, turned by these angles from the first of the game's places.
            var expected = new[] { 1.0, 0.8, 0.6, 0.4 }.SelectMany(share => new[] { 0, 15, -15, 30, -30, 45, -45 }.Select(turn =>
            {
                double angle = turn * Math.PI / 180.0 + Math.Atan2(1.0, 2.0), far = Math.Sqrt(5.0) * share;
                return new Vector2((float)(Math.Cos(angle) * far), (float)(Math.Sin(angle) * far));
            }));
            T.Equal(string.Join(" ", expected.Select(p => Show(new[] { p }))), string.Join(" ", tried), "in this order");
            T.Equal(Show(new[] { first, second }), Show(FairPlaces.Around(first, second, 2, (_, __) => false)), "two players: the game's places");
            T.Equal(Show(new[] { first, second, new Vector2(-1f, 2f), new Vector2(1f, -2f) }), Show(FairPlaces.Around(first, second, 4, (_, __) => true)), "four: a cross");
            T.Equal(3, FairPlaces.Around(first, second, 3, (_, __) => true).Distinct().Count(), "three: a ring");
        }

        [Test]
        private static void CastsThatTheOtherSideRefused()
        {
            var copy = new CopiedCast();
            bool Refused(bool free, ushort met, ushort press, float now, bool gapless = false) => copy.Refused(free, met, press, gapless, now);
            Refused(false, 10, 0, 1f);
            Refused(true, 12, 0, 1.04f);
            bool ever = false;
            for (int i = 0; i < 10; i++) ever |= Refused(true, 12, 12, 1.08f + 0.04f * i);
            T.Check(!ever, "the press was met while the host's wizard was still busy");
            copy = new CopiedCast();
            Refused(true, 10, 0, 1f);
            T.Check(!Refused(true, 11, 11, 1.04f) && !Refused(true, 11, 11, 1.08f) && Refused(true, 11, 11, 1.1f), "one input later: refused after 0.05 s");

            foreach (var (silent, gapless, known) in new[] { (0.06f, false, false), (0.06f, true, true), (0.24f, true, true), (0.26f, true, false) })
            {
                copy = new CopiedCast();
                Refused(true, 10, 0, 1f);
                Refused(true, 11, 11, 1f + silent, gapless);
                T.Equal(known, Refused(true, 12, 11, 1.04f + silent) | Refused(true, 13, 11, 1.06f + silent), $"no news for {silent} s, {(gapless ? "none" : "some")} lost");
            }

            // Its first button counts like the others.
            foreach (var (after, missed) in new[] { (0.04f, false), (0.06f, true), (0.2f, true), (0.26f, false) })
            {
                copy = new CopiedCast();
                copy.Missed(-1, 9, 9, 0, 0, true, 9f);
                copy.Missed(0, 10, 10, 10, 0, true, 10f);
                T.Equal(missed, copy.Missed(0, 11, 11, 10, 0, true, 10f + after), $"{after} s after the host's cast began");
                T.Check(!copy.Missed(-1, 11, 11, 10, 0, true, 10f + after), "it does not cast");
            }
        }

        [Test]
        private static void ASpentMeter()
        {
            foreach (var (since, old) in new[] { (0, true), (14, true), (15, false), (-119, true), (-120, false) })
            {
                var meter = new SpentMeter();
                T.Check(!meter.IsOld(true, 65530, 65530), "full");
                T.Equal(old, meter.IsOld(false, 65530, (ushort)(65530 + since)), $"news {since} inputs after it was spent");
            }
            var cleared = new SpentMeter();
            cleared.IsOld(true, 5, 5);
            cleared.Clear();
            T.Check(!cleared.IsOld(false, 5, 5), "another wizard's meter was not spent");
        }

        // A confirmation from before the restart says nothing about the presses after it.
        [Test]
        private static void AnOldConfirmationClearsNothing()
        {
            var press = new HashSet<string> { InputCapture.GameplayActions[0] };
            var host = new InputStreams();
            var guest = new InputStreams();
            guest.Take(host.Pack(1, new InputState { Slot = 0, Seq = 5, PressedButtons = press }, false), 0, out _);
            byte[] confirms = guest.Pack(0, new InputState { Slot = 1, Seq = 1 }, false);
            host.Restart(0);
            host.Pack(1, new InputState { Slot = 0, Seq = 4, PressedButtons = press }, false);
            host.Take(confirms, 1, out _);
            T.Equal(1, new InputStreams().Take(host.Pack(1, new InputState { Slot = 0, Seq = 6 }, false), 0, out _)!.Count(e => e.Pressed != 0), "the press is still sent");
        }

        // A tag that was put up stays up until there is a little room on that side.
        [Test]
        private static void TagsComeDownWithRoomOnEverySide()
        {
            const float Y = 100f; // with room above
            float Again(float left, float top)
            {
                var stack = new TagStack(2);
                stack.Reserve(0f, 10f, Y, Y + 10f);
                T.Equal(10f, stack.Place(1, 0f, 10f, Y, Y + 10f, 2f), "on top");
                stack.Clear();
                stack.Reserve(0f, 10f, Y, Y + 10f);
                return stack.Place(1, left, left + 10f, Y + top, Y + top + 10f, 2f);
            }
            foreach (var (left, top, up) in new[]
            {
                (11.5f, 0f, 10f), (12f, 0f, 0f), (-11.5f, 0f, 10f), (-12f, 0f, 0f), (0f, 11.5f, 21.5f), (0f, 12f, 0f), (0f, -9.5f, 0.5f), (0f, -10f, 0f),
            })
                T.Equal(up, Again(left, top), $"at {left}, {top}");
            var two = new TagStack(2);
            two.Reserve(0f, 10f, Y, Y + 10f);
            two.Place(0, 0f, 10f, Y + 5f, Y + 15f, 0f); // now the 10 above Y
            T.Equal(15f, two.Place(1, 0f, 10f, Y - 5f, Y + 5f, 0f), "on top of a tag that was put up");
        }

        [Test]
        private static void SmallEdges()
        {
            T.Equal(5, InputState.FirstSkill(1 << 5), "the last skill button");
            T.Equal(-1, InputState.FirstSkill(1 << 6), "one that is no skill");
            T.Equal(-1, InputState.FirstSkill(0), "none");
            var limit = new RateLimit(2, 10f);
            T.Check(limit.TryTake(0f) && limit.TryTake(0f) && !limit.TryTake(0f), "two at once");
            T.Check(!limit.TryTake(9.9f) && limit.TryTake(10.1f) && !limit.TryTake(10.2f), "then one every ten seconds");
            T.Check(!new FallenState { RunOver = true }.IsEmpty && new FallenState().IsEmpty, "a run that is over is news");
            var soul = new FallenState();
            soul.Souls.Add(new SoulSpot());
            var wizard = new FallenState();
            wizard.Wizards.Add(new FallenWizard());
            T.Check(!soul.IsEmpty && !wizard.IsEmpty, "a soul or a wizard alone too");
        }
    }
}
