using System;
using System.IO;

namespace WolMultiplayer.PatchCheck
{
    // The lists in coverage/ and the scenarios are read from the folder that PatchCheck is started in. Started in another copy of the repository it would judge
    // this one's code by that one's lists, and could be green wrongly.
    internal static class OwnFolder
    {
        /// <summary>Null: it is started in the repository that it was built in.</summary>
        internal static string? Fault(string built, string started)
        {
            string? own = built;
            while (own != null && !File.Exists(Path.Combine(own, "tools/PatchCheck/PatchCheck.csproj"))) own = Path.GetDirectoryName(own);
            if (own == null) return "PatchCheck does not lie in a repository: " + built;
            return string.Equals(Plain(own), Plain(started), StringComparison.OrdinalIgnoreCase) ? null
                : $"PatchCheck was built in {own} and started in {started}: start it in its own repository, it reads coverage/ there";
        }

        private static string Plain(string folder) => Path.GetFullPath(folder).Replace('/', '\\').TrimEnd('\\');
    }
}
