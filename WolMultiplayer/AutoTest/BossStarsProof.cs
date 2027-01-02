#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // boss-stars (2 instances, co-op: versus has none of these): the stars over a stunned boss go by the host's clock (BossStars)
    //   two-blows-dummy, -small, -FireBoss, -FinalBoss (his second form)   two blows in one frame, of which the guest hears as one, and a third when a stun of one blow alone would be over: on both screens
    //                the stars turn from the first blow to the end of the stun
    //   stars-gone-dummy, -small, -FireBoss, -FinalBoss  the host's stars have gone out as the next blow comes, and the game shows no new ones: the guest's go too
    // Not here: the pinata, whose prefab the game can only place with its room. It has the same code (BossStars.ClockOf), and tools/PatchCheck/StunStars.cs has it in its list.
    // Without the fix: in BossStars.cs, SaysAClock in Prepare and Begun taken as false ("return;" at the top of both), and Stay "=> false". Expected then: two-blows-* fail, the guest's stars are
    // missing from the time of one blow on, and stars-gone-* fail, the guest's turn on.
    [Scenario("boss-stars")]
    internal sealed class BossStarsProof : SweepSession, IAutoTestScenario
    {
        private const string TwoBlows = "two-blows", StarsGone = "stars-gone", Dummy = "dummy", Small = "small", Ready = "ready", Watch = "watch", Tell = "say";
        private const string DummyScene = "Hub", SmallScene = "IceBossLevel", SmallKind = "SuperKnight", Hurt = "Hurt";
        private const float LimitSec = 20f, IntroSec = 30f, RiseSec = 60f, StunSec = 8f, AwakeSec = 1f, ShownSec = 0.6f, HeardSec = 0.25f;
        private const float MostApart = 0.1f;   // two messages: the blow and the end of the stun come a little sooner or later
        private const float LeftOfTwo = 0.1f;   // of the time of two blows: one alone would be over, for a boss at two thirds of it and for a small one at 73 %
        private const int Struck = 3; // blows of two-blows
        private static readonly string[] Kinds = { Dummy, Small, "FireBoss", "FinalBoss" };

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("BossStars", true, 0);
        private string _kind = "";   // whom this screen watches, "" = nobody
        private int _number = -1;    // of the stun's state
        private int _blows;          // stuns that this screen showed: two blows in one frame are one
        private bool _ready;         // no stun from before goes on: from now on they count
        private bool _seen;          // stars were there
        private float _dark, _lit;   // seconds of the stun without stars once they were there; seconds with them since the last blow

        public BossStarsProof(IScenarioHost test) : base(test, false) { }

        public override Func<IEnumerable<string>> StepNames => () => Kinds.SelectMany(kind => new[] { NameOfStep(TwoBlows, kind), NameOfStep(StarsGone, kind) });
        private static string NameOfStep(string what, string kind) => what + "-" + kind;

        private static Entity? Target(string kind) =>
            kind == Dummy ? HitCountProof.BossDummyHere()
            : kind == Small ? LivingEnemies().FirstOrDefault(e => e is MiniBoss)
            : AttackMeetsProof.FightingBoss();

        private static bool IsThere(string kind) => !LoadingScreen.loading && Target(kind) is Entity there && there.fsm != null && there.fsm.currentState != null && EnemyStateSync.HasId(there);

        // -- The host's script -------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            foreach (string kind in Kinds)
            {
                string one = kind;
                if (!Test.Wants(NameOfStep(TwoBlows, one)) && !Test.Wants(NameOfStep(StarsGone, one))) continue;
                yield return Meet(one);
                yield return Only(NameOfStep(TwoBlows, one), () => UntilMet(NameOfStep(TwoBlows, one), attempt => TryTwoBlows(attempt, one)));
                yield return Only(NameOfStep(StarsGone, one), () => UntilMet(NameOfStep(StarsGone, one), attempt => TryStarsGone(attempt, one)));
            }
        }

        private IEnumerator Meet(string kind)
        {
            yield return Load(kind == Dummy ? DummyScene : kind == Small ? SmallScene : kind + "Level");
            yield return Until("free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            if (kind == Small)
            {
                var small = Enemy.Spawn(SmallKind, Wizard(0).transform.position + 3f * Vector3.right, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(small);
            }
            else if (kind != Dummy)
            {
                // Beside the middle: something round stands there. The game calls the guest's wizard in.
                var room = SceneThings.One<BossRoomEventHandler>()!;
                HostPlaces.PutQuietly(Wizard(0), (Vector2)room.GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
            }
            yield return Until("there", IntroSec, () => IsThere(kind));
            yield return Wait(AwakeSec);
            if (!(Target(kind) is FinalBoss his)) yield break;
            // His second form, as in last-boss-3. In the first one each stun has its full length from the first blow on (FinalBossHurtState.HandleDurationIncrease), so a blow that is not
            // heard shortens nothing, and two-blows passed without the fix (2027-01-01_22-02-00).
            yield return Until("shield", IntroSec, () => LastBossPuppet.HasBarrier(his));
            his.health.shieldStat.CurrentValue = 0f;
            yield return Until("shield-broken", LimitSec, () => IsStunned(his));
            yield return Wait(HeardSec); // in play too there is time between the end of his shield and that of his health
            his.fsm.ChangeState("Dead", false);
            yield return Until("second-form", RiseSec, () => !his.chaosMode && his.fsm.currentState is FinalBoss.FinalBossReadyState);
        }

        private static void Blow(Entity target) => target.health.TakeDamage(new AttackInfo
        {
            entity = Wizard(0), skillCategory = Wizard(0).skillCategory, skillID = "BossStars", damage = 1, canHitStun = true, hitStunDurationModifier = 1f,
            attackerPosition = Wizard(0).transform.position,
        }, Wizard(0));

        private static bool IsStunned(Entity? one) => one != null && one.fsm != null && one.fsm.currentStateName == Hurt && BossStars.Has(one.fsm.currentState);
        private static bool HasStars(Entity one) => one.fsm.currentState is Entity.HurtState hurt && EnemyStateSync.HasStars(one, hurt);
        private static float Left(Entity one) => !IsStunned(one) ? 0f : ChaosStopwatch.GetRemainingTime(BossStars.ClockOf(one.fsm.currentState));

        // Both screens watch, and the next blow stuns.
        private IEnumerator Open(Attempt attempt, string kind)
        {
            yield return Within(StunSec, () => !IsStunned(Target(kind)));
            Order(Watch, kind);
            yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            var target = Target(kind);
            if (target == null) { attempt.Miss("it is not there any more"); yield break; }
            target.health.CurrentHealthValue = (int)target.health.healthStat.ModifiedValue;
            if (target is Boss boss)
            {
                // Between two attacks. One that was cut 68 ms after its beginning had already lit him on the guest, which saw that go out as armor that breaks (2027-01-01_23-26-19, 38.2 s).
                bool rests = false;
                yield return Within(IntroSec, () => rests = boss.fsm.currentState is Boss.BossReadyState, orNot: "the try is missed then");
                if (!rests) { attempt.Miss("he never got ready between two attacks"); yield break; }
                if (!EnemyArmor.IsOff(boss)) boss.AllowHurtState(true); // the blows come in this same picture
                yield break;
            }
            if (target is MiniBoss small) small.AllowHurtState(true, false, false); // not quietly, as in play
            yield return Wait(HeardSec);
        }

        private IEnumerator TryTwoBlows(Attempt attempt, string kind)
        {
            yield return Open(attempt, kind);
            if (attempt.Missed != null) yield break;
            var target = Target(kind)!;
            Blow(target);
            bool first = IsStunned(target);
            Blow(target);
            float lasts = first && IsStunned(target) ? Left(target) : 0f;
            if (lasts <= 0f) { attempt.Miss($"no blow stunned it: it is in {target.fsm.currentStateName}"); yield break; }
            yield return Within(StunSec, () => Left(target) <= LeftOfTwo * lasts);
            bool third = IsStunned(target);
            if (third) Blow(target);
            if (!third || !IsStunned(target)) { attempt.Miss("the stun was over before the third blow"); yield break; }
            yield return Within(StunSec, () => !IsStunned(target));
            yield return Wait(ShownSec);
            Order(Tell);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] there = GuestSays().Split(' ');
            int blows = int.Parse(there[0], CultureInfo.InvariantCulture);
            if (blows >= Struck) { attempt.Miss($"the guest showed {blows} blows, and the host struck {Struck}: none of them came as one"); yield break; }
            Judge(NameOfStep(TwoBlows, kind), _seen && _dark == 0f && there[1] == "seen" && Number(there[2]) <= MostApart,
                $"stunned for {Text(lasts)} s by two blows and longer by a third; without stars in the stun: {Text(_dark)} s on the host, {there[2]} s on the guest ({there[1]}), which showed {blows} of {Struck} blows");
        }

        private IEnumerator TryStarsGone(Attempt attempt, string kind)
        {
            yield return Open(attempt, kind);
            if (attempt.Missed != null) yield break;
            var target = Target(kind)!;
            Blow(target);
            yield return Wait(HeardSec);
            if (!IsStunned(target) || !HasStars(target)) { attempt.Miss($"no stun with stars: it is in {target.fsm.currentStateName}"); yield break; }
            EnemyStateSync.StarsOf((Entity.HurtState)target.fsm.currentState).Stop(false); // as when their last frame comes before the stun's
            Blow(target);
            if (!IsStunned(target) || HasStars(target)) { attempt.Miss("the next blow brought new ones, or did not stun"); yield break; }
            yield return Within(StunSec, () => !IsStunned(target));
            yield return Wait(ShownSec);
            Order(Tell);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] there = GuestSays().Split(' ');
            if (there[1] != "seen" || there[0] != _blows.ToString(CultureInfo.InvariantCulture)) { attempt.Miss($"the guest showed {there[0]} blows of {_blows}, stars before the last: {there[1]}"); yield break; }
            Judge(NameOfStep(StarsGone, kind), _lit == 0f && Number(there[3]) <= MostApart, $"with stars after the last blow: {Text(_lit)} s on the host, {there[3]} s on the guest");
        }

        private void Judge(string name, bool right, string detail)
        {
            if (right) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        private static string Text(float sec) => sec.ToString("F2", CultureInfo.InvariantCulture);
        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        // -- Every screen ------------------------------------------------------------------------

        private void Look()
        {
            if (_kind == "" || !(Target(_kind) is Entity one) || !IsStunned(one) || !EnemyStateSync.StateNumber(one.fsm, out _, out byte number)) return;
            if (number != _number)
            {
                _number = number;
                _blows++;
                _lit = 0f;
            }
            bool shown = HasStars(one);
            _seen |= shown;
            if (shown) _lit += Time.deltaTime;
            else if (_seen) _dark += Time.deltaTime;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            for (int slot = 0; slot <= Guest; slot++)
                if (Wizard(slot) != null) KeepAlive(Wizard(slot).health, _survive, true);
            if (order[1] == Watch)
            {
                if (isNew)
                {
                    _kind = order[2];
                    _number = -1;
                    _blows = 0;
                    _seen = false;
                    _dark = _lit = 0f;
                    _ready = false;
                }
                if (_ready) Look();
                else if (IsThere(_kind) && !IsStunned(Target(_kind))) _ready = true;
                if (_ready) Answer(order, Ready);
            }
            else if (order[1] == Tell && isNew && !Test.IsHostRole) Answer(order, $"{_blows} {(_seen ? "seen" : "none-seen")} {Text(_dark)} {Text(_lit)}");
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
