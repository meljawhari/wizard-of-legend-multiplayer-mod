using System;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    // What the recorder cannot see by looking at the game once per frame. Applied with the mod's other
    // patches if recording is on, or when it starts for the first time, so a player who never records runs
    // without any of these.
    internal static class RecorderHooks
    {
        private static bool _added;

        internal static void AddTo(PatchQueue queue, Harmony harmony)
        {
            if (_added) return;
            _added = true;
            void Hook(Type type, string name, string? prefix = null, string? postfix = null, string? finalizer = null) =>
                queue.Add($"recorder: {type.Name}.{name}", () => Apply(harmony, type, name, prefix, postfix, finalizer));

            // The one of that name which all others of it call.
            void HookPlace(string name, int given) => queue.Add($"recorder: AttackGeneric.{name}", () =>
            {
                var method = AccessTools.GetDeclaredMethods(typeof(AttackGeneric)).Find(m => m.Name == name && m.GetParameters().Length == given);
                if (method == null) Plugin.Log.LogWarning($"[Recorder] AttackGeneric.{name} not found; its place is written down late.");
                else harmony.Patch(method, Own("AttackPlaced"));
            });

            TurnRecorder.AddTo(queue, harmony);
            Hook(typeof(FSM), "ChangeState", prefix: "StateChanging");
            Hook(typeof(Player), "OnDestroy", prefix: "WizardRemoved");
            Hook(typeof(EnemyStateSync), "AssignNetId", postfix: "EnemyBound");
            Hook(typeof(EnemyStateSync), "ResetLevel", postfix: "LevelReset");
            Hook(typeof(MeshGenerator), "InitUVs", postfix: "LayerDrawn");
            Hook(typeof(MeshGenerator), "GenerateMeshes", postfix: "FloorBuilt");
            // The game announces every projectile itself, reused ones included, and some twice (SyncRecorder.ProjectileSpawned).
            Projectile.projectileSpawnEvent += ProjectileSpawned;
            Hook(typeof(AirSpinner), "ResetProjectile", prefix: "SpinnerEnds");

            // Everything that can hurt is set up with the first. What is thrown lands where the second says.
            Hook(typeof(Attack), "SetAttackInfo", postfix: "AttackSet");
            HookPlace("CircleAttack", 3);
            HookPlace("RectAttack", 7);
            Hook(typeof(ThrownItem), "InitThrow", postfix: "Thrown");
            // What strikes later than its data was set. Every other ActivateWave calls this one.
            Hook(typeof(Wave), "ActivateWave", postfix: "PieceCameUp");
            Hook(typeof(Attack), "EnableForOneFrame", postfix: "StrikesAgain");
            // A whirling axe that is thrown, and one that comes back, strikes with other data that it had ready.
            Hook(typeof(WhirlingAxe.AttackState), "FixedUpdate", prefix: "AxeBefore", postfix: "AxeAfter");
            Hook(typeof(PhantomLancer), "OnLanding", prefix: "LancerLands");
            // An archer's arrow exists from the start of the draw, about a second before the shot. What counts is
            // where it flies. (The other archers' ways to draw go through the first; these two shoot in their own way.)
            Hook(typeof(Archer.ArcherAttackSkillState), "CreateProjectile", prefix: "DrawBegins", finalizer: "DrawOver");
            Hook(typeof(Archer.NeutralArcherDoubleState), "CreateProjectile", prefix: "DrawBegins", finalizer: "DrawOver");
            Hook(typeof(SuperArcher.SuperArcherAttackState), "CreateProjectile", prefix: "DrawBegins", finalizer: "DrawOver");
            // The bolt of a thunder archer that goes on from one wizard to the next gets other data for that. It is no arrow of its own: a guest's bolt, whose
            // strikes the host names, had none, and an arrow seemed to be missing there (attack-meets-1 2026-12-28_23-57-02, 418.4 s).
            Hook(typeof(ShockSpear), "HandleEntityCollision", prefix: "BoltGoesOn", finalizer: "DrawOver");
            Hook(typeof(Archer.ArcherAttackSkillState), "ReleaseProjectile", postfix: "ArrowShot");
            Hook(typeof(FlameArcher.FlameArcherFireArrowState), "ReleaseProjectile", postfix: "ArrowsShot");
            Hook(typeof(FrostArcher.FrostArcherAttackState), "ReleaseProjectile", postfix: "ShardShot");
            Hook(typeof(SuperArcher.SuperArcherAttackState), "ReleaseProjectile", postfix: "SuperArrowShot");

            Hook(typeof(BasicMinion), "Start", postfix: "MinionAppeared");
            Hook(typeof(Seeker), "Start", postfix: "MinionAppeared");
            // The lightning boss's metal orbs, which are no minions and whose states nothing above writes down: made, burst, gone.
            Hook(typeof(OrbMetalFamiliar), "Start", postfix: "OrbMade");
            Hook(typeof(OrbMetalFamiliar.BurstAttackState), "OnEnter", postfix: "OrbBursts");
            Hook(typeof(OrbMetalFamiliar.MetalDeadState), "OnEnter", postfix: "OrbGone");

            // Two sounds that one screen had and another had not, whose cause no recording showed (ONEROW): who was touched, and where.
            Hook(typeof(OverdriveRegenZone), "OnTriggerEnter2D", postfix: "ZoneEntered");
            Hook(typeof(Projectile), "HandleCollision", prefix: "ShardTouches");
            // An arrow that ended in the open field on the host and flew on for the guest, and no recording said at what (spells-versus-air-guest 2026-12-29_23-34-34, 95.9 s).
            Hook(typeof(Arrow), "ResetProjectile", prefix: "ArrowEnds");

            Hook(typeof(Gold), "OnTriggerStay2D", "GoldBefore", "GoldAfter");
            Hook(typeof(Platinum), "OnTriggerStay2D", "PlatinumBefore", "PlatinumAfter");
            Hook(typeof(HealthPowerup), "OnTriggerEnter2D", "PickupBefore", "HealthAfter");
            Hook(typeof(ItemDrop), "OnTriggerStay2D", "PickupBefore", "ItemAfter");
            Hook(typeof(ItemDrop), "OnInteract", "PickupBefore", "ItemAfter");
            Hook(typeof(SkillDrop), "OnInteract", "PickupBefore", "SkillAfter");

            // Effects that say nothing about the other screens: the hub's broom wanders at random on each PC,
            // and a practice dummy that has no number of the host's is this screen's own (TrainingDummies.IsOwn).
            Hook(typeof(BroomNpc), "EmitDust", "OwnBefore", finalizer: "OwnAfter");
            Hook(typeof(TrainingDummy), "Reset", "HomeBefore", finalizer: "BodyAfter");
            // What such a dummy shows itself: its ice, its stars, its fall. A blow met it on one screen and went past it on the other, where it still lay
            // elsewhere (swap-press 2026-12-28_15-52-12, 25.6 s). What the blow itself shows is recorded as ever.
            Hook(typeof(Entity.FrozenState), "OnEnter", "BodyBefore", finalizer: "BodyAfter");
            Hook(typeof(Entity.HurtState), "OnEnter", "BodyBefore", finalizer: "BodyAfter");
            Hook(typeof(Entity.FallState), "OnEnter", "BodyBefore", finalizer: "BodyAfter");
            Hook(typeof(BossDummy.BossDummyHurtState), "HandleStunEffect", "StarsBefore", finalizer: "BodyAfter");
            Hook(typeof(FrozenOverlay), "LetItGo", "IceEnds", finalizer: "BodyAfter");

            // Everything the game takes from PoolManager to show an effect. Most are ParticleEffects,
            // whose subclasses all call these two; the rest have a class and a start method of their own.
            Hook(typeof(ParticleEffect), "Emit", postfix: "ParticlesThrown");
            Hook(typeof(ParticleEffect), "Play", postfix: "ParticlesShown");
#if DEBUG
            Hook(typeof(ParticleEffect), "Play", postfix: "ParticlesGoOn");
#endif
            Hook(typeof(SectionedTrailEmitter), "Emit", postfix: "TrailShown");
            Hook(typeof(AnimEffect), "Play", postfix: "EffectShown");
            Hook(typeof(DustEmitter), "EmitCircle", postfix: "EffectShown");
            Hook(typeof(EmoteRandomizer), "HandleTimer", prefix: "CrowdBefore", finalizer: "CrowdAfter");
            Hook(typeof(DustEmitter), "EmitDirBurst", postfix: "EffectShown");
            Hook(typeof(DashAirBurst), "BaseBurst", postfix: "EffectShown");
            Hook(typeof(FloorCrackEffect), "Crack", postfix: "EffectShown");
            Hook(typeof(SpawnPortal), "Spawn", postfix: "EffectShown");
            Hook(typeof(IcicleFormEffect), "Play", postfix: "EffectShown");
            Hook(typeof(StunEffect), "Play", postfix: "StarsShown");
            Hook(typeof(MeteorStrike), "Initialize", postfix: "EffectShown");
            Hook(typeof(CursedAura), "Play", postfix: "EffectShown");
            Hook(typeof(VortexParticleEffect), "Play", postfix: "EffectShown");
            Hook(typeof(VinePull), "Initialize", postfix: "VineShown");
            Hook(typeof(DoTManager), "AddDot", postfix: "StatusBegun");
            Hook(typeof(PoisonCircle), "Play", postfix: "EffectShown");
            Hook(typeof(LightningBlastEffect), "Play", postfix: "EffectShown");
            Hook(typeof(PowerUpEffect), "Activate", postfix: "GlowShown");
            Hook(typeof(MiniBossAura), "Play", postfix: "EffectShown");
            Hook(typeof(FrozenOverlay), "Freeze", postfix: "IceShown");
            Hook(typeof(FireExplosion), "Explode", postfix: "EffectShown");
            Hook(typeof(Fireball), "PlayImpact", prefix: "BallBursts");
            Hook(typeof(Twister), "OnTargetHit", prefix: "TwisterTouches");
            Hook(typeof(BlizzardIcicle), "Emit", postfix: "EffectShown");
            Hook(typeof(Arcana), "Start", postfix: "EffectShown");
            Hook(typeof(Arcana), "InitCardSettings", postfix: "EffectShown"); // an enemy's card: Spawn comes just before, while it still lies where the pool had it
#if DEBUG
            queue.Add("recorder: sounds", () => SoundRecorder.AddTo(harmony));
            SoundRecorder.AddAsksTo(queue, harmony);
#endif
            Hook(typeof(OverdriveEffects), "Burst", postfix: "EffectShown");
            // These are not taken from there, and go by their class.
            foreach (var type in new[] { typeof(ReflectShield), typeof(ExplosionShield), typeof(FlameShield), typeof(BoulderShield), typeof(BabylonScalesEffect), typeof(ChaosBarrier) })
                Hook(type, "Start", postfix: "PictureShown");
            Hook(typeof(OverdriveCard), "Awake", postfix: "PictureShown");
            // What fights beside a wizard or stands there in its place, with the look that it has.
            foreach (var type in new[] { typeof(ChaosClone), typeof(ChaosDropClone), typeof(LightningShadow), typeof(DecoyDash), typeof(IceDecoy), typeof(PhantomArcher), typeof(PhantomKnight),
                         typeof(PhantomLancer), typeof(PhantomMage), typeof(PhantomOrb), typeof(PhantomRogue), typeof(PhantomSummoner), typeof(Snowman), typeof(Turret), typeof(ChaosMinion),
                         typeof(ChargeFamiliar), typeof(ProjectileFamiliar), typeof(ItemFamiliar), typeof(Ghost) })
                Hook(type, "Start", postfix: "LikenessShown");
            // None of them gets other colours after that: a familiar has its element before it starts, a phantom knight takes its colour there.
            // What changes later belongs to a blow and passes with it (a leap in front of the others, the eye of a turret).

            Hook(typeof(StageTitleUI), "Announce", postfix: "TitleShown");
            // Where the colour is set. The method that makes the coroutine is short enough to be inlined.
            Hook(FlashSteps, "MoveNext", prefix: "FlashBegins");

            // What lies on a body until it is taken off (BodySigns).
            Hook(typeof(FrozenOverlay), "Freeze", postfix: "IceOnBody");
            Hook(typeof(StunEffect), "Play", postfix: "StarsOnBody");
            Hook(typeof(MiniBossAura), "Play", postfix: "AuraOnBody");
            Hook(typeof(Inventory), "AnnounceItemEvent", postfix: "RelicChanged");

            // Warnings before an attack.
            Hook(typeof(CastingCircle), "ActivateWithoutParams", postfix: "CircleDrawn");
            Hook(typeof(TargetLine), "IsVisible", prefix: "LineShown");
            Hook(typeof(AirBoss.AirBossAirRailState), "InitLockOn", prefix: "LocksOn", postfix: "LockedOn");
            Hook(typeof(LightningWarning), "Init", postfix: "LightningAhead");
            Hook(typeof(BoulderDrop), "Start", postfix: "GroundWarns");
            Hook(typeof(UnstableGround), "Start", postfix: "GroundWarns");
            Hook(typeof(ExplosiveBarrel), "Break", postfix: "GroundWarns");
        }

        // Every method of that name declared by the type itself. A hook that cannot be placed only
        // loses its kind of record. A hook that asks for __instance must not go on a static method: it
        // would throw inside the game's own code.
        private static void Apply(Harmony harmony, Type type, string name, string? prefix, string? postfix, string? finalizer)
        {
            try
            {
                int found = 0;
                foreach (var method in AccessTools.GetDeclaredMethods(type))
                {
                    if (method.Name != name || method.IsAbstract) continue;
                    harmony.Patch(method, Own(prefix), Own(postfix), finalizer: Own(finalizer));
                    found++;
                }
                if (found == 0) Plugin.Log.LogWarning($"[Recorder] {type.Name}.{name} not found; not recorded.");
            }
            catch (Exception e) { Plugin.Log.LogError($"[Recorder] {type.Name}.{name} could not be hooked: {e.Message}"); }
        }

        private static HarmonyMethod? Own(string? name) =>
            name == null ? null : new HarmonyMethod(typeof(RecorderHooks), name);

        // ── Hooks. Each one but LayerDrawn first tests SyncRecorder.On. ─────────────────────

        private static void StateChanging(FSM __instance, string __0, bool __1, bool __runOriginal)
        {
            if (SyncRecorder.On && __runOriginal) SyncRecorder.StateChanging(__instance, __0, __1);
        }

        private static void WizardRemoved(Player __instance)
        {
            if (SyncRecorder.On) SyncRecorder.WizardRemoved(__instance);
        }

        private static void EnemyBound(Enemy __0, int __1)
        {
            if (SyncRecorder.On && __1 >= 0) SyncRecorder.EnemyBound(__0, __1);
        }

        // This one and the next are static in the game: no __instance.
        private static void LayerDrawn(TileGrid __0, string __1, Vector2[] __result)
        {
            // Also while nothing is recorded: the next recording may begin on this floor.
            if (ReferenceEquals(__0, Level.tileGrid)) SyncRecorder.LayerDrawn(__0, __1, __result);
        }

        private static void FloorBuilt(TileGrid __0)
        {
            if (SyncRecorder.On && ReferenceEquals(__0, Level.tileGrid)) SyncRecorder.FloorBuilt(__0);
        }

        private static void LevelReset()
        {
            if (SyncRecorder.On) SyncRecorder.LevelReset();
        }

        private static void ProjectileSpawned(Projectile projectile)
        {
            if (SyncRecorder.On) SyncRecorder.ProjectileSpawned(projectile);
        }

        // A blow ends the spinner of Air Spin with the wizard's cast. In the frame in which it was made the game has not announced it yet and never will: after a
        // frame of 136 ms a guest made one and ended it at once, and its recording said that there had been none (versus-match 2026-12-28_05-10-35, 304.6 s).
        private static void SpinnerEnds(AirSpinner __instance)
        {
            if (SyncRecorder.On) SyncRecorder.ProjectileEnds(__instance);
        }

        private static void AttackSet(Attack __instance)
        {
            if (SyncRecorder.On && !_drawing) SyncRecorder.AttackSet(__instance);
        }

        private static void PieceCameUp(Attack[] ___wavePoolAttacks, int ___waveCount, int ___wavesElapsed, Vector2 ___activationPosition)
        {
            if (!SyncRecorder.On || ___wavePoolAttacks == null || ___waveCount >= ___wavePoolAttacks.Length) return;
            var attack = ___wavePoolAttacks[___waveCount];
            if (attack != null) SyncRecorder.StrikesAgain(attack, ___activationPosition, ___wavesElapsed);
        }

        private static void StrikesAgain(Attack __instance)
        {
            if (SyncRecorder.On) SyncRecorder.StrikesAgain(__instance, __instance.transform.position, 0);
        }

        private static void AxeBefore(WhirlingAxe.AttackState __instance, out AttackInfo? __state) => __state = SyncRecorder.On ? __instance.parent.attack.atkInfo : null;

        private static void AxeAfter(WhirlingAxe.AttackState __instance, AttackInfo? __state)
        {
            var attack = SyncRecorder.On ? __instance.parent.attack : null;
            if (attack != null && !ReferenceEquals(attack.atkInfo, __state)) SyncRecorder.StrikesAgain(attack, attack.transform.position, 0);
        }

        private static void AttackPlaced(AttackGeneric __instance, Vector3 __0)
        {
            if (SyncRecorder.On) SyncRecorder.AttackPlaced(__instance.attack, __0);
        }

        private static bool _drawing;

        private static void DrawBegins(out bool __state)
        {
            __state = _drawing;
            _drawing = true;
        }

        private static void BoltGoesOn(ShockSpear __instance, out bool __state)
        {
            __state = _drawing;
            if (!(__instance.parentEntity is Player)) _drawing = true; // after its end a bolt belongs to nobody
        }

        private static void DrawOver(bool __state) => _drawing = __state;

        private static void ArrowShot(Archer.ArcherAttackSkillState __instance, bool __runOriginal)
        {
            if (__runOriginal && SyncRecorder.On) SyncRecorder.ArrowShot(__instance.parent, __instance.currentProjectile);
        }

        private static void ArrowsShot(FlameArcher.FlameArcherFireArrowState __instance, FireArrow[] ___fireArrowArray, bool __runOriginal)
        {
            if (!__runOriginal || !SyncRecorder.On) return;
            foreach (var arrow in ___fireArrowArray) SyncRecorder.ArrowShot(__instance.parent, arrow);
        }

        private static void ShardShot(FrostArcher.FrostArcherAttackState __instance, IceShard ___currentIS, bool __runOriginal)
        {
            if (__runOriginal && SyncRecorder.On) SyncRecorder.ArrowShot(__instance.parent, ___currentIS);
        }

        private static void ZoneEntered(OverdriveRegenZone __instance, Collider2D __0)
        {
            var wizard = __0.transform.parent != null ? __0.transform.parent.GetComponent<Player>() : null;
            if (!SyncRecorder.On || wizard == null) return;
            var zone = __instance.GetComponent<Collider2D>().bounds;
            SyncRecorder.Feel("zoneEntered", wizard.playerID, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "ready={0} at={1:F2},{2:F2} zone={3:F2},{4:F2},{5:F2},{6:F2}", wizard.overdriveReady, wizard.transform.position.x,
                wizard.transform.position.y, zone.min.x, zone.min.y, zone.max.x, zone.max.y));
        }

        // At a wall it ends first, and the touch is written after it.
        private static void ArrowTouches(Arrow arrow, Collider2D met)
        {
            var at = arrow.transform.position;
            string what = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}/{1} layer={2} at={3:F2},{4:F2} of={5}",
                met.transform.root.name, met.name, LayerMask.LayerToName(met.gameObject.layer), at.x, at.y, OwnerOf(arrow));
            float left = ChaosStopwatch.GetRemainingTime(arrow.flyStopwatchID);
            SyncRecorder.Feel("arrowTouch", left, what);
            if (met.GetComponentInParent<Entity>() == null) ThrottledLog.Info("arrow-met", $"[Recorder] an arrow met {what}, {left:F2} s of its flight left.", 3);
        }

        // Before its time was over. With "touched=False" neither a wall nor a body ended it, but the mod or another shot.
        private static void ArrowEnds(Arrow __instance, bool ___waitingForReset, bool ___hitWall, bool ___collided)
        {
            if (!SyncRecorder.On || ___waitingForReset) return;
            float left = ChaosStopwatch.GetRemainingTime(__instance.flyStopwatchID);
            if (left <= 0f) return;
            var at = __instance.transform.position;
            SyncRecorder.Feel("arrowEnd", left, string.Format(System.Globalization.CultureInfo.InvariantCulture, "wall={0} touched={1} at={2:F2},{3:F2} of={4}",
                ___hitWall, ___collided, at.x, at.y, OwnerOf(__instance)));
        }

        private static string OwnerOf(Arrow arrow) => arrow.parentObject != null ? arrow.parentObject.name : "nobody";

        private static void ShardTouches(Projectile __instance, Collider2D __0)
        {
            if (SyncRecorder.On && __instance is Arrow arrow) ArrowTouches(arrow, __0);
            if (!SyncRecorder.On || !(__instance is IceShard)) return;
            var at = __instance.transform.position;
            SyncRecorder.Feel("shardTouch", 0, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0}/{1} at={2:F2},{3:F2}", __0.transform.root.name, __0.name, at.x, at.y));
        }

        private static void SuperArrowShot(SuperArcher.SuperArcherAttackState __instance, bool __runOriginal)
        {
            if (__runOriginal && SyncRecorder.On) SyncRecorder.ArrowShot(__instance.parent, __instance.currentProjectile);
        }

        private static void Thrown(ThrownItem __instance)
        {
            if (SyncRecorder.On) SyncRecorder.Thrown(__instance);
        }

        private static void LancerLands(PhantomLancer __instance)
        {
            if (SyncRecorder.On) SyncRecorder.LancerLands(__instance);
        }

        private static void MinionAppeared(Entity __instance)
        {
            if (SyncRecorder.On) SyncRecorder.MinionAppeared(__instance);
        }

        private static void OrbMade(OrbMetalFamiliar __instance)
        {
            if (SyncRecorder.On) SyncRecorder.OrbMade(__instance);
        }

        private static void OrbBursts(OrbMetalFamiliar.BurstAttackState __instance)
        {
            if (SyncRecorder.On) SyncRecorder.OrbBursts(__instance);
        }

        private static void OrbGone(OrbMetalFamiliar.MetalDeadState __instance)
        {
            if (SyncRecorder.On) SyncRecorder.OrbGone(__instance);
        }

        private static int _owns; // calls for something that every screen has for itself, one inside the other
        private static bool _own => _owns > 0;

        /// <summary>What is shown and heard now belongs to this screen alone.</summary>
        internal static bool OfThisScreen => _own;

        /// <summary>Bubbles over the crowd of the ending: which one, over whom and when, each screen rolls for itself (EmoteRandomizer).</summary>
        internal static bool OfTheCrowd { get; private set; }

        private static void CrowdBefore() => OfTheCrowd = true;
        private static void CrowdAfter() => OfTheCrowd = false;

        private static void OwnBefore() => _owns++;
        private static void OwnAfter() => _owns--;

        private static void BodyBefore(State<Entity> __instance, out bool __state) => Begins(IsOwnDummy(__instance.parent), out __state);

        private static void HomeBefore(TrainingDummy __instance, out bool __state) => Begins(IsOwnDummy(__instance), out __state);
        private static void StarsBefore(BossDummy ___parent, out bool __state) => Begins(IsOwnDummy(___parent), out __state);
        private static bool IsOwnDummy(Entity? body) => body is TrainingDummy dummy && TrainingDummies.IsOwn(dummy);

        private static void IceEnds(Transform ___targetTrans, out bool __state) =>
            Begins(___targetTrans != null && IsOwnDummy(___targetTrans.GetComponent<TrainingDummy>()), out __state);

        private static void Begins(bool own, out bool __state)
        {
            __state = own;
            if (own) _owns++;
        }

        private static void BodyAfter(bool __state)
        {
            if (__state) _owns--;
        }

        // Its body can stay where the pool keeps it, at (-200, 0), while what one sees of it is elsewhere (SmallFireballExplosion): the place is the emitter's.
        // With a delay the effect calls the same method again when the time has come.
        // None at all: the game leaves the effect where the pool had it, and nobody sees anything (the first whirl of a Wind Ball, refused-sweep-air 2026-12-28_23-28-18, 234.2 s).
        private static void ParticlesThrown(ParticleEffect __instance, float delayTime, bool __runOriginal, ParticleSystem ___effectEmitter, int ___calcParticleCount)
        {
            if (___calcParticleCount != 0) ParticlesShown(__instance, delayTime, __runOriginal, ___effectEmitter);
        }

        private static void ParticlesShown(ParticleEffect __instance, float delayTime, bool __runOriginal, ParticleSystem ___effectEmitter)
        {
            if (SyncRecorder.On && __runOriginal && !_own && delayTime <= 0f)
                SyncRecorder.EffectShown(__instance, SyncRecorder.GameName(__instance), (___effectEmitter != null ? ___effectEmitter.transform : __instance.transform).position, ___effectEmitter);
        }

