#if DEBUG
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps ends-* of helpers, on both screens: the last deed of a wizard's minion, which the end or the next attack follows before a guest's copy has come to it.
    // UseEarthMinion (upgraded): it leaps twice. The host ends it in the frame after its second landing, and the guest's copy winds up longer for that leap: it lands all the same.
    //   Without AttackBeats.HasBlasted (the blast of the first landing counts): the guest's lands once.
    //   Every second minion of the guest's winds up longer for its first leap as well: it comes down from that one when the host's word has begun the second already.
    //   Without the line with Leapt in AttackBeats.Look: 1 of 2 on the guest.
    // UseWindMinion: it goes home to its wizard at once and attacks in the next frame, all before the next message. In turn that one had told of the state in which it goes, or not.
    //   Without TellsOfAWayHome in EnemyTrack.Knows the guest sees half of the ways home; without EnemyStateSync.WentHomeUntold too it sees none.
    internal static class HelperEndsStep
    {
        internal const int Least = 2;
        private const string Attack = "Attack", Over = "Dead", Home = "FollowParent", Rests = "Idle";
        private const float BehindSec = 0.05f; // beside the 30 to 70 ms that it is behind by itself, and the end of the host's is here after 20. With 0.1 the stones of its rise came 2.2 units lower than the host's

        private sealed class Way
        {
            public bool Told;
            public float WentAt = -1f;
            public int Frame;
        }

        private static readonly Dictionary<BasicMinion, int> _landings = new Dictionary<BasicMinion, int>();
        private static readonly Dictionary<BasicMinion, Way> _ways = new Dictionary<BasicMinion, Way>(); // host: those that are held in Home
        private static readonly Dictionary<BasicMinion, int> _leaps = new Dictionary<BasicMinion, int>();     // guest: attacks begun
        private static readonly HashSet<BasicMinion> _late = new HashSet<BasicMinion>();                    // guest: every second one
        private static readonly HashSet<BasicMinion> _landed = new HashSet<BasicMinion>(); // host: for the second time, just now
        private static readonly System.Reflection.MethodInfo GoHome = AccessTools.DeclaredMethod(typeof(BasicMinion), "HandleTeleportToPlayer");
        private static readonly AccessTools.FieldRef<BasicMinion, Transform?> Wizard = AccessTools.FieldRefAccess<BasicMinion, Transform?>("parentTrans");
        private static readonly AccessTools.FieldRef<EarthMinion, float> WindsUp = AccessTools.FieldRefAccess<EarthMinion, float>("atkWindupTime");
        private static bool _on, _patched, _earth;
        private static int _told, _untold;

        /// <summary>On this screen: second landings, or ways home.</summary>
        internal static int Count { get; private set; }

        internal static bool IsProven => _earth ? Count >= Least : _told >= Least && _untold >= Least;

        /// <summary>The caster's screen: no earth minion more. The test took a third one away in the middle of its leap, and the copy, held back by this step, was 2.3 units lower (rehearsal 2026-12-31_19-29-02, 41.6 s).</summary>
        internal static bool IsDone => _earth && Count >= Least;

        internal static void Arm(bool on, bool earth)
        {
            _on = on;
            _earth = earth;
            _landings.Clear();
            _leaps.Clear();
            _late.Clear();
            _ways.Clear();
            _landed.Clear();
            Count = _told = _untold = 0;
            if (_patched || !on) return;
            _patched = true;
            var harmony = new Harmony("wol.autotest.helperends");
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(HelperEndsStep), name);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthMinion.EarthMinionAttackState), "HandleLanding"), prefix: Own(nameof(Lands)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthMinion.EarthMinionAttackState), "OnEnter"), postfix: Own(nameof(LeapBegins)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(BasicMinion.FollowParentState), "Update"), prefix: Own(nameof(MayFollow)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WizardHelpers), nameof(WizardHelpers.Jumped)), postfix: Own(nameof(Jumped)));
        }

        private static void Lands(EarthMinion ___parent)
        {
            if (!_on || ___parent.isEnemy) return;
            _landings.TryGetValue(___parent, out int before);
            _landings[___parent] = before + 1;
            if (before % 2 == 0) return;
            Count++;
            if (NetManager.IsHost) _landed.Add(___parent);
        }

        private static void LeapBegins(EarthMinion ___parent, ref int ___windStopwatchID)
        {
            if (!_on || !_earth || NetManager.IsHost || ___parent.isEnemy) return;
            if (!_leaps.TryGetValue(___parent, out int begun) && _leaps.Count % 2 == 1) _late.Add(___parent);
            _leaps[___parent] = begun + 1;
            if (begun == 0 && !_late.Contains(___parent)) return;
            Diagnostics.SyncRecorder.StepApart("the guest's minion winds up longer");
            ChaosStopwatch.Stop(___windStopwatchID);
            ___windStopwatchID = ChaosStopwatch.Begin(WindsUp(___parent) + BehindSec, false, 0f, 0, 0);
        }

        // The game's own look would end that state in the same frame.
        private static bool MayFollow(BasicMinion ___parent) => !_ways.ContainsKey(___parent);

        private static void Jumped(Entity? entity, bool __result)
        {
            if (_on && __result && entity is BasicMinion minion && !minion.isEnemy) Count++;
        }

        /// <summary>Host, in every frame, before the stream.</summary>
        internal static void Look()
        {
            if (!_on || !NetManager.IsHost) return;
            if (_earth) EndTheLanded();
            else if (!IsProven) SendThemHome();
        }

        private static void EndTheLanded()
        {
            foreach (var minion in _landed)
            {
                if (minion == null || minion.fsm.currentStateName != Attack) continue;
                minion.DestroyMinion();
                minion.fsm.ChangeState(Over, false); // what that asks for, but now and not in its next Update
            }
            _landed.Clear();
        }

        private static void SendThemHome()
        {
            foreach (var one in _ways.ToList())
            {
                var minion = one.Key;
                var way = one.Value;
                if (minion == null || minion.fsm.currentStateName != Home)
                {
                    _ways.Remove(minion!);
                    continue;
                }
                if (Time.frameCount <= way.Frame) continue;
                if (way.WentAt < 0f)
                {
                    Go(minion, way); // a message has just told of the state
                    continue;
                }
                _ways.Remove(minion);
                bool unheard = EnemyStateSync.SinceSend > Time.unscaledTime - way.WentAt; // no message since
                if (unheard && way.Told) _told++;
                else if (unheard) _untold++;
                minion.fsm.ChangeState(Rests, false);
                if (minion.closestTargetInfo?.hurtBoxTransform != null) minion.fsm.ChangeState(Attack, false);
            }
            bool told = _told < Least;
            // Told: the message of this very frame goes out after this.
            if (told ? !EnemyStateSync.TellsNow : !EnemyStateSync.JustSent) return;
            foreach (var minion in SceneThings.All<WindMinion>())
            {
                if (minion.isEnemy || _ways.ContainsKey(minion) || !EnemyStateSync.HasId(minion) || Wizard(minion) == null || minion.fsm?.currentState == null
                    || minion.fsm.currentStateName == Attack || EnemyTrack.Interrupts(minion.fsm.currentStateName) || minion.UpdateTargetInfo()?.hurtBoxTransform == null) continue;
                if (minion.fsm.currentStateName == Home) minion.fsm.ChangeState(Rests, false);
                minion.fsm.ChangeState(Home, false);
                var way = _ways[minion] = new Way { Told = told, Frame = Time.frameCount };
                if (!told) Go(minion, way);
            }
        }

        private static void Go(BasicMinion minion, Way way)
        {
            GoHome.Invoke(minion, new object[] { (Vector2)Wizard(minion)!.position, true });
            way.WentAt = Time.unscaledTime;
            way.Frame = Time.frameCount;
            Count++;
        }

        /// <summary>null, or what is wrong.</summary>
        internal static string? Wrong(string guest) =>
            !IsProven ? $"proves nothing: {(_earth ? $"only {Count} second landings" : $"{_told} ways home in a state that a message had told of and {_untold} in another, each followed by an attack before the next message")}"
            : guest != Count.ToString() ? $"{Count} {What} on the host's screen, {(guest == "" ? "?" : guest)} on the guest's" : null;

        internal static string What => _earth ? "second landings" : "ways home";
    }
}
#endif
