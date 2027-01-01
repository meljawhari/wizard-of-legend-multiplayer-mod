using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // Does a wait for the host's word last longer while the host's game stands still? No word comes then about anything, so none says nothing. Friends' shots, sentries, boomerangs and
    // caught ones waited on since 31 December (SILENTNOMISS4); the turn of a Wind Falcon had been forgotten, and five of them turned alone on both guests, 4.2 units beside the host's
    // (moments-4 2026-12-31_22-17-01, 294.8 s). So had thirteen others. So each wait of a guest in patience.tsv has a row in coverage/silent-host.tsv: the method that asks, or why not.
    // Not found: a wait that patience.tsv does not know, or a method that asks and does nothing with the answer.
    internal static class WhileSilent
    {
        private const string List = "coverage/silent-host.tsv"; // kind, name, method that asks or "no", why
        private static readonly string[] Asks = { "HostsWord.Longer", "HostsWord.IsPast", "HostsWord.Waited", "HostsWord.IsAwaited", "HostsWord.WhileSilent", "NetManager.HostQuietMs" };

        internal static List<string> Faults(Assembly mod, string dll)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            List<string[]> Rows(string file) => File.ReadAllLines(file).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var waits = Rows("coverage/patience.tsv").Where(row => row.Length > 3 && (row[3].StartsWith("own", StringComparison.Ordinal) || row[3] == "copy")).Select(row => row[0] + " " + row[1]).ToList();
            return Compare(waits, Rows(List), Asking(dll).Contains);
        }

        internal static List<string> Compare(ICollection<string> waits, List<string[]> rows, Func<string, bool> asks)
        {
            var known = new HashSet<string>(rows.Select(row => row[0] + " " + row.ElementAtOrDefault(1)));
            var faults = waits.Where(one => !known.Contains(one)).Select(one => $"{one} waits for the host's word, and {List} does not say whether it goes on while the host's game stands still: HostsWord.IsPast or Waited").ToList();
            foreach (string[] row in rows)
            {
                string name = $"{List}: {row[0]} {row.ElementAtOrDefault(1)}";
                if (row.Length != 4 || row[3].Trim().Length < 5) faults.Add($"{name} needs four columns: kind, name, the method that asks for the host's silence or \"no\", why");
                else if (!waits.Contains(row[0] + " " + row[1])) faults.Add($"{name} is no wait of a guest in patience.tsv");
                else if (row[2] != "no" && !asks(row[2])) faults.Add($"{name}: {row[2]} does not ask whether the host's game stands still");
            }
            return faults;
        }

        // By a call, or by handing HostsWord.WhileSilent on.
        private static HashSet<string> Asking(string dll) => new HashSet<string>(Opened.Of(dll).GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody)
            .Where(method => method.Body.Instructions.Any(step => step.Operand is MemberReference used && Asks.Contains(used.DeclaringType?.Name + "." + used.Name))).Select(Searching.NameOf));
    }
}
