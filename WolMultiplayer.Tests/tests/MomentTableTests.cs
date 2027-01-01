using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class MomentTableTests
    {
        private static readonly List<MomentCell> Coop = MomentTable.Build(false), Versus = MomentTable.Build(true);

        [Test]
        private static void EveryCellHasANameOfItsOwn()
        {
            foreach (var cells in new[] { Coop, Versus })
            {
                T.Equal("", string.Join(", ", cells.GroupBy(c => c.Name).Where(g => g.Count() > 1).Select(g => g.Key)), "names twice");
                T.Check(cells.All(c => c.Name.IndexOfAny(new[] { '|', ',', ' ', '*' }) < 0), "a name can stand in an order and after -Cells");
            }
            T.Check(Coop.Any(c => c.Name == "shot.strike-1.freeze.host" || c.Name == "shot.strike-1.freeze.guest"), "a name says group, phase, frames, thing and caster");
        }

        // Some 5 s a cell, 30 s for one that cuts the connection: ten minutes for each quarter, so that all fit into the plan's twenty.
        [Test]
        private static void TheTenRanksFitIntoTheTime()
        {
            T.Equal("1,2,3,4,5,6,7,8,9,10", string.Join(",", Coop.Select(c => c.Rank).Distinct().OrderBy(r => r)), "ranks");
            T.Check(MomentTable.Part(Coop, 0).Count <= 4 * 120, $"{Coop.Count} cells in co-op");
            T.Check(Versus.Count <= 45, $"{Versus.Count} cells in versus");
            var rooms = MomentTable.Part(Coop, MomentTable.Rooms);
            T.Check(rooms.Count <= 12 && rooms[0].Thing == MomentThing.Drop && rooms[rooms.Count - 1].Thing == MomentThing.Room, "first the cells that cut the connection");
        }

        [Test]
        private static void EveryArcanaIsInOneGroup()
        {
            T.Equal("", string.Join(" ", MomentTable.Arcana.GroupBy(a => a).Where(g => g.Count() > 1).Select(g => g.Key)), "twice");
            T.Equal("", string.Join(" ", MomentTable.Signatures.Except(MomentTable.Arcana)), "a signature of no group");
            T.Equal(MomentTable.Signatures.Count(), MomentTable.Signatures.Distinct().Count(), "signatures");
            foreach (string id in new[] { "WindSlashBasic", "ShootFireball", "UseChaosEraser", "UseVortexOrbital", "Berserk" }) T.Check(MomentTable.Arcana.Contains(id), id);
        }

        // no-aim asked for "UseWindSlashBasic", which the game does not have: the hand stayed empty, and twelve steps tested nothing (rehearsal 2026-12-30_21-38-09).
        private static readonly Dictionary<string, string> NotInAHand = new Dictionary<string, string>
        {
            { "LightningBurstBasic", "the burst of Bolt Rail and Shock Touch, no arcana" },
            { "UseSonicBoomFlicked", "ways-UseSonicBoomFlicked: the name of a step, which puts on UseSonicBoom" },
        };

        private static IEnumerable<string> LikeArcana(string code) => code.Split('\n').Where(line => !line.TrimStart().StartsWith("//", System.StringComparison.Ordinal))
            .SelectMany(line => Regex.Matches(line, "\"([^\"]*)\"").Cast<Match>()).SelectMany(text => Regex.Split(text.Groups[1].Value, "[ ,|+]"))
            .Where(word => Regex.IsMatch(word, "^(Use[A-Z][A-Za-z]+|[A-Z][A-Za-z]+Basic)$"));

        [Test]
        private static void ScenariosNameOnlyArcanaOfTheGame()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var known = new HashSet<string>(MomentTable.Arcana.Concat(NotInAHand.Keys));
            var named = Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs")
                .SelectMany(file => LikeArcana(File.ReadAllText(file)).Select(id => new { Id = id, File = Path.GetFileName(file) })).ToList();
            T.Check(named.Count > 200, $"{named.Count} names looked at");
            T.Equal("", string.Join("; ", named.Where(one => !known.Contains(one.Id)).Select(one => one.File + ": " + one.Id).Distinct()), "no arcana of the game: see MomentTable.Groups, or say in NotInAHand what it is");
            T.Equal("", string.Join(" ", NotInAHand.Keys.Except(named.Select(one => one.Id))), "in NotInAHand, but no longer in the tests");
            T.Equal("UseWindSlashBasic", string.Join(" ", LikeArcana("X = { \"UseWindSlashBasic\" }; // \n // \"UseNothing\"").Except(known)), "the wrong name of then");
        }

        [Test]
        private static void SeedsGoThroughAllArcanaOfAGroup()
        {
            var many = Enumerable.Range(1, 40).Select(seed => MomentTable.Build(false, seed)).ToList();
            T.Check(many.All(cells => cells.Select(c => c.Name).SequenceEqual(Coop.Select(c => c.Name))), "the names stay as they are");
            T.Equal("", string.Join(" ", MomentTable.Arcana.Except(many.SelectMany(cells => cells).Select(c => c.Arcana))), "never drawn");
            T.Equal("", string.Join(" ", MomentTable.Signatures.Except(many.SelectMany(cells => cells).Where(c => c.Signature).Select(c => c.Arcana))), "never drawn as a signature");
            T.Equal(string.Join(" ", many[6].Select(c => c.Arcana + c.Next)), string.Join(" ", MomentTable.Build(false, 7).Select(c => c.Arcana + c.Next)), "the same seed, the same arcana");
            foreach (var cell in many.SelectMany(cells => cells))
            {
                T.Check(cell.Next != cell.Arcana || cell.Then == MomentThen.Same, cell.Name + ": the next arcana is another one");
                T.Check(!cell.Signature || MomentTable.Signatures.Contains(cell.Arcana), cell.Name + ": it can be the signature");
                T.Check(cell.Relic == "" || cell.Arcana == Coop.First(c => c.Name == cell.Name).Arcana, cell.Name + ": the relic needs this arcana");
            }
        }

        [Test]
        private static void NoCellIsImpossible()
        {
            foreach (var cell in Coop.Concat(Versus))
            {
                T.Check(cell.Phase != MomentPhase.Press || cell.Caster != 0, cell.Name + ": only a guest's press is refused");
                T.Check(cell.Thing != MomentThing.Death || cell.Then == MomentThen.Nothing, cell.Name + ": the dead cast nothing");
                T.Check(cell.Offset >= 0 || cell.Phase == MomentPhase.Strike, cell.Name + ": only before the arcana comes out can be told in advance");
                T.Check((cell.Thing == MomentThing.Relic) == (cell.Relic != ""), cell.Name + ": a relic to give away");
                T.Check(cell.Thing != MomentThing.Nothing || cell.Then != MomentThen.Nothing, cell.Name + ": something comes in between");
                T.Check(!cell.NewFloor && cell.Thing != MomentThing.Poison || cell.Then == MomentThen.Nothing, cell.Name + ": nothing is pressed after it");
                T.Check(cell.Thing != MomentThing.Drop && cell.Thing != MomentThing.StallOwn || cell.Caster != 0, cell.Name + ": only of a guest");
            }
            T.Check(Versus.All(c => c.Thing != MomentThing.Death && c.Thing != MomentThing.Fall), "nobody dies or falls in the arena");
            T.Check(Coop.Any(c => c.Caster == 0) && Coop.Count(c => c.Caster != 0) > 20 && Coop.All(c => c.Other != c.Caster), "both the host and a guest cast");
        }

        [Test]
        private static void TheMomentsOfKnownFaultsAreInIt()
        {
            foreach (var cells in new[] { Coop, Versus })
            {
                T.Check(cells.Any(c => c.Name == "steps-signature.press.blow.guest" || c.Name == "shot-signature.press.blow.guest"), "SWORDMISS: a signature pressed as the blow comes");
                T.Check(cells.Any(c => c.Name == "steps-signature.press.blow.then-refused.guest"), "OLDBLOW: after that a cast that is refused without a blow");
            }
        }

        [Test]
        private static void FourPartsAreTheWhole()
        {
            int inParts = Coop.Count(c => !c.NewFloor);
            var parts = Enumerable.Range(1, MomentTable.Parts).SelectMany(p => MomentTable.Part(Coop, p)).ToList();
            T.Equal(inParts, parts.Count, "cells in the parts");
            T.Equal(inParts, parts.Distinct().Count(), "different ones");
            T.Equal(inParts, MomentTable.Part(Coop, 0).Count, "0 is all of them");
            T.Equal(Coop.Count, inParts + MomentTable.Part(Coop, MomentTable.Rooms).Count, "with the rooms every cell is played");
            T.Equal(Versus.Count, MomentTable.Part(Versus, 0).Count, "in versus one run plays all");
        }

        [Test]
        private static void ANamedArcanaIsPlayedInEveryRunOfTheLastPart()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var named = MomentTable.Build(false, seed).Where(c => c.Named != "").ToList();
                T.Equal("shot.strike-1.freeze.with-UseFlameWolf.host shot.strike-1.death.with-UseFlameWolf.guest shot.strike-1.fall.with-UseFlameWolf.host", string.Join(" ", named.Select(c => c.Name)), "seed " + seed);
                T.Check(named.All(c => c.Arcana == "UseFlameWolf"), "whatever is drawn for the others");
            }
            T.Equal(3, MomentTable.Part(Coop, MomentTable.Parts).Count(c => c.Named != ""), "in the last part");
            T.Equal(3, Enumerable.Range(1, MomentTable.Rooms).Sum(p => MomentTable.Part(Coop, p).Count(c => c.Named != "")), "and in no other");
            T.Check(Coop.Concat(Versus).All(c => c.Named == "" || MomentTable.Arcana.Contains(c.Named)), "arcana of the game");
        }

        [Test]
        private static void CellsAreFoundByName()
        {
            string one = Coop[5].Name;
            T.Equal(one, string.Join(",", MomentTable.Named(Coop, " " + one + " ,").Select(c => c.Name)), "one");
            T.Equal(Coop.Count(c => c.Group == "leap" && c.Signature), MomentTable.Named(Coop, "leap-signature.*").Count, "with a star");
            T.Equal(0, MomentTable.Named(Coop, "leap").Count, "a part of a name is none");
            T.Equal(0, MomentTable.Named(Coop, ",").Count, "nothing");
        }

        [Test]
        private static void AMomentCountsOnlyWhenItCame()
        {
            var before = Coop.First(c => c.Offset == -1);
            T.Check(MomentTable.Reached(before, 0, true) && !MomentTable.Reached(before, 0, false), "one frame before");
            T.Check(MomentTable.Reached(before, 0, false, 0, true), "an arcana that comes out as its cast begins has no frame before that");
            T.Check(!MomentTable.Reached(before, 1, false, 0, true), "but a frame later is too late for it too");
            var same = Coop.First(c => c.Phase == MomentPhase.Strike && c.Offset == 0 && c.Thing == MomentThing.Blow);
            T.Check(MomentTable.Reached(same, 0, false) && MomentTable.Reached(same, 1, false), "the frame, or a neighbour");
            T.Check(!MomentTable.Reached(same, 2, false) && !MomentTable.Reached(same, 0, true), "neither later nor before it came out");
            T.Check(!MomentTable.Reached(same, 2, false, 0, true) && !MomentTable.Reached(same, 0, true, 0, true), "that says nothing about the other moments");
            T.Check(MomentTable.Reached(Coop.First(c => c.Thing == MomentThing.Grab), 8, false), "the lance flies for some frames");
            var still = Coop.First(c => c.Thing == MomentThing.StallOwn);
            T.Check(Coop.All(c => MomentTable.IsLongStall(c) == (c.Name.Contains(".after.stall"))), "the long ones");
            T.Check(MomentTable.Reached(still, 35, false) && !MomentTable.Reached(still, 60, false), "a screen that stood still for 30 frames says so afterwards");
            // Over a line of 200 ms there and back the host hears of it 12 frames later, but does its own things in the same frame as ever.
            foreach (var thing in new[] { MomentThing.Release, MomentThing.Both })
            {
                var heard = Coop.First(c => c.Thing == thing);
                T.Check(!MomentTable.Reached(heard, heard.Offset + 20, false) && MomentTable.Reached(heard, heard.Offset + 20, false, 100) && !MomentTable.Reached(heard, heard.Offset + 28, false, 100), thing + " over a long line");
            }
            T.Check(!MomentTable.Reached(same, 2, false, 100), "a blow of the host's");
        }

        [Test]
        private static void TooManyMissedMomentsProveNothing()
        {
            T.Check(MomentTable.TooFew(0, 0), "no cell at all");
            T.Check(!MomentTable.TooFew(10, 100) && MomentTable.TooFew(11, 100), "one in ten");
        }
    }
}
