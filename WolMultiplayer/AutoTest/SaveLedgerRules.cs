#if DEBUG
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // What a session may change in a player's save, entry by entry. Without the game, for the unit tests.
    // An entry that no line here names may never change.
    internal static class SaveLedgerRules
    {
        /// <summary>What the player of this save did meanwhile.</summary>
        internal sealed class Deeds
        {
            internal readonly HashSet<string> Arcana = new HashSet<string>(); // that the own wizard has had
            internal readonly HashSet<string> Relics = new HashSet<string>(); // that this save may unlock
            internal int Deaths, Falls;
            internal int Paid;  // platinum, by this player
            internal int Gifts; // arcana that the game itself gives after a win
        }

        /// <summary>One line for each entry that changed and should not have.</summary>
        internal static List<string> Wrong(IDictionary<string, string> before, IDictionary<string, string> after, Deeds deeds)
        {
            var wrong = new List<string>();
            var gifts = new HashSet<string>();
            foreach (string key in before.Keys.Union(after.Keys).OrderBy(k => k, System.StringComparer.Ordinal))
            {
                before.TryGetValue(key, out string was);
                after.TryGetValue(key, out string now);
                if (was == now) continue;
                int dot = key.IndexOf('.');
                string kind = dot < 0 ? key : key.Substring(0, dot), id = dot < 0 ? "" : key.Substring(dot + 1);
                float more = Number(now) - Number(was);
                bool good;
                switch (kind)
                {
                    // The own deeds.
                    case "own": good = true; break; // the loadouts, the list of runs, the picture of the title screen
                    case "tutorialCleared":
                    case "playTime": good = more > 0f; break;
                    case "arcana":
                    case "signature":
                        good = more > 0f;
                        if (good && !deeds.Arcana.Contains(id)) gifts.Add(id);
                        break;
                    case "relic": good = more > 0f && deeds.Relics.Contains(id); break;
                    case "stat" when id == "Death": good = more > 0f && more <= deeds.Deaths; break;
                    case "stat" when id == "Fall": good = more > 0f && more <= deeds.Falls; break;
                    // Those of the whole group.
                    case "stat" when id == "Painting":
                    case "enemy":
                    case "outfit": // the game gives them for progress
                    case "lastBoss": good = more > 0f; break;
                    case "platinum": good = more >= -deeds.Paid; break;
                    default: good = false; break;
                }
                if (!good) wrong.Add($"{key} went from {was ?? "nothing"} to {now ?? "nothing"}");
            }
            if (gifts.Count > deeds.Gifts)
                wrong.Add($"{gifts.Count} arcana that this wizard never had ({string.Join(", ", gifts.ToArray())}), the game gave {deeds.Gifts}");
            return wrong;
        }

        private static float Number(string? value) =>
            value != null && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : 0f;
    }
}
#endif
