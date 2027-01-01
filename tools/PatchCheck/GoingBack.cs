using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A guest's shot that touched somebody whom the host's never touched flies on as before that touch (ReboundSync.GoesBack). Way, time and count were given back, but not what the game changes of
    // each kind of shot besides: a dart stayed 40 units a second fast and ended three units beside the host's, a spear stayed unseen and free of walls. So whatever the game writes or calls as one of
    // these shots touches somebody has a row in coverage/goes-back.tsv: "back", and ReboundSync names it, or "stays", with the reason.
    internal static class GoingBack
    {
        private const string List = "coverage/goes-back.tsv"; // shot.what; back, back:<by which name>, or stays; why
        private static readonly string[] Touching = { "HandleCollision", "OnRicochet", "HandleEntityCollision" };
        private static readonly string[] Changing = { "Play", "Stop", "SetActive", "ChangeAttackInfoLevel", "Refresh", "set_enabled" };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var sync = mod.GetType("WolMultiplayer.ReboundSync", true);
            var field = sync.GetField("Chains", BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingFieldException("ReboundSync", "Chains");
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var changed = ((Type[])field.GetValue(null)).SelectMany(shot => ChangedBy(game.GetType(shot.FullName))).Distinct().ToList();
            var method = Opened.Of(mod.Location).GetType(sync.FullName).Methods.Single(one => one.Name == "GoesBack");
            var own = method.DeclaringType.Methods.Where(one => one == method || one.Name == "IsAsBefore" || one.Name == "FlyOn").ToList();
            // A private field is reached by a FieldRef of the class: its name is said where that is made.
            var refs = method.DeclaringType.Methods.Where(one => one.Name == ".cctor").SelectMany(NamedRefs).ToList();
            var named = own.SelectMany(one => one.Body.Instructions).SelectMany(step => NamesIn(step, refs)).Distinct().ToList();
            return Compare(changed, named, File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList());
        }

        private static IEnumerable<KeyValuePair<string, string>> NamedRefs(MethodDefinition made)
        {
            string text = "";
            foreach (var step in made.Body.Instructions)
                if (step.OpCode == OpCodes.Ldstr) text = (string)step.Operand;
                else if (step.OpCode == OpCodes.Stsfld && text != "")
                {
                    yield return new KeyValuePair<string, string>(((FieldReference)step.Operand).Name, text);
                    text = "";
                }
        }

        private static IEnumerable<string> NamesIn(Instruction step, List<KeyValuePair<string, string>> refs)
        {
            if (step.OpCode == OpCodes.Stfld) yield return ((FieldReference)step.Operand).Name;
            else if (step.OpCode == OpCodes.Ldsfld)
                foreach (var one in refs.Where(one => one.Key == ((FieldReference)step.Operand).Name)) yield return one.Value;
            else if (step.Operand is MethodReference called) yield return called.Name;
        }

        private static IEnumerable<string> ChangedBy(TypeDefinition shot)
        {
            var open = new Queue<MethodDefinition>(Touching.Select(name => Nearest(shot, name)).Where(one => one != null).Select(one => one!));
            var seen = new HashSet<MethodDefinition>();
            while (open.Count > 0)
            {
                var method = open.Dequeue();
                if (!seen.Add(method) || !method.HasBody) continue;
                foreach (var step in method.Body.Instructions)
                {
                    if (step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field && !IsMade(field.DeclaringType.Name)) yield return shot.Name + "." + field.Name;
                    if (!(step.Operand is MethodReference called)) continue;
                    if (Changing.Contains(called.Name)) yield return shot.Name + "." + called.Name;
                    if (called.DeclaringType.Name == shot.Name && called.Name != "ResetProjectile" && called.Name[0] != '.') open.Enqueue(called.Resolve());
                }
            }
        }

        private static bool IsMade(string type) => type == "ParticleSystemOverride"; // a new one for each effect

        private static MethodDefinition? Nearest(TypeDefinition shot, string name)
        {
            for (var up = shot; up != null; up = up.Name == "Projectile" ? null : up.BaseType?.Resolve())
                if (up.Methods.FirstOrDefault(one => one.Name == name) is MethodDefinition found) return found;
            return null;
        }

        private static bool IsBack(string[] row) => row[1] == "back" || row[1].StartsWith("back:", StringComparison.Ordinal);

        internal static List<string> Compare(List<string> changed, List<string> named, List<string[]> rows)
        {
            if (changed.Count == 0) return new List<string> { "a touch changes nothing of any shot: tools/PatchCheck/GoingBack.cs looks for the wrong thing" };
            string What(string one) => one.Substring(one.IndexOf('.') + 1);
            var faults = changed.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"a touch changes {one}: give it back in ReboundSync.IsAsBefore, or say in {List} why it stays").ToList();
            faults.AddRange(rows.Where(row => !changed.Contains(row[0])).Select(row => $"{List}: a touch does not change {row[0]}"));
            faults.AddRange(rows.Where(row => row.Length != 3 || !IsBack(row) && row[1] != "stays" || row[2].Trim().Length < 10).Select(row => $"{List}: {row[0]} needs back, back:<name> or stays, and a reason"));
            faults.AddRange(rows.Where(row => row.Length == 3 && IsBack(row) && !named.Contains(row[1] == "back" ? What(row[0]) : row[1].Substring(5))).Select(row => $"{List}: ReboundSync.GoesBack does not give back {row[0]}"));
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var changed = new List<string> { "Dart.moveSpeed", "Dart.spark" };
            var named = new List<string> { "moveSpeed" };
            string[] speed = { "Dart.moveSpeed", "back", "it flies faster" }, spark = { "Dart.spark", "stays", "it is over by then" };
            if (Compare(changed, named, new List<string[]> { speed, spark }).Count != 0) return "that two rows are enough";
            if (Compare(changed, named, new List<string[]> { spark }).Count != 1) return "something that a touch changes and nobody gives back";
            if (Compare(changed, new List<string>(), new List<string[]> { speed, spark }).Count != 1) return "a row that says back where nothing is given back";
            return Compare(changed, named, new List<string[]> { speed, spark, new[] { "Dart.gone", "stays", "it is no longer there" } }).Count == 1 ? null : "a row for what no touch changes";
        }
    }
}
