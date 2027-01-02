#if DEBUG
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps bursts-* of helpers, on both screens: where a wizard's minion bursts that its wizard ends while it is on a fast way, as when a new cast calls one too many.
    // UseWaterMinion: its own shot throws it back, 18 units a second, and the host ends it 0.1 s after the shot. Its burst comes with the picture of its death.
    //   Without DeathPictures (let StandsThere return at once): it bursts where the guest's body is drawn, about a unit beside.
    // UseFireMinion: the host carries it along as fast, as the lance of a frost lancer does, and ends it. It bursts as it is told to go, before its death begins.
    //   Without the place in EnemyStateSync.Die coming before WizardHelpers.End: the same.
    // Only a minion whose body stood well beside the host's place as its death came here tests anything: the guest says where that was.
    internal static class BurstStep
    {
        internal const int Least = 2;
        private const float Near = 0.3f, Beside = 0.35f; // units: a guest's body is 0.1 to 1 behind, and further than Near shows the fault
        private const float ThrownSec = 0.1f, CarriedSec = 0.15f, CarriedSpeed = 18f; // as the recoil of a water minion

        private sealed class One
        {
            public Vector2 Burst;
            public Vector2? Stood; // guest: its body, as the death came
        }

        private static readonly SortedDictionary<int, One> _bursts = new SortedDictionary<int, One>();
        private static readonly Dictionary<int, Vector2> _stood = new Dictionary<int, Vector2>();        // guest
        private static readonly Dictionary<BasicMinion, float> _since = new Dictionary<BasicMinion, float>(); // host: on its fast way
        private static readonly Dictionary<BasicMinion, Vector2> _ways = new Dictionary<BasicMinion, Vector2>(); // host: a fire minion's
        private static readonly HashSet<BasicMinion> _ended = new HashSet<BasicMinion>();                 // host
        private static bool _on, _patched;

        internal static bool IsProven => _bursts.Count >= Enough;
        private const int Enough = 8; // about half of them are too close to test anything: the death came late, and the body had caught up

        internal static void Arm(bool on)
        {
            _on = on;
            _bursts.Clear();
            _stood.Clear();
            _since.Clear();
            _ways.Clear();
            _ended.Clear();
            if (_patched || !on) return;
            _patched = true;
            var harmony = new Harmony("wol.autotest.bursts");
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(BurstStep), name);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WaterMinion.WaterMinionAttackState), nameof(WaterMinion.WaterMinionAttackState.ShootProjectiles)), postfix: Own(nameof(IsThrown)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WaterMinion), nameof(WaterMinion.PlayDeadEffects)), postfix: Own(nameof(Bursts)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(FireMinion), nameof(FireMinion.DestroyMinion)), postfix: Own(nameof(FireBursts)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), "Die"), prefix: Own(nameof(DeathIsHere)));
        }

        private static void IsThrown(WaterMinion ___parent)
        {
            if (_on && NetManager.IsHost && !___parent.isEnemy) _since[___parent] = Time.time;
        }

        private static void DeathIsHere(EnemyNetId netId)
        {
            if (_on && netId.Entity is BasicMinion minion && !minion.isEnemy) _stood[netId.Id] = minion.transform.position;
        }

        private static void Bursts(WaterMinion __instance) => Note(__instance);

        private static void FireBursts(FireMinion __instance, bool __runOriginal)
        {
            if (__runOriginal) Note(__instance);
        }

        // Before the finalizer of DeathPictures puts the body back: where the burst was made.
        private static void Note(BasicMinion minion)
        {
            if (!_on || minion.isEnemy || NetManager.IsHost && !_ended.Contains(minion) || !(EnemyStateSync.IdOf(minion.fsm) is EnemyNetId its)) return;
            _bursts[its.Id] = new One { Burst = minion.transform.position, Stood = _stood.TryGetValue(its.Id, out var stood) ? stood : (Vector2?)null };
        }

        private static List<BasicMinion> Minions() => SceneThings.All<WaterMinion>().Cast<BasicMinion>().Concat(SceneThings.All<FireMinion>().Cast<BasicMinion>()).Where(minion => !minion.isEnemy).ToList();

        internal static bool HasMinions => Minions().Count > 0;

        /// <summary>Host, in every frame, before the stream.</summary>
        internal static void Look()
        {
            if (!_on || !NetManager.IsHost) return;
            foreach (var minion in Minions())
            {
                if (_ended.Contains(minion) || !EnemyStateSync.HasId(minion) || minion.fsm?.currentState == null || EnemyTrack.Interrupts(minion.fsm.currentStateName)) continue;
                if (minion is FireMinion)
                {
                    if (!_since.ContainsKey(minion))
                    {
                        if (minion.fsm.currentStateName != "Attack") continue; // it is well known by then
                        _since[minion] = Time.time;
                        _ways[minion] = OpenWay(minion.transform.position);
                    }
                    BodyMoves.By(minion.transform, minion.rigidbody2D, CarriedSpeed * Time.deltaTime * _ways[minion]);
                }
                if (!_since.TryGetValue(minion, out float since) || Time.time - since < (minion is FireMinion ? CarriedSec : ThrownSec)) continue;
                _ended.Add(minion);
                minion.DestroyMinion(); // as the cast of one too many does
            }
        }

        // Where the whole way is floor. One carried into a wall is slow there, its body is not beside on any screen, and it tests nothing.
        private static Vector2 OpenWay(Vector2 from)
        {
            foreach (var way in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
                if (new[] { 1f, 2f, 3f }.All(far => Ground.Near(from + far * way) is Vector2 floor && Vector2.Distance(floor, from + far * way) < 0.1f)) return way;
            return Vector2.down;
        }

        /// <summary>Host: none stays for the next step.</summary>
        internal static void EndAll()
        {
            foreach (var minion in Minions()) minion.DestroyMinion();
        }

        private static string Say(Vector2 at) => at.x.ToString("F2", CultureInfo.InvariantCulture) + "," + at.y.ToString("F2", CultureInfo.InvariantCulture);

        /// <summary>id,x,y of each burst; a guest's also with where its body stood as the death came.</summary>
        internal static string Text() => string.Join(" ", _bursts.Select(one => $"{one.Key},{Say(one.Value.Burst)}{(one.Value.Stood is Vector2 stood ? "," + Say(stood) : "")}").ToArray());

        /// <summary>null, or what is wrong.</summary>
        internal static string? Wrong(string guest)
        {
            var there = new Dictionary<int, float[]>();
            foreach (var one in guest.Split(' ').Select(one => one.Split(',')).Where(one => one.Length == 5))
                there[int.Parse(one[0], CultureInfo.InvariantCulture)] = one.Skip(1).Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            int tested = 0;
            var wrong = new List<string>();
            foreach (var one in _bursts)
            {
                if (!there.TryGetValue(one.Key, out var at))
                {
                    wrong.Add($"{one.Key} never burst on the guest");
                    continue;
                }
                if (Vector2.Distance(one.Value.Burst, new Vector2(at[2], at[3])) >= Beside) tested++;
                float apart = Vector2.Distance(one.Value.Burst, new Vector2(at[0], at[1]));
                if (apart > Near) wrong.Add($"{one.Key} burst {apart:F2} units beside");
            }
            if (wrong.Count > 0) return $"{string.Join(", ", wrong.ToArray())}: {Text()} on the host, {guest} on the guest";
            return tested >= Least ? null : $"proves nothing: of {_bursts.Count} only {tested} stood {Beside:F2} units or more beside as the death came: {Text()} on the host, {guest} on the guest";
        }
    }
}
#endif
