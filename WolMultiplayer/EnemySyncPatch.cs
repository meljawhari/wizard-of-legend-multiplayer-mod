using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Enemy-sync patches on Enemy/Health are applied DEFERRED (Plugin.ListDeferredPatches)
    // — those types' static initializers need game data, so attribute-patching them at
    // plugin Awake risks the PatchAll-kills-everything trap (PROGRESS.md rule 3).
    internal static class EnemySyncPatch
    {
        // (Identity is assigned at the SpawnData record/replay point — see
        // SpawnSyncPatch — not here, because the AddEnemy path is unreliable.)

        // Client: enemies are host-authoritative: HP and death come only from the host
        // stream/events. HitEffects lets a hit show its effects without damage; without it
        // all local damage is suppressed here. A hit that only the host saw is shown by
        // HitLooks. For wizards see WizardHitSync.
        internal static bool TakeDamagePrefix(Health __instance, AttackInfo givenAttackInfo, ref bool __result)
        {
            if (NetManager.IsConnected && !NetManager.IsHost
                && (!HitEffects.Active || EvadePushSync.InDoubt(__instance, givenAttackInfo)) && __instance.GetComponent<EnemyNetId>() != null)
            {
                __result = false; // it is not dead of it
                return false;
            }
            return true;
        }

        // Client: puppet enemies don't drop loot locally (host-authoritative loot is
        // Phase 4). Host drops normally.
        internal static bool DropLootPrefix()
        {
            return !(NetManager.IsConnected && !NetManager.IsHost);
        }

        // Guest: Entity.Update for an enemy or minion that the host drives. Its state runs, so that
        // it animates and attacks here too, but cannot change to another one
        // (EnemyStateSync.OnStateChange). Players are untouched.
        internal static bool EntityUpdatePrefix(Entity __instance)
        {
            var puppet = EnemyStateSync.PuppetOf(__instance);
            if (puppet == null)
            {
                AttackBeats.HostRuns(__instance, fixedStep: false);
                return true;
            }

            var fsm = __instance.fsm;
            if (!fsm.AnyStateUpdate()
                && (EnemyStateSync.RunsAlways(__instance, fsm.currentStateName) || !EnemyPuppets.IsStill(__instance)))
                EnemyStateSync.RunState(puppet, fixedStep: false);
            __instance.currentStateName = fsm.currentStateName;
            // Once it is where it walks to, the game turns it to its target by itself, and the picture is mirrored by that: straight above a wizard the
            // host's looked to the right and the copy to the left (attack-meets 2026-12-28_07-00-00, 16500).
            if (EnemyStateSync.OnlyWalks(fsm.currentState) && !(__instance is Seeker)) __instance.facingDirection = puppet.HostFacing;
            EnemyPuppets.TurnAsItWalks(__instance, puppet);
            __instance.SetXScale();
            puppet.IsMirrored = true;
            if (__instance.dotManager != null) __instance.dotManager.Update();
            __instance.RecordTilePos();
            return false; // replaced Entity.Update for this puppet
        }

        // Client: the local copy of an EnemyFactory must not spawn its own wave
        // enemies — the host owns dynamic spawns and replays them as EnemySpawn
        // events. The factory is otherwise inert on the client (structure only).
        internal static bool FactoryUpdatePrefix()
        {
            return !(NetManager.IsConnected && !NetManager.IsHost);
        }
    }

    // The rest of what makes a guest's enemies behave like the host's.
    [ModFeature]
    internal static class EnemyPuppets
    {
        private static readonly HashSet<string> _still = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Named in the config: its states do not run here, as if it only stood there.
        internal static bool IsStill(Entity entity) => _still.Count > 0 && _still.Contains(entity.GetType().Name);

        private static void Init(ConfigFile cfg)
        {
            string names = cfg.Bind("Diagnostics", "StillEnemies", "",
                "Enemy types that should not animate or attack on your screen when you are a guest, separated " +
                "by commas (for example: Ghoul, FrostMage). Damage always comes from the host. " +
                "Only useful when an enemy looks broken.").Value;
            foreach (string name in names.Split(','))
                if (name.Trim().Length > 0) _still.Add(name.Trim());
        }

        private static void Patch(Harmony h)
        {
            Prefix(h, typeof(Enemy), "FixedUpdate", "FixedUpdatePrefix");
            Prefix(h, typeof(BasicMinion), "FixedUpdate", "FixedUpdatePrefix");
            Prefix(h, typeof(Entity), "PlayAnimOnFaceDirChange", "FaceDirPrefix");
            Prefix(h, typeof(Enemy), "UpdateTargetInfo", "TargetPrefix");
            Prefix(h, typeof(Enemy), "HandleExtraSkills", "ExtraSkillsPrefix");
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss), "UpdateTargetInfo"),
                prefix: new HarmonyMethod(typeof(EnemyPuppets), nameof(LastBossTargetPrefix)),
                postfix: new HarmonyMethod(typeof(EnemyPuppets), nameof(LastBossTargetPostfix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Boss), "UpdateTargetInfo"),
                postfix: new HarmonyMethod(typeof(EnemyPuppets), nameof(BossTargetPostfix)));
            Prefix(h, typeof(BasicMinion), "UpdateTargetInfo", "TargetPrefix");
            Prefix(h, typeof(Enemy.SkillState), "BaseSkillIsReady", "SkillReadyPrefix");
            Prefix(h, typeof(ThrownItem), "InitThrow", "LeapPrefix");
            h.Patch(AccessTools.DeclaredMethod(typeof(LightningBoss.LightningBossTeleStrikeState), "GetOverShootPosition"),
                postfix: new HarmonyMethod(typeof(EnemyPuppets), nameof(OrbPostfix)));
            h.Patch(AccessTools.Method(typeof(Enemy.EnemyDeadState), "EnemyDropLoot"),
                postfix: new HarmonyMethod(typeof(EnemyPuppets), "DropLootPostfix"));
        }

        private static void Prefix(Harmony h, Type type, string method, string prefix) =>
            h.Patch(AccessTools.DeclaredMethod(type, method), prefix: new HarmonyMethod(typeof(EnemyPuppets), prefix));

        private static void OrbPostfix(LightningBoss ___parent, ref Vector2 __result) => EnemyStateSync.OrbPlace(___parent, ref __result);

        // Both originals only call the state's FixedUpdate.
        private static bool FixedUpdatePrefix(Entity __instance)
        {
            var puppet = EnemyStateSync.PuppetOf(__instance);
            if (puppet == null)
            {
                AttackBeats.HostRuns(__instance, fixedStep: true);
                return true;
            }
            EnemyStateSync.RunState(puppet, fixedStep: true);
            return false;
        }

        // The game turns the running animation when the facing changes. A puppet's facing is set
        // from the stream, so the change is seen here instead.
        private static bool FaceDirPrefix(Entity __instance, string animName, bool appendFacingDirection,
                                          float animStartTime, ref bool __result)
        {
            var puppet = EnemyStateSync.PuppetOf(__instance);
            if (puppet == null) return true;
#if DEBUG
            if (__instance.GetType().Name == NeverAsks)
            {
                __result = false;
                return false;
            }
#endif
            __result = puppet.HostFacing != puppet.ShownFacing;
            if (!__result) return false;
            PlayTurned(__instance, puppet, animName, appendFacingDirection, animStartTime);
            return false;
        }

        private static void PlayTurned(Entity __instance, EnemyNetId puppet, string animName, bool appendFacingDirection, float animStartTime)
        {
            puppet.ShownFacing = puppet.HostFacing;
            __instance.facingDirection = puppet.HostFacing;
            EnemyPictures.Follows = true;
            try { __instance.anim.PlayDirectional(appendFacingDirection ? animName + puppet.HostFacing : animName, -1, animStartTime); }
            finally { EnemyPictures.Follows = false; }
        }

