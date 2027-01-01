using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The last boss's attacks answer when they touch a wizard: the eraser clings to them and sends a second one on,
    // beams and chaos balls stop, swords stick and burst. Every screen decided the touch by itself, and at 45
    // units a second a grazing shot touches on one screen and not on the other. A guest then saw a shot cling to
    // somebody without hurting, or fly on through somebody who was hit.
    // Now only the host's touches count. A guest's attack does nothing until the host names it, by its skill and
    // the place where it touched. The damage itself is WizardHitSync's.
    // This holds for everything that attacks wizards in his arena, so also for those he summons.
    // Everywhere it holds for the fan of seven arrows of the air boss (GaleBlast). Close to him several arrows reach a
    // wizard at once, the first one touches and slows down with the wizard, and the game lets the others pass. Which
    // one is first differs, also because a guest's wizard has been thrown by then. So the host also says which arrow.
    // And for the attacks of enemies whose own state goes on differently once they have touched somebody (States):
    // the host names the enemy and the number of its state, and the guest's copy of that state goes on as the host's.
    // And for the wind archer's traps. Two of them went off at one wizard in the same frame on the host. On two guests only the first did, for it
    // had thrown the wizard out of the other's reach (playthrough-loop 2026-12-28_10-42-21, 545.4 s). Its shot flies at where the wizard is by then, and that
    // wizard stood 1.5 units aside on a guest: the shot went 16 degrees another way than the host's (playthrough-fire 2026-12-28_18-25-11, 543.2 s). So the
    // host says the way too.
    [ModFeature]
    internal static class AttackTouchSync
    {
        private const string Arena = "FinalBossLevel";
        private const float Reach = 2f;       // how far the guest's copy may be from the host's
        private const float WaitSec = 1f;     // the news can be here before the guest's copy exists or has come so far
        private const float AgainSec = 2f;    // one attack touches the same wizard once in this time
        private const float LogEverySec = 5f;

        private sealed class Waiting
        {
            public AttackTouch Touch;
            public Attack? Found; // of an enemy's state, or a beam that lies elsewhere: the copy here, and since when
            public float FoundAt;
            public float Since; // when the word came
            public Attack? Later; // the copy that this touch is about, while it cannot take it yet
        }

        // What an enemy's state does of its own when its attack touches somebody, by the class that has the handler. Every screen
        // decided that touch for its copy: the rogue's three more strikes, the knight's burst, the boss's last punch then came
        // on one screen and not on another, and most of them hurt. So only the host's touch counts. The value: how long a guest's
        // copy may take to come to the place of the host's before it goes on where it is.
        // Elsewhere: the air boss's vortex (VortexSync), the lancer's piercing shock (ShotPlaceSync), the last boss (this class,
        // by the place). Left out, they differ only in a sound or in nothing: a rogue's stab (a later exit, which is the host's),
        // a spike spider's daze (a state, the host's).
        private const float ComeSec = 0.25f;
        private static readonly Dictionary<Type, float> States = new Dictionary<Type, float>
        {
            { typeof(ThunderRogue.ThunderRogueTeleStrikeState), 0f },          // three more strikes; see StrikeOn
            { typeof(ThunderRogue.ThunderRogueTeleStabState), ComeSec },       // the shuriken is gone, he drops on the wizard
            { typeof(ThunderKnight.ThunderKnightThunderChargeState), ComeSec },// stops, and a burst of lightning follows
            { typeof(EarthLancer.EarthLancerDrillChargeState), ComeSec },      // the drill bores
            { typeof(EarthBoss.EarthBossDrillAttackState), ComeSec },          // bores, then a last, stronger punch
            { typeof(AirBoss.AirBossTornadoDashState), ComeSec },              // the tornado stays there
            { typeof(FireBoss.FireBossFireDashState), 0.05f },                 // no more dashes; its burst is gone after 0.125 s
            { typeof(BlobRoller.BlobRollState), ComeSec },                     // bounces back, rolls no more
            { typeof(Blob.BlobAttackState), ComeSec },                         // bounces back
            { typeof(SuperBlob.SuperBlobAttackState), ComeSec },               // jumps no more
            { typeof(MimicEnemy.MimicAttackState), ComeSec },                  // bounces back
            { typeof(Cyclops.CyclopsAttackState), 0f },                        // its beam ends after so many hits
            { typeof(SuperKnight.SuperKnightLungeState), ComeSec },            // its next lunge is a first one again
            { typeof(Rogue.RogueLungeState), ComeSec },                        // the lunge ends
        };
        // Of these, those that go on differently whatever they have touched, a crate or a wizard's helper too: their handlers never look at whom. The guest's crate
        // was broken by the host's word 74 ms before its super blob landed there, so the copy touched nothing. The host's blob rested, and the copy lay in its landing
        // picture for 2.5 s, waiting for a jump that never came (enemies-super-2 2026-12-29_16-59-54, 41.7 s). So the host says that too. tools/PatchCheck/Touching.cs
        // reads in the game which they are.
        internal static readonly HashSet<Type> ByAnything = new HashSet<Type>
        {
            typeof(Blob.BlobAttackState), typeof(SuperBlob.SuperBlobAttackState), typeof(MimicEnemy.MimicAttackState),
            typeof(Cyclops.CyclopsAttackState), typeof(Rogue.RogueLungeState),
        };
        // And those that leave out crates only: a likeness of ice, a minion, a turret or a snowman counts as a wizard does. Each stands a little elsewhere on each screen, so
        // the host's knight planted its sword in front of a likeness, and the guest's ran on to the end of its charge. Touching.cs finds these too.
        internal static readonly HashSet<Type> ByHelpers = new HashSet<Type>
        {
            typeof(ThunderRogue.ThunderRogueTeleStrikeState), typeof(ThunderKnight.ThunderKnightThunderChargeState), typeof(EarthLancer.EarthLancerDrillChargeState),
            typeof(BlobRoller.BlobRollState), typeof(SuperKnight.SuperKnightLungeState),
        };
        private const float HelperReach = 5f; // from the place of the touch to the helper here
        private static readonly Dictionary<Type, FieldInfo> Fsms = new Dictionary<Type, FieldInfo>();
        private static readonly Dictionary<long, float> _stateTouched = new Dictionary<long, float>(); // enemy, state and slot

        private static readonly MethodInfo Announce = AccessTools.Method(typeof(Attack), "AnnounceCollisionEvent");
        private static readonly EarlyNews<Waiting> _waiting = new EarlyNews<Waiting>(WaitSec, MostWaiting);
        private static readonly Dictionary<long, float> _touched = new Dictionary<long, float>(); // attack and slot -> game time
        private static readonly Dictionary<Attack, int> _arrows = new Dictionary<Attack, int>(); // of fans -> number, from 1 on
        // The last boss's chaos balls, by the order in which he made them in this attack, from 1 on. He makes the next two as he lets go of two. The word about the
        // second pair can be here before the copy has let go of it, and then it went to a ball of the first, which had flown past the same place: a touch
        // ends the whole attack, so the pair that hurts never flew here.
        private static readonly Dictionary<Attack, int> _balls = new Dictionary<Attack, int>();
        private static int _ballsMade;
        // Of them, those that he has let go of. The guest's boss was 0.15 s behind; a ball of his second pair touched, and then one of the first. The word about the
        // second pair waited until it flew, that about the first was shown at once: it ended the second pair in his hands. One of the two flew on for the host
        // for 1.3 s and could still hurt (boss-sync-last3 2026-12-28_20-00-32, 9.7 s). So the host says how many he had let go of, and the word waits for that.
        private static int _ballsLetGo;
        private static FinalBoss.FinalBossChaosBallState? _thrower; // whose they are
        private static readonly AccessTools.FieldRef<FinalBoss.FinalBossChaosBallState, List<ChaosBall>> InHand =
            AccessTools.FieldRefAccess<FinalBoss.FinalBossChaosBallState, List<ChaosBall>>("cbList");
        private static readonly AccessTools.FieldRef<FinalBoss.FinalBossChaosBallState, ChaosBall> Newest =
            AccessTools.FieldRefAccess<FinalBoss.FinalBossChaosBallState, ChaosBall>("currentCB");
        private static readonly AccessTools.FieldRef<ChaosBall, List<ChaosBall>?> Small = AccessTools.FieldRefAccess<ChaosBall, List<ChaosBall>?>("subProjList");
        private static readonly AccessTools.FieldRef<ChaosBall, bool> Homes = AccessTools.FieldRefAccess<ChaosBall, bool>("isHoming");
        private static readonly AccessTools.FieldRef<ChaosPillar, int> PillarClock = AccessTools.FieldRefAccess<ChaosPillar, int>("hitStopwatchID");
        private static readonly AccessTools.FieldRef<ChaosPillar, bool> PillarStands = AccessTools.FieldRefAccess<ChaosPillar, bool>("readyComplete"),
            PillarMet = AccessTools.FieldRefAccess<ChaosPillar, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ChaosPillar, float> PillarSec = AccessTools.FieldRefAccess<ChaosPillar, float>("attackDuration"),
            PillarEvery = AccessTools.FieldRefAccess<ChaosPillar, float>("hitInterval");
        private static readonly AccessTools.FieldRef<ChaosCircle, int> CircleClock = AccessTools.FieldRefAccess<ChaosCircle, int>("hitStopwatchID");
        private static readonly AccessTools.FieldRef<ChaosCircle, bool> CircleMet = AccessTools.FieldRefAccess<ChaosCircle, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ChaosCircle, float> CircleSec = AccessTools.FieldRefAccess<ChaosCircle, float>("attackDuration"),
            CircleEvery = AccessTools.FieldRefAccess<ChaosCircle, float>("hitInterval");
        private static readonly AccessTools.FieldRef<ChaosEraser, float> EraserSpeed = AccessTools.FieldRefAccess<ChaosEraser, float>("originalMoveSpeed"); // noted in its Start
        private static readonly AccessTools.FieldRef<Beam, int> BeamClock = AccessTools.FieldRefAccess<Beam, int>("hitStopwatchID");
        private static readonly AccessTools.FieldRef<Beam, float> BeamEvery = AccessTools.FieldRefAccess<Beam, float>("hitInterval");
        private static readonly AccessTools.FieldRef<ChaosBeam, bool> BeamMet = AccessTools.FieldRefAccess<ChaosBeam, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ChaosBeam, float> BeamSec = AccessTools.FieldRefAccess<ChaosBeam, float>("attackDuration");
        // His other arrows, at his balls of wind and of his rail, spin at the first wizard and burst. Which of them that is was chance on every screen: with three wizards at his side
        // the second and the third arrow burst at him on the host, the first and the second on both guests, and the third, which was gone on the host, flew on to
        // its ball and burst there, up to 7 units from any that the host had (playthrough-rush 2026-12-29_03-16-23, 314.3 s). So they have numbers too.
        private static readonly ArrowNumbers _singles = new ArrowNumbers();
        private static int _fan = -1; // arrows of the fan that is being shot so far, -1 = none is
        private static bool _inArena, _applying;
        private static byte _trapsWay; // of the trap that goes off now by the host's word, see Heading
        private static int _erasedFrame = -10; // when an eraser last took a wizard here and sent the second one on
        private static int _count, _lost;
#if DEBUG
        internal static bool NoShotComes; // guest: the shot of an enemy's state never comes to where the host's touched, as if it were late
        internal static bool OnlyTheTestsTornado; // host: a tornado of the air boss that touches somebody by itself goes on as if it had not
        internal static bool TornadoComesTooLate; // guest: the word about it finds the copy's dash over, see ShowState
        internal static bool TornadoWaited; // guest: a word about it was here before that tornado, or before the end of its dash if it comes too late
        internal static float ShotEndedAside = -1f; // how far from the host's place the last shot of an enemy's state ended, -1: none
#endif
        private static float _nextLog, _nextSearch;
        private static readonly RepeatedNews _news = new RepeatedNews(new[] { 0.03f, 0.1f }); // of arrows
        private const int MostWaiting = 64; // a fan of seven arrows touches four wizards at most
        private const float SearchSec = 0.05f; // while a touch waits for an attack that is not here yet

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.HandleAhead(MsgType.AttackTouch, (from, data) =>
            {
                var touch = AttackTouchWire.Read(data);
                if (touch.Arrow > 0 && !_news.IsNew(touch.Number)) return;
                _waiting.Add(new Waiting { Touch = touch, Since = Time.time }, Time.time);
                _nextSearch = 0f;
            });
            Pump.Add(651, "attack touches", () => // the news is delivered at 650
            {
                _news.Repeat(Time.unscaledTime, message => NetManager.SendMsg(MsgType.AttackTouch, message, DeliveryMode.Unreliable));
                Tick();
            });
        }

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_arrows, (arrow, _) => arrow == null);
            GoneThings.Sweep(_balls, (ball, _) => ball == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(AttackTouchSync), name);
            h.Patch(Announce, prefix: Own(nameof(AnnouncePrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(VortexTrap), "CreateVacuumShot"), prefix: Own(nameof(TrapShoots)));
            h.Patch(AccessTools.Method(typeof(GaleBlast), "CreateAllMultiShots"), prefix: Own(nameof(FanBegins)), finalizer: Own(nameof(FanOver)));
            h.Patch(AccessTools.Method(typeof(WindArcherChargedArrow), "Release"), postfix: Own(nameof(Released)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossWindArrowBallState), "OnEnter"), prefix: Own(nameof(ShootsAnew)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossAirRailState), "OnEnter"), prefix: Own(nameof(ShootsAnew)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossChaosBallState), "OnEnter"), prefix: Own(nameof(ThrowsAnew)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossChaosBallState), "CreateChaosBall"), postfix: Own(nameof(BallMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossChaosBallState), "ReleaseAllChaos"), postfix: Own(nameof(BallsLetGo)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosBall), "ResetSubProjList"), prefix: Own(nameof(LetsGoOnce)), finalizer: Own(nameof(BackOnRing)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosBall), "OnTargetHit"), prefix: Own(nameof(HuntFromTheMiddle)), finalizer: Own(nameof(BackOnRing)));
        }

        private static void ShootsAnew(Enemy.SkillState __instance) => _singles.Begins(__instance.skillID ?? "");

        private static void ThrowsAnew(FinalBoss.FinalBossChaosBallState __instance)
        {
            _thrower = __instance;
            _balls.Clear();
            _ballsMade = _ballsLetGo = 0;
        }

        private static void BallsLetGo() => _ballsLetGo = _ballsMade; // he makes the next ones after that

        private static void BallMade(FinalBoss.FinalBossChaosBallState __instance)
        {
            var ball = Newest(__instance);
            if (NetManager.IsConnected && ball != null && ball.attackBox != null) _balls[ball.attackBox] = ++_ballsMade;
        }

        // A chaos ball that ends sends the small ones around it off. A wizard that the last boss's ball touches ends those that he still has in his hands.
        // Two wizards touched in one frame ended them twice, as the game takes a thing away only at the end of the frame: the small ones then flew off another
        // way, with a second throw of the dice, at a quarter of their speed. On the host the two touches came in two steps, on the guest in one frame, and
        // the small balls flew 69 and 98 degrees another way (playthrough-air 2026-12-28_07-58-39, 1175.9 s). So they are sent off once.
        // Their way also depends on where they are. As the game makes one it lies in the middle, and in its first update it goes to its ring: the
        // host's were sent off before that, the guest's after it. On the ring too: each screen's goes round by its own frames, and those of four balls that had
        // flown to their end left up to 23 degrees another way (attack-meets 2026-12-28_09-59-50, 646.1 s). So the way is taken as from the middle
        // everywhere, and each leaves from where it is seen.
        private static readonly List<KeyValuePair<Transform, Vector3>> _onRing = new List<KeyValuePair<Transform, Vector3>>();

        private static bool LetsGoOnce(ChaosBall __instance)
        {
            if (!NetManager.IsConnected || !(Small(__instance) is List<ChaosBall> small)) return true;
            for (int i = 0; i < small.Count; i++)
                if (small[i] != null && Homes(small[i])) return false;
            FromTheMiddle(__instance, small);
            return true;
        }

        // One that touches somebody sends them off after that one, by itself and before it ends. That was left out above: ten small balls of a pair that had flown set off 10 to 99 degrees
        // another way on the guests (last-boss-3 2027-01-01_04-19-01, 44.4 s). Of a pair that had just been made, and still had no ring, they went alike in every run.
        private static void HuntFromTheMiddle(ChaosBall __instance, Entity __0, bool ___targetHit)
        {
            if (!NetManager.IsConnected || ___targetHit || __0 == null || __0 is Destructible || !(Small(__instance) is List<ChaosBall> small)) return;
            if (!small.Exists(one => one != null && Homes(one))) FromTheMiddle(__instance, small);
        }

        private static void FromTheMiddle(ChaosBall big, List<ChaosBall> small)
        {
            for (int i = 0; i < small.Count; i++)
            {
                if (small[i] == null) continue;
                var one = small[i].transform;
                _onRing.Add(new KeyValuePair<Transform, Vector3>(one, one.position));
                one.position = big.transform.position;
            }
        }

        private static void BackOnRing()
        {
            foreach (var one in _onRing) one.Key.position = one.Value;
            _onRing.Clear();
        }

        private static void FanBegins(GaleBlast __instance)
        {
            _fan = 0;
            ArrowEnds.FanOf(__instance);
            foreach (var gone in new List<Attack>(_arrows.Keys))
                if (gone == null || !Answers(gone)) _arrows.Remove(gone!);
        }

        private static void FanOver()
        {
            _fan = -1;
            ArrowEnds.FanOf(null);
        }

        // The fan releases its arrows one by one, in the same order on every screen.
        private static void Released(WindArcherChargedArrow __instance)
        {
            if (__instance.attackBox == null) return;
            bool ofFan = _fan >= 0 && NetManager.IsConnected && _fan < ArrowNumbers.Single - 1;
            int number = ofFan ? ++_fan : NetManager.IsConnected && __instance.parentEntity is AirBoss ? _singles.Next(__instance.attackBox.atkInfo?.skillID ?? "") : 0;
            if (number > 0) _arrows[__instance.attackBox] = number;
            else _arrows.Remove(__instance.attackBox); // the game uses its arrows again, also for other attacks
            ArrowEnds.Released(__instance, number);
        }

        // Host. An arrow flies 40 units a second. One message lost, and the news came when it was gone (fault-lossy-5 2026-12-27, 84.5 s).
        internal static void TellArrow(AttackTouch touch) =>
            NetManager.SendMsg(MsgType.AttackTouch, _news.Add(number =>
            {
                touch.Number = number;
                return AttackTouchWire.Write(touch);
            }, Time.unscaledTime), DeliveryMode.Unreliable);

        private static void OnSceneLoaded(string scene)
        {
            _inArena = scene == Arena;
            _news.StopRepeating();
            Clear();
        }

        private static void ForgetGone()
        {
            if (_caughtBy == null) _caughtBy = null; // Unity's null: the tornado is over, and named here it would stay in memory with its caster
        }

        private static void OnSessionEnd()
        {
            if (_guesses.Any) Plugin.Log.LogInfo($"[AttackTouch] given to the nearest of several in this session: {_guesses}");
            _guesses.Clear();
            _news.Clear();
            Clear();
            _nextSearch = 0f;
#if DEBUG
            ShotEndedAside = -1f;
            NoShotComes = OnlyTheTestsTornado = TornadoComesTooLate = TornadoWaited = false;
#endif
        }

        private static void Clear()
        {
            _waiting.Clear();
            _touched.Clear();
            _stateTouched.Clear();
            _caughtBy = null;
            _caughtWith = 0;
            _arrows.Clear();
            _singles.Clear();
            _balls.Clear();
            _thrower = null;
        }

        private static void TrapShoots(ref Vector2 __0)
        {
            if (_trapsWay == 0) return;
            Heading.Read(_trapsWay, out float x, out float y);
            __0 = new Vector2(x, y);
        }

        // As VortexTrap.OnTargetHit reckons it.
        private static byte WayTo(VortexTrap trap, Player wizard)
        {
            Vector2 way = wizard.transform.position - trap.transform.position;
            return Heading.Of(way.x, way.y);
        }

        private static bool AnnouncePrefix(Attack __instance, Entity __1)
        {
            if (_applying || !NetManager.IsConnected || WindShurikens.Owns(__instance)) return true;
            if (!(__1 is Player wizard)) return MetAThing(__instance, __1);
            _arrows.TryGetValue(__instance, out int arrow);
            int owner = 0, id = -1;
            byte state = 0;
            Type? kind = null;
            if (arrow == 0 && (TryState(__instance, out kind, out id, out state) || TryEndedRoll(__instance, out id, out state))) owner = id + 1;
            else if (!_inArena && arrow == 0 && TrapOf(__instance) == null || !Answers(__instance)) return true;
            if (!NetManager.IsHost) return false;
#if DEBUG
            if (OnlyTheTestsTornado && kind == typeof(AirBoss.AirBossTornadoDashState)) return false;
#endif
            if (owner == 0)
            {
                if (JustTouched(__instance, wizard.playerID)) return true;
                Note(__instance, wizard.playerID);
            }
            else if (kind != typeof(Cyclops.CyclopsAttackState)) // every hit of the beam counts
            {
                if (TouchedBefore(owner, state, wizard.playerID)) return true;
            }
            if (owner == 0 && arrow == 0 && TrapOf(__instance) is VortexTrap trap) state = WayTo(trap, wizard);
            Vector2 at = __instance.transform.position;
            var touch = new AttackTouch
            {
                Slot = (byte)wizard.playerID, X = at.x, Y = at.y, Skill = __instance.atkInfo.skillID, Arrow = (byte)arrow,
                Owner = (ushort)owner, State = state, Number = (ushort)(arrow == 0 && owner == 0 ? NumberOf(__instance) : kind == typeof(AirBoss.AirBossTornadoDashState) ? DashOf(id, __instance) : 0)
            };
            if (_balls.ContainsKey(__instance)) touch.State = WireFit.Byte("balls let go", _ballsLetGo);
            if (arrow == 0) NetManager.SendMsg(MsgType.AttackTouch, AttackTouchWire.Write(touch));
            else TellArrow(touch);
            _count++;
#if DEBUG
            if (owner != 0) AutoTest.CoverageProbe.Hit("feature.AttackTouchSync");
#endif
            return true;
        }

        // An enemy's attack has met something that is no wizard: false if the state goes on by the host's word, on a guest.
        private static bool MetAThing(Attack attack, Entity? met)
        {
            bool isHelper = met != null && !(met is Destructible);
            if (TryState(attack, out var kind, out int id, out byte state))
            {
                if (!ByAnything.Contains(kind!) && !(isHelper && ByHelpers.Contains(kind!))) return true;
            }
            else if (!isHelper || !TryEndedRoll(attack, out id, out state)) return true;
            if (!NetManager.IsHost) return false;
            int owner = id + 1;
            if (kind != typeof(Cyclops.CyclopsAttackState) && TouchedBefore(owner, state, NetManager.MaxSlots)) return true;
            Vector2 at = attack.transform.position;
            NetManager.SendMsg(MsgType.AttackTouch, AttackTouchWire.Write(new AttackTouch
            {
                Slot = AttackTouchWire.Thing, X = at.x, Y = at.y, Skill = attack.atkInfo.skillID, Owner = (ushort)owner, State = state
            }));
            _count++;
            return true;
        }

        private static bool TouchedBefore(int owner, byte state, int slot)
        {
            long key = ((long)owner * 256 + state) * (NetManager.MaxSlots + 1) + slot;
            if (_stateTouched.TryGetValue(key, out float last) && Time.time - last < AgainSec) return true;
            _stateTouched[key] = Time.time;
            return false;
        }

        /// <summary>
        /// Whether this is the attack of an enemy's present state that goes on differently once it has touched somebody: which
        /// class of state (States), of which enemy, and the number of the state.
        /// </summary>
        internal static bool TryState(Attack attack, out Type? kind, out int id, out byte state)
        {
            kind = null;
            id = -1;
            state = 0;
            if (attack.atkInfo?.skillID == null || attack.atkInfo.skillCategory?.Contains("Player") != false) return false;
            return TryState(attack.entityCollisionEventHandlers, ref kind, ref id, ref state)
                || TryState(attack.attackCollisionEventHandlers, ref kind, ref id, ref state);
        }

        private static bool TryState(Delegate? handlers, ref Type? kind, ref int id, ref byte state)
        {
            if (handlers == null || !MayBeOfState(handlers)) return false;
            foreach (var one in handlers.GetInvocationList())
            {
                if (!(FsmOfPresent(one) is FSM fsm) || !EnemyStateSync.StateNumber(fsm, out id, out state)) continue;
                kind = one.Method.DeclaringType;
                return true;
            }
            return false;
        }

        // Null: not a handler of States, or its state is over. Some stay with the enemy's attack after that.
        private static FSM? FsmOfPresent(Delegate one)
        {
            var type = one.Method.DeclaringType;
            if (one.Target == null || type == null || !States.ContainsKey(type)) return null;
            if (!Fsms.TryGetValue(type, out var field)) Fsms[type] = field = AccessTools.Field(type, "fsm");
            return field.GetValue(one.Target) is FSM fsm && ReferenceEquals(fsm.currentState, one.Target) ? fsm : null;
        }

        // The game's Mono keeps the handlers of an event as a chain. The list of them is an array anew with every touch, and most
        // attacks have none that matters here.
        private static readonly FieldInfo? Before = AccessTools.Field(typeof(MulticastDelegate), "prev");

        private static bool MayBeOfState(Delegate handlers)
        {
            if (Before == null) return true;
            for (Delegate? one = handlers; one != null; one = (Delegate?)Before.GetValue(one))
                for (var type = one.Target?.GetType(); type != null; type = type.BaseType)
                    if (States.ContainsKey(type)) return true;
            return false;
        }

        // The state that the touch is about, while the enemy's copy here is in it.
        private static IState? StateHere(AttackTouch touch) =>
            touch.Owner > 0 && EnemyStateSync.TryGetEnemy(touch.Owner - 1, out var enemy) && enemy.fsm != null
            && EnemyStateSync.StateNumber(enemy.fsm, out _, out byte state) && state == touch.State ? enemy.fsm.currentState : null;

        private static readonly FieldInfo Struck = AccessTools.Field(typeof(ThunderRogue.ThunderRogueLightningMoveState), "delayCompleted");
        private static readonly MethodInfo StrikeHit = AccessTools.Method(typeof(ThunderRogue.ThunderRogueTeleStrikeState), "OnTargetHit");
        private static readonly FieldInfo MoveOver = AccessTools.Field(typeof(ThunderRogue.ThunderRogueLightningMoveState), "moveCompleted");
        private static readonly FieldInfo HasHit = AccessTools.Field(typeof(ThunderRogue.ThunderRogueTeleStrikeState), "targetHit");
        private static readonly FieldInfo EndPicture = AccessTools.Field(typeof(ThunderRogue.ThunderRogueLightningMoveState), "endAnimName");

        // The rogue's strike is over after 0.05 s, so its attack was gone before it was found. The state itself goes on for longer,
        // and takes a touch at any time after he has struck out. The picture of the first stab comes as the move ends, though. After that he had
        // crouched here instead, and as both screens count the pictures (EnemyPictures), each later stab looked to where the host's one before
        // it had (attack-meets 2026-12-28_07-43-09, 28.6 s).
        private static bool StrikeOn(ThunderRogue.ThunderRogueTeleStrikeState strike, AttackTouch touch)
        {
            if (!(bool)Struck.GetValue(strike) || !(Met(touch) is Entity met)) return false;
            bool isFirst = !(bool)HasHit.GetValue(strike);
            StrikeHit.Invoke(strike, new object[] { met });
            if (isFirst && (bool)HasHit.GetValue(strike) && (bool)MoveOver.GetValue(strike))
                Chaos.AnimatorExtensions.AnimationExtension.PlayDirectional(strike.parent.anim, (string)EndPicture.GetValue(strike), -1, 1f);
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.AttackTouchSync");
#endif
            return true;
        }

        // A blob rolls in its own body. The shot that stuns it and the wizard that it touches can come in one step of the physics: it is in Hurt already and
        // bounces off all the same, with another picture. Its handler stays with its attack for good, so the game notes such a touch, and the
        // host names the state in which it was by then (playthrough-air 2026-12-28_07-58-39, 140.7 s, and -loop 07-03-33, 76.0 s).
        private static readonly FieldInfo Rolls = AccessTools.Field(typeof(BlobRoller.BlobRollState), "rollStarted");
        private static readonly FieldInfo RollHasHit = AccessTools.Field(typeof(BlobRoller.BlobRollState), "targetHit");
        private static readonly MethodInfo RollHit = AccessTools.Method(typeof(BlobRoller.BlobRollState), "OnTargetHit");

        private static bool TryEndedRoll(Attack attack, out int id, out byte state)
        {
            id = -1;
            state = 0;
            var handlers = attack.entityCollisionEventHandlers;
            if (handlers == null || !MayBeOfState(handlers)) return false;
            foreach (var one in handlers.GetInvocationList())
                if (one.Target is BlobRoller.BlobRollState roll && roll.parent != null && roll.parent.fsm != null && roll.parent.fsm.currentStateName == "Hurt" && !(bool)RollHasHit.GetValue(roll))
                    return EnemyStateSync.StateNumber(roll.parent.fsm, out id, out state);
            return false;
        }

        // Guest: false if the touch is about a state that has a touch of its own.
        private static bool ShowEndedRoll(AttackTouch touch)
        {
            if (!(StateHere(touch) is IState now) || now is BlobRoller.BlobRollState || !EnemyStateSync.TryGetEnemy(touch.Owner - 1, out var enemy)
                || !(enemy is BlobRoller) || !enemy.fsm.HasState("Attack") || !(enemy.fsm.GetState("Attack") is BlobRoller.BlobRollState roll) || !(Met(touch) is Entity met)) return false;
            RollHit.Invoke(roll, new object[] { met });
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.AttackTouchSync");
#endif
            return true;
        }

        // The air boss dashes more than once in one state, each time with a tornado of its own. His second one touched a wizard on the host just as it came out, and on the guest that word met the
        // first one, which was going out at the same place: the copy took itself for done and never made the second. A tornado that nobody saw there struck both wizards for 0.4 s
        // (own-kicks 2026-12-29_18-36-37, 72.2 s; the copy was 0.09 s behind, as it often is).
        internal static readonly AccessTools.FieldRef<Boss.BossDashSkillState, int> DashesCounted = AccessTools.FieldRefAccess<Boss.BossDashSkillState, int>("dashCounter");
        internal static readonly AccessTools.FieldRef<Boss.BossDashSkillState, bool> DashGoes = AccessTools.FieldRefAccess<Boss.BossDashSkillState, bool>("dashStarted");
        internal static readonly AccessTools.FieldRef<AirBoss.AirBossTornadoDashState, Tornado> TornadoNow = AccessTools.FieldRefAccess<AirBoss.AirBossTornadoDashState, Tornado>("currentTD");

        private static Attack? _caughtBy; // host: the tornado that touched somebody last, and what was said of it
        private static ushort _caughtWith;

        // Host. 0: its dash is over, and it had touched nobody. The second wizard that one tornado touches is told with the same dash as the first: that word had none, waited for nothing,
        // and ended the copy's attack with the first tornado before the second was out (own-kicks 2026-12-29_22-50-46, 22.7 s: both wizards were touched in one frame).
        private static ushort DashOf(int id, Attack attack)
        {
            if (!EnemyStateSync.TryGetEnemy(id, out var enemy) || !(enemy.fsm.currentState is AirBoss.AirBossTornadoDashState dash)) return 0;
            _caughtWith = AttackTouchWire.DashToTell(dash.exitQueued, ReferenceEquals(attack, _caughtBy) ? _caughtWith : (ushort)0, DashesCounted(dash), DashGoes(dash), TornadoNow(dash) != null);
            _caughtBy = attack;
            return _caughtWith;
        }

        // Guest: false while the tornado of that dash is still to come, or the dash itself, if the host's had begun.
        private static bool IsItsTornadoOut(Waiting next)
        {
            if (next.Touch.Number == 0 || !(StateHere(next.Touch) is AirBoss.AirBossTornadoDashState dash)) return true;
            if (dash.exitQueued) return true;
            var tornado = TornadoNow(dash);
            bool isStillToCome = AttackTouchWire.IsStillToCome(next.Touch.Number, DashesCounted(dash), DashGoes(dash), tornado != null);
#if DEBUG
            // Only until that dash is over: a word that comes so late finds the next one still to come.
            if (TornadoComesTooLate && tornado != null && AttackTouchWire.NumberIn(next.Touch.Number) == AttackTouchWire.DashOf(DashesCounted(dash), DashGoes(dash))) isStillToCome = true;
            TornadoWaited |= isStillToCome;
#endif
            if (isStillToCome) return false;
            // Also if it is the next one already: the host's boss made none after his touch, so this one takes its place.
            if (tornado != null && AttackTouchWire.NumberIn(next.Touch.Number) <= AttackTouchWire.DashOf(DashesCounted(dash), DashGoes(dash)) && !ReferenceEquals(next.Found, tornado.attackBox))
            {
                next.Found = tornado.attackBox;
                next.FoundAt = Time.time;
            }
            return true;
        }

        // The copy of this state's attack here, once it has come to where the host's touched.
        private static bool ShowState(Waiting next, Attack[] attacks)
        {
            var touch = next.Touch;
            if (StateHere(touch) is ThunderRogue.ThunderRogueTeleStrikeState strike) return StrikeOn(strike, touch);
            if (ShowEndedRoll(touch)) return true;
            if (!IsItsTornadoOut(next)) return false;
            // The copy's has caught somebody already: the state goes on no differently for the next one, and what else is still in sight of its tornadoes is not to be moved.
            if (touch.Number > 0 && StateHere(touch) is AirBoss.AirBossTornadoDashState caught && caught.exitQueued) return true;
            // The copy still winds up: as that ends it would put the picture of the roll over the one of the bounce (playthrough-air 2026-12-28_07-58-39, 621.4 s).
            if (StateHere(touch) is BlobRoller.BlobRollState roll)
            {
                if (!(bool)Rolls.GetValue(roll)) return false;
                EnemyStateSync.SoundOfTheRoll(roll); // the bounce can come before the copy's first step of the roll
            }
            if (next.Found == null || !(touch.Owner == _ending ? IsOf(next.Found, touch) : Is(next.Found, touch)))
            {
                next.Found = null;
                foreach (var attack in attacks)
                    if (attack != null && Is(attack, touch))
                    {
                        next.Found = attack;
                        next.FoundAt = Time.time;
                        break;
                    }
                if (next.Found == null && touch.Owner == _ending) next.Found = NotOutYet(touch);
            }
            var found = next.Found;
            var wizard = WizardOf(touch);
            bool thing = AttackTouchWire.IsThing(touch);
            if (found == null || wizard == null && !thing || !TryState(found, out var kind, out _, out _)) return false;
            Vector2 aside = new Vector2(touch.X, touch.Y) - (Vector2)found.transform.position;
            // A shot flies on to where the host's touched. Within reach was enough for it too, and the rogue's shuriken burst up to two units in front of
            // the wizard (attack-meets-1 2026-12-28_22-39-49, 32.8 s).
            var shot = found.GetComponentInParent<Projectile>();
            bool isOver = touch.Number > 0 && StateHere(touch) is AirBoss.AirBossTornadoDashState over && !over.exitQueued
                && AttackTouchWire.IsDashOver(touch.Number, DashesCounted(over), DashGoes(over), TornadoNow(over) != null);
            if (touch.Owner != _ending && (shot != null ? HasToCome(shot, aside, Time.time - next.FoundAt)
                : !isOver && !AttackTouchWire.IsDue(aside.x, aside.y, Reach, Time.time - next.FoundAt, States[kind!]))) return false;
            if (shot != null) PutThere(shot, aside);
#if DEBUG
            if (shot != null) ShotEndedAside = Vector2.Distance(found.transform.position, new Vector2(touch.X, touch.Y));
#endif
            // The air boss leaves its tornado where it touched.
            if (kind == typeof(AirBoss.AirBossTornadoDashState) && found.GetComponentInParent<Tornado>() is Tornado tornado)
            {
                BodyMoves.By(tornado.transform, tornado.rigidbody2D, aside);
                // The dash can be over here while the word waited for the tornado to come there. The state has let go of it then, and it went out instead of striking on for
                // 0.4 s as on the host (own-kicks 2026-12-29_18-43-33, 73.3 s). With it back in hand OnTargetHit keeps it.
                if (touch.Number > 0 && StateHere(touch) is AirBoss.AirBossTornadoDashState dash && !dash.exitQueued)
                {
                    if (TornadoNow(dash) == null)
                    {
                        TornadoNow(dash) = tornado;
                        if (tornado.AttackComplete) tornado.anim.Play("Spin", -1, 0f);
                    }
                    // He slides from here on, as on the host, and does not stand in the pose for the next dash.
                    if (isOver && AttackTouchWire.HadSetOff(touch.Number)) DashGoes(dash) = true;
                }
            }
            if (wizard != null) Apply(found, wizard);
            else MeetAThing(found, touch);
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.AttackTouchSync");
#endif
            return true;
        }

        // Whom the touch is about: a wizard, or the helper nearest to the place. That one may be gone here already, and then the enemy itself stands in for it: what
        // these states ask of it is that it is no crate, where it is, and whether it can be pulled along.
        private static Entity? Met(AttackTouch touch)
        {
            if (!AttackTouchWire.IsThing(touch)) return WizardOf(touch);
            if (!EnemyStateSync.TryGetEnemy(touch.Owner - 1, out var enemy)) return null;
            var at = new Vector2(touch.X, touch.Y);
            Entity nearest = enemy;
            float least = HelperReach;
            void Look(Entity? one)
            {
                if (one == null) return;
                float far = Vector2.Distance(one.transform.position, at);
                if (far < least) { least = far; nearest = one; }
            }
            foreach (var decoy in IceDecoys.Here) Look(decoy);
            foreach (var puppet in EnemyStateSync.Puppets)
                if (puppet != null && puppet.Entity != null && WizardHelpers.IsOne(puppet.Entity)) Look(puppet.Entity);
            return nearest;
        }

        // Which crate it was does not matter to these states, and it may be gone here. What else listens to the attack is left alone.
        private static void MeetAThing(Attack attack, AttackTouch touch)
        {
            foreach (var handlers in new Delegate?[] { attack.attackCollisionEventHandlers, attack.entityCollisionEventHandlers })
            {
                if (handlers == null) continue;
                foreach (var one in handlers.GetInvocationList())
                    if (FsmOfPresent(one) != null && ByAnything.Contains(one.Method.DeclaringType)) one.DynamicInvoke(new object?[] { null });
                    else if (FsmOfPresent(one) != null && ByHelpers.Contains(one.Method.DeclaringType) && Met(touch) is Entity met) one.DynamicInvoke(new object?[] { met }); // nobody: whose attack it is has died here
            }
        }

        // The state of the copy ends now, and it has not jumped yet: until then the game keeps the attack of a blob or a mimic switched off, and such a one is
        // not among those that are looked for. So the bounce was missing all the same (attack-meets 2026-12-28_12-19-07, 86.7 s).
        private static Attack? NotOutYet(AttackTouch touch)
        {
            if (!EnemyStateSync.TryGetEnemy(touch.Owner - 1, out var enemy)) return null;
            foreach (var attack in enemy.GetComponentsInChildren<Attack>(true))
                if (IsOf(attack, touch)) return attack;
            return null;
        }

        private static bool Is(Attack attack, AttackTouch touch) => attack.gameObject.activeInHierarchy && IsOf(attack, touch);

        private static bool IsOf(Attack attack, AttackTouch touch) =>
            TryState(attack, out _, out int id, out byte state)
            && id + 1 == touch.Owner && state == touch.State && attack.atkInfo.skillID == touch.Skill;

        // An enemy's attack that does something of its own when it touches somebody.
        private static bool Answers(Attack attack) =>
            attack.atkInfo?.skillID != null && attack.atkInfo.skillCategory?.Contains("Player") == false
            && (attack.entityCollisionEventHandlers != null || attack.attackCollisionEventHandlers != null);

        private static long Key(Attack attack, int slot) => (long)attack.GetInstanceID() * NetManager.MaxSlots + slot;

        private static bool JustTouched(Attack attack, int slot) =>
            _touched.TryGetValue(Key(attack, slot), out float at) && Time.time - at < AgainSec;

        private static void Note(Attack attack, int slot) => _touched[Key(attack, slot)] = Time.time;

        /// <summary>The game's pool hands this attack out anew: what it has touched was in the use before.</summary>
        internal static void UsedAgain(Attack attack)
        {
            for (int slot = 0; slot < NetManager.MaxSlots; slot++) _touched.Remove(Key(attack, slot));
        }

        private static void Tick()
        {
            if (_count + _lost > 0 && Time.unscaledTime >= _nextLog)
            {
                _nextLog = Time.unscaledTime + LogEverySec;
                Plugin.Log.LogInfo($"[AttackTouch] {(NetManager.IsHost ? "sent" : "shown")} {_count}, no such attack here {_lost}");
                _count = _lost = 0;
            }
            if (_waiting.Count == 0) return;
            // The next touch may be about the second eraser, which can touch somebody at once. It is found only once it has
            // started. Looked for among the attacks of before, such a touch went to the eraser that had just taken its wizard,
            // and a third one was missing here.
            if (Time.frameCount - _erasedFrame < 2) return;
            // Some of an enemy's attacks last a tenth of a second: in every frame while it is in that state.
            bool search = _waiting.Has(next => next.Touch.Owner > 0 && next.Touch.Arrow == 0 && next.Found == null
                    && StateHere(next.Touch) is IState state && !(state is ThunderRogue.ThunderRogueTeleStrikeState))
                || Time.unscaledTime >= _nextSearch && _waiting.Has(next => next.Touch.Arrow == 0)
                || _waiting.Has(next => next.Later is Attack one && (one == null || !IsTooEarly(one)));
            if (search) _nextSearch = Time.unscaledTime + SearchSec;
            _attacks = search ? UnityEngine.Object.FindObjectsOfType<Attack>() : NoAttacks; // slow
            // In the order of the host: the second eraser exists only once the first has touched, so it is found a frame later.
            _waiting.Show(Time.time, ShowOne, Missed, () => _erasedFrame == Time.frameCount);
            _attacks = NoAttacks;
        }

        private static readonly Attack[] NoAttacks = new Attack[0];
        private static Attack[] _attacks = NoAttacks; // those here now, while a touch looks for its own

        // The guard for the next attack of which several fly side by side: one that the word does not name by its number, while more than one could be meant. His erasers and his thrown
        // swords were found only as one took hold of the wrong wizard. A skill that stands here often wants a number (NumberOf), if it matters which one it is.
        private static readonly GuessCount _guesses = new GuessCount();

        private static int _ending; // Owner of the touches whose state ends in this moment, 0: none

        /// <summary>
        /// Guest: this enemy's state is about to end, by a blow or by itself. What it touched before that comes first, wherever the copy is: a blob that was hit in
        /// the frame in which it bounced off a wizard did not bounce on two guests (playthrough-earth 2026-12-28_11-06-13, 82.3 s). And a touch often ends the state
        /// on the host: the rogue's shuriken was still on its way to the place here as the next state came, and flew on through the wizard to the wall
        /// (attack-meets-1 2026-12-29_01-03-04, 32.6 s).
        /// </summary>
        internal static void ShowBeforeEnd(int enemy)
        {
            if (!_waiting.Has(next => next.Touch.Owner == enemy + 1 && StateHere(next.Touch) != null)) return;
            _ending = enemy + 1;
            _attacks = UnityEngine.Object.FindObjectsOfType<Attack>();
            try { _waiting.Show(Time.time, ShowOne, Missed); }
            finally
            {
                _ending = 0;
                _attacks = NoAttacks;
            }
        }

        private static VortexTrap? TrapOf(Attack attack)
        {
            var trap = attack.GetComponentInParent<VortexTrap>();
            return trap != null ? trap : null;
        }

        private static readonly AccessTools.FieldRef<VortexTrap, bool> TrapIsReady = AccessTools.FieldRefAccess<VortexTrap, bool>("warmupCompleted");

        private static bool ShowOne(Waiting next)
        {
            var touch = next.Touch;
            if (_ending != 0 && (touch.Owner != _ending || touch.Arrow > 0)) return false;
            if (!(AttackTouchWire.IsEnd(touch) ? ArrowEnds.Show(touch) : touch.Arrow > 0 ? ShowArrow(touch) : touch.Owner > 0 ? ShowState(next, _attacks) : Show(next, _attacks))) return false;
            _count++;
            _nextSearch = 0f; // it may have made the one that the next touch is about
            return true;
        }

        private static void Missed(Waiting next)
        {
            var touch = next.Touch;
            _lost++;
            ThrottledLog.Info("attack-touch", $"[AttackTouch] No {touch.Skill}{(touch.Arrow > 0 ? " arrow " + touch.Arrow : "")} near ({touch.X:F1}, {touch.Y:F1}) for P{touch.Slot}{(touch.Owner > 0 && touch.Arrow == 0 ? ", " + StateNow(touch) : "")}", burst: 5);
        }

        private static string StateNow(AttackTouch touch) =>
            !EnemyStateSync.TryGetEnemy(touch.Owner - 1, out var enemy) || enemy.fsm == null || !EnemyStateSync.StateNumber(enemy.fsm, out _, out byte state)
                ? $"enemy {touch.Owner - 1} is not here" : $"enemy {touch.Owner - 1} touched in state {touch.State}, now in {state} ({enemy.fsm.currentStateName})";

        private static Player? WizardOf(AttackTouch touch)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && touch.Slot < wizards.Length ? wizards[touch.Slot] : null;
            return wizard != null && wizard.hurtBoxTransform != null ? wizard : null;
        }

        // The arrow with this number, once it has come to the place where the host's touched. From there both go on alike.
        private static bool ShowArrow(AttackTouch touch)
        {
            var wizard = WizardOf(touch);
            if (wizard == null) return false;
            Attack? arrow = null;
            Projectile? shot = null;
            float least = Reach;
            bool there = false;
            foreach (var one in _arrows)
            {
                if (one.Value != touch.Arrow || one.Key == null || !Answers(one.Key) || one.Key.atkInfo.skillID != touch.Skill
                    || JustTouched(one.Key, touch.Slot)) continue;
                var flying = one.Key.GetComponentInParent<Projectile>();
                if (flying == null || !flying.gameObject.activeInHierarchy) continue;
                Vector2 left = new Vector2(touch.X, touch.Y) - (Vector2)one.Key.transform.position, way = flying.moveVector.normalized;
                bool isThere = AttackTouchWire.IsThere(left.x, left.y, way.x, way.y, flying.moveSpeed * Time.deltaTime, out float beside);
                if (beside >= least) continue;
                least = beside;
                arrow = one.Key;
                shot = flying;
                there = isThere;
            }
            if (arrow == null || shot == null || !there) return false;

            Note(arrow, touch.Slot);
            PutThere(shot, new Vector2(touch.X, touch.Y) - (Vector2)arrow.transform.position);
            Apply(arrow, wizard);
            return true;
        }

        private static bool HasToCome(Projectile shot, Vector2 left, float waited)
        {
#if DEBUG
            if (NoShotComes) return true;
#endif
            Vector2 way = shot.moveVector.normalized;
            return AttackTouchWire.MustCome(left.x, left.y, way.x, way.y, shot.moveSpeed * Time.deltaTime, waited);
        }

        private static void PutThere(Projectile shot, Vector2 left)
        {
            Vector3 to = shot.transform.position + (Vector3)left;
            if (shot.rigidbody2D != null) shot.rigidbody2D.position = to;
            shot.transform.position = to;
        }

        private static void Apply(Attack attack, Player wizard)
        {
            _applying = true;
            try { Announce.Invoke(attack, new object?[] { wizard.hurtBoxTransform.GetComponent<Collider2D>(), wizard }); }
            finally { _applying = false; }
        }

        private static bool Show(Waiting next, Attack[] attacks)
        {
            var touch = next.Touch;
            var wizard = WizardOf(touch);
            if (wizard == null || !AttackTouchWire.HasLetGo(touch, _ballsLetGo)) return false;
            var at = new Vector2(touch.X, touch.Y);
            Attack? nearest = null, held = null;
            float least = Reach, leastHeld = Reach;
            bool isIt = false;
            int near = 0;
            foreach (var attack in attacks)
            {
                if (attack == null || !attack.isActiveAndEnabled || !Answers(attack) || attack.atkInfo.skillID != touch.Skill || JustTouched(attack, touch.Slot)) continue;
                int number = NumberOf(attack);
                // The small balls around a ball have its skill and no number. As one of them touched a wizard, the word went to a big one that had flown past him: it
                // ended 18 units before the host's, which could still hurt somebody there (boss-sync-last3 2026-12-28_19-10-09, 10.5 s).
                // And a small one ends by its touch: it is the one that the host names, or none (NumberOf).
                if (!AttackTouchWire.MayBe(touch.Number, number, attack.GetComponentInParent<ChaosBall>() != null)) continue;
                bool same = touch.Number > 0 && number == touch.Number;
                float away = Away(attack, at, Time.time - next.Since);
                if (Held(attack))
                {
                    if (away < leastHeld) held = attack;
                    leastHeld = Mathf.Min(leastHeld, away);
                    continue;
                }
                if (away < Reach) near++;
                if (isIt ? !same || away >= least : !same && away >= least) continue;
                isIt = same;
                least = away;
                nearest = attack;
            }
            if (attacks.Length == 0) return false; // none were looked for in this frame
            next.Later = nearest == null ? held : IsTooEarly(nearest) || !isIt && MayBeAnother(next, nearest, least) ? nearest : null;
            if (nearest == null || next.Later is object) return false;
            if ((_balls.ContainsKey(nearest) || HuntsByItself(nearest)) && !BallIsThere(nearest, at, Time.time - next.Since))
            {
                next.Later = nearest;
                return false;
            }

            Note(nearest, touch.Slot);
            if (!isIt && near > 1)
                ThrottledLog.Info("attack-touch-guess", $"[AttackTouch] {touch.Skill} for P{touch.Slot} given to the nearest of {near} within reach; in this session: {_guesses.Add(touch.Skill)}", burst: 5);
            // The second eraser starts from here.
            var eraser = nearest.GetComponentInParent<ChaosEraser>();
            if (eraser != null)
            {
                eraser.transform.position += (Vector3)(at - (Vector2)nearest.transform.position);
                _erasedFrame = Time.frameCount;
            }
            _trapsWay = TrapOf(nearest) is object ? touch.State : (byte)0;
            // The last boss's rows of fire arcs come every tenth of a second on nearly the same lines, so the one found may be of the row before. All that its touch does
            // is a burst, and that was 5 to 6 units behind the wizard (playthrough-rush 2026-12-29_02-22-53, 433.3 s): it goes off where the host's did.
            var arc = nearest.GetComponentInParent<FireArc>();
            Vector3 flies = arc != null ? arc.transform.position : Vector3.zero;
            if (arc != null) arc.transform.position = new Vector3(at.x, at.y, flies.z);
            try { Apply(nearest, wizard); }
            finally
            {
                _trapsWay = 0;
                if (arc != null) arc.transform.position = flies;
            }
            return true;
        }

        // The number alone tells which ball it is, however far it is from there. The guest's boss was 0.17 s late: the word came at once and ended the ball 4.9 units
        // before the wizard, and its small ones flew off from there (boss-sync-last3 2026-12-28_21-07-58, 10.1 s). So it flies there first, as an arrow does.
        private static bool BallIsThere(Attack attack, Vector2 at, float waited)
        {
            var ball = attack.GetComponentInParent<ChaosBall>();
            if (ball == null) return true;
            Vector2 left = at - (Vector2)attack.transform.position;
            if (HasToCome(ball, left, waited)) return false;
            ball.transform.position += (Vector3)left;
            if (Small(ball) is List<ChaosBall> small)
                foreach (var one in small)
                    if (one != null) one.transform.position += (Vector3)left;
            return true;
        }

        // A small ball that has left its big one ends with its touch too, up to two units in front of the wizard if the word was here early. One that still
        // circles around the big one has no way of its own.
        private static bool HuntsByItself(Attack attack)
        {
            var ball = attack.GetComponentInParent<ChaosBall>();
            return ball != null && Homes(ball);
        }

        // The last boss's beams stay where they begin, and he sends them out quickly one after another. The word about the second was here before that was, and
        // went to the first, 1.6 units away: it burnt on for a third of a second after the host's, and the second one went out too early
        // (playthrough-loop 2026-12-28_09-57-30, 2196.3 s, both guests). So the host says which one it was.
        // One that is not it, or that has no number here, waits for a moment. By the place alone it did not go well either: the last boss's copy stood 0.7 units aside, and
        // the right beam was taken a quarter of a second late (attack-meets 2026-12-28_16-14-50, 754.6 s: 10 blows, 7 on the host).
        private const float SameBeam = 0.5f;

        private static bool MayBeAnother(Waiting next, Attack nearest, float away)
        {
            if (next.Touch.Number == 0 && nearest.GetComponentInParent<ChaosBeam>() == null) return false;
            if (next.Found == null)
            {
                next.Found = nearest;
                next.FoundAt = Time.time;
            }
            return !AttackTouchWire.IsDue(next.Touch.Number > 0 ? Reach : away, 0f, SameBeam, Time.time - next.FoundAt, ComeSec);
        }

        // The same on every screen: the order of the last boss's chaos balls, and what the dice say of his small balls, pillars, circles, beams, erasers and thrown swords (AttackDice). 0: it has none.
        // He sends out seven erasers side by side, and each that takes a wizard sends one on. The guest's boss was 0.1 s late, so the eraser sent on was nearer to the place
        // of the third touch than the one that had touched: another lane flew on than on the host (last-boss-3 2027-01-01_11-16-30, 60.9 s, both guests).
        private static int NumberOf(Attack attack)
        {
            if (_balls.TryGetValue(attack, out int ball)) return ball;
            MonoBehaviour? thing = attack.GetComponentInParent<ChaosBeam>();
            if (thing == null) thing = attack.GetComponentInParent<ChaosPillar>();
            if (thing == null) thing = attack.GetComponentInParent<ChaosCircle>();
            if (thing == null) thing = attack.GetComponentInParent<ChaosEraser>();
            // Three in a narrow fan. One that sticks goes on touching whoever is near, and each touch has its word. On two guests all three stuck in one wizard, on the host
            // one in each: two wizards did not see theirs, and then it went off on them (last-boss-3 2027-01-01_12-10-06, 67.9 s).
            if (thing == null) thing = attack.GetComponentInParent<ChaosSwordProjectile>();
            // Five fly close together, and the word about one went to the nearest: a ball ended 3.6 units before the host's, which flew on unseen (boss-sync-last1 2027-01-01_12-32-05, 13.0 s).
            // PropSync knows the shot by its dice and ended the right one too. Where it came first, or there was a second word, another one ended for it, up to 19 units too early (last-boss-3 2027-01-01_12-10-06, 61.4 s).
            if (thing == null) thing = attack.GetComponentInParent<ChaosBall>();
            return AttackTouchWire.NumberOfDice(thing == null ? 0 : AttackDice.SeedOf(thing));
        }

        // The host's chaos ball can touch somebody before the guest's boss has let go of his. That one must fly first: a touch
        // ends the whole attack, with the balls that were still to come. The small balls around it have a speed from the start,
        // but the game keeps the colliders of all of them off until they can touch somebody.
        // A pillar and a circle of chaos strike a certain number of times, and once they have touched somebody they begin to count anew. The word about that can come
        // before the copy has struck at all, and as it began to strike it overwrote the new count with that of one that touches nobody. The last boss's circle
        // burnt on for half a second after the host's had gone out, and wizards ran from it; his pillars went out up to 0.23 s before the
        // host's, which still hurt (playthrough-earth 2026-12-28_08-22-17, 1061.6 and 1079.1 s). So the word waits for the first strike.
        // And a ball of chaos that touches ends those that its boss has in his hands. One has its small balls only from its Start on.
        private static bool IsTooEarly(Attack attack)
        {
            if (TrapOf(attack) is VortexTrap trap) return !TrapIsReady(trap);
            if (attack.GetComponentInParent<ChaosPillar>() is ChaosPillar pillar && pillar != null)
                return !PillarMet(pillar) && !HasStruck(PillarStands(pillar) ? PillarClock(pillar) : -1, PillarSec(pillar), PillarEvery(pillar));
            if (attack.GetComponentInParent<ChaosCircle>() is ChaosCircle circle && circle != null)
                return !CircleMet(circle) && !HasStruck(CircleClock(circle), CircleSec(circle), CircleEvery(circle));
            // A beam listens only from its Start on.
            if (attack.GetComponentInParent<ChaosBeam>() is ChaosBeam beam && beam != null)
                return !BeamMet(beam) && !HasStruck(BeamClock(beam), BeamSec(beam), BeamEvery(beam));
            // And so does an eraser.
            if (attack.GetComponentInParent<ChaosEraser>() is ChaosEraser eraser && eraser != null) return eraser.useAltStart && EraserSpeed(eraser) == 0f;
            if (Held(attack)) return true;
            if (_thrower == null || !_balls.ContainsKey(attack)) return false;
            var inHand = InHand(_thrower);
            for (int i = 0; i < inHand.Count; i++)
                if (inHand[i] != null && Small(inHand[i]) == null) return true;
            return false;
        }

        private static bool HasStruck(int clock, float lastsSec, float everySec) =>
            clock != -1 && AttackTouchWire.HasStruck(ChaosStopwatch.GetRemainingIntervals(clock), lastsSec, everySec);

        private static bool Held(Attack attack)
        {
            var ball = attack.GetComponentInParent<ChaosBall>();
            var circle = ball != null ? ball.GetComponentInChildren<CircleCollider2D>() : null;
            return circle != null && !circle.enabled;
        }

        // A shot that has already passed the place counts by how far beside it it flew, if it can have been there since the host's touched.
        private static float Away(Attack attack, Vector2 at, float waited)
        {
            Vector2 left = at - (Vector2)attack.transform.position;
            var shot = attack.GetComponentInParent<Projectile>();
            if (shot != null)
            {
                Vector2 way = shot.moveVector.normalized;
                return AttackTouchWire.Beside(left.x, left.y, way.x, way.y, shot.moveSpeed, waited);
            }
            return left.magnitude;
        }
    }
}
