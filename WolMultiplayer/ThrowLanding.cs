using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What is thrown and stops at whatever stands in its way: the anchors of a thunder archer and of Thunder Anchor, the bomb of Toxic Trap, the caltrops of an
    // exploding boulder. Each screen looked for itself whether the way was free. One of the archer's anchors fell at its feet on the host, and 3.3 units on on both guests: the
    // lightning between the two lay 57 degrees otherwise (playthrough-loop 2026-12-29_21-47-35, 872 s), and a player went out of the way of the wrong one.
    // So the host says where each comes down, and a guest's goes there: from the start if that is known, else it turns in flight, or is put there if it lies already.
    // What a flame lancer and a flame archer throw, the traps of Frost Block, the bait of a shark, the vortex bomb of Water Slam and the orbs of the lightning boss came later: the guard
    // of the tests found the first (ground-aims 2026-12-30_10-00-49), and tools/PatchCheck/Throwing.cs now asks for all that the game throws. GroundAims says at whom such an enemy throws,
    // this where the thing comes to lie: it comes later and has the last word.
    // It never waits, but for one thing. Told apart by the seed of its dice (AttackDice). Not here: earth axes (AxeLanding) and an earth rogue's caltrops (CaltropLanding), which have words of their own.
    // The partner of the lightning boss sets off each of his orbs by a clock of her own, half a second after the throw. An orb is let go after 0.275 s and flies for about as long as is
    // left: she comes now a frame before it lies there and now a frame after, so it burst up to 1.8 units beside the host's (attack-meets-4 2026-12-30_15-44-35, 235.5 s: the
    // host's at 80 % of its way; 18-23-28, 239.3 s: the guest's). So the host says where each went off, and a guest's flies on or lies there until that word is here.
    [ModFeature]
    internal static class ThrowLanding
    {
        private const float WordSec = 2f;
        private const int MostWords = 128; // an exploding boulder throws up to a ring of caltrops at once

        private sealed class Throw
        {
            public ThrownItem It = null!;
            public int Seed;
            public Vector2 Back; // of a shark's bait
#if DEBUG
            public float Since;
#endif
        }

        private static readonly List<Throw> _thrown = new List<Throw>(); // guest: those whose word is to come
        private static readonly EarlyNews<Rebound> _words = new EarlyNews<Rebound>(WordSec, MostWords); // guest
        private static readonly RecentWords<bool> _told = new RecentWords<bool>(); // guest: the seeds whose goal is the host's

        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> Goal = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, bool> StopsShort = AccessTools.FieldRefAccess<ThrownItem, bool>("useLineCastPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, float> Scatter = AccessTools.FieldRefAccess<ThrownItem, float>("randomOffset");
        private static readonly AccessTools.FieldRef<ThunderAnchor, Vector2> Back = AccessTools.FieldRefAccess<ThunderAnchor, Vector2>("positionOffset");
        private static readonly AccessTools.FieldRef<ThunderAnchor, LightningStream> Stream = AccessTools.FieldRefAccess<ThunderAnchor, LightningStream>("currentLS");

#if DEBUG
        /// <summary>Guest, for the throws-land scenario: something stands in the way of each here, after this share of it. 1: nothing.</summary>
        internal static float Lie = 1f;
        internal static int Corrected;
        /// <summary>Guest, for the same: the host's word counts only once the thing is about to land.</summary>
        internal static bool AtTheLastMoment;
        internal static int InTheLastMoment;

        // These are gone as they land, and both of the last two steps of a flight can lie within one frame: then the word was never followed, and the shark came up half way
        // (throws-land-versus 2026-12-30_10-43-08, 64.7 s, one bait of twelve). So for them the last frame before counts too.
        private static bool IsTheLastMoment(Throw one)
        {
            if (AxeLanding.IsAboutToLand(one.It)) return true;
            if (!(one.It is SharkBait || one.It is AquaVortexBomb || one.It is ThrownFireball)) return false;
            float done = AxeLanding.Share(one.It);
            return done > 0f && (Time.time - one.Since) * (1f - done) / done < 2f * Time.deltaTime;
        }
        /// <summary>Kinds of things that stop at what is in their way and have no number here, so nobody tells where. For Invariants.</summary>
        internal static readonly HashSet<string> Unnumbered = new HashSet<string>();
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "throws", Tick); // the news is delivered at 650

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ThrowLanding), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), "InitThrow"), prefix: Own(nameof(Flies)), postfix: Own(nameof(FliesNow)), finalizer: Own(nameof(PutBack)));
            h.Patch(AccessTools.DeclaredMethod(typeof(LightningBoss.LightningBossTeleStrikeState), "CreateBurstOrb"), postfix: Own(nameof(OrbMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(LightningBoss.LightningBossSkyJavelinState), "SpawnOrbs"), prefix: Own(nameof(OrbsToCome)), postfix: Own(nameof(OrbsMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ShockBurstOrb), "Burst"), prefix: Own(nameof(OrbMayBurst)));
        }

        // The orbs of the lightning boss are taken from a store, so nothing gave them a number as they were made. It is the next of their attack.
        private static readonly AccessTools.FieldRef<ShockBurstOrb, ThrownItem> ThrowOf = AccessTools.FieldRefAccess<ShockBurstOrb, ThrownItem>("throwScript");

        private static void Number(object attack, ShockBurstOrb orb)
        {
            if (NetManager.SessionActive && orb != null) AttackDice.GiveNext(attack, ThrowOf(orb));
        }

        private static void OrbMade(LightningBoss.LightningBossTeleStrikeState __instance, ShockBurstOrb ___currentBO) => Number(__instance, ___currentBO);
        private static void OrbsToCome(bool ___orbsSpawned, out bool __state) => __state = !___orbsSpawned;

        private static void OrbsMade(LightningBoss.LightningBossSkyJavelinState __instance, List<ShockBurstOrb> ___orbList, bool __state)
        {
            if (!__state) return;
            foreach (var orb in ___orbList) Number(__instance, orb);
        }

        private sealed class Struck
        {
            public ShockBurstOrb Orb = null!;
            public int Seed;
            public float Until;
        }

        private static readonly List<Struck> _struck = new List<Struck>(); // guest: orbs that wait for the word of where the host's went off

        // The orbs that a javelin of the same boss sets off fly another way (ShockBurstOrbMode) and are not meant.
        private static bool OrbMayBurst(ShockBurstOrb __instance, bool ___destroyQueued, ShockBurstOrbMode ___mode)
        {
            if (___destroyQueued || ___mode != 0 || !NetManager.SessionActive) return true;
            int seed = AttackDice.SeedOf(ThrowOf(__instance));
            if (seed == 0) return true;
            if (NetManager.IsHost)
            {
                Vector2 at = __instance.transform.position;
                NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(Rebound.Bursts(seed, at.x, at.y)));
                return true;
            }
            var struck = _struck.Find(one => one.Seed == seed);
            if (struck == null) _struck.Add(struck = new Struck { Orb = __instance, Seed = seed });
            if (_words.TryTake(Time.time, word => word.Flight == seed && word.IsBurst, out var burst))
            {
                BodyMoves.By(__instance.transform, __instance.GetComponent<Rigidbody2D>(), new Vector2(burst.X, burst.Y) - (Vector2)__instance.transform.position);
            }
            else if (HostsWord.IsAwaited(ref struck.Until)) return false;
            _struck.Remove(struck);
            return true;
        }

        private static void StruckGoOff()
        {
            for (int i = _struck.Count - 1; i >= 0; i--)
            {
                var one = _struck[i];
                if (one.Orb == null || !one.Orb.isActiveAndEnabled || AttackDice.SeedOf(ThrowOf(one.Orb)) != one.Seed) _struck.RemoveAt(i); // back in the store
                else one.Orb.Burst(); // which asks again
            }
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _thrown.Clear();
            _words.Clear();
            _told.Clear();
            _struck.Clear();
        }

        internal static void Hear(Rebound word) => _words.Add(word, Time.time);

        /// <summary>Guest: it comes down where the host said, wherever it began.</summary>
        internal static bool IsTold(ThrownItem item) => _told.Count > 0 && _told.Has(AttackDice.SeedOf(item), Time.time);

        private static bool IsOurs(ThrownItem item) => !(item is EarthAxe) && StopsShort(item) && AttackDice.SeedOf(item) != 0;

        // __state: null = as the game has it.
        private static void Flies(ThrownItem __instance, out Flight? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) return;
            __state = new Flight { Stops = StopsShort(__instance), Scatters = Scatter(__instance) };
            // A bait is thrown a second time in the same frame, by its own Start, from the same place and with what its wizard has taken off its way since.
            __state.Ours = (IsGuest || NetManager.IsHost && NetManager.SessionActive) && IsOurs(__instance) && !(__instance is SharkBait && __instance.throwInitiated);
