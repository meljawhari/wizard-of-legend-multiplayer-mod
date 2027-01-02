using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // An arcana that throws its own wizard with a ThrownItem leaves that running when a blow cuts the cast, and it carries the body on. RefusedCasts.FlightOf
    // names those whose flight ends when the host refused the cast. A Heroic Leap was missing there, as it is no BaseJumpState (moments-versus 2026-12-29_02-04-29, 220.1 s).
    internal static class Leaping
    {
        internal static List<string> Faults(Assembly mod)
        {
            const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var asks = Opened.Of(mod.Location).GetType("WolMultiplayer.RefusedCasts")?.Methods.FirstOrDefault(one => one.Name == "FlightOf") ?? throw new MissingMethodException("RefusedCasts", "FlightOf");
            var named = new HashSet<string>(asks.Body.Instructions.Where(step => step.OpCode == OpCodes.Ldfld).Select(step => (FieldReference)step.Operand).Select(field => field.DeclaringType.Name + "." + field.Name));
            var game = AccessTools.TypeByName("Player").Assembly;
            Type state = game.GetType("Player+SkillState", true)!, thrown = game.GetType("ThrownItem", true)!;
            var fields = AccessTools.GetTypesFromAssembly(game).Where(state.IsAssignableFrom).SelectMany(type => type.GetFields(Own)).Where(field => field.FieldType == thrown).ToList();
            var faults = fields.Where(field => !named.Contains(field.DeclaringType!.Name + "." + field.Name))
                .Select(field => $"{field.DeclaringType!.FullName}.{field.Name} throws something, its own wizard perhaps, and RefusedCasts.FlightOf does not name it").ToList();
            if (!fields.Any(field => field.DeclaringType!.Name == "BaseJumpState")) faults.Add("no leap was found: tools/PatchCheck/Leaping.cs looks for the wrong thing");
            Console.WriteLine($"{fields.Count} kinds of arcana throw their own wizard: {string.Join(", ", fields.Select(field => field.DeclaringType!.Name).ToArray())}");
            return faults;
        }

        // Each state of the wizard that draws its body on another sorting layer has to put that right again however it ends. LeapLayer does it for every BaseJumpState; a
        // Heroic Leap does it by itself, in ToggleObjects, as it ends.
        private static readonly HashSet<string> PutsItBack = new HashSet<string> { "UseHeroicLeap" };

        internal static List<string> Layers(string managed)
        {
            var faults = new List<string>();
            int leaps = 0;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var state in game.GetType("Player").NestedTypes)
                foreach (var method in state.Methods.Where(m => m.HasBody && m.Body.Instructions.Any(i => i.Operand as string == "UI")
                             && m.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "set_sortingLayerName" })))
                {
                    if (IsLeap(state)) leaps++;
                    else if (!PutsItBack.Contains(state.Name)) faults.Add($"{state.Name}.{method.Name} draws the wizard above everything, and LeapLayer does not put that right when a blow ends it");
                }
            if (leaps == 0) faults.Add("no leap changes the layer: tools/PatchCheck/Leaping.cs looks for the wrong thing");
            return faults;
        }

        // LeapPlaces moves a flight to where the host's lands. A state that keeps the place of a throw in a field of its own, or steers the flight, throws its wizard back to the old
        // one with the next throw: it has to be named there, with that field, or as one that goes otherwise.
        internal static List<string> Places(Assembly mod, string managed)
        {
            const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
            var places = mod.GetType("WolMultiplayer.LeapPlaces", true)!;
            var kept = (IDictionary)places.GetField("Kept", Hidden)!.GetValue(null)!;
            var named = new HashSet<string>(((IEnumerable)places.GetField("Otherwise", Hidden)!.GetValue(null)!).Cast<Type>().Select(type => type.Name));
            foreach (DictionaryEntry one in kept)
                foreach (var field in (FieldInfo[])one.Value!) named.Add(((Type)one.Key).Name + "." + field.Name);
            var faults = new List<string>();
            int found = 0;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var state in game.GetType("Player").NestedTypes.Where(IsLeap)) // the others throw things
                foreach (var method in state.Methods.Where(m => m.HasBody))
                    foreach (var step in method.Body.Instructions)
                    {
                        string? field = step.OpCode == OpCodes.Stfld && step.Operand is FieldReference { Name: "targetPosition" } to && to.DeclaringType.Name == "ThrownItem" ? "" : null;
                        if (step.Operand is FieldReference own && step.OpCode == OpCodes.Ldfld && own.DeclaringType.FullName == state.FullName && own.FieldType.Name == "Vector2"
                            && (Throws(step.Next) || step.Next?.OpCode.FlowControl == FlowControl.Branch && Throws(step.Next.Operand as Instruction))) field = own.Name;
                        if (field == null) continue;
                        found++;
                        if (!named.Contains(state.Name) && (field == "" || !named.Contains(state.Name + "." + field)))
                            faults.Add($"{state.Name}.{method.Name} throws its wizard to {(field == "" ? "a place that it changes" : field)}, and LeapPlaces (Kept, Otherwise) does not know it");
                    }
            if (found < 5) faults.Add($"only {found} throws to a kept place were found: tools/PatchCheck/Leaping.cs looks for the wrong thing");
            return faults;
        }

        // Where a wizard stands after its flight the host's place is compared soon again, elsewhere not (WizardFlights). A Chaos Drop was in no list, and its wizard stood two units off for
        // 0.4 s longer than the others (moments-random-fight 2026-12-31_02-18-57, 193.1 s). So whatever flies has to be in one of the two lists.
        internal static List<string> Standing(Assembly mod, string managed)
        {
            const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
            var flights = mod.GetType("WolMultiplayer.WizardFlights", true)!;
            var named = ((IDictionary)flights.GetField("Stands", Hidden)!.GetValue(null)!).Keys.Cast<Type>().Concat(((IEnumerable)flights.GetField("GoOn", Hidden)!.GetValue(null)!).Cast<Type>())
                .Select(type => type.Name).ToList();
            // By the clock without a ThrownItem: those that WizardFlights notes.
            var moved = ((string[])flights.GetField("Movers", Hidden)!.GetValue(null)!).Where(one => one.StartsWith("Player+", StringComparison.Ordinal)).Select(one => one.Split(':')[0].Substring("Player+".Length));
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var flies = new HashSet<string>(game.GetType("Player").NestedTypes.Where(state => state.Name != "BaseJumpState" && (IsLeap(state) || state.Fields.Any(field => field.FieldType.Name == "ThrownItem")))
                .Select(state => state.Name).Concat(moved));
            var faults = flies.Where(one => !named.Contains(one)).Select(one => $"{one} moves its wizard by the clock: does it stand afterwards? Add it to Stands or GoOn in WolMultiplayer/WizardFlights.cs").ToList();
            faults.AddRange(named.Where(one => !flies.Contains(one)).Select(one => $"{one} moves no wizard by the clock: take it out of WolMultiplayer/WizardFlights.cs"));
            faults.AddRange(named.GroupBy(one => one).Where(one => one.Count() > 1).Select(one => $"{one.Key} is in both lists of WolMultiplayer/WizardFlights.cs"));
            if (flies.Count < 10) faults.Add($"only {flies.Count} arcana that fly were found: tools/PatchCheck/Leaping.cs looks for the wrong thing");
            return faults;
        }

        // Up to the last type of the game: the types of Unity are not beside it (Resolve fails).
        private static bool IsLeap(TypeDefinition state)
        {
            for (TypeDefinition? up = state; up != null; up = up.BaseType as TypeDefinition)
                if (up.Name == "BaseJumpState") return true;
            return false;
        }

        private static bool Throws(Instruction? step) => step?.Operand is MethodReference { Name: "ThrowToTargetVector" };
    }
}
