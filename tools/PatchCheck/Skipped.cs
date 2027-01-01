using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A prefix that says false keeps the game from running a whole method, mostly on a guest and because of one thing in it. What else the
    // method does is then missing there: a sound, a picture, a number, a sign. The souls that an enemy drops were on every screen, but only on
    // the host's did the ghost show that it had noticed them (LootManager.DropSoul). So each such method has a line in coverage/skipped.tsv that
    // says why nothing is missing. Those that show nothing and change nothing, as far as this can read them, need none.
    //   method <TAB> prefix <TAB> kind <TAB> File.cs: why        or File.cs: Debug only: why (Builds.cs)
    // A new prefix, or one more method for an old one, needs its line; a line for which there is no such patch any more has to go.
    internal static class Skipped
    {
        private const string Table = "skipped.tsv";
        private static readonly string[] Kinds = { "later", "replaced", "host", "own", "nobody" };

        internal sealed class One
        {
            public string Method = "", By = "", Shows = "";
        }

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string dll, string managed, bool tests)
        {
            string? root = Path.GetDirectoryName(Path.GetFullPath(dll));
            while (root != null && !Directory.Exists(Path.Combine(root, "coverage"))) root = Path.GetDirectoryName(root);
            if (root == null) return new List<string> { "no folder named coverage above " + dll };
            string table = Path.Combine(Path.Combine(root, "coverage"), Table);
            if (!File.Exists(table)) return new List<string> { table + " is missing" };
            string code = Path.Combine(root, "WolMultiplayer");
            return Compare(File.ReadAllLines(table), Of(patched, managed), file => Directory.GetFiles(code, file, SearchOption.AllDirectories).Length > 0, tests);
        }

        internal static List<string> Compare(string[] lines, List<One> skipped, Func<string, bool> isThere, bool tests)
        {
            var faults = new List<string>();
            var answered = new HashSet<string>();
            foreach (string line in lines)
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] part = line.Split('\t');
                int colon = part.Length == 4 ? part[3].IndexOf(".cs: ", StringComparison.Ordinal) : -1;
                if (colon <= 0 || !Kinds.Contains(part[2]) || part[3].Length < colon + 10)
                {
                    faults.Add($"{Table}: not a line of method, prefix, kind and \"File.cs: why\": {line}");
                    continue;
                }
                if (!isThere(part[3].Substring(0, colon + 3))) faults.Add($"{Table}: {part[0]}: there is no {part[3].Substring(0, colon + 3)}");
                bool twice = !answered.Add(part[0] + "\t" + part[1]);
                if (twice) faults.Add($"{Table}: {part[0]} by {part[1]} is there twice");
                bool skips = skipped.Any(s => s.Method == part[0] && s.By == part[1]);
                if (Builds.OfPlayers(part[3].Substring(colon + 5), tests, skips) is string fault)
                {
                    if (fault != "") faults.Add($"{Table}: {part[0]} by {part[1]} {fault}");
                }
                else if (!skips && !twice) faults.Add($"{Table}: {part[1]} does not skip {part[0]} any more: take the line out");
            }
            foreach (var one in skipped)
                if (one.Shows.Length > 0 && !answered.Contains(one.Method + "\t" + one.By))
                    faults.Add($"{one.By} can skip {one.Method}, and coverage/{Table} does not say what becomes of what it does: {one.Shows}");
            return faults;
        }

        private static List<One> Of(IEnumerable<MethodBase> patched, string managed)
        {
            var all = new List<One>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).Assembly;
            {
                var byToken = game.MainModule.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.MetadataToken.ToInt32());
                foreach (var one in patched.OrderBy(m => m.DeclaringType.FullName + "::" + m.Name, StringComparer.Ordinal))
                {
                    if (one.Module.Name != game.MainModule.Name) continue;
                    var by = Harmony.GetPatchInfo(one).Prefixes.Select(p => p.PatchMethod).Where(m => m.ReturnType == typeof(bool))
                        .Select(m => m.DeclaringType.Name + "." + m.Name).Distinct().ToList();
                    if (by.Count == 0) continue;
                    var body = byToken[one.MetadataToken];
                    var shows = new List<string>();
                    Shows(body, body.DeclaringType, 0, new HashSet<MethodDefinition>(), shows);
                    foreach (string prefix in by)
                    {
                        // Two of the same name and prefix share a line.
                        var known = all.Find(o => o.Method == body.DeclaringType.FullName + "::" + one.Name && o.By == prefix);
                        if (known == null) all.Add(known = new One { Method = body.DeclaringType.FullName + "::" + one.Name, By = prefix });
                        if (known.Shows.Length == 0) known.Shows = string.Join("; ", shows.Distinct().Take(8).Select(s => s.Replace('\n', ' ')).ToArray());
                    }
                }
            }
            return all;
        }

        /// <summary>null: it notices each of these. Else the one that it let pass.</summary>
        internal static string? FindsFaults()
        {
            var skipped = new List<One> { new One { Method = "A::B", By = "P.Q", Shows = "=x" }, new One { Method = "A::Silent", By = "P.Q" } };
            const string right = "A::B\tP.Q\thost\tP.cs: the host says it";
            int Of(params string[] lines) => Compare(lines, skipped, file => file == "P.cs", true).Count;
            int InRelease(params string[] lines) => Compare(lines, skipped, file => file == "P.cs", false).Count;
            if (Of("# text", "", right) != 0) return "that a line is right";
            if (Of() != 1) return "a skipped method without a line";
            if (Of(right.Replace("P.Q", "P.R")) != 2) return "a line of another prefix";
            if (Of(right, right.Replace("A::B", "A::Gone")) != 1) return "a line that nothing needs";
            if (Of(right, right) != 1) return "a line that is there twice";
            if (Of(right.Replace("P.cs", "Q.cs")) != 1) return "a file that is not there";
            if (Of(right.Replace("host\t", "perhaps\t")) != 2) return "a kind that is none";
            string marked = right.Replace("P.cs: ", "P.cs: Debug only: "), gone = marked.Replace("A::B", "A::Gone");
            if (Of(marked) != 0 || Of(right, gone) != 1) return "that a test build must have what is marked \"Debug only\"";
            if (InRelease(right, gone) != 0) return "that a Release build needs nothing that is marked \"Debug only\"";
            if (InRelease(marked) != 1) return "that a Release build has what is marked \"Debug only\"";
            if (InRelease(right, right.Replace("A::B", "A::Gone")) != 1) return "a line that nothing needs in a Release build";
            return null;
        }

        // What it does that somebody could see or hear, or that changes something, as "Type::Method(text)" and "=field". Methods of its own type
        // are read too, two levels deep, and what a coroutine does.
        private static readonly string[] Silent = { "Mathf::", "Vector2::", "Vector3::", "Object::op_", "String::", "List`1", "Dictionary`2", "Component::get_", "GameObject::get_", "Transform::get_", "Debug::", "Random::", "Time::",
            "Component::GetComponent", "GameObject::GetComponent", "Enumerator", "Array::", "Nullable`1", "Boolean::", "Int32::", "Single::", "Math::", "Quaternion::", "Collider2D::get_", "Physics2D::", "Stopwatch::", "Object::Equals", "Object::GetHashCode", "Object::ToString", "IDisposable::", "Behaviour::get_", "Bounds::", "Rigidbody2D::get_", "IEnumerator::", "Renderer::get_", "Sprite::get_", "NotSupportedException", "WaitFor", "Color::", "FSM::get_", "Animator::get_" };

        private static void Shows(MethodDefinition of, TypeDefinition type, int depth, HashSet<MethodDefinition> seen, List<string> to)
        {
            if (!seen.Add(of) || !of.HasBody) return;
            string text = "";
            foreach (var line in of.Body.Instructions)
            {
                if (line.OpCode.Code == Code.Ldstr) { text = (string)line.Operand; continue; }
                if (line.OpCode.Code == Code.Stfld || line.OpCode.Code == Code.Stsfld)
                {
                    var field = (FieldReference)line.Operand;
                    if (!field.DeclaringType.Name.Contains("__Iterator")) to.Add("=" + (field.DeclaringType.Name == type.Name ? "" : field.DeclaringType.Name + ".") + field.Name);
                    continue;
                }
                if (line.OpCode.Code != Code.Call && line.OpCode.Code != Code.Callvirt && line.OpCode.Code != Code.Newobj) continue;
                var called = (MethodReference)line.Operand;
                if (called is GenericInstanceMethod generic) called = generic.ElementMethod;
                var own = called as MethodDefinition;
                string name = called.DeclaringType.Name + "::" + called.Name;
                if (own != null && called.DeclaringType.Name.Contains("__Iterator"))
                {
                    foreach (var next in own.DeclaringType.Methods.Where(m => m.Name == "MoveNext")) Shows(next, type, depth, seen, to);
                    continue;
                }
                if (own != null && depth < 2 && (own.DeclaringType == type || type.DeclaringType == own.DeclaringType) && own != of) { Shows(own, type, depth + 1, seen, to); continue; }
                if (Silent.Any(name.Contains) || called.Name.StartsWith("get_", StringComparison.Ordinal) || called.Name == ".ctor") { continue; }
                to.Add(name + (text.Length > 0 ? "(" + text + ")" : ""));
                text = "";
            }
        }
    }
}
