// What the layout watch of the harness reports: a planted overlap must be found.
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class LayoutRulesTests
    {
        private static LayoutItem Item(string kind, float left, float top, float right, float bottom, bool ours = true, string id = "") =>
            new LayoutItem { Kind = kind, Id = id, Left = left, Top = top, Right = right, Bottom = bottom, Ours = ours };

        // layout-3: the second arrow gives way to the first and so leaves the bar, whether or not the first one lies on it.
        [Test]
        private static void AnArrowOnTheBossBarIsSeenAlsoIfTheNextOneIsNot()
        {
            var bar = Item("hud.boss", 300f, 20f, 700f, 115f, ours: false);
            int At(out string on, params LayoutItem[] arrows) => LayoutRules.ArrowsAtBossBar(arrows.Concat(new[] { bar }).ToList(), 720f, out on);
            T.Check(At(out string wrong, Item("arrow", 450f, 84f, 500f, 130f, id: "1"), Item("arrow", 470f, 130f, 520f, 176f, id: "2")) == 2
                && wrong.Contains("arrow 1") && !wrong.Contains("arrow 2"), "the first one: " + wrong);
            T.Check(At(out wrong, Item("arrow", 450f, 115f, 500f, 161f, id: "1"), Item("arrow", 470f, 161f, 520f, 207f, id: "2")) == 2 && wrong == "", "both below: " + wrong);
            T.Check(At(out wrong, Item("arrow", 800f, 84f, 850f, 130f), Item("arrow", 450f, 600f, 500f, 646f, id: "2")) == 0 && wrong == "", "beside it and at the lower edge: none has to give way");
        }

        private static List<string> Keys(params LayoutItem[] items) =>
            LayoutRules.Check(items.ToList(), 1000f, 500f).Select(f => f.Key).ToList();

        [Test]
        private static void APlantedOverlapIsFound()
        {
            var found = Keys(Item("ping", 900, 0, 1000, 30), Item("planted", 950, 10, 970, 20));
            T.Equal(1, found.Count, "one finding");
            T.Equal("covers ping / planted", found[0], "the two of them");
            T.Equal(0, Keys(Item("ping", 900, 0, 1000, 30), Item("planted", 900, 31, 990, 50)).Count, "beside each other");
            T.Equal(0, Keys(Item("ping", 900, 0, 1000, 30), Item("planted", 850, 0, 901, 30)).Count, "a pixel of rounding");
        }

        [Test]
        private static void TheConnectionDisplayFillsItsCorner()
        {
            T.Equal(0, Keys(Item("ping", 900, 0, 1000, 30)).Count, "in the corner");
            T.Equal("corner ping", Keys(Item("ping", 860, 0, 960, 30)).Single(), "away from the side");
            T.Equal("corner ping", Keys(Item("ping", 900, 4, 1000, 34)).Single(), "away from the top");
        }

        [Test]
        private static void TheOpenEquipmentMayCoverTheBarsButNothingMayLieOnIt()
        {
            var panel = Item("equipment", 100, 50, 400, 450, ours: false);
            panel.Window = "equipment";
            panel.Frame = true;
            T.Equal(0, Keys(panel, Item("hud.health", 50, 30, 200, 80)).Count, "the health bar is behind it");
            foreach (string kind in new[] { "tag", "arrow", "paused", "emote", "mark", "ping" })
            {
                var drawn = Item(kind, 380, 200, 450, 230);
                drawn.Drawn = true;
                T.Equal(1, Keys(panel, drawn).Count(k => k.StartsWith("covers")), kind);
            }
        }

        [Test]
        private static void TheGamesOwnLayoutAndAllowedPairsAreLeftAlone()
        {
            T.Equal(0, Keys(Item("hud.gold", 0, 0, 50, 50, ours: false), Item("hud.health", 10, 10, 60, 60, ours: false)).Count, "both the game's");
            T.Equal(1, Keys(Item("hud.gold", 0, 0, 50, 50, ours: false), Item("arrow", 10, 10, 60, 60)).Count, "one is ours");
            T.Equal(0, Keys(Item("wheel", 0, 0, 50, 50), Item("tag", 10, 10, 60, 60)).Count, "the open wheel");
            T.Equal(1, Keys(Item("mark", 0, 0, 50, 50), Item("tag", 10, 10, 60, 60)).Count, "a name on a mark");
            LayoutItem In(string window) { var words = Item(window + ".text", 10, 10, 60, 60); words.Window = window; return words; }
            T.Equal(0, Keys(In("pause"), In("results")).Count, "the pause menu on the run's results");
            T.Equal(1, Keys(In("settings"), In("results")).Count, "another window on them");
            T.Equal(0, Keys(In("settings"), Item("dialog", 10, 10, 60, 60)).Count, "the settings' words on a talk");
            T.Equal(1, Keys(In("settings"), In("dialog")).Count, "words on words");
            T.Equal(0, Keys(Item("settings", 0, 0, 90, 90), Item("dialog", 10, 10, 60, 60)).Count, "their panels");
            T.Equal(1, Keys(In("lobby"), In("dialog")).Count, "another window on it");
            T.Equal(0, Keys(Item("hud.arcana", 0, 0, 50, 50, ours: false), Item("tag", 10, 10, 60, 60)).Count, "a tag over the arcana");
            foreach (string bar in new[] { "hud.health", "hud.friend" })
                T.Equal(1, Keys(Item(bar, 0, 0, 50, 50), Item("tag", 10, 10, 60, 60)).Count, "a tag goes beside " + bar);
            T.Equal(1, Keys(Item("hud.health", 0, 0, 50, 50, ours: false), Item("arrow", 10, 10, 60, 60)).Count, "an arrow has no business there");
        }

        [Test]
        private static void AWindowCoversWhatIsBehindItButNothingDrawnOnTop()
        {
            LayoutItem Frame() { var f = Item("settings", 100, 100, 500, 400); f.Window = "settings"; f.Frame = true; return f; }
            LayoutItem Line(float top, string id) { var l = Item("settings.text", 120, top, 300, top + 20, id: id); l.Window = "settings"; return l; }
            T.Equal(0, Keys(Frame(), Item("hud.gold", 90, 90, 140, 130, ours: false)).Count, "the window over the game's money");
            var tag = Item("tag", 130, 150, 200, 170);
            tag.Drawn = true;
            T.Equal(1, Keys(Frame(), tag).Count, "a tag drawn over the window");
            T.Equal(0, Keys(Frame(), Line(150, "a"), Line(180, "b")).Count, "lines under each other");
            T.Equal(1, Keys(Frame(), Line(150, "a"), Line(160, "b")).Count, "lines into each other");
            var wide = Line(150, "a");
            wide.Right = 520;
            T.Equal("out settings.text a", Keys(Frame(), wide).Single(), "wider than the window");
        }

        // layout-versus-4 18-21-57: "Paused" on the score. Neither it nor an expression has any business on these.
        [Test]
        private static void PausedAndExpressionsStayOffScoresBarsAndNotices()
        {
            foreach (string drawn in new[] { "paused", "emote" })
            {
                foreach (string there in new[] { "versus.score", "hud.health", "hud.friend", "ping", "notice", "mark" })
                    T.Equal(1, Keys(Item(drawn, 1302, 8, 1386, 36), Item(there, 1269, 34 - 10, 1344, 110)).Count(k => k.StartsWith("covers")), drawn + " on " + there);
                T.Equal(0, Keys(Item(drawn, 10, 10, 60, 60), Item("hud.gold", 0, 0, 50, 50, ours: false)).Count, drawn + " over the gold");
            }
        }

        [Test]
        private static void PastTheEdgeCutTwiceAndStale()
        {
            T.Equal("off tag", Keys(Item("tag", -10, 5, 30, 20)).Single(), "past the left edge");
            T.Equal(0, Keys(Item("hud.gold", -10, 5, 30, 20, ours: false)).Count, "the game's own at the edge");
            var cut = Item("lobby.text", 0, 0, 10, 10);
            cut.Cut = true;
            T.Equal("cut lobby.text", Keys(cut).Single(), "cut words");
            T.Check(Keys(Item("tag", 0, 0, 10, 10, id: "1"), Item("tag", 100, 0, 110, 10, id: "1")).Contains("twice tag 1"), "two of one");
            var left = Item("emote", 0, 0, 10, 10);
            left.Stale = "its player has left";
            T.Equal("stale emote", Keys(left).Single(), "nobody there");
        }

        [Test]
        private static void OnlyWhatLastsCountsAndOnlyOnce()
        {
            var lasting = new LayoutLasting(1f);
            var wrong = new List<LayoutFinding> { new LayoutFinding { Key = "a", Text = "a" } };
            var fine = new List<LayoutFinding>();
            T.Equal(0, lasting.Due(wrong, 0f).Count, "just now");
            T.Equal(0, lasting.Due(fine, 0.5f).Count, "gone again");
            T.Equal(0, lasting.Due(wrong, 0.75f).Count, "back: counted anew");
            T.Equal(0, lasting.Due(wrong, 1.5f).Count, "not long enough yet");
            T.Equal(1, lasting.Due(wrong, 2f).Count, "it lasts");
            T.Equal(0, lasting.Due(wrong, 9f).Count, "told once");
        }
    }
}
