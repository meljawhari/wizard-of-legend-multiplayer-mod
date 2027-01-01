// InputStreams over a line that loses, doubles and reorders messages: every press and release arrives
// once, in order, and with the first message that gets through.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class InputStreamsTests
    {
        private static readonly string[] Names = InputCapture.GameplayActions;
        private const string Interact = "Interact";

        // One player: presses and releases buttons, numbers the input like NetManager.SendInput.
        private sealed class Player
        {
            public readonly InputStreams Streams = new InputStreams();
            public readonly HashSet<string> Down = new HashSet<string>();
            public readonly List<(ushort Seq, string What)> Did = new List<(ushort, string)>();
            public readonly int Slot;
            public ushort Seq;
            public Player(int slot) { Slot = slot; }

            public InputState Next(params string[] toggled)
            {
                var s = new InputState { Slot = (byte)Slot, Seq = ++Seq, MoveVector = new Vector2(Seq % 7 / 7f, 0f), AimVector = new Vector2(0f, Seq % 5 / 5f) };
                foreach (var name in toggled)
                {
                    if (Down.Add(name)) s.PressedButtons.Add(name);
                    else { Down.Remove(name); s.ReleasedButtons.Add(name); }
                }
                s.HeldButtons = new HashSet<string>(Down);
                if (toggled.Length > 0) Did.Add((Seq, Text(InputState.MaskOf(s.PressedButtons), InputState.MaskOf(s.ReleasedButtons))));
                return s;
            }

            public byte[] Send(params string[] toggled) => Streams.Pack(0, Next(toggled), false);
        }

        private static string Text(ushort pressed, ushort released) => $"+{pressed:X} -{released:X}";

        private static List<string> Texts(IEnumerable<InputStreams.Edge>? edges) =>
            (edges ?? new List<InputStreams.Edge>()).Select(e => $"{e.Seq}: {Text(e.Pressed, e.Released)}").ToList();

        private static string Take(InputStreams at, byte[] data, int from)
        {
            var news = at.Take(data, from, out _);
            return news == null ? "old" : string.Join(", ", Texts(news));
        }

        // The press of a held arcana was confirmed by everybody long ago. Who joins now gets it with the first message, once, and the release after it.
        [Test]
        private static void WhoJoinsHearsOfThePressThatIsHeld()
        {
            foreach (bool held in new[] { true, false })
            {
                var host = Host();
                var own = new Player(0);
                own.Next("Skill3");
                for (int i = 0; i < 500; i++) own.Next();
                InputStreams.Edge? press = new InputStreams.Edge { Seq = 1, Pressed = InputState.MaskOf(new HashSet<string> { "Skill3" }), Casts = 1 };
                host.Holds(0, press);
                if (!held) host.Holds(0, null);
                host.Joined(1);
                var guest = new InputStreams();
                string first = Take(guest, host.Pack(1, own.Next(), true), 0);
                T.Equal(held ? "1: " + Text(8, 0) : "", first, held ? "held" : "let go before");
                T.Equal("", Take(guest, host.Pack(1, own.Next(), true), 0), "once");
                string last = Take(guest, host.Pack(1, own.Next("Skill3"), true), 0);
                T.Check(last.EndsWith(Text(0, 8)), "the release: " + last);
            }
        }

        // Another person in the slot of a player who held something.
        [Test]
        private static void AHeldPressGoesWithItsPlayer()
        {
            var host = Host(2);
            host.Holds(2, new InputStreams.Edge { Seq = 1, Pressed = 8, Casts = 1 });
            host.Joined(2);
            host.Joined(1);
            var guest = new InputStreams();
            T.Equal("", Take(guest, host.Pack(1, new Player(2).Next(), true), 0), "nothing of who was there before");
        }

        private static InputStreams Host(params int[] guests)
        {
            var host = new InputStreams();
            foreach (int slot in guests) host.Joined(slot);
            return host;
        }

        [Test]
        private static void ALostPressComesWithTheNextMessage()
        {
            var guest = new Player(1);
            var host = Host(1);
            Take(host, guest.Send(), 1);
            guest.Send("Skill0"); // lost
            guest.Send("Skill0"); // lost
            T.Equal("2: +1 -0, 3: +0 -1", Take(host, guest.Send(), 1), "both, in order");
            T.Equal("", Take(host, guest.Send(), 1), "only once, also without a confirmation");
            T.Equal(2, host.Lost, "messages lost");
            T.Equal(2, host.Recovered, "presses and releases recovered");
        }

        [Test]
        private static void TheNumberOfCastsComesWithTheReleaseAlsoWhenThatWasLost()
        {
            var guest = new Player(1);
            var host = Host(1, 2);
            Take(host, guest.Send("Skill0"), 1);
            var release = guest.Next("Skill0");
            release.Casts = 3;
            guest.Streams.Pack(0, release, false); // lost
            var news = host.Take(guest.Send(), 1, out var state)!;
            T.Equal(1, news.Count, "the release");
            T.Equal((byte)3, news[0].Casts, "to the host");

            var other = new InputStreams();
            T.Equal((byte)3, other.Take(host.Forward(2, state, news), 0, out _)![0].Casts, "and on to the other guest");
        }

        [Test]
        private static void ThePressSaysWhetherItWasACast()
        {
            var guest = new Player(1);
            var press = guest.Next("Skill3");
            press.Casts = 1;
            press.Pulls = 7;
            guest.Streams.Pack(0, press, false); // lost
            var news = Host(1).Take(guest.Send(), 1, out _)!;
            T.Equal(1, news.Count, "the press");
            T.Equal((byte)1, news[0].Casts, "and that it was a cast");
            T.Equal((byte)7, news[0].Pulls, "and which pull was behind it");
        }

        // moments-3 2026-12-29_12-07-51, 145.0 s.
        [Test]
        private static void ThePressSaysWhereItsWizardLooked()
        {
            var guest = new Player(1);
            var host = Host(1, 2);
            Take(host, guest.Send(), 1);
            var press = guest.Next("Skill3");
            press.Faces = 4 | PressLook.AtRest | PointerNear.Leap;
            guest.Streams.Pack(0, press, false); // lost
            var news = host.Take(guest.Send(), 1, out var state)!;
            T.Equal((byte)(4 | PressLook.AtRest | PointerNear.Leap), news[0].Faces, "to the host");
            T.Equal((byte)(4 | PressLook.AtRest | PointerNear.Leap), new InputStreams().Take(host.Forward(2, state, news), 0, out _)![0].Faces, "and on to the other guest");

            // Without any press: what goes on by the walking stick asks again (PressFacing).
            var walks = guest.Next();
            walks.Looks = 2;
            news = host.Take(guest.Streams.Pack(0, walks, false), 1, out state)!;
            T.Equal((byte)2, state.Looks, "every input says it to the host");
            new InputStreams().Take(host.Forward(2, state, news), 0, out var forwarded);
            T.Equal((byte)2, forwarded.Looks, "and to the other guest");
        }

        // The number of the loadout has the upper half of the pressed buttons.
        [Test]
        private static void ThePressSaysWithWhichLoadoutItWasMade()
        {
            T.Check(InputCapture.GameplayActions.Length <= 8, "a ninth button would need that room");
            foreach (byte loadout in new byte[] { 0, 1, 127, 128, 255 })
            {
                var guest = new Player(1);
                var host = Host(1, 2);
                Take(host, guest.Send(), 1);
                var press = guest.Next("Skill5", "Confirm");
                press.Loadout = loadout;
                guest.Streams.Pack(0, press, false); // lost
                var news = host.Take(guest.Send(), 1, out var state)!;
                T.Equal(1, news.Count, "the press");
                T.Equal(loadout, news[0].Loadout, "to the host");
                T.Equal((ushort)0xA0, news[0].Pressed, "and no button more or less");
                var other = new InputStreams().Take(host.Forward(2, state, news), 0, out _)!;
                T.Equal(loadout, other[0].Loadout, "and on to the other guest");
                T.Equal((ushort)0x20, other[0].Pressed, "without Confirm");
            }
        }

        [Test]
        private static void ThePressSaysThatItUsedTheSignatureIfTheHostAgrees()
        {
            foreach (bool ready in new[] { true, false })
            {
                var guest = new Player(1);
                var press = guest.Next("Skill3");
                press.Casts = InputState.Signed(0, 1, 3);
                guest.Streams.Pack(0, press, false); // lost
                var news = Host(1, 2).Take(guest.Send(), 1, out var state)!;
                var there = new InputStreams().Take(Host(1, 2).Forward(2, state, news, 0, ready), 0, out _)!;
                T.Equal((byte)1, InputState.Unsigned(there[0].Released, there[0].Casts, out int signs), "still a cast");
                T.Equal(ready ? 3 : -1, signs, "the host's wizard has a full meter: " + ready);
            }
        }

        [Test]
        private static void APressBesideAReleaseSaysWhatItDid()
        {
            foreach (bool ready in new[] { true, false })
            {
                var guest = new Player(1);
                var both = guest.Next("Skill3");
                both.ReleasedButtons.Add("Skill1");
                both.Casts = 2;
                both.Beside = InputState.Signed(0, (byte)InputState.CastByPress(true, 3), 3);
                guest.Streams.Pack(0, both, false); // lost
                var news = Host(1, 2).Take(guest.Send(), 1, out var state)!;
                var there = new InputStreams().Take(Host(1, 2).Forward(2, state, news, 0, ready), 0, out _)!;
                T.Equal((byte)2, there[0].Casts, "of the button that was let go");
                T.Equal((byte)4, InputState.Unsigned(0, InputState.OfPress(there[0].Released, there[0].Casts, there[0].Beside), out int signs), "of the press: a cast, after three shots");
                T.Equal(ready ? 3 : -1, signs, "the host's wizard has a full meter: " + ready);
            }
            T.Equal((byte)5, InputState.OfPress(0, 5, 9), "a press alone");
            T.Equal(InputState.ByFallen, InputState.OfPress(2, InputState.ByFallen, 0), "a ghost's");
            T.Check(!InputState.IsOfGhost(true, true), "it cast and fell in one frame: the press was the wizard's");
            T.Check(InputState.IsOfGhost(true, false) && !InputState.IsOfGhost(false, false) && !InputState.IsOfGhost(false, true), "else as it lies there");
        }

        [Test]
        private static void ThatWordChangesNothingElse()
        {
            ushort up = InputState.MaskOf(new System.Collections.Generic.HashSet<string> { "Skill1" });
            for (int casts = 0; casts <= 255; casts++)
            {
                T.Equal((byte)casts, InputState.Signed(up, (byte)casts, 3), "a release counts casts");
                T.Equal((byte)casts, InputState.Unsigned(up, (byte)casts, out int signs), "all of them");
                T.Equal(-1, signs, "a release says nothing of it");
            }
            T.Equal(InputState.ByFallen, InputState.Unsigned(0, InputState.Signed(0, InputState.ByFallen, 3), out int ghost), "a ghost's press");
            T.Equal(-1, ghost, "uses none");
            for (int shots = 0; shots < 300; shots++)
            {
                byte casts = (byte)InputState.CastByPress(true, shots);
                T.Equal(casts, InputState.Unsigned(0, casts, out int signs), "shots of a volley");
                T.Equal(-1, signs, "are no signature");
                for (int skill = 0; skill < InputState.Skills; skill++)
                {
                    byte word = InputState.Signed(0, casts, skill);
                    T.Check(word != InputState.ByFallen, "not a ghost's");
                    T.Equal((byte)System.Math.Min((int)casts, 15), InputState.Unsigned(0, word, out signs), "nor lost with one, up to 14 shots");
                    T.Equal(skill, signs, "that is one, of this button");
                }
            }
        }

        [Test]
        private static void CopiesAndLateMessagesDoNothing()
        {
            var guest = new Player(1);
            var host = Host(1);
            var press = guest.Send("Skill0");
            var release = guest.Send("Skill0");
            T.Equal("1: +1 -0, 2: +0 -1", Take(host, release, 1), "the newer one first");
            T.Equal("old", Take(host, press, 1), "the older one afterwards");
            T.Equal("old", Take(host, release, 1), "a copy");
        }

        [Test]
        private static void AConfirmationEndsTheRepeating()
        {
            var guest = new Player(1);
            var me = new Player(0);
            var host = Host(1);
            int empty = guest.Send().Length;
            Take(host, guest.Send("Skill0"), 1);
            T.Check(guest.Send().Length > empty, "repeated while not confirmed");
            T.Equal("", Take(guest.Streams, host.Pack(1, me.Next(), true), 0), "the host's own input confirms");
            T.Equal(empty + 4, guest.Send().Length, "only the own confirmation is left");
        }

        // Three players for several minutes on a very bad line. The host passes input on.
        [Test]
        private static void NothingIsLostDoubledOrReordered()
        {
            foreach (var (loss, seed) in new[] { (0.005, 1), (0.05, 2), (0.3, 3) })
            {
                var rng = new System.Random(seed);
                var host = Host(1, 2);
                var players = new[] { new Player(0), new Player(1), new Player(2) };
                players[1].Seq = 65000; // the numbers start over during the test
                var seen = new Dictionary<(int At, int Of), List<(ushort Seq, string What)>>();
                var line = new List<(int Due, int From, int To, byte[] Data)>();
                int largest = 0;
                void Send(int now, int from, int to, byte[] data)
                {
                    largest = Math.Max(largest, data.Length);
                    if (rng.NextDouble() >= loss) line.Add((now + 6 + rng.Next(4), from, to, data));
                    if (rng.NextDouble() < 0.02) line.Add((now + 6 + rng.Next(30), from, to, data));
                }

                const int Frames = 12000;
                for (int now = 0; now < Frames + 200; now++)
                {
                    foreach (var p in players)
                    {
                        var toggled = now < Frames && rng.Next(8) == 0 ? new[] { Names[rng.Next(Names.Length)] }
                            : now == Frames ? p.Down.ToArray() : new string[0];
                        var input = p.Next(toggled);
                        if (p.Slot != 0) Send(now, p.Slot, 0, p.Streams.Pack(0, input, false));
                        else for (int to = 1; to <= 2; to++) Send(now, 0, to, host.Pack(to, input, true));
                    }
                    foreach (var m in line.Where(m => m.Due <= now).ToList())
                    {
                        line.Remove(m);
                        var at = m.To == 0 ? host : players[m.To].Streams;
                        var news = at.Take(m.Data, m.From, out var input);
                        if (news == null) continue;
                        if (!seen.TryGetValue((m.To, input.Slot), out var list)) seen[(m.To, input.Slot)] = list = new List<(ushort, string)>();
                        list.AddRange(news.Select(e => (e.Seq, Text(e.Pressed, e.Released))));
                        // Whatever got through brought everything before it.
                        var due = players[input.Slot].Did.Where(d => (short)(input.Seq - d.Seq) >= 0).ToList();
                        if (m.To == 0 && list.Count != due.Count) { T.Check(false, $"loss {loss}: {list.Count} of {due.Count} at input {input.Seq}"); return; }
                        if (m.To == 0)
                            for (int to = 1; to <= 2; to++)
                                if (to != input.Slot) Send(now, 0, to, host.Forward(to, input, news));
                    }
                }
                foreach (var pair in seen)
                {
                    var want = players[pair.Key.Of].Did;
                    if (pair.Key.At != 0) want = want.Select(d => (d.Seq, Masked(d.What))).Where(d => d.Item2 != "+0 -0").ToList();
                    T.Check(want.SequenceEqual(pair.Value), $"loss {loss}: input of {pair.Key.Of} at {pair.Key.At}: {pair.Value.Count} of {want.Count}");
                }
                T.Equal(6, seen.Count, "streams: each of the three sees the two others");
                T.Equal(0, host.Dropped + players.Sum(p => p.Streams.Dropped), $"loss {loss}: given up");
                T.Check(largest < 1000, $"loss {loss}: largest message {largest} bytes");
            }
        }

        private static string Masked(string what)
        {
            var parts = what.Split(' ');
            ushort Mask(string s) => (ushort)(Convert.ToUInt16(s.Substring(1), 16) & InputState.PuppetButtons);
            return Text(Mask(parts[0]), Mask(parts[1]));
        }

        // Nothing gets through for longer than the message can remember.
        [Test]
        private static void ALongGapLeavesNoButtonDown()
        {
            var guest = new Player(1);
            var host = Host(1);
            Take(host, guest.Send("Skill3"), 1);
            guest.Send("Skill3"); // this release is the first to be given up
            for (int i = 0; i < 40; i++) guest.Send("Skill1");
            var last = guest.Send();
            T.Check(last.Length < 1000, $"{last.Length} bytes");
            var news = host.Take(last, 1, out _)!;
            T.Equal(InputStreams.MostEdges + 1, news.Count, "remembered, and one release made up");
            int down = 1 << 3;
            foreach (var e in news) down = (down | e.Pressed) & ~e.Released;
            T.Equal(0, down, "buttons still down");
            T.Check(guest.Streams.Dropped > 0, "counted");
            T.Equal("", Take(host, guest.Send(), 1), "and all is quiet");
        }

        // The capture sends no release when a menu opens. The game's own menus act on a release of Interact.
        [Test]
        private static void AButtonThatIsNoLongerHeldIsLetGo()
        {
            var guest = new Player(1);
            var host = Host(1);
            Take(host, guest.Send("Skill2", Interact), 1);
            guest.Down.Clear();
            T.Equal("2: +0 -4", Take(host, guest.Send(), 1), "the arcana only");
            T.Equal("", Take(host, guest.Send(), 1), "once");
        }

        [Test]
        private static void APressAndReleaseInOneFrameStayOne()
        {
            var guest = new Player(1);
            var host = Host(1);
            var input = guest.Next();
            input.PressedButtons.Add("Skill1");
            input.ReleasedButtons.Add("Skill1");
            T.Equal("1: +2 -2", Take(host, guest.Streams.Pack(0, input, false), 1), "both");
            T.Equal("", Take(host, guest.Send(), 1), "no second release");
        }

        // Slot 1 drops out while holding a button, and comes back counting from 1.
        [Test]
        private static void AReturningPlayerStartsAnew()
        {
            var host = Host(1, 2);
            var watcher = new Player(2);
            var first = new Player(1) { Seq = 500 };
            var news = host.Take(first.Send("Skill0"), 1, out var input)!;
            var late = host.Forward(2, input, news);
            T.Equal("501: +1 -0", Take(watcher.Streams, late, 0), "passed on");
            host.Restart(1); // LetGoOfInput
            var bye = new InputState { Slot = 1 };
            bye.ReleasedButtons.Add("Skill0");
            var letGo = host.Pack(2, bye, true);
            host.Joined(1);

            var again = new Player(1);
            news = host.Take(again.Send("Skill4"), 1, out input)!;
            T.Equal("1: +10 -0", string.Join(", ", Texts(news)), "the host starts over");
            var data = host.Forward(2, input, news);
            T.Equal("1: +10 -1", Take(watcher.Streams, data, 0), "so do the others, and the old button is let go");
            T.Equal("old", Take(watcher.Streams, letGo, 0), "the goodbye comes too late");
            T.Equal("old", Take(watcher.Streams, late, 0), "input from before");
        }

        [Test]
        private static void HostileMessagesAreRefusedAndChangeNothing()
        {
            var host = Host(1);
            var guest = new Player(1);
            Take(host, guest.Send(), 1);

            byte[] Raw(ushort seq, int count, Func<int, ushort> number, int acks = 0)
            {
                var ms = new MemoryStream();
                var w = new BinaryWriter(ms);
                new InputState { Slot = 1, Seq = seq }.Write(w, 0xFFFF);
                w.Write((byte)0);
                w.Write((byte)acks);
                for (int i = 0; i < acks; i++) w.Write(0);
                w.Write((byte)count);
                for (int i = 0; i < count; i++)
                {
                    w.Write(number(i));
                    for (int k = 0; k < 4; k++) w.Write(float.NaN);
                    w.Write((ushort)1); w.Write((ushort)0); w.Write((ushort)0); w.Write((byte)0); w.Write((ushort)0);
                }
                return ms.ToArray();
            }
            void Refused(byte[] data, string what) => T.Throws<InvalidDataException>(() => host.Take(data, 1, out _), what);

            Refused(Raw(100, 33, i => (ushort)(i + 10)), "too many");
            Refused(Raw(100, 255, i => (ushort)(i + 10)), "far too many");
            Refused(Raw(100, 2, i => 50), "the same twice");
            Refused(Raw(100, 2, i => (ushort)(50 - i)), "backwards");
            Refused(Raw(100, 1, i => 101), "from the future");
            Refused(Raw(100, 0, i => 0, acks: 5), "too many confirmations");
            Refused(Raw(100, 0, i => 0).Concat(new byte[] { 0 }).ToArray(), "too long");
            var stranger = Raw(100, 0, i => 0);
            stranger[0] = 7;
            Refused(stranger, "no such player");
            var whole = Raw(100, 2, i => (ushort)(i + 10));
            for (int length = 0; length < whole.Length; length++)
                T.Throws<EndOfStreamException>(() => host.Take(whole.Take(length).ToArray(), 1, out _), $"cut to {length}");

            // A history from before what has arrived is not played again.
            var news = host.Take(Raw(2, 2, i => (ushort)(i - 1)), 1, out _);
            T.Equal(0, news!.Count, "old history");
            news = host.Take(Raw(3, 1, i => 3), 1, out _);
            T.Equal(0f, news![0].Move.x, "not a number");
            Take(host, guest.Send(), 1);
            guest.Seq = 10;
            T.Equal("11: +1 -0", Take(host, guest.Send("Skill0"), 1), "an honest message still counts");
        }

        [Test]
        private static void RandomBytesDoNoHarm()
        {
            var guest = new Player(1);
            for (int i = 0; i < 6; i++) guest.Send("Skill0");
            var valid = guest.Send("Skill1");
            var host = Host(1, 2);
            var bad = new Hostile();
            foreach (var (data, what) in Hostile.Random(701, 5000, 300).Concat(Hostile.Mutated(702, 10000, valid)))
                bad.Run(() =>
                {
                    var news = host.Take(data, 1, out var input);
                    if (news != null && news.Count > InputStreams.MostEdges + 1) T.Check(false, what + ": " + news.Count);
                }, what);
            T.Check(!bad.Any, "noise: " + bad);
        }

        // The host says with a press which blow its wizard had by then. A guest cannot say so.
        [Test]
        private static void APressNamesTheLastBlow()
        {
            var host = Host(1, 2);
            var sender = new Player(1);
            var other = new InputStreams();
            var input = sender.Next(Names[0]);
            input.Blow = 99;
            var news = host.Take(sender.Streams.Pack(0, input, false), 1, out var state);
            T.Equal((ushort)7, other.Take(host.Forward(2, state, news!, 7), 0, out _)![0].Blow, "the host's word, not the guest's");
            news = host.Take(sender.Send(Names[1]), 1, out state);
            var both = host.Forward(2, state, news!, 8);
            T.Equal((ushort)7, new InputStreams().Take(both, 0, out _)![0].Blow, "a repeated press keeps its own");
            T.Equal((ushort)8, other.Take(both, 0, out _)![0].Blow, "the new one has the new one");
            var own = new InputState { Slot = 0, Seq = 1, Blow = 9 };
            own.PressedButtons.Add(Names[0]);
            var edges = new InputStreams().Take(Host(1).Pack(1, own, true), 0, out _)!;
            T.Equal((ushort)9, edges[0].Blow, "the host's own press");
            var queue = new PressQueue();
            queue.Add(edges, 0);
            T.Equal((ushort)9, queue.NextBlow, "until its turn comes");
        }
    }
}