#if DEBUG
        internal static string NeverAsks = ""; // for the enemies-super-* scenarios: a kind whose copies see no wizard, as below
#endif

        private static readonly AccessTools.FieldRef<BasicMinion.FollowParentState, string> FollowPicture =
            AccessTools.FieldRefAccess<BasicMinion.FollowParentState, string>("animName");
        private static readonly AccessTools.FieldRef<BasicMinion.MoveToEnemyState, string> HuntPicture =
            AccessTools.FieldRefAccess<BasicMinion.MoveToEnemyState, string>("animName");

        // The game asks for the turn above only while the enemy sees its target or follows a path. A copy that did neither at that moment was mirrored, but
        // its picture went on, and one with a back and a front showed the old one until it saw its target (enemies-super-2 2026-12-28_13-56-51, 142.8 s).
        internal static void TurnAsItWalks(Entity body, EnemyNetId puppet)
        {
            if (!WalkTurn.IsDue((int)puppet.HostFacing, (int)puppet.ShownFacing, puppet.StateDone || puppet.HostDead, Time.frameCount - puppet.AppliedFrame)) return;
            var state = body.fsm.currentState;
            if (state is Enemy.ChaseState || state is Enemy.GoBackState || state is Enemy.SurroundState) PlayTurned(body, puppet, "Run", true, 0f);
            else
            {
                string picture = state is BasicMinion.FollowParentState follows ? FollowPicture(follows) : state is BasicMinion.MoveToEnemyState hunts ? HuntPicture(hunts) : "";
                if (!string.IsNullOrEmpty(picture)) PlayTurned(body, puppet, picture, false, 0f);
            }
        }

        // A leap moves the body itself in every physics step, towards a place chosen here. The host's
        // position puts it back in every frame, and a body that rushes to and fro throws the wizards it
        // touches far away. Only the height is the leap's here.
        private static void LeapPrefix(ThrownItem __instance)
        {
            var enemy = __instance.GetComponent<Entity>();
            if (enemy != null && EnemyStateSync.PuppetOf(enemy) != null) __instance.ignoreLineLerpPosition = true;
        }

        // Which player an enemy goes for can be random, so it is the host's choice.
        // While an archer draws, the game asks in every frame whether another skill would be better, and looks for its target anew. If the last wizard falls then, it finds nobody
        // and the attack is over. The guest's copy draws a little later: the host's had drawn, and shot, and the copy stood there with its bow drawn and never did
        // (memory-floors 2026-12-29_22-47-12, 170.4 s). Whether it is over the host says: it is in the enemy's state.
        private static bool ExtraSkillsPrefix(Enemy __instance, ref bool __result)
        {
            if (EnemyStateSync.PuppetOf(__instance) == null || !EnemyTarget.NobodyStands()) return true;
            __result = false;
            return false;
        }

        private static bool TargetPrefix(Entity __instance, ref TargetInfo __result)
        {
            var puppet = EnemyStateSync.PuppetOf(__instance);
            if (puppet == null) return true;
            // With nobody left to go for the game finds nobody, and a volley stops; the host's last target is old then. While somebody can still get up the host's word is enough:
            // these enemies store that they found nobody (Enemy.closestTargetInfo). A boss does not, see EnemyTarget.NobodyStands.
            // The copy shows what the host's did a moment ago. A summoner began to cast 17 ms before the first of two wizards fell and 67 ms before the second; its copy began after both, found
            // nobody and stood there for two seconds with no ball (memory-floors 2026-12-30_09-12-38, 115.7 s).
            var target = GameController.AllPlayersDead() && !EnemyTrack.StoodThen(Spectate.RunOverFor, puppet.ShownLate) ? null : EnemyTarget.FromHost(puppet);
            if (target == null) return true;
            EnemyTarget.Set(__instance, target);
            __result = target;
            return false;
        }

        // The last boss picks at random in these states, by Boss.UpdateTargetInfo, and else the nearest.
        private static bool PicksAtRandom(FinalBoss boss)
        {
            string state = boss.fsm.currentStateName;
            return state.Contains("FinalBossChaos") || state == "FireBossDragonLine" || state == "EarthBossRockThrow";
        }

        // The nearest is the host's choice, at the place where the host's boss aimed with the same pick.
        private static bool LastBossTargetPrefix(FinalBoss __instance, ref TargetInfo __result)
        {
            if (!NetManager.SessionActive || PicksAtRandom(__instance)) return true;
            EnemyTarget.CountPick(__instance);
            var puppet = EnemyStateSync.PuppetOf(__instance);
            if (puppet == null) return true;
            var target = EnemyStateSync.HostAim(puppet, EnemyTarget.NobodyStands(), out var place) ? EnemyTarget.FromHost(puppet, place) : null;
            if (target == null) return TargetPrefix(__instance, ref __result);
            EnemyTarget.Set(__instance, target);
            __result = target;
            return false;
        }

        private static void LastBossTargetPostfix(FinalBoss __instance, TargetInfo __result)
        {
            if (__result != null && !PicksAtRandom(__instance)) EnemyStateSync.HostAims(__instance, __result.position);
        }

        // A boss picks a wizard at random, often again in the middle of an attack: the earth boss as he leaps. The
        // host's pick is up to one send interval late for that, and he came down on another wizard here. So
        // every screen picks by the number of the state and of the pick (seen: EarthBossLeapAttack, two runs).
        // The host's own pick and its place count as soon as they are here.
        private static void BossTargetPostfix(Boss __instance, List<GameObject> ___bossTargetList, ref TargetInfo __result)
        {
            if (!NetManager.SessionActive) return;
            var picked = EnemyTarget.PickOf(__instance, ___bossTargetList);
            var puppet = EnemyStateSync.PuppetOf(__instance);
            if (puppet != null)
            {
                bool nobodyLeft = EnemyTarget.NobodyStands();
                if (EnemyStateSync.HostAim(puppet, nobodyLeft, out var place)) picked = EnemyTarget.FromHost(puppet, place) ?? picked;
                if (picked == null && !nobodyLeft) picked = EnemyTarget.FromHost(puppet);
            }
            if (picked != null)
            {
                __instance.closestTargetInfo = picked;
                __result = picked;
            }
            if (__result != null) EnemyStateSync.HostAims(__instance, __result.position);
        }

        // Whether an enemy uses a skill next is the host's choice. Cooldowns begin at random, so a guest's archer
        // could find another skill ready, ask for it and drop the shot it was aiming.
        private static bool SkillReadyPrefix(Enemy.SkillState __instance, ref bool __result)
        {
            var puppet = EnemyStateSync.PuppetOf(__instance.parent);
            if (puppet == null) return true;
            // The super rogue also asks for the number of places, see EnemyStateSync.ChoiceOf.
            __result = puppet.Choice && __instance.parent is SuperRogue && __instance is Enemy.RegenState;
            return false;
        }

        // Host: guests do not drop loot themselves, so they have to be told about a chest.
        private static void DropLootPostfix(Enemy ___parent, Vector3 ___lootSpawnLocation)
        {
            if (NetManager.IsHost && ___parent.dropLoot && ___parent.dropLootChest)
                ChestSyncPatch.HostDropped(___lootSpawnLocation);
        }
    }

    // The player an enemy or minion is after.
    internal static class EnemyTarget
    {
        /// <summary>
        /// All wizards lie there, whether or not one can still get up. GameController.AllPlayersDead means something else: in a session it says that the run is over. A boss that finds
        /// nobody keeps its last target (Boss.UpdateTargetInfo), so the host's word names a fallen wizard then. The lightning boss drummed on at it on both guests for the 3.6 s until
        /// one got up with a relic, and the host's made nothing (soak-coop-3p 2026-12-29_07-31-13, 816.8 s).
        /// </summary>
        internal static bool NobodyStands()
        {
            var wizards = GameController.activePlayers;
            if (wizards == null || wizards.Length == 0) return false;
            foreach (var wizard in wizards)
                if (wizard != null && !wizard.IsDead) return false;
            return true;
        }

        internal static byte SlotOf(Entity entity)
        {
            var target = Get(entity);
            var player = target != null ? target.entity as Player : null;
            return player != null ? (byte)player.playerID : EnemyWire.NoTarget;
        }

        /// <summary>
        /// Host: whom or what an enemy goes for, for its entry. It goes for a wizard's helpers, decoys and walls too. Until 2026-12-30 only wizards were named, and for anything else a guest's
        /// copy looked around by itself. Two blobs rolled at an earth minion on the host; on both guests they stood in their wind-up (playthrough-earth 2026-12-30_17-08-13, 978.2 s).
        /// A wizard's own helpers are not named here, they have their word already (WizardHelpers.TargetId).
        /// </summary>
        internal static byte Name(Entity entity, out ushort id, out Vector2 place)
        {
            id = 0;
            place = Vector2.zero;
            byte slot = SlotOf(entity);
            if (slot != EnemyWire.NoTarget || !(entity is Enemy) && !(entity is BasicMinion minion && minion.isEnemy)) return slot;
            var target = Get(entity);
            if (target?.transform == null) return EnemyWire.NoTarget;
            var netId = target.entity != null ? target.entity.GetComponent<EnemyNetId>() : null;
            if (netId != null && netId.Id >= 0 && netId.Id <= ushort.MaxValue)
            {
                id = (ushort)netId.Id;
                return EnemyWire.NamedTarget;
            }
            place = target.transform.position;
            return EnemyWire.PlaceTarget;
        }

        private const float SameThing = 1f; // a wall or decoy stands on every screen where it was made

        // Guest: the same one here. One that fell here, or is not here, is stood in for by its place.
        private static TargetInfo? NoWizard(EnemyNetId puppet)
        {
            Vector2 at = puppet.TargetAt;
            if (puppet.Target == EnemyWire.NamedTarget)
            {
                var named = EnemyStateSync.EntityOf(puppet.TargetId);
                if (named != null) return InfoOf(puppet, named.gameObject);
                if (!EnemyStateSync.Fell(puppet.TargetId, out var fellAt)) return null; // not here yet
                at = fellAt;
            }
            else
            {
                GameObject? nearest = null;
                float closest = SameThing;
                foreach (var ally in GameController.allies)
                {
                    if (ally == null || ally.GetComponent<Player>() != null || ally.GetComponent<EnemyNetId>() != null) continue;
                    float off = Vector2.Distance(ally.transform.position, at);
                    if (off >= closest) continue;
                    closest = off;
                    nearest = ally;
                }
                if (nearest != null) return InfoOf(puppet, nearest);
            }
            var place = PlaceOf(puppet);
            place.position = place.GetChild(0).position = new Vector3(at.x, at.y, puppet.transform.position.z);
            return InfoOf(puppet, place.gameObject);
        }

        private static TargetInfo InfoOf(EnemyNetId puppet, GameObject target) =>
            Entity.GetTargetInfoFromObject(target, Vector2.Distance(target.transform.position, puppet.transform.position));

        // Guest: the host's target, or null when it has none or it is not here.
        internal static TargetInfo? FromHost(EnemyNetId puppet, Vector2? place = null)
        {
            if (puppet.Target == EnemyWire.NamedTarget || puppet.Target == EnemyWire.PlaceTarget) return NoWizard(puppet);
            var wizards = GameController.playerScripts;
            if (wizards == null || puppet.Target >= wizards.Length) return null;
            return InfoOf(puppet.Entity, wizards[puppet.Target], place);
        }

        // The how manieth pick in this state this is, from 0; -1 when the state has no number.
        internal static int CountPick(Enemy enemy)
        {
            if (!EnemyStateSync.StateNumber(enemy.fsm, out _, out byte seq)) return -1;
            var netId = enemy.GetComponent<EnemyNetId>();
            if (netId.PicksIn != seq)
            {
                netId.PicksIn = seq;
                netId.Picks = 0;
            }
            return netId.Picks++;
        }

        // A pick after any number of others in the same state gets the same number on every screen, and its word goes out at once.
        internal static void NumberFinalPick(Enemy enemy)
        {
            if (!EnemyStateSync.StateNumber(enemy.fsm, out _, out byte seq)) return;
            var netId = enemy.GetComponent<EnemyNetId>();
            netId.PicksIn = seq;
            netId.Picks = AimsOut.FinalPick;
            netId.AimsOut = default(AimsOut);
        }

        // Host and guests: the same wizard for the same pick. Null when something else can be picked too, a decoy
        // for example; then the game's choice on the host counts.
        internal static TargetInfo? PickOf(Boss boss, List<GameObject> targets)
        {
            int pick = CountPick(boss);
            if (pick < 0 || !EnemyStateSync.StateNumber(boss.fsm, out int id, out byte seq)) return null;
            Player? best = null;
            int highest = 0;
            foreach (var target in targets)
            {
                var wizard = Entity.GetTargetInfoFromObject(target, 0f).entity as Player;
                if (wizard == null) return null;
                int rank = AttackRolls.RankOf(id, seq, pick, wizard.playerID);
                if (best != null && rank <= highest) continue;
                best = wizard;
                highest = rank;
            }
            return best == null ? null : InfoOf(boss, best);
        }

        // Guest: before a state starts. Without a target from the host any wizard will do, because
        // the game's attack states use it unchecked.
        // False while there is no wizard on this screen yet. A seeker's states know no target.
        internal static bool Refresh(EnemyNetId puppet)
        {
            if (WizardHelpers.IsOne(puppet.Entity)) return true; // goes for enemies, see WizardHelpers.Aim
            var target = FromHost(puppet);
            if (target == null && Get(puppet.Entity) == null) target = Nearest(puppet.Entity);
            if (target != null) Set(puppet.Entity, target);
            else StandIn(puppet);
            return puppet.Entity is Seeker || Get(puppet.Entity) != null;
        }

        // Guest: what the copy goes for without a word of the host (a chess piece of Stalwart Defenders, a decoy, a wall of stone, a turret, a minion) it has found
        // itself, and it can be gone here when the attack begins: that is shown a little later than on the host. The game reads its transform unchecked as many attacks begin. A
        // lancer's threw then: its picture ran, but it neither turned nor struck (soak-coop-3p 2026-12-30_08-35-52, 1517.3 s, both guests). So the place where it was last seen stands in for
        // it. The game looks for a new target by itself afterwards, or the host names a wizard.
        private static void StandIn(EnemyNetId puppet)
        {
            var info = Get(puppet.Entity);
            if (info == null || info.transform != null && info.hurtBoxTransform != null) return;
            var place = PlaceOf(puppet);
            place.position = info.position;
            var body = place.GetChild(0);
            body.position = info.hurtBoxPosition;
            if (info.transform == null) info.transform = place;
            if (info.hurtBoxTransform == null) info.hurtBoxTransform = body;
            ThrottledLog.Info("aims-at-place", $"[EnemySync] {puppet.name} {puppet.Id}: what it goes for is gone on this screen; it aims at the place where that was, {info.position.x:F1}, {info.position.y:F1}");
        }

        private static Transform PlaceOf(EnemyNetId puppet)
        {
            var place = puppet.AimPlace;
            if (place != null) return place;
            puppet.AimPlace = place = new GameObject("AimPlace").transform;
            place.parent = puppet.transform.parent; // goes with the level, and does not move with the enemy
            new GameObject("Body").transform.parent = place;
            return place;
        }

        internal static void Set(Entity entity, TargetInfo target)
        {
            if (entity is Enemy enemy) enemy.closestTargetInfo = target;
            else if (entity is BasicMinion minion) minion.closestTargetInfo = target;
        }

        private static TargetInfo? Get(Entity entity) =>
            entity is Enemy enemy ? enemy.closestTargetInfo
            : entity is BasicMinion minion ? minion.closestTargetInfo
            : WizardHelpers.TargetOf(entity);

        private static TargetInfo? Nearest(Entity entity)
        {
            TargetInfo? best = null;
            foreach (var wizard in GameController.playerScripts)
            {
                var info = InfoOf(entity, wizard);
                if (info != null && (best == null || info.distance < best.distance)) best = info;
            }
            return best;
        }

        // On a guest the place is where the host has the wizard, or had it when it aimed: that is where the attack hurts. The own one is
        // ahead of it.
        private static TargetInfo? InfoOf(Entity entity, Player wizard, Vector2? place = null)
        {
            if (wizard == null) return null;
            Vector3 here = wizard.transform.position, at = here;
            if (!NetManager.IsHost && (place != null || PlayerStateSync.HasStreamPos[wizard.playerID]))
            {
                Vector2 host = place ?? PlayerStateSync.LastStreamPos[wizard.playerID];
                at = new Vector3(host.x, host.y, here.z);
            }
            var info = Entity.GetTargetInfoFromObject(wizard.gameObject, Vector2.Distance(entity.transform.position, at));
            info.position += at - here;
            info.hurtBoxPosition += at - here;
            return info;
        }
    }

    // Reset the id counter once per level (before enemies spawn). Safe to attribute-patch:
    // LayoutGenerator is already attribute-patched elsewhere. Runs on both sides.
    [HarmonyPatch(typeof(LayoutGenerator), "StartGenerator")]
    internal static class EnemyIdResetPatch
    {
        [HarmonyPostfix]
        static void Postfix()
        {
            EnemyStateSync.ResetLevel();
            SurvivalRoomSync.Reset();
        }
    }
}
