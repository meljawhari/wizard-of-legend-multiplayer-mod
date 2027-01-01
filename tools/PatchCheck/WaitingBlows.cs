using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // What does the blow of a thing do that waits for the host's word? A guest's dragon was over by its own clock and flew on until the word of the end was there. In its last step it touched a
    // wizard whom the host's had not reached, and cried (moments-random-versus 2026-12-31_01-57-21, 41.2 s). A homing missile and a Shock Dragon waited with their blows on too.
    // So each method that makes something wait has a row in coverage/waiting-blows.tsv: what its blow does meanwhile, and what sees to it.
    // Not found: a wait that does not go through HostsWord, AwaitWord or DragonEnd (its length is asked for all the same: patience.tsv), or a reason that is not true.
    internal static class WaitingBlows
    {
        private const string List = "coverage/waiting-blows.tsv"; // method, what its blow does, why
        private const string Stop = "HostsWord.StopBlow";
        private static readonly string[] Says = { "off", "none", "word", "caller" };
        private static readonly string[] Waits = { "HostsWord.StandStill", "HostsWord.IsAwaited", "AwaitWord.IsAwaited", "DragonEnd.Longer" };

        internal static List<string> Faults(Assembly mod, string dll)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var stopping = Stopping(dll);
            return Compare(Found(dll), rows, Builds.IsForTests(mod), stopping.Contains);
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows, bool tests, Func<string, bool>? stops = null)
        {
            var known = new HashSet<string>(rows.Select(row => row[0]));
            var faults = found.Where(one => !known.Contains(one)).OrderBy(one => one)
                .Select(one => $"{one} makes something wait for the host's word, and {List} does not say what its blow does meanwhile. If it can touch somebody: HostsWord.StopBlow").ToList();
            foreach (string[] row in rows)
            {
                if (row.Length != 3 || !Says.Contains(row[1]) || row[2].Trim().Length < 5) faults.Add($"{List}: {row[0]} needs three columns: method, {string.Join(" or ", Says)}, why");
                else if (row[2].StartsWith(Stop, StringComparison.Ordinal) && stops != null && !stops(row[0])) faults.Add($"{List}: {row[0]} does not come to {Stop}, nor does who calls it");
                else if (tests && !found.Contains(row[0])) faults.Add($"{List}: {row[0]} makes nothing wait any more");
            }
            return faults;
        }

        // The methods that call HostsWord.StopBlow, and those that they call.
        private static HashSet<string> Stopping(string dll)
        {
            var all = new HashSet<string>();
            foreach (var method in Opened.Of(dll).GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody))
            {
                var called = method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>().Select(one => one.DeclaringType.Name + "." + one.Name).ToList();
                if (!called.Contains(Stop)) continue;
                all.Add(Searching.NameOf(method));
                all.UnionWith(called);
            }
            return all;
        }

        // Also through a class of its own that asks AwaitWord, as MissileEnd.
        private static HashSet<string> Found(string dll)
        {
            var methods = Opened.Of(dll).GetTypes().Where(type => !Growing.ForTests(type)).SelectMany(type => type.Methods).Where(method => method.HasBody).ToList();
            var found = new HashSet<string>();
            var asks = new HashSet<string>(Waits);
            for (int before = -1; before != found.Count;)
            {
                before = found.Count;
                foreach (var method in methods)
                    if (method.Body.Instructions.Any(step => step.Operand is MethodReference called && asks.Contains(called.DeclaringType.Name + "." + called.Name)))
                    {
                        string name = Searching.NameOf(method);
                        found.Add(name);
                        if (method.DeclaringType.Namespace == "WolMultiplayer.Network") asks.Add(name);
                    }
            }
            return found;
        }
    }
}
