#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.Diagnostics
{
    // What this game asks to be heard, also where it cannot be heard: too far away, or the same sound a moment ago. So two
    // screens with the camera in different places can be compared, and it does not matter whether anything is audible at all.
    // Three records:
    //   snd   a sound begins: name, x, y, 1 if it has a place, 1 if it goes on until somebody ends it,
    //         1 if this player's own equipment panel made it, opening or closing (nobody else is to hear that),
    //         how loud the game asked for it before the way to the listener is taken off (-1 = as loud as that sound always is), how high (1 = as it is)
    //   mus   the track that was asked for last; empty = silence
    //   stay  how many sounds go on although what made them is gone, by name
    internal static class SoundRecorder
    {
        // The game itself leaves out a sound that began less than this ago. At other places it is told all the same: one record for each name
        // and 0.1 s picked any of several enemies, another one on each screen.
        private const float SameSoundInterval = 0.05f, SamePlace = 1.5f;
        private const float LoopInterval = 1f;        // one that is too far away is asked for again in every frame
        private const float LookInterval = 1f;
        private static readonly VainAsks _vain = new VainAsks(LoopInterval);
        private static LoopSounds.Keeper? _asks; // inside a method of the game that begins the sound of a thing if it is silent
        private static int _asker;
        private static bool _asked, _askCounts;
        private const string OfOwnPanel = "*";

        private struct Last
        {
            public float When;
            public Vector2 Where;
        }

        private static readonly Dictionary<string, Last> _at = new Dictionary<string, Last>();
        private static readonly Dictionary<string, float> _loopAt = new Dictionary<string, float>();
        private static readonly Dictionary<string, int> _staying = new Dictionary<string, int>();
        private static readonly Dictionary<string, int> _stayedBefore = new Dictionary<string, int>();
        private static string? _track;
        private static float _nextLook;
        private static int _placing; // inside a call for a sound with a place, which calls the one without
        private static bool _loop;
        private static LowerHUD? _ownPanel; // the own bar while its equipment is open
        private static bool _byOwnPanel;    // inside the call that opens or closes it
        private static bool _claims;        // a bar gets its wizard
        private const float ClocksDiffer = 0.3f;
        private static float _clocksApart; // unscaledTime minus the real time, as the last frame had it

        private static readonly AccessTools.FieldRef<LowerHUD, EquipMenu> EquipmentOf = AccessTools.FieldRefAccess<LowerHUD, EquipMenu>("equipMenu");
        private static AccessTools.FieldRef<AudioSource[]>? _sources;
        private static AccessTools.FieldRef<SoundManager.AudioWithDistVar[]>? _places;

        // The methods are static: no __instance.
        internal static void AddTo(Harmony harmony)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SoundRecorder), name);
            harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"),
                prefix: Own(nameof(PlaceBegins)), postfix: Own(nameof(PlayedAt)), finalizer: Own(nameof(PlaceEnds)));
            harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudio"), postfix: Own(nameof(Played)));
            harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayIfNotPlaying"), prefix: Own(nameof(LoopBegins)), finalizer: Own(nameof(LoopEnds)));
            harmony.Patch(AccessTools.Method(typeof(LowerHUD), "Claim"), prefix: Own(nameof(ClaimBegins)), finalizer: Own(nameof(ClaimEnds)));
            harmony.Patch(AccessTools.Method(typeof(EquipMenu), "LoadEquipMenu"), prefix: Own(nameof(PanelLoads)), finalizer: Own(nameof(PanelLoaded)));
            harmony.Patch(AccessTools.Method(typeof(LowerHUD), "SetEquipMenuStatus"), prefix: Own(nameof(PanelTurns)), finalizer: Own(nameof(PanelTurned)));
            _sources = AccessTools.StaticFieldRefAccess<AudioSource[]>(AccessTools.Field(typeof(SoundManager), "audioSources"));
            _places = AccessTools.StaticFieldRefAccess<SoundManager.AudioWithDistVar[]>(AccessTools.Field(typeof(SoundManager), "audioWithDistVars"));
        }

        /// <summary>Whoever asks for a sound that goes on. A part for each method: together they would stop the picture.</summary>
        internal static void AddAsksTo(PatchQueue queue, Harmony harmony)
        {
            foreach (var keeper in LoopSounds.FindKeepers())
            {
                var method = keeper.Key;
                if (keeper.Value.Source.IsStatic) continue;
                queue.Add($"recorder: {method.DeclaringType?.Name}.{method.Name} asks", () =>
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(SoundRecorder), nameof(AskBegins)), finalizer: new HarmonyMethod(typeof(SoundRecorder), nameof(AskEnds))));
            }
        }

        internal static void Reset()
        {
            _at.Clear();
            _vain.Clear();
            _loopAt.Clear();
            _staying.Clear();
            _stayedBefore.Clear();
            _track = null;
            _nextLook = 0f;
        }

        private static void PlaceBegins() => _placing++;
        private static void PlaceEnds() => _placing--;
        private static void AskBegins(object __instance, System.Reflection.MethodBase __originalMethod)
        {
            _asks = SyncRecorder.On && LoopSounds.Keepers.TryGetValue(__originalMethod, out var keeper) ? keeper : (LoopSounds.Keeper?)null;
            _asker = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(__instance);
            _asked = false;
        }

        private static void AskEnds(object __instance)
        {
            if (_asks is LoopSounds.Keeper keeper && _asked)
                _vain.Asked(_asker, _askCounts, keeper.Source.GetValue(__instance) is AudioSource source && source != null, Time.realtimeSinceStartup);
            _asks = null;
        }

        private static void LoopBegins() => _loop = true;
        private static void LoopEnds() => _loop = false;

        // A bar also closes its panel when it gets its wizard, on every screen and with the same sound: that is not the own one, open or not
        // (menus-versus 2026-12-28_11-23-30, 192.4 and 203.9 s: a new round began with the panel of one player open).
        private static void ClaimBegins() => _claims = true;
        private static void ClaimEnds() => _claims = false;

        // The open panel sounds as if it opened anew when two arcana have changed places in it (113.2 s there).
        private static void PanelLoads(EquipMenu __instance, out bool __state)
        {
            __state = _byOwnPanel;
            _byOwnPanel |= _ownPanel != null && EquipmentOf(_ownPanel) == __instance;
        }

        private static void PanelLoaded(bool __state) => _byOwnPanel = __state;

        private static void PanelTurns(LowerHUD __instance, bool __0)
        {
            var wizards = GameController.playerScripts;
            int own = SessionLoadout.OwnSlot;
            if (!__0) _byOwnPanel = _ownPanel == __instance && !_claims;
            else _byOwnPanel = wizards != null && own < wizards.Length && wizards[own] != null && wizards[own].lowerHUD == __instance;
            _ownPanel = __0 && _byOwnPanel ? __instance : null;
        }

        private static void PanelTurned() => _byOwnPanel = false;

        // A round can end with the panel open.
        internal static void LetGoOfGone()
        {
            if (_ownPanel == null) _ownPanel = null; // Unity's null: one that is gone
        }

        private static void PlayedAt(string __0, Vector2? __1, Transform? __2, float __4, float __5, bool __runOriginal)
        {
            if (!SyncRecorder.On || !__runOriginal) return;
            if (__2 != null) Record(__0, __2.position, true, __4, __5);
            else if (__1.HasValue) Record(__0, __1.Value, true, __4, __5);
        }

        private static void Played(string __0, float __1, float __3, bool __runOriginal)
        {
            if (!SyncRecorder.On || !__runOriginal || _placing > 0) return;
            Vector2? at = FriendSounds.Place;
            Record(__0, at ?? Vector2.zero, at.HasValue, __3, __1);
        }

        /// <summary>A sound of another wizard that is not played, because it is too far away.</summary>
        internal static void TooFar(string name, Vector2 at)
        {
            if (SyncRecorder.On && _placing == 0) Record(name, at, true);
        }

        /// <summary>Host: a critical blow has broken a prop. The guests hear that by its word.</summary>
        internal static void HeavyBlow(Vector2 at)
        {
            if (SyncRecorder.On) Record(HitEffects.CriticalSound, at, true);
        }

        private static void Record(string name, Vector2 at, bool placed, float loud = float.NaN, float high = float.NaN)
        {
            if (string.IsNullOrEmpty(name) || RecorderHooks.OfThisScreen) return;
            if (name == HitEffects.CriticalSound && HitNumbers.HitsOwnThing) return; // its own dice, as its number. Of one that breaks: HeavyBlow
            if (_asks is LoopSounds.Keeper keeper && keeper.Sound == name && !_loop)
            {
                _asked = true;
                _askCounts = _vain.Counts(_asker, Time.realtimeSinceStartup);
                if (!_askCounts) return;
            }
            float now = Time.unscaledTime;
            bool again;
            if (_loop)
            {
                // Once a second for as long as it goes on. Only its beginning is not enough: after a break of about a second one screen
                // has a new beginning and the other has not (last-boss-3 2026-12-28_02-34-01, StandardSpin).
                // By the real clock: these are mostly asked for in FixedUpdate, where unscaledTime is the clock of the physics. What that one says while slow
                // motion begins is not known; the line in the log tells it (docs/PROGRESS.md, RUSH6).
                float real = Time.realtimeSinceStartup;
                again = _loopAt.TryGetValue(name, out float before) && real - before < LoopInterval;
                if (!again) _loopAt[name] = real;
                if (!again && Mathf.Abs(now - real - _clocksApart) > ClocksDiffer) Plugin.Log.LogInfo($"[Recorder] {name}: the clock of the physics is {now - real - _clocksApart:F2} s off the real one");
            }
            else
            {
                if (_byOwnPanel) name += OfOwnPanel; // it does not hide the one that every screen has
                again = _at.TryGetValue(name, out var last) && now - last.When < SameSoundInterval && (at - last.Where).sqrMagnitude <= SamePlace * SamePlace;
                if (!again) _at[name] = new Last { When = now, Where = at };
                if (_byOwnPanel) name = name.Substring(0, name.Length - OfOwnPanel.Length);
            }
            if (!again) SyncRecorder.SoundPlayed(name, at, placed, _loop, _byOwnPanel, Said(loud), Said(high));
        }

        // "-": this one was written down by the mod's word and not by the game's call.
        private static string Said(float value) => float.IsNaN(value) ? TurnRecorder.Unsaid : RecordWriter.Num(value);

        /// <summary>Every frame while recording.</summary>
        internal static void Sample(float now)
        {
            _clocksApart = Time.unscaledTime - Time.realtimeSinceStartup;
            if (!ReferenceEquals(_track, MusicSync.Asked) && _track != MusicSync.Asked) SyncRecorder.MusicAsked(_track = MusicSync.Asked);
            if (now < _nextLook || _sources == null || LoadingScreen.loading) return;
            _nextLook = now + LookInterval;
            _staying.Clear();
            var sources = _sources();
            var places = _places!();
            for (int i = 0; sources != null && places != null && i < sources.Length; i++)
            {
                var source = sources[i];
                if (source == null || !source.loop || !source.isPlaying || source.clip == null) continue;
                var place = i < places.Length ? places[i] : null;
                // The game itself ends one whose maker is destroyed. Most are only put away, to be used again.
                if (place != null && place.audioSource == source && (place.sourceTrans == null || place.sourceTrans.gameObject.activeInHierarchy)) continue;
                string name = source.clip.name;
                _staying[name] = _staying.TryGetValue(name, out int many) ? many + 1 : 1;
            }
            foreach (var one in _staying)
                if (!_stayedBefore.TryGetValue(one.Key, out int before) || before != one.Value) SyncRecorder.SoundsStay(one.Key, one.Value);
            foreach (var one in _stayedBefore)
                if (!_staying.ContainsKey(one.Key)) SyncRecorder.SoundsStay(one.Key, 0);
            _stayedBefore.Clear();
            foreach (var one in _staying) _stayedBefore[one.Key] = one.Value;
        }
    }
}
#endif
