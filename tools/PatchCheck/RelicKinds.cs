using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A relic does not know the arcana of its wizard: it asks for their kind (a dash, a minion, one with charges) or changes a number that only that kind has.
    // relics-* gives every relic the same few arcana, so a relic for minions was green without a minion. Here every pair of a relic and a kind is read from the
    // game, and coverage/relic-kinds.tsv says where it is played and with which arcana, which must be of that kind.
    // Not found: relics that only change the table of numbers (StatManager), where relics-* compares every arcana of a wizard, and those that act at any cast.
    internal static class RelicKinds
    {
        internal const string List = "coverage/relic-kinds.tsv"; // relic, kind, scenario or -, arcana or -, words
        private const string Skill = "Player/SkillState", Melee = "Player/MeleeAttackState", BaseDash = "Player/BaseDashState", Charging = "Player/NegMeleeState", Minion = "Player/UseBaseMinion";

        // What of an arcana a relic reads or writes, and the kind that has it.
        private static readonly Dictionary<string, string> KindOf = new Dictionary<string, string>
        {
            { "SkillState::isBasic", "basic" }, { "SkillState::isDash", "dash" }, { "SkillState::isMovementSkill", "movement" }, { "SkillState::isJumpSkill", "jump" },
            { "SkillState::isMeleeSkill", "melee" }, { "SkillState::isProjectileSkill", "projectile" }, { "SkillState::isBuffSkill", "buff" },
            { "SkillState::isSummonSkill", "summon" }, { "SkillState::isChargeSkill", "charges" }, { "SkillState::element", "element" },
            { "SkillState::empoweredStat", "empowered" }, { "SkillState::get_IsEmpowered", "empowered" }, { "SkillState::SetEmpowered", "empowered" },
            { "SkillState::isUltimate", "ultimate" }, { "SkillState::isSignature", "signature" }, { "Player::GetSignatureSkill", "signature" },
            { "SkillState::cooldownRef", "cooldown" }, { "SkillState::IsReady", "cooldown" }, { "SkillState::StartCooldownTimer", "cooldown" },
            { "CooldownManager::LowerAllCoolDownTimers", "cooldown" }, { "CooldownManager::ResetCooldown", "cooldown" },
            { "MeleeAttackState::maxComboCount", "combo" }, { "MeleeAttackState::repeatFinalHit", "combo" }, { "MeleeAttackState::fullAutoStat", "full auto" },
            { "MeleeAttackState::autoHoldStat", "held" }, { "NegMeleeState::chargeTimeStat", "charge time" }, { "BaseDashState::forceEvadeStat", "dash" },
            { "UseBaseMinion::maxSummonStat", "minion" },
        };
        private static readonly Dictionary<string, string> TypeKind = new Dictionary<string, string> { { BaseDash, "dash" }, { Melee, "basic" }, { Charging, "charge time" }, { Minion, "minion" } };

        internal static List<string> Faults(string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var places = new DefaultAssemblyResolver();
            places.AddSearchDirectory(managed);
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll"), new ReaderParameters { AssemblyResolver = places }))
            {
                var arcana = game.GetTypes().Where(type => Is(type, Skill)).GroupBy(Relics.NameOf).ToDictionary(same => same.Key, same => same.Last());
                return Compare(Pairs(game), File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList(),
                    (id, kind) => arcana.TryGetValue(id, out var type) && Has(type, kind));
            }
        }

        internal static List<string> Compare(ICollection<string> game, ICollection<string[]> rows, Func<string, string, bool> has)
        {
            var faults = new List<string>();
            foreach (string[] row in rows.Where(row => row.Length != 5 || row[4].Trim().Length < 10)) faults.Add($"{List}: {string.Join(" ", row)}: relic, kind, scenario, arcana and words");
            var good = rows.Where(row => row.Length == 5).ToList();
            var listed = good.Select(row => row[0] + " " + row[1]).ToList();
            faults.AddRange(game.Except(listed).Select(pair => $"{List}: {pair} is missing. Say where it is played, and with which arcana of that kind"));
            faults.AddRange(listed.Except(game).Select(pair => $"{List}: the game has no such pair: {pair}"));
            faults.AddRange(listed.GroupBy(pair => pair).Where(same => same.Count() > 1).Select(same => $"{List}: {same.Key} is there twice"));
            faults.AddRange(good.Where(row => row[3] != "-" && !has(row[3], row[1])).Select(row => $"{List}: {row[0]} {row[1]}: {row[3]} is no arcana of that kind"));
            return faults;
        }

        private static List<string> Pairs(ModuleDefinition game) => Relics.OfTheGame(game)
            .SelectMany(relic => Up(relic).TakeWhile(type => type.FullName != "Item").SelectMany(Relics.WithNested).SelectMany(type => type.Methods).SelectMany(method => Kinds(method, 0))
                .Select(kind => Relics.NameOf(relic) + " " + kind)).Distinct().ToList();

        // Also of the questions that the relics share, such as Item::IsMinionSkill.
        private static IEnumerable<string> Kinds(MethodDefinition method, int depth)
        {
            if (!method.HasBody) yield break;
            foreach (var step in method.Body.Instructions)
            {
                if (step.Operand is TypeReference type)
                {
                    if (step.OpCode == OpCodes.Isinst && depth > 0 | type.FullName != Melee && TypeKind.TryGetValue(type.FullName, out string kind)) yield return kind;
                }
                else if (step.Operand is MemberReference member && member.DeclaringType != null)
                {
                    if (KindOf.TryGetValue(member.DeclaringType.Name + "::" + member.Name, out string kind)) yield return kind;
                    else if (depth == 0 && member.DeclaringType.FullName == "Item" && member.Name.StartsWith("Is", StringComparison.Ordinal) && member is MethodReference asked && asked.Resolve() is MethodDefinition shared
                        && shared.Parameters.Any(one => one.ParameterType.FullName == Skill))
                        foreach (string inside in Kinds(shared, 1)) yield return inside;
                }
            }
        }

        internal static bool Has(TypeDefinition arcana, string kind)
        {
            switch (kind)
            {
                case "element": case "cooldown": case "empowered": return true; // every one
                case "combo": case "full auto": case "held": return Is(arcana, Melee);
                case "charge time": return Is(arcana, Charging);
                case "minion": return Is(arcana, Minion);
                case "charges": return Starts(arcana).Any(step => step.Operand is MethodReference called && called.Name == "InitChargeSkillSettings");
                case "ultimate": case "signature": return Set(arcana, "hasSignatureVariant");
                default: return KindOf.Where(one => one.Value == kind && one.Key.StartsWith("SkillState::is", StringComparison.Ordinal)).Any(one => Set(arcana, one.Key.Substring("SkillState::".Length)));
            }
        }

        private static bool Set(TypeDefinition arcana, string flag)
        {
            var last = Starts(arcana).LastOrDefault(step => step.OpCode == OpCodes.Stfld && ((FieldReference)step.Operand).Name == flag);
            return last != null && last.Previous.OpCode != OpCodes.Ldc_I4_0;
        }

        private static IEnumerable<Instruction> Starts(TypeDefinition arcana) =>
            Up(arcana).TakeWhile(type => type.FullName != Skill).Reverse().SelectMany(type => type.Methods.Where(method => method.IsConstructor && !method.IsStatic)).SelectMany(method => method.Body.Instructions);

        private static bool Is(TypeDefinition type, string name) => Up(type).Any(one => one.FullName == name);

        private static IEnumerable<TypeDefinition> Up(TypeDefinition? type)
        {
            for (; type != null; type = type.BaseType?.Resolve()) yield return type;
        }
    }
}
