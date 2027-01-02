using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // The mod loads no code by itself, starts no program, downloads nothing and leaves the registry alone. BepInEx finds the DLLs beside ours without help.
    // Whoever reviews a mod for a site, a person or a program, stops at such calls (2 January 2027, Thunderstore).
    internal static class LoadsNothing
    {
        internal static List<string> Faults(ModuleDefinition mod) => mod.GetMemberReferences().OfType<MethodReference>()
            .Where(called => IsSuch(called.DeclaringType.FullName, called.Name)).Select(called => $"{called.DeclaringType.FullName}.{called.Name}").Distinct()
            .Select(called => called + " is called: the mod loads no code, starts no program, downloads nothing and leaves the registry alone (LoadsNothing.cs)").ToList();

        private static bool IsSuch(string type, string name) =>
            type == "System.Reflection.Assembly" && name.StartsWith("Load", System.StringComparison.Ordinal)
            || type == "System.AppDomain" && (name == "add_AssemblyResolve" || name == "Load" || name.StartsWith("ExecuteAssembly", System.StringComparison.Ordinal))
            || type == "System.Diagnostics.Process" && name == "Start"
            || type == "System.Net.WebClient" || type == "System.Net.WebRequest" || type == "UnityEngine.WWW" || type.StartsWith("UnityEngine.Networking.UnityWebRequest", System.StringComparison.Ordinal)
            || type.StartsWith("Microsoft.Win32.Registry", System.StringComparison.Ordinal);
    }
}
