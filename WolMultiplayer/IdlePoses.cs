using System;
using System.Collections.Generic;
using Chaos.AnimatorExtensions;
using Chaos.ArrayExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Random = UnityEngine.Random;

namespace WolMultiplayer
{
    // Tomi, Ward and Mimi (the spell book, the wardrobe and the relic chest) snap, blink or look around every few seconds. Each screen
    // rolled when and what, so friends beside each other saw another face all the time, and one saw the chest open and the other closed.
    // Now all do it at the same moments and with the same dice (SharedMoments).
    // The chest goes on from what it did last. If the screens differ in that, as after a talk, the same dice bring them together again.
    // In a room that has just appeared it begins with what it would have done until now. Else a screen that loaded a moment later than the other missed
    // a pose, and the chest stayed shut there for a while (attack-meets 2026-12-28_05-17-27: open on the guest 5.6 s before the host's).
    // The same for a pose that it missed since. A room that appeared within the half second in which a screen may still be late left the pose out of
    // what had been, and then its first frame took longer than the rest of that time: the guest's chest peeked where the host's opened, and shut
    // again (menus-drop 2026-12-28_11-14-07).
    [ModFeature]
    internal static class IdlePoses
    {
        private static readonly Dictionary<Type, SharedMoments> Moments = new Dictionary<Type, SharedMoments>
        {
            { typeof(SpellBookNpc), SharedMoments.OfTheBook() },
            { typeof(WardrobeNpc), new SharedMoments("WardrobeNpc", 2000, 5000) }, // the game's pauses
            { typeof(MimicNpc), new SharedMoments("MimicNpc", 4000, 7000) },
        };

        private const int Expired = -1; // no stopwatch has this number, so the game takes it for one that is over

        private const int Past = 40; // poses: whatever it did before the first, it does the same after that many
        private static MimicNpc? _chest;

        private static long HostMs => PauseSync.WorldMs; // stands with the pictures, so a pause changes nothing in when the book has breathed

        private static readonly AccessTools.FieldRef<SpellBookNpc, bool> BookRests = AccessTools.FieldRefAccess<SpellBookNpc, bool>("returnAnimPlayed");
        private static readonly AccessTools.FieldRef<WardrobeNpc, bool> WardrobeRests = AccessTools.FieldRefAccess<WardrobeNpc, bool>("closeAnimPlayed");
        private static int _book, _wardrobe; // Unity's numbers of those that this screen has seen

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(IdlePoses), name);
            foreach (var kind in new[] { typeof(SpellBookNpc), typeof(WardrobeNpc) })
                h.Patch(AccessTools.DeclaredMethod(kind, "HandleIdleAnim"), prefix: Own(nameof(PosePrefix)), finalizer: Own(nameof(PoseFinalizer)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MimicNpc), "Update"), prefix: Own(nameof(ChestPrefix)), finalizer: Own(nameof(ChestFinalizer)));
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            if (_chest == null) _chest = null; // Unity's null: a chest that is gone
        }

        // The game's method does nothing else than this pose.
        private static bool PosePrefix(Npc __instance, ref int ___idleAnimTimer, Animator ___anim, string[] ___idleAnimNames, out object? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) return true;
            if (IsNew(__instance) && PauseSync.HostHolds) GoOnAsTheHosts(__instance, ___anim, ___idleAnimNames);
            if (!Moments[__instance.GetType()].IsDue(HostMs, out int seed)) return false;
            ___idleAnimTimer = Expired;
            __state = Random.state;
            Random.InitState(seed);
            return true;
        }

        // From when on it rests: its first picture is played before.
        private static bool IsNew(Npc npc)
        {
            bool isBook = npc is SpellBookNpc;
            if (!(isBook ? BookRests((SpellBookNpc)npc) : WardrobeRests((WardrobeNpc)npc))) return false;
            ref int seen = ref _wardrobe;
            if (isBook) seen = ref _book;
            if (seen == npc.GetInstanceID()) return false;
            seen = npc.GetInstanceID();
            return true;
        }

        // Who comes into a world that stands sees the host's in the middle of a pose, or of its breath after it, and both go on together. Else the book closed once more on the host only
        // (pause-alone 2026-12-30_10-53-56), and its breath was behind for the next one. No sound of what was before.
        private static void GoOnAsTheHosts(Npc npc, Animator body, string[] poses)
        {
            const int StepMs = 50; // one change of picture in each
            Moments[npc.GetType()].GoOn(HostMs, out int seed, out int sinceMs);
            var dice = Random.state;
            Random.InitState(seed);
            string pose = poses.GetRandomValue();
            Random.state = dice;
            bool speaks = body.fireEvents;
            body.fireEvents = false;
            body.Play(pose, -1, 0f);
            for (int left = sinceMs; left > 0; left -= StepMs) body.Update(Mathf.Min(left, StepMs) / 1000f);
            body.fireEvents = speaks;
        }

        private static void OnSessionEnd() => _book = _wardrobe = 0;

        // It strikes none while its menu is open or the last pose is not over: then it may still do so a moment later.
        private static void PoseFinalizer(Npc __instance, int ___idleAnimTimer, object? __state)
        {
            if (__state != null) End(__instance, __state, ___idleAnimTimer != Expired);
        }

        // As MimicNpc.Update chooses. Only the pose that is left is shown: no sound, and nobody sees it open or shut.
        private static void BeginAsTheOthers(Animator body, WeightedRandomizer whileOpen, WeightedRandomizer whileShut, ref bool closed, ref string last)
        {
            var dice = Random.state;
            closed = true;
            last = Shut;
            foreach (int seed in Moments[typeof(MimicNpc)].SeedsOfThePast(HostMs, Past))
            {
                Random.InitState(seed);
                string next = last;
                for (int i = 0; i < 5 && next == last; i++) next = (closed ? whileShut : whileOpen).GetRandomItem().name;
                last = next;
                closed = next == "Close" || closed && next != "Open";
            }
            Random.state = dice;
            body.Play(closed ? Shut : "Opened", -1, 1f);
        }

        private const string Shut = "Closed";

