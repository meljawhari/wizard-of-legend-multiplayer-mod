using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Shots that burst as their flight ends. Nobody said where the host's ended when its time was up. As long as the copy's time was up too that is the same burst. But a copy that had
    // met somebody whom the host's flew past was over by then, and what the host's made 2 to 17 units further on was seen by no guest: the whole Flak Field (moments-random-versus
    // 2026-12-29_21-53-22, 78.0 s), the Hammer Throw's blow (moments-1 2026-12-30_00-21-38, 118.9 s), the fire of Blazing Combo, the splash of a Water Arc, a Fire Bounce, the shots of the
    // four shadows of Chaos Drop.
    // So the host tells it, and such a guest shows it there too. The burst that it has seen stays: nothing can take that back.
    // The Fire Bounce has one more fault: its attack hangs beside it and not below, so PropSync.TellEnd never found the shot, and no word said that it had met somebody. A guest's copy
    // that did not touch him flew on for up to 10 units (soak-versus-4p 2026-12-29_22-02-09, 635.7 s, on all three guests: the blow had killed him).
    // The others that do something at their end: coverage/ends.tsv.
    [ModFeature]
    internal static class FarBursts
    {
        private static readonly AccessTools.FieldRef<FireBounce, bool> FireGoesOn = AccessTools.FieldRefAccess<FireBounce, bool>("isEmpowered");
        private static readonly AccessTools.FieldRef<FlakFieldProjectile, bool> FlakUpgraded = AccessTools.FieldRefAccess<FlakFieldProjectile, bool>("isEmpowered");
        private static readonly AccessTools.FieldRef<WaterArcProjectile, bool> WaterUpgraded = AccessTools.FieldRefAccess<WaterArcProjectile, bool>("isEmpowered");
        private static readonly AccessTools.FieldRef<WaterArcProjectile, Vector2> WaterWay = AccessTools.FieldRefAccess<WaterArcProjectile, Vector2>("initMoveVector");
        private static readonly AccessTools.FieldRef<EarthHammer, int> HammerLevel = AccessTools.FieldRefAccess<EarthHammer, int>("burstAtkLevel");
        private static readonly AccessTools.FieldRef<BlazingComboProjectile, string> ComboCategory = AccessTools.FieldRefAccess<BlazingComboProjectile, string>("burstCategory");
        private static readonly AccessTools.FieldRef<BlazingComboProjectile, string> ComboId = AccessTools.FieldRefAccess<BlazingComboProjectile, string>("burstID");
        private static readonly AccessTools.FieldRef<BlazingComboProjectile, int> ComboLevel = AccessTools.FieldRefAccess<BlazingComboProjectile, int>("burstLevel");
        private static readonly AccessTools.FieldRef<BlazingComboProjectile, bool> ComboLast = AccessTools.FieldRefAccess<BlazingComboProjectile, bool>("isFinal");
        private static readonly AccessTools.FieldRef<WaterArcProjectile, bool> WaterIsOver = AccessTools.FieldRefAccess<WaterArcProjectile, bool>("markForDestroy");
        private const float FireAboveGround = 0.35f; // how high the ball of a Fire Bounce is as it lands
        private const float Hears = 24f;             // as in the game

        /// <summary>Each kind and the method that is its end. A Water Arc has one of its own, which its ResetProjectile calls once.</summary>
        internal static readonly KeyValuePair<Type, string>[] Kinds =
        {
            new KeyValuePair<Type, string>(typeof(FireBounce), "ResetProjectile"), new KeyValuePair<Type, string>(typeof(FlakFieldProjectile), "ResetProjectile"),
            new KeyValuePair<Type, string>(typeof(WaterArcProjectile), "MarkProjectileForDestroy"), new KeyValuePair<Type, string>(typeof(BlazingComboProjectile), "ResetProjectile"),
            new KeyValuePair<Type, string>(typeof(EarthHammer), "ResetProjectile"), new KeyValuePair<Type, string>(typeof(ChaosHado), "ResetProjectile"),
        };

        private static readonly FarEnds _ends = new FarEnds();
        private static readonly Dictionary<int, Action<Vector2>> _bursts = new Dictionary<int, Action<Vector2>>(); // of those that FarEnds remembers
        private static readonly List<int> _old = new List<int>();
        private static FireBounce? _touching;

#if DEBUG
        /// <summary>far-ends: each end on this screen (the shot, where, whether it met somebody), and each burst that was shown afterwards.</summary>
        internal static Action<Projectile, int, Vector2, bool>? Ended;
        internal static Action<int, Vector2>? Shown;
#endif

        private static void Patch(Harmony h)
        {
            foreach (var kind in Kinds) h.Patch(AccessTools.DeclaredMethod(kind.Key, kind.Value), prefix: new HarmonyMethod(typeof(FarBursts), nameof(Ends)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FireBounce), "OnTargetHit"), prefix: new HarmonyMethod(typeof(FarBursts), nameof(Touches)), finalizer: new HarmonyMethod(typeof(FarBursts), nameof(HasTouched)));
            GoneThings.Sweep(_bursts, (id, _) =>
            {
                _ends.Forget(Time.time);
                return !_ends.Remembers(id);
            });
        }

        private static void OnSceneLoaded(string scene) => Clear();

        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _ends.Clear();
            _bursts.Clear();
            _old.Clear();
            _touching = null;
        }

        /// <summary>A Water Arc stays for a moment after its burst.</summary>
        internal static bool HasBurst(Projectile shot) => shot is WaterArcProjectile water && WaterIsOver(water);

        // The upgraded one only leaves fire at whom it touches.
        private static void Touches(FireBounce __instance) => _touching = FireGoesOn(__instance) ? null : __instance;

        private static void HasTouched() => _touching = null;

        private static void Ends(Projectile __instance)
        {
            if (!NetManager.SessionActive) return;
            int id = AttackDice.SeedOf(__instance);
            if (id == 0) return;
            Vector2 at = __instance.transform.position;
            bool isTouching = ReferenceEquals(__instance, _touching), met = isTouching || __instance.flagForReset;
#if DEBUG
            Ended?.Invoke(__instance, id, at, met);
#endif
            if (NetManager.IsHost)
            {
                // At somebody: PropSync has told it, but for the Fire Bounce.
                if (isTouching) Tell(id, Rebound.Enemy, 0, at);
                else if (!met) Tell(id, Rebound.Nobody, Rebound.EndedHere, at);
                return;
            }
            float x = at.x, y = at.y;
            bool shows = _ends.Over(id, met, ref x, ref y, Time.time);
            if (shows) Show(id, BurstOf(__instance), new Vector2(x, y));
            else if (_ends.Remembers(id)) Keep(id, BurstOf(__instance));
        }

        private static void Tell(int id, byte whom, ushort what, Vector2 at) =>
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = id, Target = whom, EnemyId = what, X = at.x, Y = at.y }));

        /// <summary>Guest: the host's has ended there, at nobody.</summary>
        internal static void Hear(Rebound word)
        {
            if (_ends.Told(word.Flight, word.X, word.Y, Time.time) && _bursts.TryGetValue(word.Flight, out var burst)) Show(word.Flight, burst, new Vector2(word.X, word.Y));
            _bursts.Remove(word.Flight);
        }

        private static void Keep(int id, Action<Vector2> burst)
        {
            _old.Clear();
            foreach (int one in _bursts.Keys) if (!_ends.Remembers(one)) _old.Add(one);
            foreach (int one in _old) _bursts.Remove(one);
            _bursts[id] = burst;
        }

        private static void Show(int id, Action<Vector2> burst, Vector2 at)
        {
            ThrottledLog.Info("far-bursts", $"[Shots] a shot met somebody here whom the host's flew past: it bursts at ({at.x:F1}, {at.y:F1}) too", burst: 5);
#if DEBUG
            Shown?.Invoke(id, at);
#endif
            burst(at);
        }

        // What the end of this shot makes, as in the game. Noted while it is still there: the game destroys it.
        private static Action<Vector2> BurstOf(Projectile shot)
        {
            Vector2 way = shot.moveVector;
            switch (shot)
            {
                case FlakFieldProjectile flak:
                    var info = flak.attackBox.atkInfo;
                    bool upgraded = FlakUpgraded(flak);
                    int dice = AttackDice.SeedOfWhatItMakes(flak, "CreateFlakField"); // its blasts lie as the host's
                    return at =>
                    {
                        var field = Globals.ChaosInst<FlakField>(FlakField.Prefab, null, (Vector3)(at + 0.9f * Vector2.down + 0.35f * way), null);
                        field.attack.SetAttackInfo(info, -1);
                        AttackInfo.SetFloorTargets(field.attack.atkInfo.targetNames);
                        field.isEmpowered = upgraded;
                        if (dice != 0) AttackDice.Give(field, dice);
                    };
                case WaterArcProjectile water when WaterUpgraded(water):
                    var ice = water.attackBox.GetAtkInfoAtLevel(2);
                    Vector2 push = WaterWay(water);
                    return at =>
                    {
                        IceBurst.CreateBurst(at, ice, 1.5f).attack.knockbackOverwriteVector = push;
                        PoolManager.GetPoolItem<ParticleEffect>("SnowEmitter").Emit(8, (Vector3)at, ParticleEffectOverrides.Radius2p5, null, 0f, null, null);
                        PoolManager.GetPoolItem<ParticleEffect>("IcicleFloorBreakEffect").Emit(5, (Vector3)at, null, null, 0f, null, null);
                        Play("IceFormQuick", at, SoundManager.StandardPitchRange);
                    };
                case WaterArcProjectile _:
                    return at =>
                    {
                        PoolManager.GetPoolItem<ParticleEffect>("WaterExplosion").Emit(1, (Vector3)at, null, null, 0f, null, null);
                        Play("WaterExplode", at, SoundManager.StandardPitchRange);
                    };
                case BlazingComboProjectile combo:
                    string category = ComboCategory(combo), skill = ComboId(combo);
                    int level = ComboLevel(combo);
                    float size = ComboLast(combo) ? 2f : 1.25f;
                    return at =>
                    {
                        FlameBurst.CreateBurst(at, category, skill, level, size, true).attack.knockbackOverwriteVector = way;
                        SoundManager.PlayWithDistAndSPR("BlazingBlitzEnd", at, 1f);
                    };
                case EarthHammer hammer:
                    var blow = hammer.attackBox.GetAtkInfoAtLevel(HammerLevel(hammer));
                    return at =>
                    {
                        EarthBurst.CreateBurst(at + way, blow, 2.5f);
                        SoundManager.PlayAudioWithDistance("EarthExplosion", at, null, Hears, 0.35f, 1f, false);
                    };
                case ChaosHado _:
                    return at => ChaoticBurst.CreateBurst(at, string.Empty, string.Empty, 1, 1.25f);
                default: // a Fire Bounce, which has landed there
                    return at =>
                    {
                        FireExplosion.SpawnExplosion(at + FireAboveGround * Vector2.up, 1f, 1f, 0, 0);
                        PoolManager.GetPoolItem<ParticleEffect>("BurnMarkMedEmitter").Emit(1, (Vector3)at, ParticleEffectOverrides.StartLifeTimeOne, null, 0f, null, null);
                        Play("ImpactFire", at, 1f);
                        PoolManager.GetPoolItem<ParticleEffect>("SmokeEmitter").Emit(3, (Vector3)(at + Vector2.up), SmokeEmitter.SmokeSmallOverride, null, 0f, null, null);
                    };
            }
        }

        private static void Play(string sound, Vector2 at, float pitch) => SoundManager.PlayAudioWithDistance(sound, at, null, Hears, -1f, pitch, false);
    }
}
