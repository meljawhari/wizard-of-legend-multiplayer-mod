using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What a dash or a cast leaves as it ends stands where its wizard is at that moment, and a guest's wizard is up to a whole dash further on or behind when a blow ends it.
    // DashEndPlace gives those the host's place. Its first list had only the dashes whose OnExit asks for the wizard's place itself; a Frost Wing Dash asks what its shards
    // hang on, and they flew off from 1.9 units further on (moments-versus 2026-12-29_13-34-35, 108.2 s).
    // What a cast holds it may also let go of before it ends, and a blow after that has to name where that was: DashEndPlace looks at each step (ExecuteSkill) of a cast that holds something.
    // A cast that lets go elsewhere would not be seen there, so it is a fault here (O1198: the great drill burst at the wizard, 3.2 units off).
    // So: every arcana whose OnExit asks for a place, itself or in what it calls, is in the table of DashEndPlace or here with the reason.
    internal static class Leaving
    {
        private const int Deep = 4; // calls
        private const string InHand = "a shot that it still holds goes out in its hand: a puff, and the wizard stands", Stands = "it is cast standing or with one step, the wizards are where they were";

        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "AirDartBasic", InHand }, { "AirSpinBasic", InHand }, { "MultiShotState", InHand }, { "ProjectileChargeAttackState", InHand }, { "ProjectileHoldAttackState", InHand },
            { "ShootFireball", InHand }, { "ThrowIceLance", InHand }, { "UseBlazingCombo", InHand }, { "UseHammerThrow", InHand }, { "UseThrowBoulder", InHand },
            { "SummonIceSwordState", Stands }, { "UseAquaBlitz", Stands }, { "UseDragonBreath", Stands }, { "UseFireBlastState", Stands }, { "UseFlameSwirl", Stands },
            { "UseShatterStone", Stands }, { "UseWaterBlast", Stands },
            { "TeleStrikeState", "its hurt box is off while it flies about, so a blow finds it only where it begins" },
            { "UseEarthRebound", "the rock crumbles where it stands, not at the wizard" },
            { "UseHeroicLeap", "puts down an enemy that it carries: the host moves that one" },
            { "UseSpikeRing", "only turns the wizard" },
            { "UseWhirlwind", "a sound that ends" },
        };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var table = new Dictionary<string, string>();
            foreach (DictionaryEntry row in (IDictionary)mod.GetType("WolMultiplayer.DashEndPlace", true).GetField("Leave", All)!.GetValue(null)!) table[((Type)row.Key).Name] = (string)row.Value;
            var faults = new List<string>();
            var found = new HashSet<string>();
            var early = new List<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                foreach (var state in game.GetType("Player").NestedTypes.Where(IsArcana))
                {
                    var exit = state.Methods.FirstOrDefault(m => m.Name == "OnExit" && m.HasBody);
                    if (exit != null && AsksForAPlace(exit, 0, new HashSet<string>())) found.Add(state.Name);
                }
                foreach (var row in table.Where(row => row.Value != ""))
                {
                    var type = game.GetType("Player/" + row.Key);
                    if (type?.Fields.Any(field => field.Name == row.Value) != true) { faults.Add($"DashEndPlace: {row.Key} has no field {row.Value}"); continue; }
                    var letting = LetsGo(type, row.Value);
                    if (letting.Contains("ExecuteSkill")) early.Add(row.Key);
                    faults.AddRange(letting.Where(name => name != "ExecuteSkill" && name != "OnExit")
                        .Select(name => $"{row.Key}: {name} lets go of {row.Value} before the cast ends, and DashEndPlace.KeepPlace looks only at ExecuteSkill: a blow after that names the wizard's place for it"));
                }
            }
            faults.AddRange(found.Where(one => !table.ContainsKey(one) && !Left.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one}: asks for a place as it ends, and on a guest its wizard is elsewhere when a blow ends it: a row in DashEndPlace.Leave, or the reason in tools/PatchCheck/Leaving.cs"));
            faults.AddRange(Left.Keys.Where(one => !found.Contains(one) || table.ContainsKey(one)).Select(one => $"{one} needs no reason: take it off the list in tools/PatchCheck/Leaving.cs"));
            faults.AddRange(table.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} asks for no place as it ends: take it out of DashEndPlace.Leave"));
            Console.WriteLine($"{found.Count} arcana ask for a place as they end: {table.Count} go by the host's, {Left.Count} left out with a reason; {early.Count} let go of what they hold in a step before that: {string.Join(", ", early.OrderBy(one => one, StringComparer.Ordinal).ToArray())}");
            if (early.Count == 0) faults.Add("no cast lets go of its thing before it ends: the drill does, so Leaving.cs looks past it");
            return faults;
        }

        /// <summary>The methods that put nothing into this field, themselves or by what they call, and no new thing after it.</summary>
        private static List<string> LetsGo(TypeDefinition type, string field)
        {
            bool Empties(MethodDefinition method) => method.HasBody && method.Body.Instructions.Any(step => Puts(step, field) && step.Previous?.OpCode == OpCodes.Ldnull);
            bool Fills(MethodDefinition method) => method.HasBody && method.Body.Instructions.Any(step => Puts(step, field) && step.Previous?.OpCode != OpCodes.Ldnull);
            var helpers = type.Methods.Where(method => Empties(method) && !method.IsVirtual).ToList();
            return type.Methods.Where(method => method.HasBody && !helpers.Contains(method) && !Fills(method)
                    && (Empties(method) || method.Body.Instructions.Any(step => step.Operand is MethodReference called && helpers.Any(helper => helper.FullName == called.FullName))))
                .Select(method => method.Name).ToList();
        }

        private static bool Puts(Instruction step, string field) => step.OpCode == OpCodes.Stfld && step.Operand is FieldReference to && to.Name == field;

        private static bool IsArcana(TypeDefinition type)
        {
            for (var one = type; one != null; one = one.BaseType as TypeDefinition) if (one.Name == "SkillState") return type.Name != "SkillState";
            return false;
        }

        private static bool AsksForAPlace(MethodDefinition method, int depth, HashSet<string> seen)
        {
            if (!method.HasBody || depth > Deep || !seen.Add(method.FullName)) return false;
            foreach (var step in method.Body.Instructions)
            {
                // What the thing hangs on: whoever lets go of it leaves it at that one's place.
                if (step.OpCode == OpCodes.Ldfld && step.Operand is FieldReference field && (field.FieldType.Name == "FollowTransform" || field.Name == "attackOriginTrans")) return true;
                if (step.OpCode == OpCodes.Ldftn || step.OpCode == OpCodes.Ldvirtftn || !(step.Operand is MethodReference called)) continue; // a handler that is taken off
                if (called.Name == "get_position" && (called.DeclaringType.Name is "Transform" or "Rigidbody2D")) return true;
                if (called is MethodDefinition own && !own.IsConstructor && AsksForAPlace(own, depth + 1, seen)) return true;
            }
            return false;
        }
    }
}
