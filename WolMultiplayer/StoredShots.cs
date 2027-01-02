using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // The bosses take their shots from a store and use them again. The ice boss gives his shards their speed once, as his store is made (IceBossWaterBarrageState.SetBossPoolVars). A shot that ends by the
    // host's word is stopped by its speed (PropSync.EndShot): the next shard out of the same one hung still in the air for a friend. So it gets its speed back as it goes into the store.
    // What else the mod changes on things from a store, and who puts it right: coverage/reused.tsv (PatchCheck, Reused.cs).
    [ModFeature]
    internal static class StoredShots
    {
        private sealed class Stopped
        {
            public Projectile Shot = null!;
            public float Speed;
        }

        private static readonly List<Stopped> _stopped = new List<Stopped>();

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => GoneThings.Sweep(_stopped, one => one.Shot == null);

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.ResetProjectile)), postfix: new HarmonyMethod(typeof(StoredShots), nameof(GoesBack)));

        /// <summary>It ends where it is, and flies no further until then.</summary>
        internal static void Stop(Projectile shot)
        {
            if (!shot.destroyOnDisable && shot.moveSpeed != 0f && !_stopped.Exists(one => ReferenceEquals(one.Shot, shot)))
                _stopped.Add(new Stopped { Shot = shot, Speed = shot.moveSpeed });
            shot.moveSpeed = 0f; // a long frame would carry it on
        }

        // The own one of every kind that is ever in a store calls this one.
        private static void GoesBack(Projectile __instance)
        {
            int at = _stopped.Count == 0 ? -1 : _stopped.FindIndex(one => ReferenceEquals(one.Shot, __instance));
            if (at < 0) return;
            __instance.moveSpeed = _stopped[at].Speed;
            _stopped.RemoveAt(at);
        }

        private static void OnSessionEnd()
        {
            foreach (var one in _stopped)
                if (one.Shot != null) one.Shot.moveSpeed = one.Speed;
            _stopped.Clear();
        }
    }
}
