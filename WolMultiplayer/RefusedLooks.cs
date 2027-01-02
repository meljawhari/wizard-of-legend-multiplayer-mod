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
    // And the gust of air of a plain dash. The blow that the host's wizard had got before it met the press came in the very picture in which the guest's dash had begun: the swoosh was cut off and the gust
    // stayed (clear-view-versus-who 2027-01-02_03-09-16, 44.8 s). It was noted only if it came with a throw, and no word of a refused cast ended one. The same holds for every look that is a class of its
    // own in the game's pool and no ParticleEffect or AnimEffect (Stands): the crack in the floor, the ice that forms, the blast of lightning, the whirl of a Rising Dragon.
    // The circle on the floor as well. The stun that refused a Shock Nova ends its cast first, and there the nova lets go of its circle (ShockNova.StopEffects): it fades by itself, and whoever
    // takes the nova back right after that finds none in it. So it lay there for 44 to 97 ms more on all three guests (clear-view-versus-4p 2027-01-02_02-21-00, 82.6 s). Grasping Earth lets go of its own so too.
    // And what goes on until somebody stops it. A Thunder Drop lays its field of lightning where it is about to come down; the blow that the host's wizard had got before it met the press ended it, the
    // bolt went out, and the field was seen for 90 ms and faded (clear-view-versus-4p 2027-01-02_05-06-31, 47.8 s). ParticleEffect.Play was noted of buffs only. Now of every arcana, of the later steps
    // of one (Thunder Dash) and of its things; and what a refused cast has poured out goes as well, seen or not.
    // And the sparks of its blows. Where an own blow lands it shows at once (HitEffects), from within the blow and not from the code of the thing: two novas that the host's wizard had lost before they
    // went off were taken back with circle and strokes, and the sparks on those whom they had struck stayed (the same run, 50.1 and 73.7 s). They go with the thing that struck, or with its cast.
    // tools/PatchCheck/ShownByCasts.cs names a look that an arcana shows in a way of which nothing here hears.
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
            public bool Later; // By showed it after its Start
            public bool OfItsStart; // one that Stands, and By showed it in its Start
            public bool GoneOff; // By had gone off by then (HeldShots.HasGoneOff)
            public bool OfItsWork; // the arcana had thrown, called or struck by then
            public bool GoesOn; // until somebody stops it: whoever began it still has it, and will
            public bool OfABuff;
            public Attack? Striker; // the spark of a blow: what struck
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
        private static Attack? _strikes; // what strikes somebody right now
        private static readonly AccessTools.FieldRef<AnimEffect, bool> Plays = AccessTools.FieldRefAccess<AnimEffect, bool>("playing");
        private static readonly AccessTools.FieldRef<ParticleEffect, ParticleSystem?> Emitter = AccessTools.FieldRefAccess<ParticleEffect, ParticleSystem?>("effectEmitter");
        private static readonly AccessTools.FieldRef<ParticleEffect, bool> Waits = AccessTools.FieldRefAccess<ParticleEffect, bool>("delayRunning");
#if DEBUG
        internal static int Ended; // for cast-back-arc
        internal static int EndedSparks; // of these, sparks of blows: for cast-back-nova
        internal static int EndedOfLater; // of these, what a thing had shown after its Start: for cast-back-lancers
#endif

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(RefusedLooks), name);
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ParticleEffect), "Emit"), postfix: Own(nameof(Emitted)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ParticleEffect), "Play"), postfix: Own(nameof(GoesOn)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Attack), "ExecuteAttack"), prefix: Own(nameof(Strikes)), finalizer: Own(nameof(HasStruck)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(SectionedTrailEmitter), "Emit"), postfix: Own(nameof(Trailed)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(DashAirBurst), "BaseBurst"), postfix: Own(nameof(Puffed)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(FloorCrackEffect), "Crack"), postfix: Own(nameof(Stood)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(IcicleFormEffect), "Play"), postfix: Own(nameof(Stood)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(LightningBlastEffect), "Play"), postfix: Own(nameof(Stood)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(VortexParticleEffect), "Play"), postfix: Own(nameof(Stood)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(MultiShotArrow), "SpeedUp"), prefix: Own(nameof(ArrowGoes)), finalizer: Own(nameof(IsGone)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.ShootFireball), "ReleaseFireball"), prefix: Own(nameof(BallGoes)), finalizer: Own(nameof(IsGone)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseThrowBoulder), "ThrowBoulder"), prefix: Own(nameof(RockGoes)), finalizer: Own(nameof(IsGone)));
            yield return () => h.Patch(AccessTools.Method(typeof(FSM), "ChangeState"), prefix: Own(nameof(Leaves)), finalizer: Own(nameof(HasLeft)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(AnimEffect), "Play"), postfix: Own(nameof(Played)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(CastingCirclePool), "Spawn"), postfix: Own(nameof(Drawn)));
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
            _strikes = null;
