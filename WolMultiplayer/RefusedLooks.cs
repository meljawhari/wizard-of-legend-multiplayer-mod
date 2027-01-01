using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: the pictures with which a thing comes that is taken back. Four Phantom Lancers went out in the frame in which they had come, for the host's wizard was hit before it called
    // them. Their four portals and bursts of lightning stood there for half a second all the same, with nobody in them (soak-versus-4p 2026-12-30_08-25-10, 1729.2 s, all three guests).
    // The game shows them in the thing's own Start and keeps no word of them. So each is noted with its thing, as RefusedSounds does with the sounds, and goes with it.
    // The same with what the arcana itself shows as it makes a shot. Each arc of Water Arc orders a splash for 0.1 s later: the arc was taken back in its first frame, and the splash came
    // all the same (the same run, 37.7, 41.8, 1093.0 and 1095.3 s, nine rows on three guests). What a wizard's code shows in the frame in which it makes a thing is of that thing.
    // And with what a shot shows as it is thrown. The arrows of a Multi Shot hang in the air first, and one of them draws a trail as they shoot off. The host's were broken while they still
    // hung, the guest's had shot off 3 ms before the word of that came: they went, and their trail stayed (moments-random-versus 2026-12-30_13-37-56, 46.7 s). A ball of fire and a boulder
    // leave the hand with a burst, and that is of them too: the host's wizard dropped its own (HeldShots).
    // One that the pool has given to somebody else since is not of that thing any more.
    // The host's wizard began an Aqua Cooling and was hit before its water came; two guests showed the water, with nobody cooled (moments-random-fight 2026-12-30_20-34-44, 35.6 s).
    // So with a work that the host's never did goes all that the arcana showed as it did it, and the aura of a buff (WorkNeverCame).
    // And what the arcana has ordered for later belongs to its cast, whatever it made: a Flame Shield Dash met its wizard's death on the host. Its shield went after 36 ms, and the
    // second half of its burst of fire, ordered for 0.05 s later, came 0.67 s after it in the slow motion of that death (soak-coop-3p 2026-12-30_08-35-52, 870.4 s). Earth Jump and
    // Penta Vortex order the circle of their landing 0.7 s ahead. So with the cast goes what nobody has seen yet; particles that have been seen fade by themselves.
    // A picture that stands there does not: the portal of a Chaos Dash opened on both guests, and the host's wizard had died in the frame in which that press came. Its sound was cut off, and the portal
    // stayed; on its player's screen a second one opened after the word, as the dash ended with the death (moments-random-fight 2026-12-31_04-05-26, 135.1 s). So both go. Not if the host's was a
    // plain dash: a Chaos Dash without a charge has its portals too.
    // That second portal opens just as often before the word: the blow for which the host refused the press is shown first, and stuns the wizard out of the dash. No code of the wizard's own runs then,
    // so nobody knew whose portal it was, and it stayed (refused-dash-portal, 2026-12-31: 22 ms before the word). An arcana that is ended from outside shows and sounds its end as its own (Leaves).
    [ModFeature]
    internal static class RefusedLooks
    {
        private const float KeptSec = 2f; // longer than any of them is seen
        private const float SamePlace = 0.1f;

        private sealed class Look
        {
            public Component? Effect; // null: a burst of chaos, which the game makes anew each time and lets nobody have
            public Component? By; // null: the arcana of this wizard showed it, and what it made with it is not told yet
            public int Slot = -1, Frame;
            public CastId Cast; // of the arcana that showed it
            public float Due; // when it is seen, if later
            public Vector2 At;
            public float Since;
            public bool OfItsWork; // the arcana had thrown, called or struck by then
        }

        private struct Refusal
        {
            public int Slot, Skill, Number;
            public ushort Press;
            public bool Later;
            public float Since;

            public bool Is(int slot, CastId cast) => slot == Slot && cast.IsKnown && cast.Skill == Skill && cast.Press == Press && (Later || cast.Number == Number);
        }

        private static readonly List<Look> _looks = new List<Look>();
        private static readonly List<Refusal> _refused = new List<Refusal>(); // casts that never were, and may show something yet as they end
        private static Player.SkillState? _leaves; // the arcana that makes way for another state right now, whoever asked for it
        private static Component? _thrown; // the shot that leaves the hand, or shoots off, right now
        private static readonly AccessTools.FieldRef<AnimEffect, bool> Plays = AccessTools.FieldRefAccess<AnimEffect, bool>("playing");
        private static readonly AccessTools.FieldRef<ParticleEffect, ParticleSystem?> Emitter = AccessTools.FieldRefAccess<ParticleEffect, ParticleSystem?>("effectEmitter");
        private static readonly AccessTools.FieldRef<ParticleEffect, bool> Waits = AccessTools.FieldRefAccess<ParticleEffect, bool>("delayRunning");
#if DEBUG
        internal static int Ended; // for cast-back-arc
#endif

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(RefusedLooks), name);
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ParticleEffect), "Emit"), postfix: Own(nameof(Emitted)));
            foreach (var plays in AccessTools.GetDeclaredMethods(typeof(ParticleEffect)).Where(m => m.Name == "Play"))
            {
                var play = plays;
                yield return () => h.Patch(play, postfix: Own(nameof(AuraBegins)));
            }
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(SectionedTrailEmitter), "Emit"), postfix: Own(nameof(Trailed)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(DashAirBurst), "BaseBurst"), postfix: Own(nameof(Puffed)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(MultiShotArrow), "SpeedUp"), prefix: Own(nameof(ArrowGoes)), finalizer: Own(nameof(IsGone)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.ShootFireball), "ReleaseFireball"), prefix: Own(nameof(BallGoes)), finalizer: Own(nameof(IsGone)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseThrowBoulder), "ThrowBoulder"), prefix: Own(nameof(RockGoes)), finalizer: Own(nameof(IsGone)));
            yield return () => h.Patch(AccessTools.Method(typeof(FSM), "ChangeState"), prefix: Own(nameof(Leaves)), finalizer: Own(nameof(HasLeft)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(AnimEffect), "Play"), postfix: Own(nameof(Played)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ChaosBurst), "Spawn", new[] { typeof(Vector2) }), postfix: Own(nameof(Burst)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ChaosBurst), "Spawn", new[] { typeof(Vector2), typeof(int) }), postfix: Own(nameof(Burst)));
        }

        private static void OnSceneLoaded(string scene)
        {
            _looks.Clear();
            _refused.Clear();
        }

        private static void OnSessionEnd()
        {
            _looks.Clear();
            _refused.Clear();
            _thrown = null;
            _leaves = null;
#if DEBUG
            Ended = 0;
#endif
        }

        private static void Leaves(FSM __instance, out Player.SkillState? __state)
        {
            __state = _leaves; // the state that comes may change to another at once
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            _leaves = __instance.currentState as Player.SkillState;
        }

        private static void HasLeft(Player.SkillState? __state)
        {
            if (NetManager.IsConnected) _leaves = __state;
        }

        /// <summary>The wizard whose own code runs now, or whose arcana is ended from outside, or -1.</summary>
        internal static int ByWhom(out bool isEnded)
        {
            isEnded = false;
            if (RefusedAttacks.Own >= 0) return RefusedAttacks.Own;
            var wizard = _leaves?.parent;
            // Only as long as it ends: what the next state shows as it begins is not of it.
            if (wizard == null || wizard.fsm == null || !ReferenceEquals(wizard.fsm.currentState, _leaves) || wizard.playerID < 0 || wizard.playerID >= NetManager.MaxSlots) return -1;
            isEnded = true;
            return wizard.playerID;
        }

        // The arrow's picture shoots it off after 0.1 s, also if it broke in that very frame: then a gust left where no arrow was any more, on one screen only
        // (moments-random-versus 2026-12-30_20-41-03, 46.6 s). On no screen now.
        private static bool ArrowGoes(MultiShotArrow __instance, bool ___destroyQueued)
        {
            if (NetManager.IsConnected && ___destroyQueued) return false;
            Goes(__instance);
            return true;
        }

        private static void BallGoes(Fireball ___currentFB) => Goes(___currentFB);
        private static void RockGoes(Boulder ___currentTB) => Goes(___currentTB);

        private static void Goes(Projectile shot)
        {
            if (NetManager.IsConnected && !NetManager.IsHost) _thrown = shot;
        }

        private static void IsGone() => _thrown = null;

        private static void Emitted(ParticleEffect __instance, float delayTime) => Shown(__instance, PlaceOf(__instance), delayTime);

        // Its body stays where the pool keeps it, so the place is where the trail begins.
        private static void Trailed(SectionedTrailEmitter __instance, Vector2 __0, float delayTime) => Shown(__instance, __0, delayTime);

        // Any dash shows it too, in the frame in which it may make a shot, and there it is not of the shot.
        private static void Puffed(DashAirBurst __instance)
        {
            if (!ReferenceEquals(_thrown, null)) Note(__instance, __instance.transform.position);
        }

        private static void Shown(ParticleEffect __instance, Vector2 at, float delayTime)
        {
            // Its time has come, and it calls the same method again: still the same picture.
            var ordered = delayTime > 0f || _looks.Count == 0 ? null : _looks.Find(look => ReferenceEquals(look.Effect, __instance) && look.Due > 0f);
            if (ordered == null)
            {
                Note(__instance, at, delayTime);
                return;
            }
            ordered.Due = 0f;
            ordered.Since = Time.unscaledTime;
            ordered.At = at;
        }

        // What goes on by itself is noted of a buff only: others play theirs along their way, and end them.
        private static void AuraBegins(ParticleEffect __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            var wizards = GameController.playerScripts;
            int slot = RefusedAttacks.Own;
            if (RefusedCasts.EndsUnseen < 0 && (slot < 0 || wizards == null || slot >= wizards.Length || !(wizards[slot]?.fsm?.currentState is Player.SkillState arcana)
                || !(arcana is Player.UseBuffSkill || arcana is Player.UseAeroRing))) return;
            Note(__instance, __instance.transform.position);
        }

        private static void Played(AnimEffect __instance) => Note(__instance, __instance.transform.position);
        private static void Burst(Vector2 __0) => Note(null, __0);

        private static Vector2 PlaceOf(ParticleEffect effect)
        {
            var emitter = Emitter(effect);
            return (emitter != null ? emitter.transform : effect.transform).position;
        }

        private static void Note(Component? effect, Vector2 at, float delay = 0f)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            float now = Time.unscaledTime;
            if (RefusedCasts.EndsUnseen >= 0)
            {
                Wipe(RefusedCasts.EndsUnseen, new Look { Effect = effect, At = at, Since = now, Due = delay > 0f ? now + delay : 0f });
                return;
            }
            for (int i = _looks.Count - 1; i >= 0; i--)
                if (now - _looks[i].Since > KeptSec || !ReferenceEquals(effect, null) && ReferenceEquals(_looks[i].Effect, effect)
                    // One emitter pours a whole ring of drops, and each has its place.
                    && !(_looks[i].OfItsWork && _looks[i].Frame == Time.frameCount)) _looks.RemoveAt(i);
            var by = _thrown ?? RefusedSounds.Starting;
            int slot = ByWhom(out bool isEnded);
            if (ReferenceEquals(by, null) && slot < 0) return;
            var cast = ReferenceEquals(by, null) ? CastOf(slot) : default(CastId);
            _refused.RemoveAll(one => now - one.Since > KeptSec);
            if (_refused.Exists(one => one.Is(slot, cast)))
            {
                Wipe(slot, new Look { Effect = effect, At = at, Since = now, Due = delay > 0f ? now + delay : 0f });
                return;
            }
            // The host's, stopped before its work, ends too and shows it.
            bool isOfItsWork = !isEnded && ReferenceEquals(by, null) && GameController.playerScripts[slot].fsm?.currentState is Player.SkillState arcana && arcana.skillExecuted;
            _looks.Add(new Look { Effect = effect, By = by, OfItsWork = isOfItsWork, Slot = slot, Cast = cast, Frame = Time.frameCount, At = at, Since = now, Due = delay > 0f ? now + delay : 0f });
        }

        private static CastId CastOf(int slot)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.SkillState arcana ? LateShots.CastOf(arcana) : default(CastId);
        }

        /// <summary>Guest: the host's wizard never did this cast, as RefusedSounds.TakeBack. What it has ordered for later does not come, and its pictures go.
        /// wasPlain: the host's wizard did the dash without a charge. What has been seen stays, for the host's may have shown it too.</summary>
        internal static void TakeBack(int slot, int skill, ushort press, bool later, int number = 1, bool wasPlain = false)
        {
            if (!wasPlain && NetManager.IsConnected)
                _refused.Add(new Refusal { Slot = slot, Skill = skill, Press = press, Later = later, Number = number, Since = Time.unscaledTime });
            for (int i = _looks.Count - 1; i >= 0; i--)
            {
                var look = _looks[i];
                if (look.Slot != slot || !look.Cast.IsKnown || look.Cast.Skill != skill || look.Cast.Press != press || !later && look.Cast.Number != number) continue;
                _looks.RemoveAt(i);
                if (!wasPlain && (ReferenceEquals(look.Effect, null) || look.Effect is AnimEffect))
                {
                    Wipe(slot, look);
                    continue;
                }
                if (!(look.Effect is ParticleEffect particles) || particles == null || !particles.gameObject.activeInHierarchy) continue;
                // Whether it waits or not: a second one ordered with it leaves no sign of its own once the first has come.
                particles.StopAllCoroutines();
                Waits(particles) = false;
            }
        }

        /// <summary>Guest: the host's wizard began this cast and was hit before it did its work, as RefusedSounds.WorkNeverCame. What the arcana showed with it goes.</summary>
        /// <param name="frame">Only what it showed in this one, or RefusedSounds.AnyFrame.</param>
        internal static void WorkNeverCame(int slot, CastId cast, int frame)
        {
            for (int i = _looks.Count - 1; i >= 0; i--)
            {
                var look = _looks[i];
                if (frame != RefusedSounds.AnyFrame && look.Frame != frame || !look.OfItsWork || !ReferenceEquals(look.By, null) || look.Slot != slot || !look.Cast.Equals(cast)) continue;
                _looks.RemoveAt(i);
                Wipe(slot, look);
            }
        }

        /// <summary>This cast never was: what it still shows and sounds as it ends is taken away at once.</summary>
        internal static bool WasRefused(int slot, CastId cast)
        {
            float now = Time.unscaledTime;
            return _refused.Exists(one => now - one.Since <= KeptSec && one.Is(slot, cast));
        }

        /// <summary>A cast begins under the name of one that never was.</summary>
        internal static void NamedAgain(int slot, CastId cast)
        {
            _looks.RemoveAll(look => look.Slot == slot && look.Cast.Equals(cast));
            _refused.RemoveAll(one => one.Is(slot, cast));
        }

        /// <summary>Guest: this wizard's arcana has just made this shot or thing.</summary>
        internal static void CameWith(int slot, Component thing)
        {
            foreach (var look in _looks)
                if (ReferenceEquals(look.By, null) && look.Slot == slot && look.Frame == Time.frameCount) look.By = thing;
        }

        /// <summary>A thing of this wizard's cast is taken back: what it showed as it came goes too.</summary>
        internal static void GoesOut(int slot, Component thing)
        {
            for (int i = _looks.Count - 1; i >= 0; i--)
            {
                var look = _looks[i];
                if (!ReferenceEquals(look.By, thing)) continue;
                _looks.RemoveAt(i);
                Wipe(slot, look);
            }
        }

        private static void Wipe(int slot, Look look)
        {
            float sec = Time.unscaledTime - look.Since;
            bool isOrdered = look.Due > 0f; // nobody has seen it yet
            if (sec > KeptSec || !End(look, out string name)) return;
            if (!isOrdered && SyncRecorder.On) SyncRecorder.LookTakenBack(slot, name, look.At, sec);
#if DEBUG
            Ended++;
#endif
        }

        // As the game ends each of them. False: it was over.
        private static bool End(Look look, out string name)
        {
            name = "ChaosBurst";
            if (ReferenceEquals(look.Effect, null))
            {
                string prefab = ChaosBurst.Prefab.name;
                var burst = UnityEngine.Object.FindObjectsOfType<ParticleSystem>().FirstOrDefault(p => p.name.StartsWith(prefab, StringComparison.Ordinal)
                    && Vector2.Distance(p.transform.position, look.At) <= SamePlace);
                if (burst == null) return false;
                UnityEngine.Object.Destroy(burst.gameObject);
                return true;
            }
            if (look.Effect == null || !look.Effect.gameObject.activeInHierarchy) return false;
            name = SyncRecorder.GameName(look.Effect);
            if (look.Effect is AnimEffect picture)
            {
                Plays(picture) = false;
                picture.gameObject.SetActive(false);
            }
            else if (look.Effect is DashAirBurst) look.Effect.gameObject.SetActive(false);
            else
            {
                var particles = (ParticleEffect)look.Effect;
                if (look.Due > 0f)
                {
                    particles.StopAllCoroutines(); // the game waits for its time with one
                    Waits(particles) = false;
                }
                particles.ClearAll(); // it goes back to its pool by itself
            }
            return true;
        }
    }
}
