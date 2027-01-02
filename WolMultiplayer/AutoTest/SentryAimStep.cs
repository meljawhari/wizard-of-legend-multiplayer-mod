#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // For the steps sentry-at-nameless-* of helpers, on both screens: which way each arrow flies that the guest's Air Sentry shoots at what no message can name. In versus these are the
    // boulders of the host's Boulder Shield. In co-op several such things among the enemies are the decoys of frost rogues; here they are things without a body that stand in for them.
    internal sealed class SentryAimStep
    {
        internal const string Kind = HelpersPlan.AtNameless, Shield = "SummonBoulderShield", Sentry = "UseAirSentry", Mark = "ways ", Stand = "stand";
        private const int Fewest = 3;          // of them, and of the arrows
        private const float StandsSec = 0.3f;  // all are out by then, and circle
        private const float LimitSec = 3f;     // one stands for a second
        private const float Around = 1.73f;    // as the boulders
        // Degrees. From four units away two boulders are at most 33 apart, so the wrong one of two neighbours is 17 off; each has circled a little further here.
        private const float SameWay = 20f, Apart = 40f;

        private static bool _patched, _ending;
        private static List<float>? _ways; // while a step looks on

        private readonly List<GameObject> _standIns = new List<GameObject>();
        private readonly HashSet<BoulderShield> _before = new HashSet<BoulderShield>(); // of the time before: they can go in the midst of the step
        private float _begunAt, _outAt = -1f;

        internal bool HasBegun { get; private set; }
        internal bool IsOut => _outAt >= 0f;
        internal bool Stands => _outAt >= 0f && Time.unscaledTime - _outAt > StandsSec;

        internal void Arm()
        {
            Free();
            HasBegun = false;
            _outAt = -1f;
            _before.Clear();
            foreach (var one in Boulders()) _before.Add(one);
            if (_patched) return;
            _patched = true;
            var harmony = new Harmony("wol.autotest.sentry-aim");
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SentryAimStep), name);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AirSentry), nameof(AirSentry.ResetProjectile)), prefix: Own(nameof(Ends)), finalizer: Own(nameof(HasEnded)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AirSentry), nameof(AirSentry.CreateArrow)), prefix: Own(nameof(Shoots)));
        }

        private static List<BoulderShield> Boulders() => GameController.allies.Where(one => one != null).Select(one => one.GetComponent<BoulderShield>()).Where(one => one != null).ToList();

        // In each frame until they stand.
        internal void Put(bool versus, Vector2 around)
        {
            if (!versus && _standIns.Count == 0)
                for (int i = 0; i < 4; i++)
                {
                    var one = new GameObject("SentryAimStep");
                    one.transform.position = around + Around * new Vector2(Mathf.Cos(i * Mathf.PI / 2f), Mathf.Sin(i * Mathf.PI / 2f));
                    GameController.enemies.Add(one);
                    _standIns.Add(one);
                }
            int count = versus ? Boulders().Count(one => !_before.Contains(one)) : _standIns.Count;
            if (_outAt < 0f && count >= Fewest) _outAt = Time.unscaledTime;
        }

        // In each frame, while the sentry is to come and to shoot.
        internal void Look()
        {
            _ways ??= new List<float>();
            if (HasBegun || !SceneThings.All<AirSentry>().Any()) return;
            HasBegun = true;
            _begunAt = Time.unscaledTime;
        }

        internal bool IsOver => HasBegun && Time.unscaledTime - _begunAt > LimitSec;

        internal string Text() => Mark + string.Join(" ", (_ways ?? new List<float>()).Select(way => way.ToString("F0", CultureInfo.InvariantCulture)).ToArray());

        internal void Free()
        {
            foreach (var one in _standIns)
            {
                GameController.enemies.Remove(one);
                UnityEngine.Object.Destroy(one);
            }
            _standIns.Clear();
            _ways = null;
        }

        private static void Ends() => _ending = true;
        private static void HasEnded() => _ending = false;

        private static void Shoots(Vector2 __1)
        {
            // At its end it throws the rest in all directions.
            if (!_ending) _ways?.Add(Mathf.Atan2(__1.y, __1.x) * Mathf.Rad2Deg);
        }

        internal static List<string> Judge(string host, string guest)
        {
            var problems = new List<string>();
            List<float> here = Read(host), there = Read(guest);
            if (here.Count < Fewest || !here.Any(a => here.Any(b => Between(a, b) >= Apart))) problems.Add("proves nothing: the host's flew at too few, or all one way");
            if (here.Count != there.Count) problems.Add($"{here.Count} arrows on the host's screen, {there.Count} on the guest's");
            for (int i = 0; i < here.Count && i < there.Count; i++)
                if (Between(here[i], there[i]) > SameWay) problems.Add($"arrow {i + 1} flies {Between(here[i], there[i]):F0} degrees another way");
            return problems;
        }

        private static float Between(float a, float b) => Mathf.Abs(Mathf.DeltaAngle(a, b));

        private static List<float> Read(string text) => !text.StartsWith(Mark, StringComparison.Ordinal) ? new List<float>()
            : text.Substring(Mark.Length).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToList();
    }
}
#endif
