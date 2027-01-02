#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Whether each group of enemies has grown as the host's option says (GroupBalanceProof). The game places the last ones of a survival room's group, those around the room, by the same
    /// method from within: they are a part of a group that has grown already and no group of their own. Such a part has to be there as it stood at the end of its group, neither larger nor of other kinds.
    /// </summary>
    internal static class EnemyGroupRule
    {
        internal sealed class Group
        {
            internal int Games;
            internal string[] Kinds = new string[0]; // with ours
            internal Group? Within;                  // by the test's own count of the calls
            internal bool LeftOut;                   // the mod's own word: a group is being placed already
        }

        internal static bool IsRight(Group group, float number)
        {
            if (group.LeftOut != (group.Within != null)) return false;
            if (group.Within == null) return group.Kinds.Length >= Math.Floor(number * group.Games + 0.001) && group.Kinds.Length <= Math.Ceiling(number * group.Games - 0.001);
            string[] whole = group.Within.Kinds;
            return group.Kinds.Length == group.Games && group.Games < whole.Length && whole.Skip(whole.Length - group.Games).SequenceEqual(group.Kinds);
        }

        internal static string Say(IEnumerable<Group> groups) =>
            string.Join(" ", groups.Select(group => $"{group.Games}>{group.Kinds.Length}" + (group.Within == null ? "" : $"(the last of the {group.Within.Kinds.Length})") + (group.LeftOut == (group.Within != null) ? "" : "(the mod took it for another)")).ToArray());
    }
}
#endif
