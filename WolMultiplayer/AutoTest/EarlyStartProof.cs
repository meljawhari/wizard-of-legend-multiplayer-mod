#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // lobby-early-start, lobby-early-start-versus: friends in a hurry. The guest has all its patches and dials as the host, which has just begun to host, has 1600 parts left (StartTogether.CallsAt), and the host
    // chooses Start in the moment in which the guest is in. Most of the host's patches are left then, and go in behind the loading screen.
    //   patches-behind-loading   host: many were left as it started, none as the first level was there (its things come to be only after that)
    //   as-patched-as-the-guest  guest, which had time for its own: every method of the game that it has patched the host has too, looked at in that first level
    //   first-level, floor       both wizards on both screens, in the first level (the hub, in versus its lobby) and on the first floor or in the arena; on a floor the same rooms
    //   friend-casts             each sees the other's wizard cast there
    //   code-search              (co-op, host) CodeSearch finds the same methods by name as taking all of them apart, and what each way took
    // The screens are compared as in every run.
    [Scenario("lobby-early-start")]
    [Scenario("lobby-early-start-versus", 1)]
    internal sealed class EarlyStartProof : IAutoTestScenario
    {
        private const float LimitSec = 120f, DialSec = 5f, SpawnSec = 10f, CastSec = 6f, SettleSec = 3f;
        private const int LeastLeft = 300; // of about 1900 parts
        private const int PieceMs = 30;
        private const string Floor = "Ice";

        private readonly IScenarioHost _host;
        private readonly bool _versus;
        private readonly StepScript _script;
        private readonly F4HostBootstrapper _join;
        private readonly StageFile _here = new StageFile("early-here"), _come = new StageFile("early-come"), _patched = new StageFile("early-patched"),
                                   _floor = new StageFile("early-floor"), _seen = new StageFile("early-seen");
        private int _leftInFirstLevel = -1;
        private bool _done;
        private float _castFrom = -1f;
        private readonly ScenarioTimeline _taps = new ScenarioTimeline().Tap(0.5f, "Skill0").Tap(1.5f, "Skill0").Tap(2.5f, "Skill0").Tap(3.5f, "Skill0");

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public EarlyStartProof(IScenarioHost host, int arg)
        {
            _host = host;
            _versus = arg == 1;
            _join = new F4HostBootstrapper(host, "hub");
            _script = new StepScript(Play());
            DebugMarkers.Ensure(host.ScenarioName, IsHost ? "host" : "client");
            InputCapture.SetScriptedProvider(() => _taps.Poll(_castFrom >= 0f ? Time.unscaledTime - _castFrom : -1f));
            SceneManager.sceneLoaded += SceneIsThere;
            if (IsHost) foreach (var file in new[] { _here, _come, _patched, _floor, _seen }) file.Clear();
        }

        private bool IsHost => _host.IsHostRole;

        // The engine says it once the things of the scene have come to be, before the next frame begins.
        private void SceneIsThere(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == FirstLevel && _leftInFirstLevel < 0) _leftInFirstLevel = Plugin.PatchesLeft < 0 ? int.MaxValue : Plugin.PatchesLeft;
        }

        public void Tick(float now)
        {
            if (_done) return;
            FirstPictures.Note(_host);
            try { if (!_script.Run(now)) return; }
            catch (StepScript.Failed failed) { _host.Fail("in-time", failed.Message); }
            _done = true;
            SceneManager.sceneLoaded -= SceneIsThere;
            _host.Finish();
        }

        private static IEnumerator Must(string what, Func<bool> done) => StepScript.Must(LimitSec, what, done);

        private void Judge(string check, bool good, string how)
        {
            if (good) _host.Pass(check, how);
            else _host.Fail(check, how);
        }

        private IEnumerator Play()
        {
            yield return Must("the title screen", () => TitleScreenPatch.IsQuiet);
            if (IsHost)
            {
                yield return Must("a guest that is ready to dial", () => _here.Read() != "");
                NetManager.StartHost();
                yield return Must($"{StartTogether.CallsAt} patches left", () => StartTogether.MayCall);
                _come.Write("come");
                yield return Must("a guest in the lobby", () => NetManager.IsConnected && LobbyScreen.Current == LobbyScreen.View.Lobby);
                int left = Plugin.PatchesLeft < 0 ? int.MaxValue : Plugin.PatchesLeft;
                Judge("started", LobbyScreen.Choose(_versus ? "Start Versus" : "Start Adventure"), $"{left} patches left");
                yield return Must("the first level", InHub);
                Judge("patches-behind-loading", left >= LeastLeft && _leftInFirstLevel == 0 && Plugin.PatchedWhere == "behind the loading screen",
                    $"{left} left at the start (at least {LeastLeft} wanted), {_leftInFirstLevel} as the first level was there, the last ones {Plugin.PatchedWhere}, " +
                    $"longest frame {Plugin.LongestPatchFrameMs:F0} ms, {Plugin.LongestPatchWorkMs:F0} of work");
                _patched.Write(string.Join("\n", Patched().ToArray()));
            }
            else
            {
                while (Plugin.PatchesLeft != 0) { LobbyProof.Typing(true); yield return null; }
                LobbyProof.Typing(false);
                _here.Write("here");
                yield return Must("a host", () => _come.Read() != "");
                float next = 0f;
                yield return Must("the session", () =>
                {
                    if (NetManager.State == ConnectionState.Idle && Time.unscaledTime >= next)
                    {
                        next = Time.unscaledTime + DialSec;
                        NetManager.StartClient(Plugin.HostIP.Value);
                    }
                    return NetManager.IsConnected;
                });
                yield return Must("the first level", InHub);
                yield return Must("the host's patches", () => _patched.Read() != "");
                var hosts = new HashSet<string>(_patched.Read().Split('\n').Select(line => line.Trim()));
                var own = Patched();
                var missing = own.Where(name => !hosts.Contains(name)).ToArray();
                Judge("as-patched-as-the-guest", own.Count > 500 && missing.Length == 0, $"{own.Count} methods here, {hosts.Count} there, missing there: {string.Join(", ", missing.Take(8).ToArray())}");
            }
            yield return SpawnSec;
            yield return Must("both wizards in the first level", BothHere);
            _host.Pass("first-level", $"both wizards in {SceneManager.GetActiveScene().name}");
            if (IsHost && !_versus) yield return CompareSearches();
            yield return SettleSec;

            string scene = _versus ? Arena.Scene : Floor;
            if (IsHost)
            {
                yield return Must("the guest's look at the hub", () => _seen.Read() == "hub");
                GameController.LoadLevel(scene);
            }
            else _seen.Write("hub");
            yield return Must(scene, () => SceneManager.GetActiveScene().name == scene && !LoadingScreen.loading);
            yield return Must("both wizards in " + scene, BothHere);
            yield return SettleSec;
            if (_versus) _host.Pass("floor", "both wizards in the arena");
            else if (IsHost) { _floor.Write(JoinStateProof.LayoutHash()); _host.Pass("floor", _floor.Read()); }
            else
            {
                yield return Must("the host's rooms", () => _floor.Read() != "");
                Judge("floor", _floor.Read() == JoinStateProof.LayoutHash(), $"rooms {JoinStateProof.LayoutHash()}, the host's {_floor.Read()}");
            }

            if (_versus) yield return Must("the round", () => Arena.RoundRunning);
            _castFrom = Time.unscaledTime;
            int friend = IsHost ? 1 : 0, casts = 0;
            string last = "";
            while (Time.unscaledTime - _castFrom < CastSec)
            {
                var wizard = GameController.playerScripts[friend];
                string state = wizard != null && wizard.fsm != null ? wizard.fsm.currentStateName ?? "" : "";
                string basic = wizard != null && wizard.assignedSkills != null && wizard.assignedSkills[0] != null ? wizard.assignedSkills[0].skillID : "?";
                if (state != last && state == basic) casts++;
                last = state;
                yield return null;
            }
            Judge("friend-casts", casts > 0, $"{casts} casts of the friend's basic arcana seen, 4 pressed there");
        }

        private string FirstLevel => _versus ? "PvP" : ScenarioGates.HubScene;
        private bool InHub() => SceneManager.GetActiveScene().name == FirstLevel && !LoadingScreen.loading;

        private bool BothHere()
        {
            if (IsHost && !_join.PumpRejoin(Time.unscaledTime)) return false;
            var wizards = GameController.playerScripts;
            return wizards != null && wizards.Length > 1 && wizards[0] != null && wizards[1] != null && wizards[0].fsm != null && wizards[1].fsm != null;
        }

        // The game's methods only: what a test or the recorder patches in the mod itself can differ.
        private static List<string> Patched() => Harmony.GetAllPatchedMethods().Where(m => m.DeclaringType != null && m.DeclaringType.Assembly == typeof(Player).Assembly)
            .Select(m => $"{m.DeclaringType.FullName}.{m.Name}({string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name).ToArray())})").Distinct().OrderBy(name => name, StringComparer.Ordinal).ToList();

        // Both ways over the same methods, a piece in each frame.
        private IEnumerator CompareSearches()
        {
            yield return Compare("WallReach", WallReach.ToSearch().ToList(), WallReach.FreshSearch(), WallReach.Count);
            yield return Compare("PoolUses", PoolUses.ToSearch().ToList(), PoolUses.FreshSearch(), PoolUses.Count);
        }

        private IEnumerator Compare(string who, List<MethodInfo> methods, CodeSearch search, Func<IEnumerable<CodeInstruction>, int> count)
        {
            var before = new List<string>();
            var now = new List<string>();
            Stopwatch apart = new Stopwatch(), read = new Stopwatch(), piece = Stopwatch.StartNew();
            foreach (var method in methods)
            {
                string name = $"{method.DeclaringType.FullName}.{method.Name}";
                apart.Start();
                int old = count(PatchProcessor.GetOriginalInstructions(method));
                apart.Stop();
                read.Start();
                var code = search.Open(method);
                int here = code == null ? 0 : count(code);
                read.Stop();
                if (old > 0) before.Add($"{name}*{old}");
                if (here > 0) now.Add($"{name}*{here}");
                if (piece.ElapsedMilliseconds < PieceMs) continue;
                yield return null;
                piece = Stopwatch.StartNew();
            }
            foreach (string name in before) Plugin.Log.LogInfo($"[AUTOTEST] note {who} finds {name}");
            var differ = before.Except(now).Concat(now.Except(before)).ToArray();
            Judge("code-search-" + who, before.Count > 0 && differ.Length == 0,
                $"{methods.Count} methods, {before.Count} call it; differ: \"{string.Join(", ", differ.Take(8).ToArray())}\"; all taken apart {apart.ElapsedMilliseconds} ms, " +
                $"bytes first {read.ElapsedMilliseconds} ms with {search.Opened} taken apart, {search.Unread} unread");
        }
    }
}
#endif
