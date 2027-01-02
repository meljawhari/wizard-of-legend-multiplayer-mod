using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Whether a wizard is hit, stunned, thrown back or set on fire is decided by the host alone.
    // Attacks run on every instance, but a guest ignores each hit that lands on a wizard there, its
    // own included. The host sends the hits it applied (MsgType.WizardHit) with everything the game
    // decided at random, and the guest puts exactly those through the game's own TakeDamage. So the
    // reaction, push, sound and effects are the game's. HP, death and the signature charge
    // stay with PlayerState, the number comes with HitNumbers.
    // A hit the guest itself lands on another wizard shows its sound and spark at once
    // (HitEffects); the host's news of it then brings the rest.
    [ModFeature]
    internal static class WizardHitSync
    {
        private const string HurtState = "Hurt";
        internal const string FrozenState = "Frozen";
        private const string FallState = "Fall";
        private const string ParryState = "PlayerParry";
        private const string DeadState = "Dead";
        private const float Always = 1e6f; // a chance that beats every resistance
        private const float DiagSec = 5f;

        // Host: a TakeDamage of a wizard that is running. They can nest: an item may answer a hit.
        internal sealed class Running
        {
            public Running? Outer;
            public Health Health = null!;
            public Player Wizard = null!;
            public AttackInfo? LastBefore;
            public int Casting; // the button of the arcana, -1 = none
            public bool Fired;  // and it had done its work
            public bool Invulnerable, Guarded, Parried, RelicParry;
            public byte SetOff;         // see HurtRelics.cs
            public HitOutcome Without;  // what of that did nothing, for a stronger one ran
            public HitOutcome Began;    // every effect: a blow can begin one of its own element and another one
        }
        private static Running? _running;

        private static byte _shownSetOff; // the relics that it set off
        private static HitOutcome _shownWithout; // what of it did nothing there (StrongerStatus)
        private static bool _shownNewest;        // no later one was shown yet
        private static AttackInfo? _shown; // guest: the host's hit that is being applied
#if DEBUG
        internal static bool IsTheHosts(AttackInfo info) => ReferenceEquals(info, _shown);
#endif
        private static Health? _shownOn;
        private static bool _shownGuarded, _shownParried;
        private static readonly System.Reflection.MethodInfo SetHurtDirection =
            AccessTools.Method(typeof(Health), "SetHurtDirection");
        private static BoolVarStatMod _survive = null!, _noStun = null!;
        private static int _count;
        internal static int Stuns { get; private set; } // in this session: host sent, guest shown
        private static float _nextDiag;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static readonly HitNews _news = new HitNews();

        // Host. Each blow goes out only as it falls (HitNews).
        private static void OnPeerJoined(int slot)
        {
            var numbers = new ushort[NetManager.MaxSlots];
            for (int i = 0; i < numbers.Length; i++) numbers[i] = _news.LastBlow(i);
            NetManager.SendToSlot(slot, MsgType.LastBlows, LastBlows.Write(numbers));
        }

        private static void HearLastBlows(byte[] data)
        {
            var numbers = LastBlows.Read(data, NetManager.MaxSlots);
            for (int i = 0; i < numbers.Length; i++) _news.Told(i, numbers[i]);
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.LastBlows, (from, data) => HearLastBlows(data));
            // Before "player state" (605): the game shows no hit on a wizard that is already dead.
            Pump.Add(603, "wizard hits", () =>
            {
                if (LoadingScreen.loading) _news.StopRepeating();
                _news.Repeat(Time.unscaledTime, message => NetManager.SendMsg(MsgType.WizardHit, message));
                if (_news.ToTell(Time.unscaledTime, NetManager.MaxSlots) is ushort[] blows) NetManager.SendMsg(MsgType.LastBlows, LastBlows.Write(blows));
#if DEBUG
                if (_together.Count > 0 && HoldUntil == 0) LetOneGo();
#endif
                Pump.Drain("wizard hits", () => NetManager.DequeueWizardHit(), Receive);
                while (_held.Take(IsDead, Time.unscaledTime, out var hit, CastIsToCome, StepOfItsCast)) GuestReceive(hit);
                CatchUp();
            });
        }

        // The game's own blows come before the animators run in a frame, this stage after them. The stun ends when its animation
        // has played, so here each lasted a frame longer than on the host (enemies-thunder, 2026-12-27: 11 to 15 ms).
        private static void CatchUp()
        {
            for (int slot = 0; _stunnedNow != 0; slot++, _stunnedNow >>= 1)
                if ((_stunnedNow & 1) != 0 && WizardOf(slot) is Player wizard && wizard.anim != null && wizard.fsm.currentStateName == HurtState)
                    wizard.anim.Update(Time.deltaTime);
        }

        private static int _stunnedNow; // guest: bits of the slots whose stun has begun in this frame
        private static Player? _stunned; // guest: the wizard that the hit being applied stuns
        private static float _stun;      // and for how long, as a multiple of the animation

        // A blow on a stunned wizard leaves it what is left of the longer stun. How much that is hangs on where its animation stood,
        // and two blows of one frame of the host can come in two frames here: a guest's wizard then lay for 0.35 s, the host's for
        // 0.07 s. So the host says what came out.
        // The stars over a stunned wizard: the game shows them if the length of its animation times the stun is long enough. It looks that length up
        // by the wizard's direction, and there is none to the left: a wizard that had only been hit while it faced left never had
        // stars. The first other blow ends that, and it can be another one on each screen (boss-sync-last3 2026-12-28_01-35-07, the
        // guest's own wizard had none). All directions are of the same length, so it is taken from one that is there, on all screens.
        private static void StunPrefix(Player ___parent, ref float ___animLength)
        {
            if (___animLength == 0f && NetManager.SessionActive && ___parent.anim != null)
            {
                var clip = Chaos.AnimatorExtensions.AnimationExtension.GetAnimClip(___parent.anim, "HurtDown");
                if (clip != null) ___animLength = clip.length;
            }
            if (_stunned == null || !ReferenceEquals(___parent, _stunned)) return;
            ___parent.ignorePrevHitStunDuration = true;
            ___parent.hitStunDurationModifier = _stun;
            // The end of a cast can have turned it again since the blow did (Player.UseSpikeRing.OnExit), or its shield took the blow here, and then
            // nothing turned it: it lay with its back to us for the whole stun, and on its side on the host.
            if (WizardFacing.OfTheHit is FacingDirection way) ___parent.facingDirection = way;
        }

#if DEBUG
        /// <summary>For swing-turn: this guest gets no news of a blow that stuns or freezes, as after a break in the line.</summary>
        internal static bool LosesBlows;
#endif

        private static void Receive(byte[] message)
        {
            if (!NetManager.IsConnected) return; // the session has ended meanwhile
            var hit = WizardHitWire.Read(message);
            if (!_news.IsNew(hit.Number)) return;
#if DEBUG
            if (LosesBlows && HitNews.Holds(hit)) return;
            if (HoldUntil > 0)
            {
                _together.Add(hit);
                if (_together.Count < HoldUntil) return;
                HoldUntil = 0;
                do LetOneGo(); while (!OnePerFrame && _together.Count > 0);
                return;
            }
#endif
#if DEBUG
            Heard++;
#endif
            _held.Add(hit, Time.unscaledTime);
        }
