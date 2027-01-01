// What did each patch of the mod do in the runs?
//   mark <WolMultiplayer.dll> <BepInEx core> <Managed of the game> <folder for the lists>   writes the marks into a test build (Invoke-ModBuild does it)
//   list <autotest-runs> [first run]                                  after a round: the patches that never did what they are for
//   test <BepInEx core>                                               its own tests, run by scripts/run-unit-tests.ps1
// A condition that is never true throws no error and fails no test: the repair behind it is just not there (ISSUES 349, 755, 993).
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace WolMultiplayer.PatchMarks
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 5 && args[0] == "mark" || args.Length == 2 && args[0] == "test")
            {
                AppDomain.CurrentDomain.AssemblyResolve += (sender, wanted) =>
                {
                    string file = Path.Combine(args[args[0] == "mark" ? 2 : 1], new AssemblyName(wanted.Name).Name + ".dll");
                    return File.Exists(file) ? Assembly.LoadFrom(file) : null;
                };
                return args[0] == "mark" ? Marker.Run(args[1], args[2], args[3], args[4]) : Tests.Run(); // a class of its own: it needs Mono.Cecil, which is only found from here on
            }
            if (args.Length >= 2 && args[0] == "list") return Idle.Print(args[1], args.Length > 2 ? args[2] : "");
            Console.WriteLine("usage: PatchMarks mark <WolMultiplayer.dll> <BepInEx core> <Managed of the game> <folder for the lists> | list <autotest-runs> [first run] | test <BepInEx core>");
            return 2;
        }
    }
}