#if DEBUG
        private static void ParticlesGoOn(ParticleEffect __instance, float delayTime, bool __runOriginal)
        {
            if (SyncRecorder.On && __runOriginal && !_own && delayTime <= 0f) LitEffects.Began(__instance);
        }
#endif

        // Ice that is made only to break (EnemyRecovers) is not seen: the host's was there before and only breaks.
        private static void IceShown(Component __instance, Transform __0, bool __runOriginal)
        {
            if (!EnemyRecovers.OnlyBreaking) ShownOver(__instance, __0, Vector3.zero, __runOriginal);
        }

        // These only learn here whom to follow and go there in their next LateUpdate. Until then they lie where the pool had them, which was another place on each
        // screen (last-moments 2026-12-28_19-10-55: a glow 17 units off, four times). PatchCheck: Placing.cs finds hooks of this kind.
        private static void StarsShown(Component __instance, Transform __1, Vector3 __2, bool __runOriginal) => ShownOver(__instance, __1, __2, __runOriginal);

        private static void GlowShown(Component __instance, Transform __0, bool __runOriginal) => ShownOver(__instance, __0, Vector3.zero, __runOriginal);

        private static void VineShown(Component __instance, Transform __0, Vector2 __3, bool __runOriginal) => ShownOver(__instance, __0, __3, __runOriginal);

        private static void ShownOver(Component effect, Transform? body, Vector3 beside, bool ran)
        {
            if (SyncRecorder.On && ran && !_own) SyncRecorder.EffectShown(effect, SyncRecorder.GameName(effect), (body != null ? body : effect.transform).position + (body != null ? beside : Vector3.zero));
        }

        // A mage's turns to whom it touches first. It can do so before its way was looked at (playthrough-fire 2026-12-28_15-03-34, 336.9 s, both guests).
        private static void TwisterTouches(Twister __instance) => TurnRecorder.Touches(__instance);

        private static void BallBursts(Fireball __instance) => TurnRecorder.Touches(__instance);

        private static void EffectShown(Component __instance, bool __runOriginal)
        {
            if (SyncRecorder.On && __runOriginal && !_own) SyncRecorder.EffectShown(__instance);
        }

        // Its body stays where the pool keeps it, so the place is where the trail begins.
        private static void TrailShown(SectionedTrailEmitter __instance, Vector2 __0)
        {
            if (SyncRecorder.On && !_own) SyncRecorder.EffectShown(__instance, SyncRecorder.GameName(__instance), __0);
        }

        private static void PictureShown(Component __instance)
        {
            if (SyncRecorder.On && !_own) SyncRecorder.EffectShown(__instance, __instance.GetType().Name);
        }

        private static void LikenessShown(Component __instance)
        {
            if (SyncRecorder.On && !_own) SyncRecorder.EffectShown(__instance, __instance.GetType().Name + "." + BodySigns.LikenessOf(__instance));
        }

        private static readonly Type FlashSteps = AccessTools.FirstInner(typeof(Health), t => t.Name.StartsWith("<FlashRed>", StringComparison.Ordinal));
        private static readonly System.Reflection.FieldInfo FlashStep = AccessTools.Field(FlashSteps, "$PC"), FlashOf = AccessTools.Field(FlashSteps, "$this");

        private static void FlashBegins(object __instance)
        {
            if (SyncRecorder.On && (int)FlashStep.GetValue(__instance) == 0) SyncRecorder.BodyFlashed((Health)FlashOf.GetValue(__instance));
        }

        private static void TitleShown(StageTitleUI __instance, string __0, float delayTime, bool __runOriginal)
        {
            if (!SyncRecorder.On || !__runOriginal || string.IsNullOrEmpty(__0)) return;
            SyncRecorder.EffectShown(__instance, BigTexts.NameOf(__0, key => TextManager.GetUIText(key)));
#if DEBUG
            TitleWatch.Asked(__instance, SyncRecorder.LastEffectNumber, delayTime > 0f);
#endif
        }

        // Also while nothing is recorded: the next recording may begin while they are on.
        private static void StatusBegun(DoTEffect __0) => BodySigns.Begun(__0);
        private static void IceOnBody(FrozenOverlay __instance, Transform __0) => BodySigns.PutOn(__instance, __0, "Ice");
        private static void StarsOnBody(StunEffect __instance, Transform __1, bool __runOriginal)
        {
            if (__runOriginal) BodySigns.PutOn(__instance, __1, "Stars");
        }
        private static void AuraOnBody(MiniBossAura __instance, Transform __2) => BodySigns.PutOn(__instance, __2, "BossAura");

        private static void RelicChanged(Entity ___parentEntity, Item __0, bool __1)
        {
            if (SyncRecorder.On && __1 && ___parentEntity is Player wizard) SyncRecorder.RelicPutOn(wizard, __0);
        }

        // One that turns by itself is a decoration of the room.
        private static void CircleDrawn(CastingCircle __instance, Vector3 __1, GameObject ___parentObject)
        {
            if (SyncRecorder.On && !_own && !__instance.autoSpin)
                SyncRecorder.Warned("CastingCircle", ___parentObject != null ? ___parentObject.transform : null, __1, __instance);
        }

        // The air boss's line is shown within this method. On a guest it is then put where the host's lies (BossAimPlaces.LineFromHosts), so its place is written
        // down after that: 1.6 units too far off before (attack-meets 2026-12-28_09-59-50, 601.5 s).
        private static bool _locksOn;
        private static TargetLine? _railLine;

        private static void LocksOn()
        {
            _locksOn = true;
            _railLine = null;
        }

        [HarmonyPriority(Priority.Last)]
        private static void LockedOn()
        {
            _locksOn = false;
            if (SyncRecorder.On && _railLine != null) SyncRecorder.Warned("AimLine", _railLine, _railLine.transform.position, _railLine);
            _railLine = null;
        }

        private static void LineShown(TargetLine __instance, bool __0, bool ___lineVisible)
        {
            if (!SyncRecorder.On || !__0 || ___lineVisible) return;
            if (_locksOn)
            {
                _railLine = __instance;
                return;
            }
            bool laser = __instance.GetComponentInParent<Laser>() != null;
            // The line goes to the arrow only in the next frame. Now it is still beside the body, on the side to which that one looks,
            // so the place that counts is the body's.
            var body = laser ? null : __instance.GetComponentInParent<Entity>();
            SyncRecorder.Warned(laser ? "LaserLine" : "AimLine", __instance, (body != null ? body.transform : __instance.transform).position, __instance);
        }

        private static void LightningAhead(LightningWarning __instance, Vector2 __0)
        {
            if (SyncRecorder.On) SyncRecorder.Warned("LightningWarning", __instance, __0, __instance);
        }

        private static void GroundWarns(Component __instance)
        {
            if (SyncRecorder.On) SyncRecorder.Warned(__instance.GetType().Name, null, __instance.transform.position);
        }

        // Pickups: __state is true when the object could still be taken before the call.
        private static void GoldBefore(bool ___isCollected, out bool __state) =>
            __state = SyncRecorder.On && !___isCollected;

        private static void GoldAfter(Gold __instance, bool ___isCollected, bool __state)
        {
            if (__state && ___isCollected)
                SyncRecorder.PickedUp("gold", RecordWriter.Int(__instance.value), __instance);
        }

        private static void PlatinumBefore(bool ___isCollected, out bool __state) =>
            __state = SyncRecorder.On && !___isCollected;

        private static void PlatinumAfter(Platinum __instance, bool ___isCollected, bool __state)
        {
            if (__state && ___isCollected) SyncRecorder.PickedUp("platinum", "1", __instance);
        }

        private static void PickupBefore(PickupItem __instance, out bool __state) =>
            __state = SyncRecorder.On && __instance.gameObject.activeSelf;

        private static void HealthAfter(HealthPowerup __instance, bool __state)
        {
            if (__state && !__instance.gameObject.activeSelf) SyncRecorder.PickedUp("health", "", __instance);
        }

        private static void ItemAfter(ItemDrop __instance, bool __state)
        {
            if (__state && !__instance.gameObject.activeSelf) SyncRecorder.PickedUp("item", __instance.itemID, __instance);
        }

        private static void SkillAfter(SkillDrop __instance, bool __state)
        {
            if (__state && !__instance.gameObject.activeSelf) SyncRecorder.PickedUp("skill", __instance.skillID, __instance);
        }
    }
}
