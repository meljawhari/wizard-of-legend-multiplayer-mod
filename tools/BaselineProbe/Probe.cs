using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Rewired;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.AutoTest;
using WolMultiplayer.Baseline;

namespace WolMultiplayer
{
    // Three names that the linked test files expect. The sandbox reads <GUID>.cfg.
    internal static class PluginInfo { internal const string GUID = "dev.wol.baseline"; }
    internal static class Plugin { internal static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("Baseline"); }
    namespace AutoTest { internal static class SimulatedInput { internal static bool Owns(Rewired.Controller controller) => false; } } // it presses no simulated device

    // Plays the same session with whichever version of the mod lies beside it and writes down what it costs.
    // BepInEx loads plugins in the order of their GUID, so this one is there before the mod.
    [BepInPlugin(PluginInfo.GUID, "WolMultiplayer baseline probe (never for players)", "1.0.0")]
    public sealed class Probe : BaseUnityPlugin
    {
        private const string Room = "PlayerRoom", Floor = "Ice", Arena = "PvPArena", Bell = "Bell", Button = "Skill0";
        private const int FightEnemies = 12, SettleMs = 1500, BadLineSettleMs = 3000;
        private static readonly string[] Kinds = { "Knight", "Rogue", "Archer", "Lancer" };

        private static readonly ScriptedInput Script = new ScriptedInput();
        private static int _ownSlot = -1;
        private readonly Harmony _harmony = new Harmony(PluginInfo.GUID);
        private readonly PhaseMeter _window = new PhaseMeter();
        private readonly List<string> _reached = new List<string>();
        private readonly List<Enemy> _fighters = new List<Enemy>();
        private readonly System.Random _dice = new System.Random(1);
        private ModAccess _mod = null!;
        private bool _host, _ours, _active, _started, _patched, _waitOk;
        private int _instance, _players, _seconds, _controlPort;
        private string _folder = "", _phases = "";
        private double _nextCheck;

        private void Awake()
        {
            // First of all: nothing may touch the player's save. It ends the game if it cannot.
            try { SaveSandbox.Install(Config); }
            catch (Exception e) { Die("sandbox: " + e); return; }
            if (!SaveSandbox.Installed) { Die("no sandbox: Scenario is empty"); return; }
            try
            {
                _host = Config.Bind("AutoTest", "Role", "host", "").Value == "host";
                _ours = Config.Bind("Probe", "Version", "", "").Value == "ours";
                _instance = Config.Bind("Probe", "Instance", 1, "").Value;
                _players = Config.Bind("Probe", "Players", 2, "").Value;
                _seconds = Config.Bind("Probe", "Seconds", 6, "").Value;
                _folder = Config.Bind("Probe", "Folder", "", "").Value;
                _phases = Config.Bind("Probe", "Phases", "", "").Value;
                _controlPort = Config.Bind("Probe", "ControlPort", 0, "").Value;
                Traffic.ListenPort = Config.Bind("Probe", "ListenPort", 0, "").Value;
                Traffic.ConnectPort = Config.Bind("Probe", "ConnectPort", 0, "").Value;
                TestWindow.LeaveMouseAlone(_harmony);
            }
            catch (Exception e) { Die(e.ToString()); }
        }

        // Every plugin is loaded by now and no frame has run yet.
        private void Start()
        {
            try
            {
                Traffic.Patch(_harmony);
                _mod = new ModAccess(_ours, _harmony);
                _started = true;
                Plugin.Log.LogInfo($"[BASELINE] ready version={(_ours ? "ours" : "theirs")} players={_players} steamUntouched={_mod.SteamUntouched}");
                StartCoroutine(Guarded(_host ? Host() : Guest()));
            }
            catch (Exception e) { Die(e.ToString()); }
        }

        private static void Die(string why)
        {
            Plugin.Log.LogError("[BASELINE] stopped: " + why);
            SaveSandbox.FlushLog();
            SaveSandbox.Kill();
        }

