#if DEBUG
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // statuses-back / -versus: three screens. A blow of the host's gives the first guest's wizard a status, and the guest dashes with the element that washes it off (DoTManager.ApplyStopElement).
    //   back-poison, -burn, -slow           the host's wizard is hit before it meets the press, so it never dashes and keeps the status. So the guests' must have it again, to the same end.
    //   due-poison                          as back-poison, and the guest dashes in the very frame in which the poison hurts: that hit is not one of those to come. Without the fix
    //                                       (EnemyStatusSync.HowLong without GetRemainingCharges): it ends 0.88 s late.
    //   gone-poison                         the host's wizard dashes too: it is gone everywhere, and stays so.
    // statuses-back-plain / -versus: a full dash on the guests' screens and a plain one on the host's look different, so these two are not compared, as refused-cold.
    //   plain-poison                        the host's dash has to rest, so it is a plain one there, which washes nothing off: as in the first three.
    // Shock has no round: it stuns at each of its hits, so a shocked wizard can begin no dash before it is over (WashedOffTests has it).
    // The host says that it holds the press, then the guest dashes, and the word from inside that dash calls the blow.
    // Without the fix (let StatusesBack.NeverWas return at once): back-* and plain-poison fail on the guest. Without the loop of CheckInterval in EnemyStatusSync.SetClock: back-poison and -burn end one hit early.
    [Scenario("statuses-back", -1)]
    [Scenario("statuses-back-versus", 2)]
    [Scenario("statuses-back-plain", 3)]
    [Scenario("statuses-back-plain-versus", 4)]
    internal sealed class StatusesBackProof : HubScenario
    {
        private enum Way { Refused, Real, Plain }

        private sealed class Round
        {
            internal string Name = "", Dash = "";
            internal StatusKind Kind;
            internal Way Way;
            internal bool OnAHit, Due; // the guest dashes in the frame in which a hit is due
            internal bool Given, Held, Dashed, Hit, Hurt, Washed, Looked, Pressed, Released;
            internal float EndsAt, DashedAt, HurtAt, EndsThen;
            internal int Plain;
        }

        private const int Striker = 1, Dash = 1, Level = 4;
        private const float RoundSec = 7.5f, GiveAt = 0.6f, NoteAt = 0.95f, PressAt = 1.1f, TapSec = 0.05f, LooksAfter = 0.3f, Alike = 0.15f, AlmostDue = 0.08f, RestsFor = 20f; // poison runs for 6.1 s, a burn for 1.25 s

        private static StatusesBackProof? _running;
        private readonly StageFile _hostSays = new StageFile("statuses-back-host"), _guestSays = new StageFile("statuses-back-guest");
        private readonly Round[] _rounds;

        private static Round[] RoundsOf(bool plain) => plain
            ? new[] { new Round { Name = "plain-poison", Dash = "Dash", Kind = StatusKind.Poison, Way = Way.Plain } } : new[]
        {
            new Round { Name = "back-poison", Dash = "Dash", Kind = StatusKind.Poison },
            new Round { Name = "back-burn", Dash = "WaterDash", Kind = StatusKind.Burn },
            new Round { Name = "back-slow", Dash = "FlameShieldDash", Kind = StatusKind.Slow },
            new Round { Name = "due-poison", Dash = "Dash", Kind = StatusKind.Poison, OnAHit = true },
            new Round { Name = "gone-poison", Dash = "Dash", Kind = StatusKind.Poison, Way = Way.Real },
        };
        private float _from, _pressedAt;
        private int _at = -1;
        private bool _holds, _wasDashing, _wasHurt;

        public StatusesBackProof(IScenarioHost host, int menuIndex) : base(host, 2, menuIndex == 2 || menuIndex == 4)
        {
            _rounds = RoundsOf(menuIndex >= 3);
            if (!host.IsHostRole) return;
            _hostSays.Clear();
            _guestSays.Clear();
        }

        private static Player Wizard => GameController.playerScripts[Striker];
        private bool IsStriker => InputCapture.LocalSlot == Striker;

        protected override void Begin(float now)
        {
            _from = now;
            _running = this;
            if (IsStriker) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseDashState), "OnEnter"), prefix: new HarmonyMethod(typeof(StatusesBackProof), nameof(HurtsNow)) { priority = Priority.First });
            if (!IsHost) return;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(StatusesBackProof), nameof(MeetsNoPress)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseDashState), "OnEnter"), prefix: new HarmonyMethod(typeof(StatusesBackProof), nameof(RestsAtThePress)));
        }

        // Host: the press waits until the blow has come.
        private static bool MeetsNoPress() => _running == null || !_running._holds;

        // Host: as in refused-cold, so that no word of it is on the guest's screen before its press.
        private static void RestsAtThePress(Player.BaseDashState __instance)
        {
            if (_running == null || _running._at < 0 || _running._at >= _running._rounds.Length) return;
            var round = _running._rounds[_running._at];
            if (round.Way == Way.Plain && ReferenceEquals(__instance, Wizard.assignedSkills[Dash]) && round.Plain++ == 0) RefusedColdProof.Rest(__instance, RestsFor);
        }

        private static readonly AccessTools.FieldRef<float> ClockTime = AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(ChaosStopwatch), "currentTime"));

        // The dash was pressed a few frames before the next hit: now that hit is due, by as little too early.
        private static void HurtsNow(Player.BaseDashState __instance)
        {
            if (_running == null || _running._at < 0 || _running._at >= _running._rounds.Length || !ReferenceEquals(__instance, Wizard.assignedSkills[Dash])) return;
            var round = _running._rounds[_running._at];
            if (!round.OnAHit || round.Due || !(NextHit() is EnemyStatus next) || next.Sec > AlmostDue) return;
            int clock = EnemyStatusSync.ClocksOn(Wizard.dotManager)[0];
            ChaosStopwatch.Refresh(clock, -next.RootSec); // the game adds an interval
            ChaosStopwatch.Update(ClockTime());
            round.Due = ChaosStopwatch.GetRemainingCharges(clock) > 0;
        }

        private static EnemyStatus? NextHit()
        {
            foreach (var running in EnemyStatusSync.RunningOn(Wizard.dotManager).Values) return EnemyStatusSync.LeftOf(running, Striker);
            return null;
        }

        protected override void Drive(InputState state)
        {
            if (!IsStriker || _at < 0 || _at >= _rounds.Length) return;
            var round = _rounds[_at];
            float since = Time.unscaledTime - _from - _at * RoundSec;
            if (!round.Pressed)
            {
                if (since < PressAt || round.Way == Way.Refused && _hostSays.Read() != "holds " + _at) return;
                if (round.OnAHit && !(NextHit() is EnemyStatus next && next.Sec <= AlmostDue)) return;
                round.Pressed = true;
                _pressedAt = Time.unscaledTime;
                state.MoveVector = _at % 2 == 0 ? Vector2.right : Vector2.left;
                state.PressedButtons.Add("Skill1");
                state.HeldButtons.Add("Skill1");
            }
            else if (!round.Released)
            {
                if (Time.unscaledTime - _pressedAt < TapSec) state.HeldButtons.Add("Skill1");
                else
                {
                    round.Released = true;
                    state.ReleasedButtons.Add("Skill1");
                }
            }
        }

        // When the last of it comes, by the clock of the game; 0 = it does not run.
        private static float End(StatusKind kind)
        {
            foreach (var running in EnemyStatusSync.RunningOn(Wizard.dotManager).Values)
                if (EnemyStatusSync.LeftOf(running, Striker) is EnemyStatus left && left.Kind == kind)
                    return Time.time + left.Sec + Mathf.Max(0, left.Ticks - 1) * left.RootSec;
            return 0f;
        }

        protected override bool Act(float now)
        {
            int at = Mathf.FloorToInt((now - _from) / RoundSec);
            if (at != _at)
            {
                _at = at;
                if (at >= _rounds.Length)
                {
                    Judge();
                    return true;
                }
                Wizard.AssignSkillSlot(Dash, _rounds[at].Dash, false, false);
            }
            var round = _rounds[_at];
            float since = now - _from - _at * RoundSec;
            if (IsHost && !round.Given && since >= GiveAt)
            {
                round.Given = true;
                Give(round.Kind);
            }
            if (round.EndsAt == 0f && since >= NoteAt && !round.Dashed) round.EndsAt = End(round.Kind);

            bool dashing = Wizard.fsm.currentState is Player.BaseDashState, hurt = Wizard.fsm.currentStateName == "Hurt";
            if (dashing && !_wasDashing && !round.Dashed)
            {
                round.Dashed = true;
                round.DashedAt = now;
                if (IsStriker) _guestSays.Write("dashes " + _at);
            }
            if (hurt && !_wasHurt && !round.Hurt && since >= NoteAt) // the blow that gave the status stuns as well
            {
                round.Hurt = true;
                round.HurtAt = now;
            }
            _wasDashing = dashing;
            _wasHurt = hurt;
            if (round.Dashed && End(round.Kind) == 0f) round.Washed = true;
            if (IsHost && round.Way == Way.Refused) HoldAndHit(round, since);

            if (!round.Looked && (round.Way == Way.Refused ? round.Hurt && now - round.HurtAt >= LooksAfter : round.Dashed && now - round.DashedAt >= LooksAfter))
            {
                round.Looked = true;
                round.EndsThen = End(round.Kind);
            }
            return false;
        }

        private void HoldAndHit(Round round, float since)
        {
            if (!round.Held && since >= NoteAt)
            {
                round.Held = true;
                SyncRecorder.PressHeld(Striker, _holds = true);
                _hostSays.Write("holds " + _at);
            }
            if (!_holds || round.Hit || _guestSays.Read() != "dashes " + _at) return;
            round.Hit = true;
            Strike(new AttackInfo { canHitStun = true, hitStunDurationModifier = 1f });
            _holds = false;
            SyncRecorder.PressHeld(Striker, false);
        }

        // Far more than certain: the game lessens the chance in versus.
        private static void Give(StatusKind kind)
        {
            const float Sure = 1e6f;
            Strike(kind == StatusKind.Poison ? new AttackInfo { elementType = ElementType.Earth, poisonChance = Sure, poisonLevel = Level }
                 : kind == StatusKind.Burn ? new AttackInfo { elementType = ElementType.Fire, burnChance = Sure, burnLevel = Level }
                 : kind == StatusKind.Shock ? new AttackInfo { elementType = ElementType.Lightning, shockChance = Sure, shockLevel = Level }
                 : new AttackInfo { elementType = ElementType.Air, slowChance = Sure, slowLevel = Level });
        }

        private static void Strike(AttackInfo hit)
        {
            var by = GameController.playerScripts[0];
            hit.entity = by;
            hit.skillID = "StatusesBack";
            hit.skillCategory = by.skillCategory; // without it the game finds no numbers for a status
            hit.damage = 1;
            hit.attackerPosition = by.transform.position;
            hit.targetPosition = Wizard.transform.position;
            Wizard.health.invulnerable = false;
            Wizard.health.TakeDamage(hit, by, true);
        }

        private void Judge()
        {
            _running = null;
            foreach (var round in _rounds)
            {
                bool refused = round.Way == Way.Refused, runs = round.EndsThen > 0f;
                // On the third screen the copy may hear of the blow before it has begun the dash: then it has washed nothing off, and has to have the status all the same.
                bool wasThere = round.EndsAt > 0f && round.Looked
                    && (IsHost ? round.Dashed == !refused && round.Hit == refused && (round.Way != Way.Plain || round.Plain > 0) : !IsStriker || round.Dashed && round.Washed && round.Due == round.OnAHit);
                string says = $"the status {(round.EndsAt > 0f ? "ran" : "never ran")}, dashed: {round.Dashed}, washed off: {round.Washed}, hit: {round.Hurt}, as a hit was due: {round.Due}, looked: {round.Looked}";
                float apart = round.EndsThen - round.EndsAt;
                if (!wasThere) Check(round.Name, false, "nothing was tested: " + says);
                else Check(round.Name, round.Way == Way.Real ? !runs : runs && Mathf.Abs(apart) <= Alike,
                    $"{round.Kind} {(runs ? $"runs, and ends {apart:F2} s later than before the dash, {Alike} at most" : "is gone")}; {says}");
            }
            int wanted = _rounds.Count(round => round.Way != Way.Real);
            if (IsStriker) Check("put-back", StatusesBack.PutBack == wanted, $"{StatusesBack.PutBack} statuses came back on this screen, {wanted} wanted");
        }
    }
}
#endif