#if DEBUG
        internal static int Heard; // blows that have arrived here, for blow-before-press
#endif

        private static void Patch(Harmony h)
        {
            _survive = new BoolVarStatMod("WolMpHostOwnsHp", true, 0);
            _noStun = new BoolVarStatMod("WolMpHostOwnsStun", true, 0);
            h.Patch(AccessTools.Method(typeof(Health), "TakeDamage"),
                prefix: new HarmonyMethod(typeof(WizardHitSync), nameof(TakeDamagePrefix)),
                finalizer: new HarmonyMethod(typeof(WizardHitSync), nameof(TakeDamageFinalizer)));
            h.Patch(AccessTools.Method(typeof(Health), "AnnounceTakeDamageEnter"),
                prefix: new HarmonyMethod(typeof(WizardHitSync), nameof(EnterPrefix)),
                postfix: new HarmonyMethod(typeof(WizardHitSync), nameof(EnterPostfix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.ParryState), "OnEnter"),
                postfix: new HarmonyMethod(typeof(WizardHitSync), nameof(ParryPostfix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthArcanaCountItem), "OnTakeDamage"),
                prefix: new HarmonyMethod(typeof(WizardHitSync), nameof(RelicPrefix)), finalizer: new HarmonyMethod(typeof(WizardHitSync), nameof(RelicFinalizer)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerHurtState), "OnEnter"),
                prefix: new HarmonyMethod(typeof(WizardHitSync), nameof(StunPrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Entity), "FaceTarget"), postfix: new HarmonyMethod(typeof(WizardFacing), nameof(WizardFacing.FaceTargetPostfix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PoisonDotEffect), "InitDotVars"), postfix: new HarmonyMethod(typeof(WizardHitSync), nameof(PoisonBegins)));
            h.Patch(AccessTools.Method(typeof(DoTManager), "AddDot"), prefix: new HarmonyMethod(typeof(WizardHitSync), nameof(MayAdd)));
            h.Patch(SetHurtDirection, postfix: new HarmonyMethod(typeof(WizardFacing), nameof(WizardFacing.HurtDirectionPostfix)));
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            yield return () =>
            {
                foreach (string handler in Handlers.Keys)
                    h.Patch(AccessTools.Method(typeof(Health), handler), postfix: new HarmonyMethod(typeof(WizardHitSync), nameof(EffectPostfix)));
            };
        }

        // Every tick of poison has a sound. A guest's wizard ticked by its own clock beside the host's hits, so that the one that killed was silent there: the
        // health was 0 before the tick came (versus-match 2026-12-28_05-10-35, 311.4 s), and another could be heard that the host never had.
        // Now it comes with the host's hit.
        private const string PoisonTicks = "PoisonEffect", PoisonHit = "PoisonStatus";
        private const float PoisonReach = 24f; // as DoTEffect.Update asks for it
        private static readonly AccessTools.FieldRef<DoTEffect, string> SoundOf = AccessTools.FieldRefAccess<DoTEffect, string>("sfxName");
        private static readonly AccessTools.FieldRef<DoTEffect, Entity> BearerOf = AccessTools.FieldRefAccess<DoTEffect, Entity>("parentEntity");

        private static void PoisonBegins(PoisonDotEffect __instance)
        {
            if (IsGuest && BearerOf(__instance) is Player) SoundOf(__instance) = "";
        }

        private static bool TakeDamagePrefix(Health __instance, AttackInfo givenAttackInfo, Entity attackEntity,
                                             Player ___playerEntity,
                                             ref bool __result, out Running? __state)
        {
            __state = null;
            if (!NetManager.IsConnected || givenAttackInfo == null || ___playerEntity == null) return true;
            if (IsGuest)
            {
                if (ReferenceEquals(givenAttackInfo, _shown)) return true;
                __result = false;
                return HitEffects.Active && !EvadePushSync.InDoubt(__instance, givenAttackInfo) && ShowsAtOnce(___playerEntity, givenAttackInfo, attackEntity);
            }
            __state = _running = new Running
            {
                Outer = _running,
                Health = __instance,
                Wizard = ___playerEntity,
                LastBefore = __instance.lastAttack,
                Casting = PlayerStateSync.CastingSlot(___playerEntity),
                Fired = ___playerEntity.fsm?.currentState is Player.SkillState cast && SwingWays.HasWorked(cast),
                Invulnerable = __instance.invulnerable
            };
            return true;
        }

        // Here the wizard's items and its parry decide, partly at random, whether it guards this hit.
        private static bool EnterPrefix(Health __instance, Player ___playerEntity, ref bool ___guardNextAtk)
        {
            if (!IsGuest || ___playerEntity == null) return true;
            if (HitEffects.Showing(__instance)) return false; // they get the host's news of this hit
            // To them a hit that is already guarded needs no parry.
            if (ReferenceEquals(__instance, _shownOn)) ___guardNextAtk = !_shownGuarded || _shownParried;
            return true;
        }

        private static void EnterPostfix(Health __instance, ref bool ___guardNextAtk)
        {
            if (_running != null && _running.Health == __instance)
            {
                _running.Guarded = ___guardNextAtk;
            }
            else if (_shownOn != null && ReferenceEquals(__instance, _shownOn)) ___guardNextAtk = _shownGuarded;
        }

        /// <summary>Host: the blow that is just struck set this relic of its wizard off.</summary>
        internal static void NoteSetOff(Player? wizard, byte relic)
        {
            if (_running != null && wizard != null && ReferenceEquals(_running.Wizard, wizard)) _running.SetOff |= relic;
        }

        /// <summary>Guest: whether a blow of the host's on this wizard is just shown, and which relics it set off there.</summary>
        internal static bool IsShown(Entity? wizard, out byte setOff)
        {
            setOff = _shownSetOff;
            return wizard != null && _shown != null && ReferenceEquals(_shownOn, wizard.health);
        }

        // Host: this hit began a parry. One that an item guards while a parry runs does not begin another.
        private static void ParryPostfix(Player ___parent)
        {
            if (_running == null || !ReferenceEquals(_running.Wizard, ___parent)) return;
            _running.Parried = true;
            _running.RelicParry = _relicAnswers;
        }

        // EarthArcanaCountItem guards a blow by chance, and its wizard parries it with a burst of stones and a sound of its own.
        private static bool _relicAnswers;
        private static void RelicPrefix() => _relicAnswers = true;
        private static void RelicFinalizer() => _relicAnswers = false;

        // The game itself notes only the last effect of a blow (statusElementType). One of lightning that froze too told guests of the ice alone, and the
        // shock on that wizard was never seen there (playthrough-loop 2026-12-28_13-56-09, 1420.2 and 1719.8 s, both guests).
        private static readonly Dictionary<string, HitOutcome> Handlers = new Dictionary<string, HitOutcome>
        {
            { "HandleFireStatusEffect", HitOutcome.Burn }, { "HandleWaterStatusEffect", HitOutcome.Freeze }, { "HandleAirStatusEffect", HitOutcome.Slow },
            { "HandleLightningStatusEffect", HitOutcome.Shock }, { "HandleEarthStatusEffect", HitOutcome.Poison },
            { "HandleChaosStatusEffect", HitOutcome.Chaos }, { "HandleRootStatusEffect", HitOutcome.Root }
        };

        private static void EffectPostfix(Health __instance, bool __result, System.Reflection.MethodBase __originalMethod)
        {
            if (__result && _running != null && _running.Health == __instance) _running.Began |= Handlers[__originalMethod.Name];
        }

        // Whether a status does anything beside a stronger one that runs already is the host's to say (StrongerStatus).
        private static bool MayAdd(DoTManager __instance, DoTEffect __0, Dictionary<string, DoTEffect> ___dotDict)
        {
            if (__0 == null || _running == null && _shownOn == null) return true;
            int runs = ___dotDict.TryGetValue(__0.ID, out var running) ? running.skillLevel : -1;
            var kind = StrongerStatus.OutcomeOf(EnemyStatusSync.KindOf(__0));
            if (!IsGuest)
            {
                if (_running != null && runs > __0.skillLevel && ReferenceEquals(_running.Wizard.dotManager, __instance)) _running.Without |= kind;
                return true;
            }
            if (_shownOn == null || !ReferenceEquals(_shownOn.entityScript.dotManager, __instance)) return true;
            var way = StrongerStatus.Of(kind, _shownWithout, runs, __0.skillLevel, _shownNewest);
            if (way == StrongerStatus.Way.AsUsual) return true;
            ThrottledLog.Info("stronger-status", $"[WizardHit] {kind} {__0.skillLevel} beside {runs} here: {way}, as on the host");
            if (way == StrongerStatus.Way.Nothing) return false;
            EnemyStatusSync.EndFirst(__instance, running!);
            return true;
        }

        private static void TakeDamageFinalizer(Health __instance, AttackInfo givenAttackInfo, Entity attackEntity,
                                                bool critPreCalculated, bool ___attackShielded,
                                                Running? __state, Exception? __exception)
        {
            if (__state == null) return;
            _running = __state.Outer;
            // The game sets lastAttack once a hit counts: not for a dead wizard, nor for a critical hit it evades.
            if (__exception != null || ReferenceEquals(__instance.lastAttack, __state.LastBefore)) return;
            bool counted = !__state.Invulnerable && !__state.Guarded && !___attackShielded
                           && __instance.CurrentHealthValue > 0;
            var effects = counted ? __state.Began : HitOutcome.None;
            var hit = Describe(__state, givenAttackInfo, attackEntity, critPreCalculated, counted, effects);
            if (___attackShielded && !__state.Invulnerable && !__state.Guarded) hit.Flags |= HitFlags.Shielded; // else it is of an earlier blow
            NetManager.SendMsg(MsgType.WizardHit, _news.Add(hit, Time.unscaledTime));
            UdpTransport.SendNow(); // the rest of this frame may take long
            if (HitNews.Stops(hit)) NetManager.NoteBlow(hit.Slot, hit.Number);
            if ((hit.Flags & HitFlags.Stunned) != 0) Diagnostics.SyncRecorder.BlowTold(hit.Slot, hit.Number, "stuns");
            Count((hit.Flags & HitFlags.Stunned) != 0, "sent");
        }

        // ---- host ----

        private static WizardHit Describe(Running run, AttackInfo given, Entity attacker, bool critPreCalculated,
                                          bool counted, HitOutcome effects)
        {
            var health = run.Health;
            var by = attacker != null ? attacker : given.entity;
            // As the host's game heard it. TakeDamage makes a blow critical by itself too: by its own roll, or for a wizard with DoctorPlacebo. That relic
            // was not told, and the guest who had struck did not hear the heavy sound (relics-duel-15 2026-12-28_03-20-05, 161.1 s).
            bool critical = health.lastAttack.isCritical;
            bool sure = by is Player striker && striker.playerID >= 0 && striker.playerID < DoctorPlacebo.placeboStatus.Length && DoctorPlacebo.placeboStatus[striker.playerID];
            bool stunned = counted && given.canHitStun && (effects & HitOutcome.Freeze) == 0
                           && !health.IgnoreHurtState && run.Wizard.fsm.currentStateName == HurtState;

            HitFlags flags = HitFlags.None;
            void Set(bool on, HitFlags flag) { if (on) flags |= flag; }
            Set(run.Invulnerable, HitFlags.Invulnerable);
            Set(run.Guarded, HitFlags.Guarded);
            Set(run.Parried, HitFlags.Parried);
            Set(run.RelicParry, HitFlags.RelicParry);
            Set(stunned, HitFlags.Stunned);
            Set(given.canHitStun, HitFlags.CanStun);
            Set(critical, HitFlags.Critical);
            Set(given.showDamageNumber, HitFlags.ShowNumber);
            Set(given.showDamageEffect, HitFlags.ShowEffect);
            Set(health.showHitSpark, HitFlags.ShowSpark);
            Set(given.isStatusEffect, HitFlags.FromStatus);
            Set(given.isDamageOverride, HitFlags.FixedDamage);
            Set((stunned || run.Parried) && run.Wizard.fsm.queuedState == FrozenState, HitFlags.IceFollows);
            Set(counted && !stunned && (effects & HitOutcome.Freeze) == 0 && BreaksIce(run.Wizard), HitFlags.Thaws);

            bool holds = stunned || (effects & HitOutcome.Freeze) != 0;
            // The ice is there in the next frame. Until then its player's held aim turned the host's as well, away from the side that the hit tells (ground-aims 2026-12-31_19-00-51, 18.0 s).
            if (WizardHit.FreezesAsItLooks(flags, effects)) PressFacing.IsStruck(run.Wizard.playerID);
            if (stunned && PlayerStateSync.SignatureFollows(run.Wizard)) effects |= HitOutcome.SignatureFollows;
            Vector2 push = run.Parried ? run.Wizard.movement.dashVector : given.knockbackVector;
            var hit = new WizardHit
            {
                Slot = (byte)run.Wizard.playerID,
                Faces = (byte)run.Wizard.facingDirection,
                // One that does not hold the wizard only turns it, and the guests ask whether a cast turned it after that (CastBeganAfter).
                Met = holds ? PlayerStateSync.InputMetBy(run.Wizard.playerID) : PlayerStateSync.InputSeenBy(run.Wizard.playerID),
                Basics = LateShots.BasicsBegun(run.Wizard.playerID),
                Cut = run.Casting >= 0 && holds ? (byte)run.Casting : WizardHit.NoCast,
                Flags = flags,
                Effects = effects,
                Without = effects & run.Without,
                SetOff = run.SetOff,
                Element = (byte)given.elementType,
                SubElement = (byte)given.subElementType,
                EffectLevel = ToByte(LevelOf(effects, given)),
                SkillLevel = ToByte(given.skillLevel),
                Damage = WizardHit.DamageOf(given.damage, given.critDmgModifier, given.isCritical, critical, critPreCalculated, sure),
                FromX = given.attackerPosition.x,
                FromY = given.attackerPosition.y,
                PushX = push.x,
                PushY = push.y,
                Push = given.knockbackMultiplier,
                Stun = stunned ? run.Wizard.hitStunDurationModifier : given.hitStunDurationModifier,
                RootSec = given.rootDuration,
                FreezeSec = given.freezeDuration,
                Burst = BlowBursts.Take(health),
                Category = given.skillCategory ?? "",
                Skill = given.skillID ?? ""
            };
            if (run.Parried)
            {
                Vector2 at = run.Wizard.attackOriginTrans.position;
                hit.ParryX = at.x;
                hit.ParryY = at.y;
            }
            if (WizardHit.Ices(flags, effects))
            {
                Vector2 at = run.Wizard.transform.position;
                hit.IceX = at.x;
                hit.IceY = at.y;
                hit.IceFlies = BeginPlaces.Flies(run.Wizard);
            }
            hit.Begun = LateShots.NewestPress(run.Wizard.playerID, hit.Met);
            if (hit.Cut != WizardHit.NoCast && run.Fired) hit.Flags |= HitFlags.CastFired;
            if (hit.Cut != WizardHit.NoCast)
            {
                LateShots.Describe(hit, run.Wizard, hit.Cut);
                Vector2 at = DashEndPlace.PlaceOf(run.Wizard, hit.Cut);
                hit.CutX = at.x;
                hit.CutY = at.y;
                if (WizardHit.Ices(flags, effects)) DashEndPlace.Told(run.Wizard, hit.Cut, at);
            }
            var netId = by != null ? by.GetComponent<EnemyNetId>() : null;
            if (by is Player player) hit.Attacker = (byte)player.playerID;
            else if (netId != null)
            {
                hit.Attacker = WizardHit.EnemyAttacker;
                hit.EnemyId = (ushort)netId.Id;
            }
            return hit;
        }

        // Two effects can come together; both then show the level of the one that comes first here.
        private static int LevelOf(HitOutcome effects, AttackInfo info) =>
            (effects & HitOutcome.Burn) != 0 ? info.burnLevel
            : (effects & HitOutcome.Slow) != 0 ? info.slowLevel
            : (effects & HitOutcome.Shock) != 0 ? info.shockLevel
            : (effects & HitOutcome.Poison) != 0 ? info.poisonLevel
            : (effects & HitOutcome.Chaos) != 0 ? info.chaosLevel
            : 0;

        private static byte ToByte(int level) => WireFit.Byte("level of a hit", level);

        // ---- guest ----

        private static readonly ShownHits _shownAtOnce = new ShownHits();

        /// <summary>The number of the last hit that stunned or froze this wizard here. Every screen shows it with the same number.</summary>
        internal static ushort LastBlow(int slot) => _news.LastBlow(slot);

        /// <summary>Guest: see HitNews.PulledAfter.</summary>
        internal static bool PulledAfter(int slot, ushort blow) => _news.PulledAfter(slot, blow);

        /// <summary>Guest: this blow has stunned the host's wizard and is not shown here yet.</summary>
        internal static bool IsToCome(int slot, ushort blow) => _news.IsToCome(slot, blow);

        // An own hit on another wizard. Burning and the like tick on the host's news only.
        internal static bool ShowsAtOnce(Player? target, AttackInfo? info, Entity attacker)
        {
            if (target == null || info == null || info.isStatusEffect || ReferenceEquals(info, _shown)) return false;
            var by = (attacker != null ? attacker : info.entity) as Player;
            return by != null && by.playerID == NetManager.OwnSlot && target.playerID != NetManager.OwnSlot;
        }

        internal static void WasShown(Player target, AttackInfo info) =>
            _shownAtOnce.Add(target.playerID, info.skillID ?? "", Time.unscaledTime, info.showDamageEffect);

        // Being moved or held by the host's hit: until it is over the own wizard goes where the host's goes.
        internal static bool Reacting(Player wizard)
        {
            if (wizard.fsm == null || wizard.fsm.currentState == null) return false;
            string state = wizard.fsm.currentStateName;
            return state == HurtState || state == FrozenState || state == ParryState;
        }

        private static readonly HeldHits _held = new HeldHits();
