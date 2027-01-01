using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The ice boss dashes behind a wave of ice that follows a wizard. For its last quarter the ice goes straight on, halfway between its way until
    // then and the way to the wizard. Each screen reckoned that from its own ice, its own boss and its own wizard: 17 degrees on the host, 22 and 31 on the guests, and at the
    // end the ice that hurts came up 4 units from where it was seen (playthrough-rush 2026-12-28_17-59-04, 95.6 to 96.4 s).
    // So the host says where its ice will end, as one more aim of the boss (HostAims), and a guest's goes there from where it is.
    // A guest's ice is a little behind, so the word is mostly here in time. If it is not, the ice turns as soon as it is.
    // Before that quarter it follows the host's in WaveWays, like every wave that steers.
    [ModFeature]
    internal static class IceDashEnd
    {
        private static readonly AccessTools.FieldRef<IceBoss.IceBossIceDashState, bool> Follows =
            AccessTools.FieldRefAccess<IceBoss.IceBossIceDashState, bool>("followWave");
        private static readonly AccessTools.FieldRef<IceBoss.IceBossIceDashState, IceWaveBase> Ice =
            AccessTools.FieldRefAccess<IceBoss.IceBossIceDashState, IceWaveBase>("mainIW");
        private static readonly AccessTools.FieldRef<Wave, Vector2> Newest = AccessTools.FieldRefAccess<Wave, Vector2>("lastWavePosition");
        private static readonly AccessTools.FieldRef<Wave, float> Spacing = AccessTools.FieldRefAccess<Wave, float>("calculatedSpacing");
        private static readonly AccessTools.FieldRef<Wave, int> Step = AccessTools.FieldRefAccess<Wave, int>("wavesElapsed");

        private static bool _waits; // guest: its ice goes straight on, and the host's word is not here yet; there is one ice boss

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(IceBoss.IceBossIceDashState), "ExecuteSkill"),
                prefix: new HarmonyMethod(typeof(IceDashEnd), nameof(Before)), postfix: new HarmonyMethod(typeof(IceDashEnd), nameof(After)));

        private static void OnSceneLoaded(string scene) => _waits = false;
        private static void OnSessionEnd() => _waits = false;

        private static void Before(IceBoss.IceBossIceDashState __instance, out bool __state) => __state = Follows(__instance);

        private static void After(IceBoss.IceBossIceDashState __instance, IceBoss ___parent, bool __state)
        {
            if (!NetManager.SessionActive) return;
            var ice = Ice(__instance);
            if (ice == null || Follows(__instance))
            {
                _waits = false;
                return;
            }
            if (__state)
            {
                EnemyTarget.CountPick(___parent); // on every screen, or its number would not fit
                if (NetManager.IsHost) Tell(___parent, ice);
                else _waits = true;
            }
            if (_waits && !NetManager.IsHost && EnemyStateSync.PuppetOf(___parent) is EnemyNetId puppet && EnemyStateSync.HostAim(puppet, EnemyTarget.NobodyStands(), out var end))
            {
                _waits = false;
                GoTo(ice, end);
            }
        }

        private static void Tell(IceBoss boss, Wave ice)
        {
            Vector2 at = Newest(ice), way = ice.moveVector;
            StraightEnd.EndOf(at.x, at.y, way.x, way.y, Spacing(ice), ice.maxWaveCount - Step(ice), out float x, out float y);
            EnemyStateSync.HostAims(boss, new Vector2(x, y));
        }

        private static void GoTo(Wave ice, Vector2 end)
        {
            Vector2 at = Newest(ice), way = ice.moveVector, before = way;
            int steps = ice.maxWaveCount - Step(ice);
            if (!StraightEnd.Turns(at.x, at.y, end.x, end.y, Spacing(ice), steps, ref way.x, ref way.y))
            {
                ThrottledLog.Info("ice-dash-late", $"[EnemySync] The ice boss's last ice keeps its own way: the host's ends {Vector2.Distance(at, end):0.0} units from it, and it has {steps} steps left.");
                return;
            }
            ice.moveVector = way;
            ThrottledLog.Info("ice-dash", $"[EnemySync] The ice boss's last ice goes where the host's does, {Vector2.Angle(before, way):0} degrees from its own way.");
        }
    }
}
