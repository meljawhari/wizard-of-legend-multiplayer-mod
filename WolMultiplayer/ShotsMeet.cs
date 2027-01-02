using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Shots that meet end each other, a blade or a shield takes one away, and some shields and walls throw one back. Every screen
    // decided that by itself. Shots of an enemy and of a wizard are up to 0.2 s apart on two screens, so they met on one and passed each other on
    // the other: a shard of the last boss broke as it appeared on the host, at a wizard's shot that was gone on the guests by then, and flew on there
    // (playthrough-earth 2026-12-27_20-30-31, 1121.4 s; -fire 21-11-43, 1093.1 s).
    // So the host says which shot ended or was thrown back, where, and which way. A guest's shot does nothing by itself where two others meet.
    // Nor does one of the own wizard. It ended at once, and nearly every fifth own fire arc that met something was gone on its player's screen, often in the
    // frame of the throw, while the host's flew on and struck (playthrough-rush 2026-12-28, three runs): the own shot is a round trip ahead of the enemies'. Now it
    // flies on with a spark, as the stronger of two does, and ends at the host's word. Until that can be here what it touches is not struck here (_doubts).
    // An own blade or shield acts at once, as its player expects, and the host's word only puts the way right. If the host's missed there is no word, and the shot
    // comes back (OwnTakes).
    // Each shot is told apart by the seed of its dice (AttackDice). One without, or from a pool, meets on each screen by itself as before.
    // The charged arrows of the air boss and of wind archers have none; they have a number from ArrowEnds, and only that one is thrown back is told here. A wizard's
    // shield threw three of his fan back on the host and broke by it. The guests heard of that before the arrows were there: their shield broke first,
    // and the arrows flew on at the wizards (playthrough-rush 2026-12-28_09-33-21, 310.2 s).
    // The host also says where a chaos weapon that a wizard has let go burst at somebody. A knight was flung past it, 0.7 units further back on the guest:
    // its weapon flew by and burst 4.8 units further on, at another one (spells-chaos 2026-12-28_06-16-24, 46.0 s).
    // One of the two may have no number, as a boss's arrow. Then that one meets here by itself, and the other one still waits for the host's word: a fire arc of a
    // friend met an arrow of the air boss's fan on one guest's screen only. It was gone there with smoke and blast, and the host's flew on for 13 units
    // (playthrough-rush 2026-12-28_21-39-29, 311.8 s).
    // A ball lightning, of the arcana or of the relic, and an Aqua Prison end here like the others. Whom they catch is TargetCaughtSync's.
    // A ball lightning is weaker afterwards. One that wins loses strikes by it, so the host
    // tells how many (Weaker). The small ones that a big one calls to its target come from all sides at once: each screen's own.
    // Of a wind rogue's shuriken only its touches and its turn were told (WindShurikens): two that a wizard struck away flew on for 1.4 s and 6 units on both guests'
    // screens (playthrough-earth 2026-12-30_14-49-56, 1005.3 s). The host says too whether it had turned by then: the way back often leads past the same place.
    // Not here: the other ends
    // of the arrows of the air boss's fan (ArrowEnds), and his balls of wind (ArrowBalls).
    [ModFeature]
    internal static class ShotsMeet
    {
        internal const float WaitSec = 1f; // the word can be here before the guest's own exists or has come so far
        private const int MostWaiting = 64;
        private const float ShieldNear = 1.5f; // from the place where the host's shot met it: the wizard who carries it is not quite as far here

        private sealed class Word
        {
            public ShotMet Met;
            public ShotEnd Place = null!;
        }

        // Guest: what would have taken a shot away or thrown it back here.
        private struct Touch
        {
            public Projectile Shot;
            public NegateProjectiles By;
            public Collider2D Its;
        }

        private static readonly EarlyNews<Word> _waiting = new EarlyNews<Word>(WaitSec, MostWaiting);
        private static readonly HashSet<int> _notYet = new HashSet<int>(); // flights with an earlier word that still waits
        private static readonly List<Touch> _touches = new List<Touch>();
        private static readonly RecentWords<bool> _backHere = new RecentWords<bool>(); // guest: flights that were thrown back on this screen, with their flash
#if DEBUG
        /// <summary>For shots-meet: a word of the host's has not been shown yet.</summary>
        internal static bool WordIsHere => _waiting.Count > 0;
#endif
        private static bool _applying;
        private static readonly AccessTools.FieldRef<NegateProjectiles, Attack?> Blade = AccessTools.FieldRefAccess<NegateProjectiles, Attack?>("attack");
        private static readonly AccessTools.FieldRef<NegateProjectiles, bool> HasBegun = AccessTools.FieldRefAccess<NegateProjectiles, bool>("initialized");
        private static readonly MethodInfo Negates = AccessTools.DeclaredMethod(typeof(NegateProjectiles), "OnTriggerEnter2D");

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static bool Hosting => NetManager.IsConnected && NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.ShotMet, (from, data) => Hear(ShotMetWire.Read(data)));
            Pump.Add(651, "shots that meet", Tick); // the news is delivered at 650
        }

        internal static void Hear(ShotMet met)
        {
            if (met.IsBall) ArrowBalls.Hear(met);
            else if (met.IsWave) WavesMeet.Hear(met);
            else if (!met.IsShot) ShieldCount.Hear(met);
            else _waiting.Add(new Word { Met = met, Place = new ShotEnd(met.X, met.Y) }, Time.time);
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ShotsMeet), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "HandleProjectileCollision"), prefix: Own(nameof(MayMeet)), postfix: Own(nameof(HaveMet)));
            h.Patch(Negates, prefix: Own(nameof(MayNegate)), postfix: Own(nameof(HasNegated)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosWeapon), "ResetProjectile"), prefix: Own(nameof(WeaponBursts)));
            h.Patch(AccessTools.Method(typeof(Attack), "ExecuteAttack"), prefix: Own(nameof(MayStrike)));
        }

        private static readonly AccessTools.FieldRef<ChaosWeapon, bool> Released = AccessTools.FieldRefAccess<ChaosWeapon, bool>("relCompleted");

        // At a wall or at the end of its flight each screen's bursts at the same place by itself.
        private static void WeaponBursts(ChaosWeapon __instance)
        {
            if (Hosting && Released(__instance) && __instance.flagForReset && AttackDice.SeedOf(__instance) != 0) Tell(ShotMetKind.Ends, __instance);
        }

        private static void OnSceneLoaded(string scene) => Clear();

        // Else the last shots that met lie here until two others meet, each with its wizard.
        private static void ForgetGone()
        {
            _sparked.RemoveAll(IsOver);
            _doubts.RemoveAll(doubt => doubt.Key == null || doubt.Value <= Time.time);
            _touches.RemoveAll(touch => IsOver(touch.Shot) || touch.By == null);
        }

        private static bool IsOver(Projectile? shot) => shot == null || !shot.gameObject.activeInHierarchy;

        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _waiting.Clear();
            _touches.Clear();
            _backHere.Clear();
            _sparked.Clear();
            _doubts.Clear();
            OwnTakes.Clear();
        }

        // -- An own shot that has met something here ------------------------------------------------

        private static readonly List<KeyValuePair<Projectile, float>> _doubts = new List<KeyValuePair<Projectile, float>>(); // until when the host's word can come

        private static void Doubt(Projectile shot)
        {
            float now = Time.time;
            _doubts.RemoveAll(d => d.Key == null || d.Value <= now || ReferenceEquals(d.Key, shot));
            _doubts.Add(new KeyValuePair<Projectile, float>(shot, now + ShotMet.DoubtSec(NetManager.LastRttMs)));
        }

        // Most likely it is over on the host, so it strikes nobody behind the shield or the arrow. If it is not, the host tells of its blows (HitLooks, PropSync).
        // It stands still at whom it would have ended at (FriendShots.WaitInDoubt): it flew on through the other wizard, who was struck all the same, and burst 3 units behind.
        private static bool MayStrike(Attack __instance, Collider2D __0)
        {
            if (_doubts.Count == 0 || !IsGuest) return true;
            var shot = __instance.GetComponentInParent<Projectile>();
            foreach (var doubt in _doubts)
                if (ReferenceEquals(doubt.Key, shot))
                {
                    if (Time.time >= doubt.Value) return true;
                    ThrottledLog.Info("shots-meet-doubt", $"[ShotsMeet] own {shot!.name} touches somebody at ({shot.transform.position.x:F1}, {shot.transform.position.y:F1}) and waits for the host's word", burst: 5);
                    FriendShots.WaitInDoubt(__instance, __0, shot!, doubt.Value - Time.time);
                    return false;
                }
            return true;
        }

