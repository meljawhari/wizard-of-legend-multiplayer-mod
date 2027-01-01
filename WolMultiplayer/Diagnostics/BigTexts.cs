using System;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: which of the game's big texts across the screen this one is, the same in every language. Whose name is in
    /// it is not told: a recording names nobody. Uses no game type.
    /// </summary>
    internal static class BigTexts
    {
        private sealed class Text
        {
            internal readonly string Key, Name;
            internal readonly bool Whole, Number;

            internal Text(string key, string name, bool whole = true, bool number = false)
            {
                Key = key;
                Name = name;
                Whole = whole;
                Number = number;
            }
        }

        // The game's name of the text, and ours. Those that stand beside a player's name or a number come last, the winner before
        // the rounds: a player may be called like a text.
        private static readonly Text[] Known =
        {
            new Text("pvp-ready", "RoundTitle.ready"), new Text("bossRoom-pvpReady", "RoundTitle.ready"), new Text("bossRoom-pvpWait", "RoundTitle.wait"),
            new Text("pvp-finalRound", "RoundTitle.final"),
            new Text("pvp-fight", "FightTitle"), new Text("bossRoom-fight", "FightTitle"),
            new Text("pvp-double", "VictoryTitle.draw"),
            new Text("pvp-victory", "VictoryTitle"), new Text("bossRoom-victory", "VictoryTitle"), new Text("exitRoom-victory", "VictoryTitle"),
            new Text("stageTitle-Hub", "StageTitle.Hub"), new Text("stageTitle-Tutorial", "StageTitle.Tutorial"),
            new Text("pvp-winner", "WinnerTitle", whole: false),
            new Text("bossRoom-comboAnnounce", "HitCount.", whole: false, number: true),
            new Text("pvp-round", "RoundTitle.", whole: false, number: true),
            new Text("gameController-stageTitle", "StageTitle.", whole: false, number: true),
        };

        /// <summary>words: what a key says in the language of this game.</summary>
        internal static string NameOf(string text, Func<string, string> words)
        {
            foreach (var known in Known)
            {
                string says = words(known.Key);
                if (string.IsNullOrEmpty(says) || !(known.Whole ? text == says : text.Contains(says))) continue;
                return known.Number ? known.Name + text.Replace(says, "").Trim() : known.Name;
            }
            return "StageTitle.other";
        }
    }
}
