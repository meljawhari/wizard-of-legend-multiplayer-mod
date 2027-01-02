using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // Every method of the game that changes a wizard's signature meter is in MeterFills.Relics, so that on a guest only the host's number counts, or here with
    // the reason. Blows had been looked after first and the relics missed: their charge was counted twice on a guest.
    internal static class Meters
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "Health: HandleOverdriveProgress", "blows: OwnActionPrediction.AfterFilling" },
            { "OverdriveRegenZone: OnTriggerStay2D", "the arena's zone: SignatureZone.HostCharges" },
            { "ManaPowerup: OnTriggerStay2D", "the orb of the own room and the hub: on a guest FloorLootSync.ManaPrefix keeps it from filling anything" },
            { "BossRoomEventHandler+<StartPvP>c__Iterator2: MoveNext", "empties it for a duel, on every screen" },
            { "Player: ForceOverdriveExpire", "empties it: with its use, or when ApplyCharge takes one back" },
            { "Player: HandleOverdrive", "its use and its running out: OwnActionPrediction.BeforeSignature, and the host's number after that" },
            { "Player: ResetPlayer", "empties it for a new run, on every screen" },
        };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var list = mod.GetType("WolMultiplayer.MeterFills", true).GetField("Relics", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("MeterFills", "Relics");
            var hosts = new HashSet<string>((string[])list.GetValue(null));
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.GetTypes())
                foreach (var method in type.Methods)
                    if (method.HasBody && method.Body.Instructions.Any(step =>
                        step.Operand is MethodReference called && called.Name == "set_OverdriveProgress" && called.DeclaringType.Name == "Player"))
                        found.Add(type.FullName.Replace('/', '+') + ": " + method.Name);

            var faults = found.Where(one => !hosts.Contains(one) && !Left.ContainsKey(one)).OrderBy(one => one)
                .Select(one => $"{one} changes the signature meter: add it to MeterFills.Relics, or to tools/PatchCheck/Meters.cs with the reason why a guest may").ToList();
            faults.AddRange(Left.Keys.Concat(hosts).Where(one => !found.Contains(one)).Select(one => $"{one} does not change the signature meter: take it off the list (MeterFills.Relics, tools/PatchCheck/Meters.cs)"));
            faults.AddRange(Left.Keys.Where(hosts.Contains).Select(one => $"{one} is in MeterFills.Relics: take it off the list in tools/PatchCheck/Meters.cs"));
            if (found.Count == 0) faults.Add("no method that changes the signature meter was found: tools/PatchCheck/Meters.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} methods that change the signature meter: {found.Count(hosts.Contains)} of relics, {found.Count(Left.ContainsKey)} left with a reason");
            return faults;
        }
    }
}
