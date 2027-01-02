#if DEBUG
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // names-wide / names-wide-versus (4 instances): everybody has a name as long and wide as may be, from before the lobby on, in a window that keeps its size.
    // layout* gives the names in the hub and changes the window, which fits every name again: so it never saw the lobby, nor a name that was fitted too early.
    //   names-in-lobby      no name is wider than its place beside "Host" and "Not Ready". Without FitName in LobbyScreen.Draw it fails.
    //   names-at-bars       the same for the rows of friends at the top right. Without FittedAt in FriendBars.FitName it fails on guests.
    //   notices-fit-<w>x<h> every line with a name in it is on the screen whole, in this window. Without Fit in NoticePlace it fails.
    //   winner-fits         (versus) so is "<name> wins" of each player. Without Shorter in PvpWinnerTextPatch it fails.
    [Scenario("names-wide", 0)]
    [Scenario("names-wide-versus", 1)]
    internal sealed class WideNamesProof : HubScenario
    {
        private const byte NameId = 11;
        private const float LobbySec = 4f, EachSec = 0.6f, WinnerSec = 0.9f, SettleSec = 2f;

        private readonly bool _versus;
        private readonly string _before;
        private readonly Queue<KeyValuePair<float, Action>> _steps = new Queue<KeyValuePair<float, Action>>();
        private float _from, _at;
        private int _listed;
        private string _lobbyWide = "";
        private string _wrong = "";
        private int _looked;

        public WideNamesProof(IScenarioHost host, int versus) : base(host, 3, versus == 1)
        {
            _versus = versus == 1;
            string tag = Plugin.MaxPlayers.ConfigFile.Bind("AutoTest", "InstanceTag", "").Value;
            int own = tag.Length > 0 && char.IsDigit(tag[tag.Length - 1]) ? tag[tag.Length - 1] - '1' : 0;
            _before = Settings.GetString(NameId);
            Settings.Set(NameId, LayoutProof.Names[(own + LayoutProof.Names.Length) % LayoutProof.Names.Length]);
        }

        // Asked on every screen while the lobby stands; the host starts the game once all have been listed for a while.
        protected override bool LobbyDone(float now)
        {
            int listed = LobbyScreen.Listed(out string wide);
            _listed = Mathf.Max(_listed, listed);
            if (wide != "") _lobbyWide = wide;
            return now - PhaseStart > LobbySec && _listed == Guests + 1;
        }

        protected override void Begin(float now)
        {
            _from = now;
            Check("names-in-lobby", _listed == Guests + 1 && _lobbyWide == "", $"{_listed} of {Guests + 1} listed; too wide: {(_lobbyWide == "" ? "none" : _lobbyWide)}");
            Then(SettleSec, () =>
            {
                int rows = 0;
                string wide = "";
                foreach (var row in FriendBars.Shown)
                {
                    rows++;
                    float width = LineWidth.Of(row.Name, row.Name.text, row.Name.fontSize), room = row.Place.sizeDelta.x;
                    if (width > room + 0.5f) wide += $"slot {row.Slot} \"{row.Name.text}\" {width:F1} of {room:F1}; ";
                }
                Check("names-at-bars", rows == Guests && wide == "", $"{rows} rows; too wide: {(wide == "" ? "none" : wide)}");
            });
            int width = Screen.width, height = Screen.height;
            Notices();
            int[] narrow = MenuDriver.ShapeThatFits(1024, 768);
            Then(0f, () => Screen.SetResolution(narrow[0], narrow[1], false));
            Then(SettleSec, () => { });
            Notices();
            Then(0f, () => Screen.SetResolution(width, height, false));
            Then(SettleSec, () => { });
            if (_versus) Winners();
            Then(0f, () => Settings.Set(NameId, _before));
        }

        private void Notices()
        {
            Then(0f, () => { _wrong = ""; _looked = 0; });
            string name = LayoutProof.Names[0];
            var lines = new List<string> { PlayerNotice.HasPaused(name), Handshake.OtherGameText(name, "1.0", "1.1")! };
            // The longest that a refused guest reads about versions.
            string versions = Handshake.OtherModText(HandshakeMismatchProof.LongVersion, HandshakeMismatchProof.OtherLongVersion);
            lines.Add(versions);
            lines.Add(Handshake.GaveUpText(versions));
            foreach (RunChoice choice in Enum.GetValues(typeof(RunChoice)))
                if (choice != RunChoice.None) lines.Add(RunChoices.Text(new RunChoiceNews { Choice = choice, Answer = RunAnswer.Done }, name));
            foreach (PlayerNews news in Enum.GetValues(typeof(PlayerNews)))
                lines.Add(new PlayerNotice { News = news, Seconds = 300 }.Text(name));
            foreach (string line in lines)
            {
                string words = line;
                Then(0f, () => GameUI.BroadcastNoticeMessage(words, 5f));
                Then(EachSec, () =>
                {
                    var text = MenuDriver.Get<Text>(GameUI.Instance, "notice");
                    if (text.text != words) { _wrong += $"\"{text.text}\" stood there, not \"{words}\"; "; return; }
                    Look(text);
                });
            }
            int count = lines.Count;
            Then(0f, () => Check($"notices-fit-{Screen.width}x{Screen.height}", _looked == count && _wrong == "", $"{_looked} of {count} seen; wrong: {(_wrong == "" ? "none" : _wrong)}"));
        }

        // As if each had won the match. The game asks its count of wins only for the words.
        private void Winners()
        {
            Then(0f, () => { _wrong = ""; _looked = 0; });
            string won = " " + TextManager.GetUIText("pvp-winner");
            for (int i = 0; i <= Guests; i++)
            {
                int slot = i;
                Then(0f, () =>
                {
                    var wins = MenuDriver.Get<int[]>(PvpMatchEnd.Controller!, "playerWinCounts");
                    var kept = (int[])wins.Clone();
                    for (int s = 0; s < wins.Length; s++) wins[s] = s == slot ? 99 : 0;
                    try { MenuDriver.Static<StageTitleUI>(typeof(StageTitleUI), nameof(StageTitleUI.instance))!.AnnounceVictory(TextManager.GetUIText("playerName-0") + won); }
                    finally { kept.CopyTo(wins, 0); }
                });
                Then(WinnerSec, () =>
                {
                    var text = MenuDriver.Get<Text>(MenuDriver.Static<StageTitleUI>(typeof(StageTitleUI), nameof(StageTitleUI.instance))!, "stageTitleText");
                    string name = PlayerNames.Of(slot);
                    if (!text.text.EndsWith(won) || !name.StartsWith(text.text.Substring(0, text.text.Length - won.Length)))
                    {
                        _wrong += $"\"{text.text}\" for \"{name}\"; ";
                        return;
                    }
                    Look(text);
                });
                Then(SettleSec, () => { }); // it goes away again
            }
            Then(0f, () => Check("winner-fits", _looked == Guests + 1 && _wrong == "", $"{_looked} of {Guests + 1} seen; wrong: {(_wrong == "" ? "none" : _wrong)}"));
        }

        private void Look(Text text)
        {
            if (!LayoutWatch.Letters(text, out Rect box)) { _wrong += $"\"{text.text}\" is not drawn (active: {text.gameObject.activeInHierarchy}, canvas: {LineWidth.CanvasOf(text) != null}); "; return; }
            _looked++;
            if (box.xMin < 0f || box.xMax > Screen.width) _wrong += $"\"{text.text}\" size {text.fontSize} from {box.xMin:F0} to {box.xMax:F0} of {Screen.width}; ";
        }

        private void Then(float after, Action act)
        {
            _at += after;
            _steps.Enqueue(new KeyValuePair<float, Action>(_at, act));
            _at += 0.1f;
        }

        protected override bool Act(float now)
        {
            while (_steps.Count > 0 && now - _from >= _steps.Peek().Key) _steps.Dequeue().Value();
            return _steps.Count == 0;
        }
    }
}
#endif
