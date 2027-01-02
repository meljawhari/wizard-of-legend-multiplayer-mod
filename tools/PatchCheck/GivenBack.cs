using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A mark that says what runs right now: a prefix sets it, and a patch at the end of the same method takes it away. If the game's method throws, no postfix runs, and the mark
    // stays. Where the end gives back what was there before (nested calls), every later call then gives the stale one back, until the session ends (RefusedThings._now, O506). So the
    // end must be a finalizer, or there is one beside it for a fault, or the mark stands here with the reason why a stale one does no harm.
    internal static class GivenBack
    {
        private static readonly Dictionary<string, string> Reviewed = new Dictionary<string, string>
        {
            { "ArcanaMeets._charmFrame", "it holds for the frame whose number it is" },
            { "ArcanaMeets._clockBefore", "written anew before each meeting that reads it" },
            { "BossFightJoin._read", "says that this player has read the speech that runs, not that a method does; the next step of the speech goes on with it" },
            { "BoulderRing._bursts", "the next ring writes over it, and only a boulder that throws its ring asks" },
            { "EndingSync._workerRange", "the range that the worker of the epilogue gets back; the talk that threw is over, and the next epilogue writes it anew" },
            { "GameController.pauseTimer", "the game's own clock; it stops while a level is left on purpose, and loading lets it run" },
            { "OwnActionPrediction._noSignature", "the same look of the next wizard, in the same or the next frame, sets it anew" },
            { "OwnTakes._now", "asks for the same shot only, whose own touch sets it anew" },
            { "PvpMatchEnd.Injecting", "the prefix empties it at every call before it may set it" },
            { "ShopSounds._listens", "the next purchase sets it anew; until then it only notes a word of the shopkeeper" },
            { "ShotPlaceSync._leaves", "the prefix empties it at every shot of a turret, and only that shot reads it" },
            { "ShotTargetSync._steps", "the prefix empties it at every step of a cloud, and only what that step makes reads it" },
            { "StepShots._stepOf", "read together with the number of its frame" },
            { "StepWays._step", "the prefix empties it at every step of the tornadoes" },
            { "SwingWays._begins", "the next swing, cast or dash sets it anew; what follows a cast that threw has no aim to tell" },
            { "VersusRound._showing", "taken anew from the host's news as each round ends" },
        };

        // Lowered only if somebody is still connected. On a host the last guest can drop out in the middle of the call, for the transport has its own thread, and the session goes on:
        // a mark that is not lowered then stays (SummonedHealth, O910: no enemy that another one called would have been told of any more).
        private static readonly Dictionary<string, string> LoweredWithAGuestOnly = new Dictionary<string, string>
        {
            { "BossFightJoin._read", "raised on a guest alone, whose session ends with its connection, and that empties it" },
            { "LateBlows._silent", "raised on a guest alone, whose session ends with its connection, and that empties it" },
            { "RefusedLooks._leaves", "raised on a guest alone, whose session ends with its connection, and that empties it" },
            { "RefusedLooks._strikes", "raised on a guest alone, whose session ends with its connection, and that empties it" },
            { "VersusRound._showing", "raised on a guest alone, and taken anew from the host's news as each round ends" },
        };

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string dll, bool forTests)
        {
            var mod = Opened.Of(dll);
            var byName = mod.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody).ToLookup(method => method.DeclaringType.FullName + "." + method.Name);
            var found = new Dictionary<string, string>();
            var asks = new Dictionary<string, string>();
            int marks = 0;
            foreach (var original in patched)
            {
                var info = Harmony.GetPatchInfo(original);
                var ends = new HashSet<string>(info.Finalizers.SelectMany(patch => Writes(patch.PatchMethod, byName, false)));
                var after = new HashSet<string>(info.Postfixes.SelectMany(patch => Writes(patch.PatchMethod, byName, false)));
                foreach (var patch in info.Prefixes)
                    foreach (string mark in Writes(patch.PatchMethod, byName, true).Where(one => after.Contains(one) || ends.Contains(one)))
                    {
                        marks++;
                        if (!ends.Contains(mark)) found[mark] = original.DeclaringType?.Name + "." + original.Name;
                        var lowering = info.Finalizers.Concat(info.Postfixes).Where(end => Writes(end.PatchMethod, byName, false).Contains(mark)).ToList();
                        if (lowering.All(end => AsksFirst(end.PatchMethod, byName, mark))) // or another end does it in any case
                            foreach (var end in lowering) asks[mark] = end.PatchMethod.DeclaringType!.Name + "." + end.PatchMethod.Name;
                    }
            }
            Console.WriteLine($"{marks} marks are set before a method of the game and taken away after it");
            var faults = found.Where(one => !Reviewed.ContainsKey(one.Key)).OrderBy(one => one.Key, StringComparer.Ordinal)
                .Select(one => $"{one.Key} is set before {one.Value} and taken away in a postfix, which does not run if that method throws: use a finalizer, or say in tools/PatchCheck/GivenBack.cs why a stale one does no harm").ToList();
            faults.AddRange(asks.Where(one => !LoweredWithAGuestOnly.ContainsKey(one.Key)).OrderBy(one => one.Key, StringComparer.Ordinal)
                .Select(one => $"{one.Key} is taken away in {one.Value} only if somebody is still connected: a guest can drop out during the call, and the mark stays. Take it away first (NewsAfterCall does), or say in tools/PatchCheck/GivenBack.cs why a stale one does no harm"));
            if (!forTests) return faults; // some marks are there in test builds only
            faults.AddRange(Reviewed.Keys.Where(one => !found.ContainsKey(one)).Select(one => $"GivenBack.cs: {one} is not there any more, or a finalizer takes it away now"));
            faults.AddRange(LoweredWithAGuestOnly.Keys.Where(one => !asks.ContainsKey(one)).Select(one => $"GivenBack.cs: {one} is taken away in any case now, or is not there any more"));
            return faults;
        }

        // Whether the end of a call asks if anybody is connected before it writes the mark, itself or by the class's own IsGuest.
        private static bool AsksFirst(MethodInfo patch, ILookup<string, MethodDefinition> byName, string mark)
        {
            foreach (var method in byName[patch.DeclaringType!.FullName!.Replace('+', '/') + "." + patch.Name])
            {
                bool asked = false;
                foreach (var step in method.Body.Instructions)
                {
                    if (step.OpCode == OpCodes.Call && step.Operand is MethodReference call)
                        asked |= Connected(call) || call.Name == "get_IsGuest" && byName[call.DeclaringType.FullName + "." + call.Name].Any(own => own.Body.Instructions.Any(one => one.OpCode == OpCodes.Call && one.Operand is MethodReference inner && Connected(inner)));
                    if (asked && step.OpCode == OpCodes.Stsfld && step.Operand is FieldReference field && field.DeclaringType.Name + "." + field.Name == mark) return true;
                }
            }
            return false;
        }

        private static bool Connected(MethodReference call) => call.Name == "get_IsConnected" && call.DeclaringType.Name == "NetManager";

        // The statics that a patch writes, also in what it calls of the mod itself. something: not those that it only empties.
        private static IEnumerable<string> Writes(MethodInfo patch, ILookup<string, MethodDefinition> byName, bool something)
        {
            var own = byName[patch.DeclaringType!.FullName!.Replace('+', '/') + "." + patch.Name].ToList();
            var called = own.SelectMany(method => method.Body.Instructions).Where(step => step.OpCode == OpCodes.Call).Select(step => step.Operand).OfType<MethodReference>()
                .Where(method => method.DeclaringType.Namespace.StartsWith("WolMultiplayer", StringComparison.Ordinal)).SelectMany(method => byName[method.DeclaringType.FullName + "." + method.Name]);
            foreach (var method in own.Concat(called).Distinct().ToList())
            {
                var code = method.Body.Instructions;
                for (int i = 1; i < code.Count; i++)
                    if (code[i].OpCode == OpCodes.Stsfld && code[i].Operand is FieldReference field && !(something && Outliving.Nothing(code, i - 1)))
                        yield return field.DeclaringType.Name + "." + field.Name.Replace(">k__BackingField", "").Replace("<", "");
            }
        }
    }
}
