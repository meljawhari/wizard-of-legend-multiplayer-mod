using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A step of a test may say by name which sounds and effects are more or fewer on its screen (SyncRecorder.StepApart), and the comparison leaves those out until StepOver
    // (tools/SyncCompare/SaidByTheStep.cs). A name that means many ("snd/*", "ImpactAir") would hide a fault, and without the end nothing is left out. The comparison refuses both as well,
    // but only once a lane has played the test. Read here: every text of a test with "snd/" or "cos/" in it, every text given to StepApart as names, and whether the class says the end.
    // It does not see a name that is put together while the test runs.
    internal static class SaidNames
    {
        // As MayBeSaid of the comparison.
        private static readonly Regex Names = new Regex(@"^((snd|cos)/(?![A-Za-z0-9_\-]*Title(\.|,|$))[A-Za-z0-9_\-]+(\.[A-Za-z0-9_\-]+)*(,(?=.)|$))+$");

        internal static List<string> Faults(string dll)
        {
            using (var own = ModuleDefinition.ReadModule(typeof(SaidNames).Assembly.Location))
            {
                string found = string.Join("; ", Read(own, "SaidNamesSample").OrderBy(f => f, StringComparer.Ordinal).ToArray());
                const string wanted = "SaidNamesSampleAll: \"snd/*\" is not the whole name of a sound (snd/Name) or an effect (cos/Name); SaidNamesSampleBare: \"ImpactAir\" is not the whole name of a sound (snd/Name) or an effect (cos/Name); "
                    + "SaidNamesSampleOpen: names what differs (SyncRecorder.StepApart) and never says that it is over (StepOver); SaidNamesSampleTitle: \"cos/RoundTitle.ready\" is not the whole name of a sound (snd/Name) or an effect (cos/Name)";
                if (found != wanted) return new List<string> { $"SaidNames.cs is blind: found \"{found}\" instead of \"{wanted}\"" };
            }
            using (var mod = ModuleDefinition.ReadModule(dll)) return Read(mod, "");
        }

        private static List<string> Read(ModuleDefinition mod, string only)
        {
            var faults = new List<string>();
            foreach (var type in mod.Types.Where(t => only != "" ? t.Name.StartsWith(only, StringComparison.Ordinal) : (t.Namespace ?? "").EndsWith("AutoTest", StringComparison.Ordinal)))
            {
                bool names = false, ends = false;
                foreach (var step in All(type).SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions))
                {
                    if (step.Operand is MethodReference called && called.DeclaringType.Name == "SyncRecorder")
                    {
                        if (called.Name == "StepOver") ends = true;
                        if (called.Name != "StepApart" || called.Parameters.Count != 3) continue;
                        var given = step.Previous;
                        for (int i = 0; i < 2 && given?.OpCode == OpCodes.Ldstr; i++, given = given.Previous) Look((string)given!.Operand);
                    }
                    else if (step.OpCode == OpCodes.Ldstr && step.Operand is string text && (text.StartsWith("snd/", StringComparison.Ordinal) || text.StartsWith("cos/", StringComparison.Ordinal))) Look(text);
                }
                if (names && !ends) faults.Add($"{type.Name}: names what differs (SyncRecorder.StepApart) and never says that it is over (StepOver)");

                void Look(string text)
                {
                    if (text == "") return;
                    names = true;
                    string fault = $"{type.Name}: \"{text}\" is not the whole name of a sound (snd/Name) or an effect (cos/Name)";
                    if (!Names.IsMatch(text) && !faults.Contains(fault)) faults.Add(fault);
                }
            }
            return faults;
        }

        private static IEnumerable<TypeDefinition> All(TypeDefinition type) => new[] { type }.Concat(type.NestedTypes.SelectMany(All));
    }

    // Never run: read by SaidNames.
    internal static class SaidNamesSampleGood
    {
        internal static void Says(bool one) { SaidNamesSamples.SyncRecorder.StepApart("why", one ? "snd/ImpactAir,cos/Flash.w1" : ""); SaidNamesSamples.SyncRecorder.StepOver("why"); }
    }

    internal static class SaidNamesSamplePlain { internal static void Says() => SaidNamesSamples.SyncRecorder.StepApart("only why"); }

    internal static class SaidNamesSampleOpen { internal static void Says() => SaidNamesSamples.SyncRecorder.StepApart("why", "snd/ImpactAir"); }

    internal static class SaidNamesSampleAll
    {
        internal static void Says(bool one) { SaidNamesSamples.SyncRecorder.StepApart("why", "", one ? "snd/*" : ""); SaidNamesSamples.SyncRecorder.StepOver("why"); }
    }

    internal static class SaidNamesSampleBare
    {
        internal static void Says() { SaidNamesSamples.SyncRecorder.StepApart("why", "ImpactAir"); SaidNamesSamples.SyncRecorder.StepOver("why"); }
    }

    internal static class SaidNamesSampleTitle
    {
        internal static void Says() { SaidNamesSamples.SyncRecorder.StepApart("why", "cos/RoundTitle.ready"); SaidNamesSamples.SyncRecorder.StepOver("why"); }
    }
}

namespace WolMultiplayer.PatchCheck.SaidNamesSamples
{
    internal static class SyncRecorder
    {
        internal static void StepApart(string what, string more = "", string fewer = "") { }
        internal static void StepOver(string what) { }
    }
}
