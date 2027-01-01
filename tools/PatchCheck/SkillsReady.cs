using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;


namespace WolMultiplayer.PatchCheck
{
    // On a guest no skill of an enemy is ever ready (EnemyPuppets.SkillReadyPrefix): which one comes next is the host's choice. That is right for whoever asks in order to choose. A wind
    // knight that has evaded a blow asks too, and with "no" its shield broke: on every guest up to 0.4 s before the host's (O551, playthrough-earth 2026-12-30_14-49-56, 1006.1 s).
    // So everybody in the game that asks is here, with what makes that "no" right on a guest. The states' own IsReady only pass the question on.
    internal static class SkillsReady
    {
        private const string Chooses = "chooses what comes next: the host's word brings it", Rests = "gives the skills a rest at random, and a guest's are never asked";
        private static readonly Dictionary<string, string> Known = new Dictionary<string, string>
        {
            { "Enemy::HandleExtraSkills", Chooses },
            { "Enemy/SkillState::Transition", Chooses },
            { "Rogue/RogueHurtState::OnEnter", Chooses + " (a teleport out of the blow)" },
            { "SuperRogue/SuperRogueHurtState::OnEnter", Chooses + " (a teleport out of the blow)" },
            { "SuperRogue/SuperRogueStealthState::ExitTransition", Chooses },
            { "SuperSummoner/SuperSummonerSummonState::Update", Chooses },
            { "Archer/NeutralArcherAttackState::OnEnter", "whether two arrows come next, read only as the attack ends (ExitTransition); how many have flown the host says (ArcherVolley.cs)" },
            { "SuperRogue/SuperRogueStealthState::OnEnter", "three clones or four: SkillReadyPrefix answers with the host's choice (EnemyStateSync.ChoiceOf)" },
            { "Enemy::RandomizeExtraSkillCDs", Rests },
            { "Summoner::ResetSummonCD", Rests },
            { "WindKnight/WindKnightAirShieldState::OnEvade", "WindShield.cs: the host's word of the evade says whether the shield stands" },
        };

        internal static List<string> Faults(string managed)
        {
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var found = new HashSet<string>();
            foreach (var type in game.GetTypes())
                foreach (var method in type.Methods.Where(m => m.HasBody && m.Name != "IsReady"))
                    foreach (var step in method.Body.Instructions)
                        if (step.Operand is MethodReference called && (called.Name == "IsReady" || called.Name == "BaseSkillIsReady") && IsOfAnEnemy(called.DeclaringType))
                            found.Add(type.FullName + "::" + method.Name);
            if (!found.Contains("WindKnight/WindKnightAirShieldState::OnEvade")) return new List<string> { "tools/PatchCheck/SkillsReady.cs is blind: a wind knight that evades asks whether its dash is ready" };
            var faults = found.Where(one => !Known.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} asks whether a skill of an enemy is ready, and on a guest none is: tools/PatchCheck/SkillsReady.cs needs why that is right there").ToList();
            faults.AddRange(Known.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} asks for no skill of an enemy: take it off the list in tools/PatchCheck/SkillsReady.cs"));
            Console.WriteLine($"{found.Count} methods of the game ask whether a skill of an enemy is ready, each with why a guest's \"no\" is right");
            return faults;
        }

        private static bool IsOfAnEnemy(TypeReference type)
        {
            for (var one = type.Resolve(); one != null; one = one.BaseType?.Resolve())
                if (one.FullName == "Enemy/SkillState") return true;
            return false;
        }
    }
}
