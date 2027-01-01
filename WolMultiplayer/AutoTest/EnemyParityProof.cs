#if DEBUG
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // enemy-parity (2 instances): on a tier floor the host spawns one enemy of each family next to
    // the wizards, lets it fight and kills it; the last one is a summoner.
    //   families       both sides: every family appeared, and entered a state other than Idle
    //   attacks        guest: exactly the families that fired projectiles on the host fired here too
    //   minions        both sides: minions appeared, all with an id; none is left at the end
    //   wizard-hits    both sides: enemies of the first families stunned a wizard. The host decides
    //                  every hit and refills the wizards' HP.
    //   no-own-hits    guest: its wizard did not die, and every stun of a wizard came with one from
    //                  the host
    //   no-faults      no message handler and no enemy state threw
    // With SyncRecord on, SyncCompare compares states, projectiles, effects and minions in detail.
    [Scenario("enemy-parity")]
    internal sealed class EnemyParityProof : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, GoFloor, AwaitFloor, Fight, Settle }

        private const string Floor = "Ice";
        private const string DeadState = "Dead";
        private const string IdleState = "Idle";
        private const string HurtState = "Hurt";
        private const string SummonerFamily = "FrostSummoner";
        // Keys of Enemy.EnemyPrefabObjects.
        private static readonly string[] Families =
        {
            "Ghoul", "Blob", "BlobSpitter", "Coffin", "MovingStatue", "Archer", "Knight", "Rogue", "Lancer",
            "FrostArcher", "FrostKnight", "FrostMage", "FrostRogue", "FrostLancer", "EarthMage", SummonerFamily
        };

        private const float ConnectTimeoutSec = 120f;
        private const float ConnectRetrySec = 5f;
        private const float SetupTimeoutSec = 90f;
        private const float FloorTimeoutSec = 90f;
        private const float FloorSettleSec = 5f;    // the load just asked for has begun by then
        private const int HittingFamilies = 4;      // the first ones, all melee or spitting
        private const float FightSec = 8f;
        private const float SummonerSec = 30f;
        private const float GuestTimeoutSec = 300f;
        private const float KillTimeoutSec = 60f;
        private const float SettleSec = 5f;
        private const float SpawnDistance = 3f;
        private const float SpawnRoom = 0.5f;       // free ground around the enemy

        private readonly IScenarioHost _host;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _hubReady = new HubRendezvous(1);
        private readonly HashSet<string> _seen = new HashSet<string>();
        private readonly HashSet<string> _fought = new HashSet<string>();
        private readonly HashSet<int> _minions = new HashSet<int>();
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private int _next;
        private Enemy? _enemy;
        private float _enemySince;
        private int _projectiles;
        private readonly HashSet<string> _fired = new HashSet<string>();
        private readonly StageFile _hostFired = new StageFile("enemy-parity");
        private bool _minionWithoutId;
        private bool _died;
        private int _stuns;
        // Guest: stuns the host sent and stuns seen here, by time, until they are matched.
        private const float SameStunSec = 0.5f;
        private const float HostFiredTimeoutSec = 20f;
        private readonly List<float> _hostStuns = new List<float>();
        private readonly List<float> _seenStuns = new List<float>();
        private int _hostStunsBefore, _ownStuns;
        private readonly bool[] _stunned = new bool[2];
        private int _faultsBefore, _readBefore;

        public string[] RequiredTags =>
            new[] { "W2B.floor", "W2B.families", "W2B.minions" };

        public string[] ResidueTags => new string[0];

        public EnemyParityProof(IScenarioHost host)
        {
            _host = host;
            _boot = new F4HostBootstrapper(host, "host-bootstrap");
            DebugMarkers.Ensure(_host.ScenarioName, _host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(BotPolicy);
        }

        // The wizards stand still; the guest reports when it is past its hub checks.
        private InputState BotPolicy()
        {
            var state = new InputState();
            if (!_host.IsHostRole && _phase == Phase.AwaitFloor && SceneManager.GetActiveScene().name == ScenarioGates.HubScene)
                _hubReady.Beat(state);
            return state;
        }

        public void Tick(float now)
        {
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.AwaitConnect: TickAwaitConnect(now); break;
                case Phase.Setup: TickSetup(now); break;
                case Phase.GoFloor: TickGoFloor(now); break;
                case Phase.AwaitFloor: TickAwaitFloor(now); break;
                case Phase.Fight: TickFight(now); break;
                case Phase.Settle: TickSettle(now); break;
            }
        }

        private void EnterPhase(Phase p, float now) { _phase = p; _phaseStart = now; }

        private bool TimedOut(float now, float limit, string check, string why)
        {
            if (now - _phaseStart <= limit) return false;
            _host.Fail(check, why);
            Finish();
            return true;
        }

        private void Finish()
        {
            Projectile.projectileSpawnEvent -= CountProjectile;
            _host.Finish();
        }

        private static bool WizardsPresent()
        {
            if (LoadingScreen.loading) return false;
            var scripts = GameController.playerScripts;
            return scripts != null && scripts.Length >= 2 && scripts[0] != null && scripts[1] != null;
        }

        private void TickBoot(float now)
        {
            if (_host.IsHostRole) _hostFired.Clear();
            if (NetManager.State == ConnectionState.Idle)
            {
                if (_host.IsHostRole) NetManager.StartHost();
                else NetManager.StartClient(Plugin.HostIP.Value);
            }
            EnterPhase(Phase.AwaitConnect, now);
        }

        private void TickAwaitConnect(float now)
        {
            if (!_host.IsHostRole && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + ConnectRetrySec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            bool joined = _host.IsHostRole
                ? NetManager.PeerSlotCount >= 1
                : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
            if (joined)
            {
                _host.Pass("joined", _host.IsHostRole ? "guest slotted" : $"slot {NetManager.OwnSlot}");
                EnterPhase(Phase.Setup, now);
                return;
            }
            TimedOut(now, ConnectTimeoutSec, "joined", "no session in time");
        }

        private void TickSetup(float now)
        {
            if (_boot.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            if (WizardsPresent() && SceneManager.GetActiveScene().name == ScenarioGates.HubScene)
            {
                if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
                EnterPhase(_host.IsHostRole ? Phase.GoFloor : Phase.AwaitFloor, now);
                return;
            }
            TimedOut(now, SetupTimeoutSec, "hub", "wizards missing");
        }

        private void TickGoFloor(float now)
        {
            if (LoadingScreen.loading || _hubReady.Poll(_host, now - _phaseStart) != Gate.Open) return;
            GameController.LoadLevel(Floor);
            EnterPhase(Phase.AwaitFloor, now);
        }

        private void TickAwaitFloor(float now)
        {
            bool ready = SceneManager.GetActiveScene().name == Floor && WizardsPresent() && !LayoutGenerator.isGenerating
                         && !SpawnSync.HostGenActive && !SpawnSync.ClientGenActive;
            if (!ready || (_host.IsHostRole && now - _phaseStart < FloorSettleSec))
            {
                TimedOut(now, FloorTimeoutSec, "floor", $"never reached {Floor}");
                return;
            }
            GameController.PauseAllPlayers(state: false);
            CoverageProbe.Hit("W2B.floor");
            _host.Pass("floor", Floor);
            Projectile.projectileSpawnEvent += CountProjectile;
            _faultsBefore = NetManager.HandlerFaults;
            _readBefore = NetManager.MessagesRead;
            _hostStunsBefore = WizardHitSync.Stuns;
            EnterPhase(Phase.Fight, now);
        }

        private void CountProjectile(Projectile projectile)
        {
            if (!(projectile.parentEntity is Enemy enemy)) return;
            _projectiles++;
            _fired.Add(EnemyStateSync.KeyOf(enemy));
        }

        private void TickFight(float now)
        {
            Watch();
            if (_host.IsHostRole) HostFight(now);
            else GuestFight(now);
        }

        // What this instance shows of the enemies the host spawned for the test.
        private void Watch()
        {
            foreach (var pair in EnemyStateSync.SnapshotIds())
            {
                if (pair.Key < EnemyStateSync.DynamicBase || pair.Value.fsm == null) continue;
                string family = EnemyStateSync.KeyOf(pair.Value);
                string state = pair.Value.fsm.currentStateName;
                _seen.Add(family);
                if (state.Length > 0 && state != IdleState && state != DeadState) _fought.Add(family);
            }
            for (int slot = 0; slot < _stunned.Length; slot++)
            {
                var wizard = GameController.playerScripts[slot];
                bool stunned = wizard != null && wizard.fsm != null && wizard.fsm.currentStateName == HurtState;
                if (stunned && !_stunned[slot]) { _stuns++; _seenStuns.Add(Time.unscaledTime); }
                _stunned[slot] = stunned;
            }
            MatchStuns(Time.unscaledTime);
            foreach (var minion in LiveMinions())
            {
                var netId = minion.GetComponent<EnemyNetId>();
                if (netId == null) _minionWithoutId = true;
                else _minions.Add(netId.Id);
            }
        }

        // Guest: a wizard is stunned here only when the host says so. A stun without the host's word
        // at about the same time is one that this copy decided by itself.
        private void MatchStuns(float now)
        {
            if (_host.IsHostRole) return;
            for (; _hostStunsBefore < WizardHitSync.Stuns; _hostStunsBefore++) _hostStuns.Add(now);
            for (int i = _seenStuns.Count - 1; i >= 0; i--)
            {
                int match = _hostStuns.FindIndex(at => Mathf.Abs(at - _seenStuns[i]) <= SameStunSec);
                if (match >= 0) _hostStuns.RemoveAt(match);
                else if (now - _seenStuns[i] <= SameStunSec) continue; // the word may still come
                else _ownStuns++;
                _seenStuns.RemoveAt(i);
            }
            _hostStuns.RemoveAll(at => now - at > 2f * SameStunSec);
        }

        private static List<Entity> LiveMinions()
        {
            var minions = new List<Entity>();
            foreach (var minion in SceneThings.All<BasicMinion>())
                if (minion.isEnemy) minions.Add(minion);
            foreach (var seeker in SceneThings.All<Seeker>())
                if (seeker.isEnemy) minions.Add(seeker);
            return minions;
        }

        private void HostFight(float now)
        {
            foreach (var wizard in GameController.playerScripts)
            {
                if (wizard == null) continue;
                wizard.health.invulnerable = _next > HittingFamilies;
                wizard.health.CurrentHealthValue = (int)wizard.health.healthStat.ModifiedValue;
            }

            if (_enemy != null)
            {
                bool summoner = Families[_next - 1] == SummonerFamily;
                float fought = now - _enemySince;
                if (fought < FightSec || (summoner && _minions.Count == 0 && fought < SummonerSec)) return;
                if (fought > KillTimeoutSec)
                {
                    _host.Fail("families", $"{Families[_next - 1]} cannot be killed (state {_enemy.fsm.currentStateName})");
                    Finish();
                    return;
                }
                if (_enemy.fsm.currentStateName != DeadState)
                    _enemy.health.TakeDamage(new AttackInfo { skillID = "EnemyParityTest", damage = 99999 });
                return;
            }
            if (_next == Families.Length) { EnterPhase(Phase.Settle, now); return; }

            string family = Families[_next];
            if (!FindPlace(GameController.playerScripts[0].transform.position, out Vector3 at))
            {
                _host.Fail("families", $"no free ground for {family} around the host's wizard at {at}");
                Finish();
                return;
            }
            _next++;
            DebugMarkers.StatusText = "fighting " + family;
            _enemy = Enemy.Spawn(family, at, null, dropLoot: false, alerted: true, spawnCard: false);
            _enemySince = now;
        }

        // The hits push the wizard around on a random floor. An enemy in a pit or behind a wall finds
        // no way to anybody and stays in Idle, so it gets free ground in sight of the wizard.
        internal static bool FindPlace(Vector3 wizard, out Vector3 at)
        {
            foreach (float distance in new[] { SpawnDistance, SpawnDistance - 1f })
                for (int angle = 0; angle < 360; angle += 45)
                {
                    at = wizard + Quaternion.Euler(0f, 0f, angle) * Vector3.right * distance;
                    if (Physics2D.Linecast(wizard, at, ChaosCollisions.layerAll).collider == null
                        && Physics2D.OverlapCircle(at, SpawnRoom, ChaosCollisions.layerAll) == null) return true;
                }
            at = wizard;
            return false;
        }

        private void GuestFight(float now)
        {
            if (NetManager.OwnSlot < 0)
            {
                _host.Fail("session", $"lost during the fight; seen {Join(_seen)}");
                Finish();
                return;
            }
            var own = GameController.playerScripts[NetManager.OwnSlot];
            if (own != null && own.fsm != null && own.fsm.currentStateName == DeadState) _died = true;
            if (_seen.Contains(SummonerFamily) && !SummonerAlive()) { EnterPhase(Phase.Settle, now); return; }
            TimedOut(now, GuestTimeoutSec, "families", $"the last one never came; seen {Join(_seen)}");
        }

        private static bool SummonerAlive()
        {
            // The floor can have a summoner of its own, which nobody fights.
            foreach (var pair in EnemyStateSync.SnapshotIds())
                if (pair.Key >= EnemyStateSync.DynamicBase && EnemyStateSync.KeyOf(pair.Value) == SummonerFamily) return true;
            return false;
        }

        private void TickSettle(float now)
        {
            MatchStuns(now);
            if (now - _phaseStart < SettleSec) return;
            string mine = Sorted(_fired), hosts = "";
            if (_host.IsHostRole) _hostFired.Write("fired " + mine);
            else
            {
                hosts = _hostFired.Read();
                if (hosts == "" && now - _phaseStart < HostFiredTimeoutSec) return;
            }

            var idle = new List<string>();
            foreach (string family in Families)
                if (!_fought.Contains(family)) idle.Add(family + (_seen.Contains(family) ? " (only Idle)" : " (not seen)"));
            Check("families", idle.Count == 0, idle.Count == 0 ? Join(_fought) : "missing: " + Join(idle));
            if (idle.Count == 0) CoverageProbe.Hit("W2B.families");

            Check("wizard-hits", _stuns > 0, $"{_stuns} stuns seen");
            if (!_host.IsHostRole)
            {
                Check("attacks", _projectiles > 0 && hosts == "fired " + mine,
                    $"{_projectiles} enemy projectiles; here fired {mine}; the host: {(hosts == "" ? "no word" : hosts)}");
                _host.None("no-own-hits", _ownStuns + (_died ? 1 : 0), _stuns, $"stuns seen without the host, {WizardHitSync.Stuns} from the host, died={_died}");
            }
            int left = LiveMinions().Count;
            bool minionsOk = _minions.Count > 0 && !_minionWithoutId && left == 0;
            Check("minions", minionsOk, $"{_minions.Count} with an id, one without={_minionWithoutId}, {left} left");
            if (minionsOk) CoverageProbe.Hit("W2B.minions");

            _host.None("no-faults", NetManager.HandlerFaults - _faultsBefore, NetManager.MessagesRead - _readBefore, "messages ended in a fault");
            _host.Note("enemy-parity", $"tested {Join(Families)}; projectiles {_projectiles}; minions {_minions.Count}");
            Finish();
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private static string Sorted(ICollection<string> names)
        {
            var all = new List<string>(names);
            all.Sort(string.CompareOrdinal);
            return Join(all);
        }

        private static string Join(ICollection<string> names)
        {
            var all = new string[names.Count];
            names.CopyTo(all, 0);
            return string.Join(",", all);
        }
    }
}
#endif
