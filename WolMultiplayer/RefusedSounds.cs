using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: the sounds of a cast that the host refused. The own cast sounds at once, or it would feel late, and the word that the host's wizard was frozen or
    // stunned at that press comes a round trip later. What had been made went then, but its sound went on to its end: a player heard a signature go off that
    // never was (moments-random 2026-12-29_03-12-18, 85.7 s: the word came 36 ms after the press). So each sound that a wizard's arcana starts is noted with
    // its cast, and is cut off with it. What was heard until then cannot be taken back.
    // A thing that the cast has made begins to sound in its own Start, a frame or more later and outside the wizard's update: the dragon of Dragon Grade had gone, and
    // its opening went on (cast-back-dragon 2026-12-29_04-26-15, 12.4 s). Those sounds are noted with the thing and end with it.
    // And what a thing sounds or shows later than in its Start, as its picture or its clock comes to it. The bolt of a Thunder Drop claps and burns its mark 10 ms after it came: the host's wizard was hit
    // as it began, the bolt went out on a friend's screen in the very frame of its clap, and clap and mark stayed (clear-view-versus-4p 2027-01-01_23-44-52, 69.7 s). So whatever such a thing's own code
    // sounds or shows is noted with it (Works). Which methods those are is read from the game's code, so a new thing in the lists of makers needs no line here.
    [ModFeature]
    internal static class RefusedSounds
    {
        private const string Burst = "PlayerOverdriveActivate"; // of a signature. The game plays it just before the cast begins (Player.HandleOverdrive)
        private const float KeptSec = 5f;
        internal const int AnyFrame = -1;

        private sealed class Sound
        {
            public AudioSource From = null!;
            public AudioClip Clip = null!;
            public string Name = "";
            public int Slot, Frame;
            public Component? By; // the thing that began to sound as it started; null: the wizard's arcana itself
            public CastId Cast; // not known: a burst whose cast is about to begin
            public float At;
            public bool Later; // not in the Start of By, but after it
            public bool GoneOff; // By had gone off by then (HeldShots.HasGoneOff)
            public bool OfItsWork; // the arcana had thrown, called or struck by then
            public bool OfAPlainDash; // see PlainToo
        }

        private static readonly List<Sound> _sounds = new List<Sound>();

        // What the game plays in a dash without asking whether it is ready: a plain one has it too, so the host's wizard sounds the same. With the word that the host's was a plain one the
        // guest's own swoosh broke off after 33 to 79 ms (every kept run of refused-cold until 31 December), and so did the portals of a Chaos Dash. The state, its sounds; those of BaseDashState
        // are of every dash. tools/PatchCheck/PlainDashes.cs reads the same from the game.
        internal static readonly Dictionary<string, string[]> PlainToo = new Dictionary<string, string[]>
        {
            { nameof(Player.BaseDashState), new[] { "StandardDash" } },
            { nameof(Player.ChaosDashState), new[] { "Teleport", "ChaosBeamStart", "EnemyDead" } },
            { nameof(Player.ChaosCloneDash), new[] { "ChaosDash", "ChaosFade" } },
        };

        private static bool HasPlainToo(Player.SkillState arcana, string sound) => arcana is Player.BaseDashState
            && (Array.IndexOf(PlainToo[nameof(Player.BaseDashState)], sound) >= 0 || PlainToo.TryGetValue(arcana.GetType().Name, out var its) && Array.IndexOf(its, sound) >= 0);

        private static Component? _starts; // the thing whose Start runs now
        internal static Component? Starting => _starts;
        private static Component? _works; // the thing of a cast whose other code runs now, if no wizard's does
        internal static Component? Working => _works;
#if DEBUG
        internal static int EndedWithThings, EndedWithWork; // for cast-back-dragon and -lancers
#endif

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            yield return () => h.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudio)), postfix: new HarmonyMethod(typeof(RefusedSounds), nameof(Played)));
            foreach (var start in Starts())
            {
                var one = start;
                yield return () => h.Patch(one, prefix: new HarmonyMethod(typeof(RefusedSounds), nameof(StartBegins)), finalizer: new HarmonyMethod(typeof(RefusedSounds), nameof(StartEnds)));
            }
            foreach (var work in Works())
            {
                var one = work;
                yield return () => h.Patch(one, prefix: new HarmonyMethod(typeof(RefusedSounds), nameof(WorkBegins)), finalizer: new HarmonyMethod(typeof(RefusedSounds), nameof(WorkEnds)));
            }
        }

        private static bool ShowsOrSounds(MethodBase called) => called.DeclaringType == typeof(SoundManager) && called.Name.StartsWith("Play", StringComparison.Ordinal)
            || called.DeclaringType == typeof(ParticleEffect) && (called.Name == "Emit" || called.Name == "Play") || called.DeclaringType == typeof(AnimEffect) && called.Name == "Play"
            || called.DeclaringType == typeof(DashAirBurst) && called.Name == "Burst" || called.DeclaringType == typeof(FloorCrackEffect) && called.Name == "Crack"
            || (called.DeclaringType == typeof(IcicleFormEffect) || called.DeclaringType == typeof(LightningBlastEffect) || called.DeclaringType == typeof(VortexParticleEffect)) && called.Name == "Play"
            || called.DeclaringType == typeof(ChaosBurst) && called.Name == "Spawn";

        // Of the things that go out with a refused cast: all that sounds or shows something, but for their Start. What every shot has in common, how it hits and ends, is ShotTakeBack's.
        private static IEnumerable<MethodInfo> Works()
        {
            var works = new HashSet<MethodInfo>();
            var search = new CodeSearch(ShowsOrSounds);
            foreach (var kind in RefusedThings.Kinds.Concat(CastThings.Kinds))
                for (Type? type = kind; type != null && type != typeof(Projectile) && type != typeof(MonoBehaviour) && typeof(MonoBehaviour).IsAssignableFrom(type); type = type.BaseType)
                    foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (method.Name != "Start" && !method.IsAbstract && !method.IsGenericMethod && !type.ContainsGenericParameters && !works.Contains(method) && search.Calls(method)) works.Add(method);
            return works;
        }

        private static void WorkBegins(MonoBehaviour __instance, out Component? __state)
        {
            __state = _works;
            // Called by the wizard's own code it is the arcana's, which knows its cast.
            if (NetManager.IsConnected && !NetManager.IsHost && RefusedLooks.ByWhom(out _) < 0) _works = __instance;
        }

        private static void WorkEnds(Component? __state) => _works = __state;

        // Of everything that a cast can make and that is taken back when it is refused, base classes too.
        private static IEnumerable<MethodInfo> Starts()
        {
            var starts = new HashSet<MethodInfo>();
            foreach (var kind in RefusedThings.Kinds.Concat(CastThings.Kinds).Concat(typeof(Projectile).Assembly.GetTypes().Where(t => typeof(Projectile).IsAssignableFrom(t))))
                for (Type? type = kind; type != null && type != typeof(MonoBehaviour) && typeof(MonoBehaviour).IsAssignableFrom(type); type = type.BaseType)
                {
                    var start = type.GetMethod(nameof(ChaosCircle.Start), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                    if (start != null && !start.IsAbstract && !type.ContainsGenericParameters) starts.Add(start);
                }
            return starts;
        }

        // The Start of a base class runs within that of its own.
        private static void StartBegins(MonoBehaviour __instance, out Component? __state)
        {
            __state = _starts;
            _starts = __instance;
        }

        private static void StartEnds(Component? __state) => _starts = __state;

        private static void OnSessionEnd()
        {
            _sounds.Clear();
            _starts = null;
            _works = null;
#if DEBUG
            EndedWithThings = EndedWithWork = 0;
#endif
        }

        private static void OnSceneLoaded(string scene) => _sounds.Clear();
        private static void ForgetGone() => _sounds.RemoveAll(one => Time.unscaledTime - one.At > KeptSec); // versus loads no scene (GoneThings)

        private static void Played(string __0, AudioSource? __result)
        {
            if (__result == null || !NetManager.IsConnected || NetManager.IsHost) return;
            for (int i = _sounds.Count - 1; i >= 0; i--)
            {
                var before = _sounds[i];
                float sec = Time.unscaledTime - before.At;
                bool isTaken = ReferenceEquals(before.From, __result); // the game has 50 sources and uses them again
                if (!isTaken && sec <= KeptSec) continue;
                _sounds.RemoveAt(i);
                // In a big fight it stops one that still sounds. A refused signature's was ended by that and not by TakeBack; the recording says how long it was heard.
                if (isTaken && before.Slot >= 0 && before.Clip != null && sec < before.Clip.length && SyncRecorder.On) SyncRecorder.SoundCutOff(before.Slot, before.Name, sec, before.Clip.length - sec, taken: true);
            }
            if (RefusedCasts.EndsUnseen >= 0)
            {
                CutOff(RefusedCasts.EndsUnseen, new Sound { From = __result, Clip = __result.clip, Name = __0, At = Time.unscaledTime });
                return;
            }
            var by = _starts ?? _works;
            if (by != null)
            {
                _sounds.Add(new Sound { From = __result, Clip = __result.clip, Name = __0, Slot = -1, By = by, Later = _starts == null, GoneOff = HeldShots.HasGoneOff(by), Frame = Time.frameCount, At = Time.unscaledTime });
                return;
            }
            int slot = RefusedLooks.ByWhom(out bool isEnded);
            var wizards = GameController.playerScripts;
            var wizard = slot >= 0 && wizards != null && slot < wizards.Length ? wizards[slot] : null;
            if (wizard == null || wizard.fsm == null) return;
            var cast = default(CastId);
            bool ofItsWork = false, ofAPlainDash = false;
            if (__0 != Burst)
            {
                int skill = wizard.fsm.currentState is Player.SkillState arcana ? Array.IndexOf(wizard.assignedSkills, arcana) : -1;
                if (skill < 1 || skill >= InputState.Skills) return; // the basic arcana is never taken back
                cast = AttackDice.LastCast(slot, skill);
                if (!cast.IsKnown) return;
                ofItsWork = !isEnded && wizard.assignedSkills[skill].skillExecuted; // as in RefusedLooks.Note
                ofAPlainDash = HasPlainToo(wizard.assignedSkills[skill], __0);
            }
            if (RefusedLooks.WasRefused(slot, cast)) // as it ends: the second portal of a Chaos Dash
            {
                CutOff(slot, new Sound { From = __result, Clip = __result.clip, Name = __0, At = Time.unscaledTime });
                return;
            }
            _sounds.Add(new Sound { From = __result, Clip = __result.clip, Name = __0, Slot = slot, Frame = Time.frameCount, Cast = cast, At = Time.unscaledTime, OfItsWork = ofItsWork, OfAPlainDash = ofAPlainDash });
        }

        /// <summary>From AttackDice: this cast begins now.</summary>
        internal static void Begins(int slot, int skill)
        {
            foreach (var sound in _sounds)
                if (sound.Name == Burst && sound.Slot == slot && !sound.Cast.IsKnown && sound.Frame == Time.frameCount) sound.Cast = AttackDice.LastCast(slot, skill);
        }

        /// <summary>A cast begins under the name of one that never was. The sounds of that one have been cut off.</summary>
        internal static void NamedAgain(int slot, CastId cast) => _sounds.RemoveAll(sound => sound.Slot == slot && sound.Cast.Equals(cast));

        private static bool IsHeard(Sound sound) => sound.From != null && sound.From.isPlaying && ReferenceEquals(sound.From.clip, sound.Clip);

        private static bool IsOf(Sound sound, int slot, int skill, ushort press, bool later, int number = 1) => sound.Slot == slot
            && sound.Cast.IsKnown && sound.Cast.Skill == skill && sound.Cast.Press == press && (later || sound.Cast.Number == number);

        /// <summary>The host's wizard did not cast with this press. later: none of its casts, not the first only. wasPlain: it did, but a plain dash.</summary>
        internal static void TakeBack(int slot, int skill, ushort press, bool later, int number = 1, bool wasPlain = false)
        {
            RefusedLooks.TakeBack(slot, skill, press, later, number, wasPlain);
            foreach (var sound in _sounds)
            {
                if (!IsOf(sound, slot, skill, press, later, number)) continue;
                if (wasPlain && sound.OfAPlainDash) continue;
                if (!IsHeard(sound))
                {
                    if (sound.Clip != null && Time.unscaledTime - sound.At < sound.Clip.length)
                        ThrottledLog.Info("refused-unheard", $"[Shots] P{slot}: the sound {sound.Name} of its refused cast was over before its time (plays {sound.From != null && sound.From.isPlaying})", burst: 5);
                    continue;
                }
                CutOff(slot, sound);
            }
        }

        /// <summary>
        /// The host's wizard began this cast and was hit before it did its work. The sounds with which the cast began are on both screens; those of the work are here alone: Phantom
        /// Lancers were called with a roar on three guests, went out in the same frame, and the roar went on (soak-versus-4p 2026-12-30_08-25-10, 1729.2 s).
        /// </summary>
        internal static void WorkNeverCame(int slot, CastId cast) => EndWork(slot, cast, AnyFrame);

        /// <summary>The same if the cast had done something before, but not this strike: only what it sounded and showed in the frame of the strike.</summary>
        internal static void StrikeNeverCame(int slot, CastId cast, int frame) => EndWork(slot, cast, frame);

        private static void EndWork(int slot, CastId cast, int frame)
        {
            RefusedLooks.WorkNeverCame(slot, cast, frame);
            foreach (var sound in _sounds)
            {
                if (frame != AnyFrame && sound.Frame != frame || !sound.OfItsWork || !IsOf(sound, slot, cast.Skill, cast.Press, false, cast.Number) || !IsHeard(sound)) continue;
                CutOff(slot, sound);
#if DEBUG
                EndedWithWork++;
#endif
            }
        }

        /// <summary>A thing of this wizard's cast is taken back, or has ended by itself already: what it began to sound as it started ends.</summary>
        /// <param name="hostHadIt">The host's wizard had made it too, and lost it from the hand. There it had sounded as it started, and the game lets that sound go on: the one of a fire
        /// ball broke off here after 0.08 to 0.10 s (memory-rounds 2026-12-31_14-47-09, 41.0 s). One without an end (a loop) ends with its thing.</param>
        /// <param name="brokeThere">The host's came as far as to break: what it sounded and showed after its Start was there too.</param>
        /// <param name="wasHeld">The host's wizard lost it before it went off: what it sounded and showed until then was there too, and goes on there. The hum of a charging Shock Nova broke off after
        /// 32 to 57 ms on three guests, and its circle went at once (clear-view-versus-4p 2027-01-02_03-15-36, 80.9 s).</param>
        internal static void GoesOut(int slot, Component? thing, bool hostHadIt = false, bool brokeThere = false, bool wasHeld = false)
        {
            if (ReferenceEquals(thing, null)) return;
            bool andLater = !hostHadIt && !brokeThere;
            RefusedLooks.GoesOut(slot, thing!, andLater, wasHeld);
            foreach (var sound in _sounds)
            {
                if (!ReferenceEquals(sound.By, thing) || sound.Later && !andLater || !IsHeard(sound) || hostHadIt && !sound.From.loop || wasHeld && !sound.GoneOff) continue;
                CutOff(slot, sound);
#if DEBUG
                EndedWithThings++;
#endif
            }
        }

        /// <summary>Guest: something goes back to what it was a moment ago (CloneDashes). What it has begun to sound since then ends.</summary>
        internal static void EndSince(int slot, Component thing, float since)
        {
            foreach (var sound in _sounds)
                if (ReferenceEquals(sound.By, thing) && sound.At >= since && IsHeard(sound)) CutOff(slot, sound);
        }

        /// <summary>What sounds from here on is of this thing: for work that is no method of its own. Returns whose it was before, to be given back.</summary>
        internal static Component? WorksNow(Component? thing)
        {
            var before = _works;
            if (NetManager.IsConnected && !NetManager.IsHost) _works = thing;
            return before;
        }

        private static void CutOff(int slot, Sound sound)
        {
            float left = sound.Clip != null ? (sound.Clip.length - sound.From.time) / Mathf.Max(0.01f, Mathf.Abs(sound.From.pitch)) : 0f; // asked before it stops: then its time is 0
            sound.From.Stop();
            if (SyncRecorder.On) SyncRecorder.SoundCutOff(slot, sound.Name, Time.unscaledTime - sound.At, left, taken: false);
            ThrottledLog.Info("refused-sound", $"[Shots] P{slot}: the sound {sound.Name} of its refused cast ends after {1000f * (Time.unscaledTime - sound.At):F0} ms", burst: 5);
        }

#if DEBUG
        /// <summary>For refused-sweep: a sound of this refused press that can still be heard, or null.</summary>
        internal static string? Left(int slot, int skill, ushort press, bool later) => _sounds.Find(s => IsOf(s, slot, skill, press, later) && IsHeard(s))?.Name;

        /// <summary>For refused-sweep: what this thing, which has just been taken back, sounded after its Start and can still be heard, or null.</summary>
        internal static string? LeftOf(Component? thing, bool wasHeld = false) => ReferenceEquals(thing, null) ? null : _sounds.Find(s => s.Later && (!wasHeld || s.GoneOff) && ReferenceEquals(s.By, thing) && IsHeard(s))?.Name;

        /// <summary>For held-nova-hums: something that a nova sounded can be heard now.</summary>
        internal static bool HearsANova => _sounds.Exists(s => s.By is ShockNova && IsHeard(s));

        /// <summary>For landing-cut: a sound that this wizard's arcana began since then as it did its work, and that can still be heard, or "".</summary>
        internal static string LeftOfWork(int slot, float since) => _sounds.Find(s => s.Slot == slot && s.OfItsWork && s.At >= since && IsHeard(s))?.Name ?? "";
#endif
    }
}
