using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // Thunderstore takes down a mod that was written with AI and does not say so in its DLL. The two lines come from WolMultiplayer.csproj.
    // The attribute has to be the mod's own: the game's .NET 3.5 has none, and one of another assembly would not be found there.
    internal static class Disclosed
    {
        internal static IEnumerable<string> Faults(string dll) => Faults(Opened.Of(dll));

        internal static IEnumerable<string> Faults(ModuleDefinition mod)
        {
            var said = mod.Assembly.CustomAttributes.Where(one => one.AttributeType.FullName == "System.Reflection.AssemblyMetadataAttribute").ToList();
            foreach (var wanted in new[] { new[] { "AI_Assisted_Creation", "generative AI" }, new[] { "AI_Model_Vendor", "Claude Code" } })
                if (!said.Any(one => (string)one.ConstructorArguments[0].Value == wanted[0] && ((string)one.ConstructorArguments[1].Value).Contains(wanted[1])))
                    yield return $"the DLL does not say {wanted[0]} (AssemblyMetadata in WolMultiplayer.csproj), which Thunderstore asks for";
            if (said.Any(one => one.AttributeType.Scope != mod)) yield return "AssemblyMetadataAttribute is not the mod's own: the game's .NET 3.5 has none";
        }
    }
}
