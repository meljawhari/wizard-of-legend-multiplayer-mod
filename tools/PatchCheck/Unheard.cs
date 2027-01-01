using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A state of an enemy or a helper that begins and ends between two messages, 50 ms apart, is told to guests only if EnemyStateSync.ShowsAtOnce or ShowedMore says so. Of others each author
    // found one at a time: a relic's familiar wound up on the host alone (cut-charge 2026-12-30_13-04-26, 42.87 s), an orb that lived 17 ms was heard by nobody else (rooms-earth-1
    // 2026-12-28_01-35-12, 119.5 s). So every state that sounds, or lets out sparks, a shot or a line, as it is entered or in its Update has a row in coverage/unheard.tsv.
    // Which are told without a row is read from the mod's code, EnemyStateSync.ToldOnceItRan. Until ZONEUNHEARD a list written here said that the attacks of zone enemies and minions always
    // are, and they were not before their first part: the drill of a thunder zone enemy (playthrough-air 2026-12-30_15-03-18, 416.88 s).
    internal static class Unheard
    {
        private const string List = "coverage/unheard.tsv", Rule = "ShowsAtOnce"; // the state, kind, why
        private const string Rules = "tools/SyncCompare/ToldHowever.cs", ShootsLater = "TurretAttack"; // of a turret and a plant, which wait first
        private static readonly string[] Kinds = { "kept", "told", "later", "no" };
        private static readonly string[] Streamed = { "Enemy", "BasicMinion", "ChargeFamiliar", "ProjectileFamiliar", "Turret" };
        internal const int Deepest = 4;

        internal static List<string> Faults(string dll, string managed)
        {
            if (FindsFaults() is string blind) return new List<string> { "PatchCheck does not notice " + blind };
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            using (var mod = ModuleDefinition.ReadModule(dll))
            {
                var rule = mod.GetType("WolMultiplayer.Network.EnemyStateSync")?.Methods.FirstOrDefault(one => one.Name == Rule);
                if (rule == null) return new List<string> { "EnemyStateSync." + Rule + " is not there" };
                var kept = rule.Body.Instructions.Where(one => one.OpCode == OpCodes.Isinst).Select(one => ((TypeReference)one.Operand).FullName).ToList();
                List<string> Named(string type, params string[] methods) => methods.SelectMany(method => mod.GetType(type)?.Methods.FirstOrDefault(one => one.Name == method)?.Body.Instructions
                    .Where(one => one.OpCode == OpCodes.Isinst).Select(one => ((TypeReference)one.Operand).FullName) ?? new string[0]).ToList();
                // Told once they ran; of those, not before a shot is there; told only from their first part on.
                var ran = Named("WolMultiplayer.Network.EnemyStateSync", "ToldOnceItRan");
                var notYet = Named("WolMultiplayer.ArcherVolley", "CameToNothing");
                var byParts = Named("WolMultiplayer.AttackBeats", "NothingYet", "IsMinions");
                if (ran.Count == 0 || notYet.Count == 0 || byParts.Count < 2) return new List<string> { "PatchCheck does not find any more which attacks EnemyStateSync.ShowedMore tells of" };
                bool Is(TypeDefinition type, ICollection<string> of) => Chain(type).Any(one => of.Contains(one.FullName));
                bool ShowsIn(TypeDefinition type, string method) => Shows(type, Find(type, method, 0), 0, new HashSet<string>());
                var all = game.GetTypes().Where(type => type.IsNested && !type.IsAbstract && IsStreamed(type) && IsState(type) && !Comes(type.Name)).ToList();
                var atOnce = all.Where(type => ShowsIn(type, "OnEnter")).ToList();
                var states = all.Where(type => atOnce.Contains(type) ? !Is(type, ran) || Is(type, notYet) : !Is(type, ran) && ShowsIn(type, "Update")).Select(type => type.FullName).ToList();
                var tooLate = atOnce.Where(type => Is(type, byParts)).Select(type => type.FullName).ToList();
                var swings = game.Types.SelectMany(type => type.Methods).Where(one => one.Name == "InitAudio" && one.HasBody)
                    .SelectMany(one => one.Body.Instructions.Where(set => set.OpCode == OpCodes.Stfld && ((FieldReference)set.Operand).Name == "attackAudioID" && set.Previous.OpCode == OpCodes.Ldstr))
                    .Select(set => (string)set.Previous.Operand).Where(sound => sound != ShootsLater).Distinct().ToList();
                if (swings.Count < 5) return new List<string> { "PatchCheck does not find the sounds of the enemies' swings any more" };
                string rules = File.ReadAllText(Rules);
                var begins = atOnce.Where(type => kept.Contains(type.FullName) && !Is(type, ran)).SelectMany(type => Sounds(type, Find(type, "OnEnter", 0), 0, new HashSet<string>())).Distinct().ToList();
                if (begins.Count < 5) return new List<string> { "PatchCheck does not find the sounds with which attacks begin any more" };
                return Compare(states, rows, kept, tooLate).Concat(swings.Concat(begins).Distinct().Where(sound => !rules.Contains("\"" + sound + "\""))
                    .Select(sound => $"{Rules}: {sound}, with which an attack begins, is not in ToldHoweverShort, so nobody would notice that guests do not hear it")).ToList();
            }
        }

        internal static bool IsStreamed(TypeDefinition state) => Chain(state.DeclaringType).Any(one => Streamed.Contains(one.FullName));
        internal static bool IsState(TypeDefinition type) => Chain(type).Any(one => one.BaseType != null && one.BaseType.Name == "State`1");

        // By a blow, a death, ice or a fall: each has a word of its own.
        internal static bool Comes(string state) => new[] { "DeadState", "HurtState", "FrozenState", "FallState" }.Any(end => state.EndsWith(end, StringComparison.Ordinal));

        internal static IEnumerable<TypeDefinition> Chain(TypeDefinition type)
        {
            for (var one = type; one != null; one = one.BaseType != null && one.BaseType.Scope == type.Module ? one.BaseType.Resolve() : null) yield return one;
        }

        internal static MethodDefinition? Find(TypeDefinition type, string name, int parameters) =>
            Chain(type).SelectMany(one => one.Methods).FirstOrDefault(one => one.Name == name && one.Parameters.Count == parameters);

        internal static bool IsShown(MethodReference called) =>
            called.DeclaringType.Name == "SoundManager" && called.Name.StartsWith("Play", StringComparison.Ordinal) || called.DeclaringType.Name == "TargetLine" && called.Name == "IsVisible"
            || called.DeclaringType.Name == "ParticleSystem" && called.Name == "Play" || called.Name.Contains("Emit") || called.Name == "ChaosInst" || called.Name == "Instantiate" || called.Name == "GetPoolItem"
            || called.Name.StartsWith("Spawn", StringComparison.Ordinal) || called.Name.StartsWith("Create", StringComparison.Ordinal);

        private static bool Shows(TypeDefinition state, MethodDefinition? method, int depth, HashSet<string> seen)
        {
            if (method == null || !method.HasBody || depth > Deepest || !seen.Add(method.FullName)) return false;
            foreach (var one in method.Body.Instructions)
            {
                if (!(one.Operand is MethodReference called) || one.OpCode == OpCodes.Ldftn) continue; // that one is set down for later: an earth minion's landing
                if (IsShown(called)) return true;
                if (Own(state, called, one.OpCode == OpCodes.Callvirt) is MethodDefinition its && Shows(state, its, depth + 1, seen)) return true;
            }
            return false;
        }

        // The names of the sounds that begin there. One that is put together as the game runs has none here.
        private static IEnumerable<string> Sounds(TypeDefinition state, MethodDefinition? method, int depth, HashSet<string> seen)
        {
            if (method == null || !method.HasBody || depth > Deepest || !seen.Add(method.FullName)) yield break;
            string text = "";
            foreach (var one in method.Body.Instructions)
            {
                if (one.OpCode == OpCodes.Ldstr) text = (string)one.Operand;
                if (!(one.Operand is MethodReference called) || one.OpCode == OpCodes.Ldftn) continue;
                if (called.DeclaringType.Name == "SoundManager" && called.Name.StartsWith("Play", StringComparison.Ordinal))
                {
                    if (text != "") yield return text;
                    text = "";
                }
                else if (Own(state, called, one.OpCode == OpCodes.Callvirt) is MethodDefinition its)
                    foreach (string more in Sounds(state, its, depth + 1, seen)) yield return more;
            }
        }

        /// <summary>The method of the state or of its enemy that is called here, null: another's.</summary>
        internal static MethodDefinition? Own(TypeDefinition state, MethodReference called, bool isVirtual)
        {
            var its = called.DeclaringType.Scope == state.Module ? called.Resolve() : null;
            if (its == null) return null;
            var of = Chain(state).Contains(its.DeclaringType) ? state : Chain(state.DeclaringType).Contains(its.DeclaringType) ? state.DeclaringType : null;
            return of == null ? null : isVirtual ? Find(of, its.Name, its.Parameters.Count) ?? its : its;
        }

        internal static List<string> Compare(ICollection<string> states, List<string[]> rows, ICollection<string> kept, ICollection<string> tooLate)
        {
            var faults = states.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} sounds or shows something, and {List} does not say how guests learn of it if it is over before the next message").ToList();
            foreach (var row in rows)
                if (!states.Contains(row[0])) faults.Add($"{List}: {row[0]} is no such state");
                else if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs {string.Join(", ", Kinds)}, and why");
                else if (tooLate.Contains(row[0]) && row[1] != "kept") faults.Add($"{List}: {row[0]} sounds or shows something as it is entered, and AttackBeats.NothingYet leaves it untold before its first part: it has to be kept");
                else if (row[1] == "kept" && !kept.Contains(row[0])) faults.Add($"{List}: {row[0]} is not in EnemyStateSync.{Rule}");
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            const string Orb = "Orb/AttackState";
            var row = new List<string[]> { new[] { Orb, "kept", "it sounds as it winds up" } };
            string[] its = { Orb }, none = new string[0];
            if (Compare(its, row, its, its).Count != 0) return "that a state with its row is right";
            if (Compare(its, new List<string[]>(), its, none).Count != 1) return "a state without a row";
            if (Compare(its, row, none, none).Count != 1) return "a row that says kept, and the mod does not keep it";
            if (Compare(its, new List<string[]> { new[] { Orb, "later" } }, none, none).Count != 1) return "a row without a reason";
            var told = new List<string[]> { new[] { Orb, "told", "by its first part, it is said" } };
            if (Compare(its, told, none, none).Count != 0 || Compare(its, told, none, its).Count != 1) return "an attack that sounds as it begins and is told only from its first part on";
            return Compare(none, row, its, none).Count == 1 ? null : "a row for what is no such state";
        }
    }
}
