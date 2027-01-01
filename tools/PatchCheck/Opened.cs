using System.Collections.Generic;
using System.IO;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // The mod, the game and this program as Mono.Cecil reads them, each opened once. A hundred checks look through the same methods, and each had read the
    // file and taken every method apart for itself: half of the time (30 Dec, FASTCHECKS). They only read, so what one has taken apart is there for the next. Nobody may change or
    // dispose of it. A module read with a resolver of its own is not from here.
    internal static class Opened
    {
        private static readonly Dictionary<string, ModuleDefinition> Modules = new Dictionary<string, ModuleDefinition>();

        internal static ModuleDefinition Of(string file)
        {
            file = Path.GetFullPath(file);
            return Modules.TryGetValue(file, out var module) ? module : Modules[file] = ModuleDefinition.ReadModule(file);
        }
    }
}
