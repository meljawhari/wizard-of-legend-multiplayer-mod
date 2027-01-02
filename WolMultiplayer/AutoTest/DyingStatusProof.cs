#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // dying-status   in the wide room of the ice boss. One blow slows an enemy, lights it and so on, and the next one kills it in the same frame of the host: the guest hears that as well.
    // Each status that the game has a sound for (Burn, Slow, Poison, Chaos), and the two ways in which the word of it comes too late:
    //   <status>-no-health   the guest's enemy has no health left, and has not died yet (relics-4 2027-01-02_10-22-45, 103.9 s)
    //   <status>-dead        it has died (clear-view-4p 2027-01-02_03-03-03, 81.4 s)
    // Both are a matter of one frame, so the guest looks at the word no sooner than that, and for the first hears of the death after it. What counts there is what sounds while it does.
    // dying-status-versus plays the second with a minion, which is gone at once: the arena has no enemies.
    // Without the fix (EnemyStatusSync.cs, Show without the line with Sound) all fail, the guest hears none. ArrivalOf without FellJustNow: *-dead fail.
    [Scenario("dying-status")]
    [Scenario("dying-status-versus")]
    internal sealed class DyingStatusProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", NoHealth = "no-health", Dead = "dead", Watches = "watches", Looked = "looked";
        private const int Tries = 5;
        private const float LimitSec = 10f, SettleSec = 0.5f, Away = 4f, GuestMakesItSec = 2f, MinionLivesSec = 60f;
        private const int MinionHealth = 1000;
        private static readonly StatusKind[] Kinds = { StatusKind.Burn, StatusKind.Slow, StatusKind.Poison, StatusKind.Chaos };
        private static readonly string[] Sounds = { "FlameLight", "SlowEffect", "ImpactPoison", "ChaosLightningCrackle" };
        private static readonly System.Reflection.FieldInfo News = AccessTools.Field(typeof(EnemyStatusSync), "_news");

        private BossRoomEventHandler? _room;
        private static string _sound = "";
        private static bool _listens; // the status begins in this very call
        private static int _heard;
        // Guest.
        private static int _watched = -1;
        private static bool _untilDead;
        private static string _cameWith = "";
        private static EnemyDeath? _death; // kept until the word of the status was looked at
        private static bool _quietly;

        public DyingStatusProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _watched = -1;
            _listens = false;
            _death = null;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), "ClientKill"), prefix: new HarmonyMethod(typeof(DyingStatusProof), nameof(MayDie)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), postfix: new HarmonyMethod(typeof(DyingStatusProof), nameof(Sounded)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStatusSync), "Tick"), prefix: new HarmonyMethod(typeof(DyingStatusProof), nameof(MayLook)),
                postfix: new HarmonyMethod(typeof(DyingStatusProof), nameof(HasLooked)));
        }

        public override Func<IEnumerable<string>> StepNames => () => Kinds.SelectMany(kind => Versus ? new[] { Name(kind, Dead) } : new[] { Name(kind, NoHealth), Name(kind, Dead) });

        private static string Name(StatusKind kind, string moment) => kind.ToString().ToLowerInvariant() + "-" + moment;

        private static void Sounded(string __0, bool __runOriginal)
        {
            if (_listens && __runOriginal && __0 == _sound) _heard++;
        }

        // Guest: as if the word had come in the frame in which the enemy has no health any more, or in that of its death.
        private static bool MayLook()
        {
            if (_watched < 0 || ((EarlyNews<EnemyStatus>)News.GetValue(null)).Count == 0) return true;
            var enemy = EnemyStateSync.EntityOf(_watched);
            if (enemy != null && _death != null) enemy.health.CurrentHealthValue = 0; // here and not as it came: an older word of the stream can give it back in the same frame
            if (enemy != null && (_untilDead || enemy.health.healthStat.CurrentValue > 0f)) return false;
            _cameWith = enemy != null ? NoHealth : Dead;
            _watched = -1;
            _listens = true;
            return true;
        }

        private static void HasLooked()
        {
            _listens = false;
            if (_watched >= 0 || !(_death is EnemyDeath death)) return;
            _death = null;
            EnemyStateSync.ClientKill(death, _quietly);
        }

        // Guest: mostly the death takes the health along. For *-no-health the news that it is gone comes first, as it does when the host's enemy dies a frame after the blow.
        private static bool MayDie(EnemyDeath __0, bool __1)
        {
            if (_watched < 0 || _untilDead || __0.Id != _watched) return true;
            _death = __0;
            _quietly = __1;
            return false;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            for (int i = 0; i < Kinds.Length; i++)
            {
                int kind = i;
                if (!Versus) yield return Only(Name(Kinds[kind], NoHealth), () => Dies(kind, NoHealth));
                yield return Only(Name(Kinds[kind], Dead), () => Dies(kind, Dead));
            }
        }

        private IEnumerator Dies(int kind, string moment)
        {
            string step = Name(Kinds[kind], moment), all = "";
            for (int i = 0; i < Tries; i++)
            {
                Vector2 middle = Versus ? SpellSweepProof.OpenPlace((Wizard(0).transform.position + Wizard(Guest).transform.position) / 2f) : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
                if (!Versus)
                {
                    HostPlaces.Put(Wizard(0), middle + Away * Vector2.down);
                    HostPlaces.Put(Wizard(Guest), middle + Away * Vector2.down + 2f * Vector2.right);
                }
                Entity? enemy = Versus ? Summon(middle) : Enemy.Spawn("Knight", middle, Level.levelContainer, false, true, false, true, false);
                if (enemy == null)
                {
                    Test.Fail(step, "nothing was tested: no minion came");
                    yield break;
                }
                if (enemy is Enemy knight) HarmlessEnemy.Make(knight);
                yield return Within(LimitSec, () => EnemyStateSync.HasId(enemy) && enemy.fsm != null && enemy.fsm.currentState != null);
                if (Versus)
                {
                    enemy.enabled = false; // it would go for somebody
                    enemy.transform.position = middle;
                    enemy.rigidbody2D.velocity = Vector2.zero;
                    yield return Wait(GuestMakesItSec); // the guest makes one that it lacks after a second (MinionPairs.CreateSec)
                }
                Order("watch", enemy.GetComponent<EnemyNetId>().Id.ToString(), moment, kind.ToString());
                yield return Until("guest-watches", LimitSec, () => GuestSays() == Watches);
                yield return Wait(SettleSec);
                enemy.enabled = true;
                _sound = Sounds[kind];
                _heard = 0;
                // Of this one the game plays a sound only as it is made longer. All in one frame: a minion that stands still here has no clocks, and its copy's went on.
                if (Kinds[kind] == StatusKind.Chaos) enemy.dotManager.AddDot(Status(Kinds[kind], enemy, Wizard(0)));
                _listens = true;
                enemy.dotManager.AddDot(Status(Kinds[kind], enemy, Wizard(0)));
                _listens = false;
                int here = _heard;
                enemy.health.TakeDamage(new AttackInfo { skillID = "DyingStatusTest", damage = 99999 });
                yield return Within(LimitSec, () => GuestSays().StartsWith(Looked, StringComparison.Ordinal));
                string[] said = GuestSays().Split(' '); // with what the word came, and how often it was heard
                yield return Wait(SettleSec);
                if (here != 1 || said.Length < 3 || said[1] != moment)
                {
                    all += $"{here} on the host, the guest says '{string.Join(" ", said)}'; ";
                    continue;
                }
                string detail = $"{Sounds[kind]} {here} on the host, {said[2]} on the guest" + (all == "" ? "" : ", before that: " + all);
                if (said[2] == "1") Test.Pass(step, detail);
                else Test.Fail(step, detail);
                yield break;
            }
            Test.Fail(step, $"nothing was tested, {Tries} tries: {all}");
        }

        private static DoTEffect Status(StatusKind kind, Entity on, Player by)
        {
            switch (kind)
            {
                case StatusKind.Burn: return new BurnDoTEffect(by.skillCategory, 1, on, by);
                case StatusKind.Slow: return new SlowDotEffect(by.skillCategory, 1, on, by);
                case StatusKind.Poison: return new PoisonDotEffect(by.skillCategory, 1, on, by);
                default: return new ChaosDotEffect(by.skillCategory, 1, on, by);
            }
        }

        // The host alone: one of the guest's wizard, which the guest hears of and makes too.
        private static Entity? Summon(Vector2 at)
        {
            var arcana = Wizard(Guest).skillsDict.Values.OfType<Player.UseEarthMinion>().FirstOrDefault();
            if (arcana == null) return null;
            arcana.summonDuration = MinionLivesSec;
            arcana.summonHealth = MinionHealth;
            arcana.spawnLocation = at;
            return arcana.SummonMinion();
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole) return;
            if (isNew)
            {
                _cameWith = "";
                _death = null;
                _heard = 0;
                _sound = Sounds[int.Parse(order[4])];
                _untilDead = order[3] == Dead;
                _watched = int.Parse(order[2]);
            }
            if (_cameWith != "") Answer(order, $"{Looked} {_cameWith} {_heard}");
            else if (_watched >= 0 && EnemyStateSync.EntityOf(_watched) != null) Answer(order, Watches);
        }

        protected override void Judge(bool isHost) { } // all is said as it goes along

        protected override void EachFrame()
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
        }
    }
}
#endif
