using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NetChaos
{
    internal enum Direction { ToHost, ToGuest }

    // What happens to one packet. Times are on the caller's clock (ms); Drop is the reason or null.
    internal readonly record struct Decision(string? Drop, double DeliverAt, double? DuplicateAt, bool Reordered);

    // Decides the fate of every packet. No sockets and no clock of its own: the same profile, packets,
    // moments and times always give the same decisions. Not thread-safe.
    internal sealed class ChaosCore
    {
        // A capped line holds this much waiting traffic, then drops, like a home router.
        internal const double MaxQueueMs = 500;
        // IP and UDP headers count against the bandwidth.
        internal const int HeaderBytes = 28;
        // A reordered packet is held this much longer, so that later ones overtake it.
        internal const double ReorderMinMs = 30, ReorderMaxMs = 100;
        private const double DuplicateMaxMs = 10;

        private struct Values { public double Delay, Jitter, Loss, Dup, Reorder, Kbps; }

        private sealed class Lane
        {
            public ulong NextIndex;
            public double LineFreeAt;
            public double LastDeliverAt;
        }

        private sealed class Effect
        {
            public RuleAction Action = null!;
            public double Until;
        }

        private readonly Action<double, string> _log;
        private readonly Dictionary<(int, Direction), Lane> _lanes = new Dictionary<(int, Direction), Lane>();
        private readonly List<Effect> _effects = new List<Effect>(); // oldest first, later ones win
        private Profile _profile = null!;
        private bool[] _fired = null!;
        private double? _start; // atMs counts from here: the first packet, or a later "set"

        internal ChaosCore(Profile profile, Action<double, string> log)
        {
            _log = log;
            Load(0, profile);
        }

        // Replaces the profile. Its rules are armed again and running faults end.
        internal void Set(double now, Profile profile)
        {
            Advance(now);
            Load(now, profile);
            if (_start != null) _start = now;
        }

        private void Load(double now, Profile profile)
        {
            _profile = profile;
            _fired = new bool[profile.Rules.Length];
            _effects.Clear();
            _log(now, "profile " + profile);
        }

        // Each rule fires once, on the first report after a guest has connected: every copy of the game
        // reports the same moment, and a fault that makes a guest load again must not trigger itself.
        internal void Moment(double now, string name)
        {
            Advance(now);
            if (_start == null) { _log(now, $"moment {name}: ignored, no guest yet"); return; }
            bool any = false;
            for (int i = 0; i < _fired.Length; i++)
            {
                if (_fired[i] || _profile.Rules[i].On != name) continue;
                any = true;
                Fire(now, i, "moment " + name);
            }
            if (!any) _log(now, $"moment {name}: no rule waiting for it");
        }

        internal Decision Decide(double now, int link, Direction direction, int bytes)
        {
            _start ??= now;
            Advance(now);

            if (!_lanes.TryGetValue((link, direction), out var lane))
                _lanes[(link, direction)] = lane = new Lane();
            ulong index = lane.NextIndex++;
            var decision = Decide(now, link, direction, bytes, lane, index);

            string what = decision.Drop != null ? "drop " + decision.Drop
                : "deliver +" + Ms(decision.DeliverAt - now)
                  + (decision.Reordered ? " reordered" : "")
                  + (decision.DuplicateAt is double copy ? " duplicate +" + Ms(copy - now) : "");
            _log(now, $"link{link} {(direction == Direction.ToHost ? "toHost" : "toGuest")} #{index} {bytes}b {what}");
            return decision;
        }

        private Decision Decide(double now, int link, Direction direction, int bytes, Lane lane, ulong index)
        {
            if (_effects.Any(e => e.Action.DropoutMs != null)) return new Decision("dropout", 0, null, false);

            // Every packet has its own random numbers, always drawn in this order, so changing one
            // setting does not change the other decisions.
            var random = new PacketRandom(_profile.Seed, link, direction, index);
            double loss = random.Next(), duplicate = random.Next(), reorder = random.Next();
            double jitter = random.Next(), hold = random.Next(), copyDelay = random.Next();

            var v = Current(direction);
            double sent = now;
            if (v.Kbps > 0)
            {
                double begin = Math.Max(now, lane.LineFreeAt);
                if (begin - now > MaxQueueMs) return new Decision("queue", 0, null, false);
                sent = lane.LineFreeAt = begin + (bytes + HeaderBytes) * 8 / v.Kbps;
            }
            if (loss * 100 < v.Loss) return new Decision("loss", 0, null, false);

            // Jitter alone keeps the order, as on a real line; only reorderPct lets packets overtake.
            double at = Math.Max(sent + Math.Max(0, v.Delay + (jitter * 2 - 1) * v.Jitter), lane.LastDeliverAt);
            bool reordered = reorder * 100 < v.Reorder;
            if (reordered) at += ReorderMinMs + hold * (ReorderMaxMs - ReorderMinMs);
            else lane.LastDeliverAt = at;
            return new Decision(null, at, duplicate * 100 < v.Dup ? at + copyDelay * DuplicateMaxMs : null, reordered);
        }

        // Fires the timed rules that are due and ends faults that are over.
        private void Advance(double now)
        {
            if (_start == null) return;
            foreach (int i in Enumerable.Range(0, _fired.Length)
                .Where(i => !_fired[i] && _start + _profile.Rules[i].AtMs <= now)
                .OrderBy(i => _profile.Rules[i].AtMs).ToArray())
                Fire(_start.Value + _profile.Rules[i].AtMs!.Value, i, "time");

            foreach (var effect in _effects.Where(e => e.Until <= now).OrderBy(e => e.Until).ToArray())
            {
                _effects.Remove(effect);
                _log(effect.Until, (effect.Action.DropoutMs != null ? "dropout" : "changed settings") + " over");
            }
        }

        private void Fire(double at, int rule, string why)
        {
            _fired[rule] = true;
            var action = _profile.Rules[rule].Action!;
            double lasts = action.DropoutMs ?? action.ForMs ?? double.PositiveInfinity;
            _effects.Add(new Effect { Action = action, Until = at + lasts });
            _log(at, $"{why}: rule {rule + 1}, {(action.DropoutMs != null ? "dropout" : "changed settings")}"
                + (double.IsInfinity(lasts) ? "" : $" for {Ms(lasts)} ms"));
        }

        private Values Current(Direction direction)
        {
            var v = new Values();
            Apply(ref v, _profile.Base, direction);
            foreach (var effect in _effects)
                if (effect.Action.Set != null) Apply(ref v, effect.Action.Set, direction);
            return v;
        }

        private static void Apply(ref Values v, LinkSettings? s, Direction direction)
        {
            if (s == null) return;
            v.Delay = s.DelayMs ?? v.Delay;
            v.Jitter = s.JitterMs ?? v.Jitter;
            v.Loss = s.LossPct ?? v.Loss;
            v.Dup = s.DupPct ?? v.Dup;
            v.Reorder = s.ReorderPct ?? v.Reorder;
            v.Kbps = s.BandwidthKbps ?? v.Kbps;
            Apply(ref v, direction == Direction.ToHost ? s.ToHost : s.ToGuest, direction);
        }

        internal static string Ms(double ms) => ms.ToString("0.0", CultureInfo.InvariantCulture);

        // SplitMix64, seeded from the packet's identity. Written out here because System.Random may
        // give other numbers in another .NET version.
        private struct PacketRandom
        {
            private const ulong Step = 0x9E3779B97F4A7C15;
            private ulong _state;

            public PacketRandom(int seed, int link, Direction direction, ulong index)
            {
                _state = Mix((ulong)(long)seed + Step);
                _state = Mix(_state + (ulong)link * 2 + (ulong)direction + Step);
                _state = Mix(_state + index + Step);
            }

            public double Next() => (Mix(_state += Step) >> 11) * (1.0 / (1UL << 53)); // 0 <= n < 1

            private static ulong Mix(ulong z)
            {
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
                return z ^ (z >> 31);
            }
        }
    }
}
