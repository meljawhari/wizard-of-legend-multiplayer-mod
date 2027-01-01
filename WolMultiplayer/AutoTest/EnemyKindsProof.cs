#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // enemies-* (3 instances): together they go through every enemy that the game has a prefab for. One
    // after the other appears on a floor next to the wizards, the way the rooms spawn them (with a card,
    // alerted), at the difficulty of a run's third tier, where the game allows them all of their skills.
    // Each lives until it has used every attack state it has; then it is wounded, and killed.
    // What it does not do by itself in a while, the host makes it do, with the same change of state as the
    // game's own choice; the note of each enemy says which ("asked"). Most dashes only cross pits, so the host
    // puts one in the way, and the enemy chooses the dash itself. The wizards stand still and
    // do not defend themselves, but nobody dies. Until a kind has hurt both a guest's and the host's wizard, it sees
    // only the one that is still to be hurt; one that has not hurt both comes again beside that one, as some never
    // leave their place and throw where they like within reach, and some die by their own attack. For that the wizard goes away from the
    // others: a bite ends at the first one that it touches, and of three on one spot that was the same one all the time (Apart).
    // Blows push the wizards about, and a thunder rogue followed its strike into a pit a second after it had come. So the wizards
    // go back before each kind to the ground of their room that is farthest from every pit (Gathered). An enemy that all the same
    // falls, or dies by itself, before it has shown everything comes again and shows the rest; if another one killed it, it does not.
    //   difficulty     both sides: the host's
    //   attacks <kind> host: every attack state was used, by one life or by a few together; else the check says how the last one ended
    //   hits <kind>    host: it hurt a guest's wizard and the host's
    //   wizards        guest: every health that a wizard kept for a moment on the host, and the same one at the end,
    //                  when no poison or fire runs on a wizard any more
    //   kinds          both sides: every kind of this part was there
    //   count          guest: the host's enemies, each with its kind, and no other
    //   health         guest: the same full health, and the same after the wound
    //   states         guest: every state that the host's enemy stayed in for a moment
    //   deaths         both sides: none is left
    //   leaps          guest: in every leap of a copy the host alone moves it; one that moved itself threw the wizards it touched
    //   minion-jump    host: a summoner that is suddenly far away (another enemy takes its place for a moment) gets its minion back at
    //                  once, as the game does it, and the minion stays there for a second: back in the next frame, no message would
    //                  tell of it. Guest: the minion went there at once too, with the puff at both ends
    //   ring-at-death  host: the super coffin was killed in its jump and landed all the same; the recordings compare its blocks
    //   parts          both sides: no small blob looks ahead for collisions, which stopped the game for seconds in a heap (BlobSplitSync)
    //   (recordings)   the copies of the super summoner see no wizard, and their pictures turn with the host's all the same
    //   no-faults      no message handler threw
    // A kind that nobody listed lands in "creatures", so a part is never short of one without a word.
    [Scenario("enemies-frost", 0)]
    [Scenario("enemies-earth", 1)]
    [Scenario("enemies-flame", 2)]
    [Scenario("enemies-wind", 3)]
    [Scenario("enemies-thunder", 4)]
    [Scenario("enemies-people-1", People)]
    [Scenario("enemies-people-2", People + 1)]
    [Scenario("enemies-creatures-1", Creatures)]
    [Scenario("enemies-creatures-2", Creatures + 1)]
    [Scenario("enemies-super-1", Supers)]
    [Scenario("enemies-super-2", Supers + 1)]
    internal sealed class EnemyKindsProof : HubScenario
    {
        private const int People = 5, Creatures = 7, Supers = 9; // each of these in two halves
        private static readonly string[] Elements = { "Frost", "Earth", "Flame", "Wind", "Thunder" };
        private static readonly string[] ElementFloors = { "Ice", "Earth", "Fire", "Air", "Lightning" };
        private const string OtherFloor = "Ice";

        // Prefabs that the game never creates: no code names them, by text or by EName, except the table of
        // all prefabs; no spawner in a room names them, and none stands in a room or scene.
        private static readonly string[] Unused = { "Contestant", "Eagle", "Rat", "Spider", "SpikeSpider", "SuperMovingStatue" };

        // The game creates this one only when a blob dies.
        private const string BlobChild = "BlobMini", BlobParent = "Blob";
        // The lightning boss calls these: without a card, which they have no picture for, and never in a survival room.
        private const string MetalOrb = "OrbMetalFamiliar";

        private const string Jumper = "SuperCoffin", ItsJump = "SuperCoffinJumpAttack";
        // Its copies never turn by themselves, as if a wall stood between them and the wizards: the recordings compare its pictures (EnemyPuppets.TurnAsItWalks).
        private const string Blind = "SuperSummoner";
        private const string WindSummoner = "WindSummoner"; // its minion jumped unseen (enemies-wind 2026-12-27_17-50-15, 83.2 s)
        private const string DeadState = "Dead", FlyState = "Fly", OrdinaryAttack = "Attack";
        // The last thing that a metal orb does.
        private const string LastAttack = "SelfDestruct";
        // Between attacks: the game chooses the next one from here.
        private static readonly HashSet<string> Free = new HashSet<string>
            { "Idle", "GoBack", "Chase", "Surround", "Reposition", "Flee", "Roam" };
        // What else is not an attack. Any other state is one.
        private static readonly HashSet<string> NoAttack = new HashSet<string>
            { FlyState, "Spawn", "Ready", "Guard", "Hurt", "Frozen", "Fall", DeadState };

        // These two have no attack in the game. Any other kind without one was not looked at as it should be.
        private static readonly HashSet<string> Harmless = new HashSet<string> { "Dove", "OrbRevolveFamiliar" };

        private const int Tier = 2;                 // counts from 0
        private const float FloorTimeoutSec = 90f;
        private const float FloorSettleSec = 5f;    // the load just asked for has begun by then
        private const float AppearSec = 15f;        // until the card has turned, or the blob has divided
        private const float ShownSec = 1.5f;        // the least that an enemy is there for
        private const float OwnChoiceSec = 6f, SuperOwnChoiceSec = 12f;
        private const float AskEverySec = 1f;
        private const float StuckSec = 5f;          // in one state: asked all the same
        private const float FightTimeoutSec = 45f;
        private const float RestartSec = 0.15f;     // some frames, also of a slow game
        private const int StuckRestarts = 60;       // about a second of it
        private const int Deadly = 99999;
        private const float HitEverySec = 0.5f;
        private const float WoundTimeoutSec = 8f;   // longer than a shield or hiding lasts
        private const float SteadySec = 0.5f;       // a health that a guest must have seen
        private const float KillTimeoutSec = 30f;
        private const float HelpersSec = 10f;       // for a moment in which none of its helpers has just begun something
        private const float BodySec = 4f;           // until a dead enemy is gone
        private const float SeenSec = 0.05f;        // longer than a frame; the first of a rogue's two blows takes 0.14 s
        private const float HeldSec = 0.3f;         // a state that a guest must have seen
        private const float LivedSec = 1f;          // an enemy that a guest must have seen
        private const float SettleSec = 2f;
        private const float RestTimeoutSec = 40f;   // poison and fire on the wizards end long before
        private const float SceneSec = 1f;          // until the floor's own enemies have their ids
        private const float ShownBeforeHitSec = 0.3f; // in one state, so that every screen shows it before the blow
        private const float PitSec = 12f;           // for the dash across a pit; then it is asked like the others
        private const float PitAt = 1f, PitDepth = 0.2f, PitWidth = 3f; // the game looks 1.5 units ahead
        private const float PitNeeds = 1.75f;       // to the target: it lands clear of the pit
        private const float MoveSec = 3f;           // no free ground around the wizard: it goes to an open place
        private const int MostTries = 3;            // of a kind that has not hurt both
        private const int MostLives = 5;            // of a kind that fell or died by itself before it had shown everything
        private const float PitsAway = 8f;          // farther than a strike and the push after it go (3.7 and 3 units)
        private const float PitsNear = 4f;          // nearer than this, the first strike can end in one
        private const float GroundReach = 14f, GroundStep = 1f, OthersAway = 12f;
        private const float Together = 2.5f;        // from the ground that was chosen
        private const float ReadEverySec = 0.5f;
        // Without a new enemy, for a guest: longer than the longest fight with all that follows it (45, 8, 30 and 30 s) and the rest at the end (40 s).
        // From the first enemy on it was 420 s for all, which the host's fights can take (enemies-creatures-1 2026-12-28_14-54-07): both guests left before the end.
        private const float GuestQuietSec = 180f;
        private const int MostWords = 6;            // of a failed check

        private enum Step { Load, Floor, Spawn, Appear, Fight, Wound, Kill, Clear, Settle }

        // One enemy as this instance shows it.
        private sealed class Life
        {
            internal int Id;
            internal string Kind = "", State = "";
            internal Enemy Enemy = null!;
            internal float Since, StateSince, HealthSince;
            internal int Health, MaxHealth, Wounded;
            internal byte Number; // of the state: a repeated one gets another
            internal bool Dead, Gone;
            internal bool BegunAgain; // the state is one that it was in before
            internal int Restarts;     // of the same state, each within RestartSec of the one before
            internal readonly HashSet<int> Healths = new HashSet<int>();
            internal readonly HashSet<string> Entered = new HashSet<string>(), Held = new HashSet<string>(), Seen = new HashSet<string>();

            internal bool Over => Dead || Gone;
        }

        private static readonly AccessTools.FieldRef<FSM, Dictionary<string, IState>> StatesOf =
            AccessTools.FieldRefAccess<FSM, Dictionary<string, IState>>("states");

        private readonly int _part;
        private readonly string _floor;
        private List<string> _kinds = new List<string>();
        private readonly StageFile _report = new StageFile("enemy-kinds");
        private readonly Dictionary<int, Life> _lives = new Dictionary<int, Life>();
        private readonly HashSet<int> _before = new HashSet<int>(); // the floor's own enemies
        private Step _step = Step.Load;
        private float _stepStart, _next;
        private int _nextKind;
        private string _kind = "";
        private Enemy? _parent;
        private Life? _life;
        private GameObject? _pit;
        private float _crossingSince; // when the host began to wait for the dash across a pit
        private bool _knowsFloor;
        private readonly HashSet<string> _wanted = new HashSet<string>(), _asked = new HashSet<string>();
        private HashSet<string> _owed = new HashSet<string>(); // what no life of this kind has shown yet
        private bool _told;         // the check of its attacks is written
        private int _livesForAll;   // how many lives that took
        private Vector2? _ground;   // where the wizards gather before each kind
        private int _faultsBefore, _readBefore, _takenBefore;
        private int _parts, _partsAhead; // small blobs, and those that look ahead for collisions
        private int _orbsSeen, _orbsUnarmed; // metal orbs on a guest, and those without the attack data of their boss (MetalOrbs)

        // The wizards, on both sides.
        private readonly int[] _health = new int[NetManager.MaxSlots];
        private readonly float[] _healthSince = new float[NetManager.MaxSlots];
        private readonly HashSet<int>[] _shown = NewSets(), _kept = NewSets(); // healths; those of SteadySec or more

        // Host: who hurt whom, since the present kind came.
        private static readonly SortedDictionary<int, HashSet<string>> _hurtBy = new SortedDictionary<int, HashSet<string>>();
        private static readonly HashSet<Entity> _notOurs = new HashSet<Entity>();
        private static GameObject? _prey; // the only wizard that enemies see
        private static Enemy? _fighter;   // the enemy that is to show its attacks
        private static string _lastBlow = "";
        private static bool _byAnother;   // that blow came from somebody else
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("EnemyKindsSurvive", true, 0);
        private int _guestSlot, _tries;
        private BasicMinion? _minion; // whose summoner another enemy stands in for
        private Transform? _summoner;
        private float _minionSince, _minionCame;
        private int _minionJumps;
        private const float FarAway = 16f, CameBack = 6f, MinionSec = 5f, MinionStays = 1f; // it jumps from 14 units on, to 3 units beside
        // A mimic bit a guest's wizard 128 times in a row while it saw only the host's, which stood in the same place
        // (enemies-creatures-2 2026-12-28_02-16-47). Its leap goes past the wizard by less than this.
        private const float Apart = 5f, FarthestApart = 8f, MovedSec = 0.5f;
        private readonly List<KeyValuePair<Player, Vector2>> _movedAway = new List<KeyValuePair<Player, Vector2>>(); // and where from
        private float _movedAt;
        private Vector2 _open; // where an enemy last found ground beside a wizard

        private static HashSet<int>[] NewSets() => Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new HashSet<int>()).ToArray();

        public EnemyKindsProof(IScenarioHost host, int part) : base(host, 2)
        {
            _part = part;
            _floor = part < Elements.Length ? ElementFloors[part] : OtherFloor;
        }

        private static List<string> KindsOf(int part)
        {
            var all = Enemy.enemyPrefabPaths.Keys.Where(kind => !Unused.Contains(kind)).ToList();
            all.Sort(string.CompareOrdinal);
            // The number of the first of its two halves; an element has only one.
            int Group(string kind)
            {
                int element = Array.FindIndex(Elements, kind.StartsWith);
                return element >= 0 ? element
                    : kind.StartsWith("Super") ? Supers
                    : Enemy.neutralEnemyIDs.Contains(kind) || kind.StartsWith("Orb") ? People
                    : Creatures;
            }
            if (part < People) return all.Where(kind => Group(kind) == part).ToList();
            int half = (part - People) % 2;
            return all.Where(kind => Group(kind) == part - half).Where((_, i) => i % 2 == half).ToList();
        }

        protected override void Begin(float now)
        {
            _kinds = KindsOf(_part); // not earlier: the game's enemy table needs the game's data
            _faultsBefore = NetManager.HandlerFaults;
            _readBefore = NetManager.MessagesRead;
            _takenBefore = EnemyStateSync.TakenAway;
            EnemyPuppets.NeverAsks = _kinds.Contains(Blind) ? Blind : "";
            WizardHelpers.EnemysJumps = 0;
            _stepStart = now;
            if (IsHost)
            {
                _report.Clear();
                _hurtBy.Clear();
                _notOurs.Clear();
                _prey = null;
                _fighter = null;
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(Health), nameof(Health.TakeDamage)),
                    prefix: new HarmonyMethod(typeof(EnemyKindsProof), nameof(BeforeHit)),
                    postfix: new HarmonyMethod(typeof(EnemyKindsProof), nameof(AfterHit)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(Entity), nameof(Entity.GetClosestTarget)),
                    prefix: new HarmonyMethod(typeof(EnemyKindsProof), nameof(SeeOnlyThePrey)));
            }
            else
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(ThrownItem), "InitThrow"), postfix: new HarmonyMethod(typeof(EnemyKindsProof), nameof(Leapt)));
            Host.Note("kinds", $"{_kinds.Count} in this part: {Join(_kinds)}");
            if (_part != Creatures) return;
            var unknown = Unused.Where(kind => !Enemy.enemyPrefabPaths.ContainsKey(kind)).ToList();
            Check("unused", unknown.Count == 0, unknown.Count == 0
                ? $"left out, the game never creates them: {Join(Unused)}"
                : $"not in the game's table any more: {Join(unknown)}");
        }

        protected override bool Act(float now)
        {
            if (!IsHost && !NetManager.IsConnected)
            {
                Abort("session", $"lost; seen {Join(KindsSeen())}");
                return false;
            }
            if (_step > Step.Floor)
            {
                Watch(now);
                if (!WatchWizards(now)) return false;
            }
            switch (_step)
            {
                case Step.Load:
                    if (IsHost)
                    {
                        if (LoadingScreen.loading) return false;
                        GameController.tierCount = Tier; // guests are told with the load
                        GameController.LoadLevel(_floor);
                    }
                    Go(Step.Floor, now);
                    return false;
                case Step.Floor: AwaitFloor(now); return false;
            }
            // On every screen: the recordings compare whether a wizard can die.
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null && !wizard.health.deathProof.CurrentValue) wizard.health.deathProof.AddMod(_survive);
            return IsHost ? HostAct(now) : GuestAct(now);
        }

        private void Go(Step step, float now)
        {
            _step = step;
            _stepStart = now;
            _next = now;
        }

        private void AwaitFloor(float now)
        {
            var wizards = GameController.playerScripts;
            bool ready = SceneManager.GetActiveScene().name == _floor && !LoadingScreen.loading && !LayoutGenerator.isGenerating
                         && !SpawnSync.HostGenActive && !SpawnSync.ClientGenActive
                         && wizards != null && wizards.Take(Guests + 1).All(w => w != null);
            if (!ready || (IsHost && now - _stepStart < FloorSettleSec))
            {
                if (now - _stepStart > FloorTimeoutSec) Abort("floor", $"never reached {_floor}");
                return;
            }
            Host.Pass("floor", _floor);
            Check("difficulty", GameController.CurrentDifficulty == Tier, $"{GameController.CurrentDifficulty}");
            GameController.PauseAllPlayers(state: false);
            Go(Step.Spawn, now);
        }

        // ---- what this instance shows ----

        private void Watch(float now)
        {
            var here = EnemyStateSync.SnapshotIds();
            foreach (var pair in here)
            {
                var enemy = pair.Value;
                if (pair.Key < EnemyStateSync.DynamicBase || _before.Contains(pair.Key)) continue;
                if (!enemy.gameObject.activeInHierarchy || enemy.fsm == null || enemy.health == null) continue;
                if (!_lives.TryGetValue(pair.Key, out var life))
                {
                    _lives[pair.Key] = life = new Life
                    {
                        Id = pair.Key, Kind = EnemyStateSync.KeyOf(enemy), Enemy = enemy,
                        Since = now, StateSince = now, HealthSince = now,
                    };
                    if (!IsHost && enemy is OrbMetalFamiliar orb)
                    {
                        _orbsSeen++;
                        if (orb.attackSkillID != MetalOrbs.Skill) _orbsUnarmed++;
                    }
                    if (life.Kind == BlobChild)
                    {
                        _parts++;
                        if (enemy.rigidbody2D.collisionDetectionMode != CollisionDetectionMode2D.Discrete) _partsAhead++;
                    }
                }
                Follow(life, now);
            }
            foreach (var life in _lives.Values)
                if (!here.ContainsKey(life.Id)) life.Gone = true;
        }

        private static void Follow(Life life, float now)
        {
            string state = life.Enemy.fsm.currentStateName;
            if (!EnemyStateSync.StateNumber(life.Enemy.fsm, out _, out byte number)) number = life.Number;
            if (state != life.State || number != life.Number)
            {
                life.Restarts = state == life.State && now - life.StateSince < RestartSec ? life.Restarts + 1 : 0;
                life.BegunAgain = life.Entered.Contains(state);
                life.Number = number;
                // One that was over within a frame.
                string between = life.Enemy.fsm.previousStateName;
                if (between.Length > 0) life.Entered.Add(between);
                life.Entered.Add(state);
                life.State = state;
                life.StateSince = now;
            }
            else
            {
                if (now - life.StateSince >= SeenSec) life.Seen.Add(state);
                if (now - life.StateSince >= HeldSec) life.Held.Add(state);
            }
            if (state == DeadState) life.Dead = true;
            int health = life.Enemy.health.CurrentHealthValue;
            if (life.Dead || health <= 0) return;
            if (health != life.Health) life.HealthSince = now;
            life.Health = health;
            life.Healths.Add(health);
            life.MaxHealth = (int)life.Enemy.health.healthStat.ModifiedValue;
        }

        private bool WatchWizards(float now)
        {
            for (int slot = 0; slot <= Guests; slot++)
            {
                var wizard = GameController.playerScripts[slot];
                if (wizard == null)
                {
                    // A guest that gives up leaves, and its wizard goes with it.
                    Abort("wizards", $"P{slot} is gone in step {_step}, {NetManager.PeerSlotCount} guests are connected");
                    return false;
                }
                int health = wizard.health.CurrentHealthValue;
                if (health != _health[slot]) _healthSince[slot] = now;
                _health[slot] = health;
                _shown[slot].Add(health);
                if (now - _healthSince[slot] >= SteadySec) _kept[slot].Add(health);
            }
            return true;
        }

        private IEnumerable<string> KindsSeen() => _lives.Values.Select(l => l.Kind).Distinct().OrderBy(k => k, StringComparer.Ordinal);

        // ---- host ----

        private bool HostAct(float now)
        {
            foreach (var wizard in GameController.playerScripts)
            {
                if (wizard == null) continue;
                int full = (int)wizard.health.healthStat.ModifiedValue;
                if (wizard.health.CurrentHealthValue < full / 2) wizard.health.CurrentHealthValue = full;
            }
            LetAMinionJump(now);
            _prey = _step != Step.Fight || HurtBoth ? null : GameController.playerScripts[HurtGuest ? 0 : _guestSlot].gameObject;
            switch (_step)
            {
                case Step.Spawn: SpawnNext(now); break;
                case Step.Appear: AwaitAppearance(now); break;
                case Step.Fight: Fight(now); break;
                case Step.Wound: Wound(now); break;
                case Step.Kill: Kill(now); break;
                case Step.Clear: ClearRest(now); break;
                case Step.Settle:
                    var hunters = Hunters();
                    if (hunters.Count > 0) _huntedAt = now;
                    SendOff(hunters, now);
                    if (now - _stepStart < SettleSec) return false;
                    string restless = Restless(now, hunters.Count);
                    // What they had let fly is over by then too.
                    if (restless.Length == 0 && now - _huntedAt < SettleSec) return false;
                    if (restless.Length > 0)
                    {
                        if (now - _stepStart > RestTimeoutSec) Abort("wizards-rest", restless);
                        return false;
                    }
                    Host.Note("wizards-rest", $"{now - _stepStart:F1}s after the last enemy");
                    HostChecks();
                    return true;
            }
            return false;
        }

        // The floor's own enemies that have found the wizards. They are no part of the test, and nobody strikes them until its end.
        private float _huntedAt = float.NegativeInfinity;

        private static List<Enemy> Hunters() => _notOurs.OfType<Enemy>().Where(e => e != null && e.gameObject.activeInHierarchy && e.fsm != null && e.fsm.currentState != null
            && e.fsm.currentStateName != DeadState && !EnemyTrack.OnlyStands(e.fsm.currentStateName)).ToList();

        // Not in the middle of an attack, if it does not go from one to the next.
        private void SendOff(List<Enemy> hunters, float now)
        {
            if (hunters.Count == 0 || now < _next) return;
            _next = now + HitEverySec;
            foreach (var enemy in hunters)
                if (now - _stepStart >= StuckSec || !EnemyKept.Attacks(enemy.fsm.currentState)) Hit(enemy, Deadly);
        }

        // The wizards whose health may still change; empty = none.
        private string Restless(float now, int hunters)
        {
            var why = new List<string>();
            for (int slot = 0; slot <= Guests; slot++)
            {
                string? its = EnemyLivesRules.Restless(hunters, GameController.playerScripts[slot].dotManager.ActiveDotCount, now - _healthSince[slot], SteadySec);
                if (its != null) why.Add($"P{slot}: {its}");
            }
            return Join(why);
        }

        private void LetAMinionJump(float now)
        {
            if (_minion != null && _summoner != null)
            {
                bool lives = _minion.fsm?.currentStateName != DeadState && _minion.parentTrans != null;
                if (lives && _minionCame == 0f)
                {
                    if (Vector2.Distance(_minion.transform.position, _minion.parentTrans!.position) < CameBack) _minionCame = now;
                    else if (now - _minionSince >= MinionSec) lives = false;
                }
                if (lives && (_minionCame == 0f || now - _minionCame < MinionStays)) return;
                if (lives) _minionJumps++;
                _minion.parentTrans = _summoner;
            }
            _minion = null;
            _summoner = null;
            if (_minionJumps > 0 || !_knowsFloor || now - _minionSince < MinionSec) return;
            _minionSince = now;
            _minionCame = 0f;
            foreach (var minion in SceneThings.All<BasicMinion>())
            {
                if (!minion.isEnemy || minion.parentTrans == null || !EnemyStateSync.HasId(minion) || minion.fsm?.currentStateName is null or DeadState) continue;
                var far = EnemyStateSync.SnapshotIds().Values.FirstOrDefault(e => !(e is Dove) && e.transform != minion.parentTrans
                    && Vector2.Distance(e.transform.position, minion.transform.position) > FarAway);
                if (far == null) continue;
                _minion = minion;
                _summoner = minion.parentTrans;
                minion.parentTrans = far.transform;
                return;
            }
        }

        private static bool HurtGuest => _hurtBy.Keys.Any(slot => slot > 0);
        private static bool HurtBoth => HurtGuest && _hurtBy.ContainsKey(0);

        // Out of its sight an enemy would find nobody here, and on a guest, where nothing is hidden from it, somebody else.
        private static void SeeOnlyThePrey(ref List<GameObject> __0, Vector3 __1, float __2, bool requireLOS, int LOSLayerMask)
        {
            if (_prey == null || __0 == null || !__0.Contains(_prey)) return; // not one that falls
            if (requireLOS && !Entity.HasLineOfSight(__1, _prey.transform.position, __2, LOSLayerMask, false)) return;
            __0 = new List<GameObject> { _prey };
        }

        private static void BeforeHit(Health __instance, out int __state) => __state = __instance.CurrentHealthValue;

        // Whatever hurts a wizard now comes from the enemy or from what it called: nothing else is there but the
        // floor's own enemies, and the pits.
        private static void AfterHit(Health __instance, AttackInfo __0, Entity __1, Player ___playerEntity, int __state)
        {
            if (_fighter != null && __instance == _fighter.health && __instance.CurrentHealthValue < __state)
            {
                _byAnother = __1 != null && __1 != _fighter;
                _lastBlow = $"{__0.skillID} of {(__1 == null ? "nobody" : __1.name)}";
            }
            if (___playerEntity == null || __instance.CurrentHealthValue >= __state || __0.skillID == "Pit" || __1 is Player) return;
            if (__1 != null && _notOurs.Contains(__1)) return;
            // The poison of a dead enemy goes on, and names one that is not there any more.
            string by = __1 == null ? __0.skillID : __1 is Enemy enemy && enemy.fsm != null ? EnemyStateSync.KeyOf(enemy) + " in " + enemy.fsm.currentStateName
                : __1.name;
            if (!_hurtBy.TryGetValue(___playerEntity.playerID, out var all)) _hurtBy[___playerEntity.playerID] = all = new HashSet<string>();
            all.Add(by);
        }

        private void JudgeHits()
        {
            if (_life == null) return; // told already
            string hits = string.Join("; ", _hurtBy.Select(h => $"P{h.Key} by {Join(h.Value)}").ToArray());
            if (_wanted.Count == 0) Host.Note("hits " + _kind, "it has no attack; " + hits);
            else Check("hits " + _kind, HurtBoth, HurtBoth ? hits
                : $"never hurt {(HurtGuest ? "" : "a guest's wizard ")}{(_hurtBy.ContainsKey(0) ? "" : "the host's wizard ")}in {_tries} tries; {hits}");
        }

        private void SpawnNext(float now)
        {
            if (!_knowsFloor)
            {
                // Some of them get their ids only now, from the scene.
                if (now - _stepStart < SceneSec) return;
                _knowsFloor = true;
                foreach (var pair in EnemyStateSync.SnapshotIds())
                {
                    _before.Add(pair.Key);
                    _notOurs.Add(pair.Value);
                }
                _lives.Clear();
            }
            bool again = _tries > 0;
            if (!again && _nextKind == _kinds.Count) { Go(Step.Settle, now); return; }
            string kind = again ? _kind : _kinds[_nextKind];
            if (!again) _guestSlot = 1 + _nextKind % Guests;
            var beside = GameController.playerScripts[again && HurtGuest ? 0 : _guestSlot];
            if (!(again && _told ? StandsApart(beside, now) : Gathered(now))) return;
            if (!EnemyParityProof.FindPlace(beside.transform.position, out Vector3 at))
            {
                // Something still lies around, or the blows have pushed the wizard into a corner.
                if (now - _stepStart > MoveSec && now >= _next && _open != Vector2.zero)
                {
                    _next = now + MoveSec;
                    beside.TeleportToArea(_open, false, false, false);
                }
                if (now - _stepStart <= AppearSec) return;
                Host.Fail("attacks " + kind, $"no free ground around the wizard at {at}");
                _tries = 0;
                ComeTogether();
                if (!again) _nextKind++;
                Go(Step.Spawn, now);
                return;
            }
            _open = beside.transform.position;
            if (!again)
            {
                _nextKind++;
                _hurtBy.Clear();
                _told = false;
            }
            _tries++;
            _kind = kind;
            _life = null;
            _wanted.Clear();
            if (!again || _told) _asked.Clear();
            DebugMarkers.StatusText = $"{_nextKind}/{_kinds.Count} {kind}";
            // As EnemyFactory does it, and LightningBossShockBlenderState.SummonMetalOrb.
            bool called = kind == MetalOrb;
            var enemy = Enemy.Spawn(kind == BlobChild ? BlobParent : kind, at, null, dropLoot: false, alerted: called,
                spawnCard: !called, survivalMode: !called, overrideCountDeath: true);
            if (enemy is OrbMetalFamiliar orb) MetalOrbs.Arm(orb); // the boss does it: without this it hurts nobody
            _parent = kind == BlobChild ? enemy : null;
            Go(Step.Appear, now);
        }

        // Host: the wizards stand together on the ground that was chosen. Also true if they cannot be brought there.
        private bool Gathered(float now)
        {
            if (now - _movedAt < MovedSec) return false;
            var wizards = GameController.playerScripts.Take(Guests + 1).ToList();
            if (_ground == null)
            {
                Vector2 from = wizards[0].transform.position;
                bool Free(Vector2 a, Vector2 b) => Physics2D.CircleCast(a, WizardRoom, b - a, Vector2.Distance(a, b), ChaosCollisions.layerAll).collider == null;
                var strangers = EnemyStateSync.SnapshotIds().Values.Where(e => !(e is Dove)).Select(e => (Vector2)e.transform.position).ToList();
                float Room(Vector2 at)
                {
                    if (at != from && (strangers.Any(s => Vector2.Distance(s, at) < OthersAway) || !EnemyParityProof.FindPlace(at, out _))) return -1f;
                    for (float away = 0.5f; away < PitsAway; away += 0.5f)
                        if (Physics2D.OverlapCircle(at, away, ChaosCollisions.layerPit) != null) return away - 0.5f;
                    return PitsAway;
                }
                OpenGround.Find((int)(GroundReach / GroundStep), PitsAway,
                    (ax, ay, bx, by) => Free(from + GroundStep * new Vector2(ax, ay), from + GroundStep * new Vector2(bx, by)),
                    (x, y) => Room(from + GroundStep * new Vector2(x, y)), out int gx, out int gy, out float room);
                _ground = from + GroundStep * new Vector2(gx, gy);
                Host.Note("ground", $"at {_ground.Value}, no pit within {room:F1} units{(room < PitsNear ? ", a strike can end in one" : "")}; the wizards came to {from}");
            }
            Vector2 ground = _ground.Value;
            if (wizards.All(w => Vector2.Distance(w.transform.position, ground) <= Together)) return true;
            if (now - _stepStart > AppearSec)
            {
                Host.Note("gather", $"not together at {ground}: {Join(wizards.Select(w => $"P{w.playerID} {w.fsm.currentStateName} at {(Vector2)w.transform.position}"))}");
                return true;
            }
            // One that falls is put on the edge of the pit when its fall ends.
            if (wizards.Any(w => w.fsm.currentStateName is "Fall" or "TeleToLoc" or "Hurt")) return false;
            for (int slot = 0; slot < wizards.Count; slot++)
            {
                Vector2 to = ground + new Vector2(slot == 0 ? 0f : slot == 1 ? 1f : -1f, 0f);
                if (Physics2D.CircleCast(ground, WizardRoom, to - ground, 1f, ChaosCollisions.layerAll).collider != null) to = ground;
                HostPlaces.Put(wizards[slot], to);
            }
            _movedAt = now;
            return false;
        }

        // Host: the wizard that is still to be hurt has gone away from the others. Also true if there is no place for that.
        private bool StandsApart(Player wizard, float now)
        {
            if (now - _movedAt < MovedSec) return false;
            var others = GameController.playerScripts.Take(Guests + 1).Where(w => w != null && w != wizard).ToList();
            Vector2 from = wizard.transform.position;
            if (others.All(w => Vector2.Distance(w.transform.position, from) >= Apart)) return true;
            for (float distance = FarthestApart; distance >= Apart; distance--)
                for (int angle = 0; angle < 360; angle += 15)
                {
                    Vector2 to = from + (Vector2)(Quaternion.Euler(0f, 0f, angle) * Vector3.right * distance);
                    // In sight, on free ground, and with room for the enemy beside it.
                    if (others.Any(w => Vector2.Distance(w.transform.position, to) < Apart)
                        || Physics2D.CircleCast(from, WizardRoom, to - from, distance, ChaosCollisions.layerAll).collider != null
                        || !EnemyParityProof.FindPlace(to, out _)) continue;
                    _movedAway.Add(new KeyValuePair<Player, Vector2>(wizard, from));
                    _movedAt = now;
                    HostPlaces.Put(wizard, to);
                    return false;
                }
            Host.Note("apart " + _kind, $"no place away from the others for P{wizard.playerID} at {from}");
            return true;
        }

        private const float WizardRoom = 0.5f;

        private void ComeTogether()
        {
            for (int i = _movedAway.Count - 1; i >= 0; i--)
                if (_movedAway[i].Key != null) HostPlaces.Put(_movedAway[i].Key, _movedAway[i].Value);
            _movedAway.Clear();
        }

        private void AwaitAppearance(float now)
        {
            var parent = _parent == null ? null : _lives.Values.FirstOrDefault(l => ReferenceEquals(l.Enemy, _parent));
            if (parent != null && !parent.Over && now - parent.Since > ShownSec && now >= _next)
            {
                _next = now + HitEverySec;
                Hit(parent.Enemy, Deadly);
            }
            _life = _lives.Values.FirstOrDefault(l => l.Kind == _kind && l.Since >= _stepStart && !l.Over);
            if (_life == null)
            {
                if (now - _stepStart <= AppearSec) return;
                Host.Fail("attacks " + _kind, "it never appeared");
                Go(Step.Clear, now);
                return;
            }
            foreach (string state in StatesOf(_life.Enemy.fsm).Keys)
                if (!Free.Contains(state) && !NoAttack.Contains(state)) _wanted.Add(state);
            if (_tries == 1 || _told) _owed = new HashSet<string>(_wanted);
            _fighter = _life.Enemy;
            _lastBlow = "";
            _byAnother = false;
            Go(Step.Fight, now);
        }

        // An ordinary attack that the test asked for and that was over within a frame showed nobody anything. It is asked for again.
        private bool WasOverAtOnce(Life life, string state) =>
            _asked.Contains(state) && life.State != state && !life.Seen.Contains(state) && StatesOf(life.Enemy.fsm)[state] is Enemy.AttackState;

        private void Fight(float now)
        {
            var life = _life!;
            var missing = _owed.Where(state => !life.Entered.Contains(state) || WasOverAtOnce(life, state)).ToList();
            float fought = now - _stepStart;
            var crossings = missing.Where(state => CrossesPits(life.Enemy, state)).ToList();
            if (crossings.Count == 0) RemovePit();
            bool busy = !Free.Contains(life.State) && _wanted.Contains(life.State);
            bool hurt = _wanted.Count == 0 || HurtBoth;
            // A laser orb that finds no way looks for one up to three times a frame, as in the original game. Meanwhile the host's game lost
            // up to a third of its frames (enemies-creatures-1 2026-12-28_14-54-07). It comes again in another place.
            bool noWay = missing.Count == 0 && life.Restarts >= StuckRestarts;
            if (noWay && !life.Over) Host.Note("no-way " + _kind, $"at {(Vector2)life.Enemy.transform.position}: {life.State} began {life.Restarts} times on end");
            if (life.Over || fought > FightTimeoutSec || noWay
                || (missing.Count == 0 && hurt && fought > ShownSec && EnemyLivesRules.MayEnd(busy, now - life.StateSince, life.BegunAgain, StuckSec)))
            {
                string used = _wanted.Count == 0 ? "it has no attack"
                    : Join(_wanted.Where(state => !missing.Contains(state)).Select(state => _asked.Contains(state) ? state + " (asked)" : state));
                _fighter = null;
                string end = !life.Over ? $"now in {life.State}" : life.Entered.Contains("Fall") ? "it fell into a pit"
                    : _lastBlow.Length > 0 ? "killed by " + _lastBlow : $"it ended by itself in {life.State}";
                if (!_told && EnemyLivesRules.ComesAgain(missing.Count, life.Dead, life.Entered.Contains("Fall"), _byAnother, _tries, MostLives))
                {
                    Host.Note("again " + _kind, $"id {life.Id} after {fought:F0}s at {(Vector2)life.Enemy.transform.position}: {end}; still to be shown: {Join(missing)}");
                    _owed = new HashSet<string>(missing);
                    RemovePit();
                    Go(Step.Clear, now);
                    return;
                }
                bool first = !_told;
                _told = true;
                if (first) _livesForAll = _tries;
                if (first) Check("attacks " + _kind, missing.Count == 0 && (_wanted.Count > 0) != Harmless.Contains(_kind), $"id {life.Id}, health {life.MaxHealth}, {fought:F0}s{(_tries > 1 ? $" in life {_tries}" : "")}: {used}"
                    + (missing.Count == 0 ? "" : $"; never used: {Join(missing)}; {end}"));
                RemovePit();
                Go(life.Over ? Step.Clear : Step.Wound, now);
                return;
            }
            // One that came again has had its time to choose.
            float ownChoice = !_told && _tries > 1 ? ShownSec : life.Enemy is MiniBoss ? SuperOwnChoiceSec : OwnChoiceSec;
            if (missing.Count == 0 || fought < ownChoice || now < _next) return;
            if (crossings.Count > 0)
            {
                if (_crossingSince < _stepStart) _crossingSince = now;
                if (now - _crossingSince < PitSec)
                {
                    // Not while it walks, or it falls in, nor in an attack that moves it: a thunder rogue dropped into it.
                    // It looks for a dash when its ordinary attack ends.
                    if (life.State == OrdinaryAttack) LayPit(life.Enemy);
                    else if (_pit != null && (busy || !PitIsAhead(life.Enemy))) RemovePit();
                    missing.RemoveAll(crossings.Contains);
                    if (missing.Count == 0) return;
                }
                else RemovePit();
            }
            // Some go from one blow to the next without a frame in between. In its first frame nothing is lost.
            bool free = Free.Contains(life.State) || (life.State == OrdinaryAttack && now == life.StateSince) || life.Enemy.fsm.currentState is Mage.BaseAttackCheckState;
            if (!free && now - life.StateSince < StuckSec) return;
            // The attacks aim at what this finds; the game calls it before it chooses one, too.
            if (life.Enemy.UpdateTargetInfo(-1f, false) == null) return;
            _next = now + AskEverySec;
            string next = missing.FirstOrDefault(state => state != LastAttack) ?? LastAttack;
            _asked.Add(next);
            RemovePit();
            // As the lightning boss tells an orb to burst at once: the state is over in the next frame.
            if (next == "Burst" && life.Enemy is OrbMetalFamiliar own) own.QueueBurst(2.5f, 0f, false, true);
            else
            {
                if (StatesOf(life.Enemy.fsm)[next] is Enemy.DashState dash)
                {
                    ChoosePlace(dash, life.Enemy);
                    life.Enemy.fsm.ChangeState(next, true);
                }
                // In its next update, as in the game (SweepSession.BeginAsInGame): this runs after the animators.
                else
                {
                    if (life.Enemy is SuperRogue rogue && next == Teleport) ComeOutOfHiding(rogue);
                    life.Enemy.fsm.QueueChangeState(next, true);
                }
            }
        }

        // The game lets a super rogue teleport only out of a blow, and that blow first ends its hiding (SuperRogueHurtState). Told to teleport a frame after it had
        // hidden, the host's stayed hidden, without its aura and slower, and the guests' came out, as they do in play (enemies-super-1 2026-12-28_23-16-51, 101.6 s).
        private const string Teleport = "Teleport";
        private static void ComeOutOfHiding(SuperRogue rogue)
        {
            var hiding = EnemyStateSync.HidingOf(rogue);
            if (hiding != null && EnemyStateSync.IsHidden(hiding)) hiding.EndStealth();
        }

        private static readonly AccessTools.FieldRef<Enemy.DashState, Vector2> DashGoal =
            AccessTools.FieldRefAccess<Enemy.DashState, Vector2>("destinationPosition");
        private static readonly AccessTools.FieldRef<Enemy.DashState, Vector2> DashWay =
            AccessTools.FieldRefAccess<Enemy.DashState, Vector2>("dashVector");
        private const float ShortDash = 2f;

        // The game does it as it asks whether the dash is ready. Without it the wind rogue set off for (0, 0), for 16 seconds.
        internal static void ChoosePlace(Enemy.DashState dash, Enemy enemy)
        {
            Vector2 from = enemy.transform.position, target = enemy.closestTargetInfo.position;
            DashWay(dash) = (Vector2)AccessTools.Method(dash.GetType(), "GetDashVector").Invoke(dash, new object[] { target });
            var place = (Vector2)AccessTools.Method(dash.GetType(), "GetDestinationVector").Invoke(dash, new object[] { from, target });
            DashGoal(dash) = place != Vector2.zero ? place : from + (target - from).normalized * ShortDash;
        }

        private static bool CrossesPits(Enemy enemy, string state) =>
            StatesOf(enemy.fsm)[state] is Enemy.DashState dash && dash.onlyDashOverPits;

        // As a pit of the floor, for the host's game only: nobody else decides about a dash.
        private void LayPit(Enemy enemy)
        {
            if (PitIsAhead(enemy)) return;
            RemovePit();
            var target = enemy.UpdateTargetInfo(-1f, false);
            if (target == null) return;
            Vector2 from = enemy.transform.position, way = (Vector2)target.position - from;
            if (way.magnitude < PitNeeds) return;
            _pit = new GameObject("EnemyKindsPit") { layer = LayerMask.NameToLayer("Pit") };
            _pit.transform.position = from + way.normalized * PitAt;
            _pit.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            var box = _pit.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = new Vector2(PitDepth, PitWidth);
        }

        private bool PitIsAhead(Enemy enemy) =>
            _pit != null && Mathf.Abs(Vector2.Distance(enemy.transform.position, _pit.transform.position) - PitAt) < PitDepth;

        private void RemovePit()
        {
            if (_pit != null) UnityEngine.Object.Destroy(_pit);
            _pit = null;
        }

        // A blow in the first moment of a state ends it before a guest hears of it. That is so in any fight and no
        // fault, but here everything is to be seen on every screen.
        private bool MayStrike(Life life, float now, bool kills) => EnemyLivesRules.MayStrike(now - life.StateSince,
            _lives.Values.Where(l => !l.Over).Select(l => now - l.StateSince), ShownBeforeHitSec, kills, now - _stepStart, HelpersSec);

        private void Wound(float now)
        {
            var life = _life!;
            bool wounded = life.Health < life.MaxHealth && now - life.HealthSince >= SteadySec;
            if (wounded) life.Wounded = life.Health;
            // With one or two points left there is nothing between full health and death.
            if (life.Over || wounded || life.MaxHealth <= 2) { Go(Step.Kill, now); return; }
            if (now - _stepStart > WoundTimeoutSec)
            {
                Host.Fail("wound " + _kind, $"health stays at {life.Health} of {life.MaxHealth} in {life.State}");
                Go(Step.Kill, now);
                return;
            }
            if (now < _next || life.Health < life.MaxHealth || !MayStrike(life, now, kills: false)) return;
            _next = now + HitEverySec;
            Hit(life.Enemy, Math.Max(1, life.MaxHealth / 4));
        }

        private void Kill(float now)
        {
            var life = _life!;
            if (life.Over) { Go(Step.Clear, now); return; }
            if (now - _stepStart > KillTimeoutSec)
            {
                Abort("kill " + _kind, $"still alive with health {life.Health} in {life.State}");
                return;
            }
            if (_kind == Jumper && !_diedInJump)
            {
                // Its lid is off: from then on it lands, whatever happens.
                if (life.Enemy.fsm.currentState is SuperCoffin.SuperCoffinJumpAttackState jump)
                {
                    if (!CoffinJump.LandsAnyway(jump)) return;
                    _diedInJump = true;
                    Hit(life.Enemy, Deadly);
                }
                else if (now >= _next && Free.Contains(life.State) && life.Enemy.UpdateTargetInfo(-1f, false) != null)
                {
                    _next = now + AskEverySec;
                    life.Enemy.fsm.ChangeState(ItsJump, true);
                }
                return;
            }
            if (now < _next || !MayStrike(life, now, kills: true)) return;
            _next = now + HitEverySec;
            Hit(life.Enemy, Deadly);
        }

        private bool _diedInJump;

        // -- Leaps on a guest --
        private static int _leaps;
        private static readonly HashSet<string> _movedThemselves = new HashSet<string>();

        private static void Leapt(ThrownItem __instance)
        {
            var enemy = __instance.GetComponent<Entity>();
            if (enemy == null || EnemyStateSync.PuppetOf(enemy) == null) return;
            _leaps++;
            if (!__instance.ignoreLineLerpPosition) _movedThemselves.Add(enemy.name);
        }

        // What the enemy had called or left behind goes too, before the next one comes.
        private void ClearRest(float now)
        {
            var left = _lives.Values.Where(l => !l.Over).ToList();
            // Some bodies stay for good.
            float bodiesSec = _lives.Values.Any(l => !l.Gone) ? BodySec : ShownSec;
            if (left.Count == 0 && now - _stepStart > bodiesSec)
            {
                if (_life == null || (_told && (_wanted.Count == 0 || HurtBoth || _tries - _livesForAll + 1 >= MostTries)))
                {
                    JudgeHits();
                    _tries = 0;
                    ComeTogether();
                }
                Go(Step.Spawn, now);
                return;
            }
            if (now - _stepStart > KillTimeoutSec)
            {
                Abort("clear " + _kind, "still alive: " + Join(left.Select(l => $"{l.Kind} {l.Id} in {l.State}")));
                return;
            }
            if (now < _next) return;
            _next = now + HitEverySec;
            foreach (var life in left)
                if (now - life.Since > ShownSec && now - life.StateSince >= ShownBeforeHitSec) Hit(life.Enemy, Deadly);
        }

        private static void Hit(Enemy enemy, int damage) =>
            enemy.health.TakeDamage(new AttackInfo { skillID = "EnemyKindsTest", damage = damage });

        private void HostChecks()
        {
            var lines = new List<string> { "before\t" + string.Join(",", _before.Select(id => id.ToString()).ToArray()) };
            lines.Add("lost\t" + string.Join(",", EnemyStateSync.GoneOfTheScene.Select(id => id.ToString()).ToArray()));
            foreach (var l in _lives.Values)
            {
                bool lived = l.StateSince - l.Since >= LivedSec;
                lines.Add(string.Join("\t", new[] { "life", l.Id.ToString(), l.Kind, l.MaxHealth.ToString(), l.Wounded.ToString(),
                    lived ? "1" : "0", string.Join(",", l.Held.ToArray()) }));
            }
            for (int slot = 0; slot <= Guests; slot++)
                lines.Add($"wizard\t{slot}\t{_health[slot]}\t{string.Join(",", _kept[slot].Select(h => h.ToString()).ToArray())}");
            lines.Add("jumps\t" + _minionJumps);
            lines.Add("done");
            _report.Write(string.Join("\n", lines.ToArray()));
            if (_kinds.Contains(WindSummoner)) Check("minion-jump", _minionJumps > 0, $"{_minionJumps} minion went to its summoner at once");
            if (_kinds.Contains(Jumper)) Check("ring-at-death", _diedInJump, _diedInJump ? "killed with its lid off" : "never killed in its jump");
            CommonChecks();
        }

        // ---- guest ----

        private bool GuestAct(float now)
        {
            if (now >= _next)
            {
                _next = now + ReadEverySec;
                string[] lines = _report.Read().Split('\n');
                if (lines[lines.Length - 1] == "done") { Compare(lines); return true; }
            }
            float last = _lives.Values.Select(l => l.Since).Concat(new[] { _stepStart }).Max();
            if (now - last > GuestQuietSec) Abort("kinds", $"no new enemy and no report for {GuestQuietSec} s; seen {Join(KindsSeen())}");
            return false;
        }

        private void Compare(string[] lines)
        {
            var count = new List<string>();
            var health = new List<string>();
            var states = new List<string>();
            var wizards = new List<string>();
            var known = new HashSet<int>();
            var lost = new HashSet<int>();
            int compared = 0, healths = 0;
            foreach (string line in lines)
            {
                string[] p = line.Split('\t');
                if (p[0] == "before")
                    foreach (string id in p[1].Split(',').Where(id => id.Length > 0)) { _before.Add(int.Parse(id)); _lives.Remove(int.Parse(id)); }
                if (p[0] == "lost") lost.UnionWith(p[1].Split(',').Where(id => id.Length > 0).Select(int.Parse));
                if (p[0] == "jumps" && p[1] != "0")
                    Check("minion-jump", WizardHelpers.EnemysJumps > 0, $"{WizardHelpers.EnemysJumps} shown here, {p[1]} on the host");
                if (p[0] == "wizard")
                {
                    int slot = int.Parse(p[1]);
                    if (_health[slot].ToString() != p[2]) wizards.Add($"P{slot} ends with {_health[slot]}, the host's with {p[2]}");
                    var kept = p[3].Split(',').Where(h => h.Length > 0).ToList();
                    healths += kept.Count;
                    var missed = kept.Where(h => !_shown[slot].Contains(int.Parse(h))).ToList();
                    if (missed.Count > 0) wizards.Add($"P{slot} never had {Join(missed)}");
                }
                if (p[0] != "life") continue;
                int its = int.Parse(p[1]), full = int.Parse(p[3]), wounded = int.Parse(p[4]);
                string name = p[2] + " " + its;
                known.Add(its);
                if (!_lives.TryGetValue(its, out var mine))
                {
                    if (p[5] == "1") count.Add($"{name} never came");
                    continue;
                }
                if (mine.Kind != p[2]) count.Add($"{name} is {mine.Kind} here");
                if (p[5] != "1") continue;
                compared++;
                if (mine.MaxHealth != full) health.Add($"{name}: full {mine.MaxHealth}, the host's {full}");
                if (wounded > 0 && !mine.Healths.Contains(wounded)) health.Add($"{name}: never {wounded}, last {mine.Health}");
                var never = p[6].Split(',').Where(state => state.Length > 0 && !mine.Entered.Contains(state)).ToList();
                if (never.Count > 0) states.Add($"{name}: never {Join(never)}");
            }
            count.AddRange(_lives.Values.Select(l => EnemyLivesRules.OnlyHere(l.Kind, l.Id, l.Gone, known, lost)).Where(wrong => wrong != null).Select(wrong => wrong!));
            int caught = EnemyStateSync.TakenAway - _takenBefore;
            Host.None("none-left-behind", caught, _lives.Values.Count(l => l.Over), "enemies that are gone were taken away only by the last net");
            Report("count", count, compared, "enemies, each with the host's id and kind");
            Report("health", health, compared, "enemies, full and wounded");
            Report("wizards", wizards, healths, $"healths of {Guests + 1} wizards, and the last ones");
            Report("states", states, compared, "enemies");
            bool leapt = _lives.Values.Any(l => l.Entered.Any(state => state.Contains("Leap") || state == ItsJump));
            if (leapt || _leaps > 0)
                Check("leaps", _leaps > 0 && _movedThemselves.Count == 0, $"{_leaps} leaps; moved by themselves: {Join(_movedThemselves)}");
            // Without MetalOrbs.Arm for a guest's copy its blades and bursts are no attack there.
            if (_kinds.Contains(MetalOrb)) Check("orbs-armed", _orbsSeen > 0 && _orbsUnarmed == 0, $"{_orbsSeen} metal orbs, {_orbsUnarmed} without attack data");
            CommonChecks();
        }

        private void CommonChecks()
        {
            var seen = new HashSet<string>(KindsSeen());
            Report("kinds", _kinds.Where(kind => !seen.Contains(kind)).Select(kind => kind + " was never here").ToList(), _kinds.Count, "kinds: " + Join(_kinds));
            // A dove that flies away does not die.
            Report("deaths", _lives.Values.Where(l => !l.Over || (IsHost && !l.Dead && l.State != FlyState))
                .Select(l => $"{l.Kind} {l.Id} {(l.Over ? "vanished from" : "is still in")} {l.State}").ToList(), _lives.Count, "are gone");
            if (_parts > 0 || _kinds.Contains(BlobChild)) Check("parts", _parts > 0 && _partsAhead == 0, $"{_parts} small blobs, {_partsAhead} look ahead");
            Host.None("no-faults", NetManager.HandlerFaults - _faultsBefore, NetManager.MessagesRead - _readBefore, "messages ended in a fault");
        }

        // of: how many were compared.
        private void Report(string name, List<string> wrong, int of, string what) =>
            Host.None(name, wrong.Count, of, wrong.Count == 0 ? "wrong; " + what : $"wrong: {string.Join("; ", wrong.Take(MostWords).ToArray())}");

        private static string Join(IEnumerable<string> names) => string.Join(", ", names.ToArray());
    }
}
#endif
