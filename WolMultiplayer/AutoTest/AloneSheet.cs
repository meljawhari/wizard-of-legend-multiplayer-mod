#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // What a game without a session looked like, as one line for each thing (AloneScript fills it). The same script runs with the mod's patches in and
    // taken out, and the two sheets have to be alike: without a session the mod changes nothing. Where it does so on purpose, that stands here with the
    // reason. Uses no Unity type: unit tests.
    internal static class AloneSheet
    {
        // What a scripted wizard needs with the rest of the mod at rest, by the names of the stages (Pump): the scenario, who takes over its presses,
        // and who asks for them. The last was missing since the asking had become a stage of its own (package BOTH5): without the mod the wizard
        // stood still, "0 blows on the Knight in 60 s" (alone 2026-12-29_16-06-49). PumpTests plays them.
        internal static readonly string[] StagesOfAScript = { "autotest", "input capture", "scripted input" };

        /// <summary>Lines that may differ from the game without the mod.</summary>
        internal static readonly Dictionary<string, string> OnPurpose = new Dictionary<string, string>
        {
            { "title.entry-of-the-mod", "the way into an online game has to stand somewhere" },
        };

        /// <summary>Patches that may keep the game from something, or hand it another value, without a session. "Class.Method", * for all of a class.
        /// tools/PatchCheck finds rows without a method.</summary>
        internal static readonly Dictionary<string, string> PatchesOnPurpose = new Dictionary<string, string>
        {
            { "InputInjector.*", "the test's own presses come in here; without a script it passes the game's answer on (InputCapture.ScriptedOwns)" },
            { "Spectate.DeathFinalizer", "puts back what the game had: its prefix changes it only in a session" },
            { "LoadLevelSafetyPatch.GetAlivePlayerCountPrefix", "counts the wizards that are whole, where the game would break off with an error" },
            { "LoadLevelSafetyPatch.GetPlayerPositionAveragePrefix", "takes the wizards that are whole, where the game would break off with an error" },
            { "LoadLevelSafetyPatch.PlayerIsDeadPrefix", "answers for the wizards that are whole, where the game would break off with an error" },
            { "OwnOutfit.Exists", "the game's own answer: more is only added while another player's wizard is dressed (SessionLoadout.RemoteEquipScope), and that needs a session" },
            { "RunOverWait.Chosen", "the game's own question for the button, asked here: each of its other answers needs a connection" },
            { "HudShapePatch.HidePrefix", "a wizard without a bar at the bottom, where the game would break off with an error" },
            { "HudShapePatch.ShowPrefix", "a wizard without a bar at the bottom, where the game would break off with an error" },
        };

        // What has to have come about, or two sheets that are alike say nothing.
        private static readonly Dictionary<string, string> Wanted = new Dictionary<string, string>
        {
            { "clock.play", "1.0" }, { "clock.pause", "0.0" }, { "clock.after", "1.0" }, { "pause.stands-still", "yes" },
            { "fight.kills", "1" }, { "shop.paid", "the price" }, { "shop.relic", "carried" }, { "death.leads-to", "PlayerRoom" },
        };
        private static readonly Dictionary<string, string> WantedOnTheCouch = new Dictionary<string, string>
        {
            { "couch.panel-asks", "yes" }, { "couch.panel-after", "gone" }, { "couch.walks", "the second only" }, { "couch.bars", "two" },
            { "couch.falls", "a ghost" }, { "couch.gets-up", "yes" }, { "shop.buyer", "the second" },
        };
        private static readonly string[] Measured =
        {
            "title.menu", "wizard.loadout", "wizard.health", "gold.given", "hurt.damage", "fight.struck", "fight.blow", "fight.enemy-health", "pause.menu", "death.summary", "save.changed", "bar.first",
        };

        /// <summary>What the script did not get to see. Each is a fault of the run, whatever the other sheet says.</summary>
        internal static List<string> Missing(IDictionary<string, string> sheet, bool couch)
        {
            var wrong = new List<string>();
            foreach (var row in couch ? Wanted.Concat(WantedOnTheCouch) : Wanted)
                if (!sheet.TryGetValue(row.Key, out var value)) wrong.Add($"{row.Key} is missing");
                else if (value != row.Value) wrong.Add($"{row.Key} is \"{value}\", not \"{row.Value}\"");
            foreach (string key in couch ? Measured.Concat(new[] { "bar.second", "couch.struck", "couch.health-after" }) : Measured)
                if (!sheet.TryGetValue(key, out var value) || value == "" || value == "0") wrong.Add($"{key} is missing");
            return wrong;
        }

        internal static List<string> Differences(IDictionary<string, string> with, IDictionary<string, string> without)
        {
            string Of(IDictionary<string, string> sheet, string key) => sheet.TryGetValue(key, out var value) ? value : "(none)";
            return with.Keys.Union(without.Keys).Where(key => !OnPurpose.ContainsKey(key) && Of(with, key) != Of(without, key)).OrderBy(key => key, StringComparer.Ordinal)
                .Select(key => $"{key}: \"{Of(with, key)}\", without \"{Of(without, key)}\"").ToList();
        }

        /// <summary>places: "Class.Method|line|kind" as tools/PatchMarks writes them, did: which of them were reached. Which patches kept the game from
        /// something (false) or handed it a value (sets), and stand in no row. An overload has "#2" behind its name.</summary>
        internal static List<string> Interfered(byte[] did, string[] places)
        {
            var found = new List<string>();
            for (int i = 0; i < places.Length && i < did.Length; i++)
            {
                if (did[i] == 0) continue;
                string[] part = places[i].Split('|');
                if (part.Length != 3 || part[2] != "false" && part[2].Split('.')[0] != "sets") continue;
                string method = part[0].Split('#')[0];
                if (PatchesOnPurpose.ContainsKey(method) || PatchesOnPurpose.ContainsKey(method.Split('.')[0] + ".*")) continue;
                string one = $"{part[0]} {part[2].Split('.')[0]}";
                if (!found.Contains(one)) found.Add(one);
            }
            return found;
        }
    }
}
#endif
