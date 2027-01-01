using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A lightning, water or fire minion strikes from where its body stands, the first two after a wind-up. The body is not held then: the ice lance of a frost lancer carried two
    // lightning minions 3.6 units along as they wound up, and they struck from there. A guest's copy winds up by its own clock and follows the host's body a little later, so it
    // struck from up to 5 units beside, and its lightning stands there for half a second (moments-random 2026-12-29_16-50-47, 194.3 s, and 16-41-53, 196.1 s).
    // So the host says from where each strike went and which way, and lightning also to where. The way matters by itself: a guest reckoned it from where its copy stood as the attack began, and a water
    // minion's shots flew 3 to 6 degrees beside in many runs (spells-water 2026-12-29_12-16-41, 126.6 s). A copy that is ahead of the word waits a moment for it: the beams of a water
    // minion began 13 ms after the host's and 3 units beside (helpers-4 2026-12-29_18-16-13, 87.3 s). After that wait it strikes, and what it made is put right with the word.
    // While it strikes it stands where the host's stood: splash and sound go by its body.
    // So does a wind minion as its spin begins: it dashes off then, and after a picture of 0.6 s on the host the guest heard of the attack together with the place where the dash
    // had ended. Dust and sound of the spin came from there, 5 units beside (relic-kinds-2 2026-12-29_20-52-19, 142.6 s). It makes nothing that could be put right later.
    // That a minion is thrown back by its own strike is OwnKicks. The laser of a chaos minion has its place from the beginning. A wizard's and a summoner's minions alike.
    [ModFeature]
    internal static class MinionStrikes
    {
        private const float WordSec = 1f, StrikeSec = 2f; // nothing of a strike lasts longer
        private const float Beside = 0.6f; // from where it was let go: what a minion shoots starts there

        // Guest: a strike that waits for its word.
        private struct Wait
        {
            public int Id;
            public byte State;
            public float Since;
        }

        private sealed class Strike
        {
            public int Id;
            public byte State;
            public float At;
            public Vector2 From, Way; // Way: zero for lightning
            public readonly List<Component> Made = new List<Component>();
        }

        private static readonly EarlyNews<ShotPlace> _early = new EarlyNews<ShotPlace>(WordSec);
        private static readonly List<Strike> _struck = new List<Strike>(); // guest: those that no word was here for
        private static readonly List<Wait> _waiting = new List<Wait>();
        private static ShotPlace? _word; // guest: of the strike that is made right now
        private static readonly AccessTools.FieldRef<WaterMinion.WaterMinionAttackState, int> WaterWindsUp = AccessTools.FieldRefAccess<WaterMinion.WaterMinionAttackState, int>("delayStopwatchID");
        private static readonly AccessTools.FieldRef<LightningMinion.LightningMinionAttackState, int> BoltWindsUp = AccessTools.FieldRefAccess<LightningMinion.LightningMinionAttackState, int>("delayStopwatchID");

        private static void Init(BepInEx.Configuration.ConfigFile cfg) { }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(MinionStrikes), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(LightningMinion.LightningMinionAttackState), "FireLightningStream"), prefix: Own(nameof(BoltGoes)), postfix: Own(nameof(BoltIsMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WaterMinion.WaterMinionAttackState), "ShootProjectiles"), prefix: Own(nameof(WaterGoes)), postfix: Own(nameof(WaterIsMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FireMinion.FireMinionAttackState), "FireProjectile"), prefix: Own(nameof(FireGoes)), postfix: Own(nameof(FireIsMade)));
            var stepsBack = Own(nameof(StepsBack));
            h.Patch(AccessTools.DeclaredMethod(typeof(LightningMinion.LightningMinionAttackState), "Update"), prefix: Own(nameof(BoltMayGo)), finalizer: stepsBack);
            h.Patch(AccessTools.DeclaredMethod(typeof(WaterMinion.WaterMinionAttackState), "Update"), prefix: Own(nameof(WaterMayGo)), finalizer: stepsBack);
            h.Patch(AccessTools.DeclaredMethod(typeof(FireMinion.FireMinionAttackState), "Update"), prefix: Own(nameof(FireMayGo)), finalizer: stepsBack);
            h.Patch(AccessTools.DeclaredMethod(typeof(WindMinion.WindMinionAttackState), "FixedUpdate"), prefix: Own(nameof(WindMayGo)), finalizer: stepsBack);
        }

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone() => _struck.RemoveAll(one => Time.time - one.At > StrikeSec);

        private static void OnSessionEnd()
        {
            _early.Clear();
            _struck.Clear();
            _waiting.Clear();
            _word = null;
        }

        /// <summary>It lets its strike off in this update.</summary>
        internal static bool IsDue(LightningMinion.LightningMinionAttackState attack, LightningMinion minion) => OwnKicks.NextOf(minion) != OwnKicks.Nothing && ChaosStopwatch.Check(BoltWindsUp(attack));
        internal static bool IsDue(WaterMinion.WaterMinionAttackState attack, WaterMinion minion) => OwnKicks.NextOf(minion) != OwnKicks.Nothing && ChaosStopwatch.Check(WaterWindsUp(attack));

        // False: not yet. The game asks again in the next frame.
        private static bool BoltMayGo(LightningMinion.LightningMinionAttackState __instance, LightningMinion ___parent, out Vector3? __state) =>
            MayGo(___parent, ___parent.coreTrans, IsDue(__instance, ___parent), out __state);

        private static bool WaterMayGo(WaterMinion.WaterMinionAttackState __instance, WaterMinion ___parent, out Vector3? __state) =>
            MayGo(___parent, ___parent.hurtBoxTransform, IsDue(__instance, ___parent), out __state);

        private static bool FireMayGo(FireMinion ___parent, bool ___attackCompleted, out Vector3? __state) =>
            MayGo(___parent, ___parent.hurtBoxTransform, !___attackCompleted, out __state);

