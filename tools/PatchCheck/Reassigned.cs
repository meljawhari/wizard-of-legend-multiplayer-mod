using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A method can write to its own arguments, and a postfix then gets what it wrote, not what it was called with. SoundManager.PlayIfNotPlaying puts what it
    // returns into its argument: a test's postfix that compared the two never saw a sound start (attack-meets 2026-12-28_14-48-08). So a postfix that asks for such an
    // argument is a fault, unless it is here with the reason. Those that a scenario adds as it plays are read out of the mod's code.
    internal static class Reassigned
    {
        private static readonly Dictionary<string, string> Reviewed = new Dictionary<string, string>
        {
            { "PickupSyncPatch.PickUpSkillPostfix isEmpowered", "a signature is always empowered: the friends hear what the wizard got" },
            { "GuestClaims.PickUpPostfix isEmpowered", "the same: what the wizard has is what it may claim" },
            { "WizardHitSync.TakeDamageFinalizer attackEntity", "with none given the game takes the one of the blow, and so does Describe" },
            { "KnockWallSync.SentOff forceOverride", "the force within the game's limits, and within them it stays the same on the guest" },
            { "GuardsProof.SentTo givenLocation", "Debug only: the place to which the wizard is sent in the end is the one that is asked" },
            { "SoundRecorder.PlayedAt soundOrigin", "Debug only: with a thing given the sound comes from that thing, and so does the record" },
            { "AttackMeetsProof.TrapGoesOff givenVector", "Debug only: the way in which its shot flies in the end is wanted" },
            { "AttackMeetsProof.PictureIsPut animationName", "Debug only: the game writes Right for Left there, and the method takes the facing for that" },
            { "EnemyKindsProof.AfterHit attackEntity", "Debug only: with none given the game takes the one of the blow, and he is wanted" },
            { "WizardHelpers.HasGoneHome givenPosition", "the place that the game has rolled close by is wanted here, besides the summoner's, which the prefix takes" },
        };

        internal static IEnumerable<string> Faults(IEnumerable<MethodBase> patched, Assembly mod, string dll)
        {
            var faults = new List<string>();
            var unused = new HashSet<string>(Reviewed.Keys);
            var pairs = new List<KeyValuePair<MethodBase, MethodInfo>>();
            foreach (var original in patched)
            {
                var info = Harmony.GetPatchInfo(original);
                foreach (var patch in info.Postfixes.Concat(info.Finalizers)) pairs.Add(new KeyValuePair<MethodBase, MethodInfo>(original, patch.PatchMethod));
            }
            var inCode = InCode(mod, dll);
            Console.WriteLine($"{inCode.Count} postfixes read out of the code");
            if (inCode.Count < 10) faults.Add($"Reassigned.cs finds only {inCode.Count} postfixes in the code: they are written in another way now");
            foreach (var pair in pairs.Concat(inCode))
            {
                var original = pair.Key;
                if (!original.Module.Name.StartsWith("Assembly-CSharp", StringComparison.Ordinal)) continue;
                foreach (string argument in Taken(original, pair.Value))
                {
                    string key = $"{pair.Value.DeclaringType!.Name}.{pair.Value.Name} {argument}";
                    if (Reviewed.ContainsKey(key)) unused.Remove(key);
                    else faults.Add($"{key}: {original.DeclaringType!.Name}.{original.Name} writes to this argument, so after it the patch gets another value than it was called with. "
                        + "Take it in a prefix (__state), or write in tools/PatchCheck/Reassigned.cs why the new one is right");
                }
            }
            faults.AddRange(unused.Where(key => Builds.IsForTests(mod) || !Reviewed[key].StartsWith("Debug only", StringComparison.Ordinal)).Select(key => $"Reassigned.cs: nothing asks for {key} any more"));
            return faults;
        }

        // Harmony.Patch(AccessTools.Method(typeof(X), "name"), postfix: new HarmonyMethod(typeof(Y), "name")): the prefix, or a null for it, comes right after the method.
        // Or postfix: Own("name"), a helper of the class that makes the HarmonyMethod: unread until SWORDSTORM2, where a test took a sword's place after the game had added
        // the storm's to it (shots-apart-versus 2026-12-29_23-30-18).
        internal static List<KeyValuePair<MethodBase, MethodInfo>> InCode(Assembly mod, string dll)
        {
            var found = new List<KeyValuePair<MethodBase, MethodInfo>>();
            Type? Named(Instruction? line) => line?.Operand is TypeReference type && !type.IsGenericParameter && !type.IsArray && !type.IsGenericInstance && line.OpCode.Code == Code.Ldtoken ? mod.ManifestModule.ResolveType(type.MetadataToken.ToInt32()) : null;
            foreach (var method in Opened.Of(dll).GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody))
            {
                var code = method.Body.Instructions;
                // The HarmonyMethod that is made from here on, and goes behind it.
                KeyValuePair<Type, string>? PatchAt(ref int from)
                {
                    if (from + 1 < code.Count && code[from].Operand is string ownName && code[from + 1].Operand is MethodReference { ReturnType: { Name: "HarmonyMethod" } })
                    {
                        from += 2;
                        return new KeyValuePair<Type, string>(mod.ManifestModule.ResolveType(method.DeclaringType.MetadataToken.ToInt32()), ownName);
                    }
                    if (from + 2 >= code.Count || !(Named(code[from]) is Type own) || !(code[from + 2].Operand is string name)) return null;
                    from += 3;
                    while (from < code.Count && code[from].OpCode.Code == Code.Ldnull) from++; // no argument types
                    from++; // newobj
                    return new KeyValuePair<Type, string>(own, name);
                }
                for (int i = 0; i + 6 < code.Count; i++)
                {
                    // typeof(X): ldtoken and a call; "name"; the parameters (none); the generics (none); the call; no prefix; typeof(Y); "name"
                    var of = Named(code[i]);
                    if (of == null || code[i + 2].OpCode.Code != Code.Ldstr) continue;
                    int call = i + 3;
                    while (call < code.Count && call < i + 30 && !(code[call].Operand is MethodReference { Name: "Method" or "DeclaredMethod", DeclaringType: { Name: "AccessTools" } })) call++;
                    if (call >= code.Count || code[call].OpCode.Code != Code.Call) continue;
                    int at = call + 1;
                    if (at < code.Count && code[at].OpCode.Code == Code.Ldnull) at++;
                    else if (PatchAt(ref at) == null) continue;
                    if (!(PatchAt(ref at) is KeyValuePair<Type, string> after)) continue;
                    string name = after.Value;
                    var postfix = after.Key.GetMethods(AccessTools.all).FirstOrDefault(one => one.Name == name);
                    if (postfix == null) continue;
                    foreach (var original in of.GetMethods(AccessTools.all).Where(one => one.Name == (string)code[i + 2].Operand))
                        found.Add(new KeyValuePair<MethodBase, MethodInfo>(original, postfix));
                }
            }
            return found;
        }

        /// <summary>The arguments that the postfix asks for by value and the method writes to.</summary>
        internal static List<string> Taken(MethodBase original, MethodInfo postfix)
        {
            var written = Written(original);
            var arguments = original.GetParameters();
            return postfix.GetParameters().Where(asked => !asked.ParameterType.IsByRef)
                .Select(asked => arguments.FirstOrDefault(own => own.Name == asked.Name || "__" + own.Position == asked.Name))
                .Where(own => own != null && !own.ParameterType.IsByRef && written.Contains(own.Position)).Select(own => own!.Name!).ToList();
        }

        private static readonly Dictionary<string, ModuleDefinition> Modules = new Dictionary<string, ModuleDefinition>();

        private static HashSet<int> Written(MethodBase original)
        {
            string file = original.Module.FullyQualifiedName;
            if (!Modules.TryGetValue(file, out var module)) Modules[file] = module = Opened.Of(file);
            var method = (MethodDefinition)module.LookupToken(original.MetadataToken);
            return new HashSet<int>(!method.HasBody ? new int[0] : method.Body.Instructions
                .Where(line => line.OpCode.Code == Code.Starg || line.OpCode.Code == Code.Starg_S || line.OpCode.Code == Code.Ldarga || line.OpCode.Code == Code.Ldarga_S)
                .Where(line => line.OpCode.Code == Code.Starg || line.OpCode.Code == Code.Starg_S || Changes(line))
                .Select(line => ((ParameterDefinition)line.Operand).Index).Where(index => index >= 0).ToArray());
        }

        // Its address is taken to read a field or for a call too (x.ToString()); it is written to by a field or a new value.
        private static bool Changes(Instruction address)
        {
            if (address.Next?.OpCode.Code == Code.Ldfld) return false;
            for (var line = address.Next; line != null && line.Offset < address.Offset + 40; line = line.Next)
            {
                if (line.OpCode.Code == Code.Stfld || line.OpCode.Code == Code.Initobj || line.OpCode.Code == Code.Stobj) return true;
                if (line.OpCode.FlowControl != FlowControl.Next) return false;
            }
            return false;
        }

        internal sealed class Sample
        {
            internal string Keeps(string name, string? now, int left)
            {
                if (now == null) now = name;
                left++;
                return now + left;
            }

            internal static void AsksBoth(string name, string __1, int left) { }
        }
    }
}
