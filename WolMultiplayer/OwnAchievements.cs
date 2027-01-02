using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Achievements go to this computer's Steam account, for good, and the game asks for them wherever a wizard or a boss does something: in a
    // session also for what a friend's wizard did. What the whole group does counts for everybody, as with two players at one screen; what one
    // wizard does counts for its own player only (DeedOwner). The game's own call is stopped by SessionLoadout, whose patches online play cannot do without.
    //
    // Two of them the game asks for the group together, so the answer for the own wizard is found here:
    //  - the fight without a scratch: every wizard had to be unhurt, so a friend's scratch took it away, and who lay on the ground as the
    //    fight began got it for what the others did;
    //  - fifty blows in a row on a stunned boss: the host counts whose they were (HitCountSync).
    // The bonus of the relic for a fight without a scratch stays the group's, as in the game.
    [ModFeature]
    internal static class OwnAchievements
    {
        private static bool _own; // while the mod gives one that the own wizard has earned

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(BossRoomEventHandler), nameof(BossRoomEventHandler.CheckForPerfectFight)),
                postfix: new HarmonyMethod(typeof(OwnAchievements), nameof(FightIsOver)));

        /// <summary>Asked before every one, by the save protection.</summary>
        internal static bool May(Achievement which) =>
            !NetManager.SessionActive || DeedOwner.MayUnlock(which.ToString(), _own, !MuseumSync.CameIntoTheEnding);

        internal static void Earned(Achievement which)
        {
            Plugin.Log.LogInfo($"[Achievement] {which}: the own wizard did it");
            _own = true;
            try { AchievementManager.UnlockAchievement(which, true); }
            finally { _own = false; }
        }

        private static void FightIsOver(int[] ___playerStartHealthValues)
        {
            if (!NetManager.SessionActive || ___playerStartHealthValues == null) return;
            var own = SessionLoadout.OwnWizard();
            if (own == null || own.health == null || own.playerID >= ___playerStartHealthValues.Length) return;
            int atStart = ___playerStartHealthValues[own.playerID], now = own.health.CurrentHealthValue;
            if (DeedOwner.Unhurt(atStart, now)) Earned(Achievement.PerfectBoss);
            else Plugin.Log.LogInfo($"[Achievement] {Achievement.PerfectBoss}: not the own wizard, health {atStart} before and {now} after");
        }
    }
}
