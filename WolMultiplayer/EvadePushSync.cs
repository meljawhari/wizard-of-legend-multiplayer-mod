using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Two things an attack does without Health.TakeDamage, so that WizardHitSync does not see them:
    //   - The target evades. Every instance rolled that for itself, so a guest could read "evade" over
    //     somebody who was hit. Now only the host's evades are shown.
    //   - Dragon breath and the tornado kick set the speed of whom they touch. For wizards the host's
    //     push counts; enemies follow the host's positions anyway. Only the pushed wizard's own player is
    //     told: everybody else sees it move by the host's positions.
    // Wire format: EvadePushWire.
    [ModFeature]
    internal static class EvadePushSync
    {
        internal static readonly MethodInfo NoteAttack = AccessTools.Method(typeof(Attack), "UpdateAttackHistory");
        private static bool _pushing; // one of the two attacks runs

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.EvadePush, (from, data) => GuestReceive(EvadePushWire.Read(data)));

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(EvadePushSync), name);
            h.Patch(AccessTools.Method(typeof(Attack), "EvadeAttack"), prefix: Own(nameof(EvadePrefix)), postfix: Own(nameof(EvadePostfix)));
            foreach (var pusher in new[] { AccessTools.Method(typeof(DragonBreath), "OnTargetHit"), AccessTools.Method(typeof(TornadoKickBase), "FixedUpdate") })
                h.Patch(pusher, prefix: Own(nameof(PusherPrefix)), finalizer: Own(nameof(PusherFinalizer)));
            h.Patch(AccessTools.Method(typeof(Entity), "ApplyKnockback"), prefix: Own(nameof(PushPrefix)), postfix: Own(nameof(PushPostfix)));
        }

        internal static bool MayEvade(Health target) => target.evadeCrit || target.evadeStat.CurrentValue > 0f;

        /// <summary>Guest: whether it is hit cannot be known here, so a hit on it is shown when the host says so. Not if both rolled the same number for it (EvadeDice).</summary>
        internal static bool InDoubt(Health target, AttackInfo? strike) => MayEvade(target) && !EvadeDice.Decided(strike, target);

        // Guest: the attack must still count as used, or it would try again on the next frame.
        private static bool EvadePrefix(Attack __instance, AttackInfo __0)
        {
            if (!IsGuest) return true;
            __0.sameAttackImmunityTime = 0.5f; // as the game does
            NoteAttack.Invoke(__instance, new object[] { __0.attackInfoKey, __0 });
            return false;
        }

        private static void EvadePostfix(Attack __instance, AttackInfo __0, Health ___targetHealth)
        {
            if (!NetManager.IsHost || ___targetHealth == null) return;
            var wizard = ___targetHealth.GetComponent<Player>();
            var enemy = ___targetHealth.GetComponent<EnemyNetId>();
            if (wizard == null && enemy == null) return;
            Vector2 from = __instance.transform.position;
            NetManager.SendMsg(MsgType.EvadePush, EvadePushWire.Write(new EvadePush
            {
                X = from.x, Y = from.y,
                Target = wizard != null ? (byte)wizard.playerID : EvadePush.Enemy,
                EnemyId = enemy != null ? (ushort)enemy.Id : (ushort)0,
                ByWizard = __0.skillCategory.Contains("Player"),
                ShieldStands = WindShield.Stands(enemy != null ? enemy.Entity : null)
            }));
        }

        private static void PusherPrefix() => _pushing = true;
        private static void PusherFinalizer() => _pushing = false;

        private static bool PushPrefix(Entity __instance, ref bool __result)
        {
            if (!_pushing || !IsGuest || !(__instance is Player)) return true;
            __result = false;
            return false;
        }

        private static void PushPostfix(Entity __instance, AttackInfo __0, bool __result)
        {
            if (!_pushing || !__result || !NetManager.IsHost || !(__instance is Player wizard)) return;
            NetManager.SendToSlot(wizard.playerID, MsgType.EvadePush, EvadePushWire.Write(new EvadePush
            {
                Push = true, Target = (byte)wizard.playerID, X = __0.knockbackVector.x, Y = __0.knockbackVector.y
            }));
        }

        private static void GuestReceive(EvadePush news)
        {
            if (LoadingScreen.loading || NetManager.PendingSceneName != null) return; // of another floor
            var wizards = GameController.playerScripts;
            Entity? target = news.Target == EvadePush.Enemy ? EnemyStateSync.EntityOf(news.EnemyId)
                : wizards != null && news.Target < wizards.Length ? wizards[news.Target] : null;
            if (target == null || target.health == null) return;
            if (news.Left)
            {
                if (target is Player left) PullEnds.Heard(left, news.X, news.Y);
                return;
            }
            if (news.Push)
            {
                var body = target.GetComponent<Rigidbody2D>();
                if (body == null) return;
                body.velocity = new Vector2(news.X, news.Y);
                OwnActionPrediction.Pushed();
                return;
            }
            Transform at = target.hurtBoxTransform != null ? target.hurtBoxTransform : target.transform;
            OverheadNumberPool.DisplayOverheadNumber(TextManager.GetUIText("combat-evade"), at.position,
                news.ByWizard ? Globals.evadeEnemyColor : Globals.evadeColor, OverheadNumber.defaultBorderColor,
                at.position, at, 0.5f, false, OverheadNumberIcon.None, 0);
            WindShield.Evaded(target, news.ShieldStands);
            // The game has the word over the target and the sound where the blow is: a shot flies on by then, and a minion's beam begins at the minion. The sound stood at the target, up to
            // 6.6 units from the host's (moments-random-versus 2026-12-31_01-57-21, 280.9 s; evade-dice 00-55-10, 20.2 s).
            SoundManager.PlayWithDistAndSPR("ImpactEvade", new Vector2(news.X, news.Y), 1f);
        }
    }
}
