using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Spark, sound, splash and red flash of a hit on an enemy. A guest shows its own copy of each hit at once (HitEffects).
    // One that only the host's copy landed was made up from the lost health: without its element, without the sound of a
    // critical one, and one that a shield or armor took whole was not shown at all. Now the host says how each hit looked, in
    // the message of its number, and a guest shows those for which it had none of its own.
    // A blow on the partner of the lightning boss takes health from the boss and shows at the partner, which has no id: the boss lost 8 health
    // to a fire arc, and no guest saw a hit (playthrough-rush 2026-12-29_02-22-53, 384.8 s).
    // A guest's copy can meet a boss that still has the shield it has lost on the host. Then the host's sound and flash follow
    // (LANE4Q 2026-12-29_02-10-51, 426.1 s: the kill had slowed the host's time, and the last boss stood up in between).
    [ModFeature]
    internal static class HitLooks
    {
        // The guest's copy of the attack may land a little after the host's news of it.
        internal const float WaitSec = 0.15f; // of the real time. A copy that lands later in slow motion: LateBlows
        // The enemy itself may still be to come: one that a card brings takes about a second. Later the look is dropped.
        private const float ToComeSec = 1f;

        private struct Waiting
        {
            public HitLook Look;
            public EnemyNetId? Puppet; // as the news came: a dead one has no id any more a moment later. Null: its object was gone already
            public float Since, HeardAt; // in the real time and in the game's
            public Vector3? At; // where it was as the news came. Null: it did not stand here yet
        }

        private const int MostWaiting = 256; // a big attack on a full room
        private static readonly EarlyNews<Waiting> _waiting = new EarlyNews<Waiting>(ToComeSec, MostWaiting);
        private static readonly ShownHits _shown = new ShownHits();
        private static readonly AccessTools.FieldRef<Health, bool> Shielded = AccessTools.FieldRefAccess<Health, bool>("attackShielded");
        private static readonly AccessTools.FieldRef<Health, bool> Guarded = AccessTools.FieldRefAccess<Health, bool>("guardNextAtk");
        private static readonly MethodInfo FlashRed = AccessTools.Method(typeof(Health), "FlashRed");

        /// <summary>Guest: hits that only the host's copy landed.</summary>
        internal static int ShownForHost { get; private set; }

#if DEBUG
        /// <summary>Guest, for the tests: those shown where somebody was whose object is gone.</summary>
        internal static int OverNobody;
        /// <summary>Guest, for attack-meets: as before the lightning boss's statue has burst, when his partner is not made yet.</summary>
        internal static bool PartnerToCome;
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(651, "looks of hits", Tick); // after the news (604) and the deaths (620)

        // The game calls it right after it has shown the hit.
        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(Health), "AnnounceTakeDamageEvent"), prefix: new HarmonyMethod(typeof(HitLooks), nameof(HitShown)));

        private static void OnSceneLoaded(string scene) => Clear();

        private static void OnSessionEnd()
        {
            Clear();
            ShownForHost = 0;
#if DEBUG
            PartnerToCome = false;
#endif
        }

        private static void Clear()
        {
            _waiting.Clear();
            _shown.Clear();
        }

        // Host. Hits on wizards are WizardHitSync's.
        private static void HitShown(Health __instance, AttackInfo givenAtkInfo)
        {
            if (!NetManager.SessionActive || !givenAtkInfo.showDamageEffect) return;
            if (NetManager.IsHost && __instance.entityScript is Destructible) PropSync.BlowShown(__instance, givenAtkInfo);
            var boss = BossOf(__instance);
            bool isPartner = boss != null;
            if (!NetManager.IsHost && !isPartner) return; // HitHere
            var enemy = isPartner ? boss : __instance.GetComponent<EnemyNetId>();
            if (enemy == null) return;
            if (!NetManager.IsHost)
            {
                NoteShown(enemy.Id | OnPartner, __instance, givenAtkInfo);
                return;
            }
            var look = LookOf(__instance, givenAtkInfo);
            look.Partner = isPartner;
            look.Enemy = (ushort)enemy.Id;
            // Its armor can fall in this very frame: a super summoner that was struck down just before its last minion flashed on
            // guests' screens only (last-shots 2026-12-28_02-55-11, 498.5 s).
            look.Armored = !__instance.flashRedOnHit;
            var stands = PlaceOf(__instance);
            look.X = HitLook.Told(stands.x);
            look.Y = HitLook.Told(stands.y);
            look.Burst = BlowBursts.Take(__instance);
            HitNumbers.Add(look);
        }

        internal static HitLook LookOf(Health health, AttackInfo givenAtkInfo)
        {
            bool guarded = Guarded(health), shielded = Shielded(health);
            Vector2 from = givenAtkInfo.attackerPosition - (Vector2)PlaceOf(health);
            return new HitLook
            {
                // The game takes the blow from the shield after this, but not one that was guarded.
                Element = shielded ? (byte)(!guarded && health.CurrentShieldValue > givenAtkInfo.damage ? 1 : 0) : (byte)givenAtkInfo.subElementType,
                Critical = givenAtkInfo.isCritical, Guarded = guarded,
                Shielded = shielded, FromStatus = givenAtkInfo.isStatusEffect, From = HitLook.DirectionOf(from.x, from.y),
                Spark = guarded || !health.showHitSpark ? SparkSize.None : HitLook.SparkOf(givenAtkInfo.damage)
            };
        }

        /// <summary>Guest: its own copy of an attack or of a status effect has just hit this one.</summary>
        internal static void HitHere(EnemyNetId puppet, AttackInfo hit) => NoteShown(puppet.Id, puppet.Entity.health, hit);

        internal const int OnPartner = 0x10000; // beside the ids, which have two bytes

        private static void NoteShown(int whom, Health health, AttackInfo hit)
        {
            _shown.AddOnEnemy(whom, hit.showDamageEffect, hit.isStatusEffect, Time.unscaledTime, health.flashRedOnHit,
                Guarded(health) || Shielded(health) ? ShownHits.AnyElement : (int)hit.subElementType);
        }

        internal static int ElementOf(HitLook look) => IsPlain(look) ? look.Element : ShownHits.AnyElement;

        /// <summary>Guest: the host's news of a hit.</summary>
        internal static void Receive(HitLook look)
        {
            // The blow that killed: the news of the death can be here first (last-shots 2026-12-27_18-41-19, 31.9 s, no spark).
            var entity = EnemyStateSync.EntityOrFallen(look.Enemy);
            var puppet = entity != null ? entity.GetComponent<EnemyNetId>() : null;
            bool stands = puppet != null && puppet.gameObject.activeInHierarchy && EnemyStateSync.ArrivalOf(entity!) != Arrival.ToCome;
            var waiting = new Waiting { Look = look, Puppet = puppet, Since = Time.unscaledTime, HeardAt = Time.time, At = stands ? PlaceOf(entity!.health) : (Vector3?)null };
            if (puppet != null || EnemyStateSync.FellJustNow(look.Enemy, out _)) _waiting.Add(waiting, Time.unscaledTime);
        }

        private static void Tick()
        {
            if (_waiting.Count > 0) _waiting.Show(Time.unscaledTime, IsDone);
        }

        // Shown here, by its own copy of the attack or now, or there is nobody to show it on.
        private static bool IsDone(Waiting next)
        {
            float now = Time.unscaledTime;
            if (next.Puppet != null && EnemyStateSync.ArrivalOf(next.Puppet.Entity) == Arrival.ToCome) return false;
            var health = next.Puppet != null && next.Puppet.Entity != null && next.Puppet.gameObject.activeInHierarchy ? next.Puppet.Entity.health : null;
            if (next.Look.Partner)
            {
                if (health == null) return true;
                health = PartnerOf(next.Puppet!.Entity!);
                // Not made yet: it waits for her as long as its number does.
                if (health == null) return HitNumber.ArrivalOver(Arrival.Here, true, false) != Arrival.ToCome || now - next.Since > HitNumber.SeenSec;
            }
            if (health == null)
            {
                // A seeker's object goes as it dies. The blow that killed it still has its spark and its sound; there is no body to flash.
                if (!EnemyStateSync.FellJustNow(next.Look.Enemy, out var place)) return true;
                BlowBursts.ToldOfGone(next.Look.Partner ? next.Look.Enemy | OnPartner : next.Look.Enemy, next.Look.Burst, WhereShown(next, place));
                if (_shown.TakeOnEnemy(next.Look.Enemy, next.Look.FromStatus, now, out _, ElementOf(next.Look)))
                {
                    if (next.Look.Critical) PlayCritical(place);
                    if (next.Look.ShieldHolds) PlayShield();
                    return true;
                }
                ShownForHost++;
#if DEBUG
                OverNobody++;
#endif
                Show(WhereShown(next, place), next.Look);
                return true;
            }
            if (_shown.TakeOnEnemy(next.Look.Partner ? next.Look.Enemy | OnPartner : next.Look.Enemy, next.Look.FromStatus, now, out bool flashed, out bool otherwise,
                ElementOf(next.Look)))
            {
                BlowBursts.Told(health, next.Look.Burst, next.Since, WhereShown(next, PlaceOf(health))); // it can have been another fire's blow that was seen here
                if (otherwise)
                {
                    Show(WhereShown(next, PlaceOf(health)), next.Look, sparks: false); // it had its spark
                    if (!next.Look.Armored && IsPlain(next.Look)) Flash(health);
                    return true;
                }
                // Left out then (HitEffects). Not simply where the body is by now: the word can have waited for another blow, and the boss had jumped on by 2.3 units
                // (playthrough-rush 2026-12-29_20-21-10, 393.0 s).
                if (next.Look.Critical) PlayCritical(WhereShown(next, PlaceOf(health)));
                if (next.Look.ShieldHolds) PlayShield();
                // Its armor was off on the host already and on here still (EnemyArmor).
                if (!flashed && !next.Look.Armored && IsPlain(next.Look)) Flash(health);
                return true;
            }
            // A dead one is hit by nothing here any more.
            if (!next.Puppet!.HostDead && OwnActionPrediction.Played.Waited(next.Since, now) < WaitSec) return false;
            ShownForHost++;
            LateBlows.ShownByWord(next.Look.Partner ? next.Look.Enemy | OnPartner : next.Look.Enemy, false, next.Look, next.HeardAt);
            Show(WhereShown(next, PlaceOf(health)), next.Look);
            BlowBursts.Told(health, next.Look.Burst, next.Since, WhereShown(next, PlaceOf(health)));
            if (IsPlain(next.Look) && !next.Look.Armored) Flash(health);
            return true;
        }

        // Where the host's stood. Not simply where the body is by now: while the look waited for this screen's own blow, a water minion had gone on 1.9 units
        // (spells-water 2026-12-29_03-48-13, 244.4 s). Nor where it was as the news came: a mage that the host's blow met right after its teleport had not
        // made that here yet, and its spark was 3 units off (last-shots 2026-12-29_04-27-19, 205.4 s).
        private static Vector3 WhereShown(Waiting next, Vector3 now)
        {
            var hosts = new Vector2(next.Look.X, next.Look.Y) / HitLook.PerUnit;
            switch (HitLook.WhereShown(next.At is Vector3 then ? Vector2.Distance(then, hosts) : -1f, Vector2.Distance(now, hosts)))
            {
                case HitLook.Spot.AsTheNewsCame: return next.At!.Value;
                case HitLook.Spot.Now: return now;
                default: return new Vector3(hosts.x, hosts.y, now.z);
            }
        }

        private static readonly AccessTools.FieldRef<LightningBoss, LightningGirl> Girl = AccessTools.FieldRefAccess<LightningBoss, LightningGirl>("lightningGirl");

        /// <summary>The boss whose partner this is, if it is one and he has an id.</summary>
        internal static EnemyNetId? BossOf(Health health)
        {
            var boss = health is HealthProxy proxy ? proxy.parentHealth : null;
            var its = boss != null ? boss.GetComponent<EnemyNetId>() : null;
            return its != null ? its : null;
        }

        // Not through the property, which makes one.
        internal static Health? PartnerOf(Entity boss) =>
