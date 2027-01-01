#if DEBUG
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // names-hud / names-hud-3p, in the hub: everyone picks a name with markup in it and must see the
    // others' cleaned names drawn above their wizards. The host then walks far off (moved there), so
    // every screen has someone out of sight and must draw an arrow; with the option off it draws none, and
    // with the option on again it draws them again. The host stands to the south for the arrows, where the money is,
    // and then to the west with the game's small map on, where that map is. Back among the others there must be no arrow any more (arrows-gone).
    // Before that the host walks to the side of the screens, where the names would be cut off (name-tags-whole).
    // With three players the host puts them so close together first that the names of the two others would lie on each other on every
    // screen (name-tags-apart). With two there is only one name on a screen, and nothing it could cover.
    [Scenario("names-hud", 1)]
    [Scenario("names-hud-3p", 2)]
    internal sealed class NamesHudProof : IAutoTestScenario
    {
        private enum Phase { Boot, Join, Hub, Named, Beside, Apart, ArrowsOff, ArrowsBack, BesideMap, Together, Grace, Done }

        private const byte NameId = 11, ArrowsId = 12;
        private const float JoinTimeoutSec = 120f;
        private const float HubTimeoutSec = 210f;
        private const float StepTimeoutSec = 90f;
        private const float RetrySec = 5f;
        private const float LookSec = 4f;      // drawn for this long before it counts
        private const float ApartSec = 25f;    // the host stays away this long
        private const float GuestsLookSec = 8f; // and this long among the others: they look for 3 s
        private const float Away = 60f;

        private readonly IScenarioHost _host;
        private readonly int _guests;
        private readonly F4HostBootstrapper _bootstrap;

        private Phase _phase = Phase.Boot;
        private float _start, _nextRetry;
        private Vector3 _home;
        private float _togetherSince = -1f;
        private bool _cameBack;
        private int _tagsBefore;
        private const float SideSec = 4f;      // the way there
        private bool _moved, _mapOn, _mapPictured, _gathered;
        private const float Beside = 0.4f; // units; a name is about 1.2 wide
        private float _awaySince;
        private int _arrowsBefore;
        private string _nameBefore = "";

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public NamesHudProof(IScenarioHost host, int guests)
        {
            _host = host;
            _guests = guests;
            _bootstrap = new F4HostBootstrapper(host, "hub-ready");
            DebugMarkers.Ensure(host.ScenarioName, host.IsHostRole ? "host" : "client");
        }

        private bool IsHost => _host.IsHostRole;
        private static int Own => InputCapture.LocalSlot;

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "phase=" + _phase;
            switch (_phase)
            {
                case Phase.Boot:
                    _nameBefore = Settings.GetString(NameId);
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(IsHost);
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Named: TickNamed(now); break;
                case Phase.Beside: TickBeside(now); break;
                case Phase.Apart: TickApart(now); break;
                case Phase.ArrowsOff: TickArrowsOff(now); break;
                case Phase.ArrowsBack: TickArrowsBack(now); break;
                case Phase.BesideMap: TickBesideMap(now); break;
                case Phase.Together: TickTogether(now); break;
                case Phase.Grace:
                    if (IsHost && now - _start < GuestsLookSec) return;
                    Finish();
                    break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _start = now;
        }

        private void Finish()
        {
            Settings.Set(NameId, _nameBefore);
            if (_mapOn) GameController.minimap.Disable(); // as the hub has it
            _phase = Phase.Done;
            _host.Finish();
        }

        private bool TimedOut(string name, float now, float limit = StepTimeoutSec)
        {
            if (now - _start <= limit) return false;
            _host.Fail(name, $"nothing after {limit:F0}s: names={Names()} tags={OffscreenIndicators.DrawnTags} arrows={OffscreenIndicators.DrawnArrows}");
            Finish();
            return true;
        }

        private string Names()
        {
            string text = "";
            for (int slot = 0; slot <= _guests; slot++) text += $"[{PlayerNames.Of(slot)}]";
            return text;
        }

        private bool AllNamesKnown()
        {
            for (int slot = 0; slot <= _guests; slot++)
                if (PlayerNames.Of(slot) != "Tester" + slot) return false;
            return true;
        }

        private static void Move(Vector3 to) => HostPlaces.PutQuietly(GameController.playerScripts[0], to);

        private void TickJoin(float now)
        {
            if (!IsHost && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + RetrySec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            if (F4Mesh.Joined(IsHost, _guests))
            {
                Settings.Set(NameId, $"<color=red>Tester{Own}</color>");
                _host.Pass("joined", $"slot {Own}");
                Enter(Phase.Hub, now);
            }
            else TimedOut("joined", now, JoinTimeoutSec);
        }

        private void TickHub(float now)
        {
            if (_bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            var scripts = GameController.playerScripts;
            bool ready = SceneManager.GetActiveScene().name == ScenarioGates.HubScene && !LoadingScreen.loading && scripts != null;
            for (int slot = 0; ready && slot <= _guests; slot++) ready = scripts![slot] != null;
            if (!ready) { TimedOut("hub-ready", now, HubTimeoutSec); return; }
            if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
            _host.Pass("hub-ready", $"{_guests + 1} wizards");
            OffscreenIndicators.DrawnTags = OffscreenIndicators.RaisedTags = 0;
            Enter(Phase.Named, now);
        }

        private void TickNamed(float now)
        {
            if (IsHost && _guests > 1 && !_gathered)
            {
                _gathered = true;
                Vector2 middle = GameController.playerScripts[0].transform.position;
                for (int slot = 1; slot <= _guests; slot++) HostPlaces.Put(GameController.playerScripts[slot], middle + new Vector2(Beside * slot, 0f));
            }
            if (now - _start < LookSec || !AllNamesKnown() || OffscreenIndicators.DrawnTags == 0)
            {
                TimedOut("friend-names", now);
                return;
            }
            if (_guests > 1 && OffscreenIndicators.RaisedTags == 0) { TimedOut("name-tags-apart", now); return; }
            _host.Pass("friend-names", Names());
            _host.Pass("name-tags-drawn", $"{OffscreenIndicators.DrawnTags}");
            _host.None("name-tags-apart", OffscreenIndicators.CoveredTags, OffscreenIndicators.RaisedTags, "names that gave way to another one still cover it",
                _guests > 1 ? null : "only one name here");
            Picture.Take("name-tags");
            _home = GameController.playerScripts[0].transform.position;
            Enter(Phase.Beside, now);
        }

        // The host walks from the middle of the screens to their side. A name is as wide as two steps, so on the way it would be cut off there.
        private void TickBeside(float now)
        {
            float since = now - _start - Picture.HoldSec - 1f; // after the pictures of the tags
            if (IsHost && since >= 0f)
            {
                float side = Camera.main.orthographicSize * Camera.main.aspect, last = _home.x;
                for (int slot = 1; slot <= _guests; slot++) last = Mathf.Max(last, GameController.playerScripts[slot].transform.position.x);
                Move(new Vector3(Mathf.Lerp(_home.x + side / 2f, last + side, since / SideSec), _home.y, _home.z)); // each guest's screen is around its own wizard
            }
            if (IsHost ? since < SideSec : OffscreenIndicators.HeldInTags == 0)
            {
                TimedOut("name-tags-whole", now);
                return;
            }
            // Of all names drawn so far, not only of those here.
            _host.None("name-tags-whole", OffscreenIndicators.CutTags, OffscreenIndicators.HeldInTags, "names at the side of the screen cut off");
            OffscreenIndicators.DrawnArrows = 0;
            Enter(Phase.Apart, now);
        }

        private void TickApart(float now)
        {
            if (IsHost && !_moved && now - _start >= Picture.HoldSec + 1f) // after the pictures of the tags
            {
                _moved = true;
                Move(_home + Vector3.down * Away);
                OffscreenIndicators.DrawnArrows = 0;
            }
            // On the way to the side of the screen the host may have been out of sight for a moment.
            var wizards = GameController.playerScripts;
            bool away = IsHost ? _moved : Vector2.Distance(wizards[0].transform.position, wizards[Own].transform.position) > Away / 2f;
            if (!away)
            {
                OffscreenIndicators.DrawnArrows = 0;
                _awaySince = now;
            }
            if (!away || now - _awaySince < 1f || OffscreenIndicators.DrawnArrows == 0 || now - _start < LookSec)
            {
                TimedOut("arrow-drawn", now);
                return;
            }
            _host.Pass("arrow-drawn", $"{OffscreenIndicators.DrawnArrows}");
            // The host has everybody to its north: its own arrows are far from the money.
            _host.None("arrow-beside-money", OffscreenIndicators.ArrowsOnMoney, OffscreenIndicators.ArrowsAboveMoney, "arrows above the money are on top of it",
                IsHost ? "no arrow comes near the money" : null);
            Picture.Take("offscreen-arrow");
            _arrowsBefore = -1;
            Enter(Phase.ArrowsOff, now);
        }

        private void TickArrowsOff(float now)
        {
            float since = now - _start - Picture.HoldSec; // the arrows stay for their picture
            if (since < 0f) return;
            Settings.Set(ArrowsId, false);
            if (since < 0.5f) return;
            if (_arrowsBefore < 0) _arrowsBefore = OffscreenIndicators.DrawnArrows; // of the time before
            if (since < 2f) return;
            int drawn = OffscreenIndicators.DrawnArrows - _arrowsBefore;
            _host.None("arrows-option-off", drawn, _arrowsBefore, "arrows were drawn after the option was off");
            Settings.Set(ArrowsId, true);
            OffscreenIndicators.DrawnArrows = 0;
            Enter(Phase.ArrowsBack, now);
        }

        // Somebody was out of sight all the time, so it was the option that kept the arrows away.
        private void TickArrowsBack(float now)
        {
            if (OffscreenIndicators.DrawnArrows == 0) { TimedOut("arrows-option-on", now); return; }
            _host.Pass("arrows-option-on", "drawn again");
            GameController.minimap.Activate();
            _mapOn = true;
            if (IsHost) Move(_home + new Vector3(-Away, Away / 6f, 0f));
            OffscreenIndicators.ArrowsOffMap = OffscreenIndicators.ArrowsOnMap = 0;
            Enter(Phase.BesideMap, now);
        }

        // The host has everybody to its east, where no map is, so only the guests' arrows have to give way.
        private void TickBesideMap(float now)
        {
            if (!_mapPictured)
            {
                if (now - _start < LookSec || (!IsHost && OffscreenIndicators.ArrowsOffMap == 0)) { TimedOut("arrow-beside-map", now); return; }
                _mapPictured = true;
                Picture.Take("arrow-beside-map");
                _start = now;
                return;
            }
            if (now - _start < Picture.HoldSec) return;
            _host.None("arrow-beside-map", OffscreenIndicators.ArrowsOnMap, OffscreenIndicators.ArrowsOffMap, "arrows that gave way to the map are still on it",
                IsHost ? "no arrow comes near the map" : null);
            Enter(Phase.Together, now);
        }

        // That an arrow comes is half of it: with everybody in sight again there is none.
        private void TickTogether(float now)
        {
            if (IsHost && !_cameBack)
            {
                // Only after every guest has had time to see it away.
                if (now - _start < ApartSec) return;
                _cameBack = true;
                Move(_home);
                return;
            }
            if (Vector2.Distance(GameController.playerScripts[0].transform.position, _home) > Beside + 1f) { TimedOut("arrows-gone", now, ApartSec + StepTimeoutSec); return; }
            if (_togetherSince < 0f || now - _togetherSince < 1f)
            {
                if (_togetherSince < 0f) _togetherSince = now;
                OffscreenIndicators.DrawnArrows = 0;
                _tagsBefore = OffscreenIndicators.DrawnTags;
                return;
            }
            if (now - _togetherSince < 1f + LookSec / 2f) return;
            // A name drawn means that a friend was in sight and the pictures over the wizards were on.
            _host.None("arrows-gone", OffscreenIndicators.DrawnArrows, OffscreenIndicators.DrawnTags - _tagsBefore, "arrows were drawn beside the names of friends who are all in sight");
            Enter(Phase.Grace, now);
        }
    }
}
#endif
