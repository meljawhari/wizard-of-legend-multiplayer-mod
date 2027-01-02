using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // To look for a thing in the whole scene takes the longer the more is in it: up to some milliseconds in a boss fight. Four times something of
    // the mod did it with every cast, spark or frame, and each was found by chance. So every method that searches is here with when it does.
    // What is wanted often is noted as it appears instead, or looked for by a SharedSearch, which has a limit of its own and needs no line here.
    internal static class Searching
    {
        private static readonly Dictionary<string, string> When = new Dictionary<string, string>
        {
            { "AttackMemory.OnSceneLoaded", "as a scene loads" },
            { "AttackTouchSync.ShowBeforeEnd", "when an enemy's attack ends or it dies, and only while a touch of that attack still waits" },
            { "AttackTouchSync.Tick", "at most every SearchSec, and only while a word waits" },
            { "MinionStrikes.WaterIsMade", "once for each strike of a guest's water minion for which the host's word did not come within the wait" },
            { "WallReach.Heard", "only as the host's word turns a guest's way over: at most once for each way of a cast" },
            { "ThrowLanding.MoveCircles", "only as the host's word turns a flame lancer's ball or a flame archer's throw over: at most once for each" },
            { "RefusedLooks.End", "once for each burst of chaos whose thing is taken back within 2 s after it came: four for a cast of Phantom Lancers" },
            { "ShotsMeet.ShieldOf", "once for each shot that a relic's shield took away on the host and that has not touched it here" },
            { "StandingThings.All", "when somebody joins or comes back" },
            { "ExitsAtRest.get_Stands", "when somebody joins or comes back" },
            { "ExitsAtRest.Settle", "once for each won floor or boss room that a guest comes into" },
            { "BossDuel.SendTo", "when somebody joins" },
            { "BossFightJoin.ShowForm", "once, when a guest comes into a boss fight" },
            { "CardOpening.Open", "once for an enemy whose card is still closed when the host's gets up" },
            { "ChestSyncPatch.RecordExisting", "once, at the first session on a floor" },
            { "ChestSyncPatch.Result", "when a chest appears" },
            { "ChestSyncPatch.SendAllTo", "when somebody joins" },
            { "ContactTraps.SendSpikesTo", "when somebody joins" },
            { "TrapsUnderWay.ForJoiner", "when somebody joins" },
            { "EndingSync.EndTalk", "once, at the end of the ending" },
            { "EndingSync.GiveWhatTheEndingGives", "once, at the end of the ending" },
            { "EnemyStatusSync.TellOfRunning", "when somebody joins" },
            { "ExitPortalSync.Enter", "when somebody takes a portal; while a guest's is not there yet, at the pace of its own look" },
            { "FloorLootSync.BankerTradesAgain", "when a trade was refused" },
            { "FloorLootSync.HostTick", "once on a floor" },
            { "FloorLootSync.NpcNear", "when somebody deals with a person" },
            { "FloorLootSync.WereServed", "when somebody comes back" },
            { "FloorLootSync.WhoServed", "when somebody comes back" },
            { "GrassSync.CutNews", "at most every SearchSec, and only with news" },
            { "GrassSync.TakeReports", "at most every SearchSec, and only with reports" },
            { "LateBursts.FalconSpent", "twice when the host's word about a Wind Falcon comes after the guest's has ended" },
            { "LeftLit.GoesOutWith", "once for each wizard, enemy or boss that the mod takes away itself" },
            { "LastBossLamps.Init", "when the host's lamps come, and when somebody joins" },
            { "LastingThings.Scripts", "once after a frame so long that the game did not count all of it, here or on the host" },
            { "LastingThings.Ran", "after a frame of the host's so long that the game did not count all of it, for clocks that tick as orbitals do" },
            { "NpcOwnershipPatch.ApplyBankerTrade", "when somebody trades with the banker" },
            { "OutfitAlteration.get_Cost", "once when the hub is there, and when a guest has an outfit altered" },
            { "OutfitAlteration.Set", "when an outfit is altered" },
            { "OutfitUpgrade.Set", "when an outfit is made stronger" },
            { "PickupSyncPatch.ApplySkillPickup", "when somebody takes an arcana" },
            { "PlayerStateSync.TrySpawnPuppet", "when a wizard appears" },
            { "PropSync.All", "when somebody joins, and at most every SearchSec or RetrySec with reports or news" },
            { "PvpResetRelay.OnReset", "once, for a rematch" },
            { "RoomKeepers.Here", "at most every LookAgainSec, until it is found" },
            { "RunChoiceSync.Follow", "when somebody has made a choice for the run" },
            { "RunChoiceSync.GuestReceive", "when somebody has made a choice for the run" },
            { "RunChoiceSync.Offering", "when somebody asks for a choice for the run" },
            { "RunChoiceSync.NotUnlocked", "when somebody was refused a choice for the run that this save has not unlocked" },
            { "RunChoiceSync.InForce", "when somebody asks for a choice for the run, or joins" },
            { "RunChoiceSync.ShowThanks", "when somebody has made a choice for the run" },
            { "RunNumbersSync.TakeDeeds", "when a deed is new" },
            { "SceneEnemySync.Patch", "once, when the patches come in" },
            { "ShieldCount.TellJoiner", "when somebody joins" },
            { "ShopSounds.ShelfNear", "when a shop has answered somebody on another screen" },
            { "StoreStockSync.TrackPresent", "once, when the patches come in" },
            { "GreeterSync.Tick", "at most every LookSec, and only while somebody of the hub is still to come out" },
            { "StruckSync.SendAllTo", "when somebody joins" },
            { "StruckSync.ShowNews", "at most every RetrySec, and only with news" },
            { "SurvivalRoomSync.GuestTick", "at most every RetrySec, until the rooms are found" },
            { "SurvivalRoomSync.SendClearedTo", "when somebody joins" },
            { "TouchUndo.Calm", "when the host refuses a touch" },
            { "TouchUndo.CalledBy", "when the host refuses a touch, or its falcon met another one" },
            { "TouchUndo.Defuse", "when the host refuses a touch" },
            { "TouchUndo.Dry", "when the host refuses a touch" },
            { "TouchUndo.SwordsOf", "when the host refuses a touch" },
            { "TouchUndo.Unspike", "when the host refuses a touch" },
            { "TrainingDummies.Refresh", "when a session begins or ends, and when a scene is loaded" },
            { "TutorialSync.LastPerson", "when a guest talks in the tutorial" },
            { "TutorialSync.PlayCutscene", "once, at the end of the tutorial" },
            { "WardShots.Show", "once for each throw of a Chaos Ward" },
        };

        // Only scenarios ask, so a Release build does not have them.
        private static readonly string[] InTestBuilds = { "AttackMemory.CountGone", "GoneThings.GoneOnesNamed", "OwnPrompts.Wrong", "SurvivalRoomSync.DebugCleared", "SurvivalRoomSync.DebugSharedKeys" };

        // Tests look through SceneThings, which notes what is asked for often. Three of them searched by themselves in every frame, took up to 700 ms
        // of each second for it, and their few frames were taken for a busy computer for a day (run-restore, floor-places, helpers).
        private static readonly Dictionary<string, string> ByTests = new Dictionary<string, string>
        {
            { "SceneThings.All", "a kind that nobody has asked for often" },
            { "SceneThings.One", "a kind that nobody has asked for often" },
            { "PauseAloneProof.Looks", "twice: as the host stands alone on the floor, and as the guest is back there" },
            { "ReboundProof.LoneGlows", "twice a second, once the shots of a step are over" },
            { "SceneThings.Noted", "once for each kind, for what was there before" },
            { "ManyLooks.TimesOfALook", "ten times, one in a frame, in one step: it measures how long that takes" },
            { "SceneThings.UnlikeASearch", "once at the end of a step" },
            { "BossSpeechProof.Missing", "by its name, in a boss fight and when all else is as it should be" },
            { "BossSyncProof.Arena", "by its name, at the start of a fight and when all else is as it should be" },
            { "BossSyncProof.LastBossMissing", "by its name, when all else is as it should be" },
            { "CoopLootPickup.DescribeReach", "once, for the words of a failure" },
            { "Device.Tell", "when a controller is plugged in or out" },
            { "HeldMemory.RememberFloor", "once for each floor" },
            { "HeldMemory.EachRoot", "once at the end of a run" },
            { "HitCountProof.BossDummyHere", "until the dummy is found" },
            { "HubPlacesProof.Prompts", "twice for each friend at a shelf; it counts the hidden ones too, and those SceneThings does not know" },
            { "StepRun.PersonElsewhere", "four times a second, while somebody who is asked for is not there" },
        };

        // A test that asks the mod something for which the mod searches: fine for a player, who asks once, and a third of each second for a step that asks in every
        // frame (RunChoiceSync.InForce, run-people 2026-12-29_20-01-17: the host's game ran at 39 frames a second).
        private static readonly Dictionary<string, string> ByTestsThroughTheMod = new Dictionary<string, string>
        {
            { "CoopLootPickup.CheckDescription OwnPrompts.Wrong", "twice, before and after the purchase" },
            { "StoodClocksProof.MakeLate LastingThings.Scripts", "once in each step -told-early, on the guest" },
            { "CoopMoveSmoke.TickDrive OwnPrompts.Wrong", "once, halfway through the drive" },
            { "JoinStateProof.Snapshot SurvivalRoomSync.DebugCleared", "when the host writes its state, and on the guest every 0.6 s until both agree" },
            { "JoinStateProof.TickHostFloor SurvivalRoomSync.DebugSharedKeys", "once for each floor that it tries" },
            { "MemoryChainProof.EachFrame AttackMemory.CountGone", "once a round for the note, until the first is found" },
            { "MemoryChainProof.EachFrame GoneThings.GoneOnesNamed", "once, as it counts at the end" },
            { "MemoryChainProof.CountGone AttackMemory.CountGone", "as each round or run begins, once at the end, and as a scene loads" },
            { "RoomNpcsProof.Carry OutfitUpgrade.Set", "once for each person of a room" },
            { "StepRun.Tick OwnPrompts.Wrong", "once at the end of a step" },
        };

        // Methods that search and are called, through whatever is between, for each of many: nine icicles that burst in one picture made one that was "seldom" search eighteen times
        // (125 ms, no-aim 2026-12-30_14-22-01). Those of one picture share a SharedSearch, or the line here says why there are not many.
        private static readonly Dictionary<string, string> ForEachOfMany = new Dictionary<string, string>
        {
            { "AttackTouchSync.ShowBeforeEnd", "only for an enemy that a touch still waits for" },
            { "CardOpening.Open", "for a blow on an enemy whose card is closed, once for each; those that get up together share the look" },
            { "FloorLootSync.BankerTradesAgain", "one for each such deed of a player that waited while the run was sent" },
            { "LeftLit.GoesOutWith", "one for each wizard whose player has left, at most three, once each" },
            { "NpcOwnershipPatch.ApplyBankerTrade", "one for each such deed of a player that waited while the run was sent" },
            { "OutfitAlteration.Set", "one for each such deed of a player that waited while the run was sent" },
            { "ShopSounds.ShelfNear", "one for each such deed of a player that waited while the run was sent" },
            { "FloorLootSync.WereServed", "only for the own wizard, when it comes back" },
            { "FloorLootSync.WhoServed", "once for each wizard of the run, when somebody joins or comes back" },
            { "OutfitAlteration.get_Cost", "once for each wizard of the run, when somebody joins or comes back" },
            { "PickupSyncPatch.ApplySkillPickup", "once for each wizard of the run, when somebody joins or comes back" },
            { "PlayerStateSync.TrySpawnPuppet", "once for each wizard, as it appears" },
            { "OutfitUpgrade.Set", "once for each wizard, and only as its outfit changes" },
            { "LastingThings.Ran", "for clocks that tick as orbitals do, after a frame so long that the game did not count all of it" },
            { "RefusedLooks.End", "four at the most, for a cast of Phantom Lancers whose things are taken back" },
            { "RoomKeepers.Here", "it looks at most every LookAgainSec, whoever asks" },
            { "ThrowLanding.MoveCircles", "for a ball or throw whose way the host's word turns over; an enemy has one in the air" },
            { "TutorialSync.LastPerson", "for a guest that has talked to the last person; three at the most" },
            { "WallReach.Heard", "only as the host's word turns a guest's way over, at most once for each way of a cast" },
            { "TouchUndo.CalledBy", "a touch that the host refuses; two in one picture are rare" },
            { "TouchUndo.Calm", "a touch that the host refuses; two in one picture are rare" },
            { "TouchUndo.Defuse", "a touch that the host refuses; two in one picture are rare" },
            { "TouchUndo.Dry", "a touch that the host refuses; two in one picture are rare" },
            { "TouchUndo.Unspike", "a touch that the host refuses; two in one picture are rare" },
        };

        // All and One of SceneLook: whoever asks there looks as well, but within SceneLook.Together it is one look for all.
        private static readonly string[] Searches = { "All", "One", "FindObjectsOfType", "FindObjectOfType", "FindObjectsOfTypeAll", "Find", "FindWithTag", "FindGameObjectWithTag", "FindGameObjectsWithTag" };
        private static readonly string[] Of = { "UnityEngine.Object", "UnityEngine.Resources", "UnityEngine.GameObject", "WolMultiplayer.SceneLook" };

        internal static List<string> Faults(string dll)
        {
            var found = new Dictionary<string, string>();
            var byTests = new Dictionary<string, string>();
            var through = new HashSet<string>();
            bool tests;
            Dictionary<string, string> many;
            List<string> toJoiner;
            var mod = Opened.Of(dll);
            {
                tests = Builds.IsForTests(mod);
                var shared = new HashSet<string>(mod.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(ForSharedSearch));
                foreach (var own in mod.GetTypes().Where(type => type.FullName == "WolMultiplayer.SceneLook").SelectMany(type => type.Methods)) shared.Add(own.FullName); // the others stand in the list, and not it
                foreach (var type in mod.GetTypes())
                    foreach (var method in type.Methods)
                        if (method.HasBody && !shared.Contains(method.FullName))
                            foreach (var step in method.Body.Instructions)
                                if (step.Operand is MethodReference called && Of.Contains(called.DeclaringType.FullName) && Searches.Contains(called.Name))
                                    (Growing.ForTests(type) ? byTests : found)[NameOf(method)] = called.Name;
                // By the very method: one of the same name that is given what it needs does not search.
                var searching = new HashSet<string>(mod.GetTypes().Where(type => !Growing.ForTests(type)).SelectMany(type => type.Methods).Where(method => method.HasBody && !shared.Contains(method.FullName)
                    && method.Body.Instructions.Any(step => step.Operand is MethodReference called && Of.Contains(called.DeclaringType.FullName) && Searches.Contains(called.Name))).Select(method => method.FullName));
                many = InLoops(mod, searching);
                toJoiner = ToJoiner(mod, new HashSet<string>(mod.GetTypes().Where(type => !Growing.ForTests(type)).SelectMany(type => type.Methods).Where(method => method.HasBody && !shared.Contains(method.FullName)
                    && method.Body.Instructions.Any(step => step.Operand is MethodReference called && Of.Contains(called.DeclaringType.FullName) && called.DeclaringType.Name != "SceneLook" && Searches.Contains(called.Name)))
                    .Select(method => method.FullName)));
                foreach (var method in mod.GetTypes().Where(Growing.ForTests).SelectMany(type => type.Methods).Where(method => method.HasBody))
                    foreach (var step in method.Body.Instructions)
                        if (step.Operand is MethodReference called && searching.Contains(called.FullName)) through.Add($"{NameOf(method)} {called.DeclaringType.Name}.{called.Name}");
            }

            var known = When.Keys.Concat(tests ? InTestBuilds : new string[0]).ToList();
            var faults = found.OrderBy(one => one.Key).Where(one => !known.Contains(one.Key))
                .Select(one => $"{one.Key} searches the whole scene ({one.Value}): say in tools/PatchCheck/Searching.cs when, and that it is not often").ToList();
            faults.AddRange(known.Where(name => !found.ContainsKey(name)).Select(name => $"{name} searches no more: take it off the list in tools/PatchCheck/Searching.cs"));
            faults.AddRange(many.OrderBy(one => one.Key).Where(one => !ForEachOfMany.ContainsKey(one.Key))
                .Select(one => $"{one.Key} searches the whole scene for each of many ({one.Value}): share the look with a SharedSearch, or say in ForEachOfMany in tools/PatchCheck/Searching.cs why there are few"));
            faults.AddRange(toJoiner.Select(name => $"{name} searches the whole scene by itself as somebody joins: ask SceneLook, so that all features share one look"));
            if (tests) faults.AddRange(ForEachOfMany.Keys.Where(name => !many.ContainsKey(name)).Select(name => $"{name} is not called for each of many: take it off ForEachOfMany in tools/PatchCheck/Searching.cs"));
            faults.AddRange(byTests.OrderBy(one => one.Key).Where(one => !ByTests.ContainsKey(one.Key))
                .Select(one => $"{one.Key} searches the whole scene ({one.Value}): a test asks SceneThings, or has a line in ByTests in tools/PatchCheck/Searching.cs that says when"));
            if (tests) faults.AddRange(ByTests.Keys.Where(name => !byTests.ContainsKey(name)).Select(name => $"{name} searches no more: take it off ByTests in tools/PatchCheck/Searching.cs"));
            faults.AddRange(through.OrderBy(one => one).Where(one => !ByTestsThroughTheMod.ContainsKey(one)).Select(one => $"{one}: the mod searches the whole scene for this test: give it what SceneThings has, or say in ByTestsThroughTheMod in tools/PatchCheck/Searching.cs how often"));
            if (tests) faults.AddRange(ByTestsThroughTheMod.Keys.Where(one => !through.Contains(one)).Select(one => $"{one} is not there any more: take it off ByTestsThroughTheMod in tools/PatchCheck/Searching.cs"));
            return faults;
        }

        // Which of these are reached from inside a loop of the mod, and from which one. Only plain calls: what is given away as a function is not followed.
        internal static Dictionary<string, string> InLoops(ModuleDefinition mod, HashSet<string> searching)
        {
            var all = mod.GetTypes().Where(type => !Growing.ForTests(type)).SelectMany(type => type.Methods).Where(method => method.HasBody).ToList();
            var by = new Dictionary<string, MethodDefinition>();
            foreach (var method in all) by[method.FullName] = method;
            List<MethodDefinition> Called(IEnumerable<Instruction> code) => code.Select(step => step.Operand as MethodReference).Where(to => to != null && by.ContainsKey(to.FullName))
                .Select(to => by[to.FullName]).Distinct().ToList();
            var calls = all.ToDictionary(method => method.FullName, method => Called(method.Body.Instructions));
            var many = new Dictionary<string, string>();
            foreach (var method in all)
            {
                var code = method.Body.Instructions;
                var loops = code.Where(step => step.Operand is Instruction to && to.Offset < step.Offset).Select(step => new { From = ((Instruction)step.Operand).Offset, To = step.Offset }).ToList();
                if (loops.Count == 0) continue;
                var next = new Queue<MethodDefinition>(Called(code.Where(step => loops.Any(loop => step.Offset >= loop.From && step.Offset <= loop.To))));
                var seen = new HashSet<string>(next.Select(one => one.FullName));
                while (next.Count > 0)
                {
                    var one = next.Dequeue();
                    if (searching.Contains(one.FullName) && !many.ContainsKey(NameOf(one))) many[NameOf(one)] = NameOf(method);
                    foreach (var further in calls[one.FullName]) if (seen.Add(further.FullName)) next.Enqueue(further);
                }
            }
            return many;
        }

        // Those of them that are reached from what a feature does as somebody joins (WorldReplay.Served) or from anything else within SceneLook.Together. Eleven features
        // each looked by themselves in the one picture in which a guest is told what stands, and each was "seldom" (departure 2026-12-30_22-59-11: 76 ms).
        internal static List<string> ToJoiner(ModuleDefinition mod, HashSet<string> searching)
        {
            var by = new Dictionary<string, MethodDefinition>();
            foreach (var method in mod.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody)) by[method.FullName] = method;
            var next = new Queue<MethodDefinition>();
            var seen = new HashSet<string>();
            void Follow(MethodReference? to) { if (to != null && by.TryGetValue(to.FullName, out var one) && seen.Add(one.FullName)) next.Enqueue(one); }
            foreach (var method in by.Values)
            {
                var code = method.Body.Instructions;
                for (int i = 0; i < code.Count; i++)
                    if (code[i].OpCode == OpCodes.Ldftn && code.Skip(i + 1).FirstOrDefault(step => step.OpCode == OpCodes.Call || step.OpCode == OpCodes.Callvirt)?.Operand is MethodReference given
                        && given.Name is "add_Served" or "Together") Follow(code[i].Operand as MethodReference);
            }
            var found = new SortedDictionary<string, bool>(StringComparer.Ordinal);
            while (next.Count > 0)
            {
                var one = next.Dequeue();
                if (searching.Contains(one.FullName)) found[NameOf(one)] = true;
                foreach (var step in one.Body.Instructions) Follow(step.Operand as MethodReference);
            }
            return found.Keys.ToList();
        }

        // For the self-test: what is given to Served looks, through another one; what is given elsewhere is not followed.
        private static class JoinSample
        {
            private static event Action? Served;
            private static void Looks() => Math.Abs(3);
            private static void LooksElsewhere() => Math.Abs(4);
            private static void Between() => Looks();

            internal static void Init()
            {
                Served += () => Between();
                new List<int>().ForEach(one => LooksElsewhere());
                Served?.Invoke();
            }
        }

        internal static bool TellsWhoLooksForAJoiner()
        {
            var own = Opened.Of(typeof(Searching).Assembly.Location);
            var searching = new HashSet<string>(own.GetTypes().Where(type => type.Name == nameof(JoinSample)).SelectMany(type => type.Methods).Where(method => method.Name.StartsWith("Looks")).Select(method => method.FullName));
            return searching.Count == 2 && ToJoiner(own, searching).SequenceEqual(new[] { "JoinSample.Looks" });
        }

        // For the self-test: Looks is reached from the loop of ForEach, LooksOnce only from after it.
        private static class LoopSample
        {
            private static void Looks() => Math.Abs(1);
            private static void LooksOnce() => Math.Abs(2);
            private static void Between() => Looks();

            internal static void ForEach(int many)
            {
                for (int i = 0; i < many; i++) Between();
                LooksOnce();
            }
        }

        internal static bool TellsALoop()
        {
            var own = Opened.Of(typeof(Searching).Assembly.Location);
            var searching = new HashSet<string>(own.GetTypes().Where(type => type.Name == nameof(LoopSample)).SelectMany(type => type.Methods).Where(method => method.Name.StartsWith("Looks")).Select(method => method.FullName));
            return searching.Count == 2 && InLoops(own, searching).Keys.SequenceEqual(new[] { "LoopSample.Looks" });
        }

        // The functions that this method gives to a SharedSearch.
        private static IEnumerable<string> ForSharedSearch(MethodDefinition method)
        {
            var code = method.Body.Instructions;
            for (int i = 0; i < code.Count; i++)
                if (code[i].OpCode == OpCodes.Ldftn && code.Skip(i + 2).Take(4).FirstOrDefault(step => step.OpCode == OpCodes.Newobj)?.Operand is MethodReference made
                    && (made.DeclaringType.Name.StartsWith("SharedSearch") || made.DeclaringType.Name == "OneLook")) yield return ((MethodReference)code[i].Operand).FullName;
        }

        /// <summary>The method as it is written: what the compiler makes of a coroutine or of a function in it counts for it.</summary>
        internal static string NameOf(MethodDefinition method)
        {
            var type = method.DeclaringType;
            string name = method.Name;
            while (type.Name[0] == '<' && type.DeclaringType != null)
            {
                Match inner = Regex.Match(type.Name, "^<(\\w+)>");
                if (inner.Success) name = inner.Groups[1].Value;
                type = type.DeclaringType;
            }
            Match local = Regex.Match(name, "^<(\\w+)>");
            return type.Name + "." + (local.Success ? local.Groups[1].Value : name);
        }
    }
}
