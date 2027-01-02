using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The mod is compiled against a game whose private parts count as public (WolMultiplayer.csproj, Publicize), so it can name them and needs no reflection for that. This looks through the
    // finished mod, not its source, for each place that still reads, writes or calls something by reflection, or by its name as the engine does, and follows from where the field or method
    // comes that is used there (Flow.cs). What ends in a patch or in an instruction that a transpiler looks for is right by itself: Harmony takes nothing else. Every other place is a line of
    // coverage/reflected.tsv with the reason; one without a line is a fault, and so is a line without its place.
    //   Followed: locals, fields, arguments, results, lists, lambdas and steps of the mod. Where a type or a name is known only as the mod runs, the line says "any", and its reason is for a person to read.
    //   Not seen: a list that is handed on inside an object of another kind, and what Harmony gives a patch as ___name, which it compiles itself and checks (Fits.cs).
    // What a test reads of the mod's own private parts is counted and needs no line: the publicizer is for the game.
    // A name that stands as text beside its type, where nameof could say it, is a fault as well. The finished mod does not tell the two apart, so its line in the source is looked up (WolMultiplayer.pdb).
    internal static class Reflected
    {
        private const string List = "reflected.tsv", Any = "any", OfTests = "WolMultiplayer.AutoTest";

        // How a line can say why a place stays: the class, and whether it may be about parts that the source could name.
        private static readonly Dictionary<string, bool> Classes = new Dictionary<string, bool>
        {
            { "runtime", false }, // the type, or which of its fields, is known only as the mod runs
            { "step", false },    // made by the compiler for a step (coroutine): C# has no name for it
            { "library", false }, // private in another library than the game's, which is not publicized
            { "readonly", true }, // a field that is set once: C# writes none of those
            { "engine", true },   // the engine itself calls it by its name
            { "patch", true },    // goes to Harmony in a way that is not followed here
            { "check", true },    // reflection is the other opinion of a check
            { "worse", true },    // possible, but worse: the reason says why
        };

        internal static List<string> Faults(string dll, string managed)
        {
            var faults = new List<string>();
            string path = Path.Combine("coverage", List);
            if (!File.Exists(path)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + path };
            var mod = Opened.Of(dll);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            bool forTests = Builds.IsForTests(mod);
            var found = Read(mod, new[] { game, mod }, mod.GetTypes());
            int own = 0;
            foreach (var row in found.Rows.Values.Where(row => row.InTests && !row.Open && row.Members.All(one => one.EndsWith("?own", StringComparison.Ordinal))).ToList())
            {
                own++;
                found.Rows.Remove(row.Where + "\t" + row.What);
            }
            var number = Classes.Keys.ToDictionary(one => one, one => 0);
            var named = new HashSet<string>();
            foreach (string line in File.ReadAllLines(path))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var words = line.Split('\t');
                if (words.Length != 4 || words[3].Trim().Length < 10) { faults.Add($"coverage/{List}: no method, part, class and reason, with tabs between them: {line}"); continue; }
                string key = words[0] + "\t" + words[1];
                if (!named.Add(key)) { faults.Add($"coverage/{List}: {words[0]} with {words[1]} stands there twice"); continue; }
                bool there = found.Rows.TryGetValue(key, out var row);
                if (Builds.OfPlayers(words[3], forTests, there) is string answer)
                {
                    if (answer != "") faults.Add($"coverage/{List}: {words[0]} {answer}");
                    continue;
                }
                if (!Classes.TryGetValue(words[2], out bool nameable)) { faults.Add($"coverage/{List}: {words[0]}: \"{words[2]}\" is no class, only {string.Join(", ", Classes.Keys.ToArray())}"); continue; }
                if (!there) { faults.Add($"coverage/{List}: {words[0]} uses no reflection for {words[1]} any more: take the line out{Near(found, words[0])}"); continue; }
                number[words[2]]++;
                if (!nameable && !row.Open && row.Members.All(one => one.IndexOf('?') < 0))
                    faults.Add($"coverage/{List}: {words[0]} is \"{words[2]}\", but the source can name {words[1]}: use it directly");
                if (words[2] == "readonly" && !row.Members.All(one => IsSetOnce(one, game))) faults.Add($"coverage/{List}: {words[0]}: {words[1]} is not readonly, so the source can write it");
            }
            foreach (var row in found.Rows.Values.Where(row => !named.Contains(row.Where + "\t" + row.What)).OrderBy(row => row.Where, StringComparer.Ordinal))
                faults.Add($"{row.Where} uses reflection ({string.Join(", ", row.By.OrderBy(one => one, StringComparer.Ordinal).ToArray())}) for {row.What}: the game's private parts can be named like public ones (docs/BUILDING.md), "
                    + $"so do that; where it cannot be done, or is worse, a line in coverage/{List} says why");
            int texts = 0;
            try { texts = TextFaults(mod, game, dll, found, faults); }
            catch (IOException e) { faults.Add($"the lines of the source cannot be looked up, so no name that stands as text is found: {e.Message}"); }

            Console.WriteLine($"reflection: {found.Lookups} times a part is looked up, {found.ForHarmony} of them for Harmony; {found.Uses} times one is used; {found.Rows.Count} places stand in coverage/{List} ("
                + string.Join(", ", number.Select(one => $"{one.Value} {one.Key}").ToArray()) + $"), {own} more are tests that read the mod's own; {texts} names looked up in the source");
            // Half of what there was on 2 January 2027: fewer, and this has gone blind.
            if (found.ForHarmony < (forTests ? 1000 : 580) || found.Uses < (forTests ? 150 : 80) || texts < (forTests ? 1000 : 580))
                faults.Add($"tools/PatchCheck/Reflected.cs sees almost nothing: {found.ForHarmony} parts for Harmony, {found.Uses} uses, {texts} names");
            return faults;
        }

        private static string Near(Result found, string where)
        {
            var others = found.Rows.Values.Where(row => row.Where == where).Select(row => row.What).ToArray();
            return others.Length == 0 ? "" : ", or is it now: " + string.Join("; ", others);
        }

        private static bool IsSetOnce(string member, ModuleDefinition game)
        {
            int dot = member.LastIndexOf('.');
            return dot > 0 && Nested(member.Substring(0, dot), new[] { game })?.Fields.FirstOrDefault(one => one.Name == member.Substring(dot + 1)) is { IsInitOnly: true };
        }

        // -- Names as text ---------------------------------------------------------------------------

        private static readonly Regex InAttribute = new Regex(@"\[Harmony\w*\(typeof\(([\w.]+)\), ""(\w+)""");

        private static int TextFaults(ModuleDefinition mod, ModuleDefinition game, string dll, Result found, List<string> faults)
        {
            var files = new Dictionary<string, string[]>();
            var said = new HashSet<string>(); // a table is one statement over many lines
            int looked = 0;
            using (var pdb = File.OpenRead(Path.ChangeExtension(dll, ".pdb")))
            using (var reader = new PortablePdbReaderProvider().GetSymbolReader(mod, pdb))
            {
                var points = new Dictionary<MethodDefinition, List<SequencePoint>>();
                string[] Lines(string file) => files.TryGetValue(file, out var lines) ? lines : files[file] = File.ReadAllLines(Here(file));
                foreach (var method in mod.GetTypes().SelectMany(type => type.Methods).Where(one => one.HasBody))
                    if (reader.Read(method) is { } known) { points[method] = known.SequencePoints.Where(one => !one.IsHidden).ToList(); foreach (var one in points[method]) Lines(one.Document.Url); }
                foreach (var pair in found.Texts)
                {
                    if (!points.TryGetValue(pair.Value.In, out var all) || all.LastOrDefault(one => one.Offset <= pair.Key.Offset) is not { } at) continue;
                    looked++;
                    string name = (string)pair.Key.Operand;
                    var lines = Lines(at.Document.Url);
                    for (int i = at.StartLine; i <= at.EndLine && i <= lines.Length; i++)
                        if (IsText(lines[i - 1], name)) said.Add(AsText(at.Document.Url, i, name, string.Join(") or nameof(", pair.Value.Members.Keys.Take(pair.Value.Members.Count > 4 && !Everything ? 3 : 999).ToArray())));
                }
            }
            faults.AddRange(said);
            foreach (var file in files)
                for (int i = 0; i < file.Value.Length; i++)
                    foreach (Match match in InAttribute.Matches(file.Value[i]))
                        if (game.GetType(match.Groups[1].Value.Replace('.', '/')) is { } type && Way(type, match.Groups[2].Value, new[] { game }) == "")
                            faults.Add(AsText(file.Key, i + 1, match.Groups[2].Value, match.Groups[1].Value + "." + match.Groups[2].Value));
            return looked;
        }

        /// <summary>The source file of this folder. The .pdb names the one that the mod was built from, and that can be another folder: a hand-in checks a build that was made in a folder
        /// which is gone by then (2 January 2027, 18:12), and while that one is still there its lines are not the ones of this.</summary>
        private static string Here(string built)
        {
            const string Mod = "/WolMultiplayer/";
            string path = built.Replace('\\', '/');
            int at = path.LastIndexOf(Mod, StringComparison.OrdinalIgnoreCase);
            return at < 0 ? built : path.Substring(at + 1);
        }

        private static string AsText(string file, int line, string name, string member) => $"{Path.GetFileName(file)}, line {line}: \"{name}\" stands there as text: write nameof({member}), which the compiler checks";

        internal static bool Everything; // every class that is meant, not only three

        private static readonly Regex Comment = new Regex(@"//.*$");
        private static bool IsText(string line, string name) => Comment.Replace(line, "").Contains("\"" + name + "\"");

        // -- Self-test ------------------------------------------------------------------------------

        /// <summary>Whether it sees what it is for, in samples that are compiled into this program. null = yes.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Reflected).Assembly.Location);
            var all = Read(own, new[] { own }, own.GetTypes().Where(type => type.DeclaringType?.Name == nameof(ReflectedSamples) || type.DeclaringType?.DeclaringType?.Name == nameof(ReflectedSamples) || type.Name == nameof(ReflectedSamples)));
            var found = new HashSet<string>(all.Rows.Values.Select(row => (row.Where + " " + row.What).Replace(nameof(ReflectedSamples) + ".", "")));
            foreach (string wanted in ReflectedSamples.Found)
                if (!found.Remove(wanted)) return $"the sample \"{wanted}\" is not found, only {string.Join("; ", found.ToArray())}";
            return found.Count > 0 ? $"found although it is right: {string.Join("; ", found.ToArray())}"
                : all.ForHarmony != ReflectedSamples.ForHarmony ? $"{all.ForHarmony} samples go to Harmony, not {ReflectedSamples.ForHarmony}"
                : !IsText("h.Patch(Method(typeof(A), \"B\")", "B") || IsText("h.Patch(Method(typeof(A), nameof(A.B))); // \"B\"", "B") ? "Reflected.cs does not tell a name as text from nameof"
                : Here(@"C:\gone\WolMultiplayer\Network\A.cs") != "WolMultiplayer/Network/A.cs" ? "the source of a mod that was built in another folder" : null;
        }

        internal static bool IsPart(TypeReference type) => type.Namespace == "System.Reflection" && type.Name is "MemberInfo" or "MethodBase" or "MethodInfo" or "ConstructorInfo" or "FieldInfo" or "PropertyInfo" or "EventInfo";

        private static readonly HashSet<string> OfAccessTools = new HashSet<string>
        {
            "Field", "DeclaredField", "Property", "DeclaredProperty", "PropertyGetter", "PropertySetter", "DeclaredPropertyGetter", "DeclaredPropertySetter", "Method", "DeclaredMethod", "Constructor", "DeclaredConstructor",
            "Inner", "FirstInner", "FirstMethod", "FirstConstructor", "FirstProperty", "TypeByName", "GetDeclaredMethods", "GetDeclaredFields", "GetDeclaredProperties", "GetDeclaredConstructors", "FindIncludingBaseTypes", "EnumeratorMoveNext",
            "GetMethodNames", "GetFieldNames", "GetPropertyNames",
        };
        private static readonly HashSet<string> OfType = new HashSet<string>
        {
            "GetField", "GetFields", "GetMethod", "GetMethods", "GetProperty", "GetProperties", "GetMember", "GetMembers", "GetConstructor", "GetConstructors", "GetNestedType", "GetNestedTypes", "GetEvent", "GetEvents", "GetInterfaceMap", "FindMembers",
        };

        /// <summary>Finds a part of a type, by its name or all of them.</summary>
        internal static bool IsLookup(MethodReference called) => called.DeclaringType.Name switch
        {
            "AccessTools" => OfAccessTools.Contains(called.Name),
            "Type" => OfType.Contains(called.Name) || called.Name == "GetType" && called.Parameters.Count > 0,
            "Assembly" => called.Name == "GetType" && called.Parameters.Count > 0,
            "FieldInfo" => called.Name == "GetFieldFromHandle",
            "MethodBase" => called.Name is "GetMethodFromHandle" or "GetCurrentMethod",
            _ => false,
        };

        /// <summary>Reads, writes, calls or makes something by reflection.</summary>
        internal static bool IsUse(MethodReference called)
        {
            string name = called.Name;
            switch (called.DeclaringType.Name)
            {
                case "FieldInfo": return name is "GetValue" or "SetValue" or "SetValueDirect" or "GetValueDirect" or "GetRawConstantValue";
                case "PropertyInfo": return name is "GetValue" or "SetValue";
                case "MethodBase": case "MethodInfo": case "ConstructorInfo": return name is "Invoke" or "CreateDelegate";
                case "AccessTools": return name is "FieldRefAccess" or "StaticFieldRefAccess" or "StructFieldRefAccess" or "MethodDelegate" or "CreateInstance" or "HarmonyDelegate";
                case "Traverse": case "Traverse`1": return name is "Field" or "Property" or "Method" or "Type" or "Fields" or "Properties" or "IterateFields" or "IterateProperties";
                case "MethodInvoker": case "FastAccess": return !name.StartsWith(".", StringComparison.Ordinal);
                case "Type": return name == "InvokeMember";
                case "Delegate": return name == "CreateDelegate";
                case "Activator": return name == "CreateInstance" && called.Parameters.Count > 0;
                case "FormatterServices": return name == "GetUninitializedObject";
                // the engine's own way to call something by its name
                case "Component": case "GameObject": return name is "SendMessage" or "BroadcastMessage" or "SendMessageUpwards";
                case "MonoBehaviour": return name is "Invoke" or "InvokeRepeating" || name is "StartCoroutine" && called.Parameters[0].ParameterType.Name == "String";
            }
            return false;
        }

        private static bool IsForHarmony(MethodReference called)
        {
            string type = called.DeclaringType.Name;
            return called.DeclaringType.Namespace == "HarmonyLib" && type is "Harmony" or "HarmonyMethod" or "CodeInstruction" or "CodeMatch" or "CodeMatcher" or "PatchProcessor" or "Transpilers" or "PatchManager" or "PatchProcessor" or "CodeInstructionExtensions" or "PatchClassProcessor"
                || called.DeclaringType.Namespace.StartsWith("MonoMod", StringComparison.Ordinal) || type == "ILGenerator";
        }

        internal sealed class Found
        {
            public string Where = "", What = "";  // the method of the mod; the members, or "any"
            public readonly HashSet<string> Members = new HashSet<string>(), By = new HashSet<string>();
            public bool InTests;
            public bool Open; // some of them are only known at run time
        }

        internal sealed class Result
        {
            public readonly Dictionary<string, Found> Rows = new Dictionary<string, Found>();
            public int Lookups, ForHarmony, ForUses, Uses;
            public readonly Dictionary<Instruction, Text> Texts = new Dictionary<Instruction, Text>(); // names that nameof could say: where each is loaded
        }

        internal sealed class Text
        {
            public MethodDefinition In = null!;
            public readonly SortedList<string, bool> Members = new SortedList<string, bool>(StringComparer.Ordinal); // of several classes, if the name stands in a list for several
        }

        internal static Result Read(ModuleDefinition mod, ModuleDefinition[] games, IEnumerable<TypeDefinition> types)
        {
            var result = new Result();
            var flow = new Flow(types);
            var compared = new HashSet<Flow.Node>(Flow.Reach(flow.All.Where(one => one.Made?.Operand is FieldReference { Name: "operand" }), false));
            var toHarmony = new HashSet<Flow.Node>(Flow.Reach(flow.All.Where(one => one.Name is "TargetMethod()" or "TargetMethods()" || one.Uses.Any(use => EndsInHarmony(flow, use, compared))), true));
            var toUse = new HashSet<Flow.Node>(Flow.Reach(flow.All.Where(one => one.Uses.Any(use => use.Step.Operand is MethodReference to && (IsUse(to) || IsLookup(to)))), true));
            foreach (var pair in flow.Inputs)
            {
                if (!(pair.Key.Operand is MethodReference called) || pair.Key.OpCode.FlowControl != FlowControl.Call) continue;
                bool looksUp = IsLookup(called), uses = IsUse(called);
                if (!looksUp && !uses) continue;
                var method = Owner(flow, pair.Key);
                if (method == null) continue;
                if (looksUp)
                {
                    result.Lookups++;
                    if (flow.Value(pair.Key) is { } made)
                    {
                        var members = MembersOf(flow, pair.Key, called, games, result, out bool some);
                        if (toHarmony.Contains(made)) result.ForHarmony++;
                        else if (toUse.Contains(made)) result.ForUses++;
                        else Add(result, method, called, members, some);
                    }
                }
                else
                {
                    result.Uses++;
                    var members = new HashSet<string>();
                    bool some = false;
                    if (pair.Value.Length > 0 && IsNamed(called)) members = MembersOf(flow, pair.Key, called, games, result, out some);
                    else if (pair.Value.Length > 0)
                    {
                        int from = called.DeclaringType.Name == "Delegate" ? pair.Value.Length - 1 : 0;
                        foreach (var origin in Flow.Reach(pair.Value[from], true).Where(one => one.From.Count == 0))
                            if (origin.Made?.OpCode.Code is Code.Ldnull or Code.Newarr or Code.Newobj || !Flow.CanHold(origin)) continue; // a list that is made is empty at first
                            else if (origin.Made?.Operand is MethodReference of && IsLookup(of)) { members.UnionWith(MembersOf(flow, origin.Made, of, games, result, out bool more)); some |= more; }
                            else some = true;
                    }
                    Add(result, method, called, members, some);
                }
            }
            return result;
        }

        private static bool IsNamed(MethodReference called) => called.DeclaringType.Name == "AccessTools" && !called.Parameters.Any(one => IsPart(one.ParameterType)) || called.DeclaringType.Name is "Traverse" or "Traverse`1" or "Type" or "Component" or "GameObject" or "MonoBehaviour";

        private static MethodDefinition? Owner(Flow flow, Instruction step) => flow.Inputs[step].SelectMany(one => one).SelectMany(one => one.Uses).FirstOrDefault(use => use.Step == step)?.In;

        private static bool EndsInHarmony(Flow flow, Flow.Use use, HashSet<Flow.Node> compared)
        {
            if (use.Step.Operand is MethodReference to && IsForHarmony(to)) return true;
            if (use.Step.OpCode.Code == Code.Stfld && use.Step.Operand is FieldReference { Name: "operand" }) return true;
            // compared with what an instruction of the game names
            bool compares = use.Step.OpCode.Code is Code.Ceq or Code.Beq or Code.Beq_S or Code.Bne_Un or Code.Bne_Un_S || use.Step.Operand is MethodReference { Name: "op_Equality" or "op_Inequality" or "Equals" or "Contains" or "ReferenceEquals" };
            return compares && flow.Inputs[use.Step].Where((one, i) => i != use.At).SelectMany(one => one).Any(compared.Contains);
        }

        private static void Add(Result result, MethodDefinition method, MethodReference called, HashSet<string> members, bool open)
        {
            string where = NameOf(method), what = open || members.Count == 0 || members.Count > 6 ? Any : string.Join(" ", members.OrderBy(one => one, StringComparer.Ordinal).ToArray());
            if (!result.Rows.TryGetValue(where + "\t" + what, out var row)) result.Rows[where + "\t" + what] = row = new Found { Where = where, What = what, InTests = Outermost(method.DeclaringType).Namespace.StartsWith(OfTests, StringComparison.Ordinal) };
            row.Members.UnionWith(members);
            row.Open |= open || members.Count == 0;
            row.By.Add(called.DeclaringType.Name + "." + called.Name);
        }

        // Type.name for each type and name that can come in, and that there is.
        private static HashSet<string> MembersOf(Flow flow, Instruction step, MethodReference called, ModuleDefinition[] games, Result result, out bool open)
        {
            var types = new List<TypeReference>();
            var names = new List<Flow.Node>();
            open = false;
            bool typed = false;
            if (called is GenericInstanceMethod filled && filled.GenericArguments.Count == 2) { typed = true; if (filled.GenericArguments[0].IsGenericParameter) open = true; else types.Add(filled.GenericArguments[0]); }
            int shift = flow.Inputs[step].Length - called.Parameters.Count;
            for (int i = 0; i < flow.Inputs[step].Length; i++)
            {
                string kind = i < shift ? called.DeclaringType.FullName : called.Parameters[i - shift].ParameterType.FullName;
                if (kind == "HarmonyLib.Traverse")
                {
                    typed = true;
                    foreach (var create in flow.Inputs[step][i])
                        if (create.Made?.Operand is MethodReference { Name: "Create" } made && flow.Inputs.TryGetValue(create.Made, out var given) && given.Length == 1)
                            foreach (var one in Flow.Reach(given[0], true).Where(one => one.From.Count == 0))
                                if (one.Made?.Operand is TypeReference token) types.Add(token); else if (TypeOf(given[0][0]) is { } known) types.Add(known); else open = true;
                        else open = true;
                    continue;
                }
                if (kind != "System.Type" && kind != "System.String") continue;
                if (kind == "System.Type") { if (typed) continue; typed = true; }
                foreach (var origin in Flow.Reach(flow.Inputs[step][i], true).Where(one => one.From.Count == 0))
                    if (kind == "System.String" && origin.Made?.OpCode.Code == Code.Ldstr) names.Add(origin);
                    else if (kind == "System.Type" && origin.Made?.OpCode.Code == Code.Ldtoken && origin.Made.Operand is TypeReference token) types.Add(token);
                    else if (kind == "System.Type" && origin.Made?.Operand is MethodReference { Name: "Inner" } inner && MembersOf(flow, origin.Made, inner, games, result, out bool more) is { Count: 1 } found && !more
                        && Nested(found.First(), games) is { } there) types.Add(there);
                    else if (origin.Made?.OpCode.Code != Code.Ldnull) open = true;
            }
            var all = new HashSet<string>();
            if (!typed) foreach (var name in names) all.Add((string)name.Made!.Operand);
            foreach (var one in names)
            {
                string name = (string)one.Made!.Operand;
                var ways = types.Select(type => new { type, way = Way(type, name, games) }).Where(pair => pair.way != null).ToList();
                // Of many types with many names not each has each: one that is nowhere known to have it is left out if another has it.
                if (ways.Any(pair => pair.way != NotThere)) ways.RemoveAll(pair => pair.way == NotThere && games.Any(game => game.GetType(pair.type.GetElementType().FullName) != null));
                foreach (var pair in ways) all.Add(Short(pair.type) + "." + name + pair.way);
                foreach (var plain in ways.Where(pair => pair.way == ""))
                {
                    if (!result.Texts.TryGetValue(one.Made, out var text)) result.Texts[one.Made] = text = new Text { In = one.In! };
                    text.Members[Short(plain.type) + "." + name] = true;
                }
            }
            return all;
        }

        private const string NotThere = "?library";

        /// <summary>null = there is no such thing; "" = the source could name it; else why it cannot.</summary>
        private static string? Way(TypeReference type, string name, ModuleDefinition[] games)
        {
            var of = type.GetElementType();
            bool made = name.IndexOfAny(new[] { '<', '$' }) >= 0 || Short(of).IndexOfAny(new[] { '<', '$' }) >= 0;
            if (!(games.Select(game => game.GetType(of.FullName)).FirstOrDefault(one => one != null) is { } known)) return made ? "?made" : NotThere;
            for (var at = known; at != null; at = at.BaseType == null ? null : games.Select(game => game.GetType(at.BaseType.GetElementType().FullName)).FirstOrDefault(one => one != null))
                if (at.Fields.Any(one => one.Name == name) || at.Methods.Any(one => one.Name == name || one.Name == "get_" + name || one.Name == "set_" + name) || at.NestedTypes.Any(one => one.Name == name) || at.Events.Any(one => one.Name == name))
                    return made ? "?made" : known.Module != games[0] ? "?own" : "";
            return known.BaseType != null && known.Scope != null && Above(known, games) ? NotThere : null;
        }

        // Whether it comes from a class of the engine in the end, whose own parts are not in the files that are looked through.
        private static bool Above(TypeDefinition type, ModuleDefinition[] games)
        {
            while (type.BaseType != null && games.Select(game => game.GetType(type.BaseType.GetElementType().FullName)).FirstOrDefault(one => one != null) is { } above) type = above;
            return type.BaseType != null && type.BaseType.FullName != "System.Object";
        }

        private static TypeDefinition? Nested(string name, ModuleDefinition[] games) => games.SelectMany(game => game.GetTypes()).FirstOrDefault(type => Short(type) == name);

        private static TypeReference? TypeOf(Flow.Node node) => node.Made?.Operand switch
        {
            FieldReference field => field.FieldType,
            MethodReference called => called.ReturnType,
            TypeReference type => type,
            _ => null,
        };

        private static TypeDefinition Outermost(TypeDefinition type) => type.DeclaringType == null ? type : Outermost(type.DeclaringType);

        private static string Short(TypeReference type) => (type.DeclaringType == null ? "" : Short(type.DeclaringType) + ".") + type.Name;

        // Class.Method as it stands in the source: a lambda, a step and a local function belong to the method around them, whose numbers change with each build.
        private static string NameOf(MethodDefinition method)
        {
            string name = method.Name;
            var type = method.DeclaringType;
            if (Inside(name) is string outer) name = outer;
            for (; type.DeclaringType != null && type.Name.StartsWith("<", StringComparison.Ordinal); type = type.DeclaringType)
                if (Inside(type.Name) is string around) name = around;
            return type.Name + "." + name;
        }

        private static string? Inside(string name) => name.StartsWith("<", StringComparison.Ordinal) && name.IndexOf('>') is var end && end > 1 ? name.Substring(1, end - 1).TrimStart('<') : null;
    }
}
