#if DEBUG
using System.Collections;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // boss-fight (2, 3 or 4 instances, suite scaling): for how much of a whole fight is a boss held in its stun? The bots beat the ice boss twice, with Original and By Group.
    // Not the fire boss: one of his shurikens flew through the arena's wall on the host in each of two fights (2027-01-01_21-24-37, O1159).
    //   boss-beaten     they did, without help
    //   boss-was-held   he was stunned at least once in each fight
    // Read the "measured" notes of the three runs: seconds, share of them in the stun, stuns. Bots do not play like people, so only compare bots with bots.
    [Scenario("boss-fight")]
    internal sealed class BossFightProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel";
        private const float LimitSec = 30f, FightSec = 150f, AfterSec = 1f;

        private readonly int[] _full = new int[NetManager.MaxSlots];
        private Boss? _boss;
        private string _was = "";
        private float _held, _rested;
        private int _stuns, _rests, _beaten;

        public BossFightProof(IScenarioHost test) : base(test, false) { }

        protected override string? CannotRun => Guests >= 1 && Guests <= 3 ? null : "this test is for two to four wizards";

        protected override void Obey(string[] order, bool isNew, float now) { } // the guests only fight

        protected override void EachFrame()
        {
            if (!Test.IsHostRole || _boss == null) return;
            foreach (int slot in Party()) // a dead wizard would be one fewer
                if (Wizard(slot) is Player wizard && wizard.health != null && !wizard.IsDead)
                {
                    _full[slot] = Mathf.Max(_full[slot], wizard.health.CurrentHealthValue);
                    wizard.health.CurrentHealthValue = _full[slot];
                }
            string state = _boss.fsm.currentStateName;
            if (state == "Hurt") _held += Time.deltaTime;
            if (state == "Idle") _rested += Time.deltaTime;
            if (state == _was) return;
            if (state == "Hurt") _stuns++;
            if (state == "Idle") _rests++;
            _was = state;
        }

        protected override IEnumerator Play()
        {
            int before = Settings.GetInt(GroupBalance.PresetId);
            Say.Settled = true;
            foreach (int preset in new[] { BalanceTable.Original, BalanceTable.Scaled })
            {
                Settings.Set(GroupBalance.PresetId, preset);
                yield return Load(ScenarioGates.HubScene);
                yield return Load(Room);
                yield return Until("free", LimitSec, () => Party().TrueForAll(slot => IsFree(Wizard(slot))));
                HostPlaces.PutQuietly(Wizard(0), (Vector2)SceneThings.One<BossRoomEventHandler>().GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
                yield return Until("boss-fights", LimitSec, () => AttackMeetsProof.FightingBoss() != null);
                yield return Fight(preset);
            }
            Settings.Set(GroupBalance.PresetId, before);
        }

        private IEnumerator Fight(int preset)
        {
            var boss = AttackMeetsProof.FightingBoss()!;
            float health = boss.health.healthStat.ModifiedValue, start = Time.time;
            _held = _rested = 0f;
            _stuns = _rests = 0;
            _was = "";
            _boss = boss;
            Say.Mode = BotMode.Fight;
            yield return Until("boss-beaten", FightSec, () => boss == null || boss.health.CurrentHealthValue <= 0);
            Say.Mode = BotMode.Idle;
            _boss = null;
            _beaten++;
            float seconds = Time.time - start;
            string name = BalanceTable.Presets[preset].Replace(" ", "");
            Test.Note("measured", $"wizards={Guests + 1} {name} health={health:F0} seconds={seconds:F1} stunned={_held:F1} share={100f * _held / seconds:F0}% stuns={_stuns} rests={_rests} resting={_rested:F1}");
            if (_stuns > 0) Test.Pass("boss-was-held", $"{name}: {_stuns} times");
            else Test.Fail("boss-was-held", $"{name}: nothing was tested, no blow stunned him in {seconds:F1} s");
            yield return Wait(AfterSec);
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // measured on the host
            if (_beaten == 2) Test.Pass("both-fights", "2 of 2");
            else Test.Fail("both-fights", $"only {_beaten} of 2");
        }
    }
}
#endif
