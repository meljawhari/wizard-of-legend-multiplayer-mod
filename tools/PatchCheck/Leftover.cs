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
    // What an arcana makes stays on a guest when the host refused the cast, unless a table takes it back: RefusedThings.Makers, or CastThings.Makers for what it lets go of.
    // The wings of a Frost Wing Dash have no blow of their own and were in neither; they burst there by themselves (moments-versus 2026-12-29_03-08-54, 55.5 s).
    // So every thing that a state of the wizard makes is in one of them, or here with the reason.
    internal static class Leftover
    {
        private const string Glow = "sits on the wizard, and the state or the buff puts it out", Puff = "a picture that plays once and goes";

        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "BerserkState ParticleEffect", Glow }, { "UseAquaCooling ParticleEffect", Glow }, { "UseWindDefense ParticleEffect", Glow }, { "FlameStrikeBasic ParticleEffect", Glow },
            { "FreezingLungeState SnowTrail", Puff }, { "UseBlazingBlitz FireBurst", Puff }, { "UseFlameLeap FireRapidEffect", Puff }, { "UseFlameWolf FlameWolfEffect", Puff },
            { "UseHeroicLeap Animator", Puff }, { "UseWindSlam Animator", Puff },
            { "PlayerTeleToLocState FallMoveEffect", "no cast: a wizard that is moved" },
            { "UseAirTrailState Transform", "its AirTrail is in RefusedThings.Makers; the call only asks for the body" },
            { "UseShockSpin Transform", "the state takes it away as it ends" },
        };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var named = new HashSet<string>(); // "state kind" and "state method"
            const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            foreach (object row in (IEnumerable)mod.GetType("WolMultiplayer.RefusedThings", true).GetField("Makers", All)!.GetValue(null)!)
            {
                var state = (Type)row.GetType().GetField("State", All)!.GetValue(row)!;
                foreach (var kind in (Type[])row.GetType().GetField("Makes", All)!.GetValue(row)!) named.Add(state.Name + " " + kind.Name);
            }
            int fromTable = named.Count;
            foreach (string row in (string[])mod.GetType("WolMultiplayer.CastThings", true).GetField("Makers", All)!.GetValue(null)!)
                named.Add(string.Join(" ", row.Split(' ').Take(2).ToArray()));

            var shot = AccessTools.TypeByName("Projectile");
            var attack = AccessTools.TypeByName("Attack");
            // RefusedAttacks ends every attack of a refused cast, whatever carries it.
            bool Strikes(Type its)
            {
                for (Type? up = its; up != null && up != typeof(object); up = up.BaseType)
                    if (attack.IsAssignableFrom(up) || up.GetFields(All | BindingFlags.DeclaredOnly).Any(field => attack.IsAssignableFrom(field.FieldType))) return true;
                return false;
            }
            var faults = new List<string>();
            var found = new HashSet<string>();
            int made = 0;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.GetTypes())
            {
                var state = type;
                while (state.DeclaringType != null && state.DeclaringType.Name != "Player") state = state.DeclaringType;
                if (state.DeclaringType == null || state.Name == "SkillState") continue;
                foreach (var method in type.Methods.Where(m => m.HasBody))
                    foreach (var call in method.Body.Instructions.Select(i => i.Operand).OfType<GenericInstanceMethod>().Where(m => m.Name == "ChaosInst"))
                    {
                        made++;
                        string kind = call.GenericArguments[0].Name;
                        if (AccessTools.TypeByName(call.GenericArguments[0].FullName.Replace('/', '+')) is Type its && (shot.IsAssignableFrom(its) || Strikes(its))) continue; // LateShots counts the shots
                        if (named.Contains(state.Name + " " + kind) || named.Contains(state.Name + " " + method.Name)) continue;
                        found.Add(state.Name + " " + kind);
                    }
            }
            faults.AddRange(found.Where(one => !Left.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one}: an arcana makes it, and nothing takes it back when the host refused the cast: a row in RefusedThings.Makers, or here in tools/PatchCheck/Leftover.cs the reason why not"));
            faults.AddRange(Left.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} needs no reason: take it off the list in tools/PatchCheck/Leftover.cs"));
            if (made == 0 || fromTable == 0) faults.Add("nothing that an arcana makes was found: tools/PatchCheck/Leftover.cs looks for the wrong thing");
            Console.WriteLine($"{made} places where a state of the wizard makes something, {found.Count(Left.ContainsKey)} kinds left out with a reason");
            return faults;
        }
    }
}
