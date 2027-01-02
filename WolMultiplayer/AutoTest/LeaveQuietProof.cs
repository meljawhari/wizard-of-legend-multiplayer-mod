#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Whoever goes to the title screen out of a running game hears nothing of it there any more, and nothing of it goes on. Everybody casts, three sounds that
    // go on are playing (on the own wizard, on a thing of the room, on one that outlives the room), and the way out is the pause menu, as for a player.
    //   leave-quiet-versus-3p   a guest leaves the room of versus (owner, 1 January: the sounds of the match were still heard at the title screen)
    //   leave-quiet-3p          a guest leaves the hub
    //   leave-quiet-host-3p     the host goes to the title screen out of versus and takes everybody along: each of the three listens; the session goes on
    //   leave-quiet-alone       without a session and with the mod's patches out, out of both rooms: what the game itself lets go on
    // Checks of whoever is at the title screen:
    //   loops-before   the moment came: sounds that go on were playing as the way out was chosen
    //   no-old-sound   in no picture of the first 20 s at the title screen did a source of the game's sounds play something
    //   quiet          after 5 s the only thing that plays anywhere is the title's own music
    //   nothing-goes-on  no wizard, enemy or attack is there, the time runs, and without a session no connection, window or thread of it is left
    // What plays and what is there after 1 s and after 5 s is written down in any case (notes at-1s, at-5s).
    [Scenario("leave-quiet-versus-3p", (int)Case.Versus)]
    [Scenario("leave-quiet-3p", (int)Case.Hub)]
    [Scenario("leave-quiet-host-3p", (int)Case.Host)]
    [Scenario("leave-quiet-alone", (int)Case.Alone)]
    internal sealed class LeaveQuietProof : IAutoTestScenario
    {
        private enum Case { Versus, Hub, Host, Alone }

        private const float LimitSec = 120f, DialSec = 5f, PlaySec = 5f, CastEverySec = 0.5f, AskAgainSec = 1f;
        private const float FirstLookSec = 1f, SecondLookSec = 5f, ListenSec = 20f, WindowFromSec = 7f, WindowToSec = 9f, FightSec = 12f;
        private const string TitleScene = "TitleScreen", VersusRoom = "PvP", MusicPlayer = "BgmPlayer";
        private static readonly string[] Loops = { "TornadoLoop", "FireWallLoop", "ElectricField" };

        private static readonly AccessTools.FieldRef<AudioSource[]> Sources = AccessTools.StaticFieldRefAccess<AudioSource[]>(AccessTools.Field(typeof(SoundManager), "audioSources"));

        private readonly IScenarioHost _host;
        private readonly Case _case;
        private readonly StepScript _script;
        private readonly F4HostBootstrapper _join;
        private readonly StageFile _go = new StageFile("leave-quiet-go"), _over = new StageFile("leave-quiet-over");
        private bool _casts, _down, _done;
        private float _nextCast;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public LeaveQuietProof(IScenarioHost host, int arg)
        {
            _host = host;
            _case = (Case)arg;
            _join = new F4HostBootstrapper(host, "first-level", alone: Alone);
            _script = new StepScript(Alone ? PlayAlone() : Play());
            DebugMarkers.Ensure(host.ScenarioName, IsHost ? "host" : "client");
            if (Alone)
            {
                Diagnostics.SyncRecorder.EndFile();
                LayoutWatch.Watching = false; // it looks for things of the mod's own screens
                return;
            }
            InputCapture.SetScriptedProvider(Cast);
            if (IsHost)
            {
                _go.Clear();
                _over.Clear();
            }
        }

        private bool IsHost => _host.IsHostRole;
        private bool Alone => _case == Case.Alone;
        private bool InVersus => _case == Case.Versus || _case == Case.Host;
        private static int Guests => Plugin.AutoTestExpectedClients.Value;
        private static string Scene => SceneManager.GetActiveScene().name;

        private InputState Cast()
        {
            var state = new InputState();
            if (_down)
            {
                _down = false;
                state.ReleasedButtons.Add("Skill0");
            }
            else if (_casts && Time.unscaledTime >= _nextCast)
            {
                _nextCast = Time.unscaledTime + CastEverySec;
                _down = true;
                state.PressedButtons.Add("Skill0");
                state.HeldButtons.Add("Skill0");
            }
            return state;
        }

        public void Tick(float now)
        {
            if (_done) return;
            try { if (!_script.Run(now)) return; }
            catch (StepScript.Failed failed) { _host.Fail("in-time", failed.Message); }
            _done = true;
            _casts = false;
            _host.Finish();
        }

        private static IEnumerator Must(string what, Func<bool> done) => StepScript.Must(LimitSec, what, done);

        private void Judge(string check, bool good, string how)
        {
            if (good) _host.Pass(check, how);
            else _host.Fail(check, how);
        }

        // ---- in a session ----

        private IEnumerator Play()
        {
            yield return Must("the title screen", () => TitleScreenPatch.IsQuiet);
            string room = InVersus ? VersusRoom : ScenarioGates.HubScene;
            if (IsHost)
            {
                NetManager.StartHost();
                yield return Must("the guests", () => F4Mesh.Joined(true, Guests) && LobbyScreen.Current == LobbyScreen.View.Lobby && Plugin.PatchesLeft == 0);
                yield return 1f;
                Judge("started", LobbyScreen.Choose(InVersus ? "Start Versus" : "Start Adventure"), $"{NetManager.PeerSlotCount} guests");
            }
            else
            {
                float next = 0f;
                yield return Must("the session", () =>
                {
                    if (NetManager.State == ConnectionState.Idle && Time.unscaledTime >= next)
                    {
                        next = Time.unscaledTime + DialSec;
                        NetManager.StartClient(Plugin.HostIP.Value);
                    }
                    return F4Mesh.Joined(false, Guests);
                });
            }
            yield return Must(room, () => Scene == room && !LoadingScreen.loading);
            if (IsHost) yield return 10f; // the guests have the room as well before the first wizard comes
            yield return Must("all wizards", AllHere);
            _casts = true;
            yield return PlaySec;
            if (_case == Case.Versus)
            {
                // As the owner's evening: rounds in the arena, and back in the room.
                if (IsHost) GameController.LoadLevel(Arena.Scene);
                yield return Must("the arena", () => Scene == Arena.Scene && !LoadingScreen.loading);
                yield return Must("the round", () => AllHere() && Arena.RoundRunning);
                yield return FightSec;
                if (IsHost) GameController.LoadLevel(room);
                yield return Must("the room again", () => Scene == room && !LoadingScreen.loading);
                if (IsHost) yield return 5f;
                yield return Must("all wizards in the room again", AllHere);
                yield return PlaySec;
            }

            bool leaves = _case == Case.Host ? IsHost : NetManager.OwnSlot == 1;
            bool listens = leaves || _case == Case.Host;
            if (listens) BeginLoops(OwnWizard());
            if (_case == Case.Host)
            {
                // All have begun theirs before the host takes them along.
                if (IsHost) yield return 1f;
            }
            if (leaves) yield return LeaveByTheMenu();
            if (listens)
            {
                yield return Listen("", _case == Case.Host);
                if (leaves) _over.Write("over");
            }
            yield return Must("the one who left has listened", () => _over.Read() != "");
            if (!listens) Judge("plays-on", Scene == room && NetManager.IsConnected, $"in {Scene}, connected: {NetManager.IsConnected}");
            yield return 1f;
        }

        private bool AllHere()
        {
            if (IsHost && !_join.PumpRejoin(Time.unscaledTime)) return false;
            var wizards = GameController.playerScripts;
            if (wizards == null) return false;
            for (int slot = 0; slot <= Guests; slot++)
                if (slot >= wizards.Length || wizards[slot] == null || wizards[slot].fsm == null) return false;
            return true;
        }

        private static Player? OwnWizard() => GameController.playerScripts?[NetManager.IsConnected && !NetManager.IsHost ? NetManager.OwnSlot : 0];

        // ---- without the mod ----

        private IEnumerator PlayAlone()
        {
            yield return Must("the title screen", () => AloneScript.AtTitle && Rewired.ReInput.isReady);
            int out_ = ModPatches.TakeOut();
            Pump.KeepOnly(AloneSheet.StagesOfAScript);
            Judge("patches-out", out_ > 0 && !ModPatches.Methods().Any(), $"{out_} methods without the mod's patches");
            GameController.LoadLevel(TitleScene); // the one that is up was made with them
            yield return 1f;
            foreach (bool versus in new[] { true, false })
            {
                yield return Must("the title screen", () => AloneScript.AtTitle);
                GameController.coopOn = false;
                SceneThings.One<TitleScreen>().StartGame(loadPvP: versus);
                string room = versus ? VersusRoom : ScenarioGates.HubScene;
                yield return Must(room, () => Scene == room && !LoadingScreen.loading);
                yield return Must("the wizard", () => _join.PumpRejoin(Time.unscaledTime) && OwnWizard() != null && OwnWizard()!.fsm != null);
                yield return PlaySec;
                BeginLoops(OwnWizard());
                yield return LeaveByTheMenu();
                yield return Listen(versus ? "-versus" : "-hub", false);
            }
        }

        // ---- the way out ----

        private readonly List<AudioSource> _loops = new List<AudioSource>();
        private int _loopsBefore;
        private float _chosenAt;

        private void BeginLoops(Player? own)
        {
            var hangsOn = new[] { own != null ? own.transform : null, SceneThings.One<Npc>() is Npc person ? person.transform : null, GameController.cameraController.transform };
            _loops.Clear();
            for (int i = 0; i < Loops.Length; i++)
            {
                // One that is too far away to be heard does not begin: then it hangs on the camera too.
                var source = hangsOn[i] == null ? null : SoundManager.PlayIfNotPlaying(Loops[i], null, hangsOn[i], false, 1f, -1f);
                if (source == null) source = SoundManager.PlayIfNotPlaying(Loops[i], null, hangsOn[2], false, 1f, -1f);
                if (source != null) _loops.Add(source);
            }
        }

        private void CountLoops()
        {
            _loopsBefore = _loops.Count(one => one != null && one.isPlaying && one.loop);
            _chosenAt = Time.unscaledTime;
        }

        private IEnumerator LeaveByTheMenu()
        {
            var menu = new PauseMenuChoice("pauseMenu-titleScreen");
            yield return Must("the question of the pause menu", () =>
            {
                // While the menu is open the game itself holds its sounds.
                if (!GameUI.pauseMenu.paused) CountLoops();
                return menu.Asked(Time.unscaledTime);
            });
            _host.Note("leaves", $"{Scene}: {string.Join("; ", Playing().ToArray())}");
            float next = 0f;
            _chosenAt = Time.unscaledTime;
            yield return Must("the way to the title screen", () =>
            {
                if (GameController.queuedLevelName != string.Empty || Scene == TitleScene) return true;
                if (Time.unscaledTime < next) return false;
                next = Time.unscaledTime + AskAgainSec;
                PauseMenuChoice.Confirm();
                return false;
            });
        }

        // ---- at the title screen ----

        private static List<string> Playing() => SceneThings.All<AudioSource>().Where(one => one.isPlaying)
            .Select(one => $"{(one.clip != null ? one.clip.name : "?")} on {one.gameObject.name}{(one.loop ? ", goes on" : "")}, {one.volume:F2}").OrderBy(one => one, StringComparer.Ordinal).ToList();

        private static List<string> OfTheSources() => Sources().Where(one => one != null && one.isPlaying).Select(one => one.clip != null ? one.clip.name : "?").ToList();

        private static List<string> Living()
        {
            var there = SceneThings.All<Player>().Select(one => "wizard " + one.name).ToList();
            there.AddRange(SceneThings.All<Enemy>().Select(one => "enemy " + one.name));
            there.AddRange(SceneThings.All<Attack>().Select(one => $"attack {one.name} of {one.transform.root.name}"));
            there.AddRange(SceneThings.All<Projectile>().Select(one => $"shot {one.name} of {one.transform.root.name}"));
            return there;
        }

        private IEnumerator Listen(string leg, bool sessionGoesOn)
        {
            // By the scene, not by its loading screen: the game silences its sources as the scene comes, before the next frame begins.
            string last = "", began = "";
            var before = new HashSet<string>(OfTheSources());
            yield return Must("the title screen", () =>
            {
                if (Scene == TitleScene) return true;
                if (_case == Case.Host && !IsHost && GameController.queuedLevelName == string.Empty) CountLoops(); // no menu of its own: until the host's way out reaches it
                var now = OfTheSources();
                last = string.Join(", ", now.ToArray());
                foreach (string one in now) if (before.Add(one)) began += " " + one;
                return false;
            });
            _casts = false;
            float from = Time.unscaledTime;
            // The engine loads in one go and the sounds play on meanwhile: what played in the last picture was heard until the title came.
            _host.Note("way-out" + leg, $"{from - _chosenAt:F2} s from the choice to the title screen, {Time.unscaledDeltaTime:F2} s of it the last picture; heard until then: {last}; begun on the way:{began}");
            var heard = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int pictures = 0, looks = 0, window = 0;
            while (Time.unscaledTime - from < ListenSec || looks < 2)
            {
                pictures++;
                foreach (var source in Sources())
                {
                    if (source == null || !source.isPlaying) continue;
                    string name = source.clip != null ? source.clip.name : "?";
                    heard.TryGetValue(name, out int count);
                    if (count == 0) _host.Note("heard" + leg, $"{name}{(source.loop ? ", goes on" : "")}, {Time.unscaledTime - from:F2} s after the title screen came");
                    heard[name] = count + 1;
                }
                float since = Time.unscaledTime - from;
                if (looks == 0 && since >= FirstLookSec || looks == 1 && since >= SecondLookSec)
                {
                    looks++;
                    var plays = Playing();
                    var living = Living();
                    _host.Note($"at-{since:F0}s{leg}", $"plays: {string.Join("; ", plays.ToArray())} | there: {string.Join("; ", living.Take(12).ToArray())} ({living.Count}) | time {Time.timeScale} {Time.fixedDeltaTime}, paused {TimeScaleController.paused}");
                    if (looks == 2)
                    {
                        var old = plays.Where(one => !one.StartsWith(TitleScene) || !one.Contains(" on " + MusicPlayer)).ToList();
                        Judge("quiet" + leg, old.Count == 0 && plays.Count > 0, plays.Count == 0 ? "not even the title's music plays: this proves nothing" : string.Join("; ", plays.ToArray()));
                        Judge("nothing-goes-on" + leg, living.Count == 0 && Mathf.Approximately(Time.timeScale, 1f) && !TimeScaleController.paused && (Alone || SessionIsOver(sessionGoesOn)),
                            $"{living.Count} things of the old room, time {Time.timeScale}, {NetManager.State}, threads {NetThread.Alive}, window {LobbyScreen.Current}");
                    }
                }
                if (!Alone && !sessionGoesOn && (window == 0 && since >= WindowFromSec || window == 1 && since >= WindowToSec))
                    AccessTools.Method(typeof(TitleScreenPatch), window++ == 0 ? "OpenNetPanel" : "CloseNetPanel").Invoke(null, window == 1 ? new object[] { SceneThings.One<TitleScreen>() } : new object[] { SceneThings.One<TitleScreen>(), true });
                yield return null;
            }
            Judge("loops-before" + leg, _loopsBefore >= 2, _loopsBefore >= 2 ? $"{_loopsBefore} sounds went on as the way out was chosen" : $"only {_loopsBefore}: this proves nothing");
            _host.None("no-old-sound" + leg, heard.Count, pictures, "pictures: sounds of the game's sources at the title screen" + (heard.Count == 0 ? "" : ": " + string.Join(", ", heard.Select(one => $"{one.Key} ({one.Value} pictures)").ToArray())));
        }

        private static bool SessionIsOver(bool goesOn) => goesOn ? NetManager.IsConnected
            : NetManager.State == ConnectionState.Idle && !NetManager.SessionActive && NetThread.Alive == "none" && LobbyScreen.Current == LobbyScreen.View.None && !ReconnectFlow.Active;
    }
}
#endif
