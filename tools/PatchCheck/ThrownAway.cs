using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // The game can throw the rooms of a floor away and build them anew, without a scene load. What the host told of the first rooms then stayed with the guests, and they looked for three
    // icicles that never stood there (chest-sync 2026-12-30_20-19-09). So whoever tells the guests at a scene load that a new floor begins tells it in OnLayoutAgain too, or stands here.
    internal static class ThrownAway
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "BossDuel", "a duel is in a boss room, and its phase does not hang on the rooms of a floor" },
            { "ChestSyncPatch", "it tells of chests only when the floor is done (OnLevelGenerated), and leaves out those whose room is gone" },
            { "FloorLootSync", "loot lies in the pool of the game, which outlives the rooms: the host has it still" },
        };

        private static bool Sends(TypeDefinition type, string hook)
        {
            var open = new Queue<MethodDefinition>(type.Methods.Where(one => one.Name == hook));
            var seen = new HashSet<string>();
            while (open.Count > 0)
            {
                var method = open.Dequeue();
                if (!seen.Add(method.FullName) || !method.HasBody) continue;
                foreach (var called in method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>())
                {
                    if (called.Name == "SendMsg" && called.DeclaringType.Name == "NetManager") return true;
                    if (called.DeclaringType.FullName == type.FullName) foreach (var own in type.Methods.Where(one => one.FullName == called.FullName)) open.Enqueue(own);
                }
            }
            return false;
        }

        internal static List<string> Faults(string dll)
        {
            var types = Opened.Of(dll).GetTypes().Where(type => !type.FullName.Contains(".AutoTest.")).ToList();
            var tell = new HashSet<string>(types.Where(type => Sends(type, "OnSceneLoaded")).Select(type => type.Name));
            var again = new HashSet<string>(types.Where(type => Sends(type, "OnLayoutAgain")).Select(type => type.Name));
            Console.WriteLine($"{tell.Count} classes tell the guests of a new floor, {again.Count} of them also as its rooms are built anew");
            if (tell.Count == 0) return new List<string> { "no class tells of a new floor: tools/PatchCheck/ThrownAway.cs looks for the wrong thing" };
            return Compare(tell, again, Left.Keys);
        }

        private static List<string> Compare(ICollection<string> tell, ICollection<string> again, ICollection<string> left) =>
            tell.Where(one => !again.Contains(one) && !left.Contains(one))
                .Select(one => $"{one}.OnSceneLoaded tells the guests of a new floor, and nothing does as the game builds its rooms anew: add OnLayoutAgain, or say in tools/PatchCheck/ThrownAway.cs why not")
                .Concat(left.Where(one => !tell.Contains(one) || again.Contains(one)).Select(one => $"{one} needs no reason: take it out of tools/PatchCheck/ThrownAway.cs")).ToList();

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            string[] both = { "A", "B" }, one = { "A" }, none = new string[0];
            if (Compare(both, one, new[] { "B" }).Count != 0) return "that a class with a reason is let off";
            if (Compare(both, one, none).Count != 1) return "a class that tells of a new floor and not of rooms that are built anew";
            return Compare(one, one, one).Count == 1 ? null : "a reason that is not needed any more";
        }
    }
}
