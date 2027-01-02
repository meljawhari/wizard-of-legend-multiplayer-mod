using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game counts the blows in a row on a stunned boss, small bosses and the practice dummy in the hub too, whoever strikes: from the
    // fifth on a line counts along, and a big text names the number when the stun is over. Each screen counted how often its own copy
    // flinched. A guest's flinches once for two quick blows, and its stun ends when the host's does, a moment before its own clock would
    // have brought up the text (fault-dropout-on-boss-start 2026-12-28_02-20-12, 92.8 s: six blows on the host, four on both guests, and no
    // text). Now only the host counts, and every screen shows its number when it does.
    // A boss that loses 30 % of its health in one stun breaks out of it at the next blow, with the burst and the sound of a signature. A guest's copy asked
    // for the health that it knew then, which may be that after a later blow: it burst as the host's boss died of the blow after (last-boss-3
    // 2026-12-28_04-31-08, 57.7 s). Now the host says so too, and a copy never breaks out by itself.
    // Fifty blows in a row are an achievement. The game gives it for the blows of all wizards together; between friends at their own computers it
    // is for the player whose wizard struck fifty of them. The host counts whose they were and tells that player.
    [ModFeature]
    internal static class HitCountSync
    {
        private const float LineSec = 3f; // the game's
        internal const int BurstParticles = 200; // the game's too; that of an ultimate has 80
        private static readonly Type[] Counting = { typeof(Boss.BossHurtState), typeof(MiniBoss.MiniBossHurtState), typeof(BossDummy.BossDummyHurtState) };

        private static readonly FlinchRow _row = new FlinchRow(); // guest
        private static object? _updating; // the stun whose count may end now
        private static readonly Dictionary<object, BlowsOfEach> _blows = new Dictionary<object, BlowsOfEach>(); // host: by the boss's stun

#if DEBUG
        internal static int RowsEnded, LastRow;
#endif

        private static bool IsGuest => NetManager.SessionActive && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.HitCount, (from, data) => Show(HitCount.Read(data)));

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(HitCountSync), name);
            foreach (var state in Counting)
                h.Patch(AccessTools.DeclaredMethod(state, nameof(BossDummy.BossDummyHurtState.OnEnter)), prefix: Own(nameof(StruckPrefix)), postfix: Own(nameof(StruckPostfix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Boss.BossHurtState), nameof(Boss.BossHurtState.OnEnter)), prefix: Own(nameof(StunPrefix)), postfix: Own(nameof(StunPostfix)));
            foreach (var state in Counting)
                h.Patch(AccessTools.DeclaredMethod(state, nameof(Boss.BossHurtState.Update)), prefix: Own(nameof(UpdateBegins)), finalizer: Own(nameof(UpdateEnds)));
            h.Patch(AccessTools.DeclaredMethod(typeof(StageTitleUI), nameof(StageTitleUI.AnnounceCombo)), postfix: Own(nameof(AnnouncedPostfix)));
        }

        // A guest's own count never gets far enough for a word. Its relics have nothing to do either: only the host drops the gold for a long row.
        private static void StruckPrefix(ref int ___minComboCount) => ___minComboCount = IsGuest ? int.MaxValue : HitCount.Least;

        private static void StruckPostfix(State<Entity> __instance, int ___hitCounter)
        {
            if (NetManager.SessionActive && NetManager.IsHost && !(__instance is BossDummy.BossDummyHurtState))
            {
                if (!_blows.TryGetValue(__instance, out var blows)) _blows[__instance] = blows = new BlowsOfEach(NetManager.MaxSlots);
                blows.Struck(__instance.fsm.previousStateName != __instance.name, ___hitCounter, StrikerOf(__instance.parent));
            }
            if (IsGuest && !(__instance is BossDummy.BossDummyHurtState)) _row.Flinched(Time.time);
            // As the game: in a boss rush that line is the clock's.
            if (___hitCounter >= HitCount.Least && (__instance is BossDummy.BossDummyHurtState || !Level.isBossRushMode)) Tell(HitCount.GoesOn, ___hitCounter);
        }

        // __state: the host's boss breaks out with this blow. The game asks the same a moment later; the burst itself is too short a method to patch.
        private static void StunPrefix(Boss.BossHurtState __instance, Boss ___parent, ref float ___recoveryHealthPercentage, out bool __state)
        {
            __state = NetManager.IsHost && NetManager.IsConnected && ___parent.fsm.previousStateName == __instance.name
                && ___parent.health.HealthPercentage < ___recoveryHealthPercentage;
            if (IsGuest) ___recoveryHealthPercentage = float.MinValue;
        }

        private static void StunPostfix(Boss ___parent, bool __state)
        {
            if (__state && EnemyStateSync.IdOf(___parent.fsm) is EnemyNetId boss) Tell(HitCount.BrokeFree, boss.Id);
        }

        // As the game finds the owner of a blow: a shot that outlives its wizard's cast still names the wizard's category. Without a friend here all are the own ones.
        private static int StrikerOf(Entity boss)
        {
            if (GameController.activePlayers.Length == 1) return NetManager.OwnSlot;
            var blow = boss.health.lastAttack;
            return blow == null ? -1 : blow.entity is Player wizard ? wizard.playerID : WizardCategory.SlotOf(blow.skillCategory, NetManager.MaxSlots);
        }

        private static void ForgetGone() => GoneThings.LetGoOf(_blows);
        private static void OnSessionEnd()
        {
            _blows.Clear();
#if DEBUG
            RowsEnded = LastRow = 0;
#endif
        }

        private static void UpdateBegins(object __instance) => _updating = __instance;
        private static void UpdateEnds() => _updating = null;

        private static void AnnouncedPostfix(int __0)
        {
#if DEBUG
            RowsEnded++;
            LastRow = __0;
#endif
            Tell(_updating is BossDummy.BossDummyHurtState ? HitCount.OverOnADummy : HitCount.Over, __0);
            if (!NetManager.SessionActive || !NetManager.IsHost || _updating == null || !_blows.TryGetValue(_updating, out var blows)) return;
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                if (blows.Of(slot) < HitCount.ForAchievement) continue;
                if (slot == NetManager.OwnSlot) OwnAchievements.Earned(Achievement.HitSpellCombo);
                else NetManager.SendToSlot(slot, MsgType.HitCount, new HitCount { What = HitCount.AllYours, Blows = Capped(blows.Of(slot)) }.Write());
            }
        }

        private static ushort Capped(int blows) => WireFit.UShort("blows in a row", blows);

        private static void Tell(byte what, int blows)
        {
            if (!NetManager.IsHost || !NetManager.IsConnected) return;
            NetManager.SendMsg(MsgType.HitCount, new HitCount { What = what, Blows = Capped(blows) }.Write());
        }

        private static void Show(HitCount host)
        {
            if (!IsGuest || LoadingScreen.loading) return;
            if (host.What == HitCount.BrokeFree)
            {
                if (EnemyStateSync.EntityOrFallen(host.Blows) is Boss boss && boss != null && boss.overdriveEffects != null) boss.OverdriveBurst(BurstParticles);
                return;
            }
            if (host.What == HitCount.AllYours)
            {
                if (_row.Bears(host.Blows, Time.time)) OwnAchievements.Earned(Achievement.HitSpellCombo);
                return;
            }
            if (host.What == HitCount.GoesOn)
                GameUI.BroadcastNoticeMessage(host.Blows + TextManager.GetUIText("bossRoom-comboCounter"), LineSec);
            else if (GameController.stageTitleUI != null) GameController.stageTitleUI.AnnounceCombo(host.Blows);
        }
    }
}