#if DEBUG
            // Not one who leaps himself, whose place the news of him has, nor a rogue's caltrop (CaltropLanding).
            if (NetManager.SessionActive && StopsShort(__instance) && AttackDice.SeedOf(__instance) == 0 && !(__instance is ThrownCaltrop) && __instance.GetComponent<Entity>() == null)
                Unnumbered.Add(__instance.GetType().Name);
#endif
            // Its second throw, and the first has put back what stops it.
            if (IsGuest && __instance is SharkBait && __instance.throwInitiated && IsTold(__instance)) FliesStraight(__instance);
            if (!__state.Ours || NetManager.IsHost) return;
            int seed = AttackDice.SeedOf(__instance);
#if DEBUG
            if (AtTheLastMoment) return;
#endif
            if (!(WordFor(seed) is Vector2 place)) return;
            __state.Ours = false;
            GoesTo(__instance, seed, place);
        }

        /// <summary>Guest: this one, which has yet to fly, comes down at the host's place.</summary>
        internal static void GoesTo(ThrownItem item, int seed, Vector2 place)
        {
            _told.Say(seed, true, Time.time);
            Goal(item) = place;
            FliesStraight(item);
        }

        private static void FliesStraight(ThrownItem item)
        {
            StopsShort(item) = false; // what stands in the way here does not on the host
            Scatter(item) = 0f;
        }


        // What stops a thing and scatters it is off only until its throw is worked out. The orbs of the lightning boss come from a store, and the game never sets this anew: one that was once told of
        // flew through the wall ever after, and no word put it right, as it seemed to be none that stops (attack-meets-4 2026-12-30_19-00-21, 45.9 s: 2.1 units behind the wall).
        private sealed class Flight
        {
            public bool Ours; // it stops short, before the word lets it go on past what stands here
            public bool Stops;
            public float Scatters;
        }

        // Also if the throw fails.
        private static void PutBack(ThrownItem __instance, Flight? __state)
        {
            if (__state == null) return;
            StopsShort(__instance) = __state.Stops;
            Scatter(__instance) = __state.Scatters;
        }

        /// <summary>Guest: where the host's with this number comes down, once.</summary>
        internal static Vector2? TakePlace(int seed) => WordFor(seed);

        /// <summary>Guest: the host said that it threw none with this number (BoulderRing). Told once.</summary>
        internal static bool IsNotThrown(int seed) => _words.Count > 0 && _words.TryTake(Time.time, word => word.Flight == seed && word.IsNotThrown, out _);

        private static void FliesNow(ThrownItem __instance, Flight? __state)
        {
            if (__state == null || !__state.Ours) return;
            int seed = AttackDice.SeedOf(__instance);
            if (NetManager.IsHost)
            {
                Vector2 goal = Goal(__instance);
                NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = seed, Target = Rebound.Nobody, EnemyId = Rebound.Stop, X = goal.x, Y = goal.y }));
                return;
            }
