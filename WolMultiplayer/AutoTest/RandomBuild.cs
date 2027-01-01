#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // What the random wizards wear and carry: an outfit, three to six relics and a hand of arcana, all from the seed, host and guests alike, and
    // other ones each round. The relics are dealt from a shuffled pack, so that some seventy builds have every relic of the game once.
    // Uses no Unity type and no random numbers but its own: unit tests. Wardrobe puts it on in the game.

    /// <summary>What the pack has to know of a relic.</summary>
    internal sealed class RelicCard
    {
        internal string Id = "";
        internal bool Cursed;
        internal bool HubOnly;                               // sold by the cursed merchant in the hub only
        internal string[] Of = new string[0];                // a set or a group: nobody finds it, it comes of these
        internal int Needed;                                 // so many of them, any
        internal readonly HashSet<string> Not = new HashSet<string>(); // the game lets nobody carry it with these
    }

    internal sealed class RandomBuild
    {
        internal const string None = "-";

        internal string Outfit = None;
        internal readonly List<string> Relics = new List<string>(); // in the order in which they are put on
        internal readonly int[] Hand = new int[MomentPlan.Buttons + 1]; // numbers as in MomentStretch.Arms

        /// <summary>One line, never with '|', ',' or ';'.</summary>
        public override string ToString() => string.Join(" ", new[] { Outfit }.Concat(Relics).ToArray());

        internal static RandomBuild Read(IEnumerable<string> words)
        {
            var all = words.ToList();
            var build = new RandomBuild { Outfit = all[0] };
            build.Relics.AddRange(all.Skip(1));
            return build;
        }

        /// <summary>Whether the text is these names, each there once and none with a space, in the order of their letters and with a space between; None for no name.
        /// Asked in every frame, so nothing is put together. The text has to be in that order itself.</summary>
        internal static bool IsJoined(ICollection<string> names, string text)
        {
            if (names.Count == 0) return text == None;
            int length = names.Count - 1;
            foreach (string name in names)
            {
                length += name.Length;
                if (length > text.Length || !HasWord(text, name)) return false;
            }
            return length == text.Length;
        }

        private static bool HasWord(string text, string word)
        {
            for (int at = 0; (at = text.IndexOf(word, at, StringComparison.Ordinal)) >= 0; at++)
                if ((at == 0 || text[at - 1] == ' ') && (at + word.Length == text.Length || text[at + word.Length] == ' ')) return true;
            return false;
        }
    }

    /// <summary>The pack of one seed. Every screen that asks for the same rounds gets the same builds.</summary>
    internal sealed class BuildDeck
    {
        internal const int Fewest = 3, Most = 6;
        // The game's own limits: the merchant in the hub sells one cursed relic for a run, and a floor may have a second one. The bag holds twelve.
        internal const int MostCursed = 2, MostFromHub = 1;

        private readonly MomentDice _dice;
        private readonly Dictionary<string, RelicCard> _known;
        private readonly List<RelicCard> _all, _pack = new List<RelicCard>();
        private readonly string[] _outfits;
        private readonly List<string> _wardrobe = new List<string>();
        private readonly int _wizards;
        private readonly List<RandomBuild[]> _rounds = new List<RandomBuild[]>();

        /// <param name="relics">None: outfits and hands only, as in the arena, where the game has no relics.</param>
        internal BuildDeck(int seed, int wizards, IEnumerable<RelicCard> relics, IEnumerable<string> outfits)
        {
            _dice = new MomentDice(unchecked(seed * 31 + 7)); // not the numbers of the list of deeds
            _wizards = wizards;
            _all = relics.OrderBy(card => card.Id, StringComparer.Ordinal).ToList();
            _known = _all.ToDictionary(card => card.Id);
            _outfits = outfits.OrderBy(id => id, StringComparer.Ordinal).ToArray();
        }

        /// <summary>By wizard. Round 0 is the first.</summary>
        internal RandomBuild[] Round(int number)
        {
            while (_rounds.Count <= number) _rounds.Add(Deal());
            return _rounds[number];
        }

        private RandomBuild[] Deal()
        {
            var round = new RandomBuild[_wizards];
            for (int wizard = 0; wizard < _wizards; wizard++)
            {
                var build = round[wizard] = new RandomBuild();
                for (int i = 0; i < build.Hand.Length; i++)
                    build.Hand[i] = i < MomentPlan.Buttons ? _dice.Below(MomentPlan.Numbers) : MomentPlan.FirstArcana + _dice.Below(MomentPlan.Buttons - MomentPlan.FirstArcana);
                if (_outfits.Length > 0) build.Outfit = Outfit(round, wizard);
                int wanted = _all.Count == 0 ? 0 : Fewest + _dice.Below(Most - Fewest + 1);
                while (build.Relics.Count < wanted && Take(build)) { }
            }
            return round;
        }

        // The game does not give the first two to two wizards at once, nor while the one before still has it on.
        private string Outfit(RandomBuild[] round, int wizard)
        {
            var last = _rounds.Count > 0 ? _rounds[_rounds.Count - 1] : new RandomBuild[0];
            for (int refills = 0; ; refills++)
            {
                int at = _wardrobe.FindIndex(one => refills > 1 || !round.Any(b => b != null && b.Outfit == one) && !last.Where((b, slot) => slot != wizard).Any(b => b.Outfit == one));
                if (at < 0)
                {
                    Shuffle(_outfits, _wardrobe);
                    continue;
                }
                string outfit = _wardrobe[at];
                _wardrobe.RemoveAt(at);
                return outfit;
            }
        }

        // The first of the pack that this wizard may carry. False: none.
        private bool Take(RandomBuild build)
        {
            for (int refills = 0; refills < 2; refills++)
            {
                for (int i = 0; i < _pack.Count; i++)
                {
                    var ids = Pieces(_pack[i]);
                    if (!Fits(build, ids)) continue;
                    build.Relics.AddRange(ids);
                    _pack.RemoveAt(i);
                    return true;
                }
                Shuffle(_all, _pack);
            }
            return false;
        }

        private void Shuffle<T>(IList<T> from, List<T> under)
        {
            var fresh = from.ToList();
            for (int i = fresh.Count - 1; i > 0; i--)
            {
                int j = _dice.Below(i + 1);
                T one = fresh[i];
                fresh[i] = fresh[j];
                fresh[j] = one;
            }
            under.AddRange(fresh);
        }

        // What has to be picked up for it.
        private List<string> Pieces(RelicCard card)
        {
            if (card.Of.Length == 0) return new List<string> { card.Id };
            var left = card.Of.ToList();
            while (left.Count > card.Needed) left.RemoveAt(_dice.Below(left.Count));
            return left.SelectMany(id => Pieces(_known[id])).ToList();
        }

        private bool Fits(RandomBuild build, List<string> ids)
        {
            var all = build.Relics.Concat(ids).Select(id => _known[id]).ToList();
            // A set of two cursed ones comes alone.
            return all.Select(card => card.Id).Distinct().Count() == all.Count && all.Count(card => card.Cursed) <= MostCursed && all.Count(card => card.HubOnly) <= MostFromHub
                && !all.Any(card => all.Any(other => card.Not.Contains(other.Id)));
        }
    }
}
#endif
