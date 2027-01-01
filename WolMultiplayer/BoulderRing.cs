using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A charged Exploding Boulder throws a ring of thirteen caltrops as it bursts, but none to a place in a wall. Each screen looked for itself, and a boulder that bursts at a wall is
    // up to one step of physics (0.2 units) further on one screen: the host threw ten and the guest eight, or the other way round (throws-land 2026-12-29_23-40-52). Besides, they were
    // numbered in the order in which they were thrown, so after one that was left out each got the word of its neighbour.
    // Now each has the number of its place in the ring, and the host says which places stayed empty. A guest takes one back that the host has not, and throws one that it left out.
    // Where each comes down is told by ThrowLanding.
    [ModFeature]
    internal static class BoulderRing
    {
        private const int Places = 13;      // one in the middle, six around it, six around those
        private const float WordSec = 2f, LifeSec = 3.5f; // LifeSec: as ExplodingBoulder.CreateCaltrop

        private sealed class Ring
        {
            public ExplodingBoulder Boulder = null!;
            public readonly ThrownCaltrop?[] Thrown = new ThrownCaltrop?[Places];
            public readonly int[] Seeds = new int[Places];
            public int Next, Slot;
            public Vector2 From;
            public AttackInfo? Info;
            public float At;
        }

        private static Ring? _bursts; // the one that throws its ring right now
        private static readonly List<Ring> _rings = new List<Ring>(); // guest: of these the host's word can still come

        private static readonly AccessTools.FieldRef<ExplodingBoulder, ThrownCaltrop> Made = AccessTools.FieldRefAccess<ExplodingBoulder, ThrownCaltrop>("currentTC");
        private static readonly AccessTools.FieldRef<ExplodingBoulder, Vector2> Middle = AccessTools.FieldRefAccess<ExplodingBoulder, Vector2>("currentPosition");
        private static readonly AccessTools.FieldRef<ExplodingBoulder, AttackInfo> Hurts = AccessTools.FieldRefAccess<ExplodingBoulder, AttackInfo>("caltropInfo");

#if DEBUG
        /// <summary>For the throws-land scenario: this screen finds a wall at that place of each ring. -1: nowhere.</summary>
        internal static int WallAt = -1;
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(653, "boulder rings", Tick); // the news is delivered at 650

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(ExplodingBoulder), "CreateCaltropRing"),
                prefix: new HarmonyMethod(typeof(BoulderRing), nameof(Begins)), postfix: new HarmonyMethod(typeof(BoulderRing), nameof(IsThrown)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ExplodingBoulder), "CreateCaltrop"),
                prefix: new HarmonyMethod(typeof(BoulderRing), nameof(Throws)), postfix: new HarmonyMethod(typeof(BoulderRing), nameof(HasThrown)));
#if DEBUG
            h.Patch(AccessTools.DeclaredMethod(typeof(ExplodingBoulder), "CreateCaltrop"), prefix: new HarmonyMethod(typeof(BoulderRing), nameof(MayThrow)));
#endif
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _bursts = null;
            _rings.Clear();
        }

        private static void Begins(ExplodingBoulder __instance)
        {
            if (!NetManager.IsConnected && !NetManager.IsHost || AttackDice.NumberFrom(__instance, nameof(ThrownCaltrop), 0) == 0) return;
            _bursts = new Ring { Boulder = __instance, Slot = TargetCaughtSync.CasterOf(__instance) };
            for (int i = 0; i < Places; i++) _bursts.Seeds[i] = AttackDice.NumberFrom(__instance, nameof(ThrownCaltrop), i);
        }

        private static void Throws(ExplodingBoulder __instance, out ThrownCaltrop? __state) => __state = Made(__instance);

#if DEBUG
        private static bool MayThrow() => _bursts == null || _bursts.Next != WallAt;
#endif

        private static void HasThrown(ExplodingBoulder __instance, ThrownCaltrop? __state)
        {
            if (_bursts == null || _bursts.Next >= Places) return;
            int place = _bursts.Next++;
            var made = Made(__instance);
            if (made == null || ReferenceEquals(made, __state)) return;
            _bursts.Thrown[place] = made;
            AttackDice.Give(made, _bursts.Seeds[place]);
        }

        private static void IsThrown(ExplodingBoulder __instance)
        {
            var ring = _bursts;
            _bursts = null;
            if (ring == null) return;
            if (NetManager.IsHost)
            {
                for (int i = 0; i < ring.Next; i++)
                    if (ReferenceEquals(ring.Thrown[i], null))
                        NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = ring.Seeds[i], Target = Rebound.Nobody, EnemyId = Rebound.NotThrown }));
                return;
            }
            ring.From = Middle(__instance);
            ring.Info = Hurts(__instance);
            ring.At = Time.time;
            _rings.Add(ring);
            Settle(ring); // the word can be here already
        }

        private static void Tick()
        {
            if (!IsGuest || _rings.Count == 0) return;
            _rings.RemoveAll(ring => Time.time - ring.At > WordSec);
            foreach (var ring in _rings) Settle(ring);
        }

        private static void Settle(Ring ring)
        {
            for (int i = 0; i < Places; i++)
            {
                var here = ring.Thrown[i];
                if (!ReferenceEquals(here, null))
                {
                    if (ThrowLanding.IsNotThrown(ring.Seeds[i])) TakeBack(ring, here!);
                }
                else if (ThrowLanding.TakePlace(ring.Seeds[i]) is Vector2 place) ring.Thrown[i] = ThrowTo(ring, ring.Seeds[i], place);
            }
        }

        private static void TakeBack(Ring ring, ThrownCaltrop caltrop)
        {
            if (caltrop == null) return;
            if (SyncRecorder.On && ring.Slot >= 0) SyncRecorder.ThingTakenBack(ring.Slot, nameof(ThrownCaltrop), nameof(Player.UseExplodingBoulder), Time.time - ring.At, true);
            Object.Destroy(caltrop.gameObject);
            ThrottledLog.Info("caltrop-back", $"[Rebound] P{ring.Slot}: a caltrop of the boulder at {ring.From} is taken back, the host has none there", burst: 5);
        }

        // As ExplodingBoulder.CreateCaltrop, without its look for a wall and straight to the host's place.
        private static ThrownCaltrop ThrowTo(Ring ring, int seed, Vector2 place)
        {
            var caltrop = Globals.ChaosInst<ThrownCaltrop>(ThrownCaltrop.Prefab, null, ring.From, null);
            caltrop.attack.SetAttackInfo(ring.Info, -1);
            caltrop.lifeTime = LifeSec;
            AttackDice.Give(caltrop, seed);
            ThrowLanding.GoesTo(caltrop, seed, place);
            ThrottledLog.Info("caltrop-late", $"[Rebound] P{ring.Slot}: a caltrop of the boulder at {ring.From} is thrown to {place}, as on the host", burst: 5);
            return caltrop;
        }
    }
}
