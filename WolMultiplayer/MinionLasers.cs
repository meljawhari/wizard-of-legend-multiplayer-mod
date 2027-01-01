using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The big minion of the chaos signature fires lasers at some of the enemies around it, picked at random, whenever a
    // pause is over. Nothing about its state changes then, so the enemy stream does not tell of it and each screen fired at
    // others. The host names the directions, and a guest's minion only fires those.
    // The first volley comes as the minion appears, and a guest's copy may not have its id yet: it was dropped (helpers 2026-12-28_04-43-16,
    // one laser of 59). So it waits a moment for the copy.
    [ModFeature]
    internal static class MinionLasers
    {
        private const float BlastDelay = 0.35f; // as in the game
        private static readonly AccessTools.FieldRef<ChaosMinion, Transform> Core = AccessTools.FieldRefAccess<ChaosMinion, Transform>("coreTrans");
        private static readonly List<ushort> _fired = new List<ushort>();
        private static bool _firing; // host

        private static readonly HeldForId<ushort[]> _early = new HeldForId<ushort[]>(); // guest

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.MinionLasers, (from, data) =>
            {
                var directions = MinionLasersWire.Read(data, out int id);
                if (_early.Waits(id) || !TryShow(id, directions)) _early.Add(id, directions, Time.unscaledTime);
            });
            Pump.Add(651, "early minion lasers", () => _early.Deliver(Time.unscaledTime, TryShow)); // the news is delivered at 650
        }

        private static void OnSessionEnd() => _early.Clear();

        private static bool TryShow(int id, ushort[] directions)
        {
            if (!(EnemyStateSync.EntityOf(id) is ChaosMinion minion) || minion == null) return false;
            Show(minion, directions);
            return true;
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosMinion.ChaosMinionIdleState), "OnChase"),
                prefix: new HarmonyMethod(typeof(MinionLasers), nameof(MayFire)), finalizer: new HarmonyMethod(typeof(MinionLasers), nameof(HasFired)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosMinion), "CreateLaserBeam"), postfix: new HarmonyMethod(typeof(MinionLasers), nameof(Fired)));
        }

        private static bool MayFire(ChaosMinion ___parent)
        {
            if (!___parent.isUltimate || !WizardHelpers.IsOne(___parent)) return true;
            _firing = NetManager.IsHost;
            return NetManager.IsHost || !NetManager.IsConnected; // also before the guest's has its id
        }

        private static void Fired(Vector2 __1)
        {
            if (_firing) _fired.Add(MinionLasersWire.Direction(__1.x, __1.y));
        }

        private static void HasFired(ChaosMinion ___parent)
        {
            _firing = false;
            if (_fired.Count == 0) return;
            var netId = ___parent.GetComponent<EnemyNetId>();
            if (netId != null) NetManager.SendMsg(MsgType.MinionLasers, MinionLasersWire.Write(netId.Id, _fired.ToArray()));
            _fired.Clear();
        }

        private static void Show(ChaosMinion minion, ushort[] directions)
        {
            foreach (ushort direction in directions)
            {
                MinionLasersWire.Vector(direction, out float x, out float y);
                minion.CreateLaserBeam(Core(minion).position, new Vector2(x, y)).AutoBlast(BlastDelay);
            }
            minion.anim.Play(WizardHelpers.AttackState, -1, 0f);
        }
    }
}
