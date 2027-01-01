// PatchGuard.cs, and a mistake that neither the compiler nor Harmony reports
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class PatchGuardTests
    {
        private static class Round
        {
            internal static void Begins(object __instance, out bool __state) => __state = true;
            internal static void Counts(out int __state) => __state = 4;
            internal static void Looks(object __instance) { }

            internal static class Slots
            {
                internal static void Counts(out int __state) => __state = 4;
            }
        }

        private static MethodInfo Of(System.Type type, string name) =>
            type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;

        [Test]
        private static void TwoStatesOfOneClassOnOneMethodAreFound()
        {
            MethodInfo begins = Of(typeof(Round), "Begins"), counts = Of(typeof(Round), "Counts");
            T.Equal("Round", string.Join(",", PatchGuard.SharedStates(new[] { begins, counts })), "one overwrites the other");
            T.Equal("Round", string.Join(",", PatchGuard.SharedStates(new[] { begins, counts, counts })), "named once");
        }

        [Test]
        private static void StatesOfDifferentClassesAreFine()
        {
            MethodInfo begins = Of(typeof(Round), "Begins");
            var fine = new[] { begins, Of(typeof(Round), "Looks"), Of(typeof(Round.Slots), "Counts") };
            T.Equal(0, PatchGuard.SharedStates(fine).Count, "a class inside another counts for itself");
            T.Equal(0, PatchGuard.SharedStates(new MethodInfo[0]).Count, "no prefix");
        }

        // A patch that sets __result, an argument or a field of the game without "ref" changes only its own copy. A guest
        // that had read a boss's speech first did not wait for the host because of that.
        [Test]
        private static void WhatAPatchSetsReachesTheGame()
        {
            const string wrong = "static void After(bool __result) { if (x) { y(); } __result = false; }";
            T.Equal("After __result", string.Join(",", Lost(wrong)), "without ref");
            T.Equal("Before __1", string.Join(",", Lost("static void Before(int __0, int __1) => __1 = __0;")), "in one line");
            T.Equal(0, Lost(wrong.Replace("(bool", "(ref bool")).Count(), "with ref");
            T.Equal(0, Lost("static bool Read(int __0, bool __result) { return __0 == 1 || __result != (__0 <= 2); }").Count(), "only read");

            var files = OfTheMod();
            if (files == null) return;
            T.Check(files.Any(f => File.ReadAllText(f).Contains("ref bool __result")), "the patches are found");
            T.Equal("", string.Join("; ", files.SelectMany(f => Lost(File.ReadAllText(f)).Select(l => Path.GetFileName(f) + ": " + l))), "set, but lost");
        }

        internal static List<string>? OfTheMod()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return null; }
            string mod = Path.Combine(root, "WolMultiplayer");
            return Directory.GetFiles(mod, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.StartsWith(Path.Combine(mod, "obj")) && !f.StartsWith(Path.Combine(mod, "bin"))).ToList();
        }

        // A method of the mod that is looked up by its name alone must be there once. Of two, Harmony takes neither: the whole feature was
        // missing in the game (BossAimPlaces, attack-meets 2026-12-27_23-25-34).
        [Test]
        private static void AMethodLookedUpByItsNameIsThereOnce()
        {
            const string two = "class Aims { static void Patch() { var m = AccessTools.Method(typeof(Aims), nameof(PlaceOf)); }\n"
                + "static int PlaceOf(int a) => PlaceOf(a, 0);\n static int PlaceOf(int a, int b) { return a; } }";
            string Found(string code) => string.Join(",", NotOnce(new[] { code }));
            T.Equal("Aims.PlaceOf: 2", Found(two), "two of that name");
            T.Equal("Aims.PlaceOf: 2", Found(two.Replace("AccessTools.Method", "new HarmonyMethod")), "as a patch");
            T.Equal("Aims.PlaceOf: 2", Found(two.Replace("nameof(PlaceOf)", "\"PlaceOf\"")), "as text");
            T.Equal("Aims.PlaceOf: 2", Found(two.Replace("var m = AccessTools.Method(typeof(Aims), nameof(PlaceOf));",
                "HarmonyMethod Own(string name) => new HarmonyMethod(typeof(Aims), name); Use(Own(nameof(PlaceOf)));")), "through a helper");
            T.Equal("Aims.Gone: 0", Found(two.Replace("nameof(PlaceOf)", "\"Gone\"")), "none of that name");
            T.Equal("", Found(two.Replace("nameof(PlaceOf))", "nameof(PlaceOf), new[] { typeof(int) })")), "its parameters are named");
            T.Equal("", Found(two.Replace("typeof(Aims)", "typeof(Player)")), "a class of the game");
            T.Equal("", string.Join(",", NotOnce(new[] { "class Bar { struct Aims { } }", "class Other { object m = AccessTools.Method(typeof(Aims), \"Go\"); }" })), "the game's, with a namesake inside another class");
            T.Equal("Bar.Aims.Go: 0", Found("class Bar { struct Aims { } object m = AccessTools.Method(typeof(Aims), \"Go\"); }"), "that one itself");
            T.Equal("", Found(two.Replace("static int PlaceOf(int a) =>", "// static int PlaceOf(int a) =>")), "one, and a comment");

            var files = OfTheMod();
            if (files == null) return;
            var codes = files.Select(File.ReadAllText).ToList();
            T.Check(codes.Sum(c => LookUps(c).Count()) > 500, "the names are found");
            T.Equal("", string.Join("; ", NotOnce(codes)), "looked up by name, but not there once");
        }

        private const string Name = @"(?:nameof\((?:\w+\.)*(\w+)\)|""(\w+)"")";
        private static readonly Regex LookUp = new Regex(@"(?:\bAccessTools\.(?:Declared)?Method|\bnew HarmonyMethod)\(\s*typeof\(([\w.]+)\),\s*" + Name + @"\s*\)");
        // HarmonyMethod Own(string name) => new HarmonyMethod(typeof(X), name)
        private static readonly Regex Helper = new Regex(@"\bHarmonyMethod (\w+)\(string (\w+)\)\s*=>\s*new HarmonyMethod\(typeof\(([\w.]+)\),\s*\2\)");
        private static readonly Regex Class = new Regex(@"\b(?:class|struct) (\w+)[^{;]*\{");
        private static readonly Regex Declared = new Regex(@"(?<=[\w>\])?] )(\w+)(?:<[\w, ]+>)?\([^;{}]*?\)\s*(?:where [^{;]*)?(?=\{|=>)");
        private static readonly Regex NoCode = new Regex(@"//[^\n]*|/\*.*?\*/|@""(?:[^""]|"""")*""|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])+'", RegexOptions.Singleline);

        private static IEnumerable<KeyValuePair<string, string>> LookUps(string code)
        {
            string Named(Match m, int group) => m.Groups[group].Value + m.Groups[group + 1].Value;
            foreach (Match m in LookUp.Matches(code)) yield return new KeyValuePair<string, string>(m.Groups[1].Value, Named(m, 2));
            foreach (Match helper in Helper.Matches(code))
                foreach (Match m in Regex.Matches(code, @"(?<![\w.])" + helper.Groups[1].Value + @"\(" + Name + @"\)"))
                    yield return new KeyValuePair<string, string>(helper.Groups[3].Value, Named(m, 1));
        }

        private static IEnumerable<string> NotOnce(IEnumerable<string> codes)
        {
            var all = codes.ToList();
            var methods = new Dictionary<string, List<string>>(); // by class, one inside another as Outer.Inner
            var ofFile = all.Select(code => ClassesOf(NoCode.Replace(code, " ")).ToList()).ToList();
            foreach (var type in ofFile.SelectMany(c => c))
            {
                if (!methods.TryGetValue(type.Key, out var its)) methods[type.Key] = its = new List<string>();
                its.AddRange(Declared.Matches(type.Value).Cast<Match>().Select(m => m.Groups[1].Value));
            }
            for (int i = 0; i < all.Count; i++)
                foreach (var look in LookUps(all[i]).Distinct())
                {
                    // Only its own file means a class inside another by the short name: elsewhere Item is the game's.
                    string? type = methods.ContainsKey(look.Key) ? look.Key : ofFile[i].Select(c => c.Key).FirstOrDefault(c => c.EndsWith("." + look.Key));
                    if (type == null) continue;
                    int count = methods[type].Count(m => m == look.Value);
                    if (count != 1) yield return $"{type}.{look.Value}: {count}";
                }
        }

        private static IEnumerable<KeyValuePair<string, string>> ClassesOf(string code)
        {
            var around = new Stack<KeyValuePair<string, int>>(); // with the place where it ends
            foreach (Match type in Class.Matches(code))
            {
                int begin = type.Index + type.Length, end = begin;
                for (int depth = 1; depth > 0 && end < code.Length; end++) depth += code[end] == '{' ? 1 : code[end] == '}' ? -1 : 0;
                while (around.Count > 0 && around.Peek().Value <= begin) around.Pop();
                string name = (around.Count > 0 ? around.Peek().Key + "." : "") + type.Groups[1].Value;
                around.Push(new KeyValuePair<string, int>(name, end));
                yield return new KeyValuePair<string, string>(name, OwnLevel(code, begin));
            }
        }

        // What stands in a class itself, without the bodies in it.
        private static string OwnLevel(string code, int begin)
        {
            var own = new System.Text.StringBuilder();
            for (int depth = 1, i = begin; i < code.Length; i++)
            {
                if (code[i] == '}' && --depth == 0) break;
                if (depth == 1 || depth == 2 && code[i] == '{') own.Append(code[i]);
                if (code[i] == '{') depth++;
            }
            return own.ToString();
        }

        private static readonly Regex Method = new Regex(@"\bstatic [\w<>\[\]?.,]+ (\w+)\(([^()]*)\)\s*(\{|=>)");
        private static readonly Regex ByValue = new Regex(@"^\s*(?!\s|ref |out )[^=]*\s(__result|__\d+|___\w+)\s*$");

        private static IEnumerable<string> Lost(string code)
        {
            foreach (Match method in Method.Matches(code))
            {
                int begin = method.Index + method.Length, end = begin;
                if (method.Groups[3].Value == "=>") end = code.IndexOf(';', begin);
                else for (int depth = 1; depth > 0 && end < code.Length; end++) depth += code[end] == '{' ? 1 : code[end] == '}' ? -1 : 0;
                string body = code.Substring(begin, end - begin);
                foreach (string parameter in method.Groups[2].Value.Split(','))
                {
                    Match name = ByValue.Match(parameter);
                    if (name.Success && Regex.IsMatch(body, @"(?<![\w.])" + name.Groups[1].Value + @"\s*([-+*/|&^]|\?\?)?=(?![=>])"))
                        yield return method.Groups[1].Value + " " + name.Groups[1].Value;
                }
            }
        }
    }
}
