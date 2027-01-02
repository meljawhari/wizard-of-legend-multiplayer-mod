using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What enemies strike with that is neither a Projectile nor a ThrownItem: waves, traps, lances, blasts, orbs that fire a beam. Nothing names their
    // owner, and they stay when it dies. The news of a death or a blow leaves the host up to 0.05 s after it, and a copy that is only 0.03 s
    // behind has struck by then: its waves ran on, and hurt nobody (rooms-earth-1 2026-12-28_02-15-49, 241.7 s).
    // So the attack notes them with its shots (AttackBeats), and they go out with those if the host's never came to them, with the dust, the crack
    // in the floor and the sound of that moment. The shake of the screen stays: it is over at once, and may be another's.
    // Enemies with skills, and bosses, put their things into one place, so whatever is new there after an update is one. Zone enemies, the
    // earth minion and the two thunder blasts have places of their own and are patched.
    // In a fixed scene, as a boss's room, nothing holds the ordinary enemies together, so their things lie loose in the scene. There a lance and
    // two wind traps stayed that the host's never made (attack-meets 2026-12-28_03-37-30, 187.3 s).
    // A coffin has nothing of the kind: it comes down on somebody itself, with dust, a crack and a thud, by an event of its picture. One was killed on
    // the host some 20 ms before that, and the guest's, 60 ms behind, came down 10 ms before it heard of it (rooms-ice-1 2026-12-27_22-40-30, 65.7 s).
    // Not here: arrows and what is thrown, which are counted (EnemyShots.cs, EnemyThrows.cs), and what an attack takes away itself as it ends.
    [ModFeature]
    internal static class EnemyStrikes
    {
        private const string EarthSkill = "EarthZoneAttack", ThunderSkill = "ThunderZoneAttack", MinionSkill = "EarthMinionAttack";

        private static bool _thunders; // while that attack strikes
        private static readonly List<Echo> _echoes = new List<Echo>(); // guest: of the update that runs
        private static bool _listens;

        // Listen empties the list only as the next strike begins, so a session that ended in a fight left the dust and sounds of its last one here.
        private static void OnSessionEnd()
        {
            _echoes.Clear();
            _listens = false;
        }

        /// <summary>What else came in the moment of a strike.</summary>
        internal struct Echo
        {
            public Component From;
            public AudioClip? Clip; // of a sound
            public float When;      // of particles, Time.time
        }

        /// <summary>Before an update of an attack.</summary>
        internal struct Moment
        {
            public bool Watched;
            public Transform? Place; // where its things will be, null = not known
            public bool Loose; // in no place, but in the scene
            public int Had;
        }

        private static readonly List<GameObject> _loose = new List<GameObject>();

        private static IEnumerable<Action> PatchParts(Harmony harmony)
        {
            yield return () =>
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthZoneEnemy.EarthZoneAttackState), nameof(EarthZoneEnemy.EarthZoneAttackState.CreateEarthWave)), postfix: Own(nameof(WaveMade)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderZoneEnemy.ThunderZoneAttackState), nameof(ThunderZoneEnemy.ThunderZoneAttackState.ExecuteAttack)),
                    prefix: Own(nameof(ThunderBegins)), postfix: Own(nameof(BombMade)), finalizer: Own(nameof(ThunderEnds)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningStrike), nameof(LightningStrike.Awake)), postfix: Own(nameof(FlashMade)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthMinion.EarthMinionAttackState), nameof(EarthMinion.EarthMinionAttackState.HandleLanding)),
                    prefix: Own(nameof(Lands)), postfix: Own(nameof(Landed)), finalizer: Own(nameof(LandingEnds)));
            };
            yield return () =>
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Coffin), nameof(Coffin.Land)),
                    prefix: Own(nameof(ComesDown)), postfix: Own(nameof(CameDown)), finalizer: Own(nameof(LandingEnds)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(MecanimEvents), nameof(MecanimEvents.PlayAudioWithDistance)),
                    prefix: Own(nameof(PictureSounds)), postfix: Own(nameof(PictureSounded)), finalizer: Own(nameof(SoundEnds)));
            };
            yield return () =>
            {
                foreach (var blasts in new[] { typeof(ThunderMage.ThunderMageThunderBlastState), typeof(ThunderKnight.ThunderKnightThunderShieldState) })
                    harmony.Patch(AccessTools.DeclaredMethod(blasts, nameof(ThunderKnight.ThunderKnightThunderShieldState.CreateThunderBlast)), postfix: Own(nameof(BlastMade)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(VortexTrap), nameof(VortexTrap.Start)),
                    prefix: Own(nameof(TrapBegins)), postfix: Own(nameof(TrapBegun)), finalizer: Own(nameof(LandingEnds)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(ParticleEffect), nameof(ParticleEffect.Emit)), postfix: Own(nameof(Burst)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(SectionedTrailEmitter), nameof(SectionedTrailEmitter.Emit)), postfix: Own(nameof(Shown)));
            };
            yield return () =>
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(DustEmitter), nameof(DustEmitter.EmitCircle)), postfix: Own(nameof(Shown)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(DustEmitter), nameof(DustEmitter.EmitDirBurst)), postfix: Own(nameof(Shown)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(LeafEmitter), nameof(LeafEmitter.EmitSingle)), postfix: Own(nameof(Shown)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(CastingCirclePool), nameof(CastingCirclePool.Spawn)), postfix: Own(nameof(Drawn)));
                harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudioWithDistance)), postfix: Own(nameof(Heard)));
            };
        }

        private static HarmonyMethod Own(string name) => new HarmonyMethod(typeof(EnemyStrikes), name);

        private static void WaveMade(SpikeWave ___currentSW) => EnemyStateSync.StrikeInAttack(___currentSW, EarthSkill);

        private static void ThunderBegins() => _thunders = true;
        private static void BombMade(ShockBomb ___currentSB) => EnemyStateSync.StrikeInAttack(___currentSB, ThunderSkill);
        private static void ThunderEnds() => _thunders = false;

        private static void FlashMade(LightningStrike __instance)
        {
            if (_thunders) EnemyStateSync.StrikeInAttack(__instance, "");
        }

        // While the copy waits for the host's place none is made (GroundAims), and the field holds the one before.
        private static void BlastMade(Enemy.SkillState __instance, ThunderBlast ___currentTB, bool __runOriginal)
        {
            if (!__runOriginal) return;
#if DEBUG
            Blasts++;
#endif
            EnemyStateSync.StrikeInAttack(___currentTB, __instance.skillID);
        }

        // A wind trap shows its swirls in its own first frame, after the update that made it.
        private static void TrapBegins(Entity ___parentEntity)
        {
            if (___parentEntity != null && EnemyStateSync.PuppetOf(___parentEntity) != null) Listen();
        }

        private static void TrapBegun(VortexTrap __instance, Entity ___parentEntity)
        {
            if (_listens && ___parentEntity != null) EnemyStateSync.PuppetOf(___parentEntity)?.Beats?.CameWith(__instance, _echoes);
        }

        // Its flight ends outside of its attack's updates, and only a note of the attack tells that it did.
        private static void Lands(EarthMinion ___parent, EarthExplosion ___currentEX, out EarthExplosion __state)
        {
            __state = ___currentEX;
            if (EnemyStateSync.PuppetOf(___parent) != null) Listen();
        }

        private static void Landed(EarthMinion ___parent, EarthExplosion ___currentEX, EarthExplosion __state)
        {
            if (___currentEX == null || ReferenceEquals(___currentEX, __state) || !(EnemyStateSync.PuppetOf(___parent)?.Beats is AttackBeats beats)) return;
            beats.Made(___currentEX, ___currentEX.attackBox?.atkInfo?.skillID ?? MinionSkill, goesByNote: true);
            beats.Updated(_echoes);
        }

        private static void LandingEnds() => Over();

        // The host's counts it too, and says at its death whether it had.
        private static void ComesDown(Coffin __instance)
        {
            if (!NetManager.IsConnected || __instance.fsm == null) return;
            EnemyStateSync.IdOf(__instance.fsm)?.Beats?.Landed();
            if (EnemyStateSync.PuppetOf(__instance) != null) Listen();
        }

        private static void CameDown(Coffin __instance)
        {
            if (!_listens || !(EnemyStateSync.PuppetOf(__instance)?.Beats is AttackBeats beats)) return;
            beats.Made(__instance, __instance.attackSkillID, goesByNote: true);
            beats.Updated(_echoes);
        }

        // The thud is an event of its own, 0.03 s after it.
        private static void PictureSounds(MecanimEvents __instance, out Coffin? __state)
        {
            __state = NetManager.IsConnected && !NetManager.IsHost ? __instance.GetComponent<Coffin>() : null;
            if (__state != null && EnemyStateSync.PuppetOf(__state) != null) Listen();
        }

        private static void PictureSounded(Coffin? __state)
        {
            if (__state != null && _listens) EnemyStateSync.PuppetOf(__state)?.Beats?.CameWith(__state, _echoes);
        }

        private static void SoundEnds(Coffin? __state)
        {
            if (__state != null) Over();
        }

        /// <summary>From here on what comes is noted for the caller, also while an attack listens (WavePieces).</summary>
        internal static int NoteBegins(out bool listened)
        {
            listened = _listens;
            if (!_listens) Listen();
            return _echoes.Count;
        }

        internal static List<Echo> NoteEnds(int from, bool listened)
        {
            _listens = listened;
            from = Math.Min(from, _echoes.Count);
            return _echoes.GetRange(from, _echoes.Count - from);
        }

        /// <summary>Also after an error: what comes from now on belongs to no strike.</summary>
        internal static void Over() => _listens = false;

        private static void Listen()
        {
            _echoes.Clear();
            _listens = true;
        }

        private static void Shown(Component __instance) => Burst(__instance, 0f);

        private static void Burst(Component __instance, float delayTime)
        {
            if (_listens) _echoes.Add(new Echo { From = __instance, When = Time.time + Mathf.Max(0f, delayTime) });
        }

        private static void Drawn(CastingCircle __result)
        {
            if (_listens && __result != null) _echoes.Add(new Echo { From = __result });
        }

        private static void Heard(AudioSource __result)
        {
            if (_listens && __result != null) _echoes.Add(new Echo { From = __result, Clip = __result.clip });
        }

        /// <summary>Guest: the copy's state is updated now.</summary>
        internal static Moment Before(EnemyNetId copy, IState state)
        {
            if (copy.Beats == null || !AttackBeats.CountsForDeath(state)) return default(Moment);
            Listen();
            if (!(state is Enemy.SkillState)) return new Moment { Watched = true };
            var place = copy.Entity is Boss boss ? boss.bossObjects : copy.Entity.transform.parent;
            bool loose = place == null;
            return new Moment { Watched = true, Place = place, Loose = loose, Had = loose ? SceneManager.GetActiveScene().rootCount : place!.childCount };
        }

        /// <summary>And has been.</summary>
        internal static void After(EnemyNetId copy, IState state, Moment before)
        {
            if (!before.Watched) return;
            if (!(copy.Beats is AttackBeats beats) || !beats.IsOf(state)) return; // it has gone on to something else
            var place = before.Place;
            if (place != null)
                for (int i = before.Had; i < place.childCount; i++)
                    if (StrikeOf(place.GetChild(i)) is Component strike) beats.Made(strike, ((Enemy.SkillState)state).skillID);
            if (before.Loose && SceneManager.GetActiveScene().rootCount > before.Had) // all of the scene's: not for nothing in every frame
            {
                SceneManager.GetActiveScene().GetRootGameObjects(_loose);
                // Here also things can lie that are nobody's: a strike has a script.
                for (int i = before.Had; i < _loose.Count; i++)
                    if (StrikeOf(_loose[i].transform) is MonoBehaviour strike) beats.Made(strike, ((Enemy.SkillState)state).skillID);
                _loose.Clear();
            }
            beats.Updated(_echoes);
        }

        // Null: something that is counted elsewhere, lives for itself or belongs to a pool.
        private static Component? StrikeOf(Transform made)
        {
            foreach (var part in made.GetComponents<MonoBehaviour>())
                if (part is Projectile || part is ThrownItem || part is Entity || part is ParticleEffect || part is DustEmitter || part is LeafEmitter || part is CastingCircle) return null;
            var first = made.GetComponent<MonoBehaviour>();
            return first != null ? first : (Component)made;
        }