        // An error ends the measurement of this session and not the game: the script needs the files.
        private IEnumerator Guarded(IEnumerator steps)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(steps);
            while (stack.Count > 0)
            {
                object? next = null;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    next = stack.Peek().Current;
                }
                catch (Exception e) { Note("problem", e.GetType().Name + " " + e.Message.Replace('\n', ' ')); Plugin.Log.LogError(e); break; }
                if (next is IEnumerator inner) { stack.Push(inner); continue; }
                yield return next;
            }
            if (_host) WritePlan(int.MaxValue, "end", 0, 0);
            Note("done", "");
        }

        // --- Every frame, the same work in both versions -------------------------------

        private void Update()
        {
            if (!_started) return;
            FrameParts.Update();
            double now = Clock.Ms;
            SaveSandbox.Tick();
            Script.Step(now, _active);
            _ownSlot = _mod.OwnSlot;
            if (_window.Open)
            {
                _window.Frame(now);
                if (_host)
                    for (int slot = 1; slot < _players; slot++) _window.Input(now, _mod.Aim(slot), _mod.Pressed(slot, Button));
            }
            KeepEverybodyAlive();
            if (now >= _nextCheck)
            {
                _nextCheck = now + 500;
                if (!_mod.SteamUntouched) { Die("the mod reached Steam"); return; }
                TestWindow.StayInBackground();
            }
            if (!_window.Open) NoteScenes();
            else _window.ProbeTook(Clock.Ms - now);
        }

        private void FixedUpdate() => FrameParts.Step();

        private static IEnumerator EndsOfPictures()
        {
            var end = new WaitForEndOfFrame();
            while (true) { yield return end; FrameParts.PictureEnds(); }
        }

        // Nobody falls and no fighter dies, so every phase keeps the same number of wizards and enemies.
        private void KeepEverybodyAlive()
        {
            var wizards = GameController.playerScripts;
            if (wizards != null)
                foreach (Player p in wizards) if (p != null) Heal(p.health);
            foreach (Enemy e in _fighters) if (e != null) Heal(e.health);
        }

        private static void Heal(Health health)
        {
            if (health == null || health.healthStat == null) return;
            int full = (int)health.healthStat.ModifiedValue, now = health.CurrentHealthValue;
            if (now > 0 && now < full) health.CurrentHealthValue = full;
        }

        // --- Input: the own wizard's real path, with scripted buttons ------------------

        private void PatchInput()
        {
            if (_patched) return;
            _patched = true;
            Type player = typeof(Rewired.Player);
            Type[] one = { typeof(string) };
            Replace(AccessTools.Method(player, "GetButtonDown", one), nameof(ButtonDown));
            Replace(AccessTools.Method(player, "GetButtonUp", one), nameof(ButtonUp));
            Replace(AccessTools.Method(player, "GetButton", one), nameof(ButtonHeld));
            Replace(AccessTools.Method(player, "GetAxis2D", new[] { typeof(string), typeof(string) }), nameof(Move));
            _harmony.Patch(AccessTools.Method(typeof(ChaosInputDevice), "GetAimVector"),
                postfix: new HarmonyMethod(typeof(Probe), nameof(AimIsTheTime)));
        }

        private void Replace(System.Reflection.MethodInfo method, string prefix) =>
            _harmony.Patch(method, prefix: new HarmonyMethod(typeof(Probe), prefix));

        private static bool Mine(Rewired.Player p, string action) => p.id == 0 && action == Button;
        private static bool ButtonDown(Rewired.Player __instance, string __0, ref bool __result) { __result = Mine(__instance, __0) && Script.Down; return false; }
        private static bool ButtonUp(Rewired.Player __instance, string __0, ref bool __result) { __result = Mine(__instance, __0) && Script.Up; return false; }
        private static bool ButtonHeld(Rewired.Player __instance, string __0, ref bool __result) { __result = Mine(__instance, __0) && Script.Held; return false; }

        private static bool Move(Rewired.Player __instance, string __0, ref Vector2 __result)
        {
            __result = __instance.id == 0 && __0 == "MoveHorizontal" ? new Vector2(Script.MoveX, Script.MoveY) : Vector2.zero;
            return false;
        }

        private static void AimIsTheTime(ChaosInputDevice __instance, ref Vector2 __result)
        {
            var wizards = GameController.playerScripts;
            if (wizards == null || _ownSlot < 0 || _ownSlot >= wizards.Length || wizards[_ownSlot] == null) return;
            if (wizards[_ownSlot].inputDevice == __instance) __result = new Vector2(Stamp.Of(Clock.Ms), Stamp.Mark);
        }

        // --- The session ----------------------------------------------------------------

        private IEnumerator Host()
        {
            yield return ToTitle();
            _mod.Host();
            Note("hosting", "");
            yield return Wait("everybody joined", 120, () => _mod.Guests >= _players - 1);
            if (!_waitOk) yield break;

            // As the tests do it: the title's own start, later the join of the first wizard.
            GameController.coopOn = true;
            FindObjectOfType<TitleScreen>().StartGame(false);
            double join = Clock.Ms + 10000;
            yield return Wait("the first wizard", 60, () => Clock.Ms >= join && (GameController.p1Joined || FirstWizard.Join()));
            yield return Everybody(Room, 60);
            if (!_waitOk) yield break;
            NotePictures();

            int number = 0;
            foreach (string name in _phases.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Phase phase = Phase.Parse(name);
                yield return GoTo(phase);
                if (!_waitOk) continue;
                if (phase.BadLine) SetLine(phase);
                double start = Clock.Ms + (phase.BadLine ? BadLineSettleMs : SettleMs), end = start + _seconds * 1000;
                WritePlan(++number, name, start, end);
                yield return Measure(phase, start, end);
                if (phase.BadLine) { SetLine(new Phase()); yield return Pause(1); }
            }
        }

        private IEnumerator Guest()
        {
            yield return ToTitle();
            double again = 0;
            yield return Wait("connected", 120, () =>
            {
                if (_mod.Connected && _mod.OwnSlot > 0) return true;
                if (_mod.State == "Idle" && Clock.Ms >= again) { again = Clock.Ms + 3000; _mod.Join(); }
                return false;
            });
            if (!_waitOk) yield break;

            bool looked = false;
            int last = 0;
            string path = Path.Combine(_folder, "plan.txt");
            while (true)
            {
                yield return Pause(0.1);
                if (!looked && _reached.Contains(Room)) { looked = true; NotePictures(); }
                string[] plan = Read(path).Split(' ');
                if (plan.Length != 5 || plan[4] != "ok") continue;   // not there yet, or half written
                int number = int.Parse(plan[0], CultureInfo.InvariantCulture);
                if (number <= last) continue;
                last = number;
                if (plan[1] == "end") yield break;
                yield return Measure(Phase.Parse(plan[1]), Number(plan[2]), Number(plan[3]));
            }
        }

        // While both are in the first room, where the display is on. The other version has none.
        private void NotePictures() { if (_ours) Note("pictures", _mod.Pictures()); }

        private IEnumerator ToTitle()
        {
            yield return Wait("the title screen", 90, () => SaveSandbox.Ready && FindObjectOfType<TitleScreen>() != null);
            if (SaveSandbox.SeedError != null) throw new InvalidOperationException(SaveSandbox.SeedError);
            PatchInput();
            SetFps(120);
            yield return Pause(2);
        }

        private IEnumerator Measure(Phase phase, double start, double end)
        {
            SetFps(phase.Fps);
            _active = true;
            if (phase.Parts)
            {
                string missing = FrameParts.Begin(_mod.Mod);
                if (missing.Length > 0) Note("unmeasured", missing);
            }
            Coroutine? ends = phase.Parts ? StartCoroutine(EndsOfPictures()) : null;
            var seen = phase.Look ? new OnScreen() : null;
            while (Clock.Ms < start - 500) yield return null;
            int before = Enemies();
            _window.Prepare();
            while (Clock.Ms < start) yield return null;
            _window.Begin();
            if (phase.Parts) FrameParts.Open();
            while (Clock.Ms < end)
            {
                seen?.Look(Clock.Ms);
                yield return null;
            }
            string more = phase.Parts ? FrameParts.Close(_window.Frames) : seen?.Text() ?? "";
            string result = _window.End(_mod.MessageNames) + more;
            if (phase.Parts)
            {
                StopCoroutine(ends);
                FrameParts.End();
            }
            _active = false;
            SetFps(120);
            Write("phase\t" + phase.Name + result + $"\tenemiesBefore={before}\tenemiesAfter={Enemies()}\twizards={Wizards(true)}");
        }

        private static void SetFps(int fps)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = fps;
        }

        // Host only.
        private IEnumerator GoTo(Phase phase)
        {
            _waitOk = true;
            if (phase.Place == "versus")
            {
                if (!_reached.Contains(Arena)) Load(Arena);
                yield return Everybody(Arena, 60);
                if (_waitOk) yield return Everybody(Bell, 45);
            }
            else if (phase.OnFloor)
            {
                if (!_reached.Contains(Floor))
                {
                    Load(Floor);
                    yield return Everybody(Floor, 90);
                    yield return Pause(1);
                }
                if (!_waitOk) yield break;
                if (phase.Place == "floor") yield return FillFloor(phase.Enemies);
                else if (_fighters.Count == 0)
                {
                    if (phase.Enemies > 0) yield return FillFloor(phase.Enemies);
                    yield return StartFight();
                }
            }
        }

        private void Load(string scene)
        {
            _fighters.Clear();
            Note("load", scene);
            GameController.LoadLevel(scene);   // once: the game itself calls it again when it is ready
        }

        // More enemies where the floor already has some, away from the wizards, so that they stay asleep.
        private IEnumerator FillFloor(int wanted)
        {
            var asleep = new List<Enemy>();
            Vector3 us = GameController.playerScripts[0].transform.position;
            foreach (Enemy e in FindObjectsOfType<Enemy>())
                if (Vector2.Distance(e.transform.position, us) > 20f) asleep.Add(e);
            int missing = asleep.Count == 0 ? 0 : wanted - Enemies();
            for (int i = 0; i < missing; i++)
            {
                Enemy beside = asleep[_dice.Next(asleep.Count)];
                if (beside != null)
                {
                    var step = new Vector3((float)_dice.NextDouble() - 0.5f, (float)_dice.NextDouble() - 0.5f, 0f);
                    Enemy.Spawn(Kinds[i % Kinds.Length], beside.transform.position + step, beside.transform.parent, false, false, false, false, false);
                }
                if (i % 4 == 3) yield return null;
            }
            Note("enemies", wanted + " wanted, " + Enemies() + " there");
            yield return Pause(2);
        }

        private IEnumerator StartFight()
        {
            Vector3 us = GameController.playerScripts[0].transform.position;
            Enemy any = FindObjectOfType<Enemy>();
            Transform parent = any != null ? any.transform.parent : Level.levelContainer;
            for (int i = 0; i < FightEnemies; i++)
            {
                float angle = 2f * Mathf.PI * i / FightEnemies;
                _fighters.Add(Enemy.Spawn(Kinds[i % Kinds.Length], us + 5f * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f),
                    parent, false, true, false, true, false));
            }
            yield return Pause(2);
        }

        private static int Enemies() => FindObjectsOfType<Enemy>().Length;

        private static int Wizards(bool alive)
        {
            int count = 0;
            if (GameController.playerScripts != null)
                foreach (Player p in GameController.playerScripts)
                    if (p != null && (!alive || p.health != null && p.health.CurrentHealthValue > 0)) count++;
            return count;
        }

        // --- Files and waiting ----------------------------------------------------------

        // Writes down when this game was first ready in each place; every place is visited once.
        private void NoteScenes()
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene != Room && scene != Floor && scene != Arena) return;
            if (LoadingScreen.loading || Wizards(false) < _players) return;
            if (!_reached.Contains(scene)) { _reached.Add(scene); Note("ready", scene); }
            else if (scene == Arena && !_reached.Contains(Bell))
            {
                var fight = FindObjectOfType<PvpController>();
                if (fight == null || !(bool)AccessTools.Field(typeof(PvpController), "playersReady").GetValue(fight)) return;
                foreach (Player p in GameController.playerScripts) if (p != null && p.health.invulnerable) return;
                _reached.Add(Bell);
                Note("ready", Bell);
            }
        }

        private IEnumerator Everybody(string place, int seconds) => Wait("everybody in " + place, seconds, () =>
        {
            if (!_reached.Contains(place)) return false;
            for (int i = 2; i <= _players; i++) if (!Read(FileOf(i)).Contains("\tready\t" + place + "\n")) return false;
            return true;
        });

        // By the PC's clock: the game stops its own while it loads.
        private static IEnumerator Pause(double seconds)
        {
            double until = Clock.Ms + seconds * 1000;
            while (Clock.Ms < until) yield return null;
        }

        private IEnumerator Wait(string what, int seconds, Func<bool> done)
        {
            _waitOk = false;
            double until = Clock.Ms + seconds * 1000.0;
            while (Clock.Ms < until)
            {
                if (done()) { _waitOk = true; yield break; }
                yield return Pause(0.1);
            }
            Note("problem", "waited in vain for: " + what);
        }

        private void SetLine(Phase phase)
        {
            byte[] text = Encoding.ASCII.GetBytes("set " + phase.LineProfile);
            using (var socket = new UdpClient()) socket.Send(text, text.Length, new IPEndPoint(IPAddress.Loopback, _controlPort));
        }

        private void WritePlan(int number, string name, double start, double end) => File.WriteAllText(Path.Combine(_folder, "plan.txt"),
            string.Format(CultureInfo.InvariantCulture, "{0} {1} {2:0} {3:0} ok", number, name, start, end));

        private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

        private string FileOf(int instance) => Path.Combine(_folder, "i" + instance + ".tsv");

        private void Note(string kind, string text)
        {
            Plugin.Log.LogInfo($"[BASELINE] {kind} {text}");
            Write(kind + "\t" + text);
        }

        // One line: time, kind, the rest.
        private void Write(string line) => File.AppendAllText(FileOf(_instance),
            Clock.Ms.ToString("0", CultureInfo.InvariantCulture) + "\t" + line + "\n");

        private static string Read(string path)
        {
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(file)) return reader.ReadToEnd();
            }
            catch (IOException) { return ""; }
        }
    }
}