#if DEBUG
            Vector2 from = __instance.transform.position;
            Goal(__instance) = from + (Goal(__instance) - from) * Lie;
            if (Lie < 1f && SyncRecorder.On) SyncRecorder.PlacesLied(); // the comparison leaves out what comes until the word has put it right
#endif
            _thrown.RemoveAll(one => one.It == null || ReferenceEquals(one.It, __instance));
            _thrown.Add(new Throw { It = __instance, Seed = seed, Back = BackOf(__instance) });
#if DEBUG
            _thrown[_thrown.Count - 1].Since = Time.time;
#endif
        }

        private static void Tick()
        {
            if (!IsGuest) return;
            for (int i = _thrown.Count - 1; i >= 0; i--)
            {
                var one = _thrown[i];
                if (one.It == null) _thrown.RemoveAt(i);
#if DEBUG
                else if (AtTheLastMoment && !one.It.throwComplete && !IsTheLastMoment(one)) continue;
#endif
                else if (WordFor(one.Seed) is Vector2 place)
                {
                    _thrown.RemoveAt(i);
                    _told.Say(one.Seed, true, Time.time);
                    ComesDownAt(one.It, place, one.Back);
                }
            }
            StruckGoOff();
            if (_words.Count > 0) _words.Show(Time.time, _ => false); // forgets those that nobody needed
        }

        private static Vector2? WordFor(int seed) => _words.TryTake(Time.time, word => word.Flight == seed && word.IsStop && !word.IsBurst, out var found) ? new Vector2(found.X, found.Y) : (Vector2?)null;

        // A flame lancer's ball and a flame archer's throw draw circles on the ground where they come down, as they start.
        private static readonly AccessTools.FieldRef<CastingCircle, GameObject> DrawnFor = AccessTools.FieldRefAccess<CastingCircle, GameObject>("parentObject");

        internal static bool IsCircleOf(CastingCircle circle, ThrownItem item) => DrawnFor(circle) == item.gameObject;

        private static void MoveCircles(ThrownItem item, Vector2 by)
        {
            if (!(item is ThrownFireball) && !(item is ThrownFireTrail)) return;
            foreach (var circle in Object.FindObjectsOfType<CastingCircle>())
                if (IsCircleOf(circle, item)) circle.transform.position += (Vector3)by;
        }

        // An anchor adds this after its throw is worked out.
        private static Vector2 AddedTo(ThrownItem item, Vector2 back) => item is ThunderAnchor anchor ? Back(anchor) : back;

        // The game takes half a unit off the way of a bait right after its throw.
        private static Vector2 BackOf(ThrownItem item) => item is SharkBait bait && bait.player != null && bait.player.fsm.currentState is Player.SkillState cast ? -0.5f * cast.inputVector : Vector2.zero;

        private static void ComesDownAt(ThrownItem item, Vector2 place, Vector2 taken)
        {
            Vector2 back = AddedTo(item, taken), old = Goal(item), goal = place + back, by = goal - old;
            if (by.magnitude <= LeapTurn.SamePlace) return;
#if DEBUG
            if (AtTheLastMoment && !item.throwComplete) InTheLastMoment++;
#endif
            if (!item.throwComplete) AxeLanding.TurnInFlight(item, goal, back);
            else
            {
                Goal(item) = goal;
                BodyMoves.By(item.transform, item.GetComponent<Rigidbody2D>(), by);
                SetDowns.MoveCloud(item, by);
                if (item is ThunderAnchor anchor && Stream(anchor) is LightningStream stream && stream != null) stream.transform.position += (Vector3)by; // begins at the anchor
                if (SyncRecorder.On) SyncRecorder.ThrownTurned(item, old - back, place);
            }
            MoveCircles(item, by);
#if DEBUG
            Corrected++;
#endif
            ThrottledLog.Info("throw-turned", $"[Rebound] {item.GetType().Name} comes down at {goal} instead of {old}, as the host's does", burst: 5);
        }
    }
}
