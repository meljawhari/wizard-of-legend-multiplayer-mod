#if DEBUG
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // fight-length: are fights too easy with three or four wizards? Run it with 2, 3 and 4 copies.
    // The bots fight the same waves twice, first with "Group Balance" at Original, then By Group.
    //   wave-cleared    the bots themselves killed the whole wave
    //   enemy-health    off: the same health in every wave; on: times 1 / 1.2 / 1.33 for 2 / 3 / 4 wizards, as there are more of them on a floor
    // There are as many more enemies by group as a room has then: 4 / 5 / 6 for 2 / 3 / 4 wizards, and 4 with Original.
    //   guests-show-it  every guest shows health and full health of every new enemy
    // Read the "measured" notes. Seconds and damage per wizard with the option off, against those of
    // the run with 2 copies, answer the question. The same numbers with it on show whether the
    // option repairs it. Bots do not dodge, so only compare bots with bots.
    [Scenario("fight-length")]
    internal sealed class FightScalingProof : SoakSession
    {
        private const string FightScene = "IceBossLevel"; // always the same entrance, and empty
        private const int Waves = 4;
        private const float ClearLimitSec = 180f;
        private const float SpawnDistance = 3f;
        // Written out, so that a wrong number in BalanceTable is noticed. By number of wizards.
        private static readonly float[] ToughFactor = { 1f, 1f, 1f, 1.5f / 1.25f, 2f / 1.5f };
        private static readonly int[] Count = { 4, 4, 4, 5, 6 };
        private static readonly string[] Wave = { "Knight", "Rogue", "Archer", "Lancer" };

        private readonly Dictionary<string, float> _plainHealth = new Dictionary<string, float>();
        private readonly int[] _fullHp = new int[NetManager.MaxSlots];
        private int _damageTaken;
        private int _wavesCleared;

        public FightScalingProof(IScenarioHost test) : base(test, false) { }

        protected override void EachFrame() => KeepBossAway(FightScene);

        protected override IEnumerator Play()
        {
            int before = Settings.GetInt(GroupBalance.PresetId);
            Say.Settled = true;
            yield return Measure(false);
            yield return Load(ScenarioGates.HubScene);
            yield return Measure(true);
            Settings.Set(GroupBalance.PresetId, before);
        }

        private IEnumerator Measure(bool tougher)
        {
            Settings.Set(GroupBalance.PresetId, tougher ? BalanceTable.Scaled : BalanceTable.Original);
            yield return Load(FightScene);
            yield return Until("wizards-free", 30f, () => GameController.playerScripts[0].fsm.currentStateName != "Paused");
            NoteFullHp();
            _damageTaken = 0;
            float seconds = 0f, health = 0f;
            for (int i = 0; i < Waves; i++)
            {
                var wave = SpawnWave(tougher ? Count[Guests + 1] : Wave.Length);
                yield return Wait(0.5f); // Enemy.Start sets the health
                CheckHealth(wave, tougher);
                foreach (var e in wave) health += e.health.healthStat.ModifiedValue;
                yield return Until("guests-show-it", 10f, () => { KeepAlive(); return GuestsShow(wave); });
                Test.Pass("guests-show-it", $"{wave.Count} enemies on {Guests} guests");

                float start = Time.unscaledTime;
                Say.Mode = BotMode.Fight;
                yield return Until("wave-cleared", ClearLimitSec, () => { KeepAlive(); return !Living(wave); });
                Say.Mode = BotMode.Idle;
                seconds += Time.unscaledTime - start;
                _wavesCleared++;
                Test.Pass("wave-cleared", $"wave {i + 1} after {Time.unscaledTime - start:F1} s");
                yield return Wait(3f);
            }
            int wizards = Guests + 1;
            Test.Note("measured", $"wizards={wizards} tougher={tougher} seconds={seconds:F1} enemies={(tougher ? Count[wizards] : Wave.Length)} enemyHealth={health:F0} " +
                                  $"damagePerWizard={_damageTaken / (float)wizards:F0}");
        }

        private static List<Enemy> SpawnWave(int count)
        {
            Vector3 centre = GameController.playerScripts[0].transform.position;
            var wave = new List<Enemy>();
            for (int i = 0; i < count; i++)
            {
                float angle = 2f * Mathf.PI * i / count;
                Vector3 at = centre + SpawnDistance * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                // The survival-room kind: alerted, and never loses sight of the wizards.
                wave.Add(Enemy.Spawn(Wave[i % Wave.Length], at, Level.levelContainer, false, true, false, true, false));
            }
            return wave;
        }

        private void CheckHealth(List<Enemy> wave, bool tougher)
        {
            float factor = tougher ? ToughFactor[Guests + 1] : 1f;
            for (int i = 0; i < wave.Count; i++)
            {
                float actual = wave[i].health.healthStat.ModifiedValue;
                string kind = Wave[i % Wave.Length];
                if (!_plainHealth.TryGetValue(kind, out float plain)) _plainHealth[kind] = plain = actual;
                if (Mathf.Abs(actual - plain * factor) > 0.01f)
                {
                    Test.Fail("enemy-health", $"{kind} has {actual}, expected {plain} x {factor}");
                    return;
                }
            }
            Test.Pass("enemy-health", $"x{factor}");
        }

        // One that is gone again has nothing left to show, and one that has no number yet is not there (fight-length 2026-12-29_23-34-33: the test itself broke off here).
        private bool GuestsShow(List<Enemy> wave) => EveryGuest(g => wave.TrueForAll(e => e == null || e.health.CurrentHealthValue <= 0
            || e.GetComponent<EnemyNetId>() is EnemyNetId its && its != null && g.World.Enemies.TryGetValue(its.Id, out var shown)
            && shown.Hp == e.health.CurrentHealthValue && shown.MaxHp == (int)e.health.healthStat.ModifiedValue));

        private static bool Living(List<Enemy> wave)
        {
            foreach (var e in LivingEnemies())
                if (wave.Contains((Enemy)e)) return true;
            return false;
        }

        private void NoteFullHp()
        {
            for (int slot = 0; slot <= Guests; slot++)
                _fullHp[slot] = GameController.playerScripts[slot].health.CurrentHealthValue;
        }

        // A dead wizard would change the number of fighters. The damage is counted and healed.
        private void KeepAlive()
        {
            for (int slot = 0; slot <= Guests; slot++)
            {
                var health = GameController.playerScripts[slot].health;
                int lost = _fullHp[slot] - health.CurrentHealthValue;
                if (lost <= 0) continue;
                _damageTaken += lost;
                health.CurrentHealthValue = _fullHp[slot];
            }
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host compares what the guests show
            if (_wavesCleared == 2 * Waves) Test.Pass("all-waves", $"{_wavesCleared} waves, {BotDamage} damage by the bots");
            else Test.Fail("all-waves", $"only {_wavesCleared} of {2 * Waves}");
        }
    }
}
#endif
