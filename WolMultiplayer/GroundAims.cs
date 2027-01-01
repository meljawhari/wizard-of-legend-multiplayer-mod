using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some enemies let their attack come down where a wizard stands: the blasts of a thunder mage, a pillar of fire, arrows from
    // above, thrown bombs and caltrops. Each screen read that place from its own picture of the wizard at its own moment. A wizard
    // that a blow had just thrown was 1.5 units further on a guest that was 0.17 s late, and the circle on the floor lay where nothing
    // hurt (enemies-thunder 17-52-40 of 2026-12-27, 75.5 s). So the host sends each place at once, in a message of its own: the last
    // arrow of a shower comes in the frame before the state ends, and the stream of states never told of that place (ground-aims
    // 18-14-52, the fifth of five). One in a dash was elsewhere too: a small blob of a blob spitter came down 4.5 units from the host's
    // (playthrough-fire 17-30-53, 363.9 s). The dice that scatter some of them roll the same everywhere (AttackDice).
    // The copy can be ahead of that message. Then it waits: an attack that aims as it begins does not begin yet (WaitsToBegin), and one
    // that aims later stands still in the frame in which it would (Waits). Nothing is made before its place is known, so nothing has
    // to be moved. The dice are thrown after that, as on the host.
    // Each wait has an end (AimWait), and an enemy that waited in vain three times running waits no more on that floor. Then an attack that
    // aims as it begins takes its own place, as it cannot begin without one; one that aims later goes on and makes nothing (PassOver), and
    // when the place does come, the attack comes down there. An enemy without a target aims at nobody, and the host says that too.
    // A blow can end the attack here before the place comes: the blow travels with the stream, which waits for no lost message. (A death
    // cannot: it is in the same order as the places.) What those that aim later make does not end with the state, and the host's
    // comes down and hurts. So it is made as soon as the place is here, if the host's can still hurt (Leaves).
    // A big ghoul lunges and strikes where it stands then. A copy's body is a little behind, so its claws hit up to 2.4 units behind the
    // host's place (playthrough-lightning 2026-12-27_20-59-21, 103.8 s). That place goes the same way.
    // A thunder rogue flies to a wizard in 0.13 s, and its lightning strikes there or its trail ends there. The copy flew to whom it took for the target, and the
    // lightning came down on the other wizard, 2.2 units from where the host's hurt (ground-aims 2026-12-29_01-48-12, 53.8 s). The place is told as it
    // arrives, not as it sets off: one that a blow stops on the way strikes nowhere.
    // Bosses have HostAims, dashes send where they go. The leaps of lancers go through here.
    [ModFeature]
    internal static class GroundAims
    {
        private static readonly ToldAims _told = new ToldAims(); // guest: places that the copy has not aimed at yet

        private static readonly AccessTools.FieldRef<ThunderMage.ThunderMageThunderBlastState, int> Blasts =
            AccessTools.FieldRefAccess<ThunderMage.ThunderMageThunderBlastState, int>("atkStopwatchID");
        private static readonly AccessTools.FieldRef<FrostArcher.FrostArcherArrowShowerState, int> Arrows =
            AccessTools.FieldRefAccess<FrostArcher.FrostArcherArrowShowerState, int>("arrowStopwatchID");
        private static readonly AccessTools.FieldRef<FrostArcher.FrostArcherArrowShowerState, bool> AllShot =
            AccessTools.FieldRefAccess<FrostArcher.FrostArcherArrowShowerState, bool>("arrowsFired");
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueEarthCaltropState, bool> Throws =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueEarthCaltropState, bool>("targetListCreated");
        private static readonly AccessTools.FieldRef<SuperCoffin.SuperCoffinAttackState, bool> Thrown =
            AccessTools.FieldRefAccess<SuperCoffin.SuperCoffinAttackState, bool>("atkCompleted");
        private static readonly AccessTools.FieldRef<GhoulLarge.GhoulLargeAttackState, bool> Lunges =
            AccessTools.FieldRefAccess<GhoulLarge.GhoulLargeAttackState, bool>("attackStarted");
        private static readonly AccessTools.FieldRef<GhoulLarge.GhoulLargeAttackState, bool> Struck =
            AccessTools.FieldRefAccess<GhoulLarge.GhoulLargeAttackState, bool>("attackCompleted");

        private sealed class Ended
        {
            public EnemyNetId Copy = null!;
            public Enemy.SkillState State = null!;
            public byte Number;  // of the state
            public float Since;
            public int Aim = -1; // only this one, which the copy has passed over; the attack may still go on
        }
        private static readonly List<Ended> _ended = new List<Ended>(); // guest: attacks that are over, and whose places can still come

        // Guest: a rogue whose attack is over, or that threw later than its attack: it throws those caltrops that the host's threw.
        private sealed class Rest
        {
            public EnemyNetId Copy = null!;
            public EarthRogue.EarthRogueEarthCaltropState Rogue = null!;
            public byte Number; // of the state
            public Vector2[] Places = null!;
            public int Out;     // so many are thrown
            public float Since;
        }
        private static readonly List<Rest> _rests = new List<Rest>();
        private static TargetInfo? _hidden; // guest: the target of an enemy that begins an attack at nobody
        private static bool _late; // guest: something is being made after its attack
        /// <summary>Guest: the number of that attack, -1: nothing is.</summary>
        internal static int LateState { get; private set; } = -1;

        private static readonly MethodInfo Blast = AccessTools.DeclaredMethod(typeof(ThunderMage.ThunderMageThunderBlastState), "CreateThunderBlast");
        private static readonly MethodInfo Arrow = AccessTools.DeclaredMethod(typeof(FrostArcher.FrostArcherArrowShowerState), "FireArrow");
        private static readonly MethodInfo Lance = AccessTools.DeclaredMethod(typeof(EarthLancer.EarthLancerTremorLanceState), "CreateTremorLance");
        private static readonly MethodInfo Spike = AccessTools.DeclaredMethod(typeof(EarthLancer.EarthLancerSpearSpikeState), "CreateSpearSpike");
        private static readonly MethodInfo Strike = AccessTools.DeclaredMethod(typeof(GhoulLarge.GhoulLargeAttackState), "CreateAttack");
        private static readonly MethodInfo Block = AccessTools.DeclaredMethod(typeof(SuperCoffin), "CreateCoffinBlock");
        private static readonly MethodInfo Aim = AccessTools.DeclaredMethod(typeof(EarthRogue.EarthRogueEarthCaltropState), "UpdateTargetVars");
        private static readonly MethodInfo Line = AccessTools.DeclaredMethod(typeof(EarthRogue.EarthRogueEarthCaltropState), "CreateCaltropLine");
        private static readonly MethodInfo Caltrop = AccessTools.DeclaredMethod(typeof(EarthRogue.EarthRogueEarthCaltropState), "CreateCaltrop");
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueEarthCaltropState, List<Vector2>> CaltropPlaces =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueEarthCaltropState, List<Vector2>>("targetLocList");
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueEarthCaltropState, int> CaltropsOut =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueEarthCaltropState, int>("throwCount");
        private static readonly MethodInfo BurrowBlast = AccessTools.DeclaredMethod(typeof(EarthRogue.EarthRogueBurrowAttackState), "CreateExplosion");
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueBurrowAttackState, bool> IsUnderGround =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueBurrowAttackState, bool>("burrowEffectPlayed");
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueBurrowAttackState, bool> CameUp =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueBurrowAttackState, bool>("exploded");
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueBurrowAttackState, bool> BlastMade =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueBurrowAttackState, bool>("explosionCreated");
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueBurrowAttackState, int> WayThere =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueBurrowAttackState, int>("moveStopwatchID");
        private static readonly AccessTools.FieldRef<SuperCoffin.SuperCoffinAttackState, float> ThrowSec =
            AccessTools.FieldRefAccess<SuperCoffin.SuperCoffinAttackState, float>("throwTime");
        private static readonly MethodInfo Drop = AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueThunderDropState), "OnMoveEnd");
        private static readonly MethodInfo Stab = AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueTeleStrikeState), "OnMoveEnd");
        private static readonly MethodInfo StabTouches = AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueTeleStrikeState), "OnTargetHit");
        private static readonly AccessTools.FieldRef<ThunderRogue.ThunderRogueLightningMoveState, bool> HasSetOff =
            AccessTools.FieldRefAccess<ThunderRogue.ThunderRogueLightningMoveState, bool>("delayCompleted");
        private static readonly AccessTools.FieldRef<ThunderRogue.ThunderRogueLightningMoveState, bool> HasArrived =
            AccessTools.FieldRefAccess<ThunderRogue.ThunderRogueLightningMoveState, bool>("moveCompleted");
        private static readonly AccessTools.FieldRef<ThunderRogue.ThunderRogueLightningMoveState, int> Flight =
            AccessTools.FieldRefAccess<ThunderRogue.ThunderRogueLightningMoveState, int>("moveStopwatchID");
        private static readonly AccessTools.FieldRef<ThunderRogue.ThunderRogueLightningMoveState, Vector2> SetOffFrom =
            AccessTools.FieldRefAccess<ThunderRogue.ThunderRogueLightningMoveState, Vector2>("startPos");
        private static readonly AccessTools.FieldRef<ThunderRogue.ThunderRogueTeleStrikeState, Attack?> StabOf =
            AccessTools.FieldRefAccess<ThunderRogue.ThunderRogueTeleStrikeState, Attack?>("currentATK");
        private static readonly AccessTools.FieldRef<ThunderRogue.ThunderRogueTeleStrikeState, bool> StabHasHit =
            AccessTools.FieldRefAccess<ThunderRogue.ThunderRogueTeleStrikeState, bool>("targetHit");
        private const float BlastDelaySec = 0.5f, OvershootOfOne = 2f, Spread = 0.75f; // the game's
        private const int CaltropsInLine = 4;
        private const float GhoulStrikes = 0.7f; // of its animation, the game's