#if DEBUG
        internal static void Forget() => _chest = null; // hit-count: as if the room had just appeared
        internal static bool ChestIsDue => Moments[typeof(MimicNpc)].IsDue(HostMs, out _);
#endif

        private static void ChestPrefix(MimicNpc __instance, ChaosQuickStopwatch ___animStopwatch, Animator ___anim, WeightedRandomizer ___openAnimRandomizer,
            WeightedRandomizer ___closeAnimRandomizer, ref bool ___closed, ref string ___lastAnim, out object? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) _chest = null; // another host has another clock
            if (!NetManager.SessionActive || ___animStopwatch == null) return;
            var moments = Moments[typeof(MimicNpc)];
            bool used = RoomKeepers.ChestIsUsed(__instance), isNew = _chest != __instance;
            if (used && !isNew) moments.Settle(HostMs); // it looks as the talk left it, on every screen
            else if (!used && (isNew || moments.HasMissed(HostMs) && AnimationExtension.AnimPlayed(___anim, 1f)))
            {
                _chest = __instance;
                moments.Settle(HostMs);
                BeginAsTheOthers(___anim, ___openAnimRandomizer, ___closeAnimRandomizer, ref ___closed, ref ___lastAnim);
            }
            bool due = moments.IsDue(HostMs, out int seed);
            if (due || !___animStopwatch.IsRunning) ___animStopwatch.IsRunning = !due; // starts it anew if it ran out too early
            if (!due) return;
            __state = Random.state;
            Random.InitState(seed);
            RoomKeepers.Lend(__instance);
        }

        private static void ChestFinalizer(Npc __instance, ChaosQuickStopwatch ___animStopwatch, object? __state)
        {
            RoomKeepers.GiveBack(__instance);
            if (__state != null) End(__instance, __state, ___animStopwatch.IsRunning);
        }

        private static void End(Npc npc, object dice, bool struck)
        {
            Random.state = (Random.State)dice;
            if (struck) Moments[npc.GetType()].Done(HostMs);
        }
    }
}
