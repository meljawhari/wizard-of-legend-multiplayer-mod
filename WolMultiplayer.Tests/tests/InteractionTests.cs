// The list of the game's people is complete, and each has a scenario that exists and runs in a suite, or a reason.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class InteractionTests
    {
        // The game's 23 classes of people, as tools/Catalog finds them.
        private const string People =
            "BankerNpc BossNpc BossRushNpc BroomNpc CollectorNpc DifficultyNpc DoctorNpc EpicBeardWizardNpc JewelerNpc JukeboxNpc LoadoutNpc " +
            "LoopNpc MimicNpc MirrorNpc MuseumNpc OutfitMerchantNpc PlayerRoomTutorialNpc RandomBuildNpc ShufflerNpc SlotsNpc SpellBookNpc " +
            "TailorNpc WardrobeNpc";

        internal static string Root()
        {
            var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (folder != null && !File.Exists(Path.Combine(folder.FullName, "coverage/not-synced.tsv"))) folder = folder.Parent;
            return folder != null ? folder.FullName : throw new FileNotFoundException("coverage/not-synced.tsv");
        }

        [Test]
        private static void EverybodyIsListedOnce()
        {
            T.Equal(People, string.Join(" ", InteractionPlan.All.Where(i => i.OfTheGame).Select(i => i.Id)), "people");
            T.Equal(InteractionPlan.All.Length, InteractionPlan.All.Select(i => i.Id).Distinct().Count(), "each once");
        }

        [Test]
        private static void WhoCannotTalkIsListedByName()
        {
            foreach (string scene in new[] { "Hub", "Tutorial", "Epilogue" })
            {
                var all = InteractionPlan.Silent.Where(s => s.Scene == scene).SelectMany(s => Enumerable.Repeat(s.Name, s.Count)).ToList();
                T.Check(all.Count > 0, scene + " has some");
                T.Equal("", InteractionPlan.SilentDiffer(scene, all), scene + ": exactly the list");
                T.Equal("Merchant 1 instead of 0", InteractionPlan.SilentDiffer(scene, all.Concat(new[] { "Merchant" })), scene + ": somebody more");
            }
            T.Equal("EpilogueExtra-NONE 7 instead of 8",
                InteractionPlan.SilentDiffer("Epilogue", Enumerable.Repeat("EpilogueExtra-NONE", 7)), "one of them can talk");
            T.Equal("", InteractionPlan.SilentDiffer("Ending", new string[0]), "nobody is silent in the ending");
            T.Check(InteractionPlan.Silent.All(s => s.Reason != "" && s.Count > 0), "each with a reason");
        }

        [Test]
        private static void WhatHasNoTestHasAReason()
        {
            var reasons = File.ReadAllLines(Path.Combine(Root(), "coverage/not-synced.tsv")).Select(l => l.Split('\t'))
                .Where(l => l[0] == "interaction").Select(l => l[1]).OrderBy(i => i, StringComparer.Ordinal);
            T.Equal(string.Join(" ", InteractionPlan.All.Where(i => i.Tests.Length == 0).Select(i => i.Id)), string.Join(" ", reasons), "left out");
        }

        [Test]
        private static void TheirScenariosExistAndRun()
        {
            string code = string.Join("\n", Directory.GetFiles(Path.Combine(Root(), "WolMultiplayer/AutoTest"), "*.cs")
                .Where(f => !f.EndsWith("InteractionPlan.cs")).Select(File.ReadAllText));
            var inSuites = new HashSet<string>(Directory.GetFiles(Path.Combine(Root(), "scripts/suites"), "*.txt")
                .SelectMany(File.ReadAllLines).Select(l => l.Trim().Split(' ')[0]));
            foreach (string test in InteractionPlan.All.SelectMany(i => i.Tests).Distinct())
            {
                T.Check(code.Contains("[Scenario(\"" + test + "\""), test + " exists");
                T.Check(inSuites.Contains(test), test + " is in a suite");
            }
        }
    }
}
