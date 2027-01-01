using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A few things of the game burst, pop or clang as they are destroyed. That is right for one whose time is up. One that a guest takes back was never there on
    // the host, and goes without it: the twenty swords of a Lightning Sword that had touched somebody on the guest's screen only went with twenty
    // bursts of lightning at once, louder than the arcana itself (arcana-meets-1 2026-12-28_16-59-22, 315.5 s).
    // Every OnDestroy of the game that shows or sounds something: these five, the water that a Creeping Tendril's leaves behind (it also lets go of its attack there), and
    // a snowman's, which is not taken back but ends as the host's does.
    // Four arcana end their own thing as they are left (OnExit), and the game destroys what is taken back only at the end of the frame. So the stun that came with the same word
    // still found the earth spike or the axe, and it burst: rocks on both guests, for a strike that the host never made (refused-counts-versus 2026-12-30_18-32-23, 22.2 s; soak-versus-4p
    // 2026-12-29_22-02-09). The axe strikes the ground there, and the ice sword has its sparks. The whirl of a Tornado Kick has its sound (TORNADOLEAP). What the other states call as they are left shows nothing
    // of a thing that has gone; a shot in the hand is LateShots' own matter.
    [ModFeature]
    internal static class QuietEnds
    {
        private static readonly HashSet<Type> Loud = new HashSet<Type>
        {
            typeof(LightningSwordSummon), typeof(AquaBubble), typeof(BoltRush), typeof(DragonGrade), typeof(ShockBox),
        };
        private static readonly Dictionary<Type, string> EndedByTheirCast = new Dictionary<Type, string>
        {
            { typeof(EarthSpike), "EndAttack" }, { typeof(EarthAxeBasic), "EndAttack" }, { typeof(IceSword), "EndSwing" }, { typeof(TornadoKickBase), "StopTornado" },
        };
        private static readonly AccessTools.FieldRef<BoltRush, Dictionary<int, GameObject>> Marks =
            AccessTools.FieldRefAccess<BoltRush, Dictionary<int, GameObject>>("markDict");

        private static readonly HashSet<int> _taken = new HashSet<int>(); // Unity's numbers of those that go at the end of this frame
#if DEBUG
        internal static int Count; // how many have gone without a sound
#endif

        private static void Patch(Harmony h)
        {
            foreach (var type in Loud) h.Patch(AccessTools.DeclaredMethod(type, "OnDestroy"), prefix: new HarmonyMethod(typeof(QuietEnds), nameof(GoesQuietly)));
            foreach (var one in EndedByTheirCast) h.Patch(AccessTools.DeclaredMethod(one.Key, one.Value), prefix: new HarmonyMethod(typeof(QuietEnds), nameof(HasGone)));
        }

        /// <summary>It is taken back, and will be destroyed now.</summary>
        internal static void Of(Component thing)
        {
            if (NetManager.IsConnected && (Loud.Contains(thing.GetType()) || EndedByTheirCast.ContainsKey(thing.GetType()))) _taken.Add(thing.GetInstanceID());
        }

        private static bool GoesQuietly(MonoBehaviour __instance)
        {
            if (_taken.Count == 0 || !_taken.Remove(__instance.GetInstanceID())) return true;
#if DEBUG
            Count++;
#endif
            // The marks over those that it ran through go with it.
            if (__instance is BoltRush rush && Marks(rush) != null)
                foreach (var mark in Marks(rush).Values)
                    if (mark != null) UnityEngine.Object.Destroy(mark);
            return false;
        }

        // It is destroyed at the end of this frame all the same.
        private static bool HasGone(MonoBehaviour __instance)
        {
            if (_taken.Count == 0 || !_taken.Remove(__instance.GetInstanceID())) return true;
#if DEBUG
            Count++;
#endif
            return false;
        }

        private static void OnSceneLoaded(string scene) => _taken.Clear();
        private static void OnSessionEnd()
        {
            _taken.Clear();
#if DEBUG
            Count = 0;
#endif
        }
    }
}
