using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Somebody who joins, or comes back, is told what stands around a wizard or on the floor for a while yet (StandingThings.cs), and which relics work for a
    // moment (TimedRelics.cs). The mod finds the things by itself. Here is that it can: every kind that strikes and has a clock is one that a guest can make,
    // or is left with a reason; the same for every relic with a clock of two seconds or more.
    internal static class Standing
    {
        private const float Long = 2f;
        private const string OfTheFloor = "the floor's own, not somebody's: it comes with the floor, and TrapClockSync and HazardRoomSync tell when it acts";

        private static readonly Dictionary<string, string> LeftKinds = new Dictionary<string, string>
        {
            { "BoltRush", "no code of the game creates its arcana (coverage/touch.tsv)" },
            { "Earthquake", "over within a second" },
            { "ElementalBurst", "over within a second, and only the base of the bursts that are made" },
            { "FloorSpike", OfTheFloor },
            { "Hazard", OfTheFloor },
            { "HazardAir", OfTheFloor },
            { "HazardBoulderDrop", OfTheFloor },
            { "HazardEarth", OfTheFloor },
            { "HazardFire", OfTheFloor },
            { "HazardFireWall", OfTheFloor },
            { "HazardIce", OfTheFloor },
            { "HazardIceShard", OfTheFloor },
            { "HazardSpikeWall", OfTheFloor },
        };

        // Entities: enemies, wizards, bosses and what WizardHelpers names come with a number of their own. These do not, and the kinds above leave them out.
        private static readonly string[] Numbered = { "Player", "Enemy", "Boss", "BasicMinion", "Seeker", "Turret", "Snowman", "ChargeFamiliar" };

        // Those that strike and have no clock among their own fields. A clone of a dash kept it in its states, and nobody noticed that it was left out.
        private static readonly Dictionary<string, string> LeftClockless = new Dictionary<string, string>
        {
            { "AttackGeneric", "on for one frame or some seconds, and nothing in the game calls that" },
            { "AttackOrb", "made in the Start of its enemy (OrbRevolveFamiliar), so it comes with that" },
            { "ChaosDashAttack", "the blow of a clone, for the 0.15 s of its dash" },
            { "ChaosDrop", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "ChaosDropClone", "the same clone with one cast to do, and no waiting: it ends with that cast" },
            { "ChaosLungeClone", "the same" },
            { "DragonGrade", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "EarthSpikeBall", "nothing in the game makes one" },
            { "IceFist", "nothing in the game makes one" },
            { "FireBlast", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "FlameSwing", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "FrostBlast", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "FrostNova", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "IceBomb", "1.5 s from the drop to the burst" },
            { "IceSword", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "LanceStrike", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "LightningStrike", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "LightningSword", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "ShockWhip", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "VinePull", "one blow; its picture ends it, or the state of the caster (read in the code, how long the picture runs was not measured)" },
            { "NegateProjectiles", "part of a shield or a wall of water, and comes with it" },
            { "NegateWaves", "part of an Aqua Bubble, and comes with it" },
            { "ProjectileNegator", "nothing in the game turns one on" },
        };

        private static readonly Dictionary<string, string> LeftEntities = new Dictionary<string, string>
        {
            { "ChessPiece", "made for one attack and gone with it, and that attack is over before the guest has looked around" },
            { "DecoyDash", "three seconds; whom enemies go for is the host's word, so it would only be a picture for the moment in which somebody arrives" },
            { "Ghost", "the ghosts of fallen wizards are told by FallenState and PlayerState (SpectatePatch.cs)" },
            { "IceDecoy", "1.5 s after a dash, 3 s as the bait of a shark; the same" },
            { "KnockbackWall", "a wall of the earth boss: EarthBossWallWaveState.SummonWall gives it 1.5 s" },
            { "PhantomArcher", "made for one attack and gone with it, and that attack is over before the guest has looked around" },
            { "PhantomKnight", "made for one attack and gone with it, and that attack is over before the guest has looked around" },
            { "PhantomLancer", "made for one attack and gone with it, and that attack is over before the guest has looked around" },
            { "PhantomMage", "made for one attack and gone with it, and that attack is over before the guest has looked around" },
            { "PhantomOrb", "made for one attack and gone with it, and that attack is over before the guest has looked around" },
            { "PhantomRogue", "made for one attack and gone with it, and that attack is over before the guest has looked around" },
            { "PhantomSummoner", "made for one attack and gone with it, and that attack is over before the guest has looked around" },
            { "Shark", "a second; it comes out of the bait" },
        };

        private static readonly Dictionary<string, string> LeftRelics = new Dictionary<string, string>
        {
            { "BaseJumpSkillDamageUp", "counts the leaps of the last five seconds for more damage, and the damage is the host's" },
            { "BuffOnTakeNoDamage", "its time without a blow begins anew as it is put on, and it gets there a little later; what it gives is counted on the host" },
            { "BurstOnDotItem", "three seconds between two bursts, over before the guest has looked around; the damage is the host's" },
            { "DamageUpWithMapReveal", "waits two seconds before it counts the map anew, on each screen by itself" },
            { "DeathProofCrown", "nobody falls but by the host's word; the health that it gives back is the host's" },
            { "IgnoreDeathChance", "nobody falls but by the host's word" },
            { "IncreaseWaveSize", "for the next cast of one arcana within five seconds; whom a wave strikes is the host's word" },
            { "LimitedGuard", "two seconds without damage, and damage is the host's; how many are left is told (RelicMemory), and the end is the host's (LastGuard)" },
            { "LoseArcanaRelicOnHurtChance", "three seconds between two throws of the dice, which only the host throws" },
            { "RetributionHeal", "a moment to strike back for health, and healing is the host's" },
        };

        internal static List<string> Faults(string dll, string managed)
        {
            HashSet<string> told = new HashSet<string>(), special = new HashSet<string>();
            var mod = Opened.Of(dll);
            {
                var table = mod.GetType("WolMultiplayer.TimedRelics")?.Methods.FirstOrDefault(m => m.Name == ".cctor") ?? throw new MissingMethodException("TimedRelics", ".cctor");
                var recipe = mod.GetType("WolMultiplayer.StandingThings")?.Methods.FirstOrDefault(m => m.Name == "RecipeOf") ?? throw new MissingMethodException("StandingThings", "RecipeOf");
                foreach (var step in recipe.Body.Instructions) // the kinds that it names
                    if (step.OpCode == OpCodes.Ldtoken && step.Operand is TypeReference named && named.Name == "ChaosClone") special.Add(named.Name);
                foreach (var step in table.Body.Instructions)
                    if (step.OpCode == OpCodes.Ldstr && ((string)step.Operand).Split(' ').Length == 3) told.Add(((string)step.Operand).Split(' ')[0]);
            }

            var faults = new List<string>();
            int kinds = 0, relics = 0, entities = 0, clockless = 0;
            var untold = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var all = game.GetTypes().ToList();
                // What an arcana makes from a field of its own, by the name of the kind.
                var byArcana = new HashSet<string>(all.Where(t => Is(t, "Player/SkillState")).SelectMany(t => t.Methods).Where(m => m.HasBody)
                    .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<GenericInstanceMethod>()
                    .Where(m => m.Name == "ChaosInst" || m.Name == "Instantiate").SelectMany(m => m.GenericArguments).Select(t => t.FullName));
                foreach (var type in all)
                {
                    if (type.IsAbstract || !IsScript(type) || Is(type, "Entity")) continue;
                    var fields = FieldsOf(type).ToList();
                    bool strikes = fields.Any(f => f.FieldType.Name == "Attack" || (f.FieldType.Name == "String" && f.Name.StartsWith("skillCat", StringComparison.Ordinal)));
                    if (!strikes) continue;
                    if (!fields.Any(IsClock))
                    {
                        clockless++;
                        if (special.Contains(type.Name)) continue;
                        untold.Add(type.Name);
                        if (!LeftClockless.ContainsKey(type.Name))
                            faults.Add($"a {type.Name} strikes and has no clock of its own: how long does it stand? Tell it as StandingThings tells the clone of a dash, or give the reason in tools/PatchCheck/Standing.cs (LeftClockless)");
                        continue;
                    }
                    kinds++;
                    if (Up(type).Any(t => t.Properties.Any(IsPrefab) || byArcana.Contains(t.FullName))) continue;
                    untold.Add(type.Name);
                    if (!LeftKinds.ContainsKey(type.Name))
                        faults.Add($"a {type.Name} that stands cannot be made for somebody who joins: see StandingThings.PrefabOf, or give the reason in tools/PatchCheck/Standing.cs");
                }
                foreach (var type in all)
                {
                    if (type.IsAbstract || type.FullName == "Entity" || !Is(type, "Entity") || Numbered.Any(one => Is(type, one))) continue;
                    // The others are props, which come with the floor, and ProjectileFamiliar, which nothing in the game makes.
                    if (!byArcana.Contains(type.FullName) && !Up(type).Where(t => t.FullName != "Entity" && t.FullName != "Destructible").SelectMany(t => t.Fields).Any(f => !f.IsStatic && IsClock(f))) continue;
                    entities++;
                    untold.Add(type.Name);
                    if (!LeftEntities.ContainsKey(type.Name))
                        faults.Add($"nobody who joins is told of a {type.Name} that stands: tell it, or give the reason in tools/PatchCheck/Standing.cs (LeftEntities)");
                }
                foreach (var type in all)
                {
                    if (!Is(type, "Item") || !type.Methods.Any(m => m.HasBody && Delays(m).Any(sec => sec >= Long))) continue;
                    relics++;
                    if (told.Contains(type.Name)) continue;
                    untold.Add(type.Name);
                    if (!LeftRelics.ContainsKey(type.Name))
                        faults.Add($"nobody who joins is told that {type.Name} works for a while: add it to TimedRelics.cs, or to tools/PatchCheck/Standing.cs with the reason");
                }
            }
            faults.AddRange(LeftKinds.Keys.Concat(LeftRelics.Keys).Concat(LeftEntities.Keys).Concat(LeftClockless.Keys).Where(one => !untold.Contains(one)).Select(one => $"{one} is told, or has no such clock: take it off the list in tools/PatchCheck/Standing.cs"));
            if (special.Count == 0 || clockless < 10 || kinds < 100 || entities < 10 || relics < 8 || told.Count < 5) faults.Add($"{kinds} kinds and {relics} relics found: tools/PatchCheck/Standing.cs looks for the wrong thing");
            Console.WriteLine($"{kinds} kinds that stand and strike: {kinds - LeftKinds.Count} can be made for who joins, {LeftKinds.Count} left with a reason; {clockless} without a clock: {special.Count} told, the others with a reason; {entities} entities without a number, each with its reason; {relics} relics with a clock of {Long:F0} s or more: {told.Count} told, {LeftRelics.Count} left with a reason");
            return faults;
        }

        private static bool IsPrefab(PropertyDefinition one) => one.Name == "Prefab" && one.GetMethod != null && one.GetMethod.IsStatic && one.PropertyType.Name == "GameObject";

        // The times that clocks of the relic are made with.
        private static IEnumerable<float> Delays(MethodDefinition method)
        {
            if (!method.IsConstructor) yield break;
            for (var step = method.Body.Instructions[0]; step != null; step = step.Next)
                if (step.OpCode == OpCodes.Newobj && step.Operand is MethodReference made && made.DeclaringType.Name == "ChaosQuickStopwatch")
                {
                    if (step.Previous.OpCode == OpCodes.Ldc_R4) yield return (float)step.Previous.Operand;
                    else if (step.Previous.Operand is FieldReference) yield return float.MaxValue; // a number of its own: look at it
                }
        }

        private static bool IsClock(FieldDefinition field) => field.FieldType.Name == "ChaosQuickStopwatch"
            || (field.FieldType.Name == "Int32" && field.Name.EndsWith("topwatchID", StringComparison.Ordinal));

        private static IEnumerable<FieldDefinition> FieldsOf(TypeDefinition type) => Up(type).SelectMany(t => t.Fields).Where(f => !f.IsStatic);

        private static IEnumerable<TypeDefinition> Up(TypeDefinition type)
        {
            for (var up = type; up != null; up = up.BaseType as TypeDefinition) yield return up;
        }

        private static bool Is(TypeDefinition type, string parent) => Up(type).Any(t => t.FullName == parent);

        private static bool IsScript(TypeDefinition type) => Up(type).Any(t => t.BaseType != null && t.BaseType.FullName == "UnityEngine.MonoBehaviour");
    }
}