#if DEBUG
        internal static int TakenBack; // for attack-meets: without the flashes
        internal static int EchoesTakenBack;
        internal static int Blasts; // of thunder mages and thunder knights
#endif

        /// <summary>Guest: the host's enemy never struck.</summary>
        /// <param name="skill">Under which its attacks are written down, "" = it has none.</param>
        internal static void GoOut(Component strike, string skill, float shownFor)
        {
            if (skill != "")
            {
#if DEBUG
                TakenBack++;
#endif
                if (SyncRecorder.On) SyncRecorder.StrikeTakenBack(strike, skill, shownFor);
            }
            if (strike is Entity) return; // it came down itself: only what came with that goes
            CastThings.Quiet(strike);
            strike.gameObject.SetActive(false); // its Start could still come in this frame
            UnityEngine.Object.Destroy(strike.gameObject);
#if DEBUG
            if (skill != "") AutoTest.GoneLook.At(strike, skill);
#endif
        }

        internal const string ShieldState = "FlameKnightFlameShield"; // its slowing goes by that name too

        /// <summary>
        /// Guest: the host's enemy never raised its shield, and what the copy's does by itself afterwards must not come. A flame knight walks slower for 3.5 s, whether the
        /// shield is still there or not: the host's was struck 250 ms into the attack, the copy's shield came in the one long frame (119 ms) before it heard of that, and the
        /// copy went on slowed without a shield (playthrough-loop 2026-12-29_21-47-35, 1607.6 s). A thunder knight that is struck while its shield is up sends out a blast.
        /// An ice shield and a wind shield end with the attack or with the blow, in the game's own code.
        /// </summary>
        internal static void EndShield(Entity knight, Enemy.SkillState attack)
        {
            if (attack is FlameKnight.FlameKnightFlameShieldState) knight.movement.moveSpeedStat.RemoveMod(ShieldState);
            else if (attack is ThunderKnight.ThunderKnightThunderShieldState thunder && thunder.shieldStopwatch is ChaosQuickStopwatch time) time.IsRunning = false; // its routine looks at this first
        }

        /// <summary>Guest: what came with it goes too. All of it is of pools, so only what is as old as the strike.</summary>
        internal static void GoOut(List<Echo> echoes)
        {
            foreach (var echo in echoes)
            {
                if (echo.From == null) continue;
                if (echo.From is CastingCircle circle) circle.Reset(true);
                else if (echo.From is AudioSource sound)
                {
                    if (sound.clip == echo.Clip) sound.Stop();
                }
                else
                    foreach (var system in echo.From.GetComponentsInChildren<ParticleSystem>(true)) Forget(system, Time.time - echo.When);
#if DEBUG
                EchoesTakenBack++;
#endif
            }
#if DEBUG
            AutoTest.GoneLook.At(echoes);
#endif
        }

        private static void Forget(ParticleSystem system, float ago)
        {
            ago *= system.main.simulationSpeed;
            var all = new ParticleSystem.Particle[system.particleCount];
            int count = system.GetParticles(all), kept = 0;
            for (int i = 0; i < count; i++)
                if (!LateAttack.CameWithIt(all[i].startLifetime - all[i].remainingLifetime, ago)) all[kept++] = all[i];
            if (kept < count) system.SetParticles(all, kept);
        }
    }
}