#if DEBUG
        /// <summary>For missile-cloud: it strikes nobody until the host's word can be here.</summary>
        internal static bool IsHeldBack(Projectile shot) => _doubts.Exists(d => ReferenceEquals(d.Key, shot) && Time.time < d.Value);
#endif

        // -- Who and what ------------------------------------------------------------------------

        private static bool IsKnown(Projectile? shot) => shot != null && !PoolUses.ToldElsewhere(shot) && AttackDice.SeedOf(shot) != 0
            && !(shot is WindArrowBall);

#if DEBUG
        internal static System.Action? TakenByWord; // the game's own event is only for a blade that is here (relic-kinds-1)
#endif

        // An arrow of an enemy has another number (ArrowEnds), and only that it is thrown back is told here.
        private static int FlightOf(Projectile shot) => AttackDice.SeedOf(shot) is int seed && seed != 0 ? seed : ArrowEnds.KeyOf(shot);
        private static bool IsArrow(Projectile? shot) => shot != null && !IsKnown(shot) && (AttackDice.SeedOf(shot) == 0 || PoolUses.ToldElsewhere(shot)) && ArrowEnds.KeyOf(shot) != 0;
        private static bool TryFind(int flight, out Projectile? shot) => AttackDice.TryFindShot(flight, out shot) || ArrowEnds.TryFind(flight, out shot);

        private static bool IsOwn(Entity? entity) => entity is Player wizard && wizard.playerID == NetManager.OwnSlot;
        private static bool IsOwn(GameObject? thing) => thing != null && IsOwn(thing.GetComponent<Entity>());
        private static bool IsOwn(Projectile shot) => IsOwn(shot.parentObject) || IsOwn(shot.parentEntity);
        private static bool IsOwn(NegateProjectiles by) =>
            IsOwn(by.parentObject) || Blade(by) is Attack blade && blade != null && (IsOwn(blade.parentObject) || blade.atkInfo != null && IsOwn(blade.atkInfo.entity));

        /// <summary>Guest: a shot that this one threw back on the host is still to come here.</summary>
        internal static bool HasToThrowBack(Entity owner) => _waiting.Has(word => word.Met.Kind == ShotMetKind.Reflected && ReferenceEquals(OwnerOf(word.Met), owner));

        /// <summary>Guest: the host's was thrown back, and this one has not come to that place yet. What the host says of it after that has to wait.</summary>
        internal static bool IsToBeThrownBack(int flight) => _waiting.Count > 0 && flight != 0 && _waiting.Has(word => word.Met.Kind == ShotMetKind.Reflected && word.Met.Flight == flight);

        internal static bool NameOwner(Entity? owner, ref ShotMet met)
        {
            if (owner is Player wizard) met.Wizard = (byte)wizard.playerID;
            else
            {
                var id = owner == null ? null : owner.GetComponent<EnemyNetId>();
                if (id == null || id.Id < 0) return false;
                met.Wizard = ShotMet.Enemy;
                met.EnemyId = (ushort)id.Id;
            }
            return true;
        }

        // Also one that has died since: what it threw back comes at the wizards all the same.
        internal static Entity? OwnerOf(ShotMet met)
        {
            if (met.Wizard == ShotMet.Enemy) return EnemyStateSync.EntityOrFallen(met.EnemyId);
            var wizards = GameController.playerScripts;
            return wizards != null && met.Wizard < wizards.Length ? wizards[met.Wizard] : null;
        }

        internal static void Tell(ShotMetKind kind, Projectile shot, Entity? owner = null, byte wornBy = 0, byte step = 0, NegateProjectiles? blade = null)
        {
            Vector2 at = shot.transform.position;
            var met = new ShotMet
            {
                Kind = kind, Flight = FlightOf(shot), X = at.x, Y = at.y,
                Way = kind == ShotMetKind.Reflected ? Heading.Of(shot.moveVector.x, shot.moveVector.y) : (byte)0,
                Wizard = wornBy, Step = kind <= ShotMetKind.Negated && IsInHand(shot) ? ShotMet.InHand
                    : kind <= ShotMetKind.Negated && shot is LightningXStrike strike ? ShotMet.AtCorner(Corners(strike))
                    : kind < ShotMetKind.Negated && shot.boomerang && !shot.boomerangReturning ? ShotMet.Outward : step
            };
            if (met.IsOver && shot is WindShuriken star) met.Step = ShotMet.AtCorner(WindShurikens.TurnsOf(star));
            if (blade != null)
            {
                met.BladeX = blade.transform.position.x;
                met.BladeY = blade.transform.position.y;
            }
            if (kind == ShotMetKind.Reflected && (met.Way == 0 || !NameOwner(owner, ref met))) return;
            NetManager.SendMsg(MsgType.ShotMet, ShotMetWire.Write(met));
        }

        // A Blazing Combo is thrown 0.08 s after it was made, and only then its burst gets its attack. The host's was taken away in the hand and burst without one; a guest's had
        // been thrown when the word came, and burst with it (moments-random-versus 2026-12-29_17-00-15, 159.8 s). No other shot of the game gets what it bursts with so late.
        private static readonly AccessTools.FieldRef<BlazingComboProjectile, string> BurstOf = AccessTools.FieldRefAccess<BlazingComboProjectile, string>("burstID");

        internal static readonly AccessTools.FieldRef<LightningXStrike, int> Corners = AccessTools.FieldRefAccess<LightningXStrike, int>("bounceCounter");

        private static bool IsInHand(Projectile shot) => shot is BlazingComboProjectile combo && string.IsNullOrEmpty(BurstOf(combo));

        // -- Two shots ---------------------------------------------------------------------------

        private struct Pair
        {
            public Projectile? One, Other; // host: those that can still end here
            public int OnesCharge, OthersCharge; // of a ball lightning: its strikes
        }

        private static bool MayMeet(Projectile __instance, Collider2D __0, bool __runOriginal, out Pair __state)
        {
            __state = default(Pair);
            if (!NetManager.IsConnected || __0 == null) return true;
            var other = __0.GetComponentInParent<Projectile>();
            if (other == null) return true;
            bool known = IsKnown(__instance), otherKnown = IsKnown(other);
            if (IsGuest)
            {
                if (!known && !otherKnown) return true;
                if (!__runOriginal || !CanMeet(__instance, other)) return false;
                if (!known || !otherKnown)
                {
                    if (!ArrowEnds.HasMet(__instance) && !ArrowEnds.HasMet(other)) MeetsAlone(known ? other : __instance, known ? __instance : other, __0);
                }
                else if (IsOwn(__instance) || IsOwn(other)) Clash(__instance, other, __0);
                if (known && IsOwn(__instance) && ShotMet.CanLose(__instance.alwaysWinCollision, other.alwaysWinCollision)) Doubt(__instance);
                if (otherKnown && IsOwn(other) && ShotMet.CanLose(other.alwaysWinCollision, __instance.alwaysWinCollision)) Doubt(other);
                return false;
            }
            if (known && !__instance.flagForReset) __state.One = __instance;
            __state.OnesCharge = ChargeOf(__state.One);
            if (otherKnown && !other.flagForReset) __state.Other = other;
            __state.OthersCharge = ChargeOf(__state.Other);
            return true;
        }

        private static readonly AccessTools.FieldRef<BallLightning, int> Charge = AccessTools.FieldRefAccess<BallLightning, int>("currentCharge");
        private static readonly AccessTools.FieldRef<BallLightning, int> ForACharge = AccessTools.FieldRefAccess<BallLightning, int>("baseDamage");

        private static int ChargeOf(Projectile? shot) => shot is BallLightning ball ? Charge(ball) : 0;

        private static void TellWeaker(Projectile? shot, int before)
        {
            if (before == 0 || shot == null || shot.flagForReset) return;
            int lost = before - ChargeOf(shot);
            if (lost > 0) Tell(ShotMetKind.Weaker, shot, null, 0, WireFit.Byte("charges a shot lost", lost));
        }

        private static readonly AccessTools.FieldRef<Projectile, int> Damage = AccessTools.FieldRefAccess<Projectile, int>("calculatedDamage");
        private static readonly AccessTools.FieldRef<Projectile, List<Projectile>> Collided = AccessTools.FieldRefAccess<Projectile, List<Projectile>>("collidedProjectiles");
        private static readonly List<Projectile> _sparked = new List<Projectile>(); // guest: met one here already, with a spark

        // As Projectile.HandleProjectileCollision asks.
        private static bool CanMeet(Projectile one, Projectile other)
        {
            var its = one.attackBox?.atkInfo;
            var others = other.attackBox?.atkInfo;
            return !one.ignoreProjectileCollisions && !other.ignoreProjectileCollisions && !Collided(one).Contains(other) && !Collided(other).Contains(one)
                && its != null && others != null && its.skillCategory != others.skillCategory
                && (GameController.pvpOn || !(one.parentEntity is Player) || !(other.parentEntity is Player));
        }

        // Both have a number: only the spark and the sound, which the player of one of them expects at once.
        private static void Clash(Projectile one, Projectile other, Collider2D touched)
        {
            Collided(one).Add(other);
            SoundManager.PlayWithDistAndSPR("ImpactNegate", one.transform.position, 1f);
            Spark(one, touched);
            _sparked.Add(one);
            _sparked.Add(other);
        }

        private static void Spark(Projectile one, Collider2D touched)
        {
            PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle((HitSparkType)2, touched.transform.position, one.attackBox!.transform.position, null, null, 0f);
            CameraController.ShakeCamera(0.25f, false);
            _sparked.RemoveAll(IsOver);
        }

        // As Projectile.HandleProjectileCollision and OnProjectileCollision do it, but only for the one without a number.
        private static void MeetsAlone(Projectile one, Projectile numbered, Collider2D touched)
        {
            Damage(one) = ShotMet.DamageLeft(Damage(one), one.alwaysWinCollision, Damage(numbered), numbered.alwaysWinCollision);
            Collided(numbered).Add(one);
            one.OnProjectileCollision(touched, numbered, false);
            Spark(one, touched);
            _sparked.Add(numbered);
        }

        private static void HaveMet(Pair __state)
        {
            // For every collider that a shot touches: nothing here may take memory.
            bool first = HasEnded(__state.One), second = HasEnded(__state.Other);
            if (first) Tell(ShotMetKind.EndsBright, __state.One!);
            if (second) Tell(first ? ShotMetKind.Ends : ShotMetKind.EndsBright, __state.Other!);
            TellWeaker(__state.One, __state.OnesCharge);
            TellWeaker(__state.Other, __state.OthersCharge);
        }

        private static bool HasEnded(Projectile? shot) => shot != null && shot.flagForReset;

        // -- A blade, a shield, a wall of water ----------------------------------------------------

        private struct Before
        {
            public Projectile? Shot;
            public GameObject? Owner;
            public bool Forced, Outward;
        }

        private static bool MayNegate(NegateProjectiles __instance, Collider2D __0, out Before __state)
        {
            __state = default(Before);
            if (!NetManager.IsConnected || __0 == null || __0.transform.parent == null) return true;
            var shot = __0.transform.parent.GetComponent<Projectile>();
            if (!IsKnown(shot) && !(__instance.reflect && IsArrow(shot))) return true;
            // An own boomerang turns at once: ReboundSync takes that back if the host's did not.
            if (IsGuest && !_applying && !IsOwn(__instance) && (!shot.boomerang || !IsOwn(shot) && ReboundSync.Follows(shot)))
            {
                if (IsOwn(shot) && Takes(__instance, shot)) Doubt(shot);
                _touches.RemoveAll(t => t.Shot == null || t.By == null || ReferenceEquals(t.Shot, shot));
                _touches.Add(new Touch { Shot = shot, By = __instance, Its = __0 });
                return false;
            }
            __state = new Before { Shot = shot, Owner = shot.parentObject, Forced = shot.forcedReturn, Outward = shot.boomerang && !shot.boomerangReturning };
            if (IsGuest && !_applying && !shot.boomerang && IsKnown(shot) && !IsOwn(shot) && Takes(__instance, shot)) OwnTakes.Begin(shot);
            return true;
        }

        // As NegateProjectiles.OnTriggerEnter2D asks, without its dice. A friend's blade was missing here: a guest's own chaos weapon that crossed it struck nobody
        // for 0.1 s and a round trip, flew through its enemy and burst 5 units behind it (spells-chaos 2026-12-28_23-39-04, 44.5 s). Whether the blade is on at all was missing
        // too: the stones round a friend held seven own missiles back (soak-coop-3p 2026-12-29_22-02-08, 1513.2 s).
        private static bool Takes(NegateProjectiles by, Projectile shot)
        {
            var info = shot.attackBox?.atkInfo;
            return !shot.ignoreNegate && !shot.forcedReturn && info != null && (shot.parentObject == null || shot.parentObject != by.parentObject) && info.skillCategory != by.skillCategory
                && ShotMet.BladeMinds(HasBegun(by), by.skillCategory ?? "", info.targetNames.Contains(Globals.allyHBStr) || info.targetNames.Contains(Globals.allyFCStr));
        }

        private static void HasNegated(NegateProjectiles __instance, Before __state)
        {
            var shot = __state.Shot;
            if (shot == null || _applying) return;
            OwnTakes.End(shot, __state.Owner);
            if (!__state.Forced && shot.forcedReturn)
            {
                // Here that a shield did it, and there where it turned: in this order, so that a guest knows of the shield as its copy turns.
                if (Hosting && !IsArrow(shot)) Tell(ShotMetKind.Negated, shot, null, WornBy(__instance), __state.Outward ? ShotMet.Outward : (byte)0, __instance);
                if (shot.boomerang) ReboundSync.TurnedBack(shot);
            }
            else if (__instance.parentObject != null && shot.parentObject == __instance.parentObject && shot.parentObject != __state.Owner)
            {
                if (Hosting) Tell(ShotMetKind.Reflected, shot, shot.parentObject.GetComponent<Entity>());
                else _backHere.Say(FlightOf(shot), true, Time.time);
            }
        }

        private static readonly AccessTools.FieldRef<ProjectileNegateShield, Transform?> Follows = AccessTools.FieldRefAccess<ProjectileNegateShield, Transform?>("followTrans");

        // The shield of a relic that takes shots away.
        private static byte WornBy(NegateProjectiles by)
        {
            var shield = by.GetComponentInParent<ProjectileNegateShield>();
            var body = shield != null ? Follows(shield) : null;
            var wizard = body != null ? body.GetComponentInParent<Player>() : null;
            return wizard != null ? (byte)wizard.playerID : ShotMet.Nobody;
        }

        private static NegateProjectiles? ShieldOf(byte slot)
        {
            foreach (var shield in UnityEngine.Object.FindObjectsOfType<ProjectileNegateShield>()) // seldom: only for a shot that such a shield took
            {
                var by = shield.GetComponentInChildren<NegateProjectiles>();
                if (by != null && WornBy(by) == slot) return by;
            }
            return null;
        }

        /// <summary>Guest: it was not thrown back after all.</summary>
        internal static void NotThrownBack(Projectile shot) => _backHere.Forget(FlightOf(shot));

        // -- The host's word ---------------------------------------------------------------------

        private static void Tick()
        {
            if (!IsGuest || _waiting.Count == 0) return;
            _notYet.Clear();
            _waiting.Show(Time.time, Show, word =>
            {
                // It never came near the place, but the host's is over.
                if (word.Met.Kind != ShotMetKind.Reflected && word.Met.Kind != ShotMetKind.Weaker && !TurnsBack(word.Met) && AttackDice.TryFindShot(word.Met.Flight, out var late) && late != null && Flies(late))
                {
                    TargetCaughtSync.Release(late);
                    if (late is WindShuriken star) WindShurikens.EndsNow(star);
                    PropSync.EndShot(late, late.transform.position, ShotEnding.Of(word.Met.Kind));
                }
                ThrottledLog.Info("shots-meet", $"[ShotsMeet] {word.Met.Kind} at ({word.Met.X:F1}, {word.Met.Y:F1}): none came there");
            });
        }

        // A boomerang that a shield took flies back to its wizard, the way that ReboundSync says.
        private static bool TurnsBack(ShotMet met) =>
            met.Kind == ShotMetKind.Negated && AttackDice.TryFindShot(met.Flight, out var shot) && shot != null && shot.boomerang && ReboundSync.Follows(shot);

        /// <summary>Guest: the host's boomerang turns here because a shield took it, and the copy does so now. False: that is not why it turns.
        /// Else the copy would turn as if its time were up. An Earth Boomerang spins for 0.64 s then and strikes once more as it leaves, while the host's was home after a frame
        /// (soak-coop-3p 2026-12-30_08-35-52, 512.4 to 513.1 s, both guests).</summary>
        internal static bool TakesBack(Projectile shot)
        {
            if (!IsGuest || _waiting.Count == 0 || shot.boomerangReturning || shot.forcedReturn) return false;
            int flight = FlightOf(shot);
            ShotMet? taken = null;
            _waiting.Has(word =>
            {
                if (word.Met.Flight != flight || word.Met.Kind != ShotMetKind.Negated || word.Met.Step != ShotMet.Outward) return false;
                taken = word.Met;
                return true;
            });
            if (taken == null) return false;
            GoesStraightHome(shot, taken.Value);
            return true;
        }

        private static readonly AccessTools.FieldRef<EarthBoomerang, int> SpinClock = AccessTools.FieldRefAccess<EarthBoomerang, int>("hitStopwatchID");
        private static readonly AccessTools.FieldRef<IceBoomerang, ChaosQuickStopwatch> StaysOut = AccessTools.FieldRefAccess<IceBoomerang, ChaosQuickStopwatch>("retStopwatch");

        private static readonly AccessTools.FieldRef<ShockBoomerang, ChaosQuickStopwatch> Curves = AccessTools.FieldRefAccess<ShockBoomerang, ChaosQuickStopwatch>("retStopwatch");
        private static readonly AccessTools.FieldRef<ShockBoomerang, Transform?> Partner = AccessTools.FieldRefAccess<ShockBoomerang, Transform?>("otherTrans");
        private const float ShocksTurn = 0.5f; // of its speed is left after its ordinary turn

        // As a shield does it. No blade or shield need be there on this screen.
        private static void GoesStraightHome(Projectile shot, ShotMet met)
        {
            bool hadTurned = shot.boomerangReturning;
            if (!Taken(shot, met, null) || !shot.forcedReturn)
            {
                PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle((HitSparkType)2, shot.transform.position, shot.transform.position, null, null, 0f);
                Knock(shot, met);
                CameraController.ShakeCamera(0.25f, false); // as the game does for each
                shot.ForceProjectileToReturn();
            }
            // What an ordinary turn had begun.
            if (shot is EarthBoomerang earth && SpinClock(earth) != 0)
            {
                ChaosStopwatch.Stop(SpinClock(earth));
                SpinClock(earth) = 0; // the game leaves the spin with its next step
            }
            if (shot is IceBoomerang ice) StaysOut(ice).IsRunning = false;
            if (shot is ShockBoomerang shock && hadTurned)
            {
                Curves(shock).IsRunning = false;
                shock.moveSpeed /= ShocksTurn;
                EndSecond(shock);
            }
            ThrottledLog.Info("shots-meet-home", $"[ShotsMeet] {shot.name}: a shield took the host's on its way out at ({met.X:F1}, {met.Y:F1}), so it goes straight home", burst: 5);
        }

        // Two shots sound where they meet, but a blade where it is itself: that of a Dragon Breath 5 units from the boulder that it took (clear-view-4p 2027-01-01_19-47-57, 59.0 s).
        private static void Knock(Projectile shot, ShotMet met) =>
            SoundManager.PlayAudioWithDistance("ImpactNegate", met.Kind == ShotMetKind.Negated ? new Vector2(met.BladeX, met.BladeY) : (Vector2)shot.transform.position, null, 24f, -1f, 1f, false);

        // Only an ordinary turn makes a second Shock Boomerang.
        private static void EndSecond(ShockBoomerang shock)
        {
            var second = Partner(shock) != null ? Partner(shock)!.GetComponent<Projectile>() : null;
            Partner(shock) = null;
            if (second != null && second.gameObject.activeInHierarchy) PropSync.EndShot(second, second.transform.position, EndedBy.Nothing);
        }

        // What its turn began here and the host's never did. The stroke with which it turned has been seen by then.
        private static void HadTurned(Projectile shot, Vector2 at)
        {
            if (shot is ShockBoomerang shock) EndSecond(shock);
            var info = shot.attackBox != null ? shot.attackBox.atkInfo : null;
            if (SyncRecorder.On && info != null && shot.parentEntity is Player owner) SyncRecorder.StrokeEndedByTheWord(owner.playerID, info.skillID, at);
        }

        private static bool Flies(Projectile shot) => shot.gameObject.activeInHierarchy && !shot.flagForReset && !shot.forcedReturn;

        private static bool Show(Word word)
        {
            var met = word.Met;
            if (_notYet.Contains(met.Flight)) return false; // in their order
            if (!TryFind(met.Flight, out var shot))
            {
                _notYet.Add(met.Flight);
                return false;
            }
            if (met.Kind == ShotMetKind.Weaker)
            {
                if (shot is BallLightning ball && Flies(ball))
                {
                    Charge(ball) = System.Math.Max(1, Charge(ball) - met.Step);
                    if (ball.released) Damage(ball) = Charge(ball) * ForACharge(ball);
                    ThrottledLog.Info("shots-meet-weaker", $"[ShotsMeet] {ball.name} lost {met.Step} strikes as on the host, {Charge(ball)} left", burst: 5);
                }
                return true;
            }
            if (shot != null && met.Kind == ShotMetKind.Reflected) ArrowEnds.FliesOn(shot);
            var owner = met.HasOwner ? OwnerOf(met) : null;
            if (shot != null && OwnTakes.IsConfirmed(shot, met, owner)) return true;
            if (TurnsBack(met))
            {
                if (!shot!.boomerangReturning)
                {
                    _notYet.Add(met.Flight);
                    return false;
                }
                if (!shot.gameObject.activeInHierarchy || shot.forcedReturn) return true;
                if (met.Step == ShotMet.Outward) GoesStraightHome(shot, met); // it had turned here the ordinary way before the word came, as an own one can
                else Taken(shot, met, null);
                return true;
            }
            if (shot == null || !Flies(shot)) // the usual case where the own wizard had a part in it
            {
                // On the host it met another shot and a shield in the same moment. The first word ended it here, and nobody saw that the shield had thrown it
                // back (playthrough-fire 2026-12-28_15-03-34, 797.5 s, both guests).
                // The game destroys most shots as they end, and then this one cannot be asked any more whose it was: a frame later the flash and the sound were missing
                // all the same (attack-meets-2 2026-12-29_02-13-06, 174.7 s).
                if (met.Kind == ShotMetKind.Reflected && owner != null && (shot != null ? shot.parentObject != owner.gameObject : !_backHere.Has(met.Flight, Time.time))) Glint(met, owner);
                // The same with a shield that takes shots away.
                if (shot != null && met.Kind == ShotMetKind.Negated && shot.gameObject.activeInHierarchy && !shot.forcedReturn) Taken(shot, met, null);
                return true;
            }
            if (owner != null && shot.parentObject == owner.gameObject)
            {
                Steer(shot, met); // thrown back here at once
                return true;
            }
            Vector2 at = shot.transform.position, way = WayOf(shot);
            // An own boomerang had turned beyond the place as the word came. It hung there for 0.66 s, struck, and was over only on its way back (soak-versus-4p 2026-12-30_08-25-10, 1758.4 s).
            bool isPast = met.IsPast(shot.boomerangReturning);
            if (!isPast && PropSync.IsHeld(shot))
            {
                word.Place.Rests(at.x, at.y);
                _notYet.Add(met.Flight);
                return false;
            }
            var zigzag = met.IsOver ? shot as LightningXStrike : null;
            if (zigzag != null && ShotMet.IsBeforeCorner(met.Step, Corners(zigzag)))
            {
                _notYet.Add(met.Flight);
                return false;
            }
            if (met.IsOver && shot is WindShuriken star)
            {
                int turns = WindShurikens.TurnsOf(star);
                if (ShotMet.IsBeforeCorner(met.Step, turns))
                {
                    _notYet.Add(met.Flight);
                    return false;
                }
                if (ShotMet.IsPastCorner(met.Step, turns)) // it ends where it is
                {
                    met.X = at.x;
                    met.Y = at.y;
                    word.Place = new ShotEnd(at.x, at.y);
                }
            }
            // One that circles its wizard is on another part of its round by now: it ends where it is.
            bool circles = shot is AirSpinner spinner && !FliesAway(spinner);
            if (!circles && !isPast && !word.Place.Reached(at.x, at.y) && !word.Place.IsBehind(at.x, at.y, way.x, way.y))
            {
                _notYet.Add(met.Flight);
                return false;
            }
            ThrottledLog.Info("shots-meet", $"[ShotsMeet] {shot.name} {met.Kind} at ({met.X:F1}, {met.Y:F1}) as on the host, was at ({at.x:F1}, {at.y:F1})", burst: 5);
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.ShotsMeet");
#endif
            if (isPast) HadTurned(shot, at);
            TargetCaughtSync.Release(shot);
            if (met.IsOver && shot is WindShuriken over) WindShurikens.EndsNow(over);
            if (met.IsOver && met.Step == ShotMet.InHand && shot is BlazingComboProjectile thrown) thrown.SetBurstInfo("", "", 0);
            // A strike turns by its own clock: moved between the same two corners it would only turn beside the next one.
            if (!circles && !(zigzag != null && ShotMet.IsAtCorner(met.Step, Corners(zigzag)))) shot.transform.position = new Vector3(met.X, met.Y, shot.transform.position.z);
            if (met.Kind == ShotMetKind.Reflected)
            {
                if (owner == null)
                {
                    Steer(shot, met); // the thrower is gone here, and the host's flies back all the same
                    return true;
                }
                if (!Taken(shot, met, owner)) ThrowBack(shot, owner, met);
                Steer(shot, met);
            }
            else if (met.Kind != ShotMetKind.Negated || !Taken(shot, met, null))
            {
                if (met.Kind != ShotMetKind.Ends && !_sparked.Remove(shot))
                {
                    PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle((HitSparkType)2, shot.transform.position, shot.transform.position, null, null, 0f);
                    Knock(shot, met);
                }
                if (met.Kind == ShotMetKind.Negated)
                {
                    CameraController.ShakeCamera(0.25f, false); // as the game does for each
#if DEBUG
                    TakenByWord?.Invoke();
#endif
                    ThrottledLog.Info("shots-meet-gone", $"[ShotsMeet] {shot.name}: the host's was taken away at ({met.X:F1}, {met.Y:F1}), but no blade or shield is there on this screen: spark and sound only", burst: 5);
                }
                PropSync.EndShot(shot, shot.transform.position, ShotEnding.Of(met.Kind));
            }
            return true;
        }

        // The ball of a Water Dash rides on its wizard and has no way of its own before the dash ends. A blade had taken the host's; the ball of two guests, more than Near past the
        // place at the first look, rode on to the end of the dash, and on one of them it struck once more and left a whirl (soak-versus-4p 2026-12-30_08-25-10, 202.7 s).
        private static Vector2 WayOf(Projectile shot) =>
            shot.moveVector == Vector2.zero && shot is WaterBallProjectile && shot.parentEntity is Player rider && rider.fsm.currentState is Player.WaterDash ? rider.movement.dashVector : shot.moveVector;

        private static readonly AccessTools.FieldRef<AirSpinner, bool> FliesAway = AccessTools.FieldRefAccess<AirSpinner, bool>("isFinal");

        // It touched the blade or shield here too, so the game shows all that belongs to it. False: it did not, or that is gone.
        private static bool AsTouched(Projectile shot)
        {
            int nth = _touches.FindIndex(t => ReferenceEquals(t.Shot, shot));
            if (nth < 0) return false;
            var touch = _touches[nth];
            _touches.RemoveAt(nth);
            return touch.By != null && touch.Its != null && Touches(shot, touch.By, touch.Its);
        }

        private static bool Touches(Projectile shot, NegateProjectiles by, Collider2D its)
        {
            var owner = shot.parentObject;
            float chance = by.reflectChance;
            by.reflectChance = 1f; // the host has rolled
            _applying = true;
            try { Negates.Invoke(by, new object[] { its }); }
            finally
            {
                _applying = false;
                by.reflectChance = chance;
            }
            return shot.forcedReturn || shot.parentObject != owner;
        }

        /// <summary>
        /// The blade or shield that took it on the host does so here, with all that the game shows and gives for it. The word is often here before this
        /// screen's shot has come to the shield: an arrow shot from close by ended with a spark alone, without the ring of ice of the relic that stops
        /// shots and without its charge for the signature (relics-12 2026-12-28_22-06-38, 29.3 s; relics-13 2026-12-28_22-06-00, 65.9 s).
        /// That shield is a piece of ice that circles its wizard, 1.5 units away, and on each screen it is at another point of its way. So the host names
        /// the wizard, and it takes the shot here wherever it is; a search near the place missed it (shots-meet 2026-12-28_23-02-46).
        /// </summary>
        private static bool Taken(Projectile shot, ShotMet met, Entity? owner)
        {
            if (AsTouched(shot)) return true;
            Collider2D? its = null;
            foreach (var one in shot.GetComponentsInChildren<Collider2D>(true))
                if (one.transform.parent == shot.transform) { its = one; break; } // what the game asks of it
            if (its == null) return false;
            if (met.Kind == ShotMetKind.Negated && met.Wizard != ShotMet.Nobody) return ShieldOf(met.Wizard) is NegateProjectiles worn && Touches(shot, worn, its);
            var place = new Vector2(met.X, met.Y);
            var near = new List<KeyValuePair<float, NegateProjectiles>>();
            foreach (var one in Physics2D.OverlapCircleAll(place, ShieldNear))
            {
                var by = one.GetComponentInParent<NegateProjectiles>();
                if (by == null || !by.isActiveAndEnabled || near.Exists(n => n.Value == by) || by.GetComponentInParent<ProjectileNegateShield>() != null) continue;
                if (owner != null ? !by.reflect || by.parentObject != owner.gameObject : by.reflect && !shot.ignoreReflect) continue;
                near.Add(new KeyValuePair<float, NegateProjectiles>(one.bounds.SqrDistance(new Vector3(place.x, place.y, one.bounds.center.z)), by));
            }
            near.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (var one in near)
                if (Touches(shot, one.Value, its)) return true; // the game says no to one that does not take this shot
            return false;
        }

        // As NegateProjectiles does, without the shield that this screen's shot did not touch.
        private static void ThrowBack(Projectile shot, Entity by, ShotMet met)
        {
            Heading.Read(met.Way, out float x, out float y);
            if (shot.attackBox?.atkInfo == null || !shot.OnReflect(new Vector2(x, y), 1f)) return;
            shot.attackBox.parentObject = shot.parentObject = by.gameObject;
            var info = shot.attackBox.atkInfo;
            info.skillCategory = by.skillCategory;
            info.targetNames.Add(Globals.allyHBStr);
            info.targetNames.Add(Globals.enemyHBStr);
            Glint(shot.transform.position, x, y, by);
        }

        private static void Glint(ShotMet met, Entity by)
        {
            Heading.Read(met.Way, out float x, out float y);
            Glint(new Vector3(met.X, met.Y), x, y, by);
        }

        private static void Glint(Vector3 at, float x, float y, Entity by)
        {
            PoolManager.GetPoolItem<ParticleEffect>("ReflectEffect").Emit(1, at,
                new ParticleSystemOverride { localEulerAngles = Globals.GetRotationVector(new Vector2(x, y)) }, null, 0f, null, null);
            // The game's sound comes from the shield or blade, not from the shot: 2 units apart (playthrough-fire 2026-12-28_15-03-34, 921.8 s).
            var shield = by.GetComponentInChildren<NegateProjectiles>();
            SoundManager.PlayWithDistAndSPR("ImpactReflect", shield != null ? shield.transform.position : by.transform.position, 1f);
        }

        // It is as far from the place where it was thrown back as before, but on the host's way.
        private static void Steer(Projectile shot, ShotMet met)
        {
            float flown = Vector2.Distance(shot.transform.position, new Vector2(met.X, met.Y));
            Heading.Read(met.Way, out float x, out float y);
            shot.transform.position = new Vector3(met.X + x * flown, met.Y + y * flown, shot.transform.position.z);
            ReboundSync.FlyOn(shot, met.Way);
        }
    }
}