#if DEBUG
        // For the ground-aims scenario: so many hits are kept back, then shown in one frame. 0: none.
        internal static int HoldUntil;
        internal static bool OnePerFrame; // or one in each frame from then on
        internal static bool HoldsHits => HoldUntil > 0 || _together.Count > 0;
        internal static int KeptBack => _together.Count;

        /// <summary>For the test: what is kept back is shown from the next frame on, one in each and the newest first, as if the first copies of the others were lost.</summary>
        internal static void ShowHeldNewestFirst()
        {
            _together.Reverse();
            HoldUntil = 0;
        }

        private static void LetOneGo()
        {
            _held.Add(_together[0], Time.unscaledTime);
            _together.RemoveAt(0);
        }

        /// <summary>For the test: what is kept back is shown now, in the middle of a frame. How many.</summary>
        internal static int ShowHeldNow()
        {
            HoldUntil = 0;
            var held = _together.ToArray();
            _together.Clear();
            foreach (var hit in held) GuestReceive(hit);
            return held.Length;
        }

        private static readonly System.Collections.Generic.List<WizardHit> _together = new System.Collections.Generic.List<WizardHit>();
#endif

        private static Player? WizardOf(int slot)
        {
            var wizards = GameController.playerScripts;
            return wizards != null && slot < wizards.Length ? wizards[slot] : null;
        }

        private static bool IsDead(int slot)
        {
            var wizard = WizardOf(slot);
            return wizard != null && wizard.fsm != null && wizard.fsm.currentStateName == DeadState;
        }

        // The own wizard has met its press long ago.
        private static bool CastIsToCome(WizardHit hit)
        {
            if (!WaitsForItsCast(hit)) return false;
            ThrottledLog.Info("blow-waits", $"[WizardHit] blow {hit.Number} on P{hit.Slot} waits for the cast of press {hit.Press} that it ended ({WizardOf(hit.Slot)!.fsm.currentStateName} here)");
            return true;
        }

        private static CastStep StepOfItsCast(WizardHit hit) => NetManager.StepOf(hit.Slot, hit.Cut, hit.Press);

        private static bool WaitsForItsCast(WizardHit hit) => hit.Cut != WizardHit.NoCast && hit.Cast == 1 && hit.Slot != NetManager.OwnSlot
            && WizardOf(hit.Slot) is Player wizard && PlayerStateSync.StillComes(wizard, hit.Cut)
            && (NetManager.CastWaits(hit.Slot, hit.Cut, hit.Press) || PlayerStateSync.BeginsOwed(wizard, new CastId { Skill = hit.Cut, Press = hit.Press, Number = hit.Cast }));

        private static void GuestReceive(WizardHit hit)
        {
            if (LoadingScreen.loading || NetManager.PendingSceneName != null) return; // of another floor
            var wizard = WizardOf(hit.Slot);
            if (wizard == null || wizard.health == null || wizard.fsm == null || wizard.fsm.currentState == null) return;
            bool stunned = (hit.Flags & HitFlags.Stunned) != 0;
            bool holds = stunned || (hit.Effects & HitOutcome.Freeze) != 0;
            bool outlasted = false;
            bool isNewest = _news.StillHolds(hit), turns = _news.StillTurns(hit); // both before its flags change
            int uncast = holds && hit.Slot == NetManager.OwnSlot ? LateShots.UncastBasicsAt(hit) : 0; // each blow, also one that holds nobody here any more
            if (!isNewest)
            {
                if (stunned) Diagnostics.SyncRecorder.BlowTold(hit.Slot, hit.Number, "passed");
                hit.Flags &= ~(HitFlags.Stunned | HitFlags.Thaws | HitFlags.Parried); // its spark only
                hit.Effects &= ~HitOutcome.Freeze;
            }
            else if (holds && PlayerStateSync.StunsOf(hit.Slot).IsOver(hit.Met) && !IsInCutCast(wizard, hit))
            {
                if (stunned) Diagnostics.SyncRecorder.BlowTold(hit.Slot, hit.Number, "over");
                hit.Flags &= ~HitFlags.Stunned;
                hit.Effects &= ~HitOutcome.Freeze;
                holds = false;
            }
            else if (stunned && Outlasts(wizard, hit))
            {
                outlasted = true;
                int skill = PlayerStateSync.CastingSlot(wizard);
                _outlasted.Keep(hit.Slot, hit, skill, AttackDice.LastCast(hit.Slot, skill).Press);
                hit.Flags &= ~HitFlags.Stunned;
            }
            bool blow = (hit.Flags & (HitFlags.Stunned | HitFlags.Parried)) != 0, iceFollows = (hit.Flags & HitFlags.IceFollows) != 0;
            if (blow || holds) PitReturn.LandBefore(wizard);
            if (blow && !iceFollows || (hit.Flags & HitFlags.Thaws) != 0) FreezeNow(wizard);
            if (blow) ThawNow(wizard);
            // Only one that the host's had ended by itself: it had met the press, and was in no cast as it was hit.
            if (isNewest && stunned && hit.Cut == WizardHit.NoCast && LateStrikes.KeepsOnlyAtItsEnd(wizard) && !CastBeganAfter(wizard, hit)
                && !PlayerStateSync.StunsOf(hit.Slot).Refuses(AttackDice.LastCast(hit.Slot, PlayerStateSync.CastingSlot(wizard)).Press, PlayerStateSync.CastingSlot(wizard)))
                LateStrikes.EndFirst(wizard);
            if (isNewest && (hit.Flags & HitFlags.CastFired) != 0) FinishCast(wizard, new CastId { Skill = hit.Cut, Press = hit.Press, Number = hit.Cast }, "hit");
            else if (isNewest && holds && hit.Cut != WizardHit.NoCast) FinishSwingBefore(wizard, new CastId { Skill = hit.Cut, Press = hit.Press, Number = hit.Cast });
            if (uncast > 0 && isNewest && holds && !outlasted && hit.Cut != 0) LateShots.TakeUncastBasics(wizard, uncast); // out of a basic one: EndCast
            LateShots.EndCast(wizard, hit, isNewest); // after it: a volley that began only now has its first shot already
            if (isNewest && holds && !outlasted) LateShots.TakeNeverBegun(wizard, hit.Met, hit.Begun, hit.Cut == WizardHit.NoCast ? default(CastId) : new CastId { Skill = hit.Cut, Press = hit.Press, Number = hit.Cast });
            if ((hit.Flags & HitFlags.Stunned) != 0 || (hit.Effects & HitOutcome.Freeze) != 0)
                UnthrownBalls.Blow(wizard, hit.Cut == WizardHit.NoCast ? default(CastId) : new CastId { Skill = hit.Cut, Press = hit.Press, Number = hit.Cast });
            if (hit.Cut != WizardHit.NoCast) DashEndPlace.Cut(wizard, new CastId { Skill = hit.Cut, Press = hit.Press, Number = hit.Cast }, hit.CutX, hit.CutY, hit.Met);
            string queued = wizard.fsm.queuedState;
            // A blow turns towards the attacker. One that the host's wizard got before the press of the cast that goes on here
            // turned it first, and the cast then turned it by the aim. Here the cast was first (moments-versus 2026-12-28_12-30-43,
            // 147.3 s: a signature pressed in the moment of a blow looked left on the guests and right on the host).
            bool castTurnsAfter = (hit.Flags & (HitFlags.Stunned | HitFlags.Parried | HitFlags.IceFollows)) == 0
                && (hit.Effects & HitOutcome.Freeze) == 0 && CastBeganAfter(wizard, hit);
            var looked = wizard.facingDirection;
            bool lookedRight = wizard.isFacingRight;
            if (!turns) hit.Faces = (byte)looked; // all that follows, and a stun that is made up for later, goes by this
            if ((hit.Flags & HitFlags.Stunned) != 0) Diagnostics.SyncRecorder.BlowTold(hit.Slot, hit.Number, "stuns");
            Show(wizard, hit, stunned && isNewest);
            BlowBursts.Told(wizard.health, hit.Burst, Time.unscaledTime);
            if (outlasted) OwnActionPrediction.PushInCast(wizard, InfoOf(hit));
            else if ((hit.Flags & HitFlags.Stunned) != 0) OwnActionPrediction.Thrown(wizard);
            if (castTurnsAfter || !turns)
            {
                wizard.facingDirection = looked;
                wizard.isFacingRight = lookedRight;
            }
            // A hit that freezes but does not stun turns nobody in the game, so its word of the side was not asked for. The guest's wizard had already turned by an
            // input that the host's met only in the ice, and stood there to the right for 167 ms, on the host with its face to the player (versus-match-air 2026-12-31_17-48-58, 213.2 s).
            // From the hit on nothing turns the host's (PressFacing.IsStruck), so this is where it looks until it is free. The ice takes its picture by it, at the beginning of the next frame.
            if (WizardHit.FreezesAsItLooks(hit.Flags, hit.Effects) && wizard.fsm.queuedState == FrozenState)
            {
                wizard.facingDirection = (FacingDirection)hit.Faces;
                PressFacing.IsStruck(hit.Slot);
            }
            if (hit.Skill == PoisonHit) SoundManager.PlayAudioWithDistance(PoisonTicks, (Vector2)wizard.transform.position, null, PoisonReach, -1f, 1f, false);
            // Struck in the frame of the freeze, before the ice was there: it stays on the host. Here it can have come a frame earlier.
            if ((hit.Flags & HitFlags.Thaws) == 0 && BreaksIce(wizard)) wizard.fsm.QueueChangeState(queued, false);
            if (blow && iceFollows) wizard.fsm.QueueChangeState(FrozenState, true);
            if (wizard.fsm.queuedState == FrozenState && ((hit.Effects & HitOutcome.Freeze) != 0 || blow && iceFollows)) BeginPlaces.IceComes(wizard, hit);
            LungeMarks.Hit(wizard, hit, AttackerOf(hit));
            if (holds) PlayerStateSync.StunsOf(hit.Slot).Hit(hit.Met);
            // For the own wizard its press tells (OwnPresses).
            if (hit.Cut != WizardHit.NoCast && hit.Slot != NetManager.OwnSlot) PlayerStateSync.PayForCast(wizard, hit.Cut);
            Count(stunned, "shown");
        }

        private static readonly OutlastedBlows<WizardHit> _outlasted = new OutlastedBlows<WizardHit>(NetManager.MaxSlots);

        /// <summary>Guest: with each news of the host's wizard. casting: the button of the arcana that it casts, or -1.</summary>
        internal static void HostCasts(Player wizard, int casting)
        {
            int slot = wizard.playerID;
            if (!_outlasted.Holds(slot)) return;
            int skill = PlayerStateSync.CastingSlot(wizard);
            _outlasted.Hear(slot, casting, skill, skill < 0 ? (ushort)0 : AttackDice.LastCast(slot, skill).Press);
        }

        /// <summary>Guest: this wizard begins a cast here.</summary>
        internal static void CastBegins(Player.SkillState cast, int slot, int skill, ushort press)
        {
            if (!NetManager.IsHost && cast.isUltimate) _outlasted.SignatureBegins(slot, skill, press, Time.time);
        }

        /// <summary>Guest: another wizard in this slot.</summary>
        internal static void ForgetSlot(int slot)
        {
            _outlasted.ForgetWizard(slot);
            _hadWorked[slot] = default(CastId);
        }

        private static void OnSceneLoaded(string scene) => _outlasted.Clear();

        // The very cast that this hit ended on the host.
        private static bool IsInCutCast(Player wizard, WizardHit hit) => hit.Cut != WizardHit.NoCast && PlayerStateSync.CastingSlot(wizard) == hit.Cut
            && AttackDice.LastCast(hit.Slot, hit.Cut).Press == hit.Press;

        private static bool CastBeganAfter(Player wizard, WizardHit hit)
        {
            int skill = PlayerStateSync.CastingSlot(wizard);
            if (skill < 0) return false;
            return StunnedInput.PressedAfter(AttackDice.LastCast(hit.Slot, skill).Press, hit.Met)
                || (hit.Effects & HitOutcome.SignatureFollows) != 0 && wizard.fsm.currentState is Player.SkillState cast && cast.isUltimate && !IsInCutCast(wizard, hit);
        }

        // A copy of another player's wizard can also have the press first, if the blow came in the moment in which the host got it.
        private static bool Outlasts(Player wizard, WizardHit hit)
        {
            if (!(wizard.fsm.currentState is Player.SkillState cast) || !cast.isUltimate) return false;
            int skill = PlayerStateSync.CastingSlot(wizard);
            ushort press = AttackDice.LastCast(hit.Slot, skill).Press;
            // The host's word about the press can be here before the blow.
            if (PlayerStateSync.StunsOf(hit.Slot).Refuses(press, skill)) return false;
            if (!StunnedInput.SignatureOutlasts(true, press, hit.Met, (hit.Effects & HitOutcome.Freeze) != 0 || (hit.Flags & HitFlags.IceFollows) != 0, IsInCutCast(wizard, hit),
                (hit.Effects & HitOutcome.SignatureFollows) != 0)) return false;
            ThrottledLog.Info("signature-outlasts", $"[WizardHit] a blow from before the turn of press {press} does not stop the signature of P{hit.Slot}: the host's wizard casts it out of that stun");
            return true;
        }

        /// <summary>
        /// Guest: the host did not cast the signature of this press after all (its meter was empty there). The blow that did not stop it does so now.
        /// </summary>
        internal static void StunAfterAll(Player wizard, int skill, ushort press)
        {
            var hit = _outlasted.Refused(wizard.playerID, skill, press);
            if (hit == null || !ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[skill])) return;
            UnthrownBalls.EndsHere(wizard);
            wizard.facingDirection = (FacingDirection)hit.Faces; // as it was shown, the blow left it as the cast had turned it
            float left = _outlasted.LeftOf(wizard.playerID, hit, Time.time);
            if (left <= 0f) return;
            StunNow(wizard, hit, left);
            ThrottledLog.Info("stun-after-all", $"[WizardHit] P{wizard.playerID}: the host refused the signature of press {press}; the stun of blow {hit.Number} goes on for {left:P0} of it");
        }

        // The game stuns at once, but freezes only at the beginning of the wizard's next frame. A freeze and a later blow that arrive
        // here in one frame came in the wrong order: the blow, then the ice, which stayed for as long as the host's wizard was hurt
        // (ground-aims 2026-12-27_18-58-59, 41.9 s: 11 ms apart on the host, 0.25 s of ice here).
        // A hit that does not stun, as burning, breaks the ice, but only ice that is there already. In one frame with the freeze it broke nothing here,
        // and the wizard stood in ice until its end (ground-aims 2026-12-28_00-05-26, 55.6 s).
        private static void FreezeNow(Player wizard)
        {
            if (wizard.fsm.queuedState != FrozenState) return;
            wizard.fsm.QueueChangeState(string.Empty, false);
            wizard.fsm.ChangeState(FrozenState, false); // as the game asks for it: one that is frozen already just stays so
        }

        // Right after a hit: the wizard stands in ice and leaves it at the beginning of its next frame.
        private static bool BreaksIce(Player wizard) =>
            wizard.fsm.currentStateName == FrozenState && wizard.fsm.queuedState == wizard.fsm.defaultStateName;

        // A scratch breaks the ice, and the wizard leaves it at the beginning of its next frame. On the host it did, and was struck then. Here both can
        // arrive in one frame: the wizard was stunned at once, the way out of the ice still waited and ended the stun a frame later
        // (ground-aims 2026-12-28_08-10-22, 37.3 s: 15 ms of a stun of 65).
        private static void ThawNow(Player wizard)
        {
            if (!BreaksIce(wizard)) return;
            string free = wizard.fsm.queuedState;
            wizard.fsm.QueueChangeState(string.Empty, false);
            wizard.fsm.ChangeState(free, false);
        }

        private static readonly CastId[] _hadWorked = new CastId[NetManager.MaxSlots]; // guest: each wizard's last cast that had done its work on the host and was cut after that

        /// <summary>Guest: this cast was cut on the host after it had done its work. A word about whom it met can come after that news (ArcanaMeets).</summary>
        internal static bool HadWorked(int slot, CastId cast) => cast.IsKnown && _hadWorked[slot].Equals(cast);

        /// <summary>Guest: this cast does its work now, whatever it still waits for.</summary>
        internal static void DoItsWork(Player.SkillState cast)
        {
#if DEBUG
            LateStrikes.Owing = true;
#endif
            LateStrikes.MakeReady(cast);
            ArcanaMeets.HearNow(cast);
            if (!cast.skillExecuted && !StepShots.Finish(cast) && !cast.skillExecuted) cast.ExecuteSkill();
#if DEBUG
            LateStrikes.Owing = false;
#endif
        }

        // A hit or a fall can cut a cast a few milliseconds after it threw or struck. The copy here plays the same cast by its own
        // clock: a little behind, it would be cut before that, and the player would not see what hits.
        internal static void FinishCast(Player wizard, CastId cut, string cutBy)
        {
            _hadWorked[wizard.playerID] = cut;
            if (PlayerStateSync.CastingSlot(wizard) != cut.Skill || !(wizard.fsm.currentState is Player.SkillState cast)) return;
            ArcanaMeets.HearNow(cast); // one that had met nobody here thinks that it is done
            if (SwingWays.HasWorked(cast))
            {
                SwingOn(wizard, cut, struckThere: true);
                return;
            }
            var here = AttackDice.LastCast(wizard.playerID, cut.Skill);
            // The one that was cut has done its work here, and this is the next. The copy of the host's wizard had just begun it, and a second ball flew that
            // the host never threw (moments-2 2026-12-28_13-30-48, volley.strike.grab.host).
            if (here.ComesAfter(cut)) return;
            if (cast is Player.MeleeAttackState swing)
            {
                // A held button swings on: one that the host's wizard had not come to must not strike.
                if (!here.Equals(cut) && !cut.IsLaterThan(here)) return;
                SwingWays.StrikeNow(swing);
                SwingOn(wizard, cut, struckThere: true);
            }
            else
            {
                DoItsWork(cast);
                if (!cast.skillExecuted)
                {
                    if (cast is Player.UseHammerThrow) return; // it swings now: LateShots.EndCast, right after this, throws the hammer if that is owed
                    ThrottledLog.Info("cast-owed", $"[WizardHit] slot {wizard.playerID}: {cast.skillID} had done its work on the host before the {cutBy}, and could not be made to do it here");
                    return;
                }
            }
            ThrottledLog.Info("cast-finished", $"[WizardHit] slot {wizard.playerID}: {cast.skillID} had done its work on the host before the {cutBy}; done here too");
        }

        // The blow cut a later swing of the same held button, before that one had struck. A swing goes on to the next only when it has struck, so the one that runs here did on the
        // host: it hit another wizard there, and two of three guests saw no lightning (versus-match-chaos 2027-01-01_06-40-05, 68.2 s: the host's game had stood still for 98 ms as
        // the row began, and every copy was that much behind).
        private static void FinishSwingBefore(Player wizard, CastId cut)
        {
            if (wizard.playerID == NetManager.OwnSlot || PlayerStateSync.CastingSlot(wizard) != cut.Skill || !(wizard.fsm.currentState is Player.MeleeAttackState swing)
                || !cut.IsLaterThan(AttackDice.LastCast(wizard.playerID, cut.Skill))) return;
            if (!SwingWays.HasWorked(swing))
            {
                SwingWays.StrikeNow(swing);
                ThrottledLog.Info("swing-owed", $"[WizardHit] slot {wizard.playerID}: {swing.skillID} had gone on to its next swing on the host before the hit; this one strikes here too");
            }
            SwingOn(wizard, cut, struckThere: false);
        }

        private const int MostOwed = 3; // swings of 0.1 s: a longer standstill than that is no matter of one picture

        // The copy has struck the swing it is in, and the host's went on to others that struck before the blow. This game had stood still for 121 ms in the middle of the first swing, and the blow
        // came in the next picture: the second one, which had hit an enemy and a wizard, was never seen (versus-match-chaos 2027-01-01_22-02-21, 196.1 s).
        private static void SwingOn(Player wizard, CastId cut, bool struckThere)
        {
            if (wizard.playerID == NetManager.OwnSlot) return;
            for (int more = 0; more < MostOwed; more++)
            {
                if (!(wizard.fsm.currentState is Player.MeleeAttackState swing) || !swing.isBasic || !SwingWays.HasWorked(swing)
                    || !AttackDice.LastCast(wizard.playerID, cut.Skill).OwesNext(cut, struckThere)) return;
                wizard.fsm.ChangeState(wizard.fsm.currentStateName, true); // as the game goes on to the next one of a held button
                if (!(wizard.fsm.currentState is Player.MeleeAttackState next) || SwingWays.HasWorked(next)) return;
                SwingWays.StrikeNow(next);
                ThrottledLog.Info("swing-made-up", $"[WizardHit] slot {wizard.playerID}: {next.skillID} was a whole swing behind the host's as that one was hit; the next one strikes here too");
            }
        }

        private static void Show(Player wizard, WizardHit hit, bool stunnedThere)
        {
            bool Has(HitFlags flag) => (hit.Flags & flag) != 0;
            var health = wizard.health;
            var info = InfoOf(hit);
            int hp = health.CurrentHealthValue;
            bool invulnerable = health.invulnerable, spark = health.showHitSpark;
            bool stunned = Has(HitFlags.Stunned);
            WizardFacing.OfTheHit = (FacingDirection)hit.Faces;
            // A guarded one was shown as if it hurt: the sound of the guard has to follow.
            if (hit.Attacker == NetManager.OwnSlot && !Has(HitFlags.FromStatus) && !Has(HitFlags.Guarded)
                && _shownAtOnce.Take(hit.Slot, hit.Skill, Time.unscaledTime))
            {
                info.showDamageNumber = info.showDamageEffect = false;
                if (Has(HitFlags.Critical) && Has(HitFlags.ShowEffect)) HitLooks.PlayCritical(health); // left out then
                // The game turns the wizard to the attacker only together with the effects, and not as they were shown at once: nobody can be hurt then (HitEffects.EffectsShown).
                if (WizardHit.TurnsWhomItHits(hit.Flags) && health.faceHurtDirection) SetHurtDirection.Invoke(health, new object[] { info });
            }

            health.invulnerable = Has(HitFlags.Invulnerable);
            health.showHitSpark = Has(HitFlags.ShowSpark);
            health.deathProof.AddMod(_survive);
            if (!stunned) health.ignoreHurtVarStat.AddMod(_noStun);
            _shown = info;
            _shownSetOff = hit.SetOff;
            _shownWithout = hit.Without;
            _shownNewest = _news.IsNewestShown(hit.Number);
            _shownOn = health;
            _shownParried = Has(HitFlags.Parried);
            _shownGuarded = Has(HitFlags.Guarded);
            _stun = hit.Stun;
            _stunned = stunned ? wizard : null;
            if (stunned) _stunnedNow |= 1 << hit.Slot;
            // Not through CurrentShieldValue, which makes the sound of a new shield.
            int shield = health.CurrentShieldValue, shieldNow = WizardHit.ShieldWhileShown(hit.Flags, shield, info.damage);
            if (shieldNow != shield) health.shieldStat.CurrentValue = shieldNow;
            try { health.TakeDamage(info, info.entity, true); }
            finally
            {
                if (shieldNow != shield) health.shieldStat.CurrentValue = shield; // the host's number comes with its state
                _shown = null;
                _shownOn = null;
                _stunned = null;
                WizardFacing.OfTheHit = null;
                if (!stunned) health.ignoreHurtVarStat.RemoveMod(_noStun.ID);
                health.deathProof.RemoveMod(_survive.ID);
                health.invulnerable = invulnerable;
                health.showHitSpark = spark;
                health.CurrentHealthValue = hp;
            }

            // What this copy was doing may have protected it; the host's was not protected.
            string state = wizard.fsm.currentStateName;
            // Only a blow that stunned the host's: it fell after that. One that met it in its fall turned it and left its picture alone, as the game does (last-shots 2026-12-30_23-14-53,
            // 86.1 s: both wizards in a pit, and four strikes of lightning each began the picture anew here).
            if (state == FallState && stunnedThere && WizardHit.TurnsWhomItHits(hit.Flags)) WizardFacing.StruckAsItFell(wizard);
            if (_shownParried && state != FallState && state != DeadState)
            {
                ShowParry(wizard, info, Has(HitFlags.RelicParry));
                wizard.movement.dashVector = info.knockbackVector;
                wizard.fsm.ChangeState(ParryState, true);
                AnswerParry(wizard, info, new Vector2(hit.ParryX, hit.ParryY));
            }
            if (stunned && state != HurtState && state != FallState && state != DeadState) StunNow(wizard, hit);
            if (stunned && wizard.fsm.currentStateName == HurtState) NoteStun(wizard, hit);
        }

        // Most blows stun in the game's own TakeDamage and never come to StunNow. Noted only there, none was kept (rehearsal of 2026-12-31_20-07-37).
        private static void NoteStun(Player wizard, WizardHit hit)
        {
            var clip = wizard.anim != null ? Chaos.AnimatorExtensions.AnimationExtension.GetAnimClip(wizard.anim, "HurtDown") : null; // as in StunPrefix
            if (clip != null) _outlasted.Stuns(wizard.playerID, hit, Time.time, hit.Stun * clip.length);
        }

        private static void StunNow(Player wizard, WizardHit hit, float left = 1f)
        {
            _stun = hit.Stun * left;
            _stunned = wizard;
            WizardFacing.OfTheHit = (FacingDirection)hit.Faces;
            try { wizard.fsm.ChangeState(HurtState, false); }
            finally
            {
                _stunned = null;
                WizardFacing.OfTheHit = null;
            }
        }

        // The relics for parries let something burst around the wizard. The own wizard may have begun a dash that the host's never made, because
        // the parry came first; it is put right within 0.2 s, but the burst stayed where it was, up to two units beside
        // what it struck (relics-duel-10 2026-12-27, 56.7 s).
        private static void AnswerParry(Player wizard, AttackInfo info, Vector2 at)
        {
            if (wizard.parryEventHandlers == null) return;
            var origin = wizard.attackOriginTrans;
            Vector3 before = origin.localPosition;
            origin.position = new Vector3(at.x, at.y, origin.position.z);
            try { wizard.parryEventHandlers(info, -info.knockbackVector); }
            finally { origin.localPosition = before; }
        }

        // The rest of Player.CheckForParry or of EarthArcanaCountItem.OnTakeDamage, which decide by themselves and so are left out here. The short stop is for the whole
        // game, also with two on one couch, and the host's stops too.
        private static void ShowParry(Player wizard, AttackInfo info, bool byRelic)
        {
            Vector3 at = wizard.hurtBoxTransform != null ? wizard.hurtBoxTransform.position : wizard.transform.position;
            if (byRelic)
            {
                PoolManager.GetPoolItem<RockDebrisEmitter>().EmitSingle(10, at, RockDebrisEmitter.SmallCircleFastExplosionOverride, null, 0f, null);
                SoundManager.PlayWithDistAndSPR("EarthDust", at, 1f);
            }
            PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle((HitSparkType)(byRelic ? 0 : 2), info.attackerPosition, at, null, null, 0f);
            CameraController.ShakeCamera(0.1f, false);
            if (!TimeScaleController.paused && !PauseSync.WorldPaused)
                TimeScaleController.SetTimeScaleDelayOverRealTime(0.0625f, 0.01f, true, true);
        }

        private static AttackInfo InfoOf(WizardHit hit)
        {
            bool Has(HitFlags flag) => (hit.Flags & flag) != 0;
            float Chance(HitOutcome effect) => (hit.Effects & effect) != 0 ? Always : 0f;
            return new AttackInfo
            {
                entity = AttackerOf(hit),
                skillCategory = hit.Category,
                skillID = hit.Skill,
                skillLevel = hit.SkillLevel,
                attackerPosition = new Vector2(hit.FromX, hit.FromY),
                elementType = (ElementType)hit.Element,
                subElementType = (ElementType)hit.SubElement,
                showDamageNumber = Has(HitFlags.ShowNumber),
                showDamageEffect = Has(HitFlags.ShowEffect),
                canHitStun = Has(HitFlags.CanStun),
                hitStunDurationModifier = hit.Stun,
                knockbackVector = new Vector2(hit.PushX, hit.PushY),
                knockbackMultiplier = hit.Push,
                damage = hit.Damage,
                isCritical = Has(HitFlags.Critical),
                isDamageOverride = Has(HitFlags.FixedDamage),
                isStatusEffect = Has(HitFlags.FromStatus),
                burnChance = Chance(HitOutcome.Burn),
                burnLevel = hit.EffectLevel,
                freezeChance = Chance(HitOutcome.Freeze),
                freezeDuration = hit.FreezeSec,
                slowChance = Chance(HitOutcome.Slow),
                slowLevel = hit.EffectLevel,
                shockChance = Chance(HitOutcome.Shock),
                shockLevel = hit.EffectLevel,
                poisonChance = Chance(HitOutcome.Poison),
                poisonLevel = hit.EffectLevel,
                chaosChance = Chance(HitOutcome.Chaos),
                chaosLevel = hit.EffectLevel,
                rootChance = Chance(HitOutcome.Root),
                rootDuration = hit.RootSec,
                odProgMultiplier = 0f // no signature charge, see above
            };
        }

        // Null when there was none, or when it is already gone here.
        private static Entity? AttackerOf(WizardHit hit)
        {
            if (hit.Attacker == WizardHit.EnemyAttacker) return EnemyStateSync.EntityOf(hit.EnemyId);
            var wizards = GameController.playerScripts;
            return hit.Attacker < wizards.Length ? wizards[hit.Attacker] : null;
        }

        private static void Count(bool stunned, string what)
        {
            _count++;
            if (stunned) Stuns++;
            if (Time.unscaledTime < _nextDiag) return;
            _nextDiag = Time.unscaledTime + DiagSec;
            Plugin.Log.LogInfo($"[WizardHit] {what}: {_count} hits, {Stuns} stuns");
        }

        private static void OnSessionEnd()
        {
            _running = null;
            _shownAtOnce.Clear();
            _held.Clear();
            _news.Clear();
            _outlasted.Clear();
            Array.Clear(_hadWorked, 0, _hadWorked.Length);
            _shownWithout = HitOutcome.None;
            _shownNewest = false;
            _count = Stuns = 0;
#if DEBUG
            LosesBlows = false;
#endif
        }
    }
}