#if DEBUG
            Ended = EndedOfLater = EndedSparks = 0;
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

        private static void Strikes(Attack __instance, out Attack? __state)
        {
            __state = _strikes; // a blow can set off another one
            if (NetManager.IsConnected && !NetManager.IsHost) _strikes = __instance;
        }

        private static void HasStruck(Attack? __state)
        {
            if (NetManager.IsConnected) _strikes = __state;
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

        private static void Puffed(DashAirBurst __instance) => Note(__instance, __instance.transform.position);
        private static void Stood(MonoBehaviour __instance) => Note(__instance, __instance.transform.position);

        // What End knows beside the particles and pictures. RefusedLooksTests asks of each effect that the recorder writes down whether it is here.
        private static bool Stands(Component? effect) => effect is DashAirBurst || effect is FloorCrackEffect || effect is IcicleFormEffect || effect is LightningBlastEffect
            || effect is VortexParticleEffect;

        private static void Shown(ParticleEffect __instance, Vector2 at, float delayTime, bool goesOn = false)
        {
            // Its time has come, and it calls the same method again: still the same picture.
            var ordered = delayTime > 0f || _looks.Count == 0 ? null : _looks.Find(look => ReferenceEquals(look.Effect, __instance) && look.Due > 0f);
            if (ordered == null)
            {
                Note(__instance, at, delayTime, goesOn);
                return;
            }
            ordered.Due = 0f;
            ordered.Since = Time.unscaledTime;
            ordered.At = at;
        }

        private static void GoesOn(ParticleEffect __instance, float delayTime) => Shown(__instance, PlaceOf(__instance), delayTime, goesOn: true);

        private static void Played(AnimEffect __instance) => Note(__instance, __instance.transform.position);
        private static void Burst(Vector2 __0) => Note(null, __0);

        // Null: the game had none, or ExitsAtRest wants none.
        private static void Drawn(CastingCircle __result)
        {
            if (__result != null) Note(__result, __result.transform.position);
        }

        private static Vector2 PlaceOf(ParticleEffect effect)
        {
            var emitter = Emitter(effect);
            return (emitter != null ? emitter.transform : effect.transform).position;
        }

        private static void Note(Component? effect, Vector2 at, float delay = 0f, bool goesOn = false)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            float now = Time.unscaledTime;
            if (RefusedCasts.EndsUnseen >= 0)
            {
                Wipe(RefusedCasts.EndsUnseen, new Look { Effect = effect, At = at, Since = now, Due = delay > 0f ? now + delay : 0f, GoesOn = goesOn, OfABuff = true });
                return;
            }
            for (int i = _looks.Count - 1; i >= 0; i--)
                if (now - _looks[i].Since > KeptSec || !ReferenceEquals(effect, null) && ReferenceEquals(_looks[i].Effect, effect)
                    // One emitter pours a whole ring of drops or draws all strokes of a nova, and each has its place. Of the strokes only the last of each emitter was told as taken away
                    // (clear-view-versus-4p 2027-01-02_03-43-12, 51.0 s).
                    && !((_looks[i].OfItsWork || _looks[i].Later) && _looks[i].Frame == Time.frameCount)) _looks.RemoveAt(i);
            if (effect is ParticleEffect && !ReferenceEquals(_strikes, null) && HitEffects.ShowsOne && RefusedAttacks.TryCast(_strikes!, out int striker, out var its))
            {
                var spark = new Look { Effect = effect, Striker = _strikes, Slot = striker, Cast = its, Later = true, GoneOff = true, OfItsWork = true, Frame = Time.frameCount, At = at, Since = now, Due = delay > 0f ? now + delay : 0f };
                if (WasRefused(striker, its)) Wipe(striker, spark);
                else _looks.Add(spark);
                return;
            }
            var by = _thrown ?? RefusedSounds.Starting ?? RefusedSounds.Working;
            if (goesOn && !ReferenceEquals(by, null) && effect!.transform.IsChildOf(by!.transform)) return; // a part of the thing, which goes with it
            bool isLater = ReferenceEquals(_thrown ?? RefusedSounds.Starting, null) && !ReferenceEquals(by, null);
            int slot = ByWhom(out bool isEnded);
            var cast = default(CastId);
            // A later step of an arcana, which no code of the wizard's calls.
            bool isAStep = ReferenceEquals(by, null) && slot < 0 && CastMakers.Running is System.Collections.IEnumerator steps && RefusedAttacks.TryMaker(steps, out var wizard, out _, out cast)
                && (slot = wizard!.playerID) >= 0;
            if (ReferenceEquals(by, null) && slot < 0) return;
            if (!isAStep && ReferenceEquals(by, null)) cast = CastOf(slot);
            _refused.RemoveAll(one => now - one.Since > KeptSec);
            if (_refused.Exists(one => one.Is(slot, cast)))
            {
                Wipe(slot, new Look { Effect = effect, At = at, Since = now, Due = delay > 0f ? now + delay : 0f, GoesOn = goesOn, Slot = slot, Cast = cast });
                return;
            }
            // The host's, stopped before its work, ends too and shows it.
            var arcana = ReferenceEquals(by, null) ? GameController.playerScripts[slot].fsm?.currentState as Player.SkillState : null;
            bool isOfItsWork = isAStep || !isEnded && arcana != null && arcana.skillExecuted;
            // The host's thing stops what it began itself, as one that Stands.
            bool isOfItsStart = ReferenceEquals(_thrown, null) && !ReferenceEquals(RefusedSounds.Starting, null) && (Stands(effect) || goesOn);
            _looks.Add(new Look { Effect = effect, By = by, OfItsStart = isOfItsStart, Later = isLater, GoneOff = HeldShots.HasGoneOff(by), OfItsWork = isOfItsWork, Slot = slot, Cast = cast, Frame = Time.frameCount, At = at, Since = now, Due = delay > 0f ? now + delay : 0f,
                GoesOn = goesOn, OfABuff = !isAStep && (arcana is Player.UseBuffSkill || arcana is Player.UseAeroRing) });
        }

        private static CastId CastOf(int slot)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.SkillState arcana ? LateShots.CastOf(arcana) : default(CastId);
        }

        /// <summary>Guest: the host's wizard never did this cast, as RefusedSounds.TakeBack. What it has ordered for later does not come, and its pictures go.
        /// wasPlain: the host's wizard did the dash without a charge. What has been seen stays then, for the host's may have shown it too.</summary>
        internal static void TakeBack(int slot, int skill, ushort press, bool later, int number = 1, bool wasPlain = false)
        {
            if (!wasPlain && NetManager.IsConnected)
                _refused.Add(new Refusal { Slot = slot, Skill = skill, Press = press, Later = later, Number = number, Since = Time.unscaledTime });
            for (int i = _looks.Count - 1; i >= 0; i--)
            {
                var look = _looks[i];
                if (look.Slot != slot || !look.Cast.IsKnown || look.Cast.Skill != skill || look.Cast.Press != press || !later && look.Cast.Number != number) continue;
                if (!wasPlain && Stands(look.Effect)) Wipe(slot, look); // a plain dash has its gust too
                _looks.RemoveAt(i);
                if (!wasPlain && (ReferenceEquals(look.Effect, null) || look.Effect is AnimEffect || look.Effect is CastingCircle))
                {
                    Wipe(slot, look);
                    continue;
                }
                if (!(look.Effect is ParticleEffect particles) || particles == null || !particles.gameObject.activeInHierarchy) continue;
                // The dust of its steps comes out of the wizard's own emitter too.
                if (!wasPlain && look.Due <= 0f && !IsWorn(slot, particles))
                {
                    Wipe(slot, look);
                    continue;
                }
                // Whether it waits or not: a second one ordered with it leaves no sign of its own once the first has come.
                particles.StopAllCoroutines();
                Waits(particles) = false;
            }
        }

        private static bool IsWorn(int slot, Component effect)
        {
            var wizards = GameController.playerScripts;
            return wizards != null && slot >= 0 && slot < wizards.Length && wizards[slot] != null && effect.transform.IsChildOf(wizards[slot].transform);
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
            foreach (var look in _looks) // any dash has its gust in the frame in which it may make a shot, and there it is of the dash. So is a field that the arcana itself ends
                if (!Stands(look.Effect) && ReferenceEquals(look.Striker, null) && (!look.GoesOn || look.OfABuff) && ReferenceEquals(look.By, null) && look.Slot == slot && look.Frame == Time.frameCount) look.By = thing;
        }

        /// <summary>A thing of this wizard's cast is taken back: what it showed as it came goes too.</summary>
        /// <param name="andLater">And what it showed after that: the host never had it.</param>
        /// <param name="wasHeld">See RefusedSounds.GoesOut.</param>
        internal static void GoesOut(int slot, Component thing, bool andLater, bool wasHeld = false)
        {
            for (int i = _looks.Count - 1; i >= 0; i--)
            {
                var look = _looks[i];
                if (!(ReferenceEquals(look.Striker, null) ? ReferenceEquals(look.By, thing) : StruckWith(look, thing)) || (look.Later || look.OfItsStart) && !andLater || wasHeld && !look.GoneOff) continue;
                if (look.Effect is CastingCircle && !andLater) continue; // the host's had come with it too, and it fades there
                _looks.RemoveAt(i);
#if DEBUG
                if (look.Later && ReferenceEquals(look.Striker, null)) EndedOfLater++;
#endif
                Wipe(slot, look);
            }
        }

        // One of a pool strikes for a later cast too.
        private static bool StruckWith(Look spark, Component thing) => spark.Striker != null && thing != null && spark.Striker.transform.IsChildOf(thing.transform)
            && (!RefusedAttacks.TryCast(spark.Striker, out _, out var cast) || cast.Equals(spark.Cast));