#if DEBUG
        /// <summary>For the test: this guest strikes without the word, as if it had waited for it in vain.</summary>
        internal static bool WaitedInVain;

        /// <summary>For the test: true if it keeps this word for later.</summary>
        internal static Func<ShotPlace, bool>? HeldBack;
#endif

        private static bool WindMayGo(WindMinion ___parent, bool ___windupComplete, int ___windupStopwatchID, out Vector3? __state)
        {
            bool spinsNow = !___windupComplete && ChaosStopwatch.Check(___windupStopwatchID);
            if (spinsNow && NetManager.SessionActive && NetManager.IsHost && EnemyStateSync.StateNumber(___parent.fsm, out int id, out byte state) && id >= 0)
            {
                Vector2 at = ___parent.transform.position, way = ___parent.movement.moveVector;
                NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
                    { What = ShotEvent.MinionStrikes, By = ShotPlace.Boss, Enemy = (ushort)id, State = state, X = at.x, Y = at.y, DirX = way.x, DirY = way.y }));
            }
            return MayGo(___parent, ___parent.transform, spinsNow, out __state);
        }

        private static bool MayGo(BasicMinion minion, Transform from, bool strikesNow, out Vector3? stood)
        {
            stood = null;
            if (!strikesNow || !NetManager.SessionActive || NetManager.IsHost || !EnemyStateSync.StateNumber(minion.fsm, out int id, out byte state) || id < 0) return true;
            if (_waiting.Count > 0) _waiting.RemoveAll(one => HostsWord.Waited(one.Since) > StrikeSec); // of one that never struck
            int at = _waiting.FindIndex(one => one.Id == id);
            if (!_early.TryTake(Time.time, news => news.IsStrikeOf(id, state), out var word))
            {
                bool isNew = at < 0 || _waiting[at].State != state;
                float since = isNew ? Time.time : _waiting[at].Since;
                if (isNew)
                {
                    if (at >= 0) _waiting.RemoveAt(at);
                    _waiting.Add(new Wait { Id = id, State = state, Since = since });
                }
#if DEBUG
                if (WaitedInVain) return true;
#endif
                return HostsWord.Waited(since) >= SharedRun.Patience(NetManager.LastRttMs);
            }
            if (at >= 0) _waiting.RemoveAt(at);
            _word = word;
            stood = minion.transform.position;
            minion.transform.position += new Vector3(word.X - from.position.x, word.Y - from.position.y, 0f);
            return true;
        }

        /// <summary>Guest: this one is ready and waits for the host's word. Its clock has run out, so no beat of its attack is missing any more, but its strike is.</summary>
        internal static bool Awaits(Entity minion) => _waiting.Count > 0 && EnemyStateSync.StateNumber(minion.fsm, out int id, out byte state)
            && _waiting.Exists(one => one.Id == id && one.State == state);

        // The body itself follows the host's by the stream.
        private static void StepsBack(BasicMinion ___parent, Vector3? __state)
        {
            _word = null;
            if (__state is Vector3 stood && ___parent != null) ___parent.transform.position = stood;
        }

        private static void BoltGoes(LightningMinion ___parent, ref Vector2 __0, ref Vector2 __1, out Strike? __state) => __state = Goes(___parent, ref __0, ref __1, true);

        private static void WaterGoes(WaterMinion ___parent, ref Vector2 __0, ref Vector2 __1, out Strike? __state) => __state = Goes(___parent, ref __0, ref __1, false);

        private static void FireGoes(FireMinion ___parent, ref Vector2 __0, ref Vector2 __1, out Strike? __state) => __state = Goes(___parent, ref __0, ref __1, false);

        // Host: tells it. Guest: takes the host's places, or gives back what is to be put right later.
        // to: a place for lightning, for the others the way.
        private static Strike? Goes(BasicMinion minion, ref Vector2 from, ref Vector2 to, bool isBolt)
        {
            if (!NetManager.SessionActive || !EnemyStateSync.StateNumber(minion.fsm, out int id, out byte state) || id < 0) return null;
            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
                    { What = ShotEvent.MinionStrikes, By = ShotPlace.Boss, Enemy = (ushort)id, State = state, X = from.x, Y = from.y, DirX = to.x, DirY = to.y }));
                return null;
            }
            if (!(_word is ShotPlace word)) return new Strike { Id = id, State = state, At = Time.time, From = from, Way = isBolt ? Vector2.zero : to };
            from = new Vector2(word.X, word.Y);
            var told = new Vector2(word.DirX, word.DirY);
            if (isBolt || told != Vector2.zero) to = told;
            return null;
        }

        private static void BoltIsMade(LightningStream ___currentLS, Strike? __state)
        {
            if (__state != null) Keep(__state, ___currentLS);
        }

        private static void FireIsMade(Projectile ___currentProj, Strike? __state)
        {
            if (__state != null) Keep(__state, ___currentProj);
        }

        // It keeps only the last one of the volley. They lie beside the minion, and that of a wizard has no parent: looked for under that, its beams were never put right.
        private static void WaterIsMade(WaterMinion ___parent, Strike? __state)
        {
            if (__state == null) return;
            foreach (var shot in UnityEngine.Object.FindObjectsOfType<WaterMinionProjectile>())
                if (shot.parentObject == ___parent.gameObject && Vector2.Distance(shot.transform.position, __state.From) < Beside) __state.Made.Add(shot);
            Keep(__state, null);
        }

        private static void Keep(Strike strike, Component? made)
        {
            if (made != null) strike.Made.Add(made);
            _struck.RemoveAll(one => Time.time - one.At > StrikeSec);
            _struck.Add(strike);
        }

        /// <summary>Guest: the host's word.</summary>
        internal static void Hear(ShotPlace news)
        {
#if DEBUG
            if (HeldBack != null && HeldBack(news)) return;
#endif
            int at = _struck.FindIndex(one => news.IsStrikeOf(one.Id, one.State));
            if (at < 0)
            {
                _early.Add(news, Time.time);
                return;
            }
            var strike = _struck[at];
            _struck.RemoveAt(at);
            Vector2 by = new Vector2(news.X, news.Y) - strike.From;
            foreach (var made in strike.Made)
            {
                if (made == null || !made.gameObject.activeInHierarchy) continue;
                if (made is Projectile shot)
                {
                    PutRight(shot, strike, news);
                    continue;
                }
                BodyMoves.By(made.transform, made.GetComponent<Rigidbody2D>(), by);
                if (made is LightningStream bolt) bolt.targetLocation = new Vector2(news.DirX, news.DirY); // it asks for both ends at each of its blows
            }
        }

        // It flies on as if it had been let go where and which way the host's was. Before package MINIONAIM only its place was put right.
        private static void PutRight(Projectile shot, Strike strike, ShotPlace news)
        {
            Vector2 at = shot.transform.position, to = at, way = shot.moveVector;
            ShotPlaceWire.PutRight(news, strike.From.x, strike.From.y, strike.Way.x, strike.Way.y, ref to.x, ref to.y, ref way.x, ref way.y);
            BodyMoves.By(shot.transform, shot.rigidbody2D, to - at);
            if (way == Vector2.zero) return; // it has burst
            float turned = Mathf.Atan2(way.y, way.x) - Mathf.Atan2(shot.moveVector.y, shot.moveVector.x);
            shot.transform.Rotate(0f, 0f, turned * Mathf.Rad2Deg, Space.World);
            shot.moveVector = way;
            Diagnostics.TurnRecorder.TurnedByTheWord(shot);
            if (shot.attackBox != null) shot.attackBox.knockbackOverwriteVector = way;
        }
    }
}
