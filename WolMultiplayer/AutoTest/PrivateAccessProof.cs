#if DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;

namespace WolMultiplayer.AutoTest
{
    // private-access (run with -Instances 1, never leaves the title screen)   the mod uses what the game declares private as if it were public (WolMultiplayer.csproj, Publicize). Whether that is allowed
    // the game's old Mono decides as it compiles each method, and no compiler says it beforehand. One case of each kind, in the running game; what reflection says is the other opinion.
    //   direct-<kind>   the direct way works and gives the same
    //   speed           a note: what one read costs directly, by a FieldRef and by reflection
    // Every other method of both builds: tools/MonoCheck, without the game.
    // Without AllowUnsafeBlocks in the project: each of them fails with a FieldAccessException or MethodAccessException.
    [Scenario("private-access")]
    internal sealed class PrivateAccessProof : IAutoTestScenario
    {
        private const int Nobody = -4242, Reads = 3000000;
        private readonly IScenarioHost _host;
        private const float PatientSec = 120f;
        private float _since = -1f;
        private bool _done;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];
        public PrivateAccessProof(IScenarioHost host) => _host = host;

        public void Tick(float now)
        {
            if (_done) return;
            if (_since < 0f) _since = now;
            bool ready = GameController.playerScripts != null && Plugin.PatchesLeft == 0;
            LobbyProof.Typing(!ready); // alone at the title screen the patches begin only once somebody types an address or hosts
            if (!ready && now - _since > PatientSec)
            {
                _done = true;
                LobbyProof.Typing(false);
                _host.Fail("direct", $"nothing was tested: {Plugin.PatchesLeft} patches are left after {PatientSec:F0} s");
                _host.Finish();
                return;
            }
            if (!ready) return; // all patches are on: no static part of the game begins too early because of this test
            _done = true;
            foreach (var kind in Cases)
            {
                string direct, other;
                try { direct = kind.Direct(); } // compiled as it is called: a refusal comes from here
                catch (Exception e) { direct = e.GetType().Name + ": " + e.Message; }
                other = kind.Reflection();
                if (other.Length > 0 && direct == other) _host.Pass("direct-" + kind.Name, "both say " + other);
                else _host.Fail("direct-" + kind.Name, $"directly: {direct}; by reflection: {other}");
            }
            Speed();
            _host.Finish();
        }

        private sealed class Kind
        {
            internal readonly string Name;
            internal readonly Func<string> Direct, Reflection;
            internal Kind(string name, Func<string> direct, Func<string> reflection) { Name = name; Direct = direct; Reflection = reflection; }
        }

        private static readonly Kind[] Cases =
        {
            new Kind("field-of-generic", GenericField, () => Value(typeof(FixedSizeQueue<int>), nameof(FixedSizeQueue<int>.index), Filled())),
            new Kind("field-written", FieldWritten, () => "2"),
            new Kind("field-by-ref", FieldByRef, () => "5"),
            new Kind("field-in-lambda", FieldInLambda, () => "1,1"),
            new Kind("field-in-iterator", () => string.Join(",", InIterator(Filled()).ToArray()), () => "7,0,0"),
            new Kind("static-field", StaticField, () => "True"),
            new Kind("readonly-static", ReadonlyStatic, () => Value(typeof(SoundManager), nameof(SoundManager.baseFormat), null)),
            new Kind("method", PrivateMethod, () => string.Join(",", Enumerable.Range(0, 6).Select(i => Call(typeof(LightningBoss.LightningBossTeleStrikeState), nameof(LightningBoss.LightningBossTeleStrikeState.GetPingPong), Bare<LightningBoss.LightningBossTeleStrikeState>(), i, 3)).ToArray())),
            new Kind("static-method", () => AchievementManager.DefeatedIceBoss().ToString(), () => Call(typeof(AchievementManager), nameof(AchievementManager.DefeatedIceBoss), null)),
            new Kind("nested-type", NestedType, () => "DefeatedIceBoss"),
            new Kind("setter", Setter, () => "3.5"),
            new Kind("constructor", Constructor, () => "EnemyAddsDecoration"),
        };

        private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
        private static string Value(Type type, string field, object? of) => Convert.ToString(AccessTools.Field(type, field).GetValue(of), CultureInfo.InvariantCulture);
        private static string Call(Type type, string method, object? of, params object[] with) => Convert.ToString(AccessTools.DeclaredMethod(type, method).Invoke(of, with), CultureInfo.InvariantCulture);

        private static FixedSizeQueue<int> Filled()
        {
            var queue = new FixedSizeQueue<int>(3);
            queue.Enqueue(7);
            return queue;
        }

        private static string GenericField() => Filled().index.ToString(CultureInfo.InvariantCulture);

        private static string FieldWritten()
        {
            var queue = Filled();
            queue.index = 2;
            return Value(typeof(FixedSizeQueue<int>), nameof(FixedSizeQueue<int>.index), queue);
        }

        private static string FieldByRef()
        {
            var queue = Filled();
            ref int index = ref queue.index;
            index += 4;
            return Value(typeof(FixedSizeQueue<int>), nameof(FixedSizeQueue<int>.index), queue);
        }

        private static string FieldInLambda()
        {
            var queues = new List<FixedSizeQueue<int>> { Filled(), Filled() };
            return string.Join(",", queues.Select(queue => queue.index.ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        private static IEnumerable<string> InIterator(FixedSizeQueue<int> queue)
        {
            for (int i = 0; i < queue.length; i++) yield return queue.array[i].ToString(CultureInfo.InvariantCulture);
        }

        private static string StaticField() => ReferenceEquals(DamageUpWithMapReveal.idDamageDict, DamageUpWithMapReveal.idDamageDict).ToString();
        private static string ReadonlyStatic() => SoundManager.baseFormat;

        private static string PrivateMethod()
        {
            var state = Bare<LightningBoss.LightningBossTeleStrikeState>();
            return string.Join(",", Enumerable.Range(0, 6).Select(i => state.GetPingPong(i, 3).ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        private static string NestedType()
        {
            AchievementManager.ReqPassed asks = AchievementManager.DefeatedIceBoss;
            return asks.Method.Name;
        }

        private static string Setter()
        {
            var relic = Bare<DamageUpWithMapReveal>(); // of nobody: its entry goes again
            relic.parentID = Nobody;
            try
            {
                relic.BankDamageValue = 3.5f;
                return DamageUpWithMapReveal.idDamageDict[Nobody].ToString(CultureInfo.InvariantCulture);
            }
            finally { DamageUpWithMapReveal.idDamageDict.Remove(Nobody); }
        }

        private static string Constructor() => new EnemyAddsDecoration(1, 1, 1, 1).GetType().Name;

        private void Speed()
        {
            var queue = Filled();
            int sum = 0;
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < Reads; i++) sum += queue.index;
            double direct = clock.Elapsed.TotalMilliseconds;
            clock = Stopwatch.StartNew();
            for (int i = 0; i < Reads; i++) sum += queue.index;
            double reference = clock.Elapsed.TotalMilliseconds;
            clock = Stopwatch.StartNew();
            for (int i = 0; i < Reads / 10; i++) sum += queue.index;
            double reflection = clock.Elapsed.TotalMilliseconds * 10;
            string Each(double ms) => (ms * 1e6 / Reads).ToString("0.0", CultureInfo.InvariantCulture) + " ns";
            _host.Note("speed", $"one read: directly {Each(direct)}, by a FieldRef {Each(reference)}, by reflection {Each(reflection)} ({sum})");
        }
    }
}
#endif
