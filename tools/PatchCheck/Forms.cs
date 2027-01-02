using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // An arcana or what it made can be an upgraded one or that of a signature: it strikes more often, stays longer or is bigger. Where the mod says so itself, the answer must come with the host's
    // word, or from the very cast or thing that the word is about. GripSync took it from a note of its own wave, which had not begun when the word came first: a rock that struck every 0.5 s
    // and not every 0.375, and broke 1.1 s early (spells-earth+fps120 2026-12-31_21-10-11). So each method that gives a form stands here with where it has it from.
    internal static class Forms
    {
        private static readonly string[] Fields = { "isEmpowered", "isUltimate" };
        private const string Setter = "SetEmpowered";

        private static readonly Dictionary<string, string> From = new Dictionary<string, string>
        {
            { "FanShots.ShootLate", "as the game: every bolt that a ball shoots is one (ThunderFanBall.ShootThunderFan)" },
            { "FarBursts.BurstOf", "from the shot that ended here" },
            { "GripSync.MakeRock", "the host says it (TargetCaught.Upgraded)" },
            { "InReach.InItsForm", "only the signature of the ice waves aims at somebody (SummonIceWaveState.SetUltVars), and only those are made up for" },
            { "LateBursts.FalconSpent", "from the very falcon that was spent here, and given back with its number at the host's word" },
            { "LateMeets.GiveFormBack", "the form that it had before" },
            { "LateMeets.InItsForm", "the form that it had before" },
            { "LateMeets.TakeForm", "of the cast that the word names: it waits until that has begun here (ArcanaMeets.FollowCast)" },
            { "PlayerConfigSync.GiveArcana", "taken from one that this wizard no longer has" },
            { "PlayerConfigSync.SetUpgraded", "the host says it (PlayerConfig)" },
            { "ShotTakeBack.Patch", "only takes it away: what goes out by the host's word makes no burst of an upgraded one" },
            { "StoreStockSync.SetUpCard", "the host says it (StoreStock)" },
            { "WizardHelpers.CreateMinion", "the host says it (EntitySpawn)" },
            { "WizardHelpers.CreateSeeker", "the host says it (EntitySpawn)" },
            { "WallGaps.MakeAt", "of the cast that the gap was kept for" },
        };

        internal static List<string> Faults(string dll, string game)
        {
            var writes = new HashSet<string>();
            using (var resolver = new DefaultAssemblyResolver())
            {
                resolver.AddSearchDirectory(System.IO.Path.GetDirectoryName(game));
                using (var mod = ModuleDefinition.ReadModule(dll, new ReaderParameters { AssemblyResolver = resolver }))
                    foreach (var type in mod.GetTypes().Where(type => !Growing.ForTests(type)))
                        foreach (var method in type.Methods.Where(method => method.HasBody && method.Body.Instructions.Any(GivesForm)))
                            writes.Add(NameOf(type, method));
            }
            var faults = writes.Where(one => !From.ContainsKey(one)).OrderBy(one => one)
                .Select(one => $"{one} makes an arcana, or what it made, an upgraded one or a signature's: take that from the host's word or from the very cast that the word names, never from what this screen "
                    + "saw last, and say in tools/PatchCheck/Forms.cs where it comes from").ToList();
            faults.AddRange(From.Keys.Where(one => !writes.Contains(one)).Select(one => $"{one} no longer gives a form: take it out of tools/PatchCheck/Forms.cs"));
            Console.WriteLine($"{writes.Count} methods of the mod say whether something is an upgraded one or a signature's, {From.Count} with where they have it from");
            return faults;
        }

        private static bool GivesForm(Instruction step) =>
            step.Operand is FieldReference field && ByAddress.IsWritten(step) && Fields.Contains(field.Name) && OfTheGame(field.DeclaringType)
            || (step.OpCode == OpCodes.Call || step.OpCode == OpCodes.Callvirt) && step.Operand is MethodReference called && called.Name == Setter && OfTheGame(called.DeclaringType);

        private static bool OfTheGame(TypeReference type) => type.Scope.Name.StartsWith("Assembly-CSharp", StringComparison.Ordinal);

        // What the compiler made of a lambda or a local method belongs to the method around it: "<BurstOf>b__3".
        private static string NameOf(TypeDefinition type, MethodDefinition method)
        {
            var outer = type;
            while (outer.DeclaringType != null && outer.Name.StartsWith("<", StringComparison.Ordinal)) outer = outer.DeclaringType;
            string name = method.Name.StartsWith("<", StringComparison.Ordinal) ? method.Name.Substring(1, method.Name.IndexOf('>') - 1) : method.Name;
            return outer.Name + "." + name;
        }
    }
}
