using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The patches stay in once a session is over, and the game goes on: the host walks through its hub, alone. Outliving sees that a static is emptied where a
    // session ends, not that a patch fills it again a moment later: PropSync noted where the wizard ran into a crate after its host had left, and the next
    // session would have begun with that (host-leaves 2026-12-29_07-46-20). So a patch that writes a static that the end of a session empties asks whether
    // there is a session, and goes no further without one, or stands here with its reason.
    internal static class Afterwards
    {
        private const string Scope = "one call of the game: a patch at its end takes it back, or its beginning sets it anew before anybody reads it";
        private const string Scene = "a thing of the scene, and the next session begins at the title screen, where it is gone";

        private static readonly Dictionary<string, string> Reviewed = new Dictionary<string, string>
        {
            { "ArcanaMeets._charmSilent ArcanaMeets.CharmSounds", Scope },
            { "CloneDashes._now CloneDashes.Makes", Scope },
            { "ExitsAtRest._now ExitsAtRest.IsOver", Scope },
            { "GroupBalance._placing GroupBalance.GroupBegins", Scope },
            { "HunterSync._maker HunterSync.Makes", Scope },
            { "InputInjector._behindMenu InputInjector.MenuAsBefore", Scope },
            { "InputInjector._letsGo InputInjector.MenuAsBefore", Scope },
            { "LateShots._relicFor LateShots.RelicBegins", Scope },
            { "LateStrikes._noted LateStrikes.After", Scope },
            { "MeterHeal._looks MeterHeal.Begins", Scope },
            { "OwnActionPrediction._noSignature OwnActionPrediction.BeforeSignature", Scope },
            { "PhantomMages._now PhantomMages.Begins", Scope },
            { "PhantomMages._index PhantomMages.Made", Scope },
            { "PhantomTargetSync._lancersOf PhantomTargetSync.LancersBegin", Scope },
            { "RefusedSounds._starts RefusedSounds.StartBegins", Scope },
            { "RefusedSounds._starts RefusedSounds.StartEnds", Scope },
            { "RefusedSounds._works RefusedSounds.WorkEnds", Scope },
            { "RefusedThings._now RefusedThings.After", Scope },
            { "RefusedThings._now RefusedThings.Before", Scope },
            { "RefusedThings._now RefusedThings.GivesBack", Scope },
            { "RefusedThings._now RefusedThings.RelicBegins", Scope },
            { "RefusedThings._now RefusedThings.SpeedBegins", Scope },
            { "RunRestore._replacing RunRestore.ReplacePrefix", Scope },
            { "SetDowns._airTrap SetDowns.AirTrapBegins", Scope },
            { "SetDowns._mines SetDowns.MinesBegin", Scope },
            { "ShotTargetSync._knightsOf ShotTargetSync.KnightsBegin", Scope },
            { "ShotTargetSync._steps ShotTargetSync.CloudGoesOn", Scope },
            { "StepWays._step StepWays.TornadoMayCome", Scope },
            { "WavePieces._inside WavePieces.HasComeUp", Scope },
            { "WizardHitSync._running WizardHitSync.TakeDamageFinalizer", Scope },
            { "AttackTouchSync._thrower AttackTouchSync.ThrowsAnew", Scene },
            { "BossFightJoin._intro BossFightJoin.StepPostfix", Scene },
            { "CircleVortex._made CircleVortex.Awoken", Scene },
            { "EveryoneSummary._levelOpen EveryoneSummary.ArrangeColumns", Scene },
            { "EveryoneSummary._resultsOpen EveryoneSummary.ArrangeRows", Scene },
            { "IdlePoses._chest IdlePoses.ChestPrefix", Scene },
            { "NpcCompany._mirror NpcCompany.TogglePrefix", Scene },
            { "OwnActionPrediction._entered OwnActionPrediction.Entered", Scene },
            { "RoomKeepers._ownDance RoomKeepers.AlbumChosen", Scene },
            { "RoomKeepers._spokenTo RoomKeepers.ChestSpokenTo", Scene },
            { "RoomKeepers._spokenTo RoomKeepers.PoserSpokenTo", Scene },
            { "ShotPlaceSync._caster ShotPlaceSync.OrbsBegin", Scene },
            { "SwingWays._begins SwingWays.Begins", Scene },
            { "SwingWays._begins SwingWays.CastBegins", Scene },
            { "RunChoiceSync._asked RunChoiceSync.StepPrefix", "emptied with the scene of whoever was asked (ForgetGone)" },
            { "RunChoiceSync._asking RunChoiceSync.StepPrefix", "emptied with its scene (ForgetGone)" },
            { "BossFightJoin._speeches BossFightJoin.SpeechPostfix", "only in a boss room, and set to 0 as one is entered" },
            { "CutCasts._cutFrame CutCasts.Ends", "the number of a frame, held against the present one only" },
            { "HoldTells._looked HoldTells.Looks", "set to false as the next charge begins" },
            { "IceDashEnd._waits IceDashEnd.After", "emptied with each scene (OnSceneLoaded)" },
            { "KnightRuns._kept KnightRuns.BodyEnds", "only while a knight's way is known, and the end of a session empties those" },
            { "KnightRuns._keptSince KnightRuns.BodyEnds", "only while a knight's way is known, and the end of a session empties those" },
            { "OwnActionPrediction._drift OwnActionPrediction.Drift", "only while there is a drift already, and the end of a session empties it" },
            { "PitReturn._arena PitReturn.BeforeFalls", "emptied with each scene (OnSceneLoaded)" },
            { "SteamInvites._friends SteamInvites.Tick (stage SteamInvites.Tick)", "only what is in the list of a host's session is written; without a session there is no list (OnSessionEnd sets it to nothing) and nobody makes one" },
            { "SteamInvites._keep SteamInvites.Tick (stage SteamInvites.Tick)", "counts the second after a session, in which the guest is still in the lobby for its goodbye; the next session sets it back in its first frame" },
            { "RunRestore._changed RunRestore.InventoryChanged", "asks for one look at the own relics, in the next frame" },
            { "VersusRound._counting VersusRound.BeforeCount", "null unless somebody is connected; each countdown says it anew" },
            { "ArriveTogether._load ArriveTogether.Tick (stage ArriveTogether.stage)", "only while a floor is loading, which the end of a session ends (_loading)" },
            { "AttackTouchSync._nextSearch AttackTouchSync.Tick (stage AttackTouchSync.stage)", "only while a touch waits, and the end of a session empties those" },
            { "CastHands._now CastHands.Settle (stage CastHands.SettleAll)", "only for what is noted there already, and the end of a session empties it" },
            { "ExitPortalSync._news ExitPortalSync.GuestFollow (stage ExitPortalSync.stage)", "only for what is noted there already, and the end of a session empties it" },
            { "HeldCasts._casts HeldCasts.MakeUp (stage HeldCasts.MakeUp)", "only for what is noted there already, and the end of a session empties it" },
            { "HeldCasts._owed HeldCasts.MakeUpAfterCast (stage HeldCasts.MakeUp)", "only takes away (Over), or for a press, and the end of a session empties those" },
            { "OwnActionPrediction._presses OwnActionPrediction.PressesOver (stage OwnActionPrediction.PressesOver)", "only for what is noted there already, and the end of a session empties it" },
            { "RunRestore._hosts RunRestore.GuestTick (stage RunRestore.stage)", "only for a run that waits (_received), and the end of a session empties it" },
            { "SwingWays._casts SwingWays.SettleCast (stage SwingWays.SettleCasts)", "only for what is noted there already, and the end of a session empties it" },
            { "SwingWays._casts SwingWays.SettleCasts (stage SwingWays.SettleCasts)", "only for what is noted there already, and the end of a session empties it" },
            { "TargetCaughtSync._held TargetCaughtSync.Tick (stage TargetCaughtSync.Tick)", "only for what is noted there already, and the end of a session empties it" },
            { "VersusRound._countdown VersusRound.Decide (stage VersusRound.Decide)", "a clock that runs on; each countdown begins it anew (Begin)" },
        };

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string dll, bool forTests)
        {
            var patches = new HashSet<string>(patched.Select(Harmony.GetPatchInfo).SelectMany(info => info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers))
                .Select(patch => patch.PatchMethod.DeclaringType!.FullName!.Replace('+', '/') + "." + patch.PatchMethod.Name));
            var faults = new List<string>();
            if (forTests) return faults; // the build that players get has the plain branches that this follows, and the same patches
            var found = new HashSet<string>();
            var mod = Opened.Of(dll);
            {
                var ended = new HashSet<string>();
                Outliving.Read(mod, new Dictionary<string, string>(), ended, space => space == "WolMultiplayer" || space == "WolMultiplayer.Network");
                var byName = mod.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody).ToLookup(method => method.FullName);
                AfterTheEnd(byName, ended, found);
                foreach (var method in byName.SelectMany(same => same).Where(method => patches.Contains(method.DeclaringType.FullName + "." + method.Name)))
                {
                    var code = method.Body.Instructions;
                    var runs = WithoutASession(method, byName);
                    for (int i = 0; i < code.Count; i++)
                    {
                        if (!runs.Contains(code[i]) || code[i].OpCode != OpCodes.Stsfld || !(code[i].Operand is FieldReference field) || Outliving.Nothing(code, i - 1)) continue;
                        string name = field.DeclaringType.Name + "." + field.Name.Replace(">k__BackingField", "").Replace("<", "");
                        if (ended.Contains(name)) found.Add($"{name} {method.DeclaringType.Name}.{method.Name}");
                    }
                }
            }
            foreach (string one in found.Where(one => !Reviewed.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal))
                faults.Add($"{one} writes it without asking for a session, though the end of a session empties it: ask NetManager.IsConnected or IsHost first (SessionActive and HostsSession stay true until the title screen), or say in tools/PatchCheck/Afterwards.cs why it does no harm");
            // The compiler numbers what has no name by its place in the class: b__41_0 became b__45_0 as a method was added above it (BUNDLEB3, 2026-12-30).
            foreach (string one in Reviewed.Keys.Where(one => one.Contains(">b__"))) faults.Add($"Afterwards.cs: {one} has a number of the compiler's, which changes with the methods above it: give what stands there a name of its own");
            foreach (string one in Reviewed.Keys.Where(one => !found.Contains(one))) faults.Add($"Afterwards.cs: {one} is not there any more");
            Console.WriteLine($"{patches.Count} patches, {found.Count} of them write without a session what the end of one empties");
            return faults;
        }

        // The stages of the pump go on as well, in every frame. Here what a stage calls itself counts too (deeper lies the handling of
        // news, and none comes without a session: 95 names more, and those that were looked at were all wrong), and what changes an object or a list that stays: the host's purse was
        // noted again while it waited for the title screen (GoldBalance, host-leaves 2026-12-29_16-05-16).
        private static void AfterTheEnd(ILookup<string, MethodDefinition> byName, HashSet<string> ended, HashSet<string> found)
        {
            var bodies = byName.SelectMany(same => same).ToList();
            var changing = Outliving.Changing(bodies);
            var stages = new List<MethodDefinition>();
            foreach (var method in bodies)
            {
                var code = method.Body.Instructions;
                for (int i = 0; i < code.Count; i++)
                {
                    if (!(code[i].Operand is MethodReference { Name: "Add", DeclaringType: { Name: "Pump" } })) continue;
                    int from = i - 1;
                    while (from >= 0 && code[from].OpCode != OpCodes.Ldftn) from--;
                    if (from >= 0) stages.AddRange(byName[((MethodReference)code[from].Operand).GetElementMethod().FullName]);
                }
            }
            foreach (var stage in stages.Distinct())
            {
                string name = stage.Name.StartsWith("<") ? stage.DeclaringType.DeclaringType?.Name + ".stage" : stage.DeclaringType.Name + "." + stage.Name;
                var seen = new HashSet<MethodDefinition>();
                var queue = new Queue<MethodDefinition>(new[] { stage });
                while (queue.Count > 0)
                {
                    var one = queue.Dequeue();
                    if (!seen.Add(one)) continue;
                    var code = one.Body.Instructions;
                    var runs = WithoutASession(one, byName);
                    for (int i = 0; i < code.Count; i++)
                    {
                        if (!runs.Contains(code[i])) continue;
                        if (one == stage && code[i].Operand is MethodReference called && !called.HasThis && called.DeclaringType.Name != "NetManager") foreach (var body in byName[called.GetElementMethod().FullName]) queue.Enqueue(body);
                        if (!(code[i].Operand is FieldReference field) || !ended.Contains(field.DeclaringType.Name + "." + field.Name.Replace(">k__BackingField", "").Replace("<", ""))) continue;
                        if (code[i].OpCode == OpCodes.Stsfld ? !Outliving.Nothing(code, i - 1) : code[i].OpCode == OpCodes.Ldsfld && Outliving.Use(code, i, field, changing, byName, leavesMore: true) && !Outliving.Empties(code, i, field))
                            found.Add($"{field.DeclaringType.Name}.{field.Name.Replace(">k__BackingField", "").Replace("<", "")} {one.DeclaringType.Name}.{one.Name} (stage {name})");
                    }
                }
            }
        }

        // The steps that can run while every question for the connection is answered with no: PropSync asked whether this is a guest, and went on if not.
        private static HashSet<Instruction> WithoutASession(MethodDefinition method, ILookup<string, MethodDefinition> byName)
        {
            var runs = new HashSet<Instruction>();
            var next = new Stack<Instruction>();
            next.Push(method.Body.Instructions[0]);
            foreach (var part in method.Body.ExceptionHandlers) next.Push(part.HandlerStart);
            while (next.Count > 0)
            {
                var step = next.Pop();
                if (step == null || !runs.Add(step)) continue;
                bool isNo = step.Previous?.Operand is MethodReference asked && IsNo(asked, byName);
                var kind = step.OpCode.FlowControl;
                bool ifNot = step.OpCode.Code == Code.Brfalse || step.OpCode.Code == Code.Brfalse_S, ifSo = step.OpCode.Code == Code.Brtrue || step.OpCode.Code == Code.Brtrue_S;
                if (step.Operand is Instruction[] cases) foreach (var one in cases) next.Push(one);
                else if (step.Operand is Instruction there && !(isNo && ifSo)) next.Push(there);
                if (kind != FlowControl.Branch && kind != FlowControl.Return && kind != FlowControl.Throw && !(isNo && ifNot)) next.Push(step.Next);
            }
            return runs;
        }

        // NetManager's own questions, and a yes or no of the mod that asks one of them ("Hosting", "Watched(wizard)").
        private static bool IsNo(MethodReference asked, ILookup<string, MethodDefinition> byName) => asked.Name == "get_State" && asked.DeclaringType.Name == "NetManager" // Idle is 0
            || asked.ReturnType.FullName == "System.Boolean" && (Connection(asked) || byName[asked.GetElementMethod().FullName].Any(body => body.Body.Instructions.Any(i => i.Operand is MethodReference called && Connection(called))));

        // Not SessionActive and HostsSession: they stay true until the title screen is there, and the session has ended before.
        private static bool Connection(MethodReference asked) => asked.DeclaringType.Name == "NetManager"
            && (asked.Name == "get_IsGuest" || asked.Name == "get_IsHost" || asked.Name == "get_IsConnected");
    }
}
