using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A Chaos Ward stands for eight seconds and throws a cluster at the nearest enemy every one and a half. Each screen
    // looked for the nearest itself, so with two enemies about equally near they could throw at different ones. The host
    // names the place, and a guest's ward only throws there.
    // Whose ward it is says the category of its blows, not the body of its wizard: the arena makes all wizards anew for each round, and the ward stands on.
    // The host then knew no owner and said nothing, and the ward threw on its screen alone (moments-versus 2026-12-29_11-52-35, 331.3 s).
    [ModFeature]
    internal static class WardShots
    {
        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.WardShot, (from, data) => Show(WardShotWire.Read(data)));

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosWard), "FixedUpdate"), prefix: new HarmonyMethod(typeof(WardShots), nameof(Hold)));
            h.Patch(Throw, postfix: new HarmonyMethod(typeof(WardShots), nameof(Thrown)));
        }

        private static int OwnerOf(ChaosWard ward) => WizardCategory.SlotOf(Category(ward), NetManager.MaxSlots);

        // Guest: the pause between two throws never ends. (To refuse the throw itself would use up its dice, see AttackDice.)
        private static void Hold(ChaosQuickStopwatch ___atkStopwatch)
        {
            if (NetManager.IsConnected && !NetManager.IsHost) ___atkStopwatch.IsRunning = true;
        }

        private static void Thrown(ChaosWard __instance, Vector2 __0, Vector2 __1)
        {
            int owner = NetManager.IsHost ? OwnerOf(__instance) : -1;
            if (owner < 0) return;
            NetManager.SendMsg(MsgType.WardShot, WardShotWire.Write(new WardShot
            {
                Owner = (byte)owner, X = __0.x, Y = __0.y, TargetX = __1.x, TargetY = __1.y
            }));
        }

        private static readonly AccessTools.FieldRef<ChaosWard, string> Category = AccessTools.FieldRefAccess<ChaosWard, string>("skillCat");
        private static readonly System.Reflection.MethodInfo Throw = AccessTools.DeclaredMethod(typeof(ChaosWard), "CreateChaosCluster");

        private static void Show(WardShot shot)
        {
            var at = new Vector2(shot.X, shot.Y);
            var ward = Object.FindObjectsOfType<ChaosWard>().Where(w => OwnerOf(w) == shot.Owner)
                .OrderBy(w => Vector2.Distance(w.transform.position, at)).FirstOrDefault();
            // Whoever joined after the cast has no ward.
            if (ward != null) Throw.Invoke(ward, new object[] { (Vector2)ward.transform.position, new Vector2(shot.TargetX, shot.TargetY) });
            else ThrottledLog.Info("ward-shot", $"[Ward] P{shot.Owner} has none here");
        }
    }
}
