using System;
using System.Collections.Generic;
using System.Reflection;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The clocks by which a kind of shot bends, gets faster, grows or smokes, besides the two of its flight (HostsWord.Lengthen). They are found by how the game names them, so that a kind
    // has nobody to forget it; tools/PatchCheck (HeldClocks.cs) fails for a clock that is named otherwise, and for a kind that counts its time without one.
    internal static class OwnClocks
    {
        private static readonly Dictionary<Type, FieldInfo[]> _fields = new Dictionary<Type, FieldInfo[]>();

        internal static bool IsClock(Type type, string name) => type == typeof(ChaosQuickStopwatch)
            || type == typeof(int) && (name.EndsWith("StopwatchID", StringComparison.Ordinal) || name.EndsWith("TimerID", StringComparison.Ordinal) || name.EndsWith("Timer", StringComparison.Ordinal));

        private static FieldInfo[] Of(Type kind)
        {
            if (_fields.TryGetValue(kind, out var known)) return known;
            var found = new List<FieldInfo>();
            for (var type = kind; type != null && type != typeof(Projectile); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (IsClock(field.FieldType, field.Name)) found.Add(field);
            return _fields[kind] = found.ToArray();
        }

        /// <summary>It stands still: in each picture.</summary>
        internal static void Stand(Projectile shot, StandingClocks clocks) => Set(shot, clocks, true);

        /// <summary>It flies on.</summary>
        internal static void GoOn(Projectile shot, StandingClocks clocks) => Set(shot, clocks, false);

        private static void Set(Projectile shot, StandingClocks clocks, bool stands)
        {
            foreach (var field in Of(shot.GetType()))
            {
                object? value = field.GetValue(shot);
                int id = value is ChaosQuickStopwatch clock ? clock.ID : value is int number ? number : 0;
                if (id <= 0 || !ChaosStopwatch.entries.TryGetValue(id, out var entry) || entry.paused) continue;
                entry.endTime = stands ? clocks.Stand(id, entry.endTime, ChaosStopwatch.currentTime) : clocks.GoOn(id, entry.endTime, ChaosStopwatch.currentTime);
            }
        }
    }
}