#if DEBUG
        // For the ground-aims scenario: every place that was aimed at on this screen.
        internal static List<Vector2>? Places;
        // And so far off does the target stand on this guest's screen.
        internal static Vector2 Shift;
        // Every place counts as here only when the copy has waited for it for so long, and so many times it did.
        internal static float HoldBackSec;
        internal static int LateWords;
        // Places from this number on arrive only when the attack has ended here, -1: as they come. And so many were made after that.
        internal static int HoldFrom = -1;
        internal static int MadeLate;
        // Or they arrive so many seconds late, also while the attack runs. Such waits are not booked: the run would fail for them.
        internal static float HoldSec;
        // Aims on this guest before the host's place was here, those for which the copy did not wait although it had to
        // (HoldBackSec), and on both sides attacks at nobody.
        internal static int Early, Unasked, AtNobody;
        private static readonly List<ShotPlace> _held = new List<ShotPlace>();
        private static readonly List<float> _heldSince = new List<float>();
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(651, "late caltrops", () => // the news is delivered at 650
        {
#if DEBUG
            LetGo();
#endif
            if (_rests.Count > 0) ThrowRests();
        });

#if DEBUG
        private static void LetGo()
        {
            for (int i = 0; i < _held.Count; i++)
            {
                var news = _held[i];
                if (HoldSec > 0f ? Time.unscaledTime - _heldSince[i] < (IsFirstAwaited(news) ? 2f * HoldSec : HoldSec)
                    : !_ended.Exists(e => e.Copy != null && e.Aim < 0 && e.Copy.Id == news.Enemy && e.Number == news.State))
                {
                    // In their order, as the connection brings them. Let go before the one that the copy waited for, the next place was taken for that one, and the other was never asked for
                    // again: 4 of 5 arrows and 3 of 4 spikes (ground-aims 2027-01-01_00-58-20, 248.2 and 287.7 s; no saved version did that).
                    if (HoldSec > 0f) break;
                    continue;
                }
                _held.RemoveAt(i);
                _heldSince.RemoveAt(i--);
                Take(news);
                if (_said is object && _lastId == news.Enemy) SaysHeld(null);
            }
            if (_said is object && (_said == null || _held.Count == 0 && (HoldFrom < 0 || _said.AppliedSeq != _saidSeq))) SaysHeld(null); // it is gone, or its attack ended without a place
            if (_said is null && _held.Count > 0 && EnemyStateSync.NetIdOf(_held[0].Enemy) is EnemyNetId late) SaysHeld(late);
        }

        // The copy asks for the first of the places that are held and has not gone on without it. It began its attack 74 ms after the host's and was due to aim 146 ms after it: the place came,
        // 0.43 s late, one picture before the copy would have given up, and nothing was made without it (ground-aims 2027-01-01_00-11-57, overdue-EarthArcher). Not for the
        // others: the waits added up, to 0.65 s for the third of five arrows.
        private static bool IsFirstAwaited(ShotPlace news) => news.Number == HoldFrom && EnemyStateSync.NetIdOf(news.Enemy) is EnemyNetId copy && copy.AppliedSeq == news.State && !copy.StateDone
            && copy.Aims.IsFor(news.State, news.Number) && !IsPassedOver(copy, news.State, news.Number);

        // For the recording: from when until when this copy's attack lacks its place because the test holds it back. From the beginning of the attack until the first
        // place is let go, then again for each further one: its pictures there are not judged, the ice boss's beside it are.
        private static EnemyNetId? _said;
        private static int _saidSeq, _lastId = -1;

        private static void SaysHeld(EnemyNetId? copy)
        {
            if (copy != null)
            {
                _saidSeq = copy.AppliedSeq;
                _lastId = copy.Id;
            }
            Diagnostics.SyncRecorder.NewsHeld(copy != null, _lastId);
            _said = copy;
        }

        private static void SaysThatItWillLack(EnemyNetId copy)
        {
            if (HoldFrom >= 0 && _said is null && (_lastId != copy.Id || _saidSeq != copy.AppliedSeq)) SaysHeld(copy);
        }
