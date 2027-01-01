using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // coverage/aims.tsv says of some enemies that go by where a wizard stands: "its body goes and looks where the host's does". That is enough only if they
    // hurt with their own body. The thunder rogue had that answer too, and let lightning burst where its copy flew to by itself (ground-aims 2026-12-29_01-48-12,
    // 53.8 s). So a row with this answer names whatever its state makes or throws, and with that says where it comes down. The names are found by how the
    // game calls such methods; whether the reason is right, a person has to read. What a method outside the state makes is not seen.
    internal static class OwnBody
    {
        private const string List = "aims.tsv", Reason = "its body goes and looks";
        private static readonly Regex Makes = new Regex("^(Create|Summon|Spawn|Shoot|Fire|Throw|Instantiate|ChaosInst)");

        internal static List<string> Faults(string dll, string managed)
        {
            string? root = Path.GetDirectoryName(Path.GetFullPath(dll));
            while (root != null && !Directory.Exists(Path.Combine(root, "coverage"))) root = Path.GetDirectoryName(root);
            if (root == null) return new List<string> { "no folder named coverage above " + dll };

            var faults = new List<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var rows = File.ReadAllLines(Path.Combine(Path.Combine(root, "coverage"), List)).Where(line => !line.StartsWith("#") && line.Contains(Reason)).ToList();
            if (rows.Count == 0) faults.Add($"no row of coverage/{List} says \"{Reason}\": tools/PatchCheck/OwnBody.cs looks for nothing");
            foreach (string row in rows)
            {
                string name = row.Split('\t')[0], owner = name.Split(new[] { "::" }, System.StringSplitOptions.None)[0];
                var type = game.GetType(owner.Replace('+', '/'));
                if (type == null)
                {
                    faults.Add($"coverage/{List}: there is no {owner}");
                    continue;
                }
                var methods = type.IsNested ? type.Methods.AsEnumerable() : type.Methods.Where(one => name.EndsWith("::" + one.Name)); // of an enemy itself only the one named
                foreach (string made in methods.Where(one => one.HasBody).SelectMany(one => one.Body.Instructions).Select(step => MadeBy(step.Operand, type)).OfType<string>().Distinct())
                    if (!Regex.IsMatch(row, $@"\b{Regex.Escape(made)}\b"))
                        faults.Add($"coverage/{List}: {name} is answered with \"{Reason}\", but it also calls {made}: say where that comes down on a guest's screen, or let the host tell the place (GroundAims.cs)");
            }
            return faults;
        }

        // Of a method that makes any kind of thing, the kind.
        private static string? MadeBy(object? called, TypeDefinition state)
        {
            if (!(called is MethodReference method) || !Makes.IsMatch(method.Name) || method.DeclaringType.FullName == state.FullName) return null;
            return method is GenericInstanceMethod { GenericArguments: { Count: 1 } } kind ? kind.GenericArguments[0].Name : method.Name;
        }
    }
}
