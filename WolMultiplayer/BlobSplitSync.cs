using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A blob that dies splits into smaller ones. The game creates them without Enemy.Spawn, so they went the way of
    // enemies that every screen creates by itself: found again by place, at most 3 units apart. The fifteen blobs of a
    // super blob die at once in one heap; pairs were taken from one another, and what was left on both sides never
    // met: three small blobs fought unseen on the host while three stood still on the guests.
    // Now a split is a spawn like any other: the host says who split and where each part lands, with the id, and the
    // guest lets the game throw exactly that one. The message comes before that of the parent's death.
    // It also says from where and how high. The game looks for a free place around the one that split, takes any at random, and two bodies
    // that stand a little differently leave other places free: parts began up to 1.7 units from the host's (attack-meets 20-11-30, 83.8 s).
    // Every body in this game looks ahead of each step for what it would run into (continuous collision). In a heap that
    // costs more than in proportion to the pairs that touch, and it is done a hundred times a second: 42 small blobs of 14 that died
    // at once stopped the host for 2.8 and 1.9 seconds, and guests for a quarter (enemies-super-2, 2026-12-27, 168 pairs closer than half
    // a unit; 0.05 seconds with 54 pairs). The parts only look where they are after a step. They still push
    // each other apart and stop at walls: they would have to be faster than 25 units a second to get even a quarter of a unit into one.
    [ModFeature]
    internal static class BlobSplitSync
    {
        private const float ThrowRange = 10f; // as the game passes it
        private static readonly FieldInfo Parts = AccessTools.Field(typeof(SuperBlob), "childBlobContainer");

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Blob.BlobDeadState), "OnEnter"), prefix: new HarmonyMethod(typeof(BlobSplitSync), nameof(DeadPrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(SuperBlob.SuperBlobDeadState), "OnEnter"), prefix: new HarmonyMethod(typeof(BlobSplitSync), nameof(SuperDeadPrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Blob.BlobDeadState), "SpawnBlob"), postfix: new HarmonyMethod(typeof(BlobSplitSync), nameof(SplitPostfix)));
        }

        // Guest: no parts of its own.
        private static void DeadPrefix(Blob ___parent)
        {
            if (IsGuest) ___parent.divide = false;
        }

        private static void SuperDeadPrefix(SuperBlob.SuperBlobDeadState __instance)
        {
            if (IsGuest) __instance.blobSpawnCount = 0;
        }

        private static void SplitPostfix(Blob.BlobDeadState __instance, Blob __result)
        {
            if (!NetManager.IsHost || __result == null) return;
            LookNoFurther(__result);
            var parent = __instance.parent;
            var netId = parent.GetComponent<EnemyNetId>();
            var part = new ParentRef { Kind = EnemyWire.PartOf, Index = netId != null ? netId.Id : -1, ChildPath = "" };
            var thrown = __result.GetComponent<ThrownItem>();
            Vector2 lands = thrown != null ? thrown.targetPosition : (Vector2)__result.transform.position;
            Vector2 from = __result.transform.position;
            var how = new EnemyWire.Throw { FromX = from.x, FromY = from.y, Height = thrown != null ? thrown.throwHeight : 0f };
            EnemyStateSync.HostTell(MsgType.EnemySpawn, EnemyStateSync.HostBuildPartSpawn(__result, lands, how, part, parent.transform.parent));
        }

        internal static void LookNoFurther(Enemy part)
        {
            if (part.rigidbody2D != null) part.rigidbody2D.collisionDetectionMode = CollisionDetectionMode2D.Discrete;
        }

        internal static bool IsPart(ParentRef parent) => parent.Kind == EnemyWire.PartOf;

        // Null: this guest never had the one that split. The part then appears where it lands.
        internal static Enemy? GuestSplit(ParentRef parent, Vector2 lands, EnemyWire.Throw how)
        {
            if (!(EnemyStateSync.EntityOf(parent.Index) is Blob whole) || !(EnemyStateSync.StateOf(whole.fsm, "Dead") is Blob.BlobDeadState dead)) return null;
            Vector2 from = whole.transform.position;
            // Its parts begin hurt when a blow killed it. Here no blow counts, so they stood idle until the host's state came.
            var blow = whole.health.lastAttack;
            whole.health.lastAttack = blow ?? new AttackInfo();
            var part = dead.SpawnBlob(from, true, lands - from, ThrowRange);
            whole.health.lastAttack = blow;
            // The throw begins in the next frame, from where the part is then.
            part.transform.position = new Vector3(how.FromX, how.FromY, part.transform.position.z);
            if (part.rigidbody2D != null) part.rigidbody2D.position = new Vector2(how.FromX, how.FromY);
            if (part.GetComponent<ThrownItem>() is ThrownItem thrown && thrown != null) thrown.throwHeight = how.Height;
            if (whole is SuperBlob && Parts.GetValue(whole) is Transform parts && parts != null)
            {
                // As in SuperBlobDeadState.OnEnter. The victory waits until this container is empty.
                part.transform.SetParent(parts);
                part.divide = true;
                part.parentSummoner = whole.gameObject;
                part.summoned = true;
            }
            return part;
        }
    }
}
