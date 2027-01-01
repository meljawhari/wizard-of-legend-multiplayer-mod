using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Host: a guest saw a cast that its wizard here never made, for any other reason than a stun. Only a stun, a standstill and a pull were told. In cooldown-edge
    // 2026-12-29_16-04-58 (20.3 s) the host's wizard had 231 ms of its cooldown left: the guest's Fireball flew, hit nobody, and the arcana rested its whole 5 s there. Now the
    // press counts as one that began nothing (StunnedInput.BeganNothingHere), which every guest knows how to take back, and the guests hear how long the arcana rests here.
    [ModFeature]
    internal static class RefusedPresses
    {
        private static UnansweredPress[,] _presses = New();

        private static UnansweredPress[,] New()
        {
            var all = new UnansweredPress[NetManager.MaxSlots, InputState.Skills];
            for (int slot = 0; slot < all.GetLength(0); slot++)
                for (int skill = 0; skill < all.GetLength(1); skill++) all[slot, skill] = new UnansweredPress();
            return all;
        }

        private static void OnSessionEnd() => _presses = New();

        /// <summary>Before the wizard's turn, once PlayerStateSync knows whether it is stunned. Not the basic arcana, which is never taken back: a press of it asks for the next blow.</summary>
        internal static void Look(Player wizard, StunnedInput news, bool stunned)
        {
            int slot = wizard.playerID, all = PlayerStateSync.ArcanaOf(wizard).Length;
            bool free = PlayerStateSync.IsFree(wizard);
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                ushort press = NetManager.LastPress(slot, skill);
                if (_presses[slot, skill].SaysAgain(press, stunned || NetManager.PressIgnored(slot), AttackDice.CastsSincePress(slot, skill),
                    NetManager.IsButtonDown(slot, skill))) news.BeganNothingHere(press, skill, true);
                if (skill == 0) continue;
                if (!_presses[slot, skill].BeganNothing(press, NetManager.WasCastThere(slot, skill), AttackDice.CastsSincePress(slot, skill),
                    stunned || NetManager.PressLeftOut(slot, skill), free, NetManager.IsButtonDown(slot, skill), (int)(Time.unscaledTime * 1000f))) continue;
                news.BeganNothingHere(press, skill, !NetManager.IsButtonDown(slot, skill));
                var arcana = skill < all ? wizard.assignedSkills[skill] : null;
                float rest = arcana != null ? ArcanaRest.TellRefused(wizard, skill, press) : 0f;
                ThrottledLog.Info("began-nothing", $"[InputRelay] Skill{skill} was a cast on the screen of P{slot} (press {press}), and nothing here: "
                    + $"{arcana?.skillID ?? "no arcana"} rests {rest * 1000f:F0} ms, the wizard is in {wizard.fsm?.currentStateName}. The guests are told", burst: 20);
            }
        }
    }
}