#endif

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            yield return () => PatchPlaces(h);
            yield return () => PatchTargets(h);
            yield return () => PatchRest(h);
        }

        private static void PatchPlaces(Harmony h)
        {
            // They get the place.
            foreach (var method in new[]
            {
                AccessTools.DeclaredMethod(typeof(ThunderMage.ThunderMageThunderBlastState), "CreateThunderBlast"),
                AccessTools.DeclaredMethod(typeof(FrostArcher.FrostArcherArrowShowerState), "FireArrow"),
                AccessTools.DeclaredMethod(typeof(EarthLancer.EarthLancerTremorLanceState), "CreateTremorLance"),
                // After its leap, three around the wizard as he runs: up to 1.1 units from the host's (77 of them in the rounds until 651).
                Spike,
                Strike,
            }) h.Patch(method, prefix: new HarmonyMethod(typeof(GroundAims), nameof(AtPlace)));
            foreach (var method in new[] { Drop, Stab }) h.Patch(method, prefix: new HarmonyMethod(typeof(GroundAims), nameof(AtEndOfFlight)));
        }

        private static void PatchTargets(Harmony h)
        {
            // They read it from the enemy's target.
            foreach (var method in new[]
            {
                AccessTools.DeclaredMethod(typeof(FlameMage.FlameMageFirePillarState), "CreateFirePillar"),
                AccessTools.DeclaredMethod(typeof(EarthArcher.EarthArcherPoisonBombState), "ExecuteSkill"),
                AccessTools.DeclaredMethod(typeof(EarthRogue.EarthRogueEarthCaltropState), "UpdateTargetVars"),
                AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueShockBombState), "ExecuteSkill"),
                // As the attack begins, and not again.
                AccessTools.DeclaredMethod(typeof(BlobSpitter.BlobSpitState), "OnEnter"),
                AccessTools.DeclaredMethod(typeof(EarthMage.EarthMageThrowBoulderState), "OnEnter"),
                AccessTools.DeclaredMethod(typeof(FlameLancer.FlameLancerThrownFireballState), "OnEnter"),
                AccessTools.DeclaredMethod(typeof(FlameArcher.FlameArcherThrowFlameState), "OnEnter"),
                AccessTools.DeclaredMethod(typeof(ThunderLancer.ThunderLancerGroundShockState), "OnEnter"),
                AccessTools.DeclaredMethod(typeof(Lancer.LancerLeapAttackState), "OnEnter"), // five leaps; three throw something from it
                AccessTools.DeclaredMethod(typeof(Enemy.BlizzardState), "OnEnter"),
                // Not a place but a direction: 0.1 units beside the host's the wave met a wall and stopped, and the host's went on and
                // hurt a guest for 30 (enemies-thunder 2026-12-27_18-41-22, 135.6 s).
                AccessTools.DeclaredMethod(typeof(ThunderMage.ThunderMageThunderWaveState), "OnEnter"),
                // It keeps this place until it goes under the ground, and goes there. Where its blast comes up is told apart (BlastComesUp).
                AccessTools.DeclaredMethod(typeof(EarthRogue.EarthRogueBurrowAttackState), "OnEnter"),
            }) h.Patch(method, prefix: new HarmonyMethod(typeof(GroundAims), nameof(AtTarget)));
        }

        private static void PatchRest(Harmony h)
        {
            // Its ring of arrows comes down around the wizard. It asks the wizard's body for the place and not the target like the others: up to 2.2 units
            // from the host's (playthrough-loop 2026-12-28_07-03-33, 1829.2 s).
            h.Patch(AccessTools.DeclaredMethod(typeof(WindArcher.WindArcherWindVolleyState), "OnEnter"),
                prefix: new HarmonyMethod(typeof(GroundAims), nameof(AtBody)), transpiler: new HarmonyMethod(typeof(GroundAims), nameof(AsksTheTarget)),
                finalizer: new HarmonyMethod(typeof(GroundAims), nameof(HasItsTargetAgain)));
            // These know what to do without a target.
            foreach (var state in new[]
            {
                typeof(Enemy.BlizzardState), typeof(Lancer.LancerLeapAttackState), typeof(BlobSpitter.BlobSpitState),
                typeof(FlameLancer.FlameLancerThrownFireballState), typeof(FlameArcher.FlameArcherThrowFlameState)
            }) h.Patch(AccessTools.DeclaredMethod(state, "OnEnter"), finalizer: new HarmonyMethod(typeof(GroundAims), nameof(HasItsTargetAgain)));
            h.Patch(Block, prefix: new HarmonyMethod(typeof(GroundAims), nameof(CoffinThrows)));
            h.Patch(BurrowBlast, prefix: new HarmonyMethod(typeof(GroundAims), nameof(BlastComesUp)), finalizer: new HarmonyMethod(typeof(GroundAims), nameof(IsWhereItWas)));
        }

        // Guest, without the host's place: the lightning and the trail come with it. The stab itself is over as in the game.
        private static bool AtEndOfFlight(ThunderRogue.ThunderRogueLightningMoveState __instance, ref Vector2 __1)
        {
            if (Same(__instance.parent, ref __1)) return true;
            if (__instance is ThunderRogue.ThunderRogueTeleStrikeState stab && StabOf(stab) is Attack attack && attack != null)
            {
                attack.entityCollisionEventHandlers -= (Attack.EntityCollisionEventHandler)Delegate.CreateDelegate(typeof(Attack.EntityCollisionEventHandler), stab, StabTouches);
                attack.gameObject.SetActive(false);
            }
            return false;
        }

        // Only its trail: the rogue has done something else since, and its attack may be somebody else's by now.
        private static void TrailLate(ThunderRogue.ThunderRogueTeleStrikeState stab, Vector2 place)
        {
            var attack = StabOf(stab);
            bool hit = StabHasHit(stab);
            StabOf(stab) = null;
            StabHasHit(stab) = true; // else the body would move on
            try { Stab.Invoke(stab, new object[] { SetOffFrom(stab), place }); }
            finally
            {
                StabOf(stab) = attack;
                StabHasHit(stab) = hit;
            }
        }

        // An earth rogue goes under the ground to a wizard in 0.125 s, and the blast comes up at its body. The game makes it in the frame in which
        // the time is up, without the last step: up to half a unit short of where it was going, by the length of the host's frames (ground-aims
        // 2026-12-27_21-59-49: 0.16 and 0.29). The guest's body is further behind still. So the host tells where the blast came up, as one more aim.
        private static bool BlastComesUp(Enemy.SkillState __instance, out Vector3? __state)
        {
            __state = null;
            var body = __instance.parent.transform;
            var shown = body.position;
            Vector2 place = shown;
            if (!Same(__instance.parent, ref place)) return false;
            if (place == (Vector2)shown) return true; // the host's own
            __state = shown;
            body.position = new Vector3(place.x, place.y, shown.z);
            return true;
        }

        private static void IsWhereItWas(Enemy.SkillState __instance, Vector3? __state)
        {
            if (__state != null) __instance.parent.transform.position = __state.Value;
        }

        // Its other blocks come down around itself.
        private static bool CoffinThrows(SuperCoffin __instance, ref Vector2 __1) =>
            !(__instance.fsm.currentState is SuperCoffin.SuperCoffinAttackState) || Same(__instance, ref __1);

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _told.Clear();
            _ended.Clear();
            _rests.Clear();
