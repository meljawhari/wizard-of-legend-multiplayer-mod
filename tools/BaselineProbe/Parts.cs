using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.Baseline
{
    // Where the time of a picture goes, in the phases "-parts". Both versions are measured by the same marks. The methods below are inclusive: what one of them
    // calls counts in both. Of the patches of the mod everything is in it that runs inside these methods. Patched for such a phase only, and taken out again.
    internal static class FrameParts
    {
        // What begins at a mark lasts until the next one.
        private const string Waits = "screen", Steps = "physics", Updates = "update", Pump = "mod-step", Late = "late-update", Draws = "drawing";

        private const string EntityUpdate = "Entity.Update";

        private static readonly Tally Parts = new Tally(), Methods = new Tally(), Stages = new Tally();
        private static readonly Dictionary<MethodBase, string> Names = new Dictionary<MethodBase, string>();
        private static readonly List<KeyValuePair<object, Action>> Wrapped = new List<KeyValuePair<object, Action>>();
        private static FieldInfo? _run;
        private static Harmony? _harmony;
        private static string? _now;
        private static long _since;
        private static bool _on;

        // The name of a method, and the things of the game whose time it is.
        private static IEnumerable<KeyValuePair<string, MethodBase>> Watched(Assembly mod)
        {
            KeyValuePair<string, MethodBase> Of(string name, MethodBase method) => new KeyValuePair<string, MethodBase>(name, method);
            foreach (var one in new[]
            {
                new { Type = typeof(Entity), Name = "Update" }, new { Type = typeof(Enemy), Name = "FixedUpdate" }, new { Type = typeof(Player), Name = "Update" },
                new { Type = typeof(Player), Name = "FixedUpdate" }, new { Type = typeof(FSM), Name = "ChangeState" }, new { Type = typeof(Health), Name = "TakeDamage" },
                new { Type = typeof(Attack), Name = "ExecuteAttack" }, new { Type = typeof(Projectile), Name = "FixedUpdate" }, new { Type = typeof(SoundManager), Name = "PlayAudio" },
                new { Type = typeof(SoundManager), Name = "PlayAudioWithDistance" }, new { Type = typeof(SoundManager), Name = "PlayWithDistAndSPR" },
                new { Type = typeof(ParticleEffect), Name = "Play" }, new { Type = typeof(ParticleEffect), Name = "Emit" }, new { Type = typeof(GameUI), Name = "Update" },
                new { Type = typeof(OverheadNumberPool), Name = "LateUpdate" }, new { Type = typeof(CameraController), Name = "Update" }
            })
                foreach (var method in AccessTools.GetDeclaredMethods(one.Type))
                    if (method.Name == one.Name && !method.IsAbstract && !method.ContainsGenericParameters) yield return Of(one.Type.Name + "." + one.Name, method);
            foreach (var type in AccessTools.GetTypesFromAssembly(mod))
            {
                var gui = AccessTools.DeclaredMethod(type, "OnGUI");
                if (gui != null) yield return Of("mod:" + type.Name + ".OnGUI", gui);
            }
        }

        // Some seconds before the phase: putting patches in takes time.
        internal static string Begin(Assembly mod)
        {
            string missing = "";
            _harmony = new Harmony("dev.wol.baseline.parts");
            HarmonyMethod Own(string name, int priority) => new HarmonyMethod(typeof(FrameParts), name) { priority = priority };
            foreach (var one in Watched(mod))
            {
                Names[one.Value] = one.Key;
                try { _harmony.Patch(one.Value, prefix: Own(nameof(Begins), Priority.First), finalizer: Own(one.Key == EntityUpdate ? nameof(EntityEnds) : nameof(Ends), Priority.Last)); }
                catch (Exception e) { missing += " " + one.Key + " (" + e.GetType().Name + ")"; }
            }
            WrapStages(mod);
            Camera.onPreCull += Draw;
            return missing;
        }

        internal static void Open()
        {
            Parts.Clear(); Methods.Clear(); Stages.Clear();
            _now = null;
            _on = true;
        }

        internal static string Close(int pictures)
        {
            _on = false;
            double perMs = Stopwatch.Frequency / 1000.0;
            return "\tparts=" + Parts.Text(pictures, perMs, 10) + "\tmethods=" + Methods.Text(pictures, perMs, 30) + "\tstages=" + Stages.Text(pictures, perMs, 12);
        }

        internal static void End()
        {
            Camera.onPreCull -= Draw;
            foreach (var one in Wrapped) _run!.SetValue(one.Key, one.Value);
            Wrapped.Clear();
            foreach (var method in Names.Keys) _harmony!.Unpatch(method, HarmonyPatchType.All, _harmony.Id);
            Names.Clear();
        }

        // Only our version has stages.
        private static void WrapStages(Assembly mod)
        {
            var pump = mod.GetType("WolMultiplayer.Pump");
            if (pump == null || !(AccessTools.Field(pump, "_stages")?.GetValue(null) is IEnumerable stages)) return;
            foreach (object stage in stages)
            {
                _run ??= AccessTools.Field(stage.GetType(), "Run");
                string name = ((string)AccessTools.Field(stage.GetType(), "Name").GetValue(stage)).Replace(':', ' ').Replace(',', ' ');
                var run = (Action)_run.GetValue(stage);
                Wrapped.Add(new KeyValuePair<object, Action>(stage, run));
                _run.SetValue(stage, (Action)(() =>
                {
                    long from = Stopwatch.GetTimestamp();
                    try { run(); }
                    finally { if (_on) Stages.Add(name, Stopwatch.GetTimestamp() - from); }
                }));
            }
        }

        private static void Begins(out long __state) => __state = Stopwatch.GetTimestamp();

        // Without the instance: some of them are static.
        private static void Ends(MethodBase __originalMethod, long __state)
        {
            if (_on && Names.TryGetValue(__originalMethod, out string name)) Methods.Add(name, Stopwatch.GetTimestamp() - __state);
        }

        private static void EntityEnds(Entity __instance, long __state)
        {
            if (_on) Methods.Add(__instance is Enemy ? "Enemy.Update" : __instance is Player ? "Player's Entity.Update" : "Helper.Update", Stopwatch.GetTimestamp() - __state);
        }

        // --- The marks of a picture ---

        internal static void Step() { if (_now == Waits) Mark(Steps); }
        internal static void Update() => Mark(Updates);
        internal static void PumpStarts() => Mark(Pump);
        internal static void PumpEnds() => Mark(Late);
        private static void Draw(Camera camera) { if (_now != Draws) Mark(Draws); }
        internal static void PictureEnds() => Mark(Waits);

        private static void Mark(string next)
        {
            if (!_on) return;
            long now = Stopwatch.GetTimestamp();
            if (_now != null) Parts.Add(_now, now - _since);
            _now = next;
            _since = now;
        }
    }

    // What is there to be seen and heard, in the phases "-look": a version that shows less is faster by that. Looked for four times a second.
    internal sealed class OnScreen
    {
        private const double EveryMs = 250;
        private readonly Dictionary<string, double> _sums = new Dictionary<string, double>();
        private int _looks;
        private double _next;

        internal void Look(double now)
        {
            if (now < _next) return;
            _next = now + EveryMs;
            _looks++;
            var sounds = UnityEngine.Object.FindObjectsOfType<AudioSource>();
            Add("sounds", sounds.Count(s => s.isPlaying));
            var effects = UnityEngine.Object.FindObjectsOfType<ParticleSystem>();
            Add("effects", effects.Count(e => e.isPlaying));
            Add("particles", effects.Sum(e => (double)e.particleCount));
            Add("projectiles", UnityEngine.Object.FindObjectsOfType<Projectile>().Length);
            Add("attacks", UnityEngine.Object.FindObjectsOfType<Attack>().Length);
            var pictures = UnityEngine.Object.FindObjectsOfType<SpriteRenderer>();
            Add("sprites", pictures.Length);
            Add("sprites-in-view", pictures.Count(p => p.isVisible));
            Add("animators", UnityEngine.Object.FindObjectsOfType<Animator>().Length);
            var enemies = UnityEngine.Object.FindObjectsOfType<Enemy>();
            Add("enemies", enemies.Length);
            foreach (var enemy in enemies)
                if (enemy.fsm != null) Add("in-" + enemy.fsm.currentStateName, 1);
        }

        private void Add(string name, double number)
        {
            _sums.TryGetValue(name, out double before);
            _sums[name] = before + number;
        }

        internal string Text() => "\tseen=" + string.Join(",", _sums.OrderBy(s => s.Key, StringComparer.Ordinal)
            .Select(s => s.Key.Replace(':', ' ').Replace(',', ' ') + ":" + (s.Value / Math.Max(1, _looks)).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).ToArray());
    }
}