#if DEBUG
            PartnerToCome ? null :
#endif
            boss is LightningBoss its && Girl(its) != null && Girl(its).gameObject.activeInHierarchy ? Girl(its).health : null;

        /// <summary>Where what a hit shows belongs.</summary>
        internal static Vector3 PlaceOf(Health health)
        {
            var entity = health.GetComponent<Entity>();
            return health.useHurtBoxTransform && entity != null && entity.hurtBoxTransform != null ? entity.hurtBoxTransform.position : health.transform.position;
        }

        /// <summary>Guest: the host's hit was a critical one, and this screen has shown it already.</summary>
        internal static void PlayCritical(Health health) => PlayCritical(PlaceOf(health));

        internal static void PlayCritical(Vector3 at) => SoundManager.PlayWithDistAndSPR(HitEffects.CriticalSound, at, 1f);

        // Loud from everywhere, as in the game. Its copy here never gets that far: what is left of a shield comes from the host.
        private static void PlayShield() => SoundManager.PlayAudio("FullShield", 1f, false, -1f, -1f);

        // As Health.TakeDamage does it.
        internal static void Show(Health health, HitLook look, bool flashes)
        {
            Show(PlaceOf(health), look);
            if (IsPlain(look) && flashes) Flash(health);
        }

        // All but the flash.
        internal static void Show(Vector3 at, HitLook look, bool sparks = true)
        {
            float angle = (float)HitLook.AngleOf(look.From);
            var towards = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle));
            bool plain = IsPlain(look);
            var element = (ElementType)look.Element;
            SoundManager.PlayWithDistAndSPR(look.Guarded ? "ImpactGuard" : look.Shielded ? "ImpactShield" : SoundOf(element), at, 1f);
            if (look.Critical) PlayCritical(at);
            if (look.ShieldHolds) PlayShield();
            if (plain && element == ElementType.Water)
                PoolManager.GetPoolItem<WaterHitEffect>().EmitSingle(1, at, null, Globals.GetRotationVector(towards), 0f, null);
            if (plain && element == ElementType.Lightning && !look.FromStatus)
                PoolManager.GetPoolItem<ParticleEffect>("LightningHitEffect").Emit(3, at, null, null, 0f, null);
            if (sparks && look.Spark != SparkSize.None)
                PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle(
                    look.Spark == SparkSize.Large ? HitSparkType.Large : look.Spark == SparkSize.Medium ? HitSparkType.Medium : HitSparkType.Small,
                    at + towards, at, null, null, 0f);
        }

        private static bool IsPlain(HitLook look) => !look.Guarded && !look.Shielded;

        internal static void Flash(Health health) => health.StartCoroutine((IEnumerator)FlashRed.Invoke(health, null));

        private static string SoundOf(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire: return "ImpactFire";
                case ElementType.Water: return "ImpactWater";
                case ElementType.Air: return "ImpactAir";
                case ElementType.Lightning: return "ImpactLightning";
                case ElementType.Earth: return "ImpactEarth";
                case ElementType.Chaos: return "ImpactChaos";
                case ElementType.Ice: return "ImpactIce";
                case ElementType.Poison: return "ImpactPoison";
                default: return "ImpactPhysicalLight";
            }
        }
    }
}
