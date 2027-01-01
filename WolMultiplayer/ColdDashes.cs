using System;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A dash during its cooldown is a plain one, and every screen asked its own clock. A guest that dashed as its own cooldown was just over, with the host's still running,
    // saw its wall of fire, which burnt nobody, and its cooldown began anew there alone: its next dash was plain on its screen and burnt on the host's. The other way round a guest saw a
    // plain dash, and the host's wizard waited for its cooldown and then did the one with everything.
    // Now the press says that it was a plain dash, and it is one on every screen. Where the host's clock still runs and the guest's did not, the host says so (ArcanaRest).
    // A friend's copy goes by its player's press, not by its own clock.
    [ModFeature]
    internal static class ColdDashes
    {
        private static PlainDash[,] _dashes = New();

        private static PlainDash[,] New()
        {
            var all = new PlainDash[NetManager.MaxSlots, InputState.Skills];
            for (int slot = 0; slot < all.GetLength(0); slot++)
                for (int skill = 0; skill < all.GetLength(1); skill++) all[slot, skill] = new PlainDash();
            return all;
        }

        private static readonly AccessTools.FieldRef<Player, bool> OutOfASlide = AccessTools.FieldRefAccess<Player, bool>("dashSlideIgnored");

        private static readonly bool[,] _saidPlain = new bool[NetManager.MaxSlots, InputState.Skills]; // its last dash there: its player's screen had said so before it began here

        private static void OnSessionEnd()
        {
            _dashes = New();
            Array.Clear(_saidPlain, 0, _saidPlain.Length);
        }

        /// <summary>This dash, which has begun, met its cooldown. A relic can have made it a full one all the same.</summary>
        internal static bool IsPlain(Player.BaseDashState dash) => !dash.prevCDWasReady;

        /// <summary>The word that it was a plain dash there came after it began here. A friend's copy lets go of what it had beyond that. The host does not take back a dash
        /// that may have hurt by now: it logs it, and no recording has shown it so far, for the host's wizard is behind its player's.</summary>
        internal static void WasPlainAfterAll(Player.BaseDashState dash)
        {
            if (IsPlain(dash) || !Find(dash, out var wizard, out int skill)) return;
            var cast = AttackDice.LastCast(wizard.playerID, skill);
            if (NetManager.IsHost) ThrottledLog.Info("dash-late", $"[Input] P{wizard.playerID}: {dash.skillID} (press {cast.Press}) was a plain dash on its player's screen, and the word of it came too late");
            else if (cast.IsKnown) HostWasPlain(wizard, skill, cast);
        }

        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseDashState), "OnEnter"),
            prefix: new HarmonyMethod(typeof(ColdDashes), nameof(Before)), postfix: new HarmonyMethod(typeof(ColdDashes), nameof(After)));

        private static bool Find(Player.BaseDashState dash, out Player wizard, out int skill)
        {
            wizard = dash.parent;
            skill = wizard == null ? -1 : Array.IndexOf(wizard.assignedSkills, dash);
            return NetManager.SessionActive && skill >= 0 && skill < InputState.Skills && wizard!.playerID >= 0 && wizard.playerID < NetManager.MaxSlots;
        }

        // Out of a slide a dash is what the one before it was: the game sees to that.
        private static void Before(Player.BaseDashState __instance)
        {
            if (!Find(__instance, out var wizard, out int skill)) return;
            int slot = wizard.playerID;
            if (OutOfASlide(wizard)) return; // and what its player's screen had said of that one holds for it too
            _saidPlain[slot, skill] = false;
            if (slot == NetManager.OwnSlot) return;
            // The press can say nothing of a dash that begins later, from a button that stays down, nor beside another button of the same picture: the first one's word goes with it.
            // The word about the cast itself comes with every input from its beginning on, and the wizard here is behind.
            bool first = AttackDice.CastsSincePress(slot, skill) == 0;
            bool fullThere = first && NetManager.WasFullThere(slot, skill), plainThere = first && NetManager.WasPlainThere(slot, skill);
            if (CastHands.NextDashIsTold(slot, skill, out bool plain))
            {
                plainThere = plain;
                fullThere = !plain;
            }
            _saidPlain[slot, skill] = plainThere;
            var goes = _dashes[slot, skill].Of(AttackDice.LastPress(slot, skill), AttackDice.NextCast(slot, skill), fullThere, plainThere, NetManager.IsHost, Time.unscaledTime);
            var cooldown = __instance.cooldownRef;
            if (goes == PlainDash.Goes.ByClock || cooldown == null || cooldown.Ready == (goes == PlainDash.Goes.Full)) return;
            ThrottledLog.Info("dash-clock", $"[Input] P{slot}: {__instance.skillID} is {(goes == PlainDash.Goes.Full ? "ready" : "a plain dash")} as on its player's screen, against the clock here");
            if (goes == PlainDash.Goes.Full)
            {
                // Every dash of the game has charges. The host's word that this one is back can come after its player's dash; what the copy has left is the host's again right after it.
                if (__instance.isChargeSkill)
                {
                    ChaosStopwatch.Stop(cooldown.delayStopwatchID);
                    cooldown.delayStopwatchID = -1;
                    cooldown.chargeCount = Mathf.Max(cooldown.chargeCount, 1);
                }
                else cooldown.Reset();
                return;
            }
            // The game's own way to a plain dash that asks no clock.
            OutOfASlide(wizard) = true;
            __instance.prevCDWasReady = false;
        }

        private static void After(Player.BaseDashState __instance)
        {
            if (!Find(__instance, out var wizard, out int skill)) return;
            var cast = AttackDice.LastCast(wizard.playerID, skill);
            if (!cast.IsKnown) return;
            // Not cooldownReady: a relic can make a plain dash a full one, and it rolls the same everywhere.
            bool plain = IsPlain(__instance);
            _dashes[wizard.playerID, skill].Begun(cast.Press, cast.Number, plain);
            if (plain && NetManager.IsHost && wizard.playerID != NetManager.OwnSlot && !_saidPlain[wizard.playerID, skill])
                ArcanaRest.TellPlain(wizard, skill, cast);
        }

        /// <summary>The own wizard's dash that began at once with this press met its cooldown.</summary>
        internal static bool OwnWasPlain(int skill, ushort press) => _dashes[NetManager.OwnSlot, skill].WasPlain(press);

        /// <summary>Guest: this dash of the host's wizard was a plain one. The button can stay down for more than one: dash, fireball, dash.</summary>
        /// <param name="rest">How long it has to rest there, 0 = not known: the clock here goes on.</param>
        internal static void HostWasPlain(Player wizard, int skill, CastId cast, float rest = 0f)
        {
            int slot = wizard.playerID;
            if (!_dashes[slot, skill].HostWasPlain(cast.Press, cast.Number, Time.unscaledTime)) return;
            ThrottledLog.Info("dash-plain", $"[Input] P{slot}: its dash (press {cast.Press}, number {cast.Number}) met the cooldown on the host, a plain one: what it had beyond that goes, and it rests as there", burst: 20);
            LateShots.TakePlain(wizard, skill, cast.Press, cast.Number);
            // It has no charge left there, and the next comes when the host's does. This screen's clock had begun a whole rest anew.
            if (rest > 0f && wizard.assignedSkills[skill] is Player.BaseDashState dash && dash.isChargeSkill) PlayerStateSync.NextChargeIn(wizard, dash, rest);
        }
    }
}
