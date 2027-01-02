using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An enemy whose stun is over shows it over its head, with a sound. The game does that as the stun goes over into another
    // state. A guest hears of states 20 times a second: a coffin that was up for 16 ms before it died went from its stun to its
    // death there and showed nothing, and so does one that is hit or frozen again at once. So the host says each time that it
    // shows, and the copies here show it then and never by themselves.
    // Only the small bosses, the last boss, pinatas and wizards have that sign: the game leaves it out for ordinary enemies
    // (HurtState.useStunRecoveryFX), and none of those that have it can be frozen.
    // Ice that breaks is the same: an enemy that the next blow of a spell hits out of its ice within 50 ms was never frozen
    // on a guest's screen, and no ice broke there (spells-water and spells-chaos, 2026-12-27).
    [ModFeature]
    internal static class EnemyRecovers
    {
        private const string Emote = "StunRecoverEmote", Sound = "StunRecover", Solidify = "IceSolidify";

        // Over whom the stars are, or were last: the game's pool keeps the few there are and uses them again.
        private static readonly Dictionary<StunEffect, Entity> _over = new Dictionary<StunEffect, Entity>();
        private static readonly Dictionary<StunEffect, Vector3> _above = new Dictionary<StunEffect, Vector3>(); // how far over it

        private static readonly Dictionary<StunEffect, float> _upSince = new Dictionary<StunEffect, float>(); // guest: their time is up

        private static readonly AccessTools.FieldRef<Entity.FrozenState, FrozenOverlay> OwnIce =
            AccessTools.FieldRefAccess<Entity.FrozenState, FrozenOverlay>("currentFO");
        private static bool _breaks; // guest: the host's ice breaks, here too

        private struct ShortIce { public FrozenOverlay Ice; public Entity Around; public float Until; public int Frame; }
        private static readonly List<ShortIce> _short = new List<ShortIce>(); // guest: ice that the host's had for a moment only, and the copy not at all

#if DEBUG
        /// <summary>For the test: the word that ice broke is read so much later (seconds), as after a standstill of the game.</summary>
        internal static float IceWordLate = 0f;
        /// <summary>For the test: so many of them were read when the copy was past the state after the ice.</summary>
        internal static int IceWordsPast;
        private static readonly List<KeyValuePair<float, StunRecover>> _lateWords = new List<KeyValuePair<float, StunRecover>>();
#endif

        /// <summary>Guest: the ice that is being made here only breaks, in the same frame.</summary>
        internal static bool OnlyBreaking => _breaks;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.StunRecover, (from, data) =>
            {
                var news = StunRecoverWire.Read(data);
#if DEBUG
                if (news.Ice && IceWordLate > 0f)
                {
                    _lateWords.Add(new KeyValuePair<float, StunRecover>(Time.time + IceWordLate, news));
                    return;
                }
#endif
                Show(news);
            });
            Pump.Add(653, "short ice", ShortIceBreaks); // the news is delivered at 650
        }

        private static void Patch(Harmony h)
        {
            // The stars are of a pool and live on; whom they were over does not, and versus makes its wizards anew for each round. 56 MB after ten minutes
            // (soak-versus-4p 2026-12-30_08-25-10). One that is gone is no answer for any of the methods below.
            GoneThings.Sweep(_over, (stars, entity) => stars == null || entity == null);
            GoneThings.Sweep(_above, (stars, _) => stars == null);
            GoneThings.Sweep(_upSince, (stars, _) => stars == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(StunEffect), "Play"), prefix: new HarmonyMethod(typeof(EnemyRecovers), nameof(MayAppear)), postfix: new HarmonyMethod(typeof(EnemyRecovers), nameof(StarsAppear)));
            h.Patch(AccessTools.DeclaredMethod(typeof(StunEffect), "Update"), prefix: new HarmonyMethod(typeof(EnemyRecovers), nameof(TimeIsUp)));
            h.Patch(AccessTools.DeclaredMethod(typeof(StunEffect), "Stop"), prefix: new HarmonyMethod(typeof(EnemyRecovers), nameof(StarsGo)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FrozenOverlay), "Freeze"), postfix: new HarmonyMethod(typeof(EnemyRecovers), nameof(IceComes)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FrozenOverlay), "LetItGo"), prefix: new HarmonyMethod(typeof(EnemyRecovers), nameof(IceGoes)));
        }

        private static void OnSceneLoaded(string scene) => Forget(); // the stars go with the level
        private static void OnSessionEnd() => Forget();

        private static void Forget()
        {
            _over.Clear();
            _above.Clear();
            WithoutStars = null;
            _upSince.Clear();
            _short.Clear();
#if DEBUG
            _lateWords.Clear();
            IceWordLate = 0f;
            IceWordsPast = 0;
#endif
        }

        // False: they stay a moment longer. The host's word about the next blow, or the end of the stun, takes them away sooner.
        private static bool TimeIsUp(StunEffect __instance, bool ___playing, int ___stopwatchID)
        {
            if (!___playing || !NetManager.IsConnected) return true;
            if (ChaosStopwatch.GetRemainingTime(___stopwatchID) > 0f)
            {
                _upSince.Remove(__instance);
                return true;
            }
            if (!_over.TryGetValue(__instance, out var entity) || entity == null) return true;
            var stun = entity.fsm?.currentState as Entity.HurtState;
            if (StunShows.GoWithTheStun(entity is Player, stun != null, stun != null && ReferenceEquals(EnemyStateSync.StarsOf(stun), __instance))) return false; // OnExit takes them away
            if (NetManager.IsHost) return true;
            if (BossStars.Stay(entity, __instance)) return false;
            if (!EnemyStateSync.StunIsTheHosts(entity, __instance)) return true;
            if (!_upSince.TryGetValue(__instance, out float since)) _upSince[__instance] = since = Time.time;
            if (StunShows.StayFor(Time.time - since)) return false;
            _upSince.Remove(__instance);
            return true;
        }

        /// <summary>Guest: the enemy that begins a stun of which the host says that it has no stars.</summary>
        internal static Entity? WithoutStars;

        // The game gives stars that have gone out only a new time and shows nothing, and so it was on the host. The copy had forgotten them, so the game took new ones
        // for a long stun, and they were stopped in the same frame, with their sound (moments-random 2026-12-29_16-41-53, 41.3 s, both guests, two blows).
        private static bool MayAppear(Transform __1) => WithoutStars == null || __1 != WithoutStars.transform;

        private static void StarsAppear(StunEffect __instance, Transform __1, Vector3 __2, bool __runOriginal)
        {
            if (!__runOriginal) return;
            _above[__instance] = __2;
            _upSince.Remove(__instance);
            var entity = __1 != null ? __1.GetComponent<Entity>() : null;
            if (entity != null) _over[__instance] = entity;
            else _over.Remove(__instance);
        }

        // A stun that lasts longer than its stars takes them away twice, first without showing anything.
        private static void StarsGo(StunEffect __instance, ref bool __0)
        {
            if (!__0 || !NetManager.SessionActive || !_over.TryGetValue(__instance, out var entity) || entity == null || entity.fsm == null) return;
            // Blows can keep a body stunned after its stars are over. They stay where they went out then, and the end of the stun was shown there, up to 4 units
            // behind the body; each screen's stars go out in a frame of its own (versus-match-lightning 2026-12-28_18-56-13, 61.9 s). So: over the body.
            var at = __instance.transform.position = entity.transform.position + _above[__instance];
            __0 = Shows(entity, new StunRecover { X = at.x, Y = at.y });
        }

        private static void IceComes(Transform __0)
        {
            if (_breaks || !NetManager.SessionActive || __0 == null) return;
            var netId = __0.GetComponent<EnemyNetId>();
            if (netId == null) return;
            netId.HadIce = true;
            netId.IceSince = Time.time;
            netId.IceFrame = Time.frameCount;
        }

        // __0: it is frozen again at once, and nothing breaks. The game also breaks nothing where nobody is frozen.
        private static void IceGoes(ref bool __0, Transform ___targetTrans)
        {
            if (__0 || _breaks || !NetManager.SessionActive || ___targetTrans == null) return;
            var entity = ___targetTrans.GetComponent<Entity>();
            if (entity != null && entity.fsm != null) __0 = !Shows(entity, new StunRecover { Ice = true });
        }

        // Whether this screen shows it by itself. The host tells the others.
        private static bool Shows(Entity entity, StunRecover news)
        {
            var netId = EnemyStateSync.IdOf(entity.fsm);
            var step = StunRecover.WhenOver(true, netId != null, NetManager.IsHost);
            if ((step & StunRecover.Step.Tells) != 0)
            {
                news.Enemy = (ushort)netId!.Id;
                if (news.Ice)
                {
                    news.State = netId.StateSeq;
                    news.StoodMs = StunRecover.Stood(Time.time - netId.IceSince, netId.IceFrame == Time.frameCount);
                }
                NetManager.SendMsg(MsgType.StunRecover, StunRecoverWire.Write(news));
            }
            return (step & StunRecover.Step.Shows) != 0;
        }

        // Guest. Not if this level has no such enemy: the news of the level before, or somebody who joined after its death.
        private static void Show(StunRecover news)
        {
            var enemy = EnemyStateSync.EntityOrFallen(news.Enemy);
            if (enemy == null) return;
            if (news.Ice)
            {
                // The copy's own ice, if it is in some: it goes at once. It may never have been frozen, or be in the next ice already.
                var netId = enemy.GetComponent<EnemyNetId>();
                var frozen = enemy.fsm?.currentState as Entity.FrozenState;
                bool isNext = netId != null && StunRecover.IsInTheNextIce(news.State, netId.AppliedSeq, frozen != null);
                if (isNext) frozen = null;
#if DEBUG
                if (netId != null && StunRecover.IsTheIceBefore(news.State, netId.AppliedSeq)) IceWordsPast++;
#endif
                float stands = StunRecover.StandsFor(news.StoodMs, frozen != null || netId == null || netId.HadIce, isNext);
                if (netId != null && !isNext) netId.HadIce = false;
                if (stands > 0f)
                {
                    StandInIce(enemy, stands);
                    return;
                }
                var ice = frozen != null ? OwnIce(frozen) : null;
                if (ice == null) ice = PoolManager.GetPoolItem<FrozenOverlay>();
                else OwnIce(frozen!) = null!;
                Break(ice, enemy);
                return;
            }
            var at = new Vector3(news.X, news.Y, enemy.transform.position.z);
            // As StunEffect.Stop.
            SoundManager.PlayAudioWithDistance(Sound, (Vector2)at, null, 24f, -1f, 1f, false);
            PoolManager.GetPoolItem<ParticleEffect>(Emote).Emit(1, at, null, null, 0f, null, null);
        }

        private static void Break(FrozenOverlay ice, Entity enemy)
        {
            _breaks = true;
            try
            {
                ice.Freeze(enemy.transform);
                ice.LetItGo(false);
            }
            finally { _breaks = false; }
        }

        // Guest: only the look and the sound of it, as Entity.FrozenState.OnEnter. The copy is in the state that the host's is in by now.
        private static void StandInIce(Entity enemy, float sec)
        {
            var netId = enemy.GetComponent<EnemyNetId>();
            var ice = PoolManager.GetPoolItem<FrozenOverlay>();
            ice.Freeze(enemy.transform);
            if (netId != null) netId.HadIce = false; // this one is no state of the copy
            SoundManager.PlayAudioWithDistance(Solidify, (Vector2)enemy.transform.position, null, 24f, -1f, 1f, false);
            _short.Add(new ShortIce { Ice = ice, Around = enemy, Until = Time.time + sec, Frame = Time.frameCount });
            ThrottledLog.Info("short-ice", $"[EnemySync] {enemy.name} was frozen for {sec * 1000f:F0} ms on the host and never here: it is shown now", burst: 5);
        }

        private static void ShortIceBreaks()
        {
#if DEBUG
            while (_lateWords.Count > 0 && Time.time >= _lateWords[0].Key)
            {
                var news = _lateWords[0].Value;
                _lateWords.RemoveAt(0);
                Show(news);
            }
#endif
            for (int i = _short.Count - 1; i >= 0; i--)
            {
                var one = _short[i];
                if (one.Ice != null && one.Around != null && (Time.time < one.Until || Time.frameCount == one.Frame)) continue;
                _short.RemoveAt(i);
                if (one.Ice == null) continue;
                if (one.Around != null) Break(one.Ice, one.Around);
                else one.Ice.LetItGo(true); // whoever it was around is gone: the game shows nothing then either
            }
        }
    }
}
