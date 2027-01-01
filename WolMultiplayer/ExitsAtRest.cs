using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer
{
    // A guardian that is beaten makes the game slow down, shout "victory", drop a chest after 1.25 s and open the exit after 3.5 s; a boss much the same, with 1.5 s. Every screen counts that by
    // itself. Who joined later found a won room and had all of it once more, long after the others. In a world that the host's pause menu holds those clocks stand: there was neither a chest nor
    // a way out until the pause was over. So the host says whether its exit stands (SurvivalNews.ExitStands), and then all of it is there at once, in silence.
    // If the host's is still to come, the guest's own game does it as ever. The last boss has no portal: his end is played on the host's word (EndingSync).
    [ModFeature]
    internal static class ExitsAtRest
    {
        private const float OpensSec = 1f;
        private const int Steps = 20;
        private const int Over = -1; // no clock has this number, so the game takes it for one that has run out

        private static readonly AccessTools.FieldRef<ExitRoomEventHandler, bool> Called = AccessTools.FieldRefAccess<ExitRoomEventHandler, bool>("survivalRoomCreated");
        private static readonly AccessTools.FieldRef<ExitRoomEventHandler, bool> Won = AccessTools.FieldRefAccess<ExitRoomEventHandler, bool>("survivalRoomsCleared");
        private static readonly AccessTools.FieldRef<ExitRoomEventHandler, bool> Said = AccessTools.FieldRefAccess<ExitRoomEventHandler, bool>("announcementDisplayed");
        private static readonly AccessTools.FieldRef<ExitRoomEventHandler, int> OpensAt = AccessTools.FieldRefAccess<ExitRoomEventHandler, int>("portalStopwatchID");
        private static readonly AccessTools.FieldRef<ExitRoomEventHandler, SurvivalRoom> Guardian = AccessTools.FieldRefAccess<ExitRoomEventHandler, SurvivalRoom>("currentSRoom");
        private static readonly System.Reflection.MethodInfo DropChest = AccessTools.Method(typeof(ExitRoomEventHandler), "CreateTreasureChest");

        private static bool _now; // inside one of the game's own steps, which we hurry along

        /// <summary>Host, for whoever joins.</summary>
        internal static bool Stands => SceneLook.One<ExitPortal>() != null;

        private static bool IsOld => NetManager.IsConnected && !NetManager.IsHost && SurvivalRoomSync.HostsExitStands;

        private static void Patch(Harmony h)
        {
            var over = Own(nameof(IsOver));
            h.Patch(AccessTools.DeclaredMethod(typeof(ExitRoomEventHandler), "Update"), prefix: Own(nameof(FloorBegins)), postfix: Own(nameof(FloorOpens)), finalizer: over);
            var steps = typeof(BossRoomEventHandler).GetNestedTypes(AccessTools.all).First(type => type.Name.StartsWith("<ActivateExitPortal>", StringComparison.Ordinal));
            h.Patch(AccessTools.DeclaredMethod(steps, "MoveNext"), prefix: Own(nameof(BossBegins)), postfix: Own(nameof(BossGoesOn)), finalizer: over);
            // The rest of the show; PropSync.IsQuiet keeps the sounds and the shaking away.
            h.Patch(AccessTools.Method(typeof(StageTitleUI), "Announce"), prefix: Own(nameof(UnlessNow)));
            h.Patch(AccessTools.Method(typeof(StageTitleUI), "AnnounceVictory"), prefix: Own(nameof(UnlessNow)));
            h.Patch(AccessTools.Method(typeof(CastingCirclePool), "Spawn"), prefix: Own(nameof(UnlessNow)));
            h.Patch(AccessTools.Method(typeof(AnimEffect), "Play"), prefix: Own(nameof(UnlessNow)));
            h.Patch(AccessTools.Method(typeof(SpawnPortal), "Spawn"), prefix: Own(nameof(NothingIsNew)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Portal), "Start"), postfix: Own(nameof(StandsThere)));
        }

        private static void OnSessionEnd() => _now = false;

        private static HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ExitsAtRest), name);

        private static bool UnlessNow() => !_now;

        // The swirl out of which portals and enemies come. In a world that stands nothing comes out of one: it would hang in front of a portal that was there before, until the pause ends.
        private static bool NothingIsNew() => !_now && !ChestsAtRest.AreOld;

        // The portals between the exit, the shops and the start.
        private static void StandsThere(Portal __instance)
        {
            if (!ChestsAtRest.AreOld) return;
            foreach (var picture in __instance.GetComponentsInChildren<Animator>()) Finish(picture);
        }

        private static int Begin()
        {
            int before = (_now ? 1 : 0) | (PropSync.IsQuiet ? 2 : 0);
            _now = PropSync.IsQuiet = true;
            return before;
        }

        // -1: not begun by us.
        private static void IsOver(int __state)
        {
            if (__state < 0) return;
            _now = (__state & 1) != 0;
            PropSync.IsQuiet = (__state & 2) != 0;
        }

        private static void FloorBegins(ExitRoomEventHandler __instance, out int __state)
        {
            __state = -1;
            if (!Called(__instance) || Won(__instance) || !IsOld || Guardian(__instance) == null || !Guardian(__instance).roomCleared) return;
            __state = Begin();
            Won(__instance) = Said(__instance) = true;
            OpensAt(__instance) = Over;
            DropChest.Invoke(__instance, null);
        }

        private static void FloorOpens(int __state)
        {
            if (__state >= 0) Settle();
        }

        private static void BossBegins(out int __state) => __state = IsOld ? Begin() : -1;

        // One step after the other, without its waits.
        private static void BossGoesOn(object __instance, int __state, ref bool __result)
        {
            if (__state < 0) return;
            if (__result) __result = ((IEnumerator)__instance).MoveNext();
            else Settle();
        }

        private static void Settle()
        {
            var portal = Object.FindObjectOfType<ExitPortal>();
            Plugin.Log.LogInfo($"[Run] The host's exit stands already: {(portal != null ? "here too now" : "none came here")}");
            if (portal == null) return;
            foreach (var picture in portal.GetComponentsInChildren<Animator>()) Finish(picture);
        }

        /// <summary>A picture that has appeared long ago: its first animation is over.</summary>
        internal static void Finish(Animator picture)
        {
            if (!picture.isActiveAndEnabled) return;
            bool speaks = picture.fireEvents;
            picture.fireEvents = false;
            for (int i = 0; i < Steps; i++) picture.Update(OpensSec / Steps);
            picture.fireEvents = speaks;
        }
    }
}
