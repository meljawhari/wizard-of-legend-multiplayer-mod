#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // scene-skip   the host goes from a run to the title screen and into versus, while the guest's game stands still. The guest
    //              hears of both scenes at once, and only the newest one waits for it.
    //   both-at-once           nothing else is tested otherwise: both came in while it stood still
    //   over-the-title         it loaded the title screen and then versus, nothing else
    //   wizard-is-new          its wizard of the run is gone
    //   loadout-is-back        the arcana and the outfit that it got in the run are gone, and those from before are there
    //   run-is-forgotten       what the game keeps of the run is not that of the old one
    //   everybody-in-versus    both wizards stand in the room of versus, on both screens
    //   save-as-before-the-run they go on into the arena, and as it leaves the room the game writes what the wizard has into the save.
    //                          On the guest's disk are the arcana, outfit and relic from before the run
    // SaveLedger does not see this: to it the stored loadout may always change, and it reads the memory, not the file.
    //
    // Without the fix: in PluginPump.cs, SceneRelay:   if (!_overTitle && NetManager.PendingNewStart   ->   if (false && NetManager.PendingNewStart
    // Expected then: both-at-once and everybody-in-versus pass, the others fail.
    [Scenario("scene-skip")]
    internal sealed class SceneSkipProof : SweepSession, IAutoTestScenario
    {
        private const string Run = "IceBossLevel", Title = "TitleScreen", Lobby = "PvP";
        private const int Versus2 = 2; // its line in the title menu
        // It stands still until both scenes have come in, however long the host's title screen takes. Meanwhile it sends the pings
        // that the game sends twice a second, or a silence of 5 s would end the connection. Invariants reports less than 15 pictures
        // a second within 10 s, so not much longer than this.
        private const int StandStillMs = 7000, PingEveryMs = 500;
        private const float LimitSec = 20f, ArriveSec = 60f;

        private readonly F4HostBootstrapper _join;
        private readonly List<string> _loaded = new List<string>();
        private Player? _old;
        private PlayerRunData? _oldRun;
        private int _heard;
        private bool _bothAtOnce, _arrived;
        private string _said = "", _savedSaid = "";
        private string _outfit = "", _basic = "", _saved = ""; // the guest's, before the run gave it others
        private System.DateTime _writtenAt;

        public SceneSkipProof(IScenarioHost test) : base(test, false)
        {
            _join = new F4HostBootstrapper(test, "host-joins-versus");
            SceneManager.sceneLoaded += (scene, mode) => _loaded.Add(scene.name);
        }

        protected override IEnumerator Play()
        {
            yield return Load(Run);
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            yield return Wait(1f); // its new arcana is on its way
            Order("stand-still");
            yield return Until("guest-stands-still", LimitSec, () => GuestSays() == "still");
            GameController.LoadLevel(Title);
            yield return Until("host-at-the-title", LimitSec, () => SceneManager.GetActiveScene().name == Title
                && GameController.queuedLevelName == string.Empty && SceneThings.One<TitleScreen>() != null);
            var title = SceneThings.One<TitleScreen>();
            title.currentState = TitleScreen.TitleScreenState.Menu;
            title.currentMenuIndex = Versus2;
            title.ConfirmMenuOption();
            float limit = Time.unscaledTime + ArriveSec;
            yield return Until("in-versus", ArriveSec + 5f, () =>
            {
                _join.PumpRejoin(Time.unscaledTime);
                return (_arrived = EverybodyIn(Lobby)) || Time.unscaledTime > limit;
            });
            yield return Wait(1f);
            Order("look");
            yield return Until("guest-has-looked", LimitSec, () => GuestSays() != "");
            _said = GuestSays();
            if (!_arrived) yield break;
            yield return Load(Arena.Scene);
            Order("saved");
            yield return Until("guest-has-read-its-save", LimitSec, () => GuestSays() != "");
            _savedSaid = GuestSays();
        }

        // Outfit, arcana, signature and relic of the stored loadout, as they are on the disk.
        private static string OnDisk() => SaveSandbox.ReloadFromDisk().Split(' ').First(part => part.StartsWith("p0="), "p0 in the save").Substring(3).Replace('|', '/');

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole || !isNew) return;
            switch (order[1])
            {
                case "arm":
                    _old = Own;
                    RunData.prdDict.TryGetValue(InputCapture.LocalSlot, out _oldRun);
                    GameDataManager.Save(true, true);
                    _saved = OnDisk();
                    _outfit = Own.outfitID;
                    _basic = Basic();
                    string worn = _outfit == "Vigor" ? "Grit" : "Vigor";
                    Outfit.UnlockOutfit(worn, true); // in the sandbox save only
                    bool wears = Own.EquipOutfit(worn) && Own.outfitID == worn;
                    string found = _basic == "WindSlashBasic" ? "ShockTouchBasic" : "WindSlashBasic";
                    _old!.AssignSkillSlot(0, found, false, false);
                    Answer(order, wears && Basic() == found && _oldRun != null ? "ready" : $"has {Own.outfitID} {Basic()}, run known: {_oldRun != null}");
                    break;
                case "stand-still":
                    _heard = NetManager.DebugRoomTransitionArrivals;
                    _loaded.Clear();
                    Answer(order, "still");
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    for (long pinged = 0; NetManager.DebugRoomTransitionArrivals - _heard < 2 && clock.ElapsedMilliseconds < StandStillMs; LaneLink.Nap(20))
                    {
                        if (clock.ElapsedMilliseconds - pinged < PingEveryMs) continue;
                        pinged = clock.ElapsedMilliseconds;
                        NetManager.SendPing();
                    }
                    Diagnostics.SyncRecorder.StandsStill((int)clock.ElapsedMilliseconds);
                    _heard = NetManager.DebugRoomTransitionArrivals - _heard;
                    _bothAtOnce = _heard == 2 && NetManager.PendingSceneName == Lobby;
                    Test.Note("stood-still", $"{clock.ElapsedMilliseconds} ms, {_heard} scenes came in, waiting: {NetManager.PendingSceneName}");
                    break;
                case "look":
                    RunData.prdDict.TryGetValue(InputCapture.LocalSlot, out PlayerRunData run);
                    _writtenAt = File.GetLastWriteTimeUtc(SaveSandbox.FileOnDisk);
                    Answer(order, string.Join(";", new[]
                    {
                        Found(_bothAtOnce, $"{_heard} scenes came in"),
                        Found(string.Join(" ", _loaded.ToArray()) == Title + " " + Lobby, "loaded " + string.Join(" ", _loaded.ToArray())),
                        Found(_old == null && Own != null, _old == null ? "none" : "the old one"),
                        Found(Own != null && Own.outfitID == _outfit && Basic() == _basic,
                            $"{(Own != null ? Own.outfitID + " " + Basic() : "none")}, before the run {_outfit} {_basic}"),
                        Found(run == null || !ReferenceEquals(run, _oldRun), run == null ? "nothing kept" : "of wizard " + InputCapture.LocalSlot),
                    }));
                    break;
                case "saved":
                    string disk = OnDisk();
                    bool written = GameController.prevLevelName == Lobby && File.GetLastWriteTimeUtc(SaveSandbox.FileOnDisk) > _writtenAt;
                    Answer(order, Found(written && disk == _saved, $"{disk}, before the run {_saved}{(written ? "" : ", and nothing was written on leaving versus")}"));
                    break;
            }
        }

        private static string Basic() => Own!.assignedSkills[0]?.skillID ?? "";
        private static string Found(bool good, string what) => (good ? "+" : "-") + what;

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            string[] checks = { "both-at-once", "over-the-title", "wizard-is-new", "loadout-is-back", "run-is-forgotten" };
            string[] said = _said.Split(';');
            for (int i = 0; i < checks.Length; i++) Tell(checks[i], i < said.Length && said[i].StartsWith("+"), i < said.Length ? said[i] : "no answer");
            Tell("everybody-in-versus", _arrived, _arrived ? "both" : $"not within {ArriveSec:F0} s");
            Tell("save-as-before-the-run", _savedSaid.StartsWith("+"), _savedSaid == "" ? "no answer" : _savedSaid);
        }

        private void Tell(string check, bool good, string what)
        {
            if (good) Test.Pass(check, what);
            else Test.Fail(check, what);
        }
    }
}
#endif