#if DEBUG
        /// <summary>For refused-sweep: what this thing, which has just been taken back, showed after its Start and is still seen, or null.</summary>
        internal static string? LeftOf(Component? thing, bool wasHeld = false)
        {
            var look = ReferenceEquals(thing, null) ? null : _looks.Find(one => one.Later && (!wasHeld || one.GoneOff) && ReferenceEquals(one.By, thing) && one.Effect != null && one.Effect.gameObject.activeInHierarchy);
            return look == null ? null : SyncRecorder.GameName(look.Effect!);
        }
#endif

        private static void Wipe(int slot, Look look)
        {
            float sec = Time.unscaledTime - look.Since;
            bool isOrdered = look.Due > 0f; // nobody has seen it yet
            if (sec > KeptSec || !End(look, out string name)) return;
            if (!isOrdered && SyncRecorder.On) SyncRecorder.LookTakenBack(slot, name, look.At, sec);
#if DEBUG
            Ended++;
            if (!ReferenceEquals(look.Striker, null)) EndedSparks++;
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
            else if (look.Effect is CastingCircle circle) circle.Reset(true); // at once, and back to its pool
            else if (look.Effect is DashAirBurst) look.Effect.gameObject.SetActive(false);
            else if (look.Effect is FloorCrackEffect crack)
            {
                crack.CancelInvoke(); // it would fade later, in its next use
                crack.gameObject.SetActive(false);
            }
            else if (look.Effect is IcicleFormEffect ice) ice.Stop();
            else if (look.Effect is VortexParticleEffect whirl) whirl.Stop();
            // Its clock goes on without it, and would let its next use stand for good: so it goes back to its pool by itself, and nothing of it is seen.
            else if (look.Effect is LightningBlastEffect) foreach (var sparks in look.Effect.GetComponentsInChildren<ParticleSystem>()) sparks.Clear();
            else
            {
                var particles = (ParticleEffect)look.Effect;
                if (look.Due > 0f)
                {
                    particles.StopAllCoroutines(); // the game waits for its time with one
                    Waits(particles) = false;
                }
                if (look.GoesOn && look.Due <= 0f) Dries(look, particles);
                particles.ClearAll(); // it goes back to its pool by itself
            }
            return true;
        }

        // It pours out nothing more. Whoever began it stops it later, and must still have it then: given back to its pool now it would be somebody else's by that time. Only the steps
        // of an arcana, which are stopped with the refused cast, and an arcana that is over stop it no more.
        private static void Dries(Look look, ParticleEffect particles)
        {
            bool isHeld = !ReferenceEquals(look.By, null) || look.OfABuff || look.Slot >= 0 && CastOf(look.Slot).Equals(look.Cast);
            if (!isHeld) particles.Stop();
            else if (Emitter(particles) is ParticleSystem emitter && emitter != null)
            {
                var pours = emitter.emission;
                pours.enabled = false; // ParticleEffect.Play switches it on again
            }
        }
    }
}
