#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // layout / -2 / -3 / -4 and layout-versus / -4: puts one to four wizards where the things on the screen
    // crowd each other and lets LayoutWatch look. The wizards stand on one spot, in the corners, all away to
    // one side, one of them fallen, one pausing, all with an emote and a mark, with a boss bar and a dialogue
    // open, with the longest names; then in windows of other shapes, and at the end the summary and results.
    // With three or four players the summary is also shown in every language of the game: labels-fit-<language>.
    // Without FitLabels in EveryoneSummary.cs those for German and Spanish fail with four. Before that labels-fit-as-opened: it fails if
    // the summary is only fitted while it opens.
    // In versus every player has a win in the score, and layout-scores puts wizards under the rows, also off
    // the screen beyond them: without the boxes in VersusScreen.Scores their names and arrows lie on the score (layout-versus-3, -4).
    // layout-scores-paused: the same with "Paused" over them, an expression each, a mark on a row and a notice with the longest
    // name. Without Clear in OffscreenIndicators.PlacePaused the words lie on the score, without VersusScreen.Scores in
    // NoticePlace.cs the notice does.
    // fallen-friend-empty-bar: watched for as long as the friend lies there. With two players a death ends the round, and five
    // seconds later the next one begins with full bars.
    // arrows-beside-relics: every wizard has two relics, and its friends are away to the upper left. Without the two lines of relics in
    // OffscreenIndicators the arrow lies on them.
    // score-beside-its-bar: the wins of each player are read beside that player's health bar, in every window. Without VersusScore.Tick they
    // stand where the game hangs them by slot, and it fails on every screen. -placed-as-the-camera-moves: with VersusScore.Put by way of the camera they stay beside their place.
    // score-measured-in-a-shake: the picture shakes as after a strong arcana, and the score is measured in each frame, by the watch and as the mod does. With CanvasPlace
    // by way of the camera both find it beside its place, and the watch may fail the run for an overlap that nobody sees (versus-match-chaos 2027-01-01_20-46-27).
    // The watch itself fails the run for what it finds. It must also find a box planted over the ping.
    [Scenario("layout", 0)]
    [Scenario("layout-2", 1)]
    [Scenario("layout-3", 2)]
    [Scenario("layout-4", 3)]
    [Scenario("layout-versus", 1001)]
    [Scenario("layout-versus-3", 1002)]
    [Scenario("layout-versus-4", 1003)]
    internal sealed class LayoutProof : HubScenario
    {
        private const string Arena = "PvPArena";
        private const byte NameId = 11;

        // As long as a name may be: wide letters, Japanese, German words and narrow letters.
        internal static readonly string[] Names =
        {
            "WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW",
            "ま法使いの伝説ま法使いの伝説ま法使いの伝説ま法使いの伝説まほ",
            "Zauberlehrlingsabschlusspruefung",
            "iiiiiiii mmmm QQQQ @@@@ %%%% ####",
        };

        // 4:3, 16:10, 16:9, 21:9, a small and a large one.
        private static readonly int[][] Shapes =
        {
            new[] { 1024, 768 }, new[] { 1280, 800 }, new[] { 1280, 720 },
            new[] { 1720, 720 }, new[] { 640, 360 }, new[] { 1920, 1080 },
        };

        private readonly bool _versus;
        private readonly Queue<KeyValuePair<float, Action>> _steps = new Queue<KeyValuePair<float, Action>>();
        private readonly Vector2[] _spots = new Vector2[NetManager.MaxSlots];
        private bool _holding;
        private float _at, _arenaSince;
        private bool _loading;
        private Func<int, Vector2>? _follow; // host: places that depend on where the camera is by now
        private float _followAt;
        private int _menuFrames;
        private string _name = "";
        private EnemyHealthBar? _boss;
        private bool _watchesBar;
        private Rect?[]? _shakenFrom; // while the picture shakes: where the scores stood before
        private float _shakeOff, _shakeThrew; // the farthest that one was measured from there, and that the camera was from its canvas; pixels
        private int _shakeLooks;
        private float _deadSince = -1f, _deadSec;
        private string _barWrong = "";
        private int _width, _height;

        public LayoutProof(IScenarioHost host, int arg) : base(host, arg % 1000) => _versus = arg >= 1000; // it loads the arena itself

        private static int Own => InputCapture.LocalSlot;
        private int Players => Guests + 1;
        private int Last => Guests;

        protected override void Begin(float now)
        {
            _width = Screen.width;
            _height = Screen.height;
            _name = Settings.GetString(NameId); // not the name shown: that one may be the game's "Player 2"
            // In versus the arena comes first; the times count from there.
            if (_versus && IsHost) GameController.LoadLevel(Arena);
            _loading = _versus;
        }

        private void Plan(float now)
        {
            _arenaSince = now;
            _at = 2f;
            Settings.Set(NameId, Names[Own % Names.Length]);
            var start = (Vector2)GameController.playerScripts[0].transform.position;
            if (_versus)
            {
                Then(0f, ScoreForEveryone);
                Show("layout-score", () => Stand(slot => start), 2f);
                Then(0f, () => ScoreStands("", Enumerable.Range(0, Players).Select(Given).ToArray()));
                // As somebody arrives, comes back or begins a rematch the camera is under way.
                Then(0f, () => { VersusScore.PlacedMoving = 0; VersusScore.PlaceAsCameraMoves = new Vector3(2f, 1f, 0f); });
                Then(1f, () =>
                {
                    if (VersusScore.PlacedMoving == Players) ScoreStands("-placed-as-the-camera-moves", Hung());
                    else Check("score-beside-its-bar-placed-as-the-camera-moves", false, $"{VersusScore.PlacedMoving} of {Players} scores were placed while it moved");
                });
                MeasureInAShake("");
            }

            Show("layout-one-spot", () => Stand(slot => start));
            Then(1f, () => LayoutWatch.Plant = true);
            Then(3f, () =>
            {
                LayoutWatch.Plant = false;
                // Nothing to plant on where nobody else has joined: there is no ping display then.
                if (Guests > 0) Check("watch-finds-a-planted-overlap", LayoutWatch.PlantSeen, LayoutWatch.Summary);
            });
            Show("layout-corners", () => Stand(slot => slot == 0 ? start : start + Corner(slot)));
            Show("layout-away", () => Stand(slot => slot == 0 ? start : start + Seen(2.5f, 0.02f * slot)));
            Show("layout-emotes", () =>
            {
                Stand(slot => start);
                PingEmote.DebugSend((byte)(1 + Own % PingEmoteCodec.EmoteCount), Vector2.zero);
                PingEmote.DebugSend(PingEmoteCodec.Marker, start);
            });
            // Friends at the upper edge, and a mark beyond it: all of what is drawn for them has to stay on the screen.
            Show("layout-emotes-edge", () =>
            {
                Stand(slot => slot == 0 ? start : start + Seen(0.4f * (slot - 2), 0.97f));
                PingEmote.DebugSend((byte)(1 + Own % PingEmoteCodec.EmoteCount), Vector2.zero);
                PingEmote.DebugSend(PingEmoteCodec.Marker, start + Seen(0.2f * Own, 1.5f));
            });
            if (Guests > 0)
            {
                // With three and four players two of them, on the same spot: their words "Paused" must not cover each other.
                bool pauses = Own == Last || (Players > 2 && Own == Last - 1);
                Show("layout-paused", () => { if (pauses) _menuFrames = 5; });
                Then(0f, () => { if (pauses) _menuFrames = 5; });
                Then(2f, () => { });
                Show("layout-fallen", () =>
                {
                    Stand(slot => start);
                    _watchesBar = Own != Last;
                    if (IsHost) Fell(Last);
                });
                Then(0f, () =>
                {
                    if (Own == Last) return;
                    _watchesBar = false;
                    Check("fallen-friend-empty-bar", _barWrong == "" && _deadSec >= 1f,
                        _barWrong != "" ? _barWrong : $"slot {Last}: empty for {_deadSec:F1} s, for as long as it was watched");
                });
                EveryoneUpAgain();
            }
            Then(0f, () =>
            {
                OpenBossBar();
                GameUI.BroadcastNoticeMessage("\u30d7\u30ec\u30fc\u30e4\u30fc2 is back.", 10f); // high letters
            });
            Then(2f, () =>
            {
                // Not that it has moved: the game's letters for Japanese and Russian end so far below the bar that nothing has to (layout-3 and layout-4 of
                // 2026-12-28_04-05). Without the fix: in NoticePlace.cs, let Put return at once. In English the notice is then on the bar, and the watch finds it too.
                if (_boss == null || Guests == 0) return;
                var letters = NoticePlace.LettersNow;
                var bar = NoticePlace.BossBar();
                Check("notice-below-boss-bar", letters is ScreenBox line && bar is ScreenBox held && !line.Overlaps(held) && line.Top >= held.Bottom,
                    $"the bar ends at {(bar is ScreenBox b ? b.Bottom.ToString("F1") : "- (not shown)")}, the notice begins at {(letters is ScreenBox l ? l.Top.ToString("F1") : "- (not shown)")}, "
                    + $"{NoticePlace.Down:F1} units down");
            });
            Show("layout-boss-bar", () => { }, 1f);
            if (Guests > 0) ArrowsUnderBossBar(start);
            if (Guests > 0) ArrowsBesideRelics(start);
            Show("layout-dialog", () => OpenDialog(true));
            Then(0f, () =>
            {
                OpenDialog(false);
                if (_boss != null) _boss.gameObject.SetActive(false);
            });
            if (_versus && Guests > 1) UnderScores("layout-scores", start);
            foreach (int[] shape in Shapes)
            {
                int[] fits = MenuDriver.ShapeThatFits(shape[0], shape[1]);
                int width = fits[0], height = fits[1];
                Then(0f, () => Screen.SetResolution(width, height, false));
                Then(2f, () =>
                {
                    Stand(slot => slot == 0 ? start : start + (slot == 1 ? Seen(2.5f, 0f) : Corner(slot)));
                    Check($"window-{width}x{height}", Screen.width == width && Screen.height == height, $"{Screen.width}x{Screen.height}");
                });
                Show($"layout-{width}x{height}", () => { });
                if (_versus) Then(0f, () => ScoreStands($"-{width}x{height}", Hung()));
                if (_versus && width == 1024) MeasureInAShake($"-{width}x{height}");
                if (_versus && Guests > 1) UnderScores($"layout-scores-{width}x{height}", start);
                Show($"layout-menu-{width}x{height}", () => _menuFrames = 5);
                Then(0f, () => _menuFrames = 5);
                Then(2f, () => { });
            }
            if (!_versus)
            {
                // The summary and the results at the narrowest usual shape and the wide one.
                Then(0f, () => Screen.SetResolution(1280, 720, false));
                // Long enough for all that follows a resize to be over: the summary's canvas, switched off, still has the old size.
                Then(2f, () => { });
                Show("layout-summary", () => { if (IsHost) GameController.levelSummary.Activate(string.Empty); }, 4f);
                if (Players > 2) EveryLanguage();
                Then(0f, CloseSummary);
                Show("layout-results", () => GameUI.deathSummary.Activate(0.5f), 16f);
                // A window of another shape while the results are open: they are fitted again (EveryoneSummary.Refit). Without that
                // the pictures of the players go past the edge, and the watch fails the run.
                int[] narrow = MenuDriver.ShapeThatFits(1024, 768);
                Then(0f, () => Screen.SetResolution(narrow[0], narrow[1], false));
                Then(2f, () => { });
                Show("layout-results-resized", () => { });
                Then(0f, () => Check("results-open-after-resize", Screen.width == narrow[0] && ResultsOpen(),
                    $"{Screen.width}x{Screen.height}, results open: {ResultsOpen()}"));
            }
            else
            {
                Show("layout-round-won", () =>
                {
                    if (!IsHost) return;
                    for (int slot = 1; slot < Players; slot++) Fell(slot);
                });
            }
            Then(1f, () =>
            {
                Screen.SetResolution(_width, _height, false);
                Settings.Set(NameId, _name);
            });
        }

        // A row of rounds won shows only after a win: one for every player, on every screen. The game's count goes
        // back to zero at once, so that the rounds of the test end as they would.
        private void ScoreForEveryone()
        {
            var match = PvpMatchEnd.Controller!;
            var counts = MenuDriver.Get<int[]>(match, "playerWinCounts");
            for (int slot = 0; slot < Players; slot++)
            {
                int before = counts[slot];
                for (int win = 1; win <= Given(slot); win++)
                {
                    counts[slot] = win;
                    PvpWinTokenWidenPatch.Hang(match, slot);
                }
                counts[slot] = before;
            }
        }

        // Neighbours have different numbers, so that one beside the wrong bar is seen.
        private static int Given(int slot) => 1 + slot % 2;

        private void ScoreStands(string where, int[] won)
        {
            var match = PvpMatchEnd.Controller!;
            int places = ScorePlaces.Needed(MenuDriver.Get<int>(match, "maxRoundCount")), short_ = 0;
            for (int slot = 0; slot < Players; slot++)
                if ((VersusScore.FrameOf(slot)?.GetComponentsInChildren<UnityEngine.UI.Image>().Count(i => i.name == "RoundToWin") ?? 0) < places) short_++;
            string wrong = ScoreCheck.Wrong(won);
            Check("score-beside-its-bar" + where, wrong == "" && short_ == 0 && won.Sum() > 0,
                $"{(wrong == "" ? "won: " + ScoreCheck.Join(won) : wrong)}; {places} rounds win, rows with fewer places: {short_} of {Players}");
        }

        private void MeasureInAShake(string where)
        {
            float strength = 1f;
            Then(0f, () =>
            {
                _shakeOff = _shakeThrew = 0f;
                _shakeLooks = 0;
                _shakenFrom = LayoutWatch.ScoreBoxes();
                strength = CameraController.shakeIntensityMultiplier; // a player can turn it off
                CameraController.shakeIntensityMultiplier = 1f;
                CameraController.ShakeCamera(1f, true); // as where a boss's card opens
            });
            Then(1f, () =>
            {
                CameraController.shakeIntensityMultiplier = strength;
                int shown = _shakenFrom!.Count(box => box != null);
                _shakenFrom = null;
                Check("score-measured-in-a-shake" + where, shown == Players && _shakeThrew > 5f && _shakeOff < 1f,
                    $"{shown} of {Players} scores, {_shakeLooks} looks, the camera up to {_shakeThrew:F1} pixels from its canvas; a score was measured up to {_shakeOff:F1} from its place");
            });
        }

        private void WatchShake(Rect?[] from)
        {
            _shakeLooks++;
            var now = LayoutWatch.ScoreBoxes();
            for (int slot = 0; slot < from.Length; slot++)
            {
                if (!(from[slot] is Rect before)) continue;
                _shakeOff = Mathf.Max(_shakeOff, now[slot] is Rect box ? Mathf.Max(Mathf.Abs(box.xMin - before.xMin), Mathf.Abs(box.yMin - before.yMin)) : float.MaxValue);
                if (!(VersusScore.FrameOf(slot) is RectTransform frame) || !(VersusScore.BoxOf(slot) is ScreenBox placed)) continue;
                Canvas canvas = frame.GetComponentInParent<Canvas>();
                ScreenBox mods = OwnStatusBar.OnScreen(frame, canvas);
                _shakeOff = Mathf.Max(_shakeOff, Mathf.Max(Mathf.Abs(mods.Left - placed.Left), Mathf.Abs(mods.Top - placed.Top)));
                Vector3 middle = Camera.main.WorldToScreenPoint(canvas.rootCanvas.transform.position);
                _shakeThrew = Mathf.Max(_shakeThrew, Vector2.Distance(middle, new Vector2(Screen.width, Screen.height) * 0.5f));
            }
        }

        // What hangs in each row by now: a round may have been won since.
        private int[] Hung() => Enumerable.Range(0, Players).Select(slot => PvpWinTokenWidenPatch.RowFor(PvpMatchEnd.Controller!, slot).childCount).ToArray();

        // High up, each of the others under the row of its own slot on the host's screen; then off the screen beyond them.
        private void UnderScores(string label, Vector2 start)
        {
            Show(label, () => Follow(slot => slot == 0 ? start : UnderRow(slot, start)), 4f);
            Then(0f, () =>
            {
                if (!IsHost) return;
                var rows = LayoutWatch.ScoreBoxes();
                int under = 0;
                string at = "";
                for (int slot = 1; slot < Players; slot++)
                {
                    Vector3 tag = Camera.main.WorldToViewportPoint(GameController.playerScripts[slot].transform.position + Vector3.up * TagHeight);
                    float x = tag.x * Screen.width, y = (1f - tag.y) * Screen.height;
                    // A name's line stays on the screen, so one above the top edge reaches down as far as at the edge.
                    if (rows[slot] is Rect row && x > row.xMin - 20f && x < row.xMax + 20f && y < row.yMax + 20f) under++;
                    at += $" slot {slot}: ({x:F0},{y:F0}) row {rows[slot]}";
                }
                Check("wizard-under-score-" + label, under > 0, $"{under} of {Guests} under their row:{at}");
            });
            Show(label + "-paused", () =>
            {
                PauseHud.DrawnFrames = 0;
                GameUI.BroadcastNoticeMessage(Names[0] + " is back.", 12f);
                PingEmote.DebugSend((byte)(1 + Own % PingEmoteCodec.EmoteCount), Vector2.zero);
                if (IsHost) PingEmote.DebugSend(PingEmoteCodec.Marker, UnderRow(1, start) + TagHeight * Vector2.up);
                else _menuFrames = 5;
            });
            Then(0f, () =>
            {
                if (!IsHost) { _menuFrames = 5; return; }
                Check("paused-under-score-" + label, PauseHud.DrawnFrames > 0, $"{PauseHud.DrawnFrames} frames with the word");
            });
            Then(2f, () => { });
            // Out of sight in the same direction: the arrows point into the corner with the score.
            Show(label + "-away", () => Follow(slot => slot == 0 ? start : start + Seen(1.6f, 1.7f + 0.1f * slot)), 3f);
            Then(0f, () => { if (IsHost) Stand(slot => start); });
        }

        private const float TagHeight = 2.4f; // as in OffscreenIndicators

        // Where a wizard stands so that its name would come to the middle of the row, as the camera is now.
        private static Vector2 UnderRow(int slot, Vector2 otherwise)
        {
            if (!(LayoutWatch.ScoreBoxes()[slot] is Rect row)) return otherwise;
            var camera = Camera.main;
            float away = Mathf.Abs(camera.transform.position.z);
            Vector3 point = camera.ViewportToWorldPoint(new Vector3(row.center.x / Screen.width, 1f - row.yMax / Screen.height, away));
            return new Vector2(point.x, point.y - TagHeight);
        }

        private void Follow(Func<int, Vector2> where)
        {
            if (!IsHost) return;
            Stand(where);
            _follow = where;
        }

        private void EveryLanguage()
        {
            Then(0f, () => CheckLabels("as-opened"));
            var own = TextManager.currentLanguage;
            foreach (ChaosLang language in Enum.GetValues(typeof(ChaosLang)))
            {
                if (language.ToString().StartsWith("Dev", StringComparison.OrdinalIgnoreCase) || !Globals.langSubStrDict.ContainsKey(language)) continue;
                Then(0f, () => EveryoneSummary.SetLanguage(language));
                Then(2f, () => CheckLabels(language.ToString()));
            }
            Then(0f, () => EveryoneSummary.SetLanguage(own));
            Then(1f, () => { });
        }

        private void CheckLabels(string when)
        {
            string? wrong = EveryoneSummary.TooWide();
            Check("labels-fit-" + when, wrong == "", wrong ?? "the summary is not open");
        }

        private static bool ResultsOpen() =>
            MenuDriver.Get<UnityEngine.UI.Image>(GameUI.deathSummary, "bgImage") is UnityEngine.UI.Image back && back != null && back.enabled;

        // A step, then a picture of every screen, held long enough for the harness to take it.
        private void Show(string label, Action act, float wait = 3f)
        {
            Then(0f, act);
            Then(wait, () => { if (IsHost) Picture.Take(label); });
            _at += Picture.HoldSec;
        }

        private void Then(float after, Action act)
        {
            _at += after;
            _steps.Enqueue(new KeyValuePair<float, Action>(_at, act));
            _at += 0.1f;
        }

        protected override bool Act(float now)
        {
            if (_loading)
            {
                if (SceneManager.GetActiveScene().name != Arena || LoadingScreen.loading || !AllThere())
                {
                    if (now - PhaseStart > 120f) { Host.Fail("arena", "not everybody came to the arena"); return true; }
                    return false;
                }
                _loading = false;
                Plan(now);
            }
            else if (_arenaSince == 0f) Plan(now);

            if (IsHost && _follow != null && now >= _followAt)
            {
                _followAt = now + 0.25f; // the camera moves with the wizards, so again and again
                for (int slot = 0; slot < Players; slot++) _spots[slot] = _follow(slot);
            }

            // The one who is placed stays there: the host's own word for where each wizard is.
            if (IsHost && _holding)
                for (int slot = 0; slot < Players; slot++)
                {
                    var wizard = GameController.playerScripts[slot];
                    if (wizard == null || wizard.IsDead) continue;
                    var body = wizard.GetComponent<Rigidbody2D>();
                    wizard.transform.position = new Vector3(_spots[slot].x, _spots[slot].y, wizard.transform.position.z);
                    body.position = _spots[slot];
                    body.velocity = Vector2.zero;
                }
            if (_watchesBar) WatchBar(now);
            if (_shakenFrom != null) WatchShake(_shakenFrom);
            if (_looksAtArrows) WatchArrows(now);
            while (_steps.Count > 0 && now - _arenaSince >= _steps.Peek().Key)
                _steps.Dequeue().Value();
            return _steps.Count == 0;
        }

        // From half a second after the fall on, until the next round brings a new wizard.
        private void WatchBar(float now)
        {
            var wizard = GameController.playerScripts[Last];
            if (wizard == null || !wizard.IsDead || !wizard.gameObject.activeInHierarchy)
            {
                _deadSince = -1f;
                return;
            }
            if (_deadSince < 0f) _deadSince = now;
            if (now - _deadSince < 0.5f) return;
            _deadSec = Mathf.Max(_deadSec, now - _deadSince);
            foreach (var row in FriendBars.Shown)
                if (row.Slot == Last)
                {
                    if (row.Health.fillAmount != 0f) _barWrong = $"slot {Last}: {row.Health.fillAmount:P0} full while it lies there";
                    return;
                }
            _barWrong = $"slot {Last} is not in the list while it lies there";
        }

        private bool AllThere()
        {
            for (int slot = 0; slot < Players; slot++)
                if (GameController.playerScripts[slot] == null || GameController.playerScripts[slot].fsm == null) return false;
            return true;
        }

        protected override void Drive(InputState state)
        {
            if (_menuFrames <= 0) return;
            if (_menuFrames == 5) state.PressedButtons.Add("Menu");
            if (--_menuFrames == 0) state.ReleasedButtons.Add("Menu");
        }

        // -- Places ------------------------------------------------------------------------------------

        private void Stand(Func<int, Vector2> where)
        {
            if (!IsHost) return;
            for (int slot = 0; slot < Players; slot++) _spots[slot] = where(slot);
            _holding = true;
            _follow = null;
        }

        // So many half screens to the right and up of the middle of the host's screen.
        private static Vector2 Seen(float right, float up)
        {
            var camera = Camera.main;
            float away = Mathf.Abs(camera.transform.position.z);
            Vector3 middle = camera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, away));
            Vector3 corner = camera.ViewportToWorldPoint(new Vector3(1f, 1f, away));
            return new Vector2((corner.x - middle.x) * right, (corner.y - middle.y) * up);
        }

        private static Vector2 Corner(int slot) => Seen(slot == 2 ? -0.96f : 0.96f, slot == 3 ? -0.85f : 0.85f);

        private static void Fell(int slot)
        {
            var wizard = GameController.playerScripts[slot];
            if (wizard == null || wizard.IsDead) return;
            wizard.health.CurrentHealthValue = 0;
            wizard.fsm.ChangeState("Dead", false);
        }

        // -- The game's own things ---------------------------------------------------------------------

        // Friends above the view, in a wide and low window: there the bar reaches down to where arrows begin (attack-meets 2026-12-28_05-09-56, 1398x586).
        // First all friends above the host, then the host above all friends, so that every screen has an arrow there. What counts is where the arrows and the
        // bar are shown. Without the fix (BossBar in OffscreenIndicators): the first arrow of each screen lies on the bar. A second one gives way to the first.
        private void ArrowsUnderBossBar(Vector2 start)
        {
            int[] fits = MenuDriver.ShapeThatFits(1720, 720);
            Then(0f, () => Screen.SetResolution(fits[0], fits[1], false));
            Then(2f, () => { });
            Show("layout-boss-bar-arrows", () =>
            {
                Stand(slot => slot == 0 ? start : start + Seen(0.1f * (slot - 2), 2.5f));
                LookAtArrows();
            });
            Then(0f, () =>
            {
                if (IsHost) JudgeArrows();
                Stand(slot => slot == 0 ? start + Seen(0f, 2.5f) : start);
                LookAtArrows();
            });
            Then(4f, () =>
            {
                if (!IsHost) JudgeArrows();
                _looksAtArrows = false;
                Screen.SetResolution(_width, _height, false);
                Stand(slot => start);
            });
            Then(2f, () => { });
        }

        // Whoever still lies there is not put anywhere (Act), and its own screen shows the friend that it follows: all that comes after would be without it, and
        // the steps with arrows prove nothing (layout-2 2026-12-28_19-03-27). In versus everybody gets up with the next round, once only one is left.
        private void EveryoneUpAgain()
        {
            Then(0f, () =>
            {
                if (!IsHost) return;
                if (!_versus) MomentHooks.BringBack(Last);
                else for (int slot = 1; slot < Last; slot++) Fell(slot);
            });
            Then(_versus && Players > 2 ? 9f : 2f, () =>
            {
                string down = string.Join(", ", Enumerable.Range(0, Players).Where(slot => GameController.playerScripts[slot] == null || GameController.playerScripts[slot].IsDead)
                    .Select(slot => slot.ToString()).ToArray());
                if (_versus && Players == 2) return; // that round ends by itself, a little later
                Check("everyone-up-again", down == "", down == "" ? "all of them stand" : "still down: " + down);
            });
        }

        // As above: first the friends of the host are away, then the host.
        private void ArrowsBesideRelics(Vector2 start)
        {
            Then(0f, () => { foreach (string relic in new[] { BankLoan.staticID, DamageUpWithDash.staticID }) GameController.playerScripts[Own].inventory.AddItem(relic, false, true); });
            Show("layout-relics-arrows", () =>
            {
                Stand(slot => slot == 0 ? start : start + Seen(-2.4f, 2f));
                OffscreenIndicators.ArrowsOffRelics = 0;
            });
            Then(0f, () =>
            {
                if (IsHost) JudgeRelics();
                Stand(slot => slot == 0 ? start + Seen(-2.4f, 2f) : start);
                OffscreenIndicators.ArrowsOffRelics = 0;
            });
            Then(3f, () =>
            {
                if (!IsHost) JudgeRelics();
                Stand(slot => start);
            });
            Then(1f, () => { });
        }

        private void JudgeRelics()
        {
            var row = OwnStatusBar.Relics;
            string on = "";
            foreach (var item in LayoutWatch.Now())
                if (item.Kind == "arrow" && row is ScreenBox held && held.Overlaps(new ScreenBox(item.Left, item.Top, item.Right, item.Bottom))) on += item.Name + " " + item.Where + " ";
            bool tried = OffscreenIndicators.ArrowsOffRelics > 0;
            Check("arrows-beside-relics", tried && on == "", (on != "" ? "on the relics: " + on : tried ? "none on the relics" : "proves nothing: no arrow had to give way to them")
                + $"; the relics are at {(row is ScreenBox at ? $"({at.Left:F0},{at.Top:F0})-({at.Right:F0},{at.Bottom:F0})" : "- (not shown)")}");
        }

        private const float LookEverySec = 0.25f;
        private const int LeastLooks = 4;
        private bool _looksAtArrows;
        private float _nextLook;
        private int _looksWithArrow;
        private string _arrowOnBar = "";

        private void LookAtArrows()
        {
            _looksAtArrows = true;
            _nextLook = 0f;
            _looksWithArrow = 0;
            _arrowOnBar = "";
            OffscreenIndicators.ArrowsOffBossBar = 0;
        }

        private void WatchArrows(float now)
        {
            if (now < _nextLook) return;
            _nextLook = now + LookEverySec;
            if (LayoutRules.ArrowsAtBossBar(LayoutWatch.Now(), Screen.height, out string on) == 0) return;
            _looksWithArrow++;
            if (_arrowOnBar == "") _arrowOnBar = on;
        }

        private void JudgeArrows()
        {
            if (_boss == null) return; // OpenBossBar has said so
            bool tried = _looksWithArrow >= LeastLooks && OffscreenIndicators.ArrowsOffBossBar > 0;
            Check("arrows-below-boss-bar", tried && _arrowOnBar == "",
                (_arrowOnBar != "" ? "on the bar: " + _arrowOnBar : tried ? "none on the bar" : "proves nothing: no arrow had to give way to the bar")
                + $", {_looksWithArrow} looks with an arrow there; the bar ends at "
                + $"{(NoticePlace.BossBar() is ScreenBox bar ? bar.Bottom.ToString("F1") : "- (not shown)")} of {Screen.width}x{Screen.height}");
        }

        private void OpenBossBar()
        {
            var prefab = EnemyHealthBar.Prefab;
            var enemy = SceneThings.One<Enemy>();
            if (prefab == null || enemy == null) { Host.Note("boss-bar", "nothing here to give a boss bar"); return; }
            _boss = Object.Instantiate(prefab).GetComponent<EnemyHealthBar>();
            _boss.Claim(enemy);
            _boss.SetName("Layout");
            _boss.FadeIn();
        }

        private void OpenDialog(bool open)
        {
            var dialog = GameUI.dialogManager;
            if (dialog == null) return;
            if (!open) { dialog.Deactivate(false); return; }
            foreach (string id in DialogManager.dialogDict.Keys)
            {
                dialog.DisplayDialog(id, 0, "", "", "", false, true);
                return;
            }
        }

        private static void CloseSummary()
        {
            TimeScaleController.Pause(false);
            GameController.PauseAllPlayers(false);
            HarmonyLib.AccessTools.Method(typeof(LevelSummary), "Reset").Invoke(GameController.levelSummary, null);
            GameController.levelSummary.gameObject.SetActive(false);
        }
    }
}
#endif
