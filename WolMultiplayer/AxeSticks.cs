using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A whirling axe is a body that flies by its speed and stops at walls, and the only loose thing of the game with a collider for just that ("WallStopper"). It is thrown from one unit
    // behind its wizard, and nobody looks whether that is inside a wall. In moments-random-fight 2026-12-30_06-19-51, 183.2 s, the host's wizard stood 0.2 units nearer to the wall behind
    // him than on the guests: his axe stuck there, 0.4 units from its throw, and could not come back either, while both guests saw it fly 8 units and return. As long
    // as it is held the arcana is not ready.
    // Only the engine knows that a wall holds it. So the host looks in each step of the physics (AxeWatch) and says where it is held, where it came down, and when it is free again.
    // A copy that is elsewhere goes there, through what stands in its way here, until it is back at its wizard (AxeLead).
    // The crater belongs to where the host's comes down. An own axe comes down before the host's word can be here, so one that a wall held on this screen keeps its crater back until
    // then (throws-land 2026-12-30_15-35-04, 25.2 s: the axe lay with the host's, and its crater 7.9 units away). Nothing else is seen, heard or felt as it lands.
    // What else flies by itself with a solid body begins at a place that is free (EarthWheel, PhantomRogue: Globals.GetSafeLinecastVector), or its place is told: coverage/helper-places.tsv.
    [ModFeature]
    internal static class AxeSticks
    {
        private const string Kind = "axe";

        private sealed class Throw
        {
            public WhirlingAxe It = null!;
            public int Id;
            public Collider2D[] Solid = new Collider2D[0];
            public AxeWatch Watch = new AxeWatch(); // host
            public AxeLead Lead = new AxeLead();    // guest
            public Vector2 DownAt;                  // guest: it came down here, and its crater waits for the host's word
            public float CraterUntil;               // 0: none waits
        }

        private static readonly List<Throw> _axes = new List<Throw>(); // the last throw of each
        private static readonly EarlyNews<Rebound> _words = new EarlyNews<Rebound>(); // guest

        private static readonly AccessTools.FieldRef<WhirlingAxe.IdleState, bool> Orbits = AccessTools.FieldRefAccess<WhirlingAxe.IdleState, bool>("isOrbiting");
        private static readonly AccessTools.FieldRef<WhirlingAxe.AttackState, bool> IsPlaced = AccessTools.FieldRefAccess<WhirlingAxe.AttackState, bool>("reposCompleted");
        private static readonly AccessTools.FieldRef<WhirlingAxe.AttackState, bool> HasFlown = AccessTools.FieldRefAccess<WhirlingAxe.AttackState, bool>("atkCompleted");
        private static readonly AccessTools.FieldRef<WhirlingAxe.AttackState, bool> HasLain = AccessTools.FieldRefAccess<WhirlingAxe.AttackState, bool>("delayCompleted");
        private static readonly AccessTools.FieldRef<WhirlingAxe, FSM> Fsm = AccessTools.FieldRefAccess<WhirlingAxe, FSM>("fsm");
        private static readonly AccessTools.FieldRef<WhirlingAxe, bool> IsReady = AccessTools.FieldRefAccess<WhirlingAxe, bool>("isReady");

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "whirling axes", Tick); // the news is delivered at 650

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(AxeSticks), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseWhirlingAxe), "OnEnter"), postfix: Own(nameof(FirstThrown)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseWhirlingAxe), "ExecuteSkill"), prefix: Own(nameof(CountBefore)), postfix: Own(nameof(NextThrown)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WhirlingAxe), "FixedUpdate"), postfix: Own(nameof(Steps)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WhirlingAxe.AttackState), "OnLanding"), prefix: Own(nameof(LandsHere)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void ForgetGone() => _axes.RemoveAll(one => one.It == null);

        private static void OnSessionEnd()
        {
            foreach (var one in _axes) StopAtWalls(one, true);
            Clear();
        }

        private static void Clear()
        {
            _axes.Clear();
            _words.Clear();
        }

        internal static void Hear(Rebound word) => _words.Add(word, Time.time);

        private static void FirstThrown(Player.UseWhirlingAxe __instance, WhirlingAxe ___primaryWA) => Thrown(__instance, ___primaryWA, 0);

        private static void CountBefore(int ___atkCounter, out int __state) => __state = ___atkCounter;

        private static void NextThrown(Player.UseWhirlingAxe __instance, List<WhirlingAxe> ___axeList, int ___atkCounter, int __state)
        {
            if (___atkCounter > __state && __state < ___axeList.Count) Thrown(__instance, ___axeList[__state], ___atkCounter);
        }

        // The same axe is thrown by one cast after the other, so its number is that of the throw.
        private static void Thrown(Player.UseWhirlingAxe cast, WhirlingAxe? axe, int nth)
        {
            if (!NetManager.SessionActive || axe == null || !(StateOf(axe) is WhirlingAxe.AttackState)) return;
            int id = AttackDice.NumberFrom(cast, Kind, nth);
            if (id == 0) return;
            int i = _axes.FindIndex(one => ReferenceEquals(one.It, axe));
            if (i >= 0)
            {
                StopAtWalls(_axes[i], true);
                Crater(_axes[i], _axes[i].DownAt);
                _axes.RemoveAt(i);
            }
            _axes.Add(new Throw { It = axe, Id = id, Solid = Array.FindAll(axe.GetComponentsInChildren<Collider2D>(true), one => !one.isTrigger) });
        }

        private static object? StateOf(WhirlingAxe axe) => Fsm(axe)?.currentState;

        internal static AxePhase PhaseOf(WhirlingAxe axe)
        {
            if (StateOf(axe) is WhirlingAxe.IdleState idle) return Orbits(idle) ? AxePhase.Circles : AxePhase.Returns;
            if (!(StateOf(axe) is WhirlingAxe.AttackState attack)) return AxePhase.Lies;
            return !IsPlaced(attack) ? AxePhase.Begins : !HasFlown(attack) ? AxePhase.Flies : !HasLain(attack) ? AxePhase.Lies : AxePhase.Returns;
        }

        // The game has given it the speed for the step to come.
        private static void Steps(WhirlingAxe __instance)
        {
            if (_axes.Count == 0 || !NetManager.SessionActive) return;
            var one = _axes.Find(axe => ReferenceEquals(axe.It, __instance));
            if (one == null || !IsAlive(__instance)) return;
            var body = __instance.rigidbody2D;
            var phase = PhaseOf(__instance);
            Vector2 at = body.position;
            if (NetManager.IsHost)
            {
                var says = one.Watch.Step(phase, at.x, at.y, body.velocity.magnitude, Time.fixedDeltaTime);
                if (says != AxeSays.Nothing) NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(Rebound.OfAxe(one.Id, says, at.x, at.y)));
                return;
            }
            if (!one.Lead.HasGoal && one.Watch.Step(phase, at.x, at.y, body.velocity.magnitude, Time.fixedDeltaTime) == AxeSays.HeldInFlight) one.Lead.IsHeldHere = true;
            bool isLed = one.Lead.Step(phase, at.x, at.y, Time.fixedDeltaTime, out float x, out float y);
            StopAtWalls(one, !one.Lead.PassesWalls);
            if (!isLed) return;
            body.velocity = new Vector2(x, y);
            if (!one.Lead.IsHeld) return;
            IsReady(__instance) = false; // as the host's
            if (StateOf(__instance) is WhirlingAxe.IdleState idle) Orbits(idle) = false; // so it goes to its wizard when it is free
        }

        // The game's own method, but for the place and the moment of the crater.
        private static bool LandsHere(WhirlingAxe ___parent)
        {
            if (_axes.Count == 0 || !NetManager.IsConnected || NetManager.IsHost) return true;
            var one = _axes.Find(axe => ReferenceEquals(axe.It, ___parent));
            if (one == null) return true;
            Vector2 at = ___parent.transform.position;
            var lands = one.Lead.Lands(at.x, at.y);
            if (lands == AxeLands.Here) return true;
            ___parent.attackCollider.enabled = false;
            ___parent.movement.EndMovement();
            one.DownAt = at;
            one.CraterUntil = Time.time + HostsWord.PatienceSec;
            if (lands == AxeLands.AtTheHosts) Crater(one, new Vector2(one.Lead.X, one.Lead.Y));
            return false;
        }

        private static void Crater(Throw one, Vector2 at)
        {
            if (one.CraterUntil == 0f) return;
            one.CraterUntil = 0f;
            float z = one.It != null ? one.It.transform.position.z : 0f;
            PoolManager.GetPoolItem<ParticleEffect>("FloorCraterSmall").Emit(1, new Vector3(at.x, at.y, z), null, null, 0f, null, null);
        }

        private static bool IsAlive(WhirlingAxe axe) => !(StateOf(axe) is WhirlingAxe.DeadState);

        private static void StopAtWalls(Throw one, bool stops)
        {
            foreach (var solid in one.Solid)
                if (solid != null && solid.enabled != stops) solid.enabled = stops;
        }

        private static void Tick()
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            foreach (var one in _axes)
                if (one.CraterUntil > 0f && HostsWord.IsPast(one.CraterUntil)) Crater(one, one.DownAt);
            if (_words.Count == 0) return;
            _words.Show(Time.time, word =>
            {
                var one = _axes.Find(axe => axe.Id == word.Flight);
                if (one == null || one.It == null) return false;
                Vector2 at = one.It.transform.position;
                if (word.Way == (int)AxeSays.Down) Crater(one, new Vector2(word.X, word.Y));
                bool passed = one.Lead.PassesWalls;
                one.Lead.Hear((AxeSays)word.Way, word.X, word.Y, PhaseOf(one.It), at.x, at.y);
                if (!passed && one.Lead.PassesWalls)
                    ThrottledLog.Info("axe-led", $"[Rebound] A whirling axe at {at} goes to ({word.X:F2}, {word.Y:F2}), as the host's does ({(AxeSays)word.Way})", burst: 5);
                return true;
            });
        }
    }
}
