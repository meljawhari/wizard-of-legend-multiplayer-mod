#if DEBUG
using System;
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    // What is wrong with the places of the things on a screen (LayoutWatch collects them).
    // In screen pixels, y down. No Unity types: the unit tests link this file.
    internal sealed class LayoutItem
    {
        internal string Kind = "", Id = "";
        internal float Left, Top, Right, Bottom;
        internal bool Ours;    // the mod draws or changes it
        internal bool Drawn;   // drawn by the mod in OnGUI, so on top of the game's windows
        internal string? Window;  // the window that it is, or is in
        internal bool Frame;   // it is that window itself
        internal bool Picture; // may lie on other things of its window: only its place on the screen counts
        internal bool Cut;     // its words did not all fit
        internal string? Stale; // why it should not be there any more

        internal string Name => Id.Length == 0 ? Kind : Kind + " " + Id;
        internal string Where => $"({Left:F0},{Top:F0})-({Right:F0},{Bottom:F0})";
    }

    internal struct LayoutFinding
    {
        internal string Key;  // the same while the same thing is wrong
        internal string Text;
    }

    internal static class LayoutRules
    {
        private const float Slack = 2f; // pixels: rounding and the shadow of a letter

        // Things that may cover each other. "*" stands for anything.
        private static readonly string[][] Allowed =
        {
            new[] { "wheel", "*", "it is open only while its player holds the button" },
            new[] { "pause.*", "results.*", "the pause menu opens on top of the run's results and has a panel of its own" },
            new[] { "settings", "dialog", "opened during a talk, the settings lie on top of it and have a panel of their own" },
            new[] { "settings.text", "dialog", "their words stand on that panel" },
            new[] { "mark", "mark", "two players pointed at the same place" },
            // What belongs to a wizard goes where the wizard goes, also below the game's bars.
            // A name goes beside the own health bar and the list of friends.
            new[] { "tag", "hud.arcana", "a name goes with its wizard, who can walk under the game's bars" },
            new[] { "tag", "hud.relics", "a name goes with its wizard" },
            new[] { "tag", "hud.gold", "a name goes with its wizard" },
            new[] { "tag", "hud.platinum", "a name goes with its wizard" },
            new[] { "tag", "hud.minimap", "a name goes with its wizard" },
            new[] { "tag", "hud.boss", "a name goes with its wizard" },
            // So do the word "Paused" and an expression.
            new[] { "paused", "hud.arcana", "it goes with its wizard" },
            new[] { "paused", "hud.relics", "it goes with its wizard" },
            new[] { "paused", "hud.gold", "it goes with its wizard" },
            new[] { "paused", "hud.platinum", "it goes with its wizard" },
            new[] { "paused", "hud.minimap", "it goes with its wizard" },
            new[] { "paused", "hud.boss", "it goes with its wizard" },
            new[] { "emote", "hud.arcana", "it goes with its wizard for three seconds" },
            new[] { "emote", "hud.relics", "it goes with its wizard for three seconds" },
            new[] { "emote", "hud.gold", "it goes with its wizard for three seconds" },
            new[] { "emote", "hud.platinum", "it goes with its wizard for three seconds" },
            new[] { "emote", "hud.minimap", "it goes with its wizard for three seconds" },
            new[] { "emote", "hud.boss", "it goes with its wizard for three seconds" },
            new[] { "mark", "hud.*", "it stays where its player pointed, for a few seconds" },
        };

        internal static bool MayCover(LayoutItem a, LayoutItem b)
        {
            // Where only the game's own things meet, that is the game's layout.
            if (!a.Ours && !b.Ours) return true;
            foreach (string[] pair in Allowed)
                if (Is(a, pair[0]) && Is(b, pair[1]) || Is(b, pair[0]) && Is(a, pair[1])) return true;
            if (a.Window != null && a.Window == b.Window) return a.Frame || b.Frame || a.Picture || b.Picture;
            // A window covers what is behind it. What the mod draws in OnGUI would be on top of it.
            if (a.Window != null && b.Window == null) return !b.Drawn;
            if (b.Window != null && a.Window == null) return !a.Drawn;
            return false;
        }

        private static bool Is(LayoutItem item, string kind) => kind.EndsWith("*", StringComparison.Ordinal)
            ? item.Kind.StartsWith(kind.Substring(0, kind.Length - 1), StringComparison.Ordinal)
            : item.Kind == kind;

        /// <summary>How many arrows to friends are in the upper half of the screen where the boss's bar is, on it or below. on: those that lie on it, "" = none.</summary>
        internal static int ArrowsAtBossBar(List<LayoutItem> items, float height, out string on)
        {
            int there = 0;
            on = "";
            foreach (var bar in items)
            {
                if (bar.Kind != "hud.boss") continue;
                foreach (var arrow in items)
                {
                    if (arrow.Kind != "arrow" || arrow.Top > height * 0.5f || Math.Min(arrow.Right, bar.Right) - Math.Max(arrow.Left, bar.Left) <= Slack) continue;
                    there++;
                    if (Math.Min(arrow.Bottom, bar.Bottom) - Math.Max(arrow.Top, bar.Top) > Slack) on += $"{arrow.Name} {arrow.Where} on {bar.Where} ";
                }
            }
            return there;
        }

        internal static List<LayoutFinding> Check(List<LayoutItem> items, float width, float height)
        {
            var found = new List<LayoutFinding>();
            void Add(string key, string text) => found.Add(new LayoutFinding { Key = key, Text = text });
            var seen = new HashSet<string>();
            foreach (var item in items)
            {
                if (!seen.Add(item.Name)) Add("twice " + item.Name, $"{item.Name} is shown twice");
                if (item.Stale != null) Add("stale " + item.Name, $"{item.Name} is still shown: {item.Stale}");
                if (!item.Ours) continue;
                if (item.Cut) Add("cut " + item.Name, $"{item.Name}: the words are cut");
                if (item.Left < -Slack || item.Top < -Slack || item.Right > width + Slack || item.Bottom > height + Slack)
                    Add("off " + item.Name, $"{item.Name} {item.Where} goes past the edge of the screen");
                if (item.Kind == "ping" && (Math.Abs(item.Right - width) > Slack || Math.Abs(item.Top) > Slack))
                    Add("corner " + item.Name, $"{item.Name} {item.Where} is not in the top right corner");
            }

            var frames = new Dictionary<string, LayoutItem>();
            foreach (var item in items)
                if (item.Frame && item.Window != null) frames[item.Window] = item;
            foreach (var item in items)
                if (item.Ours && !item.Frame && item.Window != null && frames.TryGetValue(item.Window, out var frame)
                    && (item.Left < frame.Left - Slack || item.Top < frame.Top - Slack
                        || item.Right > frame.Right + Slack || item.Bottom > frame.Bottom + Slack))
                    Add("out " + item.Name, $"{item.Name} {item.Where} goes past its window {frame.Where}");

            for (int i = 0; i < items.Count; i++)
                for (int j = i + 1; j < items.Count; j++)
                {
                    LayoutItem a = items[i], b = items[j];
                    float across = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
                    float down = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
                    if (across <= Slack || down <= Slack || MayCover(a, b)) continue;
                    Add($"covers {a.Name} / {b.Name}", $"{a.Name} {a.Where} and {b.Name} {b.Where} cover each other by {across:F0}x{down:F0}");
                }
            return found;
        }
    }

    // What is wrong for longer than a fade or a thing that moves past takes; each thing once.
    internal sealed class LayoutLasting
    {
        private readonly float _after;
        private readonly Dictionary<string, float> _since = new Dictionary<string, float>();
        private readonly HashSet<string> _told = new HashSet<string>();

        internal LayoutLasting(float after) { _after = after; }

        /// <summary>Takes what is wrong now and returns what has been so for long enough for the first time.</summary>
        internal List<LayoutFinding> Due(List<LayoutFinding> now, float time)
        {
            var due = new List<LayoutFinding>();
            var present = new HashSet<string>();
            foreach (var finding in now)
            {
                present.Add(finding.Key);
                if (!_since.TryGetValue(finding.Key, out float since)) _since[finding.Key] = since = time;
                if (time - since >= _after && _told.Add(finding.Key)) due.Add(finding);
            }
            var gone = new List<string>();
            foreach (string key in _since.Keys)
                if (!present.Contains(key)) gone.Add(key);
            foreach (string key in gone) _since.Remove(key);
            return due;
        }
    }
}
#endif
