using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game remembers the last 15 hits of every attack, so that one attack does not hit twice within a moment, and never forgets one.
    // Each names the wizard or enemy that struck, which stays in memory with all it has, also when it is long dead. With four players and
    // enemies for four that grows faster than in the game alone. A hit counts for seconds at most; here it goes after a minute.
    // Each attack also names the hits that it looked through last (atkHistQueue, atkHistInfo), and an attack hangs on the arcana of its wizard. So whoever held one wizard
    // held those of all rounds before it: 16 of 16 in memory-rounds 2026-12-29_22-52-59. Both are of no use after the look: Attack.CheckAttackHistory alone reads them, and
    // sets them anew before it does (tools/PatchCheck/HitHistory.cs reads that out of the game).
    [ModFeature]
    internal static class AttackMemory
    {
        private const float LookEverySec = 10f;
        private const float KeepSec = 60f;

        private static readonly FieldInfo? History = AccessTools.Field(typeof(Attack), "attackHistory");
        private static float _next;
        private static int _forgotten;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(960, "attack memory", () => Tick());

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Attack), "CheckAttackHistory"), postfix: new HarmonyMethod(typeof(AttackMemory), nameof(Looked)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Attack), "Awake"), postfix: new HarmonyMethod(typeof(AttackMemory), nameof(IsMade)));
        }

        private static void Looked(ref FixedSizeQueue<AttackInfo>? ___atkHistQueue, ref AttackInfo? ___atkHistInfo)
        {
            if (!NetManager.SessionActive) return;
            ___atkHistQueue = null;
            ___atkHistInfo = null;
        }

        private static readonly AccessTools.FieldRef<Attack, Health?> Target = AccessTools.FieldRefAccess<Attack, Health?>("targetHealth");
        private static readonly AccessTools.FieldRef<Attack, Entity?> By = AccessTools.FieldRefAccess<Attack, Entity?>("generatedEntity");
        private static readonly AccessTools.FieldRef<Attack, AttackInfo?> Made = AccessTools.FieldRefAccess<Attack, AttackInfo?>("generatedAtkInfo"),
            OnHit = AccessTools.FieldRefAccess<Attack, AttackInfo?>("onHitAtkInfo");

        // An attack of a pool outlives its wizard, and names it, whom it hit last, and the numbers of its last use: 24 to 43 MB hung on such attacks after half an hour of
        // versus ("scene Attack", soak-versus-4p 2026-12-30_08-25-10). ExecuteAttack and GenerateAttackInfo write the first four before they read them, and one that comes
        // out of the pool gets a wizard and numbers of its own. So what is destroyed becomes nothing here; an attack at work keeps its own numbers.
        // All attacks of the scene were looked for and gone through in one frame: 6 to 7 ms, 40 s after a wizard had gone (memory-floors 2026-12-30_11-29-19). So each is noted as
        // it is made, and a few are gone through in each frame.
        private static void ForgetGone() => _all.Begin();

        private const int EachFrame = 50;
        private static readonly FewAtATime<Attack> _all = new FewAtATime<Attack>();

        private static void IsMade(Attack __instance) => _all.Made(__instance);

        // Those from before the patches were in, too, and without the ones that went with the last level. Behind the loading screen a search costs nobody anything.
        private static void OnSceneLoaded(string scene)
        {
            if (NetManager.SessionActive) _all.AreNow(Resources.FindObjectsOfTypeAll<Attack>());
            else _all.DropGone(attack => attack == null);
        }

        private static void LetGo(Attack attack)
        {
            if (IsGone(Target(attack))) Target(attack) = null;
            if (IsGone(By(attack))) By(attack) = null;
            if (IsGone(Made(attack)?.entity)) Made(attack) = null;
            if (IsGone(OnHit(attack)?.entity)) OnHit(attack) = null;
            if (attack.gameObject.activeInHierarchy) return;
            if (attack.atkInfo != null && IsGone(attack.atkInfo.entity)) attack.atkInfo.entity = null;
            if (IsGone(attack.entityScript)) attack.entityScript = null;
        }

        private static bool IsGone(UnityEngine.Object? it) => it is object && it == null;

#if DEBUG
        /// <summary>For memory-rounds: how many attacks at rest name a wizard or an enemy that the game has destroyed.</summary>
        internal static int CountGone()
        {
            int gone = 0;
            foreach (var attack in Resources.FindObjectsOfTypeAll<Attack>())
                if (IsGone(Target(attack)) || IsGone(By(attack)) || !attack.gameObject.activeInHierarchy && (IsGone(attack.atkInfo?.entity) || IsGone(attack.entityScript))) gone++;
            return gone;
        }
#endif

        private static void Tick()
        {
            if (NetManager.SessionActive) _all.GoOn(EachFrame, attack => attack == null, LetGo);
            if (Time.unscaledTime < _next || !NetManager.SessionActive) return;
            _next = Time.unscaledTime + LookEverySec;
            if (Hits is { } all) _forgotten += Forgetting.Old(all, CountsUntil, Time.time - KeepSec);
        }

        private static Dictionary<string, FixedSizeQueue<AttackInfo>>? Hits => History?.GetValue(null) as Dictionary<string, FixedSizeQueue<AttackInfo>>;

#if DEBUG
        /// <summary>For the tests: null if it forgets in time and has had something to forget, else what is wrong.</summary>
        internal static string? Fault()
        {
            if (Hits is not { } all) return "the game's list was not found";
            float late = Time.time - KeepSec - 2f * LookEverySec;
            int old = 0;
            foreach (var hits in all.Values)
                if (CountsUntil(hits) < late) old++;
            return old > 0 ? $"{old} of {all.Count} attacks should be forgotten" : _forgotten == 0 ? "nothing was ever forgotten" : null;
        }
#endif

        // The newest of them.
        private static float CountsUntil(FixedSizeQueue<AttackInfo> hits)
        {
            float until = 0f;
            foreach (var hit in hits.GetArray())
                if (hit != null) until = Mathf.Max(until, hit.time + Mathf.Max(hit.sameTargetImmunityTime, hit.sameAttackImmunityTime));
            return until;
        }
    }
}
