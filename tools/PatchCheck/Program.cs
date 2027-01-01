// Applies every patch of the built mod to the game's assembly, outside the game, and names those that fail: a method that is not
// there or is there twice, a parameter with another name, a transpiler that does not find its place, two pairs that share one
// __state. In the game such a fault is a line in the log, and only once somebody hosts or joins.
// It goes the mod's own way (Plugin.ListDeferredPatches). Each patched method is put together, as Harmony does it, but never compiled or put
// in place, so nothing of the game or of Unity runs. What a patch then does is for the scenarios.
// Exit code: 0 all apply, 1 something does not, 2 this program could not do its work.
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace WolMultiplayer.PatchCheck
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length < 4 || !File.Exists(args[0]))
            {
                Console.WriteLine("usage: PatchCheck <WolMultiplayer.dll> <folder with assemblies>...");
                return 2;
            }
            if (OwnFolder.Fault(AppDomain.CurrentDomain.BaseDirectory, Directory.GetCurrentDirectory()) is string elsewhere)
            {
                Console.WriteLine("FAIL " + elsewhere);
                return 2;
            }
            var folders = args.Skip(1).ToArray();
            AppDomain.CurrentDomain.AssemblyResolve += (sender, wanted) =>
            {
                string file = new AssemblyName(wanted.Name).Name + ".dll";
                string? found = folders.Select(folder => Path.Combine(folder, file)).FirstOrDefault(File.Exists);
                return found == null ? null : Assembly.LoadFrom(found);
            };
            try
            {
                return Check.Run(args[0], args[2]); // a class of its own: it needs assemblies that are only found from here on
            }
            catch (Exception e)
            {
                Console.WriteLine("PatchCheck could not do its work: " + e);
                return 2;
            }
        }
    }
}
