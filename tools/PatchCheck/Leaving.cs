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
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                foreach (var state in game.GetType("Player").NestedTypes.Where(IsArcana))
                {
                    var exit = state.Methods.FirstOrDefault(m => m.Name == "OnExit" && m.HasBody);
                    if (exit != null && AsksForAPlace(exit, 0, new HashSet<string>())) found.Add(state.Name);
                }
                foreach (var row in table.Where(row => row.Value != ""))
                    if (game.GetType("Player/" + row.Key)?.Fields.Any(field => field.Name == row.Value) != true) faults.Add($"DashEndPlace: {row.Key} has no field {row.Value}");
            }
            faults.AddRange(found.Where(one => !table.ContainsKey(one) && !Left.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one}: asks for a place as it ends, and on a guest its wizard is elsewhere when a blow ends it: a row in DashEndPlace.Leave, or the reason in tools/PatchCheck/Leaving.cs"));
            faults.AddRange(Left.Keys.Where(one => !found.Contains(one) || table.ContainsKey(one)).Select(one => $"{one} needs no reason: take it off the list in tools/PatchCheck/Leaving.cs"));
            faults.AddRange(table.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} asks for no place as it ends: take it out of DashEndPlace.Leave"));
            Console.WriteLine($"{found.Count} arcana ask for a place as they end: {table.Count} go by the host's, {Left.Count} left out with a reason");
            return faults;
        }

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
