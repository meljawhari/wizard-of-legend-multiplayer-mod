using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// The bosses use the shots of their pools again and again, so what was noted of one holds for one use only. Here each
    /// taking from a pool is one use: the shot gets a number of that use, the same on every screen (AttackDice.Taken), and
    /// what was kept of the use before is forgotten. The places that take are found in the game's code, not listed.
    /// </summary>
    [ModFeature]
    internal static class PoolUses
    {
        private const string Take = "GetBossPoolItem";

        // Shared out over the frames.
        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            var transpiler = new HarmonyMethod(typeof(PoolUses), nameof(TellsTakes));
            var types = new List<Type>();
            int places = 0;
            yield return () => types.AddRange(AccessTools.GetTypesFromAssembly(typeof(Boss).Assembly).Where(IsOfBoss));
            const int Parts = 20;
            for (int i = 0; i < Parts; i++)
            {
                int part = i;
                yield return () =>
                {
                    for (int n = part; n < types.Count; n += Parts) places += TellTakesOf(h, types[n], transpiler);
                };
            }
            yield return () =>
            {
                if (places == 0) throw new InvalidOperationException("no place takes from a pool of a boss");
                // An area attack of the game's pool, too, is another one at its next use.
                h.Patch(AccessTools.DeclaredMethod(typeof(AttackGeneric), nameof(AttackGeneric.Reset)), postfix: new HarmonyMethod(typeof(PoolUses), nameof(AreaOver)));
            };
        }

        private static int TellTakesOf(Harmony h, Type type, HarmonyMethod transpiler)
        {
            int places = 0;
            foreach (var method in AccessTools.GetDeclaredMethods(type))
            {
                if (method.ContainsGenericParameters) continue;
                int here = Search.Open(method)?.Count(IsTake) ?? 0;
                if (here == 0) continue;
                h.Patch(method, transpiler: transpiler);
                places += here;
            }
            return places;
        }

        internal static readonly CodeSearch Search = FreshSearch();
        internal static CodeSearch FreshSearch() => new CodeSearch(called => called.Name == Take);

#if DEBUG
        // For the scenario that compares the search with taking everything apart (EarlyStartProof).
        internal static IEnumerable<MethodInfo> ToSearch() => AccessTools.GetTypesFromAssembly(typeof(Boss).Assembly).Where(IsOfBoss)
            .SelectMany(type => AccessTools.GetDeclaredMethods(type)).Where(m => m.GetMethodBody() != null && !m.ContainsGenericParameters);
        internal static int Count(IEnumerable<CodeInstruction> code) => code.Count(IsTake);
#endif

        // A boss, or a class within one: its states and their coroutines.
        private static bool IsOfBoss(Type type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return typeof(Boss).IsAssignableFrom(type);
        }

        private static bool IsTake(CodeInstruction i) => i.operand is MethodInfo called && called.Name == Take && called.IsGenericMethod;

        private static IEnumerable<CodeInstruction> TellsTakes(IEnumerable<CodeInstruction> code)
        {
            foreach (var instruction in code)
            {
                yield return instruction;
                if (!IsTake(instruction)) continue;
                yield return new CodeInstruction(OpCodes.Dup);
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(PoolUses), nameof(Taken)));
            }
        }

        private static void Taken(Component item, object who)
        {
            if (item == null) return;
            ArcanaMeets.UsedAgain(item);
            if (!(item is Projectile shot)) return;
            if (shot.attackBox != null) AttackTouchSync.UsedAgain(shot.attackBox);
            AttackDice.Taken(shot, who);
#if DEBUG
            if (NetManager.SessionActive) Numbers.Add(AttackDice.SeedOf(shot));
#endif
        }

#if DEBUG
        /// <summary>attack-meets: the numbers of the shots taken here, in the order of taking.</summary>
        internal static readonly List<int> Numbers = new List<int>();

        private static void OnSessionEnd() => Numbers.Clear();
#endif

        private static void AreaOver(AttackGeneric __instance)
        {
            foreach (var attack in __instance.GetComponentsInChildren<Attack>(true)) AttackTouchSync.UsedAgain(attack);
        }

        /// <summary>A shot of a pool whose flight and end another part of the mod tells: AttackTouchSync and ArrowEnds, which number every arrow of the air boss, and ShotPlaceSync.</summary>
        internal static bool ToldElsewhere(Projectile shot) => !shot.destroyOnDisable && (shot is WindArcherChargedArrow || shot is WaterBarrage);
    }
}
