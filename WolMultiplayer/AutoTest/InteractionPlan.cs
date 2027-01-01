#if DEBUG
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>Somebody or something in the game that a player can use by walking up to it.</summary>
    internal sealed class Interaction
    {
        internal readonly string Id;       // the game's class, or a name of ours for goods and places that share one
        internal readonly bool OfTheGame;  // tools/Catalog finds it in the game's code: a class derived from Npc
        internal readonly string[] Tests;  // the scenarios that use it. None: coverage/not-synced.tsv says why

        internal Interaction(string id, bool ofTheGame, params string[] tests)
        {
            Id = id;
            OfTheGame = ofTheGame;
            Tests = tests;
        }
    }

    /// <summary>People of one name in a scene whom the game gives no way to talk to.</summary>
    internal sealed class SilentPeople
    {
        internal readonly string Scene, Name, Reason; // Name: the object's
        internal readonly int Count;

        internal SilentPeople(string scene, string name, int count, string reason)
        {
            Scene = scene;
            Name = name;
            Count = count;
            Reason = reason;
        }
    }

    // Every interaction of the game and the scenarios that use it (kind "interaction" of tools/Catalog). Without the game,
    // so that the unit tests can check it: a person whom the game has and this list has not fails there.
    internal static class InteractionPlan
    {
        internal static readonly Interaction[] All =
        {
            new Interaction("BankerNpc", true, "room-npcs", "by-hand"),
            new Interaction("BossNpc", true, "talk-sweep"),
            new Interaction("BossRushNpc", true, "run-people", "run-people-locked"),
            new Interaction("BroomNpc", true),
            new Interaction("CollectorNpc", true, "room-npcs"),
            new Interaction("DifficultyNpc", true, "run-people"),
            new Interaction("DoctorNpc", true, "room-npcs", "by-hand"),
            new Interaction("EpicBeardWizardNpc", true, "run-people"),
            new Interaction("JewelerNpc", true, "run-people"),
            new Interaction("JukeboxNpc", true, "hub-places"),
            new Interaction("LoadoutNpc", true, "menus-room"),
            new Interaction("LoopNpc", true, "playthrough-loop", "floor-places"),
            new Interaction("MimicNpc", true, "hub-places", "menus-room"),
            new Interaction("MirrorNpc", true, "run-people", "run-people-locked", "hub-places"),
            new Interaction("MuseumNpc", true, "talk-sweep", "tutorial-path"),
            new Interaction("OutfitMerchantNpc", true, "run-people"),
            new Interaction("PlayerRoomTutorialNpc", true, "tutorial-path"),
            new Interaction("RandomBuildNpc", true, "run-people"),
            new Interaction("ShufflerNpc", true, "card-shuffler"),
            new Interaction("SlotsNpc", true),
            new Interaction("SpellBookNpc", true, "hub-places", "menus-room"),
            new Interaction("TailorNpc", true, "room-npcs"),
            new Interaction("WardrobeNpc", true, "hub-places", "menus-room"),

            new Interaction("Npc", false, "talk-sweep"),              // knights, townspeople, merchants
            new Interaction("MuseumPlacard", false, "talk-sweep", "talk-sweep-versus"), // signs
            new Interaction("NPCSpawner", false, "hub-places"),       // the spots where Tomi, Mimi and Ward appear
            new Interaction("ArcanaShelf", false, "hub-places"),      // in the hub, for gems
            new Interaction("SkillStoreItem", false, "floor-places"), // in front of the last boss, for gold
            new Interaction("CursedStore", false, "floor-places"),
            new Interaction("Pinata", false, "floor-places"),
            new Interaction("Portal", false, "floor-places"),         // the shortcuts inside a floor
        };

        // Read in the game's own scene files (Hub = level5, Tutorial = level2, Epilogue = level16): the circle or box that
        // notices a wizard is switched off there, and no code of the game switches one on. The game has no words for them
        // either, except for the two spearmen, who share a name with a knight who talks.
        internal static readonly SilentPeople[] Silent =
        {
            new SilentPeople("Hub", "HumanKnightBossRush0", 1, "guard beside the boss rush"),
            new SilentPeople("Hub", "HumanKnightBossRush1", 1, "guard beside the boss rush"),
            new SilentPeople("Hub", "HumanSpearKnight", 1, "guard at the north gate"),
            new SilentPeople("Hub", "HumanSpearKnight (1)", 1, "guard at the north gate"),
            new SilentPeople("Hub", "WizardNPC1-None", 1, "stands with WizardNPC1-Hub, who talks"),
            new SilentPeople("Tutorial", "EventRoomExtra0", 2, "crowd in the last room"),
            new SilentPeople("Tutorial", "EventRoomExtra1", 2, "crowd in the last room"),
            new SilentPeople("Tutorial", "EventRoomExtra2", 2, "crowd in the last room"),
            new SilentPeople("Tutorial", "EventRoomExtra3", 2, "crowd in the last room"),
            new SilentPeople("Tutorial", "EventRoomExtra4", 2, "crowd in the last room"),
            new SilentPeople("Tutorial", "EventRoomExtra5", 2, "crowd in the last room"),
            new SilentPeople("Tutorial", "EventRoomExtra6", 2, "crowd in the last room"),
            new SilentPeople("Tutorial", "EventRoomExtra7", 1, "crowd in the last room"),
            new SilentPeople("Tutorial", "EventRoomExtra8", 1, "crowd in the last room"),
            new SilentPeople("Tutorial", "MuseumExtra-NONE", 10, "each stands with a visitor who talks"),
            new SilentPeople("Epilogue", "EpilogueExtra-NONE", 8, "each stands with a visitor who talks"),
        };

        /// <summary>
        /// Compares the people without a way to talk to them with the list. Empty if it is exactly them. Somebody more may
        /// be somebody whom the mod has silenced; somebody less has to be talked to and comes off the list.
        /// </summary>
        internal static string SilentDiffer(string scene, IEnumerable<string> found)
        {
            var here = found.GroupBy(name => name).ToDictionary(g => g.Key, g => g.Count());
            var listed = Silent.Where(s => s.Scene == scene).ToDictionary(s => s.Name, s => s.Count);
            return string.Join(", ", here.Keys.Union(listed.Keys).OrderBy(name => name, System.StringComparer.Ordinal)
                .Select(name => new { name, is_ = here.TryGetValue(name, out int h) ? h : 0, should = listed.TryGetValue(name, out int l) ? l : 0 })
                .Where(x => x.is_ != x.should).Select(x => $"{x.name} {x.is_} instead of {x.should}").ToArray());
        }

        /// <summary>What only this list knows; the catalog-dump scenario adds it to the catalog.</summary>
        internal static IEnumerable<string> NotInTheCode => All.Where(i => !i.OfTheGame).Select(i => i.Id);
    }
}
#endif
