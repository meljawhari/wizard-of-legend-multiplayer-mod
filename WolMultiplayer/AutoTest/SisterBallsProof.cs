#if DEBUG
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // sister-balls / sister-balls-versus   A mage lets go of several balls at once. One that touches a wizard keeps the others off that wizard for a quarter of a second, so
    // they fly on. On the host two such balls lie on its wizard: only one may end there. On the guest the host's word ends the first ball, as in a real fight, and only the
    // second lies on the guest's wizard: it must fly on too. Before that, one ball alone shows that a ball there does end at that wizard.
    //   Without the fix: in PropSync.cs, IsOver, leave out the line with TargetCaughtSync.NoteTouch. Expected then: the-other-ball-flies-on fails on the guest.
    // The versus one goes on with two shards of a Frost Wing Dash of the guest's wizard that come to the host's wizard together. On the guest the first ends there, on the host, a
    // moment later, the second. The guest's second must then fly on in the first one's stead, as the host's does.
    //   Without the fix: in PropSync.cs, TakesASistersPlace, return false for a word about a wizard (end.Wizard >= 0). Expected then: the-shards-change-places fails on the guest.
    [Scenario("sister-balls", 0)]
    [Scenario("sister-balls-versus", 1)]
    internal sealed class SisterBallsProof : HubScenario
    {
        private const string Skill = "NeutralMageAttack";
        private const int TestShot = 0x5A11B0; // no cast has this number
        private const float AloneAt = 1f, TwoAt = 2.5f, LookSec = 0.15f; // less than the quarter of a second

        private enum Step { Wait, Alone, Held, Word, Look, Shards, Fly, Done }

        private Step _step;
        private float _from, _stepAt;
        private EnemyFireball? _first, _second;
        private const int FirstShard = TestShot + 1, SecondShard = TestShot + 2;
        private const float ShardSpeed = 10f, Before = 3f, Ahead = 0.6f, HostLaterSec = 0.3f, FlySec = 1f;

        private readonly bool _versus;
        private FrostWingProjectile? _firstShard, _secondShard;
        private bool _shardsGo, _firstMet, _secondMet, _changed;
        private bool _aloneEnded, _firstEnded, _secondEnded;

        public SisterBallsProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 1) => _versus = menuIndex == 1;

        private static Player Own => GameController.playerScripts[NetManager.OwnSlot];

        protected override void Begin(float now)
        {
            _from = now;
            // Every screen has its own balls and shards from here on, at its own wizard. Their sparks and sounds were rows as soon as the test went on for more than two seconds
            // after them (sister-balls-versus 2026-12-29_20-35-21).
            Diagnostics.SyncRecorder.EndFile();
        }

        private static EnemyFireball Ball(Vector2 at)
        {
            var ball = Object.Instantiate(EnemyFireball.Prefab, at, Quaternion.identity).GetComponent<EnemyFireball>();
            // Each lies on this screen's own wizard, and they stand 10 units apart in versus (sister-balls-versus 2026-12-29_14-36-36, 15.1 s).
            Diagnostics.SyncRecorder.Staged(ball.gameObject);
            ball.attackBox.SetAttackInfo(Enemy.globalEnemySkillCategory, Skill, 1, false);
            ball.attackBox.collider.enabled = false; // held, as by its mage
            ball.moveVector = Vector2.zero;
            ball.moveSpeed = 0f;
            ball.flyTime = 2f;
            ball.destroyOnDisable = true;
            ball.Show();
            return ball;
        }

        private static void LetGo(EnemyFireball ball)
        {
            ball.moveVector = Vector2.up;
            ball.moveSpeed = 0.5f; // it is still on the wizard when the look is over
            ball.attackBox.collider.enabled = true;
        }

        private static bool IsOver(Projectile? shot) => shot == null || shot.flagForReset;

        // Of the guest's wizard, on the way to the host's.
        private static FrostWingProjectile Shard(int number, float ahead, float aside)
        {
            Player from = GameController.playerScripts[1], to = GameController.playerScripts[0];
            Vector2 at = to.hurtBoxTransform.position;
            var way = new Vector2(Mathf.Sign(at.x - from.transform.position.x), 0f);
            var shard = Object.Instantiate(FrostWingProjectile.Prefab, at - (Before - ahead) * way + aside * Vector2.up, Globals.GetRotationQuaternion(way)).GetComponent<FrostWingProjectile>();
            Diagnostics.SyncRecorder.Staged(shard.gameObject); // the two screens have them in another order
            shard.parentEntity = from;
            shard.parentObject = from.gameObject;
            shard.destroyOnDisable = true;
            shard.goThroughWalls = true; // one may stand close behind the wizard
            shard.attackBox.SetAttackInfo(from.skillCategory, "FrostWingDash", 1, false);
            shard.moveVector = way;
            shard.moveSpeed = 0f;
            shard.flyTime = FlySec; // its own third of a second was over before the host's word was here (sister-balls-versus 2026-12-29_20-35-21, 18.3 s)
            AttackDice.Renumber(shard, number);
            return shard;
        }

        private static void LetGo(FrostWingProjectile shard)
        {
            shard.moveSpeed = ShardSpeed;
            shard.Release();
        }

        private void Go(Step step, float now)
        {
            _step = step;
            _stepAt = now;
        }

        protected override bool Act(float now)
        {
            Vector2 at = Own.hurtBoxTransform.position;
            switch (_step)
            {
                case Step.Wait:
                    if (now - _from < AloneAt) break;
                    _first = Ball(at);
                    Go(Step.Alone, now);
                    break;
                case Step.Alone:
                    if (now - _stepAt < 0.1f) break; // its Start has run
                    if (_first != null && !_first.attackBox.collider.enabled && !_aloneEnded) LetGo(_first);
                    _aloneEnded |= IsOver(_first);
                    if (now - _from < TwoAt) break;
                    // The guest's first ball lies beside its wizard: only the word can end it.
                    _first = Ball(IsHost ? at : at + 3f * Vector2.right);
                    _second = Ball(at);
                    Go(Step.Held, now);
                    break;
                case Step.Held:
                    if (now - _stepAt < 0.1f) break;
                    LetGo(_first!);
                    if (IsHost) LetGo(_second!);
                    else
                    {
                        AttackDice.Renumber(_first!, TestShot);
                        Vector2 there = _first!.transform.position;
                        PropSync.EndsAt(new Rebound { Flight = TestShot, Target = (byte)NetManager.OwnSlot, X = there.x, Y = there.y });
                    }
                    Go(IsHost ? Step.Look : Step.Word, now);
                    break;
                case Step.Word:
                    if (!IsOver(_first) && now - _stepAt < 1f) break;
                    _firstEnded = IsOver(_first);
                    LetGo(_second!);
                    Go(Step.Look, now);
                    break;
                case Step.Look:
                    _firstEnded |= IsOver(_first);
                    _secondEnded |= IsOver(_second);
                    if (now - _stepAt >= LookSec) Go(_versus ? Step.Shards : Step.Done, now);
                    break;
                case Step.Shards:
                    // More than the quarter of a second after the ball; the host's a moment later, so that the guest's has met the wizard before the word.
                    if (now - _stepAt < (IsHost ? 0.5f + HostLaterSec : 0.5f)) break;
                    _firstShard = Shard(FirstShard, IsHost ? 0f : Ahead, 0.2f);
                    _secondShard = Shard(SecondShard, IsHost ? Ahead : 0f, -0.2f);
                    Go(Step.Fly, now);
                    break;
                case Step.Fly:
                    if (!_shardsGo)
                    {
                        if (now - _stepAt < 0.1f) break; // its Start has run
                        _shardsGo = true;
                        LetGo(_firstShard!);
                        LetGo(_secondShard!);
                        break;
                    }
                    bool first = IsOver(_firstShard), second = IsOver(_secondShard);
                    // Which of them ended while the other flew on.
                    if (!_firstMet && !_secondMet)
                    {
                        _firstMet = first && !second && AttackDice.SeedOf(_secondShard!) == SecondShard;
                        _secondMet = second && !first;
                    }
                    _changed |= _firstMet && !second && AttackDice.SeedOf(_secondShard!) == FirstShard;
                    if (now - _stepAt >= FlySec) Go(Step.Done, now);
                    break;
                case Step.Done:
                    Check("a-ball-alone-ends", _aloneEnded, $"it ended={_aloneEnded}: if it did not, nothing was tested");
                    if (IsHost) Check("the-game-lets-one-touch", _firstEnded != _secondEnded, $"ended: first={_firstEnded} second={_secondEnded}, only one may");
                    else
                    {
                        Check("the-word-ends-the-first", _firstEnded, $"ended={_firstEnded}");
                        Check("the-other-ball-flies-on", !_secondEnded, $"ended={_secondEnded}");
                    }
                    if (_versus && IsHost) Check("the-hosts-second-shard-hit", _secondMet, $"first={_firstMet} second={_secondMet}: if it did not, nothing was tested");
                    else if (_versus)
                    {
                        Check("the-guests-first-shard-hit", _firstMet, $"first={_firstMet} second={_secondMet}: if it did not, nothing was tested");
                        Check("the-shards-change-places", _changed, $"the second goes on as the first={_changed}");
                    }
                    return true;
            }
            return false;
        }
    }
}
#endif
