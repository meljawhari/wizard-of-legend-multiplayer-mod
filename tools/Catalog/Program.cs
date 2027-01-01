// Writes autotest-runs/catalog/catalog.tsv (kind, id, source): what the game and the mod have. It comes
// from the game's assembly (classes, scene names, stats, options), from the newest "catalog-dump" test
// run (ids that only the running game knows) and from the mod's own source (ModParts.cs). Coverage.cs
// must know every kind, or it fails. The output is derived from game data: never commit it.
//
//   dotnet run --project tools/Catalog [-- --game <game folder>]     (from the repository root)
//   dotnet run --project tools/Catalog -- coverage --since <time> | --look   (see Coverage.cs)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

internal static class Program
{
    private static MetadataReader _md = null!;

    private static int Main(string[] args)
    {
        string root = Directory.GetCurrentDirectory();
        if (!File.Exists(Path.Combine(root, "AGENTS.md")))
            return Error("run this from the repository root");
        if (args.Length > 0 && args[0] == "coverage")
        {
            if (args.Length == 2 && args[1] == "--code") return Coverage.Run(root, null, look: false, onlyCode: true);
            bool look = args.Contains("--look");
            string[] rest = args.Skip(1).Where(a => a != "--look").ToArray();
            if (rest.Length == 2 && rest[0] == "--since") return Coverage.Run(root, rest[1], look);
            return rest.Length == 0 && look ? Coverage.Run(root, null, true)
                : Error("use: coverage --since <date or date_time> [--look], coverage --look for every run, or coverage --code without any");
        }

        string? gameDir = args.Length == 2 && args[0] == "--game" ? args[1] : GameDirFromLocalProps(root);
        if (gameDir == null)
            return Error("no game folder: set GameDir in local.props or pass --game <folder>");
        string assembly = Path.Combine(gameDir, "WizardOfLegend_Data", "Managed", "Assembly-CSharp.dll");
        if (!File.Exists(assembly))
            return Error("not found: " + assembly);

        string runs = Path.Combine(root, "autotest-runs");
        string? runtime = !Directory.Exists(runs) ? null : Directory.GetDirectories(runs, "*catalog-dump*")
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal) // names start with the run's time
            .Select(run => Path.Combine(run, "recordings_host", "catalog-runtime.tsv"))
            .FirstOrDefault(File.Exists);
        var runtimeRows = runtime == null ? new HashSet<(string Kind, string Id, string Source)>()
            : File.ReadAllLines(runtime).Select(line => line.Split('\t')).Where(part => part.Length == 2)
                .Select(part => (part[0], part[1], Coverage.RunningGame)).ToHashSet();

        var rows = new HashSet<(string Kind, string Id, string Source)>();
        using (var pe = new PEReader(File.OpenRead(assembly)))
        {
            _md = pe.GetMetadataReader();
            AddClasses(rows);
            AddSceneNames(pe, rows);
            AddModes(rows);
            AddFields(rows);
            AddRunState(pe, rows);
            AddDice(pe, rows);
            AddMakers(pe, root, rows);
            AddCode(pe, rows);
            AddCues(pe, root, rows);
            AddSounds(pe, rows);
            JoinClasses(pe, rows, runtimeRows);
        }
        rows.UnionWith(runtimeRows);
        ModParts.Add(root, rows);

