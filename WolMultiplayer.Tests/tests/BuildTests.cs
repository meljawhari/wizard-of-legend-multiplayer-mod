using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    // The builds of the random wizards: every relic comes up, for the host and for each guest alike, and no build is one that the game would not let a player have.
    internal static class BuildTests
    {
        private const int Seeds = 200, Wizards = 3, Stretches = 26;
        private const int Arcana = 97; // about as many as the game has for a button; a number of a hand counts round and round (Wardrobe.HandOf)

        // A pack about as large as the game's: some 300 relics, 74 of them cursed, 20 of those the hub's; sets of two, groups of which any two do, and some that rule each other out.
        private static List<RelicCard> Pack()
        {
            var cards = Enumerable.Range(0, 300).Select(i => new RelicCard { Id = "relic" + i.ToString("000"), Cursed = i < 74, HubOnly = i < 20 }).ToList();
            void Apart(params int[] some) { foreach (int one in some) cards[one].Not.UnionWith(some.Where(other => other != one).Select(other => cards[other].Id)); }
            Apart(70, 71, 72);
            Apart(30, 100, 101);
            for (int i = 0; i < 12; i++) cards.Add(new RelicCard { Id = "set" + i, Of = new[] { cards[200 + 2 * i].Id, cards[201 + 2 * i].Id }, Needed = 2 });
            cards.Add(new RelicCard { Id = "cursed set", Cursed = true, Of = new[] { cards[40].Id, cards[41].Id }, Needed = 2 });
            cards.Add(new RelicCard { Id = "group", Of = Enumerable.Range(250, 6).Select(i => cards[i].Id).ToArray(), Needed = 2 });
            return cards;
        }

        private static string[] Outfits() => Enumerable.Range(0, 20).Select(i => "outfit" + i).ToArray();
        private static BuildDeck Deck(int seed) => new BuildDeck(seed, Wizards, Pack(), Outfits());

        [Test]
        private static void EveryRelicComesUpForHostAndGuestsAlike()
        {
            var cards = Pack();
            var relics = cards.Where(card => card.Of.Length == 0).ToDictionary(card => card.Id, card => new int[Wizards]);
            var outfits = Outfits().ToDictionary(id => id, id => new int[Wizards]);
            var cursed = new int[Wizards];
            var arcana = Enumerable.Range(0, Arcana).ToDictionary(n => "arcana" + n, n => new int[Wizards]);
            for (int seed = 1; seed <= Seeds; seed++)
            {
                var deck = Deck(seed);
                var once = new HashSet<string>();
                for (int round = 0; round < Stretches; round++)
                {
                    var builds = deck.Round(round);
                    for (int wizard = 0; wizard < Wizards; wizard++)
                    {
                        foreach (string id in builds[wizard].Relics)
                        {
                            relics[id][wizard]++;
                            once.Add(id);
                            if (cards.First(card => card.Id == id).Cursed) cursed[wizard]++;
                        }
                        outfits[builds[wizard].Outfit][wizard]++;
                        for (int i = 1; i < MomentPlan.Buttons; i++) arcana["arcana" + builds[wizard].Hand[i] % Arcana][wizard]++;
                    }
                }
                T.Check(once.Count >= 0.95 * relics.Count, $"seed {seed}: one run has only {once.Count} of {relics.Count} relics");
            }
            Even("relic", relics, 0.6);
            Even("outfit", outfits, 0.8);
            Even("arcana", arcana, 0.6);
            for (int wizard = 0; wizard < Wizards; wizard++)
            {
                T.Check(cursed[wizard] >= 0.9 * cursed.Sum() / Wizards, $"slot {wizard} has {cursed[wizard]} of {cursed.Sum()} cursed relics");
            }
        }

        // Nobody has less than this share of an even one of any.
        private static void Even(string what, Dictionary<string, int[]> counted, double least)
        {
            for (int wizard = 0; wizard < Wizards; wizard++)
                Console.WriteLine($"{what}s of slot {wizard}: {counted.Values.Sum(by => by[wizard])}, the rarest {counted.Values.Min(by => by[wizard])} times, the most frequent {counted.Values.Max(by => by[wizard])}");
            double even = counted.Values.Average(by => by.Average());
            foreach (var one in counted)
                for (int wizard = 0; wizard < Wizards; wizard++)
                    T.Check(one.Value[wizard] >= least * even, $"{what} {one.Key}: slot {wizard} has it {one.Value[wizard]} times, an even share is {even:0}");
        }

        [Test]
        private static void NoBuildIsOneThatTheGameForbids()
        {
            var known = Pack().ToDictionary(card => card.Id);
            for (int seed = 1; seed <= Seeds; seed++)
            {
                var deck = Deck(seed);
                RandomBuild[] last = null;
                for (int round = 0; round < Stretches; round++)
                {
                    var builds = deck.Round(round);
                    foreach (var build in builds)
                    {
                        string name = $"seed {seed}, round {round}: {build}";
                        var has = build.Relics.Select(id => known[id]).ToList();
                        // The last one that is dealt may be a set of two.
                        T.Check(has.Count >= BuildDeck.Fewest && has.Count <= BuildDeck.Most + 1, name + " number of relics");
                        T.Equal(has.Count, build.Relics.Distinct().Count(), name + " none twice");
                        T.Check(has.Count(card => card.Cursed) <= BuildDeck.MostCursed && has.Count(card => card.HubOnly) <= BuildDeck.MostFromHub, name + " cursed ones");
                        T.Check(has.All(card => card.Of.Length == 0), name + " a set cannot be found");
                        T.Check(!has.Any(card => has.Any(other => card.Not.Contains(other.Id))), name + " two that rule each other out");
                    }
                    T.Equal(Wizards, builds.Select(build => build.Outfit).Distinct().Count(), "everybody wears another outfit");
                    if (last != null)
                        for (int slot = 0; slot < Wizards; slot++)
                            T.Check(!last.Where((_, other) => other != slot).Any(b => b.Outfit == builds[slot].Outfit), "nobody is given what another one still has on");
                    last = builds;
                }
            }
        }

        [Test]
        private static void ASetIsDealtAsItsParts()
        {
            var cards = new List<RelicCard>
            {
                new RelicCard { Id = "a" }, new RelicCard { Id = "b" }, new RelicCard { Id = "c" }, new RelicCard { Id = "d" }, new RelicCard { Id = "e" },
                new RelicCard { Id = "ab", Of = new[] { "a", "b" }, Needed = 2 }, new RelicCard { Id = "abc", Of = new[] { "ab", "c" }, Needed = 2 },
            };
            var deck = new BuildDeck(1, 1, cards, new[] { "robe" });
            var builds = Enumerable.Range(0, 60).Select(round => deck.Round(round)[0]).ToList();
            T.Check(builds.Any(build => new[] { "a", "b", "c" }.All(build.Relics.Contains)), "the set of a set comes of all three");
            T.Check(builds.All(build => build.Relics.All(id => id.Length == 1)), "only what can be found");
        }

        [Test]
        private static void ASeedIsTheSameBuildEveryTime()
        {
            string All(BuildDeck deck) => string.Join("\n", Enumerable.Range(0, Stretches).SelectMany(round => deck.Round(round)).Select(build => build + " / " + string.Join(" ", build.Hand)).ToArray());
            var late = Deck(7);
            late.Round(Stretches - 1); // whoever asks for a later round first
            T.Equal(All(Deck(7)), All(late), "the same seed");
            var turned = Pack();
            turned.Reverse();
            T.Equal(All(Deck(7)), All(new BuildDeck(7, Wizards, turned, Outfits().Reverse())), "whatever order the game lists them in");
            T.Check(All(Deck(7)) != All(Deck(8)), "another seed");
            var rounds = Enumerable.Range(0, Stretches).Select(round => string.Join("/", Deck(7).Round(round).Select(build => build.ToString()).ToArray())).ToList();
            T.Equal(Stretches, rounds.Distinct().Count(), "another build each round");
        }

        [Test]
        private static void InTheArenaThereAreOutfitsAndHandsButNoRelics()
        {
            var builds = new BuildDeck(3, 2, new RelicCard[0], Outfits()).Round(5);
            T.Check(builds.All(build => build.Relics.Count == 0 && build.Outfit != RandomBuild.None), "outfit only");
            T.Check(builds.Any(build => build.Hand.Any(number => number > 0)), "a hand");
        }

        [Test]
        private static void AListWithBuildsIsReadAsItWasWritten()
        {
            var plan = MomentPlan.Make(5, Wizards, MomentForm.Fight);
            string bare = string.Join("\n", plan.All.Select(stretch => stretch.Write()).ToArray());
            plan.Dress(Deck(5));
            foreach (var stretch in plan.All)
            {
                string text = stretch.Write();
                T.Equal(text, MomentPlan.Read(text).All.Single().Write(), "stretch " + stretch.Number);
                T.Equal(Wizards, MomentPlan.Read(text).All.Single().Builds.Count, "the builds are in it");
            }
            T.Equal(bare, string.Join("\n", MomentPlan.Make(5, Wizards, MomentForm.Fight).All.Select(stretch => stretch.Write()).ToArray()), "the deeds of a seed stay what they were");
        }

        [Test]
        private static void AFaultOfOneRelicIsShortenedToThatRelic()
        {
            var plan = MomentPlan.Make(5, Wizards, MomentForm.Fight);
            plan.Dress(Deck(5));
            var whole = plan.All.First(stretch => stretch.Deeds.Any(deed => deed.Wizard == 1));
            string guilty = whole.Builds[1].Relics[1];
            bool Fails(MomentStretch stretch) => stretch.Builds[1].Relics.Contains(guilty) && stretch.Deeds.Any(deed => deed.Wizard == 1);
            var shortener = new MomentShortener(whole);
            for (int i = 0; i < 500; i++)
            {
                var next = shortener.Next();
                if (next == null) break;
                shortener.Say(Fails(next));
            }
            T.Equal(guilty, string.Join(" ", shortener.Best.Builds.SelectMany(build => build.Relics).ToArray()), "only this relic is left");
            T.Equal(1, shortener.Best.Deeds.Count, "and one deed");
        }

        // O719: as comparing with the names put in order and joined.
        [Test]
        private static void NamesAreComparedAsIfTheyWereJoined()
        {
            string[] all = { "A", "AB", "B", "BA", "Relic", "RelicTwo", "Two" };
            string Joined(System.Collections.Generic.IEnumerable<string> some) => some.Any() ? string.Join(" ", some.OrderBy(id => id, StringComparer.Ordinal).ToArray()) : RandomBuild.None;
            var sets = Enumerable.Range(0, 1 << all.Length).Select(bits => all.Where((_, i) => (bits >> i & 1) != 0).Reverse().ToList()).ToList();
            var texts = sets.Select(Joined).ToList();
            for (int i = 0; i < sets.Count; i++)
                for (int k = 0; k < texts.Count; k++)
                    if (RandomBuild.IsJoined(sets[i], texts[k]) != (Joined(sets[i]) == texts[k])) T.Check(false, $"{Joined(sets[i])} and {texts[k]}");
            T.Check(!RandomBuild.IsJoined(sets[1], "") && !RandomBuild.IsJoined(sets[0], ""), "nothing said yet");
        }
    }
}
