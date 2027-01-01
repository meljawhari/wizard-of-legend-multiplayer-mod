using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Some things of the game note where they stand as they begin, and work from that note afterwards. Whoever moves such a thing has to set the note too: the clouds of a great
    // Meteor Storm were moved by the host's word, and all their meteors went on falling round the old place (wall-places 2026-12-29_15-02-53). Nothing shows it at
    // the thing itself, which stands where it should. So each class with such a note has a row in coverage/keeps.tsv that says who moves it and sets the note, or that nobody moves it.
    internal static class Keeping
    {
        private const string List = "coverage/keeps.tsv"; // class.field, kind, why
        private static readonly string[] Kinds = { "set", "still", "looks" };

        internal static List<string> Faults(string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var notes = Notes(game.GetTypes());
                Console.WriteLine($"{notes.Count} notes of where a thing of the game stood as it began");
                return Compare(notes, rows);
            }
        }

        internal static List<string> Compare(ICollection<string> notes, List<string[]> rows)
        {
            var faults = notes.Where(note => rows.All(row => row[0] != note))
                .Select(note => $"{note} is where its thing stood as it began, and the game works from it later: {List} does not say who sets it when the thing is moved").ToList();
            foreach (var row in rows)
                if (!notes.Contains(row[0])) faults.Add($"{List}: {row[0]} is no such note");
                else if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs set, still or looks, and why");
            faults.AddRange(rows.GroupBy(row => row[0]).Where(same => same.Count() > 1).Select(same => $"{List}: {same.Key} is there twice"));
            return faults;
        }

        /// <summary>Fields of things (no states, no wizards or enemies) that take their own transform's place in one method and are read in another.</summary>
        internal static List<string> Notes(IEnumerable<TypeDefinition> types)
        {
            var all = types.Where(IsThing).ToList();
            var noted = new Dictionary<string, HashSet<string>>();
            foreach (var method in all.SelectMany(type => type.Methods).Where(m => m.HasBody && !m.IsStatic))
                foreach (var step in method.Body.Instructions)
                    if (step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field && IsOwn(field, method.DeclaringType) && (FromOwnPlace(step) || FromANote(step, method, noted)))
                        Of(noted, field).Add(method.FullName);
            // Read by anybody, but for the methods that note it.
            var read = new HashSet<string>();
            foreach (var method in types.SelectMany(type => type.Methods).Where(m => m.HasBody))
                foreach (var step in method.Body.Instructions)
                    if ((step.OpCode == OpCodes.Ldfld || step.OpCode == OpCodes.Ldflda) && step.Operand is FieldReference field && noted.TryGetValue(NameOf(field), out var by) && !by.Contains(method.FullName))
                        read.Add(NameOf(field));
            return read.OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        /// <summary>null, or the made-up fault that it does not find.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Keeping).Assembly.Location);
            {
                var found = Notes(own.GetTypes().Where(type => type.DeclaringType?.Name == nameof(Samples)));
                if (string.Join(" ", found.ToArray()) != "Cloud.rises Cloud.stood") return "a cloud that lets its rain fall round the place where it began (found: " + string.Join(", ", found.ToArray()) + ")";
            }
            var row = new List<string[]> { new[] { "Cloud.stood", "set", "whoever moves it" } };
            if (Compare(new[] { "Cloud.stood" }, new List<string[]>()).Count != 1) return "a note without a row";
            if (Compare(new[] { "Cloud.stood" }, row).Count != 0 || Compare(new string[0], row).Count != 1) return "a row for a note that there is not";
            return null;
        }

        // This program has no Unity: only the names count.
        private static class Samples
        {
            internal struct Vector2 { }
            internal sealed class Transform { internal Vector2 position => default(Vector2); }
            internal class MonoBehaviour { internal Transform transform => null!; }

            internal sealed class Cloud : MonoBehaviour
            {
                private Vector2 stood;
                private Vector2 unread;
                private Vector2 rises;
                private void Start() { stood = transform.position; unread = transform.position; rises = Above(stood); }
                private static Vector2 Above(Vector2 place) => place;
                internal Vector2 Falls(Vector2 beside) => beside.Equals(stood) ? rises : stood;
                internal void Again() => unread = transform.position;
            }

            internal sealed class Looks : MonoBehaviour
            {
                private Vector2 its;
                internal Vector2 Now() { its = transform.position; return its; }
            }
        }

        private static HashSet<string> Of(Dictionary<string, HashSet<string>> noted, FieldReference field)
        {
            string name = NameOf(field);
            return noted.TryGetValue(name, out var by) ? by : noted[name] = new HashSet<string>();
        }

        private static string NameOf(FieldReference field) => field.DeclaringType.Name + "." + field.Name;

        // this.field = something with a place that this very method has just noted: a stone rises to one unit above it.
        private static bool FromANote(Instruction store, MethodDefinition method, Dictionary<string, HashSet<string>> noted)
        {
            if (((FieldReference)store.Operand).FieldType.Name is not ("Vector2" or "Vector3")) return false;
            for (var step = store.Previous; step != null && step.OpCode != OpCodes.Stfld && step.OpCode != OpCodes.Pop; step = step.Previous)
                if (step.OpCode == OpCodes.Ldfld && step.Operand is FieldReference from && noted.TryGetValue(NameOf(from), out var by) && by.Contains(method.FullName)) return true;
            return false;
        }

        // Not one of what it holds: an attack writes where it stands into its data too.
        private static bool IsOwn(FieldReference field, TypeDefinition type)
        {
            for (TypeDefinition? up = type; up != null; up = up.BaseType?.Scope == type.Scope ? up.BaseType.Resolve() : null)
                if (up.FullName == field.DeclaringType.FullName) return true;
            return false;
        }

        // this.field = transform.position, as a Vector2 or a Vector3.
        private static bool FromOwnPlace(Instruction store)
        {
            var step = store.Previous;
            if (step?.Operand is MethodReference turned && turned.Name == "op_Implicit") step = step.Previous;
            if (!(step?.Operand is MethodReference place) || place.Name != "get_position" || place.DeclaringType.Name != "Transform") return false;
            step = step.Previous;
            return step?.Operand is MethodReference own && own.Name == "get_transform" && step.Previous?.OpCode == OpCodes.Ldarg_0;
        }

        private static bool IsThing(TypeDefinition type)
        {
            for (var up = type; up != null; up = up.BaseType?.Resolve())
            {
                if (up.Name == "Entity") return false;
                if (up.BaseType?.Name == "MonoBehaviour") return true;
                if (up.BaseType == null || up.BaseType.Scope != type.Scope && up.BaseType.Scope is AssemblyNameReference) return false; // Unity's
            }
            return false;
        }
    }
}
