using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class NumberedWordsTests
    {
        // ground-aims 2026-12-29_19-10-39, 343.7 s: the host's flame mage changed its place by itself, with a way, and only then the step began. Its copy began both after that.
        [Test]
        private static void WhatTheHostHadBegunBeforeDoesNotCount()
        {
            var host = new NumberedWords();
            var copy = new NumberedWords();
            host.Add(5, "stayed");
            copy.Add(4, "went"); // the host's own, 67 ms later
            copy.Add(5, "stayed");
            T.Equal("stayed", host.After(4), "host");
            T.Equal("stayed", copy.After(4), "copy");
            copy.Add(7, "went");
            T.Equal("stayed,went", copy.After(4), "one that goes after that is still told");
            copy.Clear();
            T.Equal("", copy.After(4), "nothing seen is nothing, not a proof");
        }

        [Test]
        private static void TheNumbersBeginAgain()
        {
            var words = new NumberedWords();
            words.Add(253, "before");
            words.Add(254, "itself");
            words.Add(255, "a");
            words.Add(1, "b");
            T.Equal("a,b", words.After(254), "after 255 comes 0");
        }

        // A boss that has only just come to rest is sent off by EnemyKept.Rests alone: the guests must have been told of the rest, and show it.
        // The rest behind the last boss's shield likewise (RestsBehindHisShield).
        private static readonly Regex OwnWay = new Regex(@"\w*boss!?\.fsm!?\.currentStateName == ""Idle""(?! && !EnemyKept\.Rests\()|\bis FinalBoss\.FinalBossIdleShieldState\b", RegexOptions.IgnoreCase);

        [Test]
        private static void ABossIsSentOffOnlyAfterARestThatTheGuestsKnowOf()
        {
            T.Check(OwnWay.IsMatch("rests = boss.fsm.currentStateName == \"Idle\");") && OwnWay.IsMatch("_boss!.fsm.currentStateName == \"Idle\"") && OwnWay.IsMatch("iceBoss.fsm.currentStateName == \"Idle\"")
                && OwnWay.IsMatch("|| now is FinalBoss.FinalBossIdleShieldState)")
                && !OwnWay.IsMatch("boss.fsm.currentStateName == \"Idle\" && !EnemyKept.Rests(boss)"), "what is looked for");
            if (!(SuiteTests.Root() is string root)) { T.Skip("needs the repository"); return; }
            var faults = new List<string>();
            foreach (string path in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
                if (Path.GetFileName(path) != "EnemyKept.cs" && OwnWay.IsMatch(File.ReadAllText(path))) faults.Add(Path.GetFileName(path));
            T.Equal("", string.Join(", ", faults), "waits for a boss's rest: use EnemyKept.Rests or RestsBehindHisShield");
        }

        // boss-sync-last3 2026-12-30_07-32-00, second recording, 9.2 s: sent into his next attack in the middle of one, his copy struck once more on the guest's screen alone.
        private static readonly Regex CutsShort = new Regex(@"\.ChangeState\((Balls|Orbs|""FinalBossChaos(Ball|Summon)"")");

        [Test]
        private static void AnAttackOfTheLastBossBeginsWhereTheGamePicksIt()
        {
            T.Check(CutsShort.IsMatch("_boss.fsm.ChangeState(Balls, true);") && !CutsShort.IsMatch("boss.fsm.ChangeState(attack, true);"), "what is looked for");
            if (!(SuiteTests.Root() is string root)) { T.Skip("needs the repository"); return; }
            string proof = File.ReadAllText(Path.Combine(root, "WolMultiplayer", "AutoTest", "BossSyncProof.cs"));
            T.Check(!CutsShort.IsMatch(proof) && Regex.IsMatch(proof, NameInSource.Said("TransitionToNextState") + @"\), prefix"), "BossSyncProof sends the last boss off with SendOffNext, where one of his attacks is over");
        }

        // Trial of REPOSITION, 2026-12-29: a boss comes only when a wizard goes in. rush-IceBoss played alone looked for him before, and fell over nothing.
        private static readonly Regex MayBeNobody = new Regex(@"var (\w+) = SceneThings\.One<\w*Boss>\(\);(?!\s*if \(\1 [!=]= null)");

        [Test]
        private static void AStepThatLooksForABossKnowsThatThereMayBeNone()
        {
            T.Check(MayBeNobody.IsMatch("var boss = SceneThings.One<IceBoss>();\n  bool rests = false;")
                && !MayBeNobody.IsMatch("var boss = SceneThings.One<IceBoss>();\n  if (boss != null && boss.fsm != null)"), "what is looked for");
            if (!(SuiteTests.Root() is string root)) { T.Skip("needs the repository"); return; }
            var faults = new List<string>();
            foreach (string path in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
                if (MayBeNobody.IsMatch(File.ReadAllText(path))) faults.Add(Path.GetFileName(path));
            T.Equal("", string.Join(", ", faults), "a boss of the room: use AttackMeetsProof.FightingBoss, and say so if there is none");
        }
    }
}
