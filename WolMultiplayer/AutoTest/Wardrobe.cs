#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Puts a RandomBuild on. The relics are the host's to give, and the guests hear of them as of any other (RunRestore's list); outfit and hand each game
    /// gives to its own wizard, and the friends hear of them by PlayerConfig.
    /// </summary>
    [ModFeature]
    internal static class Wardrobe
    {
        // Playthroughs, whose steps need all of this: relic, what of the test it would end. In moments-random and the soak nobody goes without any.
        internal static readonly string[][] NotInARun =
        {
            new[] { "BuffWithFriendship", "the game holds no duel while somebody carries it" },
            new[] { "ReplaceNonCursedRelics", "every relic that is bought or found becomes another one, and the test waits for the one it bought" },
            new[] { "FlatDamage", "every blow takes 99, also the one with which the test ends a fight, and the last bosses have some thousands" },
        };

        internal static List<RelicCard> Relics(params string[][] without)
        {
            var cards = LootManager.completeItemDict.Values.Select(item => new RelicCard { Id = item.ID, Cursed = item.isCursed, HubOnly = item.hubOnly }).ToDictionary(card => card.Id);
            foreach (var recipe in ItemRecipe.recipes)
                if (cards.TryGetValue(recipe.Key, out var set) && recipe.Value.All(cards.ContainsKey)) { set.Of = recipe.Value; set.Needed = recipe.Value.Length; }
            foreach (var group in GroupItemManager.groupsDict)
                if (cards.TryGetValue(group.Key, out var card)) { card.Of = group.Value.Where(cards.ContainsKey).ToArray(); card.Needed = 2; }
            foreach (var some in LootManager.mutuallyExclusiveItems)
                foreach (string one in some.Where(cards.ContainsKey))
                    cards[one].Not.UnionWith(some.Where(other => other != one));
            foreach (string id in without.Select(entry => entry[0]))
                foreach (var gone in cards.Values.Where(card => card.Id == id || card.Of.Contains(id)).ToList()) cards.Remove(gone.Id);
            return cards.Values.ToList();
        }

        internal static string[] Outfits() => Outfit.OutfitList.Select(outfit => outfit.outfitID).ToArray();

        /// <summary>"-" if none.</summary>
        internal static string Carried(Player wizard) => wizard.inventory.itemDict.Count == 0 ? RandomBuild.None
            : string.Join(" ", wizard.inventory.itemDict.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray());

        /// <summary>Whether this is what Carried says now, without putting it together: some ask in every frame.</summary>
        internal static bool Carries(Player wizard, string carried) => RandomBuild.IsJoined(wizard.inventory.itemDict.Keys, carried);

        /// <summary>Host. A group that goes may leave a relic behind, and some put others in their place.</summary>
        internal static void TakeOff(Player wizard, Func<Item, bool>? which = null)
        {
            var bag = wizard.inventory;
            for (int round = 0; round < 5; round++)
            {
                var gone = bag.itemDict.Where(relic => which == null || which(relic.Value)).Select(relic => relic.Key).ToList();
                if (gone.Count == 0) return;
                foreach (string id in gone) bag.RemoveItem(id, true, false);
            }
        }

        private const string ClearsTheBag = "DamageUpClearInventory";

        // ReplaceNonCursedRelics announces what it puts in the place of others, though the test puts everything on without a word. In play the guests hear of the pickup
        // and announce it too; here they only get the list, and the host alone had the sound and the burst (moments-random 2026-12-29_01-55-47, 239.2 s).
        private static bool _silent;

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(Inventory), "AddItem", new[] { typeof(Item), typeof(bool), typeof(bool) }), prefix: new HarmonyMethod(typeof(Wardrobe), nameof(WithoutAWord)));

        private static void WithoutAWord(ref bool __1)
        {
            if (_silent) __1 = false;
        }

        /// <summary>Host.</summary>
        internal static void PutOn(Player wizard, IEnumerable<string> relics)
        {
            _silent = true;
            try
            {
                // The one that takes all others away as it is picked up comes first.
                foreach (string relic in relics.OrderBy(id => id == ClearsTheBag ? 0 : 1)) wizard.inventory.AddItem(relic, false, true);
            }
            finally { _silent = false; }
        }

        /// <summary>
        /// Goes on by itself for as long as it is carried, so that with it nothing ever comes to rest: auras and disasters that strike by the clock, and
        /// familiars, which shoot at what is near.
        /// </summary>
        internal static bool IsRestless(Item relic) => relic is FireAuraItem || relic is FrostAura || relic is LightningAura || relic is PoisonAura || relic is WindAuraItem
            || relic is RandomDisasters || relic is ChargeFamiliarItem || relic.ID == AuraGroupItem.staticID || relic.ID == ChargeFamiliarGroupItem.staticID;

        internal static bool IsRestless(string id) => LootManager.completeItemDict.TryGetValue(id, out Item relic) && IsRestless(relic);

        /// <summary>A cursed relic that this wizard carries lets the game hand over no such relic.</summary>
        internal static bool IsRuledOut(Player wizard, string relic) => LootManager.mutuallyExclusiveItems.Any(some => some.Contains(relic)
            && some.Any(other => other != relic && wizard.inventory.itemDict.TryGetValue(other, out Item carried) && carried.isCursed));

        /// <summary>Six names and the button of the signature. No arcana twice; the signature is one that has it. A number from MomentPlan.Numbers on: one that works step by step.</summary>
        internal static string HandOf(int[] numbers)
        {
            var all = GameController.playerScripts[0].skillsDict.Values.Where(s => SpellSweepProof.IsOffered(s.skillID)).OrderBy(s => s.skillID, StringComparer.Ordinal).ToList();
            var names = new List<string>();
            int signature = numbers[MomentPlan.Buttons];
            for (int i = 0; i < MomentPlan.Buttons; i++)
            {
                var fit = all.Where(s => !names.Contains(s.skillID) && (i == 0 ? s.isBasic : i == MomentPlan.DashButton ? s.isDash
                    : !s.isBasic && !s.isDash && (i != signature || s.hasSignatureVariant) && (numbers[i] < MomentPlan.Numbers || CastMakers.WorksInSteps(s)))).ToList();
                names.Add(fit[numbers[i] % fit.Count].skillID);
            }
            return string.Join(",", names.ToArray()) + "," + signature;
        }

        /// <summary>
        /// Another arcana into one slot of a hand. Two slots with the same arcana are one and the same to the game: the later one takes the signature from the
        /// other, so such a hand is never on (step-ways 2026-12-29_03-31-33: ShootFireball, which a new wizard has in the slot beside). So the other slot gets
        /// what was in this one.
        /// </summary>
        internal static void Put(RunArcana[] hand, int slot, RunArcana wanted)
        {
            var before = hand[slot];
            for (int i = 0; i < hand.Length; i++)
                if (i != slot && wanted.Id != "" && hand[i].Id == wanted.Id) hand[i] = new RunArcana { Id = before.Id == wanted.Id ? "" : before.Id };
            hand[slot] = wanted;
        }

        internal static RunArcana[] Arcana(string hand)
        {
            string[] parts = hand.Split(',');
            int signature = int.Parse(parts[MomentPlan.Buttons]);
            return Enumerable.Range(0, MomentPlan.Buttons).Select(i => new RunArcana { Id = parts[i], Signature = i == signature, Upgraded = i == signature }).ToArray();
        }

        /// <summary>Whether this screen shows the wizard so. from: the first slot that is looked at.</summary>
        internal static bool Wears(Player wizard, string outfit, RunArcana[] hand, int from = 0) => (outfit == RandomBuild.None || wizard.outfitID == outfit)
            && Enumerable.Range(from, hand.Length - from).All(i => PlayerConfigSync.Is(wizard.assignedSkills[i], hand[i]));

        /// <summary>Every game for its own wizard, again and again until <see cref="Wears"/>: one of the first two outfits is not to be had while another wizard has it on.</summary>
        internal static void PutOnOwn(Player own, string outfit, RunArcana[] hand, int from = 0)
        {
            if (Wears(own, outfit, hand, from)) return;
            if (outfit != RandomBuild.None && own.outfitID != outfit)
            {
                Outfit.OutfitDict[outfit].unlocked = true; // in the sandbox save only
                own.EquipOutfit(outfit);
            }
            var wanted = own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).Take(from).Concat(hand.Skip(from)).ToArray();
            if (from > 0) for (int i = 0; i < from; i++) wanted[i].Signature = wanted[i].Upgraded = false; // there is one signature
            PlayerConfigSync.GiveArcana(own, wanted, new RunArcana { Id = "" });
            PlayerConfigSync.Hurry();
        }

        private static float _thiefsChance = -1f;

        /// <summary>
        /// Host. While a build is put on, the relic that takes an arcana or a relic after a hurt takes none (LoseArcanaRelicOnHurtChance): the host decides that, the guests hear of it.
        /// It took one 0.2 s after all three screens had shown the build, and before each had looked, so that no screen ever showed it (soak-coop-3p 2026-12-29_22-02-08, build 26).
        /// As the fight begins it takes as always.
        /// </summary>
        internal static void KeepAll(bool keep)
        {
            var chance = AccessTools.Field(typeof(LoseArcanaRelicOnHurtChance), "stealChance");
            if (_thiefsChance < 0f) _thiefsChance = (float)chance.GetValue(null);
            chance.SetValue(null, keep ? -1f : _thiefsChance);
        }

        internal static int Seed => Plugin.AutoTestScenario.ConfigFile.Bind("AutoTest", "Seed", 1, "").Value;

        private static readonly BoolVarStatMod _survives = new BoolVarStatMod("WardrobeStands", true, 0);

        /// <summary>Every screen, every frame: in a fight this wizard is hurt like the others but does not fall, so that the run goes on. -1: none.</summary>
        internal static void KeepStanding(int slot)
        {
            if (GameController.playerScripts == null) return; // at the title
            foreach (Player? wizard in GameController.playerScripts)
            {
                if (wizard == null || wizard.health == null) continue;
                if (wizard.playerID != slot) wizard.health.deathProof.RemoveMod(_survives);
                else if (!wizard.health.deathProof.CurrentValue) wizard.health.deathProof.AddMod(_survives);
            }
        }

        internal static string Describe(RandomBuild build, string hand) => $"{build.Outfit}, {hand}, {(build.Relics.Count == 0 ? "no relics" : string.Join(" ", build.Relics.ToArray()))}";
    }
}
#endif
