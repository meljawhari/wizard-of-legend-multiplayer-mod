using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Whether somebody is connected can change between two lines: the transport has its own thread. A prefix that asks twice can begin something by the first answer and leave it out of its __state by
    // the second, and then nothing ends it: the host's platinum wallet stayed lent to a guest that had dropped out (O927). So such a prefix asks once and keeps the answer, or stands here with the reason
    // why two different answers do no harm.
    internal static class AskedTwice
    {
        private static readonly Dictionary<string, string> Reviewed = new Dictionary<string, string>
        {
            ["ArcanaMeets.Meets"] = "the first answer marks the touch and the second only chooses who decides it; HasMet goes by the mark. Unconnected, the touch counts as in the game",
            ["ArcherVolley.Before"] = "asked for the __state, and again for leaving a shot out: nothing is begun by either",
            ["OwnActionPrediction.BeforeSignature"] = "the __state is whether the meter was full, whoever is connected; the answers only say whether the cast may begin",
            ["PropSync.TouchPrefix"] = "the __state is what was touched before, whoever is connected, and the finalizer always puts it back",
            ["ShotPlaceSync.DragonMayDrop"] = "the __state is the shot's own entry; a guest that is one no more lets the dragon drop at once, as in the game",
            ["ShotsMeet.MayMeet"] = "the __state only names the two shots; without a session the word about them goes nowhere",
            ["ShotsMeet.MayNegate"] = "OwnTakes is begun after the __state is filled, and HasNegated ends it for every shot in a __state",
            ["ThrowLanding.Flies"] = "the __state is filled by the first answer and holds what to put back; the second only says whether a place is asked for",
            ["WavesMeet.MayHit"] = "the __state only says that the wave had not struck yet; without a session the word about it goes nowhere",
            ["WavesMeet.MayMeet"] = "the __state only names the two waves; without a session the word about them goes nowhere",
            ["WavesMeet.MayTake"] = "the __state only names the wave; without a session the word about it goes nowhere",
            ["WizardHitSync.TakeDamagePrefix"] = "a guest that is one no more takes the blow itself, as in the game, and the finalizer puts _running back by the __state",
        };

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string dll)
        {
            var byName = Opened.Of(dll).GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody).ToLookup(method => method.DeclaringType.FullName + "." + method.Name);
            var prefixes = patched.Select(Harmony.GetPatchInfo).SelectMany(info => info.Prefixes).Select(patch => patch.PatchMethod).Where(method => method.GetParameters().Any(one => one.Name == "__state")).Distinct();
            var asks = prefixes.GroupBy(method => method.DeclaringType!.Name + "." + method.Name)
                .ToDictionary(same => same.Key, same => same.Max(method => byName[method.DeclaringType!.FullName!.Replace('+', '/') + "." + method.Name].Max(body => Questions(body, byName))));
            var twice = asks.Where(one => one.Value > 1).Select(one => one.Key).OrderBy(name => name, StringComparer.Ordinal).ToList();
            Console.WriteLine($"{asks.Values.Count(times => times > 0)} prefixes with a __state ask whether somebody is connected, {twice.Count} of them more than once");
            var faults = twice.Where(name => !Reviewed.ContainsKey(name))
                .Select(name => $"{name} asks {asks[name]} times whether somebody is connected, and has a __state: the answer can change in between. Ask once and keep it, or say in tools/PatchCheck/AskedTwice.cs why it does no harm").ToList();
            faults.AddRange(Reviewed.Keys.Except(twice).Select(name => $"AskedTwice.cs: {name} does not ask twice any more, or is gone"));
            if (asks.Values.All(times => times == 0)) faults.Add("AskedTwice.cs finds no question any more: it does not see them");
            return faults;
        }

        private static int Questions(MethodDefinition method, ILookup<string, MethodDefinition> byName) => method.Body.Instructions.Count(step => step.OpCode == OpCodes.Call && step.Operand is MethodReference call
            && (IsQuestion(call) || call.Name == "get_IsGuest" && byName[call.DeclaringType.FullName + "." + call.Name].Any(own => own.Body.Instructions.Any(one => one.Operand is MethodReference inner && IsQuestion(inner)))));

        private static bool IsQuestion(MethodReference call) => call.Name == "get_IsConnected" && call.DeclaringType.Name == "NetManager";
    }
}
