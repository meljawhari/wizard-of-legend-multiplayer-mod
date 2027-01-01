using System.Collections.Generic;
using System.Reflection;

namespace WolMultiplayer
{
    // Harmony gives all patches of one class on one method the same __state. With two pairs of them the prefix
    // that runs last overwrites what the first one kept, without an error. Each pair needs a class of its own.
    internal static class PatchGuard
    {
        internal const string StateName = "__state";

        // The classes with more than one prefix that keeps something, among the prefixes of one method.
        internal static List<string> SharedStates(IEnumerable<MethodInfo> prefixes)
        {
            var keeping = new HashSet<System.Type>();
            var shared = new List<string>();
            foreach (MethodInfo prefix in prefixes)
            {
                if (!KeepsState(prefix) || keeping.Add(prefix.DeclaringType)) continue;
                if (!shared.Contains(prefix.DeclaringType.Name)) shared.Add(prefix.DeclaringType.Name);
            }
            return shared;
        }

        private static bool KeepsState(MethodInfo prefix)
        {
            foreach (ParameterInfo parameter in prefix.GetParameters())
                if (parameter.Name == StateName) return true;
            return false;
        }
    }
}
