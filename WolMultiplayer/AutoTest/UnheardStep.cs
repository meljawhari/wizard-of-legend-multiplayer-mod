#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps unheard-* of helpers, on both screens: how often a wizard's minions begin an attack that sounds or lets out sparks as it begins. The host lets each minion begin right after a message
    // about enemies has gone out, and in the next frame the minion is over, as when its wizard calls new ones: no message has told of the attack, and the guest must see it all the same.
    // Without WindMinionAttackState or ChaosMinionAttackState in EnemyStateSync.ShowsAtOnce: 0 on the guest.
    internal static class UnheardStep
    {
        internal const int Least = 2;
        private const string Attack = "Attack", Over = "Dead";
        private static readonly Dictionary<BasicMinion, int> _begun = new Dictionary<BasicMinion, int>(); // host: in which frame
        private static readonly HashSet<BasicMinion> _new = new HashSet<BasicMinion>(); // host: no message has told of these yet
        private static readonly HashSet<BasicMinion> _known = new HashSet<BasicMinion>();
        private static bool _on, _patched;
        private static int _putOffIn = -2; // host: in which frame the next message was put off

        /// <summary>Host, for the steps not-yet-named-*: only an attack counts that was over before any message told of its minion. It begins as soon as the minion is there.</summary>
        internal static bool BeforeItsName;

        /// <summary>Attacks that began on this screen; host: of them, how many were over before a message told of them.</summary>
        internal static int Count { get; private set; }
        internal static int Untold { get; private set; }

        internal static void Arm(bool on)
        {
            _on = on;
            _begun.Clear();
            _new.Clear();
            _known.Clear();
            Count = Untold = 0;
            if (_patched || !on) return;
            _patched = true;
            var harmony = new Harmony("wol.autotest.unheard");
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WindMinion.WindMinionAttackState), nameof(WindMinion.WindMinionAttackState.OnEnter)), postfix: new HarmonyMethod(typeof(UnheardStep), nameof(SpinBegins)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosMinion.ChaosMinionAttackState), nameof(ChaosMinion.ChaosMinionAttackState.OnEnter)), postfix: new HarmonyMethod(typeof(UnheardStep), nameof(ChargeBegins)));
        }

        private static void SpinBegins(WindMinion ___parent) => Note(___parent);
        private static void ChargeBegins(ChaosMinion ___parent) => Note(___parent);

        private static void Note(BasicMinion minion)
        {
            if (!_on || minion.isEnemy) return;
            Count++;
            if (NetManager.IsHost) _begun[minion] = Time.frameCount;
        }

        /// <summary>Host, in every frame, before the stream.</summary>
        internal static void Look()
        {
            if (!_on || !NetManager.IsHost) return;
            // Before those that came since are added. TellsLater sets the same clock, and in the frame after it that looked like a message: every new minion counted as told of, and
            // nothing was tested (rehearsal 2026-12-31 15:29).
            if (Time.frameCount - _putOffIn > 1 && EnemyTrack.WasLastFrame(EnemyStateSync.SinceSend, Time.unscaledDeltaTime)) _new.Clear();
            foreach (var begun in _begun.ToList())
            {
                var minion = begun.Key;
                if (minion == null) _begun.Remove(minion!);
                else if (Time.frameCount > begun.Value)
                {
                    _begun.Remove(minion);
                    if (minion.fsm.currentStateName != Attack) continue;
                    if (!(EnemyStateSync.IdOf(minion.fsm) is EnemyNetId its) || its.Span.IsTold) continue; // a message fell into it: it plays to its end, then the minion has another turn
                    if (BeforeItsName && !_new.Contains(minion)) continue; // told of before its attack
                    Untold++;
                    minion.DestroyMinion(); // with its burst and sound, as the game ends it
                    minion.fsm.ChangeState(Over, false); // what that asks for, but now and not in its next Update: a message could fall between the two
                }
            }
            if (BeforeItsName) BeginTheNewOnes();
            else if (EnemyStateSync.JustSent) BeginThemAll();
        }

        private static List<BasicMinion> Minions() => SceneThings.All<WindMinion>().Cast<BasicMinion>().Concat(SceneThings.All<ChaosMinion>().Cast<BasicMinion>()).Where(minion => !minion.isEnemy).ToList();

        // One that a message has told of is of no use here: it goes, and its wizard calls new ones.
        private static void BeginTheNewOnes()
        {
            foreach (var minion in Minions())
            {
                if (!EnemyStateSync.HasId(minion) || minion.fsm?.currentState == null || EnemyTrack.Interrupts(minion.fsm.currentStateName)) continue;
                if (!_known.Contains(minion))
                {
                    _known.Add(minion);
                    _new.Add(minion);
                    _putOffIn = Time.frameCount;
                    EnemyStateSync.TellsLater(); // else it is chance: a message was due in this very frame three times in a row (rehearsal 2026-12-31_14-33-24)
                }
                if (!_new.Contains(minion))
                {
                    minion.DestroyMinion();
                    continue;
                }
                // A message that goes out in this very frame, after the scenario, would tell of it.
                if (EnemyStateSync.TellsNow || minion.fsm.currentStateName == Attack) continue;
                if (minion.closestTargetInfo?.hurtBoxTransform == null && minion.UpdateTargetInfo()?.hurtBoxTransform == null) continue;
                minion.fsm.ChangeState(Attack, false);
            }
        }

        private static void BeginThemAll()
        {
            foreach (var minion in Minions())
                if (EnemyStateSync.HasId(minion) && minion.closestTargetInfo?.hurtBoxTransform != null && minion.fsm?.currentState != null
                    && minion.fsm.currentStateName != Attack && !EnemyTrack.Interrupts(minion.fsm.currentStateName)) minion.fsm.ChangeState(Attack, false);
        }

        /// <summary>null, or what is wrong.</summary>
        internal static string? Wrong(string guest) =>
            Untold < Least ? $"proves nothing: only {Untold} attacks were over before a message told of them"
            : guest != Count.ToString() ? $"{Count} attacks on the host's screen, {(guest == "" ? "?" : guest)} on the guest's" : null;
    }
}
#endif
