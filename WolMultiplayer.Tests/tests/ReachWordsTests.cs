// Network/ReachWords.cs, and its kinds in Network/ShotTargetWire.cs
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ReachWordsTests
    {
        private static readonly byte[] Kinds = { ShotTarget.Strike, ShotTarget.Wave, ShotTarget.Vine, ShotTarget.Rock };
        private static int Foe(int id) => ReachWords.KeyOf(-1, id);

        private static List<int>? Across(ReachWords words, byte kind, ushort cast, int look, IList<int> keys)
        {
            foreach (var word in ReachWords.Tell(kind, 1, cast, look, keys)) words.Hear(ShotTargetWire.Read(ShotTargetWire.Write(word)), 1f);
            return words.Take(kind, 1, cast, look, 1.1f)?.ConvertAll(ReachWords.KeyOf);
        }

        [Test]
        private static void TheHostAlsoSaysThatItFoundNobody()
        {
            foreach (byte kind in Kinds)
            {
                var words = new ReachWords();
                T.Check(words.Take(kind, 1, 7, 0, 1f) == null, "no word is not the word that there is nobody");
                var told = Across(words, kind, 7, 0, new int[0]);
                T.Check(told != null && told.Count == 0, $"kind {kind}: nobody");
                T.Check(words.Take(kind, 1, 7, 0, 1.1f) == null, "a word is for one look");
            }
        }

        [Test]
        private static void ItNamesThemInTheirOrder()
        {
            var all = new List<int> { Foe(300), 2, Foe(7), ReachWords.Unnumbered, Foe(0), Foe(9) };
            foreach (byte kind in Kinds)
                T.Check(Across(new ReachWords(), kind, 7, 0, all)!.SequenceEqual(all.Take(ReachWords.Most(kind))), $"kind {kind}: the same ones");
            var many = Enumerable.Range(0, 60).Select(Foe).ToList();
            foreach (byte kind in Kinds) T.Equal(ReachWords.Most(kind), Across(new ReachWords(), kind, 7, 0, many)!.Count, $"kind {kind}: at most");
        }

        // Many can be in reach that have no number, as the boulders of a shield in versus: the way to each tells them apart.
        [Test]
        private static void OneWithoutANumberHasItsWay()
        {
            var words = ReachWords.Tell(ShotTarget.Wave, 1, 7, 0, new[] { ReachWords.Unnumbered, Foe(0xFEFF), ReachWords.Unnumbered, 2, ReachWords.Unnumbered }, new byte[] { 1, 90, 255, 91, 0 })
                .ConvertAll(word => ShotTargetWire.Read(ShotTargetWire.Write(word)));
            T.Check(words.ConvertAll(ReachWords.WayOf).SequenceEqual(new byte[] { 1, 0, 255, 0, 0 }), "only those have a way");
            T.Check(words.ConvertAll(ReachWords.KeyOf).SequenceEqual(new[] { ReachWords.Unnumbered, Foe(0xFEFF), ReachWords.Unnumbered, 2, ReachWords.Unnumbered }), "and nobody is taken for another");
        }

        [Test]
        private static void AWordIsAboutItsOwnCastAndLook()
        {
            var words = new ReachWords();
            foreach (var word in ReachWords.Tell(ShotTarget.Strike, 1, 7, 2, new[] { Foe(5) })) words.Hear(word, 1f);
            T.Check(!words.Has(ShotTarget.Strike, 1, 7, 1) && !words.Has(ShotTarget.Strike, 1, 8, 2) && !words.Has(ShotTarget.Strike, 0, 7, 2) && !words.Has(ShotTarget.Wave, 1, 7, 2),
                "another look, cast, wizard or arcana");
            T.Check(words.Has(ShotTarget.Strike, 1, 7, 2), "its own");
            T.Check(words.Take(ShotTarget.Strike, 1, 7, 2, 9f) == null, "too old");
        }

        [Test]
        private static void HalfAWordIsNoWord()
        {
            var words = new ReachWords();
            var all = ReachWords.Tell(ShotTarget.Vine, 1, 7, 0, new[] { Foe(1), Foe(2), Foe(3) });
            words.Hear(all[0], 1f);
            words.Hear(all[2], 1f);
            T.Check(words.Take(ShotTarget.Vine, 1, 7, 0, 1f) == null, "the second is to come");
            words.Hear(all[1], 1f);
            T.Check(words.Take(ShotTarget.Vine, 1, 7, 0, 1f)!.ConvertAll(ReachWords.KeyOf).SequenceEqual(new[] { Foe(1), Foe(2), Foe(3) }), "all, in order");
        }

        [Test]
        private static void WhoIsThereOnBothScreensKeepsItsWave()
        {
            int[] Match(int[] here, int[] told, bool turn) => ReachWords.Match(here, told, here.Length > 0, turn);
            T.Check(Match(new[] { 10, 11, 12 }, new[] { 11, 10 }, true).SequenceEqual(new[] { 1, 0 }), "one too many here: it is left over");
            T.Check(Match(new[] { 10 }, new[] { 11, 10 }, true).SequenceEqual(new[] { -1, 0 }), "one is missing here");
            T.Check(Match(new[] { 10, 12 }, new[] { 10, 11 }, true).SequenceEqual(new[] { 0, 1 }), "another one here: its wave turns");
            T.Check(Match(new[] { 10, 12 }, new[] { 10, 11 }, false).SequenceEqual(new[] { 0, -1 }), "a rock does not turn");
            T.Check(ReachWords.Match(new[] { -1, -1, -1 }, new[] { 10, 11 }, false, true).SequenceEqual(new[] { -1, -1 }), "those of the ring hunt nobody");
            T.Equal(0, Match(new[] { 10 }, new int[0], true).Length, "the host found nobody: none stays");
        }

        [Test]
        private static void AsManyAsInTheGame()
        {
            T.Equal(3, ReachWords.Waves(0), "a ring of waves");
            T.Equal(1, ReachWords.Waves(1), "one");
            T.Equal(6, ReachWords.Waves(9), "six at most");
            T.Equal(5, ReachWords.Vines(0), "vines at nobody");
            T.Equal(5, ReachWords.Vines(3), "three and two at nobody");
            T.Equal(8, ReachWords.Vines(12), "eight at most");
        }

        [Test]
        private static void OnlyWhoMayBeMistakenWaits()
        {
            T.Check(ReachWords.WaitsForWord(false, true, false), "somebody at the edge");
            T.Check(!ReachWords.WaitsForWord(true, true, false), "it has found somebody");
            T.Check(!ReachWords.WaitsForWord(false, false, false), "nobody far and wide: it ends at once, as in the game");
            T.Check(!ReachWords.WaitsForWord(false, true, true), "the word is here");
        }
    }
}
