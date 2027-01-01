#if DEBUG
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps late-shot-* of helpers, on both screens: where a wizard's minion stood as it let each of its strikes off. Until 2026-12-30 a guest compared that with where its own copy had
    // begun to wind up. But the copy can still be on its way to the host's place then: 0.63 units, though its shots came from the host's very place (helpers-1 2026-12-30_00-14-20, 519.5 s).
    internal static class LateShotStep
    {
        internal const float Near = 0.5f;
        private static readonly Dictionary<string, Vector2> _from = new Dictionary<string, Vector2>(); // by the number of the minion and of its attack: the same on every screen

        internal const string Said = "the minion strikes later"; // the comparison looks for these words (VolleysHeldUpByTheTest)

        internal static bool IsOn { get; private set; }

        internal static void Arm(bool on)
        {
            IsOn = on;
            _from.Clear();
        }

        internal static void LetsOff(BasicMinion minion, Vector2? stood = null)
        {
            if (IsOn && EnemyStateSync.StateNumber(minion.fsm, out int id, out byte state)) _from[$"{id}.{state}"] = stood ?? (Vector2)minion.transform.position;
        }

        internal static string Text() => string.Join(" ", _from.Select(one => string.Format(CultureInfo.InvariantCulture, "{0}:{1:F2},{2:F2}", one.Key, one.Value.x, one.Value.y)).ToArray());

        /// <summary>null, or what is wrong with the answer of a guest.</summary>
        internal static string? Wrong(string guest, int least)
        {
            int both = 0;
            var apart = new List<string>();
            foreach (string one in guest.Split(' '))
            {
                string[] parts = one.Split(':', ',');
                if (parts.Length != 3 || !_from.TryGetValue(parts[0], out var here)) continue;
                both++;
                var there = new Vector2(float.Parse(parts[1], CultureInfo.InvariantCulture), float.Parse(parts[2], CultureInfo.InvariantCulture));
                if (Vector2.Distance(here, there) > Near) apart.Add($"{parts[0]} {Vector2.Distance(here, there):F2} units off");
            }
            if (both < least) return $"only {both} strikes on both screens: {Text()} on the host, {guest} on the guest";
            return apart.Count == 0 ? null : $"{string.Join(", ", apart.ToArray())}: {Text()} on the host, {guest} on the guest";
        }
    }
}
#endif
