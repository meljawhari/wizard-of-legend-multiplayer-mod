using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Bosses that aim at where a wizard stands at that moment, not at the place that they noted as they picked the wizard. The host's place for
    // that pick (HostAims) reached only the note, so a guest's boss aimed at the wizard as this screen shows it, a tenth of a second later: the
    // air boss's balls of arrows flew the other way (attack-meets 2026-12-27_22-59-44, 250.8 s).
    // So a guest's boss takes the host's place here too. Some look again long after the pick: the air boss when he has caught up with a wizard
    // and when he locks on, his twisters, the fire boss as he jumps, the ice boss as his lances flash. Such a look counts as a pick, and the host
    // tells of it as of one. Has it not come yet, the boss aims by this screen, as before.
    // The air boss and the fire boss run after a wizard first. Has the host's caught up, a guest's has too: here the wizard can have got away again.
    // The air boss dashes, stops, and shows at once along which line he will shoot. That line stays where it was put. His copy follows the stream and has not yet
    // come so far as its dash ends: the line lay 2.0 to 2.7 units beside the host's, and went another way (playthrough-hard 2026-12-28_07-15-55, 1046.8 s,
    // and -loop 07-03-33, 1918.6 s). So the host also tells where he stands himself, and the line begins and points as from there. The copy is
    // there too before it shoots.
    // Not for what follows a wizard all the time: that has no one moment to tell of.
    // He dashes, aims and shoots three times by his own clock, and each screen by its own: after a long frame of the host's a copy came to its next aim before the
    // host had told its own, and the arrow flew by where the wizards stood on that screen: 59 degrees (playthrough-earth 2026-12-28_11-06-13, 1005.5 s) and 40 degrees off
    // (playthrough-loop 10-42-21, 1734.6 s). The copy now waits a moment for the word.
    // Where only the way counts, the host tells the way: a place far along it. The air boss locks on at the end of a dash, right beside the wizard. The copy's
    // body was half a unit further back in that dash, and the same place lay 38 degrees off from there (attack-meets 2026-12-28_08-50-26, 472.3 s).
    // The same for an aim at the place noted with the pick, which most attacks take as they begin: the last boss stood 0.07 units from the wizard, and a hundredth
    // of a unit turned his three rows of stones by 8 degrees: their ends lay 1.7 units apart (playthrough-rush 2026-12-28_21-39-29, 435.4 s). The message of a pick
    // says where both stood on the host, so the copy takes the way from the one to the other there. This is in the base class, so it counts for every attack of a boss.
    // The air boss begins his slide with twisters by where he stands himself: on the far side of the middle he winds up 0.125 s longer, and above or below it he
    // goes round the other way. The host's stood at x = 0.11 and the copy at -0.14: every twister left 0.12 s early there, 2.6 to 2.9 units beside the host's
    // (playthrough-rush 2026-12-28_23-03-27, 326.8 s). The copy begins from where the host's stood.
    // His fan of arrows and his twisters come out of him while he moves fast. Since a copy stops running with the host's word, it does so at once, some units
    // further back, and made the fan there: 2.4 units behind the host's (attack-meets-2 2026-12-28_23-13-38, 146.4 s). Both now come from where the host's stood.
    // The fire boss lets something off as a dash of his ends, and moves off at once: a burst, on at 16 units a second, and five flares, back at 20. A copy that is late there, as slow
    // motion began within 0.07 s or a picture took long, was moved off first: burst and flares began up to 1.4 units beside the host's. It cannot stay in place for them as for what
    // begins from a standstill (OwnKicks), for it is in the midst of a dash. So they come from where the host's stood: the flares follow a pick, whose word says it, and the burst has a
    // word of its own. PatchCheck (Kicking.cs) asks of every attack that is moved off by itself what it lets off later.
    // PatchCheck (OwnSide.cs) names every attack that asks on which side.
    [ModFeature]
    internal static class BossAimPlaces
    {
        private static readonly AccessTools.FieldRef<AirBoss.AirBossGaleBlastState, bool> Chases =
            AccessTools.FieldRefAccess<AirBoss.AirBossGaleBlastState, bool>("isChasing");
        internal static readonly AccessTools.FieldRef<IceBoss.IceBossIceLanceState, bool> Flashes =
            AccessTools.FieldRefAccess<IceBoss.IceBossIceLanceState, bool>("delayStarted");
        private static readonly AccessTools.FieldRef<AirBoss.AirBossWindArrowBallState, bool> Thrown =
            AccessTools.FieldRefAccess<AirBoss.AirBossWindArrowBallState, bool>("throwCompleted");
        private static readonly MethodInfo Position = AccessTools.PropertyGetter(typeof(Transform), "position");

        private static readonly AccessTools.FieldRef<AirBoss, TargetLine> Line = AccessTools.FieldRefAccess<AirBoss, TargetLine>("targetLine");
        private static readonly AccessTools.FieldRef<AirBoss.AirBossAirRailState, bool> HasDashed =
            AccessTools.FieldRefAccess<AirBoss.AirBossAirRailState, bool>("dashStarted");
        private static readonly AccessTools.FieldRef<AirBoss.AirBossAirRailState, bool> Dashes =
            AccessTools.FieldRefAccess<AirBoss.AirBossAirRailState, bool>("isDashing");
        private static readonly AccessTools.FieldRef<AirBoss.AirBossAirRailState, bool> HasAimed =
            AccessTools.FieldRefAccess<AirBoss.AirBossAirRailState, bool>("lockStarted");
        private static float _waitsSince = -1f; // there is one air boss

        private const float LineAhead = 1.25f; // the game's

        private static readonly AccessTools.FieldRef<FireBoss.FireBossFireDashState, int> DashesDone =
            AccessTools.FieldRefAccess<FireBoss.FireBossFireDashState, int>("dashCounter");
#if DEBUG
        /// <summary>For own-kicks: where the end of a dash lets something off, and how far from his own body.</summary>
        internal static Action<Vector2, float>? DashEnds;
#endif

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            yield return () => PatchAims(h);
            yield return () => PatchPlaces(h);
        }

        private static void PatchAims(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossAirRailState), "InitLockOn"),
                postfix: new HarmonyMethod(typeof(BossAimPlaces), nameof(LineFromHosts)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossAirRailState), "ExecuteSkill"),
                prefix: new HarmonyMethod(typeof(BossAimPlaces), nameof(MayAim)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Boss.BossSkillState), "UpdateTargetVector"),
                postfix: new HarmonyMethod(typeof(BossAimPlaces), nameof(SameWay)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossWindArrowBallState), "ExecuteSkill"),
                prefix: new HarmonyMethod(typeof(BossAimPlaces), nameof(Throws)));
            var transpiler = new HarmonyMethod(typeof(BossAimPlaces), nameof(AskHost));
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthBoss.EarthBossPoisonBombState), "ExecuteSkill"), transpiler: transpiler);
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossTwisterSlideState), "ExecuteSkill"), transpiler: transpiler);
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossChaosBeamState), "ExecuteSkill"), transpiler: transpiler);
            h.Patch(AccessTools.DeclaredMethod(typeof(IceBoss.IceBossIceLanceState), "RetargetLances"), transpiler: transpiler);
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossTwisterSlideState), "OnEnter"), transpiler: new HarmonyMethod(typeof(BossAimPlaces), nameof(BeginAsHost)));
        }

        private static void PatchPlaces(Harmony h)
        {
            var from = new HarmonyMethod(typeof(BossAimPlaces), nameof(FromHosts));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossGaleBlastState), "CreateGaleBlast"), prefix: from);
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossTwisterSlideState), "CreateTwister"), prefix: from);
            h.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossFireDashState), "CreateFireBurst"), prefix: new HarmonyMethod(typeof(BossAimPlaces), nameof(BurstFromHosts)));
            var end = new HarmonyMethod(typeof(BossAimPlaces), nameof(FlaresFromHosts));
            h.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossFlareFadeState), "CreateFlare"), transpiler: end);
            h.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossFlareFadeState), "ExecuteSkill"), transpiler: end);
            var runs = new HarmonyMethod(typeof(BossAimPlaces), nameof(StopWithHost));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossGaleBlastState), "FixedUpdate"), transpiler: runs);
            h.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossFireComboState), "FixedUpdate"), transpiler: runs);
        }

        private static IEnumerable<CodeInstruction> StopWithHost(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            int changed = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (!(instruction.operand is MethodInfo { Name: "MoveToTarget" } called) || called.DeclaringType != typeof(Movement)) continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BossAimPlaces), nameof(CaughtUp)));
                changed++;
            }
            if (changed != 1) throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} runs after a target {changed} times");
        }

        // The method keeps the place of the target first, and then his own.
        private static IEnumerable<CodeInstruction> BeginAsHost(IEnumerable<CodeInstruction> instructions)
        {
            var kept = AccessTools.Field(typeof(AirBoss.AirBossTwisterSlideState), "currentPosition");
            int times = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Stfld && kept.Equals(instruction.operand) && ++times == 2)
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BossAimPlaces), nameof(StoodAt)));
                }
                yield return instruction;
            }
            if (times != 2) throw new InvalidOperationException($"the slide with twisters keeps a place {times} times as it begins");
        }

        private static Vector2 StoodAt(Vector2 here, Boss.BossSkillState state)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || !(((Enemy.SkillState)state).parent is Boss boss)
                || !(EnemyStateSync.PuppetOf(boss) is EnemyNetId puppet) || !EnemyStateSync.HostStood(puppet, out var stood)) return here;
            Vector2 middle = boss.stageCenter;
            if (here.x < 0f != stood.x < 0f || here.y < middle.y != stood.y < middle.y)
                ThrottledLog.Info("begins-side", $"[EnemySync] {boss.name} begins at {here} here and at {stood} on the host, on another side of the middle: as on the host.");
            return stood;
        }

        // The look that follows is the next pick.
        private static bool CaughtUp(bool here, Boss.BossSkillState state)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || !(EnemyStateSync.PuppetOf(((Enemy.SkillState)state).parent) is EnemyNetId puppet) || !EnemyStateSync.HasNextAim(puppet)) return here;
            // He has stopped already. A copy that begins so late stopped in its first step, and the burst with which he set off was never seen (EnemyStateSync.TakesAStep).
            return !EnemyStateSync.RanUpFirst(puppet);
        }

        // The first time that the method asks where its target is. The lances ask once more, to face it.
        private static IEnumerable<CodeInstruction> AskHost(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            bool ofTarget = false, changed = false;
            foreach (var instruction in instructions)
            {
                if (!changed && ofTarget && Position.Equals(instruction.operand))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(BossAimPlaces), nameof(HostsPlaceOf));
                    changed = true;
                }
                ofTarget = instruction.operand is FieldInfo field && field.Name is "transform" or "hurtBoxTransform" or "targetTrans";
                yield return instruction;
            }
            if (!changed) throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} does not ask where its target is");
        }

        // He picks in every frame of the wind-up, so the number of the pick for the throw would depend on the frames of each screen.
        private static void Throws(AirBoss.AirBossWindArrowBallState __instance, AirBoss ___parent)
        {
            if (NetManager.SessionActive && !Thrown(__instance)) EnemyTarget.NumberFinalPick(___parent);
        }

        private static void SameWay(Boss.BossSkillState __instance, Boss ___parent, bool __0, bool __1, ref Vector2 __result)
        {
            if (!NetManager.SessionActive || __result == Vector2.zero) return;
            if (__instance is IceBoss.IceBossIceDashState) return; // only a part of the way that his ice goes on: IceDashEnd tells the whole
            bool body = __instance.useTargetHurtBox;
            var info = ___parent.closestTargetInfo;
            if (!__1 || __0)
            {
                // By the pick just made: its message holds both places.
                if (NetManager.IsHost || !(EnemyStateSync.PuppetOf(___parent) is EnemyNetId copy)) return;
                Vector2 ofBody = body ? info.hurtBoxTransform.position - info.transform.position - ___parent.attackOriginTrans.position + ___parent.transform.position : Vector3.zero;
                if (EnemyStateSync.HostsWay(copy, ofBody, out var way)) __instance.targetVector = __result = way;
                return;
            }
            Vector2 at = PlaceOf(body ? info.hurtBoxTransform : info.transform, __instance, ___parent, __0, __result);
            if (NetManager.IsHost) return;
            var from = body ? ___parent.attackOriginTrans : ___parent.transform;
            __instance.targetVector = __result = (at - (Vector2)from.position - (__instance is AirBoss.AirBossAirRailState ? BehindHost(___parent) : Vector2.zero)).normalized;
        }

        /// <summary>This is the moment in which he aims along his next line.</summary>
        internal static bool IsAboutToAim(AirBoss.AirBossAirRailState rail) => !rail.isUltimate && HasDashed(rail) && !Dashes(rail) && !HasAimed(rail);

        private static void OnSessionEnd() => _waitsSince = -1f; // a session that ends in the wait would let the next one's first aim go at once

        private static bool MayAim(AirBoss.AirBossAirRailState __instance, AirBoss ___parent)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || !IsAboutToAim(__instance)
                || !(EnemyStateSync.PuppetOf(___parent) is EnemyNetId puppet) || EnemyStateSync.HasNextAim(puppet))
            {
                _waitsSince = -1f;
                return true;
            }
            if (_waitsSince < 0f) _waitsSince = Time.unscaledTime;
            if (Time.unscaledTime - _waitsSince < LateAttack.LongestShortSec) return false;
            _waitsSince = -1f;
            return true;
        }

        // Guest: from the copy to where the host's boss stood with this pick.
        private static Vector2 BehindHost(Boss boss) =>
            EnemyStateSync.PuppetOf(boss) is EnemyNetId puppet && EnemyStateSync.HostStood(puppet, out var stood) ? stood - (Vector2)boss.transform.position : Vector2.zero;

        private static void FromHosts(Boss ___parent, ref Vector2 __0)
        {
            if (NetManager.IsConnected && !NetManager.IsHost) __0 += BehindHost(___parent);
        }

        private static void BurstFromHosts(FireBoss.FireBossFireDashState __instance, FireBoss ___parent, ref Vector2 __0)
        {
            if (!NetManager.IsConnected) return;
            int part = DashesDone(__instance);
            if (NetManager.IsHost) EnemyStateSync.HostLetsOff(___parent, part);
            else if (EnemyStateSync.PuppetOf(___parent) is EnemyNetId puppet && EnemyStateSync.HostLetOff(puppet, part, out var stood))
                __0 += stood - (Vector2)___parent.transform.position;
#if DEBUG
            DashEnds?.Invoke(__0, Vector2.Distance(__0, ___parent.transform.position));
#endif
        }

        // Where a flare begins, and the puff of fire with them: the one place in each method that is made of three numbers and becomes one of two after he has turned.
        private static IEnumerable<CodeInstruction> FlaresFromHosts(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            int at = original.Name == "CreateFlare" ? code.FindIndex(one => Position.Equals(one.operand)) + 2 // the place of his hand, as one of two
                : code.FindIndex(one => one.operand is MethodInfo { Name: "PlayFireEffect" });
            if (at < 2 || !(code[at - 1].operand is MethodInfo { Name: "op_Implicit" } flat) || flat.ReturnType != typeof(Vector2))
                throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} does not let anything off where he stands");
            code.Insert(at, new CodeInstruction(OpCodes.Ldarg_0));
            code.Insert(at + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BossAimPlaces), nameof(EndOfDash))));
            return code;
        }

        private static Vector2 EndOfDash(Vector2 here, FireBoss.FireBossFlareFadeState state)
        {
            if (!NetManager.IsConnected || !(((Enemy.SkillState)state).parent is Boss boss)) return here;
            var aside = NetManager.IsHost ? Vector2.zero : BehindHost(boss);
#if DEBUG
            DashEnds?.Invoke((Vector2)boss.transform.position + aside, aside.magnitude);
#endif
            return here + aside;
        }

        private static void LineFromHosts(AirBoss.AirBossAirRailState __instance, AirBoss ___parent)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            Line(___parent).transform.position = ___parent.attackOriginTrans.position + (Vector3)(BehindHost(___parent) + LineAhead * __instance.targetVector);
        }

        private static Vector3 HostsPlaceOf(Transform target, Boss.BossSkillState state)
        {
            if (!NetManager.SessionActive || !(((Enemy.SkillState)state).parent is Boss boss)) return target.position;
            var place = PlaceOf(target, state, boss, state is EarthBoss.EarthBossPoisonBombState);
            // The game takes the way from the copy, and the twister begins where the host's stood (FromHosts).
            return NetManager.IsHost || !(state is AirBoss.AirBossTwisterSlideState) ? place : place - (Vector3)BehindHost(boss);
        }

        // target: the wizard, or the middle of its body. picked: he picked it for this very aim. way: only that counts, and this is how he aims here.
        private static Vector3 PlaceOf(Transform target, Boss.BossSkillState state, Boss boss, bool picked, Vector2? way = null)
        {
            var info = boss.closestTargetInfo;
            Vector3 stands = info.transform.position, offset = target.position - stands;
            picked |= state is AirBoss.AirBossWindArrowBallState;
            // Only a puff of air as he runs; the lances only turn.
            if (!picked && (state is AirBoss.AirBossGaleBlastState gale && Chases(gale) || state is IceBoss.IceBossIceLanceState lances && !Flashes(lances)))
                return target.position;
            if (!picked) EnemyTarget.CountPick(boss);
            if (NetManager.IsHost)
            {
                Vector2 told = stands;
                if (way is Vector2 aim)
                {
                    told = target.position;
                    BossAims.FarAlong(ref told.x, ref told.y, aim.x, aim.y);
                }
                if (!picked) EnemyStateSync.HostAims(boss, told);
                return target.position;
            }
            if (picked) return info.position + offset;
            var puppet = EnemyStateSync.PuppetOf(boss);
            if (puppet == null || !EnemyStateSync.HostAim(puppet, false, out var place)) return target.position;
            return new Vector3(place.x, place.y, stands.z) + (way == null ? offset : Vector3.zero);
        }
    }
}
