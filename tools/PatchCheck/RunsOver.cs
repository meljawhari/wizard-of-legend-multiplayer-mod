using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // GameController.AllPlayersDead says "the run is over" in a session (Spectate.AllDeadPrefix), and not "nobody stands": while one can still get up it is false. The copies of the
    // bosses took it for the second and went on at a fallen wizard (soak-coop-3p 2026-12-29_07-31-13, 816.8 s: 30 waves on each guest, 1 on the host). So whoever asks it stands
    // here with what is meant. Who wants to know whether anybody can be a target asks EnemyTarget.NobodyStands.
    internal static class RunsOver
    {
        private static readonly Dictionary<string, string> Means = new Dictionary<string, string>
        {
            { "Spectate.Lead", "the host ends the run" },
            { "RunOverWait.PauseRefused", "the pause menu at the end of a run, in the game's place" },
            { "EnemyPuppets.TargetPrefix", "the run is over, and was in the moment that the copy shows; before that the host's word says it, as these enemies store that they found nobody" },
        };

        internal static List<string> Faults(string dll)
        {
            var mod = Opened.Of(dll);
            var asks = new HashSet<string>(mod.GetTypes().Where(type => !type.FullName.Contains(".AutoTest.")).SelectMany(type => type.Methods).Where(one => one.HasBody && one.Body.Instructions.Any(op =>
                op.Operand is MethodReference called && called.Name == "AllPlayersDead" && called.DeclaringType.Name == "GameController")).Select(one => one.DeclaringType.Name + "." + one.Name));
            Console.WriteLine($"{asks.Count} methods ask whether the run is over");
            return asks.Where(one => !Means.ContainsKey(one)).Select(one =>
                    $"{one} asks GameController.AllPlayersDead, which means in a session that the run is over: ask EnemyTarget.NobodyStands, or say in tools/PatchCheck/RunsOver.cs what it means there")
                .Concat(Means.Keys.Where(one => !asks.Contains(one)).Select(one => $"{one} does not ask GameController.AllPlayersDead: take it out of tools/PatchCheck/RunsOver.cs")).ToList();
        }
    }
}
