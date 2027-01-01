using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // The way of a cast is told and taken as the wizard goes into the arcana (SwingWays), at SkillState.OnEnter. Some arcana ask for their aim in an OnEnter of their own that never comes there:
    // a Flame Swirl went to the other side on its player's screen (moments-random-fight 2026-12-29_18-57-21, 270.3 s). So each of these is in SwingWays.BeginThemselves.
    internal static class Beginning
    {
        // Patched by name in SwingWays: the common one, the dashes and the basic arcana.
        private static readonly HashSet<string> Common = new HashSet<string> { "SkillState", "BaseDashState", "MeleeAttackState" };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var rows = (Type[])(mod.GetType("WolMultiplayer.SwingWays", true)!.GetField("BeginThemselves", All) ?? throw new MissingFieldException("SwingWays", "BeginThemselves")).GetValue(null)!;
            var known = new HashSet<string>(rows.Select(one => one.Name));
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var arcana in game.GetType("Player").NestedTypes)
            {
                var enters = arcana.Methods.FirstOrDefault(method => method.Name == "OnEnter" && method.HasBody);
                if (enters == null || Common.Contains(arcana.Name) || !Calls(enters, "BaseOnEnter")) continue;
                // Itself, or in a part of its own that it calls.
                if (Calls(enters, "GetInputVector") || arcana.Methods.Any(part => part != enters && part.HasBody && Calls(enters, part.Name) && Calls(part, "GetInputVector"))) found.Add(arcana.Name);
            }
            var faults = found.Where(one => !known.Contains(one)).Select(one => $"{one} asks for its aim past SkillState.OnEnter: add it to BeginThemselves in WolMultiplayer/SwingWays.cs").ToList();
            faults.AddRange(known.Where(one => !found.Contains(one)).Select(one => $"{one} does not ask for its aim past SkillState.OnEnter: take it out of BeginThemselves in WolMultiplayer/SwingWays.cs"));
            if (found.Count == 0) faults.Add("no arcana that begins by itself was found: tools/PatchCheck/Beginning.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} arcana ask for their aim past SkillState.OnEnter");
            return faults;
        }

        private static bool Calls(MethodDefinition method, string name) => method.Body.Instructions.Any(step => step.Operand is MethodReference called && called.Name == name);
    }
}
