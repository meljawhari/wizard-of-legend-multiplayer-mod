using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A thunder archer's bolt strikes all wizards that it meets in one step, with a line of lightning from each to the next. Every screen decided for its own
    // bolt whom that was: the host's struck one wizard, and on a guest, where a friend stood closer, the lightning went on to that friend, who was not hit
    // (playthrough-fire 2026-12-28_18-25-11, 887.9 s). The host's word of each hit is mostly here before the copy of the bolt is there. So from the first
    // word on only those whom the host names are struck, each once, and also one that this copy did not touch itself (PropSync.EndShots). A bolt that has
    // touched somebody here is destroyed in that same frame, before the words are gone through: the others get their lightning from what it noted
    // (attack-meets-1 2026-12-28_22-35-45, ThunderArcher-bolt-two: at one wizard on the guest, at two on the host).
    // The spears of wizards are ReboundSync's.
    [ModFeature]
    internal static class BoltLines
    {
        private static readonly BoltTouches _touches = new BoltTouches();

#if DEBUG
        internal static bool Off = false; // attack-meets, by hand: as before the repair
#endif

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(ShockSpear), "HandleEntityCollision"), prefix: new HarmonyMethod(typeof(BoltLines), nameof(MayStrike)));

        private static void OnSceneLoaded(string scene) => _touches.Clear();
        private static void OnSessionEnd() => _touches.Clear();

        private static int NumberOf(ShockSpear bolt) => NetManager.IsConnected && !(bolt.parentEntity is Player) ? AttackDice.SeedOf(bolt) : 0;

        private static bool MayStrike(ShockSpear __instance, Entity __0)
        {
#if DEBUG
            if (Off) return true;
#endif
            if (!(__0 is Player wizard)) return true;
            int bolt = NumberOf(__instance);
            return bolt == 0 || _touches.Strikes(bolt, wizard.playerID, Time.time);
        }

        /// <summary>Host: whether this bolt has struck that wizard. One who evades it by a relic is touched all the same, and has no lightning.</summary>
        internal static bool HasStruck(ShockSpear bolt, int slot) => NumberOf(bolt) is int id && (id == 0 || _touches.HasStruck(id, slot, Time.time));

        private static readonly AccessTools.FieldRef<ShockSpear, bool> HasHit = AccessTools.FieldRefAccess<ShockSpear, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ShockSpear, bool> HasGrown = AccessTools.FieldRefAccess<ShockSpear, bool>("ricochetCalled");
        private static readonly AccessTools.FieldRef<ShockSpear, Entity> LastHit = AccessTools.FieldRefAccess<ShockSpear, Entity>("lastHitEntity");

        /// <summary>Guest: the host's bolt struck that wizard, and the copy is over. Its lines need only whom it struck last.</summary>
        internal static void StrikesAfterItsEnd(int shot, int slot)
        {
#if DEBUG
            if (Off) return;
#endif
            var wizards = GameController.playerScripts;
            if (!(AttackDice.GoneShot(shot) is ShockSpear bolt) || bolt.parentEntity is Player || slot >= wizards.Length || wizards[slot] == null
                || _touches.HasStruck(shot, slot, Time.time)) return;
            if (HasHit(bolt))
            {
                HasGrown(bolt) = true; // the game would make the attack of the bolt stronger, which is gone
                bolt.HandleEntityCollision(wizards[slot]);
            }
            else if (_touches.Strikes(shot, slot, Time.time)) // it ended at nobody here: the lines begin at the first whom the host names
            {
                HasHit(bolt) = true;
                LastHit(bolt) = wizards[slot];
            }
            ThrottledLog.Info("bolt-lines", $"[Bolt] over here, the host's struck wizard {slot} too");
        }

        /// <summary>Guest: the host's shot with this number has hit that wizard. Of a shot that is no bolt nobody asks.</summary>
        internal static void Told(int shot, int slot) => _touches.Told(shot, slot, Time.time);
    }
}
