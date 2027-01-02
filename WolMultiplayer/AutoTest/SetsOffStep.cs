#if DEBUG
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps sets-off-* of helpers, on both screens: before which of its attacks a wizard's fire minion first flares up as it sets off. The guest hears nothing of the minion before its first attack
    // (EnemyStateSync.BeginsWithAttack), as it happens by itself to most copies of another wizard's minion (the own one walks before it has its number). The flare keeps its pause from there on, so the first one decides about all others.
    internal static class SetsOffStep
    {
        internal const int Least = 3; // attacks of one minion

        private static readonly HashSet<BasicMinion> _flared = new HashSet<BasicMinion>(); // since their last attack
        private static readonly Dictionary<int, byte> _first = new Dictionary<int, byte>(); // minion -> the number of the attack that its first flare came before
        private static readonly Dictionary<int, int> _attacks = new Dictionary<int, int>();
        private static bool _on, _patched;

        internal static int Count => _attacks.Count == 0 ? 0 : _attacks.Values.Max();

        internal static void Arm(bool on)
        {
            _on = on;
            _flared.Clear();
            _first.Clear();
            _attacks.Clear();
            EnemyStateSync.BeginsWithAttack = on && !NetManager.IsHost;
            if (_patched || !on) return;
            _patched = true;
            var harmony = new Harmony("wol.autotest.sets-off");
            harmony.Patch(AccessTools.DeclaredMethod(typeof(BasicMinion), nameof(BasicMinion.PlayMoveAudio)), prefix: new HarmonyMethod(typeof(SetsOffStep), nameof(Flares)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(FireMinion.FireMinionAttackState), nameof(FireMinion.FireMinionAttackState.OnEnter)), postfix: new HarmonyMethod(typeof(SetsOffStep), nameof(Attacks)));
        }

        private static void Flares(BasicMinion __instance, ChaosQuickStopwatch ___moveAudioStopwatch)
        {
            if (_on && !__instance.isEnemy && !___moveAudioStopwatch.IsRunning) _flared.Add(__instance);
        }

        private static void Attacks(FireMinion ___parent)
        {
            if (!_on || ___parent.isEnemy || !EnemyStateSync.StateNumber(___parent.fsm, out int id, out byte state) || id < 0) return;
            if (!NetManager.IsHost) Diagnostics.SyncRecorder.StepApart("the guest hears nothing of a minion before its first attack");
            _attacks[id] = _attacks.TryGetValue(id, out int before) ? before + 1 : 1;
            if (_flared.Remove(___parent) && !_first.ContainsKey(id)) _first[id] = state;
        }

        internal static string Text() => string.Join(" ", _first.Select(one => $"{one.Key}:{one.Value}").ToArray());

        /// <summary>null, or what is wrong with the answer of a guest.</summary>
        internal static string? Wrong(string guest)
        {
            int both = 0;
            var wrong = new List<string>();
            foreach (string one in guest.Split(' '))
            {
                string[] parts = one.Split(':');
                if (parts.Length != 2 || !_first.TryGetValue(int.Parse(parts[0]), out byte here)) continue;
                both++;
                if (here != byte.Parse(parts[1])) wrong.Add($"minion {parts[0]} first flares up before its state {parts[1]}, on the host before {here}");
            }
            if (both == 0) return $"no minion flared up on both screens: {Text()} on the host, {guest} on the guest";
            return wrong.Count == 0 ? null : string.Join(", ", wrong.ToArray());
        }
    }
}
#endif
