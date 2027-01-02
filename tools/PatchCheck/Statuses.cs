using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Somebody who joins, or comes back, has seen nothing of what began before. Every status of the game is one that the host tells them of
    // (EnemyStatusSync.KindOf), or here with the reason. The same for arcana that make a wizard stronger for a while (RefusedCasts.BuffLeft): one that makes
    // things of its own as it is cast needs more than its buff. Every method of the game that gives a status without a blow (Health does it for blows) is one that only
    // the host lets do so (EnemyStatusSync.Patch), or has its reason in Givers: a cast that the host refused, or a touch on one screen only, left the hold of a
    // Creeping Tendril on the wrong enemy, and none on the right one. An enemy under Cupid's arrow was a foe on the joiner's screen for five minutes.
    internal static class Statuses
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "BabylonScalesDotEffect", "Babylon Scales gives it while it stands there, and it lasts 2.25 s; the host says where the wizard is" },
            { "ChaosLunge/ChaosLungeDotEffect", "the marks of one lunge, gone within a moment (LungeMarks.cs)" },
        };

        private static readonly Dictionary<string, string> Givers = new Dictionary<string, string>
        {
            { "BabylonScales::ApplyDoT", "ArcanaMeets: given at the host's word, and EndScales takes back what only a guest's gave" },
            { "ChaosLunge::OnTargetEntHit", "ArcanaMeets: given at the host's word, and LungeMarks.TakeBack takes back what only a guest's gave" },
            { "Player/UseMindControlCloud::SetBuffStatus", "ArcanaMeets: given at the host's word, and TakeBack ends the charm that only a guest's gave" },
            { "MindControlOnHurt::OnTakeDamageActual", "RelicStrikes: the charm comes with the host's roll" },
            { "ChaosNullifier::OnTargetHit", "no code of the game creates its arcana" },
        };

        private static readonly Dictionary<string, string> BuffsMore = new Dictionary<string, string>
        {
            { "Player/UseChaosWeapons", "told: StandingThings makes the swords, and RefusedCasts.GoOn runs the buff" },
        };

        internal static List<string> Faults(string dll, string managed)
        {
            var told = new HashSet<string>();
            var hosts = new HashSet<string>(); // attacks whose status only the host gives
            var mod = Opened.Of(dll);
            {
                var kindOf = mod.GetType("WolMultiplayer.EnemyStatusSync")?.Methods.FirstOrDefault(m => m.Name == "KindOf")
                    ?? throw new MissingMethodException("EnemyStatusSync", "KindOf");
                foreach (var step in kindOf.Body.Instructions)
                    if (step.OpCode == OpCodes.Ldtoken && step.Operand is TypeReference type) told.Add(type.FullName);
                var patch = mod.GetType("WolMultiplayer.EnemyStatusSync").Methods.FirstOrDefault(m => m.Name == "Patch")
                    ?? throw new MissingMethodException("EnemyStatusSync", "Patch");
                foreach (var step in patch.Body.Instructions)
                    if (step.OpCode == OpCodes.Ldtoken && step.Operand is TypeReference type) hosts.Add(type.FullName);
            }
            var statuses = new HashSet<string>();
            var givers = new HashSet<string>(); // every method that gives one without a blow
            var withThings = new HashSet<string>();
            var withSound = new HashSet<string>(); // is heard as it begins
            int buffs = 0;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.GetTypes())
            {
                if (Is(type, "DoTEffect")) statuses.Add(type.FullName);
                if (Is(type, "DoTEffect") && type.Methods.Any(m => (m.Name == "Init" || m.Name == "InitDotVars") && Sounds(type, m, new HashSet<string>())))
                    withSound.Add(type.FullName);
                if (type.FullName != "Health")
                    foreach (var method in type.Methods.Where(m => m.HasBody && m.Body.Instructions.Any(Gives))) givers.Add($"{type.FullName}::{method.Name}");
                if (!Is(type, "Player/UseBuffSkill")) continue;
                buffs++;
                if (type.Methods.Any(m => m.Name == "ExecuteSkill" || m.Name == "OnEnter" || m.Name == "ActivateBuff")) withThings.Add(type.FullName);
            }

            var faults = statuses.Where(one => !told.Contains(one) && !Left.ContainsKey(one)).OrderBy(one => one)
                .Select(one => $"nobody who joins is told of a {one} that runs: add it to EnemyStatusSync.KindOf, or to tools/PatchCheck/Statuses.cs with the reason").ToList();
            faults.AddRange(Left.Keys.Where(one => !statuses.Contains(one) || told.Contains(one)).Select(one => $"{one} is no status, or is told: take it off the list in tools/PatchCheck/Statuses.cs"));
            faults.AddRange(givers.Where(one => !hosts.Contains(TypeOf(one)) && !Givers.ContainsKey(one)).OrderBy(one => one)
                .Select(one => $"{one} gives a status by its touch, on each screen by itself: add it to EnemyStatusSync.Patch, or to Givers in tools/PatchCheck/Statuses.cs with who gives it and takes it back"));
            faults.AddRange(Givers.Keys.Where(one => !givers.Contains(one) || hosts.Contains(TypeOf(one))).Select(one => $"{one} gives no status, or only the host's does: take it off Givers in tools/PatchCheck/Statuses.cs"));
            faults.AddRange(withThings.Where(one => !BuffsMore.ContainsKey(one)).Select(one => $"{one} does more than its buff as it is cast: see RefusedCasts.GoOn and tools/PatchCheck/Statuses.cs"));
            faults.AddRange(BuffsMore.Keys.Where(one => !withThings.Contains(one)).Select(one => $"{one} makes nothing of its own: take it off the list in tools/PatchCheck/Statuses.cs"));
            // One that the host only makes longer is no beginning on a guest either: EnemyStatusSync.Show leaves the sound out. Poison and chaos
            // are heard each time they are made longer (InitDotVars), on the host too: there it is left out only for one that a joiner is told of or that comes back.
            withSound.IntersectWith(told); // nobody is told of the others
            if (!withSound.SetEquals(new[] { "BurnDoTEffect", "SlowDotEffect", "PoisonDotEffect", "ChaosDotEffect" })) faults.Add($"a sound as it begins have: {string.Join(", ", withSound.ToArray())}. EnemyStatus.IsHeard and EnemyStatusSync.Sound know of the burn, the slow, the poison and the chaos only");
            if (told.Count < 6 || statuses.Count < 6 || buffs < 2 || givers.Count(one => hosts.Contains(TypeOf(one))) < 3) faults.Add("the statuses or the buffs were not found: tools/PatchCheck/Statuses.cs looks for the wrong thing");
            Console.WriteLine($"{statuses.Count} statuses: {statuses.Count(told.Contains)} told to who joins, {statuses.Count(Left.ContainsKey)} left with a reason; {givers.Count} attacks give one by touch: {givers.Count(one => hosts.Contains(TypeOf(one)))} the host's, {givers.Count(Givers.ContainsKey)} with a reason; {buffs} buffs, {withThings.Count} looked at one by one");
            return faults;
        }

        // Also by another method of the same kind: the slow's Init makes its picture, and that plays the sound. Missed until 2 Jan 2027.
        private static bool Sounds(TypeDefinition type, MethodDefinition method, HashSet<string> seen) =>
            method.HasBody && seen.Add(method.Name) && method.Body.Instructions.Any(s => s.Operand is MethodReference to
                && (to.DeclaringType.Name == "SoundManager" || to.DeclaringType.FullName == type.FullName && type.Methods.Any(m => m.Name == to.Name && Sounds(type, m, seen))));

        private static bool Gives(Instruction step) => step.Operand is MethodReference { Name: "AddDot" } to && to.DeclaringType.FullName == "DoTManager";

        private static string TypeOf(string method) => method.Substring(0, method.IndexOf("::", StringComparison.Ordinal));

        private static bool Is(TypeDefinition type, string parent)
        {
            for (var up = type.BaseType; up != null; up = (up as TypeDefinition)?.BaseType)
                if (up.FullName == parent) return true;
            return false;
        }
    }
}
