#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: effects of particles that go on until somebody ends them (a flame, an aura, a trail), how many of each name are on now, and on whom. One
    /// record ("lit": name, count, bodies) when that changes, looked at once a second. A "cos" record says only that one began.
    /// Bodies: a word for each of them, sorted: "w0" or "e12" is the wizard or enemy that it hangs on, "?" one that hangs on nobody.
    /// </summary>
    internal static class LitEffects
    {
        private const float LookInterval = 1f;

        private static readonly AccessTools.FieldRef<ParticleEffect, ParticleSystem> EmitterOf = AccessTools.FieldRefAccess<ParticleEffect, ParticleSystem>("effectEmitter");
        private static readonly AccessTools.FieldRef<ParticleEffect, bool> IsPlaying = AccessTools.FieldRefAccess<ParticleEffect, bool>("playing");

        private static readonly HashSet<ParticleEffect> _begun = new HashSet<ParticleEffect>();
        private static readonly Dictionary<string, List<string>> _lit = new Dictionary<string, List<string>>();
        private static readonly Dictionary<string, string> _before = new Dictionary<string, string>();
        private static float _nextLook;

        internal static void Clear()
        {
            _begun.Clear();
            _before.Clear();
            _nextLook = 0f;
        }

        internal static void Began(ParticleEffect effect) => _begun.Add(effect);

        private static bool IsOver(ParticleEffect effect) => effect == null || !effect.gameObject.activeInHierarchy || !IsPlaying(effect);

        internal static void Sample(float now)
        {
            if (now < _nextLook || LoadingScreen.loading) return;
            _nextLook = now + LookInterval;
            _begun.RemoveWhere(IsOver);
            _lit.Clear();
            foreach (var effect in _begun)
            {
                var emitter = EmitterOf(effect);
                if (emitter == null || !emitter.isPlaying || !emitter.main.loop) continue;
                string name = SyncRecorder.GameName(effect), body = SyncRecorder.HangsOn(effect, out _);
                if (!_lit.TryGetValue(name, out var bodies)) _lit[name] = bodies = new List<string>();
                bodies.Add(body.Length > 0 ? body : "?");
            }
            foreach (var one in _lit)
            {
                one.Value.Sort(StringComparer.Ordinal);
                string bodies = string.Join(" ", one.Value.ToArray());
                if (_before.TryGetValue(one.Key, out string was) && was == bodies) continue;
                SyncRecorder.EffectsAreLit(one.Key, one.Value.Count, bodies);
                _before[one.Key] = bodies;
            }
            foreach (string name in _before.Keys.Where(was => !_lit.ContainsKey(was)).ToList())
            {
                SyncRecorder.EffectsAreLit(name, 0, "");
                _before.Remove(name);
            }
        }
    }
}
#endif
