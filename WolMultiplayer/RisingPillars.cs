using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A ring of eight solid pillars rises around the earth boss as he comes and as he goes, and pillars rise in his waves. The game's physics throws out whoever
    // stands there, into the ring on one screen and to either side of it on another: a guest's own wizard was thrown out to the right, put back into the ring by
    // OwnActionPrediction.Correct after a quarter of a second, thrown out to the left in the next step and put back again (playthrough-rush 2026-12-29_02-56-24,
    // 176.5 s). The copy of a friend went to and fro for half a second (2026-12-29_02-22-53).
    // So on a guest a wizard passes through the pillars that rise by it. The host's is pushed, and that alone says where the wizard goes. For anybody else they are solid as ever.
    // Its own legs do not take it further into one than the host's gets (WalksAgainst).
    [ModFeature]
    internal static class RisingPillars
    {
        private sealed class Pillar
        {
            public EarthPillar It = null!;
            public Collider2D Body = null!;
            public float RoseAt = -1f; // -1: it lies
            public readonly Collider2D?[] Passing = new Collider2D?[NetManager.MaxSlots]; // the feet of who passes through it
        }

        private static readonly List<Pillar> _pillars = new List<Pillar>();

#if DEBUG
        /// <summary>For the tests: how often a wizard began to pass through one.</summary>
        internal static int Count { get; private set; }
        internal static int WalksStopped { get; private set; } // physics steps
#endif

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_pillars, pillar => pillar.It == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthPillar), nameof(EarthPillar.Update)), postfix: new HarmonyMethod(typeof(RisingPillars), nameof(IsThere)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.FixedUpdate)), prefix: new HarmonyMethod(typeof(RisingPillars), nameof(BeforeStep)),
                postfix: new HarmonyMethod(typeof(RisingPillars), nameof(WalksAgainst)));
        }

        private static void OnSceneLoaded(string scene) => Forget();

        private static void OnSessionEnd()
        {
            Forget();
#if DEBUG
            Count = WalksStopped = 0;
#endif
        }

        private static void Forget()
        {
            foreach (var pillar in _pillars) StandsAgain(pillar);
            _pillars.Clear();
        }

        private static void IsThere(EarthPillar __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            foreach (var known in _pillars)
                if (ReferenceEquals(known.It, __instance)) return;
            foreach (var body in __instance.GetComponentsInChildren<Collider2D>(true))
                if (!body.isTrigger) _pillars.Add(new Pillar { It = __instance, Body = body });
        }

        private static void BeforeStep(Player __instance)
        {
            int slot = __instance.playerID;
            if (_pillars.Count == 0 || !NetManager.IsConnected || NetManager.IsHost || slot < 0 || slot >= NetManager.MaxSlots || __instance.floorContact == null) return;
            var feet = __instance.floorContact.GetComponent<Collider2D>();
            if (feet == null) return;
            bool another = false;
            for (int i = _pillars.Count - 1; i >= 0; i--)
            {
                var pillar = _pillars[i];
                if (pillar.It == null || pillar.Body == null)
                {
                    _pillars.RemoveAt(i);
                    continue;
                }
                if (!pillar.Body.enabled || !pillar.Body.gameObject.activeInHierarchy)
                {
                    StandsAgain(pillar);
                    pillar.RoseAt = -1f;
                    continue;
                }
                if (pillar.RoseAt < 0f) pillar.RoseAt = Time.fixedTime;
                another |= pillar.Passing[slot] != null;
            }
            if (!feet.enabled || feet.isTrigger) return;
            foreach (var pillar in _pillars)
            {
                if (pillar.RoseAt < 0f) continue;
                bool passes = pillar.Passing[slot] != null;
                var between = feet.Distance(pillar.Body);
                bool may = Overlap.PassesRising(passes, another, between.isValid ? between.distance : float.MaxValue, Time.fixedTime - pillar.RoseAt);
                if (may == passes) continue;
                Physics2D.IgnoreCollision(feet, pillar.Body, may);
                pillar.Passing[slot] = may ? feet : null;
                if (!may) continue;
#if DEBUG
                Count++;
                AutoTest.CoverageProbe.Hit("feature.RisingPillars");
#endif
                ThrottledLog.Info("rising-pillar", $"[Overlap] A pillar rises by wizard {slot}, at {(Vector2)__instance.transform.position}: it passes through");
            }
        }

        private const int MostTouched = 8; // at once: a wizard has room between two or three

        // After the game has set the speed for this step. Seen from where the host's wizard is: the one here may still be in the pillar, or on its other side.
        private static void WalksAgainst(Player __instance)
        {
            int slot = __instance.playerID;
            if (_pillars.Count == 0 || !NetManager.IsConnected || NetManager.IsHost || slot < 0 || slot >= NetManager.MaxSlots || __instance.rigidbody2D == null) return;
            Vector2 off = slot == NetManager.OwnSlot ? OwnActionPrediction.StillOff : WizardCopies.StillOff(slot);
            int count = 0;
            float[]? toX = null, toY = null, reaches = null;
            foreach (var pillar in _pillars)
            {
                if (count == MostTouched) break;
                var feet = pillar.Passing[slot];
                if (feet == null || pillar.Body == null || Physics2D.GetIgnoreLayerCollision(feet.gameObject.layer, pillar.Body.gameObject.layer)) continue;
                Vector2 to = (Vector2)(pillar.Body.bounds.center - feet.bounds.center) - off;
                float reach = pillar.Body.bounds.extents.x + feet.bounds.extents.x;
                if (to.magnitude > reach + Overlap.Touches) continue; // the host's has not come to it yet
                toX ??= new float[MostTouched];
                toY ??= new float[MostTouched];
                reaches ??= new float[MostTouched];
                toX[count] = to.x;
                toY[count] = to.y;
                reaches[count++] = reach;
            }
            Vector2 speed = __instance.rigidbody2D.velocity;
            if (count == 0 || !Overlap.StopsAtPillars(ref speed.x, ref speed.y, toX!, toY!, reaches!, count)) return;
            __instance.rigidbody2D.velocity = speed;
#if DEBUG
            WalksStopped++;
#endif
        }

        private static void StandsAgain(Pillar pillar)
        {
            for (int slot = 0; slot < pillar.Passing.Length; slot++)
            {
                var feet = pillar.Passing[slot];
                if (feet != null && pillar.Body != null) Physics2D.IgnoreCollision(feet, pillar.Body, false);
                pillar.Passing[slot] = null;
            }
        }
    }
}
