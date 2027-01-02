using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A cast that the host's wizard never made is taken back on a guest, in one of several ways (LateShots). Besides its shots a cast has strokes, sounds, a weapon that hung around the wizard and
    // a mark in the arcana. Each way was written when it was needed, and four of seven forgot the weapon: it struck on one screen alone, and from then on that wizard's row was one short
    // (soak-versus-4p 2026-12-30_15-26-47, 1712.2 s). So each way calls every one of Along, itself or through a helper of LateShots, or has a row in coverage/taken-along.tsv with the reason.
    // The other half are those whom the game tells that a cast begins or ends (Player.skillEnterEventHandlers, skillExitEventHandlers): for a cast that never was, they were told on one screen alone.
    // Each has a row for either. A blow ends such a cast here only after it was taken back (weapons-back-unbegun 2026-12-30_16-40-14 showed the rock that comes at the end).
    // So are those who are told that a cast does its work (skillExecEventHandlers). They were missing here, and BeforeTheWork.cs said of the clones of a dash that it "says so as it begins, on both screens":
    // the clones of an earlier cast dashed along with a dash that the host's wizard never began (clear-view-versus-who 2027-01-02_06-37-15, 51.9 s).
    // Whoever gives back what a cast has cost (CastCosts.GiveBack) says with it that the cast never was, so he takes it back in the same method, or has a row: a cast that met its cooldown on the
    // host was ended in PlayerStateSync, and nothing that it had made went with it.
    // A listener that rolls while it is told of another cast must roll with the dice of that cast. Counted by itself, its next one lies elsewhere for good on the screen that was told once more
    // (weapons-back-unbegun-versus 2026-12-30_16-50-16: a rock 1.8 units apart). So one with a line in AttackDice.Table has a row "dice"; those in OnCast take the dice of the cast.
    // The next cast gets the number of one that never was (RefusedCounts), and what is still noted under that name is of the other one: a refusal kept for three seconds would take the new
    // cast's shots. So whoever keeps a cast by its name in a static field, itself or in a class of ours, is told there, or has a row "again".
    // It does not see whether a way takes the right cast, nor who keeps the number alone (HunterNumbers.Cast).
    internal static class TakenAlong
    {
        private const string List = "coverage/taken-along.tsv", Begins = "begins", Ends = "ends", Works = "works", Dice = "dice", Cost = "cost", Again = "again";
        private static readonly string[] Along = { "RefusedThings", "RefusedAttacks", "RefusedSounds", "WeaponsBack", "ArcanaMemory", "SpeedPerRest", "StatusesBack", "RefusedCounts" };
        private static readonly string[] OfACancel = { "cancelToBasicEventHandlers", "cancelFromBasicEventHandlers", "cancelToDashEventHandlers" }; // told as the next cast begins
        private const int FewestWays = 7, FewestListeners = 15, FewestAtTheEnd = 12, FewestAtWork = 8, FewestPayers = 3, FewestBooks = 12;

        internal static List<string> Faults(string dll, string managed)
        {
            var faults = new List<string>();
            var rows = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(List).Where(line => line != "" && line[0] != '#'))
            {
                string[] row = line.Split('\t');
                string key = row.Length > 1 ? row[0] + "\t" + row[1] : line;
                if (row.Length != 3 || row[2].Trim() == "") faults.Add($"{List}: {row[0]} needs what it is about, and a reason");
                else if (rows.ContainsKey(key)) faults.Add($"{List}: {key.Replace('\t', ' ')} is there twice");
                else rows[key] = row[2];
            }
            var open = new Dictionary<string, string>();

            var shots = Opened.Of(dll).GetType("WolMultiplayer.LateShots") ?? throw new TypeLoadException("LateShots");
            // What makes the shots and things go out. It ends what is given to it, and is no way by itself.
            var ways = shots.Methods.Where(m => m.HasBody && m.Name != "GoOut" && Calls(m).Any(call => call.Name == "GoOut" && call.DeclaringType.Name == shots.Name)).ToList();
            foreach (var way in ways)
            {
                var called = Reached(way, shots, new HashSet<string>());
                foreach (string one in Along.Where(one => !called.Contains(one)))
                    open[way.Name + "\t" + one] = $"LateShots.{way.Name} takes a cast back and never asks {one}: call it, or a row in {List} with the reason why nothing is left";
            }
            if (ways.Count < FewestWays) faults.Add($"{ways.Count} ways of taking a cast back found: tools/PatchCheck/TakenAlong.cs looks for the wrong thing");

            var payers = Opened.Of(dll).GetTypes().SelectMany(type => type.Methods).Where(m => m.HasBody && m.DeclaringType.Name != "CastCosts"
                && Calls(m).Any(call => call.Name == "GiveBack" && call.DeclaringType.Name == "CastCosts")).ToList();
            foreach (var payer in payers.Where(m => !Calls(m).Any(call => call.DeclaringType.Name == shots.Name && call.Name.StartsWith("Take", StringComparison.Ordinal))))
                open[payer.DeclaringType.Name + "." + payer.Name + "\t" + Cost] = $"{payer.DeclaringType.Name}.{payer.Name} gives back what a cast has cost and takes nothing of it back: call LateShots, or a row in {List} that says who does";
            if (payers.Count < FewestPayers) faults.Add($"{payers.Count} give back what a cast has cost: tools/PatchCheck/TakenAlong.cs looks for the wrong thing");

            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var listeners = Listeners(game, "skillEnterEventHandlers");
            foreach (string handlers in OfACancel)
            {
                var told = Listeners(game, handlers);
                if (told.Count == 0) faults.Add($"nobody listens to {handlers}: tools/PatchCheck/TakenAlong.cs looks for the wrong thing");
                listeners.AddRange(told);
            }
            faults.AddRange(Washing(Opened.Of(dll), game));
            var atTheEnd = Listeners(game, "skillExitEventHandlers");
            var table = Table(Opened.Of(dll).GetType("WolMultiplayer.AttackDice") ?? throw new TypeLoadException("AttackDice"));
            foreach (string one in listeners)
                open[one + "\t" + Begins] = $"{one} is told that a cast begins, also of one that the host's wizard never began: a row in {List}, what puts that right?";
            foreach (string one in atTheEnd)
                open[one + "\t" + Ends] = $"{one} is told that a cast ends, also of one that the host's wizard never began: a row in {List}, what puts that right?";
            var atWork = Listeners(game, "skillExecEventHandlers");
            foreach (string one in atWork)
                open[one + "\t" + Works] = $"{one} is told that a cast does its work, also of one that the host's wizard never began: a row in {List}, what puts that right?";
            if (atWork.Count < FewestAtWork) faults.Add($"{atWork.Count} listeners to the work of a cast found: tools/PatchCheck/TakenAlong.cs looks for the wrong thing");
            int rolling = 0;
            foreach (string one in listeners.Union(atTheEnd).Where(one => RollsByItself(one, game, table)))
            {
                rolling++;
                open[one + "\t" + Dice] = $"{one} is told of other casts and rolls (AttackDice.Table): with the dice of the cast that it is told of? A row in {List} that says how";
            }
            if (rolling == 0) faults.Add("no listener that rolls found: tools/PatchCheck/TakenAlong.cs looks for the wrong thing");
            if (atTheEnd.Count < FewestAtTheEnd) faults.Add($"{atTheEnd.Count} listeners to the end of a cast found: tools/PatchCheck/TakenAlong.cs looks for the wrong thing");
            if (listeners.Count < FewestListeners) faults.Add($"{listeners.Count} listeners to the beginning of a cast found: tools/PatchCheck/TakenAlong.cs looks for the wrong thing");

            var counts = Opened.Of(dll).GetType("WolMultiplayer.RefusedCounts") ?? throw new TypeLoadException("RefusedCounts");
            var toldAgain = new HashSet<string>(Calls(counts.Methods.Single(m => m.Name == "Begins")).Where(call => call.Name == "NamedAgain").Select(call => call.DeclaringType.Name));
            var books = Books(Opened.Of(dll));
            foreach (string one in books.Where(one => !toldAgain.Contains(one)))
                open[one + "\t" + Again] = $"{one} keeps a cast by its name, and the name of one that never was comes again (RefusedCounts.Begins): tell it there, or a row in {List} that says why it cannot mix them up";
            if (books.Count < FewestBooks) faults.Add($"{books.Count} that keep a cast by its name found: tools/PatchCheck/TakenAlong.cs looks for the wrong thing");

            faults.AddRange(open.Where(one => !rows.ContainsKey(one.Key)).Select(one => one.Value));
            faults.AddRange(rows.Keys.Where(key => !open.ContainsKey(key)).Select(key => $"{List}: {key.Replace('\t', ' ')} is no open place: take its row out"));
            Console.WriteLine($"{ways.Count} ways of taking a cast back, each with {Along.Length} things to take along; {listeners.Count} are told that a cast begins, {atTheEnd.Count} that it ends, {atWork.Count} that it works; {rows.Count} reasons in {List}");
            return faults;
        }

        // What a cast washes off its wizard (StatusesBack): only through the one method that is watched, which ends what WashedOff.Ends says. Whoever calls it later than his beginning
        // is in StatusesBack.AtTheirWork, for a cast that was cut before its work.
        private static readonly string[] Washed = { "0 slowStatusStr", "1 burnStatusStr", "2 poisonStatusStr", "3 Frozen", "4 shockStatusStr",
            "6 burnStatusStr", "6 slowStatusStr", "6 poisonStatusStr", "6 shockStatusStr", "6 Frozen" }; // ElementType, and what it ends

        private static List<string> Washing(ModuleDefinition mod, ModuleDefinition game)
        {
            var faults = new List<string>();
            var ends = game.GetType("DoTManager").Methods.Single(m => m.Name == "ApplyStopElement");
            var cases = (Instruction[])ends.Body.Instructions.Single(step => step.OpCode == OpCodes.Switch).Operand;
            var found = new HashSet<string>();
            for (int element = 0; element < cases.Length; element++)
                for (var step = cases[element]; step != null && step.OpCode != OpCodes.Br && step.OpCode != OpCodes.Ret; step = step.Next)
                    if (step.OpCode == OpCodes.Ldsfld) found.Add(element + " " + ((FieldReference)step.Operand).Name);
                    else if (step.OpCode == OpCodes.Ldstr) found.Add(element + " " + step.Operand);
            if (!found.SetEquals(Washed)) faults.Add($"an arcana washes off as it is cast: {string.Join(", ", found.ToArray())}. WashedOff.Ends and tools/PatchCheck/TakenAlong.cs know of something else");

            var back = mod.GetType("WolMultiplayer.StatusesBack") ?? throw new TypeLoadException("StatusesBack");
            var known = new HashSet<string>(back.Methods.Single(m => m.Name == ".cctor").Body.Instructions.Where(step => step.OpCode == OpCodes.Ldtoken && step.Operand is TypeReference)
                .Select(step => ((TypeReference)step.Operand).Name));
            var late = new HashSet<string>();
            int begins = 0;
            foreach (var method in game.GetTypes().SelectMany(type => type.Methods).Where(m => m.HasBody && m.DeclaringType.Name != "DoTManager"))
                foreach (var call in Calls(method))
                    if (call.Name == "RemoveDot" && method.DeclaringType.Name != "UseMindControlCloud") // its charm: ArcanaMeets
                        faults.Add($"{method.DeclaringType.Name}.{method.Name} ends a status by itself: who gives it back after a cast that never was?");
                    else if (call.Name != "ApplyStopElement") continue;
                    else if (call.DeclaringType.Name == "DoTManager")
                    {
                        if (method.DeclaringType.Name != "SkillState") faults.Add($"{method.DeclaringType.Name}.{method.Name} washes a status off past SkillState.ApplyStopElement: StatusesBack does not see it");
                    }
                    else if (method.Name == "OnEnter" || method.Name == "BaseOnEnter") begins++;
                    else late.Add(method.DeclaringType.Name);
            if (!late.SetEquals(known)) faults.Add($"these wash a status off later than they begin: {string.Join(", ", late.ToArray())}. StatusesBack.AtTheirWork has {string.Join(", ", known.ToArray())}");
            if (begins < 10) faults.Add($"{begins} arcana wash a status off as they begin: tools/PatchCheck/TakenAlong.cs looks for the wrong thing");
            return faults;
        }

        private static IEnumerable<MethodReference> Calls(MethodDefinition method) =>
            method.Body.Instructions.Where(step => step.OpCode == OpCodes.Call || step.OpCode == OpCodes.Callvirt).Select(step => (MethodReference)step.Operand);

        // The classes with a static field that holds a CastId, or something of ours that holds one.
        private static List<string> Books(ModuleDefinition mod)
        {
            var names = new HashSet<string>();
            foreach (var type in mod.GetTypes().Where(type => !type.FullName.Contains(".AutoTest.")))
                foreach (var field in type.Fields.Where(field => field.IsStatic && !field.HasConstant))
                    if (Holds(field.FieldType, mod, new HashSet<string>()))
                    {
                        var outer = type;
                        while (outer.DeclaringType != null) outer = outer.DeclaringType;
                        names.Add(outer.Name);
                    }
            return names.OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        private static bool Holds(TypeReference type, ModuleDefinition mod, HashSet<string> seen)
        {
            if (type.Name == "CastId") return true;
            if (type is GenericInstanceType generic && generic.GenericArguments.Any(one => Holds(one, mod, seen))) return true;
            var own = mod.GetType(type.GetElementType().FullName);
            while (type is TypeSpecification spec && own == null)
            {
                type = spec.ElementType;
                if (type.Name == "CastId") return true;
                own = mod.GetType(type.FullName);
            }
            return own != null && !own.IsEnum && seen.Add(own.FullName) && own.Fields.Any(field => !field.IsStatic && Holds(field.FieldType, mod, seen));
        }

        private static HashSet<string> Reached(MethodDefinition from, TypeDefinition shots, HashSet<string> seen)
        {
            var found = new HashSet<string>();
            if (!from.HasBody || !seen.Add(from.FullName)) return found;
            foreach (var call in Calls(from))
            {
                if (call.DeclaringType.Name != shots.Name) found.Add(call.DeclaringType.Name);
                else if (call.Name != "GoOut" && call.Resolve() is MethodDefinition own) found.UnionWith(Reached(own, shots, seen));
            }
            return found;
        }

        // Type.Method of every line of AttackDice.Table. The strings of an array come before the field that gets it.
        private static HashSet<string> Table(TypeDefinition dice)
        {
            var found = new HashSet<string>();
            var words = new List<string>();
            foreach (var step in dice.Methods.Single(m => m.Name == ".cctor").Body.Instructions)
                if (step.OpCode == OpCodes.Ldstr) words.Add((string)step.Operand);
                else if (step.OpCode == OpCodes.Stsfld)
                {
                    if (((FieldReference)step.Operand).Name == "Table")
                        foreach (string line in words.Where(word => word.Contains(": ")))
                            foreach (string name in line.Substring(line.IndexOf(": ") + 2).Split(' '))
                                found.Add(line.Substring(0, line.IndexOf(": ")).Split('/').Last() + "." + name.TrimStart('~'));
                    words.Clear();
                }
            return found;
        }

        private static bool RollsByItself(string listener, ModuleDefinition game, HashSet<string> table)
        {
            string[] name = listener.Split('.');
            return table.Contains(listener) || game.GetTypes().Where(type => type.Name == name[0]).SelectMany(type => type.Methods).Where(m => m.Name == name[1] && m.HasBody)
                .Any(m => Calls(m).Any(call => call.DeclaringType.Name == name[0] && table.Contains(name[0] + "." + call.Name)));
        }

        private static List<string> Listeners(ModuleDefinition game, string handlers)
        {
            var told = new HashSet<string>();
            foreach (var method in game.GetTypes().SelectMany(type => type.Methods).Where(one => one.HasBody))
            {
                string? listener = null;
                foreach (var step in method.Body.Instructions)
                    if ((step.OpCode == OpCodes.Ldftn || step.OpCode == OpCodes.Ldvirtftn) && step.Operand is MethodReference it) listener = it.DeclaringType.Name + "." + it.Name;
                    else if (step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field)
                    {
                        if (field.Name == handlers && listener != null) told.Add(listener);
                        listener = null;
                    }
            }
            return told.ToList();
        }
    }
}
