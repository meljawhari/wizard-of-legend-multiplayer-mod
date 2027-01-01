using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer
{
    // Guest: takes back what follows a touch that only this screen had (ArcanaMeets asks for it when the host has said nothing in time).
    // Two ways:
    //   - a ball that stops, slows down or springs back as it meets somebody goes on as one that has met nobody: it is where that one
    //     would be by now, with all its blows. The Earth Wheel does too. A Wind Ball and a Vacuum Flame then open at the end of their flight, as the host's do.
    //   - what the touch has made is put out: the bomb of Explosive Charge, the whirl of Tornado Kick, the rock of Earth Rebound, the marks
    //     of a Chaos Lunge, and the pool of the signature Poison Bolas, which would lie there for ten seconds. The swords that a Lightning
    //     Sword has called circle for half a second before they strike, those of the signature for more than one. The three spikes that an
    //     Ion Spike has put around somebody strike a second later. The five falcons that the signature calls go, and so does a tendril that
    //     grew from whom only the guest's had met.
    // One that has burst or ended by then stays so.
    internal static class TouchUndo
    {
        private const float BesideWall = 0.5f; // it still has to fly against the wall by itself
        private const float PoolReach = 2f;    // from where the one they met stood to its pool

        /// <summary>A ball as it was before it met somebody.</summary>
        internal sealed class Flight
        {
            public Projectile Shot = null!;
            public float Speed, FlyTime, FlightLeft, LifeLeft, Radius, Knockback, KnockbackOverride;
            public int Charge;
            public bool Collides, Steers, BoxOn, HitsOn, WallOn, OrbitOn, ThroughWalls;
            public Vector2 At, Way;
            public Vector3 SpriteScale;
            public AttackInfo? Info;
            public Attack.AttackCollisionEventHandler? OnCollider;
            public Attack.EntityCollisionEventHandler? OnEntity;
        }

        private static readonly AccessTools.FieldRef<Projectile, int> FlightClock = AccessTools.FieldRefAccess<Projectile, int>("flyStopwatchID");
        private static readonly AccessTools.FieldRef<Projectile, int> LifeClock = AccessTools.FieldRefAccess<Projectile, int>("lifeStopwatchID");

        private static readonly Dictionary<Type, FieldInfo?[]> _fields = new Dictionary<Type, FieldInfo?[]>();

        // The names are the same in all of them; some do not have all.
        private static FieldInfo? Field(object of, int which)
        {
            var type = of.GetType();
            if (!_fields.TryGetValue(type, out var fields))
                _fields[type] = fields = Array.ConvertAll(new[] { "currentCharge", "hitStopwatchID", "destroyQueued", "hitWall" }, name => type.GetField(name, AccessTools.all));
            // The arrows of Air Channel Dash call it otherwise. Without it they would go on striking in flight.
            if (fields[Blows] == null) fields[Blows] = type.GetField("hitCDStopwatchID", AccessTools.all);
            return fields[which];
        }

        private const int Charge = 0, Blows = 1, Ending = 2, AtWall = 3;

        private static T Of<T>(object of, string name) => (T)AccessTools.Field(of.GetType(), name).GetValue(of);

        private static bool Is(object of, int which) => Field(of, which)?.GetValue(of) is bool flag && flag;

        internal static Flight Remember(Projectile shot)
        {
            var box = shot.attackBox;
            var circle = box.collider as CircleCollider2D;
            return new Flight
            {
                Shot = shot, Speed = shot.moveSpeed, FlyTime = shot.flyTime, At = shot.transform.position,
                FlightLeft = ChaosStopwatch.GetRemainingTime(FlightClock(shot)), LifeLeft = ChaosStopwatch.GetRemainingTime(LifeClock(shot)),
                Charge = Field(shot, Charge)?.GetValue(shot) is int charge ? charge : 0,
                Collides = !shot.ignoreProjectileCollisions, Steers = shot.updateVelocity,
                ThroughWalls = shot.goThroughWalls, Way = shot.moveVector,
                BoxOn = box.gameObject.activeSelf, HitsOn = box.collider != null && box.collider.enabled, Radius = circle != null ? circle.radius : 0f,
                WallOn = shot.wallCollider != null && shot.wallCollider.enabled,
                OrbitOn = shot is VacuumFlame && Of<GameObject>(shot, "orbitSpriteObj").activeSelf,
                SpriteScale = shot.projectileSpriteRenderer != null ? shot.projectileSpriteRenderer.transform.localScale : Vector3.one,
                Info = box.atkInfo, Knockback = box.atkInfo != null ? box.atkInfo.knockbackMultiplier : 0f, KnockbackOverride = box.knockbackMultiplierOverride,
                OnCollider = box.attackCollisionEventHandlers, OnEntity = box.entityCollisionEventHandlers
            };
        }

        /// <summary>It goes on as if it had touched nobody. How far it is from the place of the touch then, or -1: it has burst or is at a wall.</summary>
        internal static float GoOn(Flight was, FieldInfo met, float since)
        {
            var shot = was.Shot;
            if (shot == null || !shot.gameObject.activeInHierarchy || !(bool)met.GetValue(shot) || Is(shot, Ending) || Is(shot, AtWall)) return -1f;
            if (Field(shot, Blows)?.GetValue(shot) is int blows) ChaosStopwatch.Stop(blows);
            Field(shot, Charge)?.SetValue(shot, was.Charge);
            met.SetValue(shot, false);
            // The touch marked a Vacuum Flame as used up (Projectile.HandleCollision), so it opened where it was put, up to 1.5 units too
            // early. One that stood still by then has ended by the host's word (PropSync.EndShot).
            if (was.Speed > 0f) shot.flagForReset = false;

            shot.moveSpeed = was.Speed;
            shot.updateVelocity = was.Steers;
            shot.ignoreProjectileCollisions = !was.Collides;
            shot.flyTime = was.FlyTime;
            Rest(FlightClock(shot), was.FlightLeft - since);
            Rest(LifeClock(shot), was.LifeLeft - since);
            if (shot.wallCollider != null) shot.wallCollider.enabled = was.WallOn;

            var box = shot.attackBox;
            box.atkInfo = was.Info;
            if (was.Info != null) was.Info.knockbackMultiplier = was.Knockback; // the Water Ball changes it in the same one
            box.knockbackMultiplierOverride = was.KnockbackOverride;
            box.attackCollisionEventHandlers = was.OnCollider;
            box.entityCollisionEventHandlers = was.OnEntity;
            if (box.collider is CircleCollider2D circle) circle.radius = was.Radius;

            if (shot is WindFalcon falcon) Unlock(falcon, was);
            float far = Fly(was, since);
            if (shot is WindBall) Close((WindBall)shot);
            else if (shot is VacuumFlame) Close((VacuumFlame)shot, was);
            // Last, so that it does not touch anybody at the old place.
            if (box.collider != null) box.collider.enabled = was.HitsOn;
            box.gameObject.SetActive(was.BoxOn);
            return far;
        }

        // A clock that is over ends the flight in the next Update, as it always does.
        private static void Rest(int clock, float sec)
        {
            if (sec > 0f) ChaosStopwatch.Refresh(clock, sec);
            else ChaosStopwatch.Stop(clock);
        }

        private static float Fly(Flight was, float since)
        {
            var shot = was.Shot;
            Vector2 way = shot.moveVector.normalized;
            float far = shot.moveVector.magnitude * was.Speed * Mathf.Clamp(since, 0f, Mathf.Max(0f, was.FlightLeft));
            if (!shot.goThroughWalls)
            {
                var wall = Physics2D.Raycast(was.At, way, far + BesideWall, ChaosCollisions.layerAllWallAndObst);
                if (wall.collider != null) far = Mathf.Max(0f, wall.distance - BesideWall);
            }
            Vector2 to = was.At + way * far;
            if (shot.rigidbody2D != null) shot.rigidbody2D.position = to;
            shot.transform.position = new Vector3(to.x, to.y, shot.transform.position.z);
            return far;
        }

        // What WindFalcon.SetLockOnParams, Dive and Reposition have changed.
        private static void Unlock(WindFalcon falcon, Flight was)
        {
            void Set(string name, object? to) => AccessTools.Field(typeof(WindFalcon), name).SetValue(falcon, to);
            Set("targetEntity", null);
            Set("repositioning", false);
            Set("hitCount", 0);
            FalconTurns.TakenBack(falcon);
            var mark = Of<GameObject>(falcon, "lockOnMarker");
            if (mark != null) Object.Destroy(mark);
            Set("lockOnMarker", null);
            falcon.goThroughWalls = was.ThroughWalls;
            falcon.moveVector = was.Way;
            falcon.isPointedAtMoveVector = false; // it turns that way in its next step
            falcon.attackBox.knockbackOverwriteVector = was.Way;
            falcon.anim.Play("Idle", -1, 0f);
        }

        /// <summary>The host's falcon met another one: this one, or the five that it has called here, dive at that one.</summary>
        internal static void FalconsGoFor(WindFalcon falcon, Entity? met, Entity target)
        {
            if (target.hurtBoxTransform == null) return;
            foreach (var one in falcon.disableOnHit ? CalledBy(falcon, met) : new List<WindFalcon> { falcon })
            {
                if (one == null || !Of<bool>(one, "targetHit")) continue;
                AccessTools.Field(typeof(WindFalcon), "targetEntity").SetValue(one, target);
                var mark = Of<GameObject>(one, "lockOnMarker");
                if (mark == null) continue;
                mark.transform.SetParent(target.hurtBoxTransform);
                mark.transform.position = target.hurtBoxTransform.position;
            }
        }

        // The five that the signature's has called. It is gone itself by then, but what it knew can still be read.
        private static List<WindFalcon> CalledBy(WindFalcon first, Entity? met)
        {
            var all = new List<WindFalcon>();
            foreach (var one in Object.FindObjectsOfType<WindFalcon>())
                if (Of<bool>(one, "skipInitialAirBurst") && !ReferenceEquals(met, null) && ReferenceEquals(Of<Entity>(one, "targetEntity"), met)
                    && ReferenceEquals(one.parentEntity, first.parentEntity)) all.Add(one);
            return all;
        }

        private static bool SendAway(WindFalcon first, Entity target, float since)
        {
            var all = CalledBy(first, target);
            foreach (var one in all)
            {
                if (SyncRecorder.On) SyncRecorder.ProjectileTakenBack(one, one.parentEntity, SyncRecorder.OnClock(since), true);
                one.ResetProjectile();
            }
            return all.Count > 0;
        }

        // What WindBall.OnTargetHit has begun, put out as in its ResetProjectile.
        private static void Close(WindBall ball)
        {
            foreach (var effect in Of<ParticleEffect[]>(ball, "windBallEffects"))
                if (effect != null) effect.Stop();
            var twirl = Of<ParticleEffect>(ball, "windTwirlEffect");
            if (twirl != null) twirl.Stop();
            var sound = Of<AudioSource>(ball, "loopAudio");
            if (sound != null) sound.Stop();
            AccessTools.Field(typeof(WindBall), "loopAudio").SetValue(ball, null);
            foreach (string name in new[] { "windPartSys0", "windPartSys1" })
            {
                var wind = Of<ParticleSystem>(ball, name);
                if (wind != null) wind.Play();
            }
        }

        // The same for VacuumFlame. The small flames are the signature's.
        private static void Close(VacuumFlame flame, Flight was)
        {
            foreach (var effect in Of<VortexParticleEffect[]>(flame, "vortEffects"))
                if (effect != null) effect.Stop();
            var small = Of<VacuumFlameSmall[]>(flame, "vacuumSmallArray");
            for (int i = 0; i < small.Length; i++)
            {
                if (small[i] != null) small[i].CleanUp();
                small[i] = null!;
            }
            foreach (string name in new[] { "flameRing0", "flameRing1" })
            {
                var ring = Of<ParticleSystem>(flame, name);
                if (ring != null) ring.gameObject.SetActive(false);
            }
            Of<GameObject>(flame, "orbitSpriteObj").SetActive(was.OrbitOn);
            if (flame.projectileSpriteRenderer != null) flame.projectileSpriteRenderer.transform.localScale = was.SpriteScale;
        }

        /// <summary>Puts out what the touch of this one has made. False: there is nothing any more.</summary>
        internal static bool PutOut(MeetingBook.Meeting meeting, Entity? target, string? category, float since)
        {
            switch (meeting.By)
            {
                case Catcher.ReboundRock: return Crumbles(meeting.Who as EarthRebound);
                case Catcher.ExplosiveCharge: return target != null && Defuse(meeting.Caster, target, category, since);
                case Catcher.TornadoKick: return target != null && Calm(meeting.Caster, target, category, since);
                case Catcher.Lunge: return target != null && LungeMarks.TakeBack(target, meeting.Clock);
                case Catcher.Bolas: return Of<bool>(meeting.Who!, "isUltimate") && Dry(meeting.Caster, new Vector2(meeting.WhomX, meeting.WhomY), category, since);
                case Catcher.LightningSword: return target != null && Unsummon(meeting.Caster, target, category, since);
                case Catcher.IonSpike: return target != null && Unspike(meeting.Caster, (IonSpike)meeting.Who!, target, since);
                case Catcher.Falcon: return target != null && SendAway((WindFalcon)meeting.Who!, target, since);
                case Catcher.HeroicLeap:
                    var leap = (Player.UseHeroicLeap)meeting.Who!;
                    if (!AttackDice.LastCast(meeting.Caster, meeting.Cast.Skill).Equals(meeting.Cast)) return false; // that one is over
                    HeldTarget.LetGo(leap); // done already if the host said so
                    return !HeldTarget.TakesAlong(leap);
                case Catcher.Tendril: return Withers(meeting.Caster, (CreepingTendril)meeting.Who!, since);
                default:
                    if (meeting.Who is PhantomRogue rogue) Diagnostics.TurnRecorder.MetHereOnly(rogue);
                    // Said aloud: an arrow of Air Channel Dash went on striking on both guests, and no log said that nothing takes it back (moments-random 2026-12-29_00-15-02, 36.8 s).
                    ThrottledLog.Info("arcana-stays", $"[Meets] P{meeting.Caster}'s {meeting.By} met somebody here and not on the host; nothing takes that back");
                    return false;
            }
        }

        // Those of one touch come in the same frame and strike a good second later (IonSpike.CreateIonSpike).
        private static bool Unspike(int caster, IonSpike first, Entity target, float since)
        {
            const float SameTouchSec = 0.15f, WaitsSec = 1.125f;
            // Else the word about the same one, if it comes yet, would do nothing.
            Of<List<Entity>>(first, "hitList").Remove(target);
            bool any = false;
            foreach (var spike in Object.FindObjectsOfType<IonSpike>())
            {
                if (ReferenceEquals(spike, first) || Of<bool>(spike, "attackStarted") || !ReferenceEquals(Of<FollowTransform>(spike, "followScript").followTransform, target.hurtBoxTransform)) continue;
                var attack = Of<Attack>(spike, "attack");
                if (!IsBy(attack, Of<string>(first, "skillCat"), Of<string>(first, "skillID"))) continue;
                float age = WaitsSec - ChaosStopwatch.GetRemainingTime(Of<int>(spike, "delayStopwatchID"));
                if (Mathf.Abs(age - since) > SameTouchSec) continue;
                if (SyncRecorder.On) SyncRecorder.ThingTakenBack(caster, nameof(IonSpike), attack.atkInfo.skillID, SyncRecorder.OnClock(since), true);
                var sparks = Of<ParticleEffect>(spike, "lightningEmitter");
                if (sparks != null) sparks.Stop();
                Object.Destroy(spike.gameObject);
                any = true;
            }
            return any;
        }

        // It and those that have grown from it since.
        private static bool Withers(int caster, CreepingTendril first, float since)
        {
            bool any = false;
            for (var next = Of<CreepingTendril>(first, "currentCT"); next != null; next = Of<CreepingTendril>(next, "currentCT"))
            {
                if (Of<bool>(next, "queueEndAttack")) continue;
                if (SyncRecorder.On) SyncRecorder.ThingTakenBack(caster, nameof(CreepingTendril), Player.UseCreepingTendril.staticID, SyncRecorder.OnClock(since), true);
                AccessTools.Method(typeof(CreepingTendril), "EndAttack").Invoke(next, new object[] { 0f });
                any = true;
            }
            return any;
        }

        /// <summary>The host's tendril met another one: this one can take hold once more. False: it is gone.</summary>
        internal static bool GrowsAgain(CreepingTendril first)
        {
            if (first == null) return false;
            AccessTools.Field(typeof(CreepingTendril), "queueEndAttack").SetValue(first, false);
            return true;
        }

        /// <summary>It goes on as before it met one that cannot be pushed. False: it is over.</summary>
        internal static bool SpeedsUp(DragonStomp stomp, Vector2 way)
        {
            if (stomp == null || Of<bool>(stomp, "stopSpawning") || way.sqrMagnitude <= stomp.moveVector.sqrMagnitude) return false;
            stomp.moveVector = way;
            AccessTools.Field(typeof(DragonStomp), "moveStopped").SetValue(stomp, false);
            return true;
        }

        /// <summary>An Earth Wheel as it was before it met somebody.</summary>
        internal sealed class Roll
        {
            public EarthWheel Wheel = null!;
            public Vector2 At, Size;
            public float Speed;
        }

        internal static Roll Remember(EarthWheel wheel) => new Roll
        {
            Wheel = wheel, At = wheel.transform.position, Size = Of<BoxCollider2D>(wheel, "atkCollider").size, Speed = Of<NumVarStatMod>(wheel, "moveSpeedMod").modValue
        };

        /// <summary>It rolls on as if it had touched nobody, from where it would be by now. False: it has crumbled.</summary>
        internal static bool RollsOn(Roll was, float since)
        {
            var wheel = was.Wheel;
            if (wheel == null || Of<bool>(wheel, "destroyQueued") || !Of<bool>(wheel, "entityHit")) return false;
            void Set(string name, object to) => AccessTools.Field(typeof(EarthWheel), name).SetValue(wheel, to);
            ChaosStopwatch.Stop(Of<int>(wheel, "hitCDStopwatchID"));
            Set("entityHit", false);
            Of<BoxCollider2D>(wheel, "atkCollider").size = was.Size;

            // As in its FixedUpdate. The clock for that has run on.
            float speed = Mathf.Lerp(Of<float>(wheel, "minMoveSpeed"), Of<float>(wheel, "maxMoveSpeed"), Globals.GetSmoothLerpValue(Of<ChaosQuickStopwatch>(wheel, "speedUpTimer").TimePercentage));
            var mod = Of<NumVarStatMod>(wheel, "moveSpeedMod");
            var movement = Of<Movement>(wheel, "movement");
            mod.modValue = speed;
            movement.moveSpeedStat.AddMod(mod);
            if (Of<bool>(wheel, "speedUpCompleted"))
            {
                Set("usingSlowTrailInterval", false);
                Of<ChaosQuickStopwatch>(wheel, "trailTimer").SetDelay((float)AccessTools.Field(typeof(EarthWheel), "trailIntervalFast").GetValue(null), false, false);
            }

            Vector2 way = wheel.targetVector.normalized;
            float far = (was.Speed + speed) / 2f * Mathf.Max(0f, since);
            var wall = Physics2D.Raycast(was.At, way, far + BesideWall, ChaosCollisions.layerAllWallAndObst);
            if (wall.collider != null) far = Mathf.Max(0f, wall.distance - BesideWall);
            Vector2 to = was.At + way * far;
            var body = wheel.GetComponent<Rigidbody2D>();
            if (body != null) body.position = to;
            wheel.transform.position = new Vector3(to.x, to.y, wheel.transform.position.z);
            Of<Attack>(wheel, "attack").collider.enabled = true; // last, as above
            return true;
        }

        // Those of one touch come in the same frame, and those of the next cast much later.
        private static IEnumerable<LightningSwordSummon> SwordsOf(Entity target, string? category, float since)
        {
            const float SameTouchSec = 0.15f, PerOrbit = 2.5f, PerOrbitOfSignature = 6f; // the last two in LightningSwordSummon.Start
            float orbit = (float)AccessTools.Field(typeof(LightningSwordSummon), "orbitDelay").GetValue(null);
            foreach (var sword in Object.FindObjectsOfType<LightningSwordSummon>())
            {
                if (Of<bool>(sword, "orbitCompleted") || !ReferenceEquals(Of<Transform>(sword, "targetTrans"), target.hurtBoxTransform)
                    || !IsBy(Of<Attack>(sword, "attack"), category, Player.UseLightningSword.staticID)) continue;
                float whole = Of<bool>(sword, "isUlt") ? orbit * PerOrbitOfSignature + Of<float>(sword, "atkDelay") : orbit * PerOrbit;
                float age = whole - ChaosStopwatch.GetRemainingTime(Of<int>(sword, "delayStopwatchID"));
                if (Mathf.Abs(age - since) <= SameTouchSec) yield return sword;
            }
        }

        private static bool Unsummon(int caster, Entity target, string? category, float since)
        {
            bool any = false;
            foreach (var sword in SwordsOf(target, category, since))
            {
                if (SyncRecorder.On) SyncRecorder.ThingTakenBack(caster, nameof(LightningSwordSummon), Player.UseLightningSword.staticID, SyncRecorder.OnClock(since), true);
                QuietEnds.Of(sword);
                Object.Destroy(sword.gameObject);
                any = true;
            }
            return any;
        }

        /// <summary>The host's sword met another one: those that it called here and that still circle go for that one. How many.</summary>
        internal static int SwordsGoFor(Entity? met, Entity target, string? category, float since)
        {
            int count = 0;
            if (met == null || target.hurtBoxTransform == null) return count;
            foreach (var sword in SwordsOf(met, category, since))
            {
                AccessTools.Field(typeof(LightningSwordSummon), "targetTrans").SetValue(sword, target.hurtBoxTransform);
                count++;
            }
            return count;
        }

        // One that has met nobody crumbles as soon as it is thrown.
        private static bool Crumbles(EarthRebound? rock)
        {
            if (rock == null || Of<bool>(rock, "destroyQueued")) return false;
            AccessTools.Method(typeof(EarthRebound), "Crumble").Invoke(rock, null);
            AccessTools.Field(typeof(EarthRebound), "targetHit").SetValue(rock, false);
            return true;
        }

        // Up to three charges can burn on the same one: the one that is as old as the touch.
        private static bool Defuse(int caster, Entity target, string? category, float since)
        {
            FireBomb? best = null;
            float least = float.MaxValue;
            foreach (var bomb in Object.FindObjectsOfType<FireBomb>())
            {
                if (!ReferenceEquals(Of<Entity>(bomb, "targetEntity"), target) || !IsBy(Of<Attack>(bomb, "attack"), category, Player.UseExplosiveCharge.staticID)
                    || Of<bool>(bomb, "markedForDestroy")) continue;
                float age = Of<float>(bomb, "fuseTime") * Of<ChaosQuickStopwatch>(bomb, "fuseTimer").TimePercentage;
                if (Mathf.Abs(age - since) >= least) continue;
                least = Mathf.Abs(age - since);
                best = bomb;
            }
            if (best == null) return false;
            // For the comparison: the bomb was written down as it was made (moments-random 2026-12-28_22-25-18, 152.0 s: "only on the guest", though it was put out).
            if (SyncRecorder.On) SyncRecorder.ThingTakenBack(caster, nameof(FireBomb), Player.UseExplosiveCharge.staticID, SyncRecorder.OnClock(since), true);
            Object.Destroy(best.gameObject);
            return true;
        }

        // It follows whom it met and strikes ten times.
        private static bool Calm(int caster, Entity target, string? category, float since)
        {
            foreach (var whirl in Object.FindObjectsOfType<TornadoKickBase>())
            {
                if (!ReferenceEquals(Of<Entity>(whirl, "followEntity"), target) || Of<bool>(whirl, "hitComplete")) continue;
                var attack = Of<Attack>(whirl, "attack");
                if (!IsBy(attack, category, Player.UseTornadoKick.staticID)) continue;
                if (SyncRecorder.On) SyncRecorder.ThingTakenBack(caster, nameof(TornadoKickBase), Player.UseTornadoKick.staticID, SyncRecorder.OnClock(since), true);
                AccessTools.Field(typeof(TornadoKickBase), "hitComplete").SetValue(whirl, true);
                attack.collider.enabled = false;
                whirl.StopTornado();
                return true;
            }
            return false;
        }

        // Pools of true touches can lie beside it.
        private static bool Dry(int caster, Vector2 at, string? category, float since)
        {
            PoisonBomb? best = null;
            float least = float.MaxValue;
            foreach (var pool in Object.FindObjectsOfType<PoisonBomb>())
            {
                if (Vector2.Distance(pool.transform.position, at) > PoolReach || Of<bool>(pool, "poisonComplete") || !IsBy(Of<Attack>(pool, "attackBox"), category, "PoisonBurst")) continue;
                float age = Of<float>(pool, "poisonDuration") - ChaosStopwatch.GetRemainingTime(Of<int>(pool, "durationStopwatchID"));
                if (Mathf.Abs(age - since) >= least) continue;
                least = Mathf.Abs(age - since);
                best = pool;
            }
            if (best == null) return false;
            if (SyncRecorder.On) SyncRecorder.ThingTakenBack(caster, nameof(PoisonBomb), "PoisonBurst", SyncRecorder.OnClock(since), true);
            AccessTools.Field(typeof(PoisonBomb), "poisonComplete").SetValue(best, true);
            AccessTools.Method(typeof(PoisonBomb), "StopPoison").Invoke(best, null);
            Object.Destroy(best.gameObject, 1f); // its cloud goes by itself
            return true;
        }

        private static bool IsBy(Attack? attack, string? category, string id) =>
            attack != null && attack.atkInfo != null && attack.atkInfo.skillCategory == category && attack.atkInfo.skillID == id;
    }
}
