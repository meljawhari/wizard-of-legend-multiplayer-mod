#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // grabs: who is dragged is the host's decision (GrabSync), in the hub with hits between wizards on.
    // An enemy's ice lance is thrown at the guest's wizard on one screen only, first on the host's, then
    // on the guest's, and once it is destroyed while it drags. Then both wizards cast the vacuum shot at
    // each other through the normal input. Each time both screens must agree on who was moved, the own
    // wizard must not jump, and it must be free again afterwards.
    // shove: a solid body rushes into the guest's wizard on the host only, as a boss that dashes does (BodyShoves). The guest's glides along
    // with the host's. Before, it stood for a quarter of a second and jumped the whole way.
    // landed-on: the same body is suddenly inside the wizard and stands still as soon as it has touched it, as an enemy that comes down on one
    // and dies. Without the fix (Network/Shove.cs, Pushes: without the line with "depth"): landed-on-held fails on both screens.
    // shove-hit: while it is pushed along, a blow without a stun throws the wizard on, faster. Without the fix (BodyShoves.AfterBlow: "return;" first):
    // the guest's lets go and stands, so shove-hit-catches-up or shove-hit-agrees fails.
    // hung-corner: the host's copy of the guest's wizard cannot move, as at a corner that the guest's gets past (HangWatch): the
    // guest's comes back after a few steps, not after half a second of running.
    // hung-in-cast: the same in a Whirlwind, which goes by the stick too. Without the fix (OwnActionPrediction.WalksInCast: false) the guest's is not
    // put back while it spins.
    // two-walls: the guest's wizard runs aslant, and each screen lets it go one way only, as when it slides along one side of a corner here and along the other there: the guest's own
    // is put right after a few steps. Without the fix (HangWatch.Hear: without "part"): two-walls-short fails, it is 3 units off by then.
    // lunge-marks: the last boss's lunge burns the guest's wizard on the host only, as for one who came back too late to see it
    // (LungeMarks): the guest shows the marks all the same, and no longer than the host.
    // lunge-marks-not-again: both screens have the marks, the guest's first, as when its own wizard lunges. The host's last hits are told
    // when the guest's marks are over, and must not begin new ones. Without the fix (Network/UnseenLunge.cs, Seen: does nothing): it fails.
    // host-arcana-keeps, guest-arcana-keeps: the shot holds whom it pulls until it ends, on the guest's screen too, where he follows the host a
    // little behind it. Without the fix (GrabSync.HoldsOn: "return;" first): it fails if he is more than 2 units behind, on a slow line always.
    // Also what card-shuffler leaves open about EvadePushSync: a push moves the guest once and as far as on
    // the host, and a hit that the guest alone would evade is shown there as a hit.
    // pull-ends: a gravity field on each screen pulls the guest's wizard once, on the guest's to the other side, as in the middle of the
    // air boss's vortex. Without the fix (PullEnds.LookForEnds: "return;" first): pull-ends-way fails, the guest's glides its own way.
    // pull-ends-pulled says whether the field pulled at all.
    // shove-in-slow-frames: as shove, and the host's game takes 50 ms and more for each picture of it, so the guest hears of long steps. Its wizard must take none of
    // them in one picture. Without the fix (OwnActionPrediction.Drift, GrabFollow.Next: no late step) one is about 1.3 units long. Three tries.
    [Scenario("grabs", 1)]
    internal sealed class GrabProof : HubScenario
    {
        private const int Guest = 1;
        private const string VacuumShot = "ShootVacuumShot", VacuumButton = "Skill2", Whirl = "UseWhirlwind", WhirlButton = "Skill3";
        private const float SettleSec = 1.5f;  // between putting the wizards in place and the watch
        private const float WatchBeforeSec = 1f; // the guest's steps run later than the host's, on a slow line 0.3 s
        private const float WatchSec = 3.5f;   // from an attack to its check
        private const float WalkSec = 0.3f;
        private const float HangSec = 0.5f, HangJump = 2f, RunSpeed = 9f; // before HangWatch it jumped 3.7 units and more
        private const float MovedAtLeast = 1f;
        private const float StoodStill = 0.3f, PutBack = 0.5f; // in one frame; a Whirlwind goes 0.25
        private const float Agree = 0.6f;
        private const float Jump = 1.4f;       // in one frame; the lance moves a wizard 0.35 u in a frame
        private const float CatchUpSec = 0.5f;
        private const int SlowTries = 3, SlowMs = 45, SlowAtLeast = 3; // so many slow pictures while it is shoved, else it was no try
        private const float SmoothPicture = 0.025f, SlowJump = 0.9f;   // a picture of the guest's that counts; at 30 units a second one of 16 ms is 0.5
        private bool _slowly;
        private int _slowPictures, _slowTried;
        private float _slowStep, _lastPicture;
        private readonly List<string> _slowSaid = new List<string>();
        private bool _slowWrong;
        private const float Apart = 2f, Lane = 7f, LaneRadius = 0.6f;

        private readonly Queue<KeyValuePair<float, Action>> _steps = new Queue<KeyValuePair<float, Action>>();
        private readonly Vector2[] _start = new Vector2[2], _last = new Vector2[2];
        private readonly float[] _moved = new float[2], _jump = new float[2];
        private bool _watching, _held, _press, _release;
        private float _walkUntil, _behindSec;
        private Vector2 _walkWay; // zero: away from the other wizard
        private string _button = VacuumButton;
        private const float WhirlSpeed = 15f;
        private const float RushSpeed = 25f, RushSec = 0.12f, RushFrom = 1.2f, InsideFrom = 0.3f; // the air boss dashes twice as fast
        private const float BlowSpeed = 40f; // a ghoul's leap threw one at 35
        private bool _strikeShoved;
        private Rigidbody2D? _ram;
        private float _ramUntil;
        private Vector2 _spot, _along; // host: where the target stands and where it is dragged
        private IceLance? _lance;
        private bool _breakLance;
        private const float BreathAway = 4f; // the pull grows with the distance
        private readonly float[] _healthAt = new float[2];
        private int _evades;
        private bool _hurt;
        private const float MarksSec = 5f; // they last two
        private const int MarksLevel = 2;  // one more than the lunge's; at level 1 the game's table gives them no time at all
        private const float GuestAheadSec = 0.25f; // its steps run a little later than the host's, see WatchBeforeSec
        private float _marksAt, _marksSec;
        private int _refusedBefore;
        private int _marksMade;
        private bool _ownOver, _again; // seen on the wizard itself: its own marks went, and it had some once more
        private bool _ownMarks;
        private const float FieldPull = 20f, FieldAway = 3f, HostsFieldLater = 0.6f; // the guest's steps run later, see WatchBeforeSec
        private const float FieldMoves = 0.15f, FieldSec = 0.2f; // the field goes when the wizard has moved that far, or after that time
        private GameObject? _field;
        private Vector2 _fieldFrom;
        private float _fieldEnds;
        private float _fieldAt, _against; // how far it went against the host's way
        private static int _pulled, _lost; // by vacuum shots on this screen since Watch

        public GrabProof(IScenarioHost host, int guests) : base(host, guests)
        {
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(VacuumShot), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(GrabProof), nameof(BeforePull)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(GrabProof), nameof(AfterPull)));
            float at = 0.5f;
            void Then(float wait, Action step)
            {
                _steps.Enqueue(new KeyValuePair<float, Action>(at, step));
                at += wait;
            }
            void Round(string name, int target, bool moves, Action attack)
            {
                Then(SettleSec, () => PutInPlace(target));
                Then(WatchBeforeSec, Watch);
                Then(WatchSec, attack);
                Then(0.5f, () => CheckRound(name, target, moves));
            }
            Round("enemy-lance-on-host", Guest, true, () => { if (IsHost) ThrowLance(); });
            Round("enemy-lance-on-guest-only", Guest, false, () => { if (!IsHost) ThrowLance(); });
            Round("lance-destroyed", Guest, true, () => { if (IsHost) { ThrowLance(); _breakLance = true; } });
            Then(WatchBeforeSec, Watch);
            Then(WalkSec + SettleSec, () => { if (!IsHost) _walkUntil = Time.unscaledTime + WalkSec; });
            Then(0.5f, () => CheckRound("free-afterwards", Guest, true));
            Then(SettleSec, () => PutInPlace(Guest));
            Then(WatchBeforeSec, Watch);
            Then(HangSec + SettleSec, Hang);
            Then(0.5f, CheckHang);
            Then(SettleSec, () => PutInPlace(Guest));
            Then(WatchBeforeSec, Watch);
            Then(HangSec + SettleSec, SlideTwoWays);
            Then(0.5f, CheckTwoWays);
            Then(SettleSec, () => PutInPlace(Guest));
            Then(WatchBeforeSec, Watch);
            Then(HangSec + SettleSec, HangInCast);
            Then(0.5f, CheckHangInCast);
            Round("push", Guest, true, Pull);
            Round("pull-ends", Guest, true, () => _fieldAt = Time.unscaledTime + (IsHost ? HostsFieldLater : 0f));
            Round("shove", Guest, true, () => { if (IsHost) Rush(RushFrom); });
            Round("shove-hit", Guest, true, () => { if (IsHost) { Rush(RushFrom); _strikeShoved = true; } });
            Then(0f, () => { if (IsHost) Check("shove-hit-really", !_strikeShoved, "it was struck while it was pushed along"); });
            for (int i = 0; i < SlowTries; i++)
            {
                Then(SettleSec, () => PutInPlace(Guest));
                Then(WatchBeforeSec, () => { Watch(); _slowPictures = 0; _slowStep = 0f; });
                Then(WatchSec, () => { if (IsHost) { Rush(RushFrom); _slowly = true; } });
                Then(0.5f, EndSlowly);
            }
            Then(0f, () => Check("shove-in-slow-frames", _slowTried > 0 && !_slowWrong, (IsHost ? "slow pictures of the host: " : "way, longest step in a picture: ") + string.Join(", ", _slowSaid.ToArray())));
            Round("landed-on", Guest, true, () => { if (IsHost) Rush(InsideFrom).AddComponent<StopsAtOnce>(); });
            Then(SettleSec, () => PutInPlace(Guest));
            Then(WatchBeforeSec, Watch);
            Then(WatchSec, HitThatGuestWouldEvade);
            Then(0.5f, CheckHit);
            Round("host-arcana", Guest, true, () => _press = IsHost);
            Round("guest-arcana", 0, true, () => _press = !IsHost);
            Then(MarksSec, () =>
            {
                _marksAt = Time.unscaledTime;
                if (IsHost) LungeMarks.Begin(Wizard(Guest), Enemy.globalEnemySkillCategory, "FinalBossSuperLunge", MarksLevel, null);
            });
            Then(0f, () =>
            {
                Check("lunge-marks", _marksSec > 0.7f, $"on P2 for {_marksSec:F1} s");
                Check("lunge-marks-over", !LungeMarks.Has(Wizard(Guest)), $"{Time.unscaledTime - _marksAt:F1} s after the lunge");
                _marksAt = 0f;
            });
            void Burn() => LungeMarks.Begin(Wizard(Guest), Enemy.globalEnemySkillCategory, "FinalBossSuperLunge", MarksLevel, null);
            Then(GuestAheadSec, () =>
            {
                _marksMade = LungeMarks.Made;
                if (IsHost) return;
                Burn();
                _ownMarks = LungeMarks.Has(Wizard(Guest));
                _ownOver = _again = false;
            });
            Then(MarksSec, () => { if (IsHost) Burn(); });
            Then(0f, () =>
            {
                if (!IsHost) Check("lunge-marks-not-again", _ownMarks && _ownOver && !_again && LungeMarks.Made == _marksMade,
                    $"own={_ownMarks} over={_ownOver} marks on it again={_again}, {LungeMarks.Made - _marksMade} begun after its own");
            });
            Then(0f, () => LetWizardsHitEachOther(false));
        }

        private static Player Wizard(int slot) => GameController.playerScripts[slot];
        // The game's own switch: it also puts wizards on the target list of every arcana. The guest follows.
        private void LetWizardsHitEachOther(bool on)
        {
            if (IsHost) GameController.TogglePvpMode(on);
        }

        protected override void Begin(float now)
        {
            LetWizardsHitEachOther(true);
            for (int slot = 0; slot < 2; slot++) Wizard(slot).health.invulnerable = false;
            Wizard(Guest).health.evadeEventHandlers += () => _evades++;
            var own = Wizard(IsHost ? 0 : Guest);
            own.AssignSkillSlot(2, VacuumShot, false, false);
            if (!IsHost) own.AssignSkillSlot(3, Whirl, false, false);
            own.lowerHUD.cooldownUI.RefreshEntries();
            if (!IsHost) return;
            if (!FindLane(Wizard(0).transform.position)) Abort("lane", "no free ground around the host's wizard");
        }

        // Free ground for both wizards and the way the target is dragged.
        private bool FindLane(Vector2 around)
        {
            for (float away = 0f; away <= 6f; away += 1.5f)
                for (int from = 0; from < 360; from += 45)
                    for (int angle = 0; angle < 360; angle += 90)
                    {
                        Vector2 begin = around + (Vector2)(Quaternion.Euler(0f, 0f, from) * Vector3.right * away);
                        _along = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                        int blocking = ChaosCollisions.layerAllWallAndObst;
                        if (Physics2D.Linecast(around, begin, blocking).collider != null
                            || Physics2D.OverlapCircle(begin, LaneRadius, blocking) != null
                            || Physics2D.CircleCast(begin, LaneRadius, _along, Lane, blocking).collider != null) continue;
                        _spot = begin + _along * Apart;
                        return true;
                    }
            return false;
        }

        // As a blow of an enemy: the guest is told of it like of any other.
        private void StrikeShoved()
        {
            var target = Wizard(Guest);
            var noStun = new BoolVarStatMod("AutoTestNoStun", true, 10);
            target.health.ignoreHurtVarStat.AddMod(noStun);
            try
            {
                target.health.TakeDamage(new AttackInfo
                {
                    skillCategory = Enemy.globalEnemySkillCategory, skillID = "FrostLancerIceLance", skillLevel = 1, damage = 1, canHitStun = true,
                    knockbackVector = _along * BlowSpeed, knockbackMultiplier = 1f, attackerPosition = (Vector2)target.transform.position - _along
                }, null, true);
            }
            finally { target.health.ignoreHurtVarStat.RemoveMod(noStun.ID); }
        }

        // As solid as an enemy's body.
        private GameObject Rush(float from)
        {
            _ram = TestRam.Make((Vector2)Wizard(Guest).transform.position - _along * from, _along * RushSpeed);
            _ramUntil = Time.time + RushSec;
            return _ram.gameObject;
        }

        private sealed class StopsAtOnce : MonoBehaviour
        {
            internal bool Stopped;
            private void OnCollisionEnter2D(Collision2D _)
            {
                Stopped = true;
                GetComponent<Rigidbody2D>().velocity = Vector2.zero;
            }
        }

        // The guest's screen follows the host's; its own wizard is put right like after any teleport.
        private void PutInPlace(int target)
        {
            if (!IsHost) return;
            HostPlaces.Put(Wizard(target), _spot);
            HostPlaces.Put(Wizard(1 - target), _spot - _along * Apart);
        }

        // From the other wizard to the target, on both screens the same within a step.
        private static Vector2 Towards(int target) =>
            ((Vector2)(Wizard(target).transform.position - Wizard(1 - target).transform.position)).normalized;

        // As FrostLancerIceLanceState.CreateIceLance and ExecuteSkill do, but slower and shorter.
        private void ThrowLance()
        {
            Vector2 along = Towards(Guest);
            Vector2 at = (Vector2)Wizard(Guest).attackOriginTrans.position - along;
            _lance = ((GameObject)UnityEngine.Object.Instantiate(IceLance.Prefab, at, Globals.GetRotationQuaternion(along))).GetComponent<IceLance>();
            _lance.attackBox.SetAttackInfo(Enemy.globalEnemySkillCategory, "FrostLancerIceLance", 1, false);
            _lance.attackBox.knockbackOverwriteVector = along;
            _lance.moveVector = along;
            _lance.moveSpeed = 20f;
            _lance.flyTime = 0.25f;
            _lance.anim.Play("Idle");
        }

        // Destroyed at once, so that it does nothing by itself.
        private static DragonBreath Breath(Vector2 at)
        {
            var breath = UnityEngine.Object.Instantiate(DragonBreath.Prefab, at, Quaternion.identity).GetComponent<DragonBreath>();
            UnityEngine.Object.Destroy(breath.gameObject);
            return breath;
        }

        // On both screens, and on the guest's to the other side: that one must not count.
        private void Pull()
        {
            Vector2 at = (Vector2)Wizard(Guest).transform.position + Towards(Guest) * (IsHost ? BreathAway : -BreathAway);
            var breath = Breath(at);
            breath.attack.SetAttackInfo(Wizard(0).skillCategory, "UseDragonBreath", 1, false);
            // As its Start does, and SetVacuumStatus for the part that pulls.
            var fields = Traverse.Create(breath);
            fields.Field("startPosition").SetValue(at);
            fields.Field("onHitInfo").SetValue(breath.attack.atkInfo);
            fields.Field("reverseKBMod").SetValue(true);
            AccessTools.Method(typeof(DragonBreath), "OnTargetHit").Invoke(breath, new object[] { Wizard(Guest) });
        }

        // As that of AirBossVortex, for one pull. The step calls that pull itself, as Pull does with the breath: left to the engine's own physics
        // step, a field that was gone after that step pulled nobody on either screen (grabs 2026-12-29_03-09-40), and why was not found.
        private void PullOnce()
        {
            var field = new GameObject("pull-test");
            field.transform.position = (Vector2)Wizard(Guest).transform.position + Towards(Guest) * (IsHost ? FieldAway : -FieldAway);
            field.AddComponent<CircleCollider2D>().isTrigger = true;
            var effector = field.AddComponent<GravityEffector>();
            effector.pullForce = FieldPull;
            AccessTools.FieldRefAccess<GravityEffector, List<Rigidbody2D>>("rbList")(effector).Add(Wizard(Guest).rigidbody2D);
            AccessTools.Method(typeof(GravityEffector), "FixedUpdate").Invoke(effector, null);
            effector.pullForce = 0f; // it holds the wizard until it goes, but pulls no more
            float speed = Wizard(Guest).rigidbody2D.velocity.magnitude;
            Check("pull-ends-pulled", speed > FieldPull / 2f, $"P2 has {speed:F1} units a second after the pull");
            _field = field;
            _fieldFrom = Wizard(Guest).transform.position;
            _fieldEnds = Time.unscaledTime + FieldSec;
        }

        // It ends while the wizard still glides: what is left of the speed then is what the step is about.
        private void EndField()
        {
            if (_field == null) return;
            if (Time.unscaledTime < _fieldEnds && Vector2.Distance(Wizard(Guest).transform.position, _fieldFrom) < FieldMoves) return;
            UnityEngine.Object.Destroy(_field);
            _field = null;
        }

        private void HitThatGuestWouldEvade()
        {
            var target = Wizard(Guest);
            var attack = Breath((Vector2)target.transform.position - Towards(Guest)).attack;
            attack.SetAttackInfo(Enemy.globalEnemySkillCategory, "FrostLancerIceLance", 1, false);
            var evade = new NumVarStatMod("AutoTestEvade", 2f, 10, VarStatModType.Additive, false);
            if (!IsHost) target.health.evadeStat.AddMod(evade);
            AccessTools.Method(typeof(Attack), "ExecuteAttack").Invoke(attack,
                new object[] { target.hurtBoxTransform.GetComponent<Collider2D>() });
            if (!IsHost) target.health.evadeStat.RemoveMod(evade);
        }

        private RigidbodyConstraints2D _constraints;

        private void Hang()
        {
            var body = Wizard(Guest).GetComponent<Rigidbody2D>();
            _constraints = body.constraints;
            if (IsHost) body.constraints = RigidbodyConstraints2D.FreezeAll;
            else _walkUntil = Time.unscaledTime + HangSec;
        }

        private const float FarthestOff = 2f; // the limit of the comparison for an own wizard
        private float _slidesUntil, _farthest;

        private void SlideTwoWays()
        {
            var body = Wizard(Guest).GetComponent<Rigidbody2D>();
            _constraints = body.constraints;
            body.constraints = _constraints | (IsHost ? RigidbodyConstraints2D.FreezePositionX : RigidbodyConstraints2D.FreezePositionY);
            _farthest = 0f;
            _slidesUntil = Time.unscaledTime + HangSec;
            if (IsHost) return;
            // Aslant along the free lane, to the side with more room.
            Vector2 lane = Towards(Guest), aside = new Vector2(-lane.y, lane.x);
            float Room(Vector2 way) => Physics2D.CircleCast(body.position, LaneRadius, way, Apart * 2f, ChaosCollisions.layerAllWallAndObst) is { collider: not null } hit ? hit.distance : Apart * 2f;
            _walkWay = (lane + (Room(aside) >= Room(-aside) ? aside : -aside)).normalized;
            _walkUntil = _slidesUntil;
        }

        private void LookTwoWays()
        {
            if (_slidesUntil <= 0f) return;
            if (!IsHost) _farthest = Mathf.Max(_farthest, OwnActionPrediction.OffBy);
            // The host's stays held a little longer: the guest's last inputs are still on their way.
            if (Time.unscaledTime < _slidesUntil + (IsHost ? SettleSec / 2f : 0f)) return;
            _slidesUntil = 0f;
            Wizard(Guest).GetComponent<Rigidbody2D>().constraints = _constraints;
        }

        private void CheckTwoWays()
        {
            _watching = false;
            _walkWay = Vector2.zero;
            if (IsHost)
            {
                Check("two-walls-slides", _moved[Guest] > MovedAtLeast, $"P2 moved {_moved[Guest]:F2} the other way");
                return;
            }
            bool parted = _moved[Guest] > MovedAtLeast / 2f && _farthest > Agree;
            Check("two-walls-short", parted && _farthest < FarthestOff, (parted ? "" : "nothing was tested: the two did not go two ways. ") + $"ran {_moved[Guest]:F2}, at most {_farthest:F2} off, limit {FarthestOff:F1}");
            float off = Vector2.Distance(Wizard(Guest).transform.position, PlayerStateSync.LastStreamPos[Guest]);
            Check("two-walls-agrees", parted && off < Agree, $"P2 is {off:F2} from the host's, after {_farthest:F2}");
        }

        // The other wizard is struck by it and thrown away, so the way is what it was before.
        private void HangInCast()
        {
            _whirled = false;
            _finds.Clear();
            if (!IsHost)
            {
                _walkWay = Towards(Guest);
                _button = WhirlButton;
                _press = true;
            }
            Hang();
        }

        private void CheckHangInCast()
        {
            _watching = false;
            _button = VacuumButton;
            _walkWay = Vector2.zero;
            Check("hung-in-cast-casts", _whirled, "P2 was in its Whirlwind on this screen");
            if (IsHost)
            {
                Wizard(Guest).GetComponent<Rigidbody2D>().constraints = _constraints;
                Check("hung-in-cast-stands", _moved[Guest] < StoodStill, $"P2 moved {_moved[Guest]:F2}");
                return;
            }
            // The host's is held for the whole cast, so it is found again and again; after its end the wizard slides on for a quarter of a second, and that is no part of the
            // question (grabs 2026-12-29_20-29-05: put back at 1.82, 1.61, 1.82, 1.72 and 2.15, then 2.68 in the slide).
            float most = HangJump * WhirlSpeed / RunSpeed + WhirlSpeed * Mathf.Max(0, NetManager.LastRttMs) / 1000f; // as long as for a run, at the speed of this cast
            string finds = string.Join(" ", _finds.Select(way => way.ToString("F2")).ToArray());
            Check("hung-in-cast-short", _finds.Count > 0 && _finds.Max() < most, $"put back {_finds.Count} times, at {finds}, of at most {most:F2}; {_moved[Guest]:F2} with the slide after the cast");
            float off = Vector2.Distance(Wizard(Guest).transform.position, PlayerStateSync.LastStreamPos[Guest]);
            Check("hung-in-cast-agrees", off < Agree, $"P2 is {off:F2} from the host's");
        }

        private bool _whirled;
        private readonly List<float> _finds = new List<float>(); // how far the own wizard was from its place each time that it was put back in the Whirlwind

        private void CheckHang()
        {
            _watching = false;
            if (IsHost)
            {
                Wizard(Guest).GetComponent<Rigidbody2D>().constraints = _constraints;
                Check("hung-corner-stands", _moved[Guest] < StoodStill, $"P2 moved {_moved[Guest]:F2}");
                return;
            }
            float most = HangJump + RunSpeed * Mathf.Max(0, NetManager.LastRttMs) / 1000f;
            Check("hung-corner-short", _moved[Guest] > StoodStill && _jump[Guest] < most, $"ran {_moved[Guest]:F2}, longest way back {_jump[Guest]:F2} of at most {most:F2}");
            float off = Vector2.Distance(Wizard(Guest).transform.position, PlayerStateSync.LastStreamPos[Guest]);
            Check("hung-corner-agrees", off < Agree, $"P2 is {off:F2} from the host's");
        }

        private void CheckHit()
        {
            _watching = false;
            Check("hit-not-evaded", _hurt && _evades == 0, $"hurt={_hurt}, shown as evaded {_evades} times");
        }

        private static void BeforePull(List<Entity> ___hitList, out int __state) => __state = ___hitList.Count;

        private static void AfterPull(List<Entity> ___hitList, int __state)
        {
            _pulled = Mathf.Max(_pulled, __state);
            _lost += Mathf.Max(0, __state - ___hitList.Count);
        }

        private void Watch()
        {
            _pulled = _lost = 0;
            _evades = 0;
            _refusedBefore = GrabSync.RefusedHere;
            _hurt = false;
            for (int slot = 0; slot < 2; slot++)
            {
                _start[slot] = _last[slot] = Wizard(slot).transform.position;
                _moved[slot] = _jump[slot] = 0f;
                _healthAt[slot] = Wizard(slot).health.CurrentHealthValue;
            }
            _held = false;
            _behindSec = _against = 0f;
            _watching = true;
        }

        protected override void Drive(InputState state)
        {
            if (Time.unscaledTime < _walkUntil) state.MoveVector = _walkWay != Vector2.zero ? _walkWay : Towards(Guest);
            if (_release)
            {
                state.ReleasedButtons.Add(_button);
                _release = false;
            }
            if (!_press) return;
            _press = false;
            _release = true;
            state.AimVector = Towards(IsHost ? Guest : 0);
            state.PressedButtons.Add(_button);
            state.HeldButtons.Add(_button);
        }

        protected override bool Act(float now)
        {
            if (_marksAt > 0f && LungeMarks.Has(Wizard(Guest))) _marksSec += Time.unscaledDeltaTime;
            if (_ownMarks)
            {
                if (!LungeMarks.Has(Wizard(Guest))) _ownOver = true;
                else if (_ownOver) _again = true;
            }
            if (_ram != null)
            {
                if (_ram.GetComponent<StopsAtOnce>() is not { Stopped: true }) _ram.velocity = _along * RushSpeed;
                if (Time.time >= _ramUntil) UnityEngine.Object.Destroy(_ram.gameObject);
            }
            if (_slowly && (_ram != null || BodyShoves.IsShoved(Guest)))
            {
                if (BodyShoves.IsShoved(Guest)) _slowPictures++;
                LaneLink.Nap(SlowMs);
            }
            EndField();
            LookTwoWays();
            if (_fieldAt > 0f && Time.unscaledTime >= _fieldAt)
            {
                _fieldAt = 0f;
                PullOnce();
            }
            if (_strikeShoved && BodyShoves.IsShoved(Guest))
            {
                _strikeShoved = false;
                StrikeShoved();
            }
            if (_watching)
            {
                bool whirls = Wizard(Guest).fsm.currentState is Player.UseWhirlwind;
                _whirled |= whirls;
                float wentTo = Vector2.Distance(_last[Guest], _start[Guest]);
                if (whirls && wentTo - Vector2.Distance(Wizard(Guest).transform.position, _start[Guest]) > PutBack) _finds.Add(wentTo);
                for (int slot = 0; slot < 2; slot++)
                {
                    Vector2 at = Wizard(slot).transform.position;
                    _moved[slot] = Mathf.Max(_moved[slot], Vector2.Distance(at, _start[slot]));
                    _jump[slot] = Mathf.Max(_jump[slot], Vector2.Distance(at, _last[slot]));
                    // After a long picture of the guest's own the next one holds more of the way as well.
                    if (slot == Guest && Mathf.Max(Time.unscaledDeltaTime, _lastPicture) <= SmoothPicture) _slowStep = Mathf.Max(_slowStep, Vector2.Distance(at, _last[slot]));
                    _last[slot] = at;
                }
                _lastPicture = Time.unscaledDeltaTime;
                _against = Mathf.Max(_against, Vector2.Dot(_start[Guest] - _last[Guest], (_start[Guest] - _start[0]).normalized));
                _hurt |= Wizard(Guest).health.CurrentHealthValue < _healthAt[Guest];
                _held |= IsHost ? GrabSync.IsHeld(0) || GrabSync.IsHeld(Guest) || BodyShoves.IsShoved(Guest) : OwnActionPrediction.Held;
                if (!IsHost && _held && !OwnActionPrediction.Held
                    && Vector2.Distance(_last[Guest], PlayerStateSync.LastStreamPos[Guest]) > Agree) _behindSec += Time.unscaledDeltaTime;
                if (_breakLance && _lance != null && GrabSync.IsHeld(Guest) && _moved[Guest] > MovedAtLeast)
                {
                    _breakLance = false;
                    UnityEngine.Object.Destroy(_lance.gameObject);
                }
            }
            if (_steps.Count > 0 && now - PhaseStart >= _steps.Peek().Key) _steps.Dequeue().Value();
            return _steps.Count == 0;
        }

        private void EndSlowly()
        {
            _watching = _slowly = false;
            bool came = _moved[Guest] >= MovedAtLeast && (IsHost ? _slowPictures >= SlowAtLeast : _held);
            if (came) _slowTried++;
            _slowSaid.Add((IsHost ? _slowPictures.ToString() : $"{_moved[Guest]:F2} {_slowStep:F2}") + (came ? "" : " (no try)"));
            if (!came || IsHost) return;
            float off = Vector2.Distance(Wizard(Guest).transform.position, PlayerStateSync.LastStreamPos[Guest]);
            if (_slowStep < SlowJump && off < Agree) return;
            _slowWrong = true;
            _slowSaid.Add($"{off:F2} from the host's");
        }

        private void CheckRound(string name, int target, bool moves)
        {
            _watching = false;
            bool walked = name == "free-afterwards";
            if (moves) Check(name + "-moves", _moved[target] >= MovedAtLeast, $"P{target + 1} moved {_moved[target]:F2}");
            else
            {
                // Only the guest's screen has this lance. One that never reached its wizard would leave it standing too.
                int refused = GrabSync.RefusedHere - _refusedBefore;
                Check(name + "-stands", _moved[target] < StoodStill && (IsHost || refused > 0), $"P{target + 1} moved {_moved[target]:F2}" + (IsHost ? "" : $", kept from it {refused} times"));
            }

            // The host sees every hold; a guest is told only about its own wizard.
            bool push = name == "push" || name == "pull-ends";
            bool expected = moves && !walked && !push && (IsHost || target == Guest);
            Check(name + "-held", _held == expected, $"held={_held}, expected {expected}");
            bool still = IsHost ? GrabSync.IsHeld(target) || BodyShoves.IsShoved(target) : OwnActionPrediction.Held;
            Check(name + "-over", !still, $"still held={still}");
            if (name == "lance-destroyed" && IsHost) Check(name + "-really", !_breakLance, "the lance was destroyed while it dragged");
            _breakLance = false;
            if (name.EndsWith("-arcana", StringComparison.Ordinal)) Check(name + "-keeps", _pulled > 0 && _lost == 0, $"the shot pulled {_pulled} and lost {_lost}");
            if (IsHost) return;

            float off = Vector2.Distance(Wizard(target).transform.position, PlayerStateSync.LastStreamPos[target]);
            Check(name + "-agrees", off < Agree, $"P{target + 1} is {off:F2} from the host's");
            if (_held) Check(name + "-catches-up", _behindSec < CatchUpSec, $"let go, it was away from the host's for {_behindSec:F2} s");
            // Given twice, it goes too far first and is put right afterwards.
            float hosts = Vector2.Distance(_start[target], PlayerStateSync.LastStreamPos[target]);
            if (push) Check(name + "-once", _moved[target] < hosts + Agree, $"moved up to {_moved[target]:F2}, on the host {hosts:F2}");
            if (name == "pull-ends") Check(name + "-way", _against > 0.1f && _against < hosts / 2f, $"its own field pulled it {_against:F2} against the host's way, which was {hosts:F2} long");
            if (target == Guest) Check(name + "-smooth", _jump[Guest] < Jump, $"longest step in a frame {_jump[Guest]:F2}");
        }
    }
}
#endif