        string outDir = Path.Combine(runs, "catalog");
        Directory.CreateDirectory(outDir);
        string outFile = Path.Combine(outDir, "catalog.tsv");
        var lines = rows.OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal)
            .Select(r => r.Kind + "\t" + r.Id + "\t" + r.Source);
        File.WriteAllLines(outFile, new[] { "kind\tid\tsource" }.Concat(lines), new UTF8Encoding(false));

        foreach (var kind in rows.GroupBy(r => r.Kind).OrderBy(g => g.Key, StringComparer.Ordinal))
            Console.WriteLine($"{kind.Count(),5}  {kind.Key}");
        Console.WriteLine(runtime != null ? "game ids from " + runtime
            : "NO game ids: run the catalog-dump scenario, then this tool again");
        Console.WriteLine("wrote " + outFile);
        return 0;
    }

    private static int Error(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }

    private static string? GameDirFromLocalProps(string root)
    {
        string props = Path.Combine(root, "local.props");
        return File.Exists(props) ? XDocument.Load(props).Descendants("GameDir").FirstOrDefault()?.Value : null;
    }

    // ---- classes, by base type ----

    private static void AddClasses(HashSet<(string, string, string)> rows)
    {
        foreach (TypeDefinitionHandle handle in _md.TypeDefinitions)
        {
            TypeDefinition type = _md.GetTypeDefinition(handle);
            if ((type.Attributes & TypeAttributes.Abstract) != 0) continue;
            string name = Name(handle);
            var bases = Bases(handle);
            string? kind =
                bases.Contains("Enemy") ? "enemy-class" :
                bases.Contains("Player+SkillState") ? "skill-class" :
                bases.Contains("Item") ? "item-class" :
                bases.Contains("Npc") ? "interaction" :
                bases.Contains("DoTEffect") ? "status" :
                bases.Contains("RunMod") ? "mode" :
                bases.Contains("UnityEngine.MonoBehaviour") && Regex.IsMatch(name, "(UI|Menu|Screen|HUD)$") ? "ui-class" :
                null;
            if (kind == "status") name = _md.GetString(type.Name); // as the recorder names it, also inside another class
            if (kind != null) rows.Add((kind, name, "code"));
        }
    }

    // The kinds of run that the game's history tells apart, and those of versus.
    private static void AddModes(HashSet<(string, string, string)> rows)
    {
        foreach (TypeDefinitionHandle handle in _md.TypeDefinitions)
        {
            string name = Name(handle);
            if (name != "GameMode" && name != "PvpController+PvPMode") continue;
            foreach (FieldDefinitionHandle field in _md.GetTypeDefinition(handle).GetFields())
                if ((_md.GetFieldDefinition(field).Attributes & FieldAttributes.Literal) != 0)
                    rows.Add(("mode", name + "." + _md.GetString(_md.GetFieldDefinition(field).Name), "code"));
        }
    }

    private static readonly string[] StatTypes = { "NumVarStat", "BoolVarStat", "SyncedNumVarStat" };

    // Every number and switch that relics, arcana and effects can change, and every option of the game.
    private static void AddFields(HashSet<(string, string, string)> rows)
    {
        foreach (FieldDefinitionHandle handle in _md.FieldDefinitions)
        {
            FieldDefinition field = _md.GetFieldDefinition(handle);
            string type = Name(field.GetDeclaringType()), name = _md.GetString(field.Name);
            if (type == "GameSettings") rows.Add(("option", name, "code"));
            BlobReader sig = _md.GetBlobReader(field.Signature);
            sig.ReadByte(); // FIELD
            const byte aClass = 0x12;
            if (sig.ReadByte() == aClass && !type.Contains('<') && StatTypes.Contains(Name(sig.ReadTypeHandle()))) rows.Add(("stat", type + "." + name, "code"));
        }
    }

    // The classes of the game that keep the state of a run in static fields: every process has its own.
    private static readonly string[] RunClasses =
    {
        "GameController", "Level", "RunData", "LootManager", "EnemyGlobalStatManager", "EnemyDecorator", "HubEventHandler", "DifficultyNpc",
        "EpicBeardWizardNpc", "JewelerNpc", "HealStoreItem", "ItemStoreItem", "SkillStoreItem", "OutfitStoreItem", "ExitRoomEventHandler",
        "PvpController", "Minimap", "TimeScaleController",
    };

    // Their numbers, switches and texts that the game changes while it runs.
    private static void AddRunState(PEReader pe, HashSet<(string, string, string)> rows)
    {
        foreach (var (method, code, token) in Instructions(pe))
        {
            if (code != OpCodes.Stsfld || _md.GetString(_md.GetMethodDefinition(method).Name) == ".cctor") continue;
            EntityHandle handle = MetadataTokens.EntityHandle(token);
            if (handle.Kind != HandleKind.FieldDefinition) continue;
            FieldDefinition field = _md.GetFieldDefinition((FieldDefinitionHandle)handle);
            if (!RunClasses.Contains(Name(field.GetDeclaringType()))) continue;
            BlobReader sig = _md.GetBlobReader(field.Signature);
            sig.ReadByte(); // FIELD
            if (sig.ReadSignatureTypeCode() is SignatureTypeCode.Boolean or SignatureTypeCode.Int32 or SignatureTypeCode.Single or SignatureTypeCode.String)
                rows.Add(("run-state", MemberName(handle)!, "code"));
        }
    }

    // The methods that ask a random generator, or a helper of the game that does (ListExtension.GetRandomValue ...).
    private static void AddDice(PEReader pe, HashSet<(string, string, string)> rows)
    {
        var inOrder = Instructions(pe).Select(i => (By: MemberName(i.Method)!, To: i.Code.OperandType == OperandType.InlineMethod ? MemberName(MetadataTokens.EntityHandle(i.Token)) ?? "" : "")).ToList();
        var calls = inOrder.Where(c => c.To != "").Distinct().ToList();
        bool Asks(string to) => to.StartsWith("UnityEngine.Random::") || to.StartsWith("System.Random::");
        bool IsHelper(string by) => by.Contains("Extension::") || by.StartsWith("WeightedRandomizer::") || by == "Globals::get_RandBool";
        var helpers = calls.Where(c => Asks(c.To) && IsHelper(c.By)).Select(c => c.By).ToHashSet();
        helpers.UnionWith(calls.Where(c => helpers.Contains(c.To) && IsHelper(c.By)).Select(c => c.By).ToList());
        string Method(string by)
        {
            int cut = by.IndexOf("::");
            return Dice.NameOf(by.Substring(0, cut), by.Substring(cut + 2));
        }
        // A roll that sets a clock right away: so many steps later the length is handed over.
        const int Steps = 14;
        var clocks = new HashSet<string>();
        for (int i = 0; i < inOrder.Count; i++)
            if (inOrder[i].To == "ChaosStopwatch::Begin" && inOrder.Skip(Math.Max(0, i - Steps)).Take(Math.Min(i, Steps)).Any(c => c.By == inOrder[i].By && Asks(c.To)))
                clocks.Add(Method(inOrder[i].By));
        foreach (string id in calls.Where(c => !IsHelper(c.By) && (Asks(c.To) || helpers.Contains(c.To))).Select(c => Method(c.By)).Distinct())
            rows.Add(("dice", id, clocks.Contains(id) ? Dice.Clock : "code"));
    }

    // What a player sees: the effects that the game takes from its store, by the name of their prefab, and the list in coverage/cues.tsv.
    private static void AddCues(PEReader pe, string root, HashSet<(string, string, string)> rows)
    {
        string? prefab = null; // the last text that names one
        foreach (var (method, code, token) in Instructions(pe))
        {
            if (code == OpCodes.Ldstr)
            {
                string text = _md.GetUserString(MetadataTokens.UserStringHandle(token & 0xFFFFFF));
                if (text.EndsWith(".prefab")) prefab = text;
            }
            else if (prefab != null && code.OperandType == OperandType.InlineMethod && MemberName(MetadataTokens.EntityHandle(token)) == "PoolManager::CreatePool")
            {
                rows.Add(("cue", Path.GetFileNameWithoutExtension(prefab), "code"));
                prefab = null;
            }
        }
        foreach (string cue in Cues(root)) rows.Add(("cue", cue, "coverage/cues.tsv"));
    }

    internal static IEnumerable<string> Cues(string root) =>
        File.ReadLines(Path.Combine(root, "coverage", "cues.tsv")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')[0]);

    // Every sound that the game knows, without the number at its end: of those with one the game takes any (EnemyHurt0 to 4).
    private static void AddSounds(PEReader pe, HashSet<(string, string, string)> rows)
    {
        string? first = null; // the first text for a call: the name of the sound, or its part before the number
        foreach (var (_, code, token) in Instructions(pe))
        {
            if (code == OpCodes.Ldstr)
            {
                string text = _md.GetUserString(MetadataTokens.UserStringHandle(token & 0xFFFFFF));
                if (text.StartsWith("Master/")) continue; // where it goes in the mixer
                if (text.EndsWith('/')) first = null; // a folder of sounds
                else first ??= text;
            }
            else if (code.OperandType == OperandType.InlineMethod && MemberName(MetadataTokens.EntityHandle(token)) == "SoundManager::AddClipToDict")
            {
                if (first != null) rows.Add(("sound", SyncCompare.Recording.SoundFamily(first), "code"));
                first = null;
            }
            else if (code == OpCodes.Stfld || code == OpCodes.Ret) first = null;
        }
    }

    // Every class of the game and the classes it is derived from.
    private static Dictionary<string, List<string>> AllBases()
    {
        var bases = new Dictionary<string, List<string>>();
        foreach (TypeDefinitionHandle type in _md.TypeDefinitions) bases[Name(type)] = Bases(type);
        return bases;
    }

    private static void AddMakers(PEReader pe, string root, HashSet<(string, string, string)> rows)
    {
        var bases = AllBases();
        var replaced = new HashSet<string>();
        foreach (MethodDefinitionHandle method in _md.MethodDefinitions)
            if ((_md.GetMethodDefinition(method).Attributes & MethodAttributes.Virtual) != 0) replaced.Add(MemberName(method)!);
        var steps = Instructions(pe).Select(i =>
        {
            string name = MemberName(i.Method)!;
            int cut = name.IndexOf("::");
            string type = name.Substring(0, cut), written = Dice.NameOf(type, name.Substring(cut + 2));
            bool text = i.Code == OpCodes.Ldstr, member = i.Code.OperandType is OperandType.InlineMethod or OperandType.InlineField;
            EntityHandle handle = member ? MetadataTokens.EntityHandle(i.Token) : default;
            return new Makers.Step(written, Dice.NameOf(type, "") != type + "::", i.Code, member ? MemberName(handle) : null,
                member && handle.Kind == HandleKind.MethodSpecification ? Classes((MethodSpecificationHandle)handle) : null,
                text ? _md.GetUserString(MetadataTokens.UserStringHandle(i.Token & 0xFFFFFF)) : null);
        }).ToList();
        var fields = new List<Makers.Field>();
        foreach (FieldDefinitionHandle handle in _md.FieldDefinitions)
        {
            FieldDefinition field = _md.GetFieldDefinition(handle);
            BlobReader sig = _md.GetBlobReader(field.Signature);
            sig.ReadByte(); // FIELD
            if ((field.Attributes & FieldAttributes.Static) == 0 && sig.ReadByte() == 0x12) // a class
                fields.Add(new Makers.Field(Name(field.GetDeclaringType()), _md.GetString(field.Name), Name(sig.ReadTypeHandle())));
        }
        var table = new Makers.Table(File.ReadAllText(Path.Combine(root, "WolMultiplayer", "AttackDice.cs")));
        foreach (var (maker, part) in Makers.Find(steps, fields, bases, table, replaced.Contains))
            rows.Add(("maker", maker, part == null ? "code" : Makers.Within + part));
    }

    // The classes given to a generic method; a type parameter or anything else is left out.
    private static string[] Classes(MethodSpecificationHandle handle)
    {
        BlobReader sig = _md.GetBlobReader(_md.GetMethodSpecification(handle).Signature);
        sig.ReadByte(); // GENERICINST
        const byte aClass = 0x12;
        return sig.ReadCompressedInteger() == 1 && sig.ReadByte() == aClass ? new[] { Name(sig.ReadTypeHandle()) } : new string[0];
    }

    private static void AddCode(PEReader pe, HashSet<(string, string, string)> rows)
    {
        string NameOf(MethodDefinitionHandle method)
        {
            string name = MemberName(method)!;
            int cut = name.IndexOf("::");
            return Dice.NameOf(name.Substring(0, cut), name.Substring(cut + 2));
        }
        var steps = Instructions(pe).Select(i => new TwoPlayers.Step(NameOf(i.Method), i.Code,
            i.Code.OperandType == OperandType.InlineMethod || i.Code.OperandType == OperandType.InlineField
                ? MemberName(MetadataTokens.EntityHandle(i.Token)) : null, OwnChoices.NumberOf(i.Code, i.Token))).ToList();
        foreach (string method in TwoPlayers.Find(steps)) rows.Add(("two-players", method, "code"));
        foreach (var (kind, method) in OwnChoices.Find(steps, AllBases(), NamesOf("Achievement"))) rows.Add((kind, method, "code"));
        foreach (string field in SeveralAttacks()) rows.Add(("strikes", field, "code"));
    }

    // Fields that hold several attacks: Attack[], List<Attack>.
    private static IEnumerable<string> SeveralAttacks()
    {
        const byte aClass = 0x12, anArray = 0x1D, aGeneric = 0x15;
        foreach (FieldDefinitionHandle handle in _md.FieldDefinitions)
        {
            FieldDefinition field = _md.GetFieldDefinition(handle);
            BlobReader sig = _md.GetBlobReader(field.Signature);
            sig.ReadByte(); // FIELD
            byte sort = sig.ReadByte();
            if (sort == aGeneric)
            {
                sig.ReadByte(); // a class or a struct
                sig.ReadTypeHandle();
                if (sig.ReadCompressedInteger() != 1) continue;
            }
            if (sort != anArray && sort != aGeneric || sig.ReadByte() != aClass || Name(sig.ReadTypeHandle()) != "Attack") continue;
            yield return Name(field.GetDeclaringType()) + "::" + _md.GetString(field.Name);
        }
    }

    // The names of an enum of the game, by their numbers.
    private static Dictionary<int, string> NamesOf(string type)
    {
        var names = new Dictionary<int, string>();
        foreach (FieldDefinitionHandle handle in _md.FieldDefinitions)
        {
            FieldDefinition field = _md.GetFieldDefinition(handle);
            if ((field.Attributes & FieldAttributes.Literal) == 0 || Name(field.GetDeclaringType()) != type) continue;
            names[_md.GetBlobReader(_md.GetConstant(field.GetDefaultValue()).Value).ReadInt32()] = _md.GetString(field.Name);
        }
        return names;
    }

    // Classes that are the same thing as an id of the running game are taken out: the class has the id's name,
    // or its constructor names the id. What is left of relics and arcana is not in the game's lists; if no code
    // creates it either, no player can ever have it.
    private static void JoinClasses(PEReader pe, HashSet<(string Kind, string Id, string Source)> rows,
        HashSet<(string Kind, string Id, string Source)> game)
    {
        var ids = game.Select(r => (r.Kind, r.Id)).ToHashSet();
        var named = new HashSet<(string Class, string Text)>();
        var created = new HashSet<string>();
        foreach (var (method, code, token) in Instructions(pe))
        {
            string own = _md.GetString(_md.GetMethodDefinition(method).Name);
            if (code == OpCodes.Ldstr && (own == ".ctor" || own == ".cctor"))
                named.Add((Name(_md.GetMethodDefinition(method).GetDeclaringType()), _md.GetUserString(MetadataTokens.UserStringHandle(token & 0xFFFFFF))));
            else if (code == OpCodes.Newobj && MemberName(MetadataTokens.EntityHandle(token)) is string member)
                created.Add(member.Substring(0, member.IndexOf("::")));
        }
        var texts = named.ToLookup(n => n.Class, n => n.Text);
        foreach (var row in rows.Where(r => r.Kind.EndsWith("-class") && r.Kind != "ui-class").ToList())
        {
            string kind = row.Kind.Substring(0, row.Kind.Length - "-class".Length);
            if (kind == "enemy")
            {
                rows.Remove(row);
                if (!ids.Contains((kind, row.Id))) rows.Add((Coverage.IsBoss(row.Id) ? "boss" : kind, row.Id, "code"));
            }
            else if (texts[row.Id].Append(row.Id).Any(t => ids.Contains((kind, t)))) rows.Remove(row);
            else if (!created.Contains(row.Id))
            {
                rows.Remove(row);
                rows.Add((row.Kind, row.Id, Coverage.NeverCreated));
            }
        }
    }

    // Names of every base type, nearest first; external ones with their namespace.
    private static List<string> Bases(TypeDefinitionHandle handle)
    {
        var names = new List<string>();
        EntityHandle next = _md.GetTypeDefinition(handle).BaseType;
        while (!next.IsNil)
        {
            if (next.Kind == HandleKind.TypeSpecification) // generic base: take the open type
            {
                BlobReader sig = _md.GetBlobReader(_md.GetTypeSpecification((TypeSpecificationHandle)next).Signature);
                sig.ReadByte(); // GENERICINST
                sig.ReadByte(); // CLASS or VALUETYPE
                next = sig.ReadTypeHandle();
            }
            names.Add(Name(next));
            if (next.Kind != HandleKind.TypeDefinition) break;
            next = _md.GetTypeDefinition((TypeDefinitionHandle)next).BaseType;
        }
        return names;
    }

    private static string Name(EntityHandle handle)
    {
        if (handle.Kind == HandleKind.TypeReference)
        {
            TypeReference reference = _md.GetTypeReference((TypeReferenceHandle)handle);
            string ns = _md.GetString(reference.Namespace);
            return (ns.Length > 0 ? ns + "." : "") + _md.GetString(reference.Name);
        }
        TypeDefinition type = _md.GetTypeDefinition((TypeDefinitionHandle)handle);
        TypeDefinitionHandle outer = type.GetDeclaringType();
        string own = _md.GetString(type.Name);
        return outer.IsNil ? own : Name(outer) + "+" + own;
    }

    // ---- scene names: string literals handed straight to the level loading code ----

    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(c => c.Value);

    private static readonly string[] SceneSinks =
    {
        "GameController::LoadLevel", "GameController::set_NextLevelName",
        "LevelSummary::Activate", "NextLevelLoader::nextLevelName",
    };

    private static void AddSceneNames(PEReader pe, HashSet<(string, string, string)> rows)
    {
        string? literal = null; // the previous instruction, when it was ldstr
        foreach (var (handle, code, token) in Instructions(pe))
        {
            string? previous = literal;
            literal = code == OpCodes.Ldstr ? _md.GetUserString(MetadataTokens.UserStringHandle(token & 0xFFFFFF)) : null;
            if (literal != null)
            {
                // The level lists are filled in GameController's static constructor.
                MethodDefinition method = _md.GetMethodDefinition(handle);
                if (_md.GetString(method.Name) == ".cctor" && Name(method.GetDeclaringType()) == "GameController")
                    rows.Add(("scene", literal, "code"));
            }
            else if (previous != null && token != 0 && SceneSinks.Contains(MemberName(MetadataTokens.EntityHandle(token))))
                rows.Add(("scene", previous, "code"));
        }
    }

    // Every instruction of the game; the token is that of a text, method or field, else 0.
    private static IEnumerable<(MethodDefinitionHandle Method, OpCode Code, int Token)> Instructions(PEReader pe)
    {
        foreach (MethodDefinitionHandle handle in _md.MethodDefinitions)
        {
            int at = _md.GetMethodDefinition(handle).RelativeVirtualAddress;
            if (at == 0) continue;
            byte[] body = pe.GetMethodBody(at).GetILBytes()!;
            for (int i = 0; i < body.Length;)
            {
                int value = body[i++], token = 0;
                if (value == 0xFE) value = 0xFE00 | body[i++];
                OpCode code = Codes[unchecked((short)value)];
                switch (code.OperandType)
                {
                    case OperandType.InlineString:
                    case OperandType.InlineMethod:
                    case OperandType.InlineField: token = BitConverter.ToInt32(body, i); i += 4; break;
                    case OperandType.InlineSwitch: i += 4 + 4 * BitConverter.ToInt32(body, i); break;
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineI: token = (sbyte)body[i++]; break;
                    case OperandType.InlineI: token = BitConverter.ToInt32(body, i); i += 4; break;
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineVar: i += 1; break;
                    case OperandType.InlineVar: i += 2; break;
                    case OperandType.InlineI8:
                    case OperandType.InlineR: i += 8; break;
                    default: i += 4; break;
                }
                yield return (handle, code, token);
            }
        }
    }

    // "Type::member", or null for a member of a generic type.
    private static string? MemberName(EntityHandle handle)
    {
        if (handle.Kind == HandleKind.MethodSpecification)
            handle = _md.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        if (handle.Kind == HandleKind.MemberReference)
        {
            MemberReference reference = _md.GetMemberReference((MemberReferenceHandle)handle);
            return reference.Parent.Kind == HandleKind.TypeReference ? Name(reference.Parent) + "::" + _md.GetString(reference.Name) : null;
        }
        if (handle.Kind == HandleKind.MethodDefinition)
        {
            MethodDefinition method = _md.GetMethodDefinition((MethodDefinitionHandle)handle);
            return Name(method.GetDeclaringType()) + "::" + _md.GetString(method.Name);
        }
        if (handle.Kind == HandleKind.FieldDefinition)
        {
            FieldDefinition field = _md.GetFieldDefinition((FieldDefinitionHandle)handle);
            return Name(field.GetDeclaringType()) + "::" + _md.GetString(field.Name);
        }
        return null;
    }
}
