// EnemyState and EnemySpawn (Network/EnemyWire.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EnemyWireTests
    {
        private static EnemyStateEntry Enemy(int i, string state = "Attack") => new EnemyStateEntry
        {
            Id = (ushort)i, X = i + 0.25f, Y = -i, Facing = (byte)(i % 5), Hp = 100 + i, MaxHp = 70000 + i, Shield = 700 * i, MaxShield = i % 5 == 2 ? 300 + i : 0,
            StateSeq = (byte)(i * 7), LastedMs = (ushort)(i * 27), AgeMs = (byte)(i % 2 == 0 ? EnemyWire.OldState : i % 255), Target = i % 3 == 0 ? EnemyWire.NoTarget : (byte)(i % 4), State = state, ArmorOff = i % 3 == 1,
            Shots = (byte)(i % 3 == 1 ? i % 256 : 0), Pieces = (byte)(i % 5 == 3 ? i % 256 : 0),
            HasGoal = i % 4 == 1, GoalX = i % 4 == 1 ? -i - 0.5f : 0f, GoalY = i % 4 == 1 ? i * 2 : 0f, GoalNumber = (byte)(i % 4 == 1 ? i % 8 : 0),
            GoalHeading = (byte)(i % 4 == 1 ? i % 256 : 0),
        };

        private static void RoundTrip(List<EnemyStateEntry> sent, string what)
        {
            var got = new List<EnemyStateEntry>();
            var read = new List<EnemyStateEntry>();
            foreach (byte[] message in EnemyWire.WriteState(40000, sent))
            {
                T.Check(message.Length <= EnemyWire.MaxMessage, $"{what}: message of {message.Length} bytes");
                T.Equal((ushort)40000, EnemyWire.ReadState(message, read), what + " tick");
                got.AddRange(read);
            }
            T.Check(sent.SequenceEqual(got), $"{what}: {got.Count} of {sent.Count} enemies came back unchanged and in order");
        }

        // More than one message by size (long names), and by the count byte (empty names).
        // attack-meets-3 2027-01-01_06-58-51, 365.7 s: a way 0.0000007 to one side went out as 0.
        [Test]
        private static void WhoGoesByWhatWasToldGoesAsTheGuests()
        {
            foreach (float units in new[] { 0.00007f, -0.00007f, 0.003f, -0.003f, 0.005f, -0.005f, 1f / 3f, -99.99f, 100f })
            {
                float told = EnemyWire.AsTold(units);
                T.Check(EnemyWire.AsTold(told) == told, $"{units} goes out as {told}, and that as itself");
                T.Check(System.Math.Abs(told - units) <= 0.5f / 128f + 0.00001f, $"{units} is hardly another one: {told}");
            }
            T.Check(EnemyWire.AsTold(-0.00007f) == 0f && !(EnemyWire.AsTold(-0.00007f) < 0f), "nothing is left of so little, on neither side");
        }

        [Test]
        private static void EveryEnemyArrivesInDatagramSizedMessages()
        {
            var longest = new string('s', EnemyWire.MaxStateName);
            RoundTrip(Enumerable.Range(0, 300).Select(i => Enemy(i)).ToList(), "usual");
            RoundTrip(Enumerable.Range(0, 300).Select(i => Enemy(i, longest)).ToList(), "longest names");
            RoundTrip(Enumerable.Range(0, 300).Select(i => Enemy(i, "")).ToList(), "no names");
            // Three bytes a letter: the size has to be counted in bytes, not letters.
            RoundTrip(Enumerable.Range(0, 40).Select(i => Enemy(i, new string('\u20ac', EnemyWire.MaxStateName))).ToList(), "wide letters");
            T.Equal(0, EnemyWire.WriteState(1, new List<EnemyStateEntry>()).Count, "nothing to send");
        }

        // The pieces of a wave share the byte of the name's number: more names than it has room for go into more messages.
        [Test]
        private static void EveryEnemyMayHaveAStateOfItsOwnAndPiecesOfAWave()
        {
            RoundTrip(Enumerable.Range(0, 300).Select(i =>
            {
                var one = Enemy(i, "s" + i);
                one.Pieces = (byte)(i % 2 == 0 ? 255 : 1);
                return one;
            }).ToList(), "a name each, with pieces");
        }

        // A helper by its number, a decoy or a wall by its place. Until 2026-12-30 only wizards were named (playthrough-earth 2026-12-30_17-08-13, 978.2 s).
        [Test]
        private static void WhatIsNoWizardIsNamedToo()
        {
            var nobody = new EnemyStateEntry { Id = 7, Hp = 240, MaxHp = 240, State = "Roll", Target = EnemyWire.NoTarget, AgeMs = EnemyWire.OldState };
            var helper = nobody;
            helper.Target = EnemyWire.NamedTarget;
            helper.TargetId = 16859;
            var wall = nobody;
            wall.Target = EnemyWire.PlaceTarget;
            wall.TargetX = -12.5f;
            wall.TargetY = 300.25f;
            RoundTrip(new List<EnemyStateEntry> { helper, wall, nobody, helper }, "a helper, a wall and nobody");
            var other = helper;
            other.TargetId++;
            var further = wall;
            further.TargetX += 1f;
            T.Check(!EnemyWire.LooksSame(helper, other) && !EnemyWire.LooksSame(wall, further) && !EnemyWire.LooksSame(helper, nobody), "another target is no news");
            int Length(EnemyStateEntry e) => EnemyWire.WriteState(1, new List<EnemyStateEntry> { e })[0].Length;
            T.Equal(Length(nobody) + 2, Length(helper), "bytes of a number");
            T.Equal(Length(nobody) + 6, Length(wall), "bytes of a place");
        }

        // It costs a byte only where an enemy has another maximum than all the others, and is news by itself.
        [Test]
        private static void TheMostThatAShieldCanBeIsToldWhereItIsUnusual()
        {
            var usual = new EnemyStateEntry { Id = 7, Hp = 240, MaxHp = 240, State = "Chase", Target = EnemyWire.NoTarget, AgeMs = EnemyWire.OldState };
            foreach (int left in new[] { 0, 75, 110, int.MaxValue })
                foreach (int most in new[] { 0, 1, 75, 125, int.MaxValue })
                {
                    var sent = usual;
                    sent.Shield = left;
                    sent.MaxShield = most;
                    RoundTrip(new List<EnemyStateEntry> { sent }, $"{left} of {most}");
                }
            var knight = usual;
            knight.MaxShield = 75;
            T.Check(!EnemyWire.LooksSame(usual, knight), "another maximum is no news");
            int Length(EnemyStateEntry e) => EnemyWire.WriteState(1, new List<EnemyStateEntry> { e })[0].Length;
            T.Equal(Length(usual) + 1, Length(knight), "bytes");
        }

        private static void Refused(EnemyStateEntry e, string what)
        {
            byte[] message = EnemyWire.WriteState(1, new List<EnemyStateEntry> { e })[0];
            T.Throws<InvalidDataException>(() => EnemyWire.ReadState(message, new List<EnemyStateEntry>()), what);
        }

        [Test]
        private static void RefusesWhatTheHostWouldNotSend()
        {
            var e = Enemy(1); e.Facing = 5; Refused(e, "facing 5");
            e = Enemy(1); e.Target = 4; Refused(e, "player 4");
            T.Throws<InvalidDataException>(() => EnemyWire.WriteState(1, new List<EnemyStateEntry>
                { Enemy(1, new string('s', EnemyWire.MaxStateName + 1)) }), "long name is not sent");

            // The same from a peer that does send it: the name is the last thing in the message.
            byte[] good = EnemyWire.WriteState(1, new List<EnemyStateEntry> { Enemy(1, new string('s', 64)) })[0];
            byte[] longer = good.Concat(new[] { (byte)'s' }).ToArray();
            longer[good.Length - 65] = 65;
            T.Throws<InvalidDataException>(() => EnemyWire.ReadState(longer, new List<EnemyStateEntry>()), "long name is not read");
        }

        [Test]
        private static void CutStateMessagesThrow()
        {
            byte[] good = EnemyWire.WriteState(9, new List<EnemyStateEntry> { Enemy(1), Enemy(2) })[0];
            for (int length = 0; length < good.Length; length++)
            {
                byte[] cut = Hostile.Cut(good, length);
                T.Throws<EndOfStreamException>(() => EnemyWire.ReadState(cut, new List<EnemyStateEntry>()), $"cut to {length}");
            }
        }

        [Test]
        private static void OddNumbers()
        {
            foreach (int hp in new[] { 0, -1, 127, 128, 16384, int.MaxValue, int.MinValue })
            {
                var e = Enemy(1); e.Hp = hp; e.MaxHp = hp;
                RoundTrip(new List<EnemyStateEntry> { e }, "hp " + hp);
            }
            foreach (float x in new[] { -512.5f, 0f, 40000f, -40000f, 1000.0078125f })
            {
                var e = Enemy(1); e.X = x;
                RoundTrip(new List<EnemyStateEntry> { e }, "x " + x);
            }
            var got = new List<EnemyStateEntry>();
            foreach (float x in new[] { 1e9f, -1e9f, float.NaN, float.PositiveInfinity })
            {
                var e = Enemy(1); e.X = x;
                EnemyWire.ReadState(EnemyWire.WriteState(1, new List<EnemyStateEntry> { e })[0], got);
                T.Check(Math.Abs(got[0].X) <= 65536f && got[0].Y == -1f, "x " + x + " became " + got[0].X);
            }
            byte[] message = EnemyWire.WriteState(1, new List<EnemyStateEntry> { Enemy(1), Enemy(2) })[0];
            message[message.Length - 1] = 2; // only one name was given
            T.Throws<InvalidDataException>(() => EnemyWire.ReadState(message, got), "name that was not given");
        }

        private static byte[] Spawn(string key = "Golem", float x = 3f, float y = -4f, string path = "a/b") =>
            EnemyWire.WriteSpawn(65000, key, x, y, new ParentRef { Kind = 1, Index = 12, ChildPath = path }, true);

        private static void Read(byte[] data) => EnemyWire.ReadSpawn(data, out _, out _, out _, out _, out _, out _, out _);

        [Test]
        private static void Spawns()
        {
            EnemyWire.ReadSpawn(Spawn(), out int id, out string key, out float x, out float y, out ParentRef parent, out bool card, out var thrown);
            T.Check(id == 65000 && key == "Golem" && x == 3f && y == -4f && card, "enemy");
            T.Check(parent.Kind == 1 && parent.Index == 12 && parent.ChildPath == "a/b", "parent");

            T.Throws<InvalidDataException>(() => Read(Spawn(key: new string('k', EnemyWire.MaxKey + 1))), "long key");
            T.Throws<InvalidDataException>(() => Read(Spawn(path: new string('p', EnemyWire.MaxPath + 1))), "long path");
            T.Throws<InvalidDataException>(() => Read(Spawn(x: float.NaN)), "NaN x");
            T.Throws<InvalidDataException>(() => Read(Spawn(y: float.PositiveInfinity)), "infinite y");
            byte[] good = Spawn();
            for (int length = 0; length < good.Length; length++)
            {
                byte[] cut = Hostile.Cut(good, length);
                T.Throws<EndOfStreamException>(() => Read(cut), $"cut to {length}");
            }
        }

        // The announcement of a boss says what he does.
        [Test]
        private static void ASpawnTellsTheState()
        {
            var boss = Enemy(5, "FinalBossChaosShield");
            boss.Id = 65000;
            foreach (bool shown in new[] { false, true })
            {
                byte[] plain = EnemyWire.WriteSpawn(65000, "FinalBoss", 3f, -4f, new ParentRef { Kind = 4, Index = -1, ChildPath = "" }, shown);
                EnemyWire.ReadSpawn(plain, out _, out _, out _, out _, out _, out bool card, out _, out var none, out _);
                T.Check(none == null && card == shown, "without a state");
                byte[] told = EnemyWire.WithState(plain, 777, boss);
                EnemyWire.ReadSpawn(told, out int id, out string key, out float x, out _, out _, out card, out _, out var state, out ushort tick);
                T.Check(id == 65000 && key == "FinalBoss" && x == 3f && card == shown && tick == 777, "the spawn");
                T.Check(state.HasValue && EnemyWire.LooksSame(state.Value, boss), "the state");
                for (int length = plain.Length; length < told.Length; length++)
                {
                    byte[] cut = Hostile.Cut(told, length);
                    T.Throws<EndOfStreamException>(() => Read(cut), $"cut to {length}");
                }
            }
            byte[] another = EnemyWire.WithState(Spawn(), 1, Enemy(2));
            T.Throws<InvalidDataException>(() => Read(another), "the state of another enemy");
        }

        // O910: a clone of the super rogue has 5, its kind 140. The guest had the 140 until the stream told of it.
        [Test]
        private static void ASpawnTellsTheHealth()
        {
            foreach (var (max, hp) in new[] { (5, 5), (25, 0), (9999, 3) })
            {
                byte[] plain = Spawn();
                byte[] told = EnemyWire.WithHealth(plain, max, hp);
                EnemyWire.ReadSpawn(plain, out _, out _, out _, out _, out _, out _, out _, out _, out _, out _, out int none, out _);
                T.Equal(0, none, "not told");
                EnemyWire.ReadSpawn(told, out int id, out _, out _, out _, out _, out bool card, out _, out var state, out _, out _, out int gotMax, out int got);
                T.Check(id == 65000 && card && state == null, "the spawn");
                T.Equal(max, gotMax, "most health");
                T.Equal(hp, got, "health");
                for (int length = plain.Length; length < told.Length; length++)
                {
                    byte[] cut = Hostile.Cut(told, length);
                    T.Throws<EndOfStreamException>(() => Read(cut), $"cut to {length}");
                }
            }
            T.Throws<InvalidDataException>(() => Read(EnemyWire.WithHealth(Spawn(), 0, 0)), "most health of 0");
        }

        // A guest gave the orbs of an ordinary summoner the attack of the super summoner in the same room.
        [Test]
        private static void AnOrbThatASuperSummonerCalledSaysSo()
        {
            foreach (bool sent in new[] { false, true })
            {
                byte[] spawn = EnemyWire.WriteSpawn(16499, "OrbChargeFamiliar", 1f, 2f, new ParentRef { Kind = 1, Index = 3, ChildPath = "" }, false, called: sent);
                EnemyWire.ReadSpawn(spawn, out _, out _, out _, out _, out _, out bool card, out _, out var state, out _, out bool called, out _, out _);
                T.Check(called == sent && !card && state == null, $"called: {sent}");
            }
        }

        // Where a part begins is dice and a matter of which places are free: the guest cannot find it out.
        [Test]
        private static void APartOfASplitComesWithItsThrow()
        {
            byte[] Part(float fromX) => EnemyWire.WriteSpawn(16414, "Blob", 0f, 3.33f, new ParentRef { Kind = EnemyWire.PartOf, Index = 16413, ChildPath = "" }, false,
                new EnemyWire.Throw { FromX = fromX, FromY = 0.72f, Height = 2.5f });
            EnemyWire.ReadSpawn(Part(-1f), out int id, out _, out _, out float y, out var parent, out _, out var thrown);
            T.Check(id == 16414 && y == 3.33f && parent.Index == 16413, "the part and where it lands");
            T.Check(thrown.FromX == -1f && thrown.FromY == 0.72f && thrown.Height == 2.5f, "from where and how high");
            T.Throws<InvalidDataException>(() => Read(Part(float.NaN)), "from nowhere");
            byte[] good = Part(0f);
            T.Throws<EndOfStreamException>(() => Read(Hostile.Cut(good, good.Length - 1)), "cut");
            T.Equal(12, good.Length - EnemyWire.WriteSpawn(16414, "Blob", 0f, 3.33f, new ParentRef { Kind = 2, Index = 16413, ChildPath = "" }, false).Length, "other enemies carry no throw");
        }

        // The aim counts for the same pick of the same state only; with nobody left also for a later one.
        [Test]
        private static void AnAimBelongsToOnePick()
        {
            var e = Enemy(1);
            e.HasGoal = true; e.StateSeq = 7; e.GoalNumber = 3;
            T.Check(e.IsAimOf(7, 3, false) && e.IsAimOf(7, 3, true), "the same pick");
            T.Check(!e.IsAimOf(8, 3, true), "another state");
            T.Check(!e.IsAimOf(7, 2, false) && e.IsAimOf(7, 2, true), "the host has picked again since");
            T.Check(!e.IsAimOf(7, 4, true), "the host found nobody any more");
            e.GoalNumber = 1;
            T.Check(e.IsAimOf(7, 257, false) && e.IsAimOf(7, 255, true) && !e.IsAimOf(7, 258, true), "the number starts over");
            e.GoalNumber = 0;
            T.Check(!e.IsAimOf(7, 0, true), "a dash");
        }

        // The places at which an ordinary enemy aims go the same way; no direction or stun may pass for one.
        // The direction in which an archer holds its bow goes the way of an aim, as a place 100 units long.
        [Test]
        private static void AnArchersHoldTakesEightBytes()
        {
            var plain = new List<EnemyStateEntry>();
            var hold = new List<EnemyStateEntry>();
            for (int i = 0; i < 48; i++)
            {
                double angle = i * Math.PI / 24;
                var e = Enemy((ushort)(i + 1));
                e.HasGoal = false;
                e.GoalX = e.GoalY = 0f;
                e.GoalNumber = e.GoalHeading = 0;
                plain.Add(e);
                e.HasGoal = true;
                e.GoalX = (float)Math.Cos(angle) * 100f;
                e.GoalY = (float)Math.Sin(angle) * 100f;
                e.GoalNumber = 1;
                hold.Add(e);
            }
            T.Check(!EnemyWire.LooksSame(plain[0], hold[0]), "the hold is news");
            var without = EnemyWire.WriteState(1, plain);
            var with = EnemyWire.WriteState(1, hold);
            int more = with.Sum(m => m.Length) - without.Sum(m => m.Length);
            T.Check(with.All(m => m.Length <= EnemyWire.MaxMessage), "message size");
            T.Check(with.Count > without.Count || more == 48 * 8, "bytes: " + more);
            int read = 0;
            foreach (var message in with)
            {
                var got = new List<EnemyStateEntry>();
                EnemyWire.ReadState(message, got);
                foreach (var e in got)
                {
                    double off = Math.Atan2(e.GoalY, e.GoalX) - (e.Id - 1) * Math.PI / 24;
                    T.Check(Math.Abs(Math.Sin(off)) < 0.0002 && Math.Cos(off) > 0, "direction of " + e.Id);
                    T.Check(e.IsAimOf(e.StateSeq, 1, false), "belongs to that state");
                    read++;
                }
            }
            T.Equal(48, read, "archers");
        }

        [Test]
        private static void HostileInput()
        {
            var hostile = new Hostile();
            var entries = new List<EnemyStateEntry>();
            byte[] state = EnemyWire.WriteState(9, new List<EnemyStateEntry> { Enemy(1), Enemy(2), Enemy(3) })[0];
            foreach (var (data, what) in Hostile.Random(601, 5000, 200).Concat(Hostile.Mutated(602, 5000, state)))
            {
                hostile.Run(() => EnemyWire.ReadState(data, entries), what);
                if (entries.Count > byte.MaxValue) T.Check(false, what + ": too many enemies");
                if (entries.Any(e => !(Math.Abs(e.X) <= 65536f && Math.Abs(e.Y) <= 65536f && Math.Abs(e.GoalX) <= 65536f && Math.Abs(e.GoalY) <= 65536f))) T.Check(false, what + ": no position");
            }
            foreach (var (data, what) in Hostile.Random(603, 5000, 200).Concat(Hostile.Mutated(604, 5000, Spawn())))
                hostile.Run(() => Read(data), what);
            T.Check(!hostile.Any, hostile.ToString());
        }
    }
}