#if DEBUG
            _held.Clear();
            _heldSince.Clear();
            if (_said is object) SaysHeld(null); // also if its object is gone
            _lastId = -1;
#endif
        }

        internal static void Hear(ShotPlace news)
        {
#if DEBUG
            if (HoldFrom >= 0 && news.Number >= HoldFrom)
            {
                _held.Add(news);
                _heldSince.Add(Time.unscaledTime);
                return;
            }
#endif
            Take(news);
        }

        private static void Take(ShotPlace news)
        {
            _ended.RemoveAll(e => e.Copy == null || !AimWait.StillHurts(Lies(e.State), Time.unscaledTime - e.Since));
            int passed = _ended.FindIndex(e => e.Aim == news.Number && e.Copy.Id == news.Enemy && e.Number == news.State);
            if (passed >= 0)
            {
                var one = _ended[passed];
                _ended.RemoveAt(passed);
                if (!IsInUse(one)) Make(one, news);
                return;
            }
            _told.Add(news, Time.time);
            var over = _ended.Find(e => e.Aim < 0 && e.Copy.Id == news.Enemy && e.Number == news.State);
            if (over != null) MakeLate(over);
        }

        private static bool Lies(Enemy.SkillState state) => state is EarthArcher.EarthArcherPoisonBombState || state is EarthRogue.EarthRogueEarthCaltropState;

        /// <summary>A rogue under the floor notes only here that its blast comes up. Its crater follows after that.</summary>
        internal static bool HasMadeItsBlast(Enemy.SkillState state) => state is EarthRogue.EarthRogueBurrowAttackState burrow && BlastMade(burrow);

        /// <summary>
        /// Guest: he is still under the floor and his blast has begun, so he comes up with his crater soon. A blow gives him the time that a missing
        /// part has: after a long frame of this guest the copy was a quarter of a second behind, and the crater never came here
        /// (attack-meets 2026-12-28_07-43-09, 203 s).
        /// </summary>
        internal static bool BlastIsComing(IState? state) => state is EarthRogue.EarthRogueBurrowAttackState burrow && BlastMade(burrow) && !CameUp(burrow);

        /// <summary>Guest: the copy's attack ends now, by a blow, a death or the next state. What it has not aimed at yet, it made on the host.</summary>
        internal static void Leaves(EnemyNetId copy, IState? state)
        {
            if (copy.AppliedSeq < 0 || !AimsLater(state)) return;
            if (state is EarthRogue.EarthRogueEarthCaltropState rogue && Throws(rogue))
            {
                ThrowTheRest(copy, rogue, (byte)copy.AppliedSeq);
                return;
            }
            _ended.RemoveAll(e => e.Copy == null || e.Aim < 0 && ReferenceEquals(e.Copy, copy)); // what it passed over can still come
            var one = new Ended { Copy = copy, State = (Enemy.SkillState)state!, Number = (byte)copy.AppliedSeq, Since = Time.unscaledTime };
            _ended.Add(one);
            MakeLate(one);
        }

        // No place is taken twice, and none is left over of an attack that was seen: the copy never makes one without it.
        private static void MakeLate(Ended one)
        {
            if (IsInUse(one)) return;
            while (_told.Take(one.Copy.Id, one.Number, NextAim(one.Copy, one.Number), out var news)) Make(one, news);
        }

        // The copy makes the same attack again already, and these three are made by running the state once more: that would spoil the new one.
        // Their pause is seconds long, so it does not happen in play. The others have a method that only makes the thing. A super coffin and a
        // big ghoul do attack again at once, and their block and strike were left out here (ground-aims 2026-12-27_22-29-21, 131.0 and 176.7 s).
        private static bool IsInUse(Ended one) =>
            (one.State is EarthArcher.EarthArcherPoisonBombState || one.State is ThunderRogue.ThunderRogueShockBombState || one.State is EarthRogue.EarthRogueEarthCaltropState)
            && ReferenceEquals(one.State.parent.fsm.currentState, one.State) && one.Copy.AppliedSeq != one.Number;

        private static void Make(Ended one, ShotPlace news)
        {
            if (news.What == ShotEvent.EnemyAimsAtNobody) return;
            var place = new Vector2(news.X, news.Y);
            _late = true;
            LateState = one.Number;
            try { MakeAt(one, place); }
            finally
            {
                _late = false;
                LateState = -1;
            }
            ThrottledLog.Info("ground-aim-late", $"[EnemySync] {one.State.name} of {one.Copy.name} comes down {(one.Aim < 0 ? "after it ended" : "later than here")}", burst: 5);
#if DEBUG
            Places?.Add(place);
            MadeLate++;
#endif
        }

        // Guest: the copy aims now, and the host's place has not come in time. What the attack makes there is left out until it does.
        // Blasts, arrows, a lance, a ghoul's strike, a block and a thunder rogue's lightning are made by a method of their own, which Same skips. The others do it all in
        // ExecuteSkill, so the state goes on here as after that.
        private static void PassOver(EnemyNetId copy, Enemy.SkillState state, int aim, float now)
        {
            _ended.Add(new Ended { Copy = copy, State = state, Number = (byte)copy.AppliedSeq, Aim = aim, Since = now });
            if (state is EarthRogue.EarthRogueEarthCaltropState caltrops) Throws(caltrops) = true;
            else if (!(state is EarthArcher.EarthArcherPoisonBombState || state is ThunderRogue.ThunderRogueShockBombState)) return;
            EnemyTarget.CountPick(state.parent);
            // It is seen to throw all the same, as in their ExecuteSkill. A thunder rogue stays as it is.
            if (state is EarthRogue.EarthRogueEarthCaltropState) state.parent.anim.Play("Attack", -1, 1f);
            else if (state is EarthArcher.EarthArcherPoisonBombState) state.parent.anim.Play("Throw", -1, 0.5f);
            // SkillState.ExecuteSkill
            state.windupComplete = true;
            state.exitStopwatchID = ChaosStopwatch.Begin(state.exitTime >= 0f ? state.exitTime : state.StdExitTime, false, 0f, 0, 0);
            state.exitQueued = true;
        }

        // What is heard as it throws comes from the state, not from the method that only makes the thing. One that passed over its aim went on
        // and has made it. After a blow nobody did: three attacks came down here without the sound that the host's had
        // (ground-aims 2026-12-28_08-10-22, 116.6 and 120.4 s).
        private static void SoundsLate(Ended one)
        {
            if (one.Aim >= 0) return;
            Vector2 from = one.State.parent.transform.position;
            if (one.State is FrostArcher.FrostArcherArrowShowerState) SoundManager.PlayAudioWithDistance("FrostArcherIceArrowShower", from, null, 24f, -1f, 1f, false);
            else if (one.State is EarthLancer.EarthLancerTremorLanceState || one.State is SuperCoffin.SuperCoffinAttackState)
            {
                SoundManager.PlayWithDistAndSPR("StandardHeavySwing", from, 1f);
                if (one.State is EarthLancer.EarthLancerTremorLanceState) SoundManager.PlayWithDistAndSPR("EarthExplosionShort", from, 1f);
            }
        }

        private static void MakeAt(Ended one, Vector2 place)
        {
            var enemy = one.State.parent;
            SoundsLate(one);
            switch (one.State)
            {
                case ThunderMage.ThunderMageThunderBlastState _: Blast.Invoke(one.State, new object[] { place, BlastDelaySec }); return;
                case FrostArcher.FrostArcherArrowShowerState _: Arrow.Invoke(one.State, new object[] { place }); return;
                case GhoulLarge.GhoulLargeAttackState _: Strike.Invoke(one.State, new object[] { place }); return;
                case EarthLancer.EarthLancerTremorLanceState _: Lance.Invoke(one.State, new object[] { place }); return;
                case EarthRogue.EarthRogueBurrowAttackState _:
                    var body = enemy.transform;
                    var shownAt = body.position;
                    body.position = new Vector3(place.x, place.y, shownAt.z);
                    try { BurrowBlast.Invoke(one.State, null); }
                    finally { body.position = shownAt; }
                    return;
                case ThunderRogue.ThunderRogueThunderDropState drop: Drop.Invoke(drop, new object[] { SetOffFrom(drop), place }); return;
                case ThunderRogue.ThunderRogueTeleStrikeState stab: TrailLate(stab, place); return;
                case EarthLancer.EarthLancerSpearSpikeState _: Spike.Invoke(one.State, new object[] { place }); return;
                case SuperCoffin.SuperCoffinAttackState attack:
                    // Without its number it stopped at what stands in its way here, and hopped on by itself (ground-aims 2026-12-30_10-47-39, 231.1 s).
                    AttackDice.Within(attack, "ExecuteSkill", 0, () => Block.Invoke(enemy, new object[] { (Vector2)enemy.transform.position, place, true, ThrowSec(attack), 1 }));
                    return;
            }
            // The others read the place from the target.
            var target = enemy.closestTargetInfo;
            if (target == null) return;
            var before = target.position;
            target.position = new Vector3(place.x, place.y, before.z);
            // Throwing has a movement of its own, and the enemy is in that of the blow. In the frame of the blow the animator has yet to
            // begin that one and still names the attack's: an enemy then stood through its whole stun as if it threw (ground-aims
            // 2026-12-28_00-05-26, 133.8, 137.4 and 141.1 s).
            enemy.anim.Update(0f);
            var shown = enemy.anim.GetCurrentAnimatorStateInfo(0);
            try
            {
                if (one.State is EarthRogue.EarthRogueEarthCaltropState rogue) ThrowCaltrops(one, rogue, place);
                else one.State.ExecuteSkill();
            }
            finally
            {
                target.position = before;
                enemy.anim.Play(shown.fullPathHash, 0, shown.normalizedTime);
            }
        }

        // As EarthRogueEarthCaltropState.ExecuteSkill, which throws them one by one.
        private static void ThrowCaltrops(Ended one, EarthRogue.EarthRogueEarthCaltropState rogue, Vector2 place)
        {
            Aim.Invoke(rogue, null);
            var places = CaltropPlaces(rogue);
            places.Clear();
            Line.Invoke(rogue, new object[] { place, CaltropsInLine, OvershootOfOne, Spread });
            Line.Invoke(rogue, new object[] { place, CaltropsInLine - 1, OvershootOfOne + 0.5f, Spread });
            CaltropsOut(rogue) = 0;
            SoundManager.PlayAudioWithDistance("StandardThrow", (Vector2)rogue.parent.transform.position, null, 24f, -1f, 1f, false);
            ThrowTheRest(one.Copy, rogue, one.Number);
        }

        // It throws them one by one, and a blow can come in between. The host's lie there and hurt, so the copy throws as many. The host tells of each
        // as it begins to fly (CaltropLanding), a frame after it is thrown: the last can still come. How many it had thrown was reckoned from how long its attack
        // ran before. But it throws once a frame: hit 33 ms after its first, it had thrown two, and the copy threw three (ground-aims
        // 2026-12-28_09-40-14, 130.6 s).
        private static void ThrowTheRest(EnemyNetId copy, EarthRogue.EarthRogueEarthCaltropState rogue, byte number)
        {
            if (_rests.Exists(r => ReferenceEquals(r.Copy, copy) && r.Number == number)) return;
            var rest = new Rest
            {
                Copy = copy, Rogue = rogue, Number = number, Places = CaltropPlaces(rogue).ToArray(), Out = CaltropsOut(rogue), Since = Time.unscaledTime
            };
            if (!Throw(rest)) _rests.Add(rest);
        }

        private static void ThrowRests()
        {
            for (int i = _rests.Count - 1; i >= 0; i--)
                if (_rests[i].Copy == null || Throw(_rests[i]) || !AimWait.StillHurts(true, Time.unscaledTime - _rests[i].Since)) _rests.RemoveAt(i);
        }

        // True: all are out.
        private static bool Throw(Rest rest)
        {
            for (; rest.Out < rest.Places.Length && CaltropLanding.IsTold(rest.Copy.Id, rest.Number, rest.Out); rest.Out++)
            {
                int others = CaltropsOut(rest.Rogue), late = LateState; // it can throw again already
                CaltropsOut(rest.Rogue) = rest.Out;
                LateState = rest.Number;
                try { Caltrop.Invoke(rest.Rogue, new object[] { rest.Places[rest.Out] }); }
                finally
                {
                    LateState = late;
                    CaltropsOut(rest.Rogue) = rest.Copy.AppliedSeq == rest.Number ? rest.Out + 1 : others;
                }
            }
            return rest.Out >= rest.Places.Length;
        }

        // Those whose places are read in OnEnter. The rogue aims there and once more as it throws or as its blast comes up,
        // an earth lancer with each spike.
        private static bool AimsAsItBegins(IState? state) =>
            state is Lancer.LancerLeapAttackState || state is FlameMage.FlameMageFirePillarState || state is EarthRogue.EarthRogueEarthCaltropState
            || state is BlobSpitter.BlobSpitState || state is EarthMage.EarthMageThrowBoulderState || state is FlameLancer.FlameLancerThrownFireballState
            || state is FlameArcher.FlameArcherThrowFlameState || state is ThunderLancer.ThunderLancerGroundShockState || state is Enemy.BlizzardState
            || state is ThunderMage.ThunderMageThunderWaveState || state is EarthRogue.EarthRogueBurrowAttackState || state is WindArcher.WindArcherWindVolleyState;

        private static bool AimsLater(IState? state) =>
            state is ThunderMage.ThunderMageThunderBlastState || state is FrostArcher.FrostArcherArrowShowerState
            || state is EarthLancer.EarthLancerTremorLanceState || state is EarthArcher.EarthArcherPoisonBombState
            || state is EarthRogue.EarthRogueEarthCaltropState || state is ThunderRogue.ThunderRogueShockBombState
            || state is EarthRogue.EarthRogueBurrowAttackState || state is SuperCoffin.SuperCoffinAttackState
            || state is GhoulLarge.GhoulLargeAttackState || state is EarthLancer.EarthLancerSpearSpikeState || AimsInAStep(state);

        /// <summary>It arrives in a step of the physics, so the wait is asked for there.</summary>
        internal static bool AimsInAStep(IState? state) => state is ThunderRogue.ThunderRogueLightningMoveState;

        // Whether the next Update of the state aims. As the game asks it, but without using up the clock.
        private static bool AimsNow(Enemy.SkillState state)
        {
            if (state is FrostArcher.FrostArcherArrowShowerState shower) return !AllShot(shower) && ChaosStopwatch.GetRemainingCharges(Arrows(shower)) > 0;
            if (state is ThunderRogue.ThunderRogueLightningMoveState flight) return HasSetOff(flight) && !HasArrived(flight) && ChaosStopwatch.GetTimePercentage(Flight(flight)) >= 1f;
            if (state is EarthLancer.EarthLancerSpearSpikeState spear) return LancerJump.SpikeIsDue(spear);
            if (state is EarthRogue.EarthRogueBurrowAttackState burrow) return IsUnderGround(burrow) && !BlastMade(burrow) && ChaosStopwatch.Check(WayThere(burrow));
            if (state.windupComplete || !ChaosStopwatch.Check(state.windupStopwatchID)) return false;
            if (state is ThunderMage.ThunderMageThunderBlastState blasts) return ChaosStopwatch.GetRemainingCharges(Blasts(blasts)) > 0;
            if (state is EarthRogue.EarthRogueEarthCaltropState caltrops) return !Throws(caltrops);
            if (state is GhoulLarge.GhoulLargeAttackState ghoul) return Lunges(ghoul) && !Struck(ghoul) && state.parent.anim.AnimPlayed(GhoulStrikes);
            return !(state is SuperCoffin.SuperCoffinAttackState coffin) || !Thrown(coffin);
        }

        private static int NextAim(EnemyNetId copy, byte state) => copy.PicksIn == state ? copy.Picks : 0;

        private static bool IsHere(EnemyNetId copy, byte state, int number, float now, out float waited)
        {
            waited = copy.Aims.Waited(state, number, now);
            waited = OwnActionPrediction.Played.Waited(now - waited, now);
            bool here = _told.Has(copy.Id, state, number);
#if DEBUG
            here &= waited >= HoldBackSec;
#endif
            if (here && waited > 0f) Came(copy, waited, true);
            return here;
        }

        private static void Came(EnemyNetId copy, float waited, bool here)
        {
#if DEBUG
            if (!here && HoldSec > 0f) return;
#endif
            EnemyStateSync.NoteWait(copy, waited, here);
#if DEBUG
            if (here) LateWords++;
#endif
        }

        /// <summary>Guest: the host's enemy has begun this attack, and where it aimed is not here yet.</summary>
        /// <param name="ready">For how long the copy could have begun it.</param>
        internal static bool WaitsToBegin(EnemyNetId copy, IState? next, byte state, bool blow, float ready, float now)
        {
            if (!AimsAsItBegins(next) || IsHere(copy, state, 0, now, out float waited) || EnemyStateSync.AimsStopped(copy, waited)) return false;
            if (!AimWait.MayBegin(false, blow, ready)) return true;
            // What held it before is booked already.
            if (waited > 0f) Came(copy, waited, false);
            return false;
        }

        /// <summary>Guest: the copy would aim now, and the host's place is not here. Its state must not go on in this frame.</summary>
        internal static bool Waits(EnemyNetId copy, IState state, float now)
        {
            if (copy.AppliedSeq < 0 || !NetManager.IsConnected || !AimsLater(state)) return false;
#if DEBUG
            SaysThatItWillLack(copy);
#endif
            if (!AimsNow((Enemy.SkillState)state)) return false;
            int aim = NextAim(copy, (byte)copy.AppliedSeq);
            if (IsHere(copy, (byte)copy.AppliedSeq, aim, now, out float waited)) return false;
            if (!AimWait.GivesUp(waited, EnemyStateSync.AimsStopped(copy, waited))) return true;
            if (IsPassedOver(copy, (byte)copy.AppliedSeq, aim)) return false;
            if (waited > 0f) Came(copy, waited, false);
            PassOver(copy, (Enemy.SkillState)state, aim, now);
            return false;
        }

        /// <summary>Guest: whether the copy still has to aim before its attack may end.</summary>
        /// <param name="cameOff">The host's attack ended by itself, or it had come off before the blow.</param>
        internal static bool ComesFirst(EnemyNetId copy, IState? state, bool blow, bool cameOff, float waited)
        {
            if (copy.StateDone || copy.AppliedSeq < 0 || !AimsLater(state)) return false;
            var attack = (Enemy.SkillState)state!;
            bool here = _told.Has(copy.Id, (byte)copy.AppliedSeq, NextAim(copy, (byte)copy.AppliedSeq));
            return AimWait.ComesFirst(here, cameOff && AimsNow(attack), blow, waited);
        }

        private static bool AtPlace(Enemy.SkillState __instance, ref Vector2 __0) => Same(__instance.parent, ref __0);

        private static void AtTarget(Enemy.SkillState __instance)
        {
            var enemy = __instance.parent;
            var target = enemy.closestTargetInfo;
            if (target == null)
            {
                if (_late) return;
                Vector2 own = enemy.transform.position;
                SamePlace(enemy, ref own, true, out _, out _);
#if DEBUG
                if (NetManager.IsHost) AtNobody++;
#endif
                return;
            }
            Vector2 place = target.position;
            Same(enemy, ref place, out bool nobody);
            if (!nobody) target.position = new Vector3(place.x, place.y, target.position.z);
            else if (DoesWithout(__instance))
            {
                _hidden = target;
                enemy.closestTargetInfo = null;
            }
        }

        private static void AtBody(Enemy.SkillState __instance)
        {
            var target = __instance.parent.closestTargetInfo;
            if (target != null && target.transform != null) target.position = target.transform.position;
            AtTarget(__instance);
        }

        private static IEnumerable<CodeInstruction> AsksTheTarget(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var body = AccessTools.Field(typeof(TargetInfo), "transform");
            var place = AccessTools.PropertyGetter(typeof(Transform), "position");
            int changed = 0;
            CodeInstruction? held = null;
            foreach (var instruction in instructions)
            {
                if (held != null && place.Equals(instruction.operand))
                {
                    held.operand = AccessTools.Field(typeof(TargetInfo), "position");
                    yield return held;
                    held = null;
                    changed++;
                    continue;
                }
                if (held != null) yield return held;
                held = instruction.opcode == OpCodes.Ldfld && body.Equals(instruction.operand) ? instruction : null;
                if (held == null) yield return instruction;
            }
            if (held != null) yield return held;
            if (changed != 1) throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} asks {changed} times where its target is");
        }

        private static bool DoesWithout(IState state) =>
            state is WindArcher.WindArcherWindVolleyState || state is Enemy.BlizzardState || state is Lancer.LancerLeapAttackState || state is BlobSpitter.BlobSpitState
            || state is FlameLancer.FlameLancerThrownFireballState || state is FlameArcher.FlameArcherThrowFlameState;

        // Also when the game threw. What the state does later needs one.
        private static void HasItsTargetAgain(Enemy.SkillState __instance)
        {
            if (_hidden == null) return;
            if (__instance.parent.closestTargetInfo == null) __instance.parent.closestTargetInfo = _hidden;
            _hidden = null;
        }

        private static bool Same(Enemy enemy, ref Vector2 place) => Same(enemy, ref place, out _);

        // False: it is not made now, but when the host's place comes (PassOver).
        private static bool Same(Enemy enemy, ref Vector2 place, out bool nobody)
        {
            nobody = false;
            if (_late) return true; // it is the host's
#if DEBUG
            place += Shift;
#endif
            Vector2 own = place;
            bool told = SamePlace(enemy, ref place, false, out int nth, out nobody);
            if (!NetManager.IsHost && NetManager.IsConnected)
            {
                if (!told && nth >= 0 && EnemyStateSync.PuppetOf(enemy) is EnemyNetId puppet && IsPassedOver(puppet, (byte)puppet.PicksIn, nth)) return false;
#if DEBUG
                if (nobody) AtNobody++;
                if (!told) Early++;
                else if (HoldBackSec > 0f && EnemyStateSync.PuppetOf(enemy) is EnemyNetId copy && !copy.Aims.IsFor((byte)copy.PicksIn, nth)) Unasked++;
#endif
                if (nobody) return true;
                if (!told) ThrottledLog.Info("ground-aim-early", $"[EnemySync] {enemy.name} aims before the host's place {nth} is here", burst: 5);
                else if (Vector2.Distance(own, place) > 1f)
                    ThrottledLog.Info("ground-aim", $"[EnemySync] {enemy.name} aims {Vector2.Distance(own, place):F1} units from its target here, where the host's does");
            }
#if DEBUG
            Places?.Add(place);
#endif
            return true;
        }

        // Apart, as Waits runs in every frame for every enemy, and the lambda would make garbage there.
        private static bool IsPassedOver(EnemyNetId copy, byte state, int aim) =>
            _ended.Exists(e => ReferenceEquals(e.Copy, copy) && e.Aim == aim && e.Number == state);

        // Host: tell the place. Guest: take the host's, if it is here yet. Several in one state are told apart by their number.
        // True: it is the host's place. nobody: the host's enemy had no target, and place is where it stood.
        private static bool SamePlace(Enemy enemy, ref Vector2 place, bool noTarget, out int nth, out bool nobody)
        {
            nth = -1;
            nobody = false;
            if (!NetManager.IsConnected || !EnemyStateSync.StateNumber(enemy.fsm, out int id, out byte state)) return false;
            byte number = (byte)(nth = EnemyTarget.CountPick(enemy));
            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
                {
                    What = noTarget ? ShotEvent.EnemyAimsAtNobody : ShotEvent.EnemyAims, By = ShotPlace.Boss, Number = number, Enemy = (ushort)id, State = state, X = place.x, Y = place.y
                }));
                return true;
            }
            if (!_told.Take(id, state, number, out var news)) return false;
            place = new Vector2(news.X, news.Y);
            nobody = news.What == ShotEvent.EnemyAimsAtNobody;
            return true;
        }
    }
}
