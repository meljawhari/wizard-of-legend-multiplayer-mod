using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // Network/MinionPairs.cs: which minion on a guest's screen is which of the host's.
    internal static class MinionPairsTests
    {
        private static MinionPairs<string>.Named Named(int id, int slot = 1, string prefab = "WaterMinion", float since = 10f) =>
            new MinionPairs<string>.Named { Id = id, Slot = slot, Prefab = prefab, Health = 20, X = 1f, Y = 2f, Since = since };

        private static void Pairs(MinionPairs<string> pairs, int id, string minion)
        {
            T.Check(pairs.TryPair(out int found, out var here), "a pair for " + id);
            T.Equal(id, found, "id");
            T.Equal(minion, here, "minion");
        }

        [Test]
        private static void EitherCanComeFirst()
        {
            var pairs = new MinionPairs<string>();
            pairs.Summoned("own", 1, "WaterMinion", 10f);
            T.Check(!pairs.TryPair(out _, out _), "not named yet");
            T.Check(pairs.Unnamed(m => m == "own") && !pairs.Unnamed(m => m == "other"), "it waits for its name");
            pairs.Name(Named(5));
            Pairs(pairs, 5, "own");
            T.Check(!pairs.Unnamed(m => m == "own"), "it has its name");
            pairs.Name(Named(6));
            T.Check(!pairs.TryPair(out _, out _), "not summoned yet");
            pairs.Summoned("late", 1, "WaterMinion", 10.2f);
            Pairs(pairs, 6, "late");
            T.Check(!pairs.Any, "nothing left");
        }

        [Test]
        private static void ADeathWaitsForTheCopyButNotForLong()
        {
            var pairs = new MinionPairs<string>();
            T.Check(!pairs.DeathWaits(5, 0f), "nobody of that number is awaited");
            pairs.Name(Named(5));
            T.Check(pairs.DeathWaits(5, 0f) && pairs.DeathWaits(5, 0.49f), "named, and its copy is not here yet");
            T.Check(!pairs.DeathWaits(6, 0f), "another one");
            T.Check(!pairs.DeathWaits(5, 0.5f), "it is not waited for any longer");
            T.Check(MinionPairs<string>.DeathSec < MinionPairs<string>.CreateSec, "over before the cast is made up for");
            pairs.Summoned("late", 1, "WaterMinion", 10.1f);
            Pairs(pairs, 5, "late");
            T.Check(!pairs.DeathWaits(5, 0f), "it is here: it dies now");
        }

        [Test]
        private static void ThoseWithoutANameAreAllThere()
        {
            var pairs = new MinionPairs<string>();
            pairs.Summoned("first", 1, "WaterMinion", 10f);
            pairs.Summoned("second", 1, "WaterMinion", 10f);
            pairs.Name(Named(5));
            Pairs(pairs, 5, "first");
            var unnamed = new System.Collections.Generic.List<string>();
            pairs.UnnamedInto(unnamed);
            T.Equal("second", string.Join(",", unnamed.ToArray()), "the first has its name");
        }

        [Test]
        private static void TheOldestOfTheSameWizardAndKind()
        {
            var pairs = new MinionPairs<string>();
            pairs.Summoned("other wizard", 0, "WaterMinion", 10f);
            pairs.Summoned("other kind", 1, "ChaosMinion", 10f);
            pairs.Summoned("first", 1, "WaterMinion", 10f);
            pairs.Summoned("second", 1, "WaterMinion", 10f);
            pairs.Name(Named(5));
            pairs.Name(Named(6));
            Pairs(pairs, 5, "first");
            Pairs(pairs, 6, "second");
            T.Check(!pairs.TryPair(out _, out _), "the others have no name");
        }

        [Test]
        private static void OneThatNeverWasIsNotWaitedFor()
        {
            var pairs = new MinionPairs<string>();
            pairs.Summoned("refused", 1, "WaterMinion", 10f);
            pairs.Summoned("cast", 1, "WaterMinion", 11f);
            pairs.Forget("refused");
            pairs.Name(Named(5));
            T.Check(pairs.TryPair(out _, out var taken) && taken == "cast", "the name goes to the one that the host has: " + taken);
            T.Check(pairs.NextUnknown(20f) == null, "and nothing is left to end");
        }

        [Test]
        private static void WhatOnlyOneSideHasComesOutAfterItsTime()
        {
            var pairs = new MinionPairs<string>();
            pairs.Name(Named(5, since: 10f));
            T.Check(!pairs.TryMissing(10.9f, Here, out _), "still time");
            T.Check(pairs.TryMissing(11.1f, Here, out var missing), "missing here");
            T.Equal(5, missing.Id, "which");
            T.Check(!pairs.TryMissing(12f, Here, out _), "only once");

            pairs.Summoned("own", 1, "WaterMinion", 10f);
            T.Equal(null, pairs.NextUnknown(11.9f), "still time");
            T.Equal("own", pairs.NextUnknown(12.1f), "the host has none");
            T.Equal(null, pairs.NextUnknown(13f), "only once");
        }

        private static bool Here(int slot) => true;

        // join-state 2026-12-27_11-42-12: the word was here 0.55 to 0.77 s before the first wizard. On a slower computer it was used up before that.
        [Test]
        private static void AWordWaitsForItsWizard()
        {
            var pairs = new MinionPairs<string>();
            pairs.Name(Named(5, since: 10f));
            T.Check(!pairs.TryMissing(15f, slot => slot != 1, out _), "its wizard is not there yet");
            T.Check(pairs.Any, "and the word is kept");
            T.Check(pairs.TryMissing(15.1f, slot => slot == 1, out var missing), "now it is");
            T.Equal(5, missing.Id, "which");
            T.Check(!pairs.TryMissing(16f, Here, out _), "only once");
        }

        [Test]
        private static void OneThatDiedOnTheHostIsNotMade()
        {
            var pairs = new MinionPairs<string>();
            pairs.Name(Named(5));
            pairs.Forget(5);
            T.Check(!pairs.TryMissing(20f, Here, out _), "forgotten");
            pairs.Name(Named(6));
            pairs.Clear();
            T.Check(!pairs.Any, "a new floor");
        }
    }
}
