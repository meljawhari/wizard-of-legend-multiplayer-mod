#if DEBUG
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps late-word-* of helpers, on both screens: which way the shots of a wizard's minion fly on a guest that hears of the strike only after its own copy has shot. The copy shoots Beside
    // degrees beside the host's way there, and the word is held back until the next frame. Each shot must fly on as the host's does: on its line, and its way. A water minion's volley is judged by its last shot.
    internal static class LateWordStep
    {
        internal const int Least = 2;
        private const float Beside = 30f, Near = 0.3f, SameWay = 2f; // degrees, units, degrees

        private struct Shot
        {
            public Projectile? It;
            public int Frame;
            public Vector2 At, Way;
        }

        private static readonly Dictionary<string, Shot> _made = new Dictionary<string, Shot>(); // by the number of the minion and of its attack: the same on every screen
        private static readonly Dictionary<string, Shot> _right = new Dictionary<string, Shot>(); // guest: after the word
        private static readonly List<ShotPlace> _held = new List<ShotPlace>();
        private static bool _on, _patched, _goesOn;

        internal static int Count => _made.Count;

        internal static void Arm(bool on)
        {
            _on = on;
            _made.Clear();
            _right.Clear();
            _held.Clear();
            MinionStrikes.HeldBack = on && !NetManager.IsHost ? Holds : (System.Func<ShotPlace, bool>?)null;
            if (_patched || !on) return;
            _patched = true;
            var harmony = new Harmony("wol.autotest.late-word");
            void Listen(System.Type state, string method, string postfix) => harmony.Patch(AccessTools.DeclaredMethod(state, method),
                prefix: new HarmonyMethod(typeof(LateWordStep), nameof(AimsBeside)) { priority = Priority.First }, postfix: new HarmonyMethod(typeof(LateWordStep), postfix));
            Listen(typeof(WaterMinion.WaterMinionAttackState), nameof(WaterMinion.WaterMinionAttackState.ShootProjectiles), nameof(WaterIsMade));
            Listen(typeof(FireMinion.FireMinionAttackState), nameof(FireMinion.FireMinionAttackState.FireProjectile), nameof(FireIsMade));
        }

        // Before MinionStrikes looks at that way.
        private static void AimsBeside(BasicMinion ___parent, ref Vector2 __1)
        {
            if (!_on || NetManager.IsHost || ___parent.isEnemy) return;
            Diagnostics.SyncRecorder.StepApart("the guest's minion shoots another way until the word is there");
            if (EnemyStateSync.StateNumber(___parent.fsm, out int id, out byte state) && id >= 0) Diagnostics.SyncRecorder.ShotsAside(id, state, Beside);
            __1 = Quaternion.Euler(0f, 0f, Beside) * __1;
        }

        private static void WaterIsMade(BasicMinion ___parent, WaterMinionProjectile ___currentWP) => Note(___parent, ___currentWP);
        private static void FireIsMade(BasicMinion ___parent, Projectile ___currentProj) => Note(___parent, ___currentProj);

        private static void Note(BasicMinion minion, Projectile shot)
        {
            if (!_on || minion.isEnemy || shot == null || !EnemyStateSync.StateNumber(minion.fsm, out int id, out byte state) || id < 0) return;
            _made[Key(id, state)] = new Shot { It = shot, Frame = Time.frameCount, At = shot.transform.position, Way = shot.moveVector };
        }

        private static string Key(int id, byte state) => $"{id}.{state}";

        private static bool Holds(ShotPlace news)
        {
            if (_goesOn || !(EnemyStateSync.EntityOf(news.Enemy) is BasicMinion minion) || minion.isEnemy || !(minion is WaterMinion || minion is FireMinion)) return false;
            _held.Add(news);
            return true;
        }

        /// <summary>Guest, every frame: lets the word of each strike through that was made in a frame before this one.</summary>
        internal static void Look()
        {
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                string key = Key(_held[i].Enemy, _held[i].State);
                if (!_made.TryGetValue(key, out var shot) || shot.Frame == Time.frameCount) continue;
                var news = _held[i];
                _held.RemoveAt(i);
                _goesOn = true;
                MinionStrikes.Hear(news);
                _goesOn = false;
                Diagnostics.SyncRecorder.ShotsPutRight(news.Enemy, news.State);
                if (shot.It != null) _right[key] = new Shot { At = shot.It.transform.position, Way = shot.It.moveVector };
            }
        }

        internal static string Text() => string.Join(" ", (NetManager.IsHost ? _made : _right).Select(one =>
            string.Format(CultureInfo.InvariantCulture, "{0}:{1:F2},{2:F2},{3:F3},{4:F3}", one.Key, one.Value.At.x, one.Value.At.y, one.Value.Way.x, one.Value.Way.y)).ToArray());

        /// <summary>null, or what is wrong with the answer of a guest.</summary>
        internal static string? Wrong(string guest)
        {
            int both = 0;
            var wrong = new List<string>();
            foreach (string one in guest.Split(' '))
            {
                string[] parts = one.Split(':', ',');
                if (parts.Length != 5 || !_made.TryGetValue(parts[0], out var here)) continue;
                both++;
                float[] n = parts.Skip(1).Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray();
                Vector2 flown = new Vector2(n[0], n[1]) - here.At, way = here.Way.normalized;
                float turned = Vector2.Angle(here.Way, new Vector2(n[2], n[3])), beside = Mathf.Abs(flown.x * way.y - flown.y * way.x);
                if (turned > SameWay || beside > Near) wrong.Add(string.Format(CultureInfo.InvariantCulture, "{0} flies {1:F0} degrees another way, {2:F2} units beside the host's line", parts[0], turned, beside));
            }
            if (both < Least) return $"only {both} strikes on both screens: {Text()} on the host, {guest} on the guest";
            return wrong.Count == 0 ? null : $"{string.Join(", ", wrong.ToArray())}: {Text()} on the host, {guest} on the guest";
        }
    }
}
#endif
