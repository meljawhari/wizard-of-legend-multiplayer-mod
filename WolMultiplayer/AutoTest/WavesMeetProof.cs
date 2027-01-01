#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // waves-meet (2 instances): what ends a wave of rocks of an earth mage on one screen only, with hits between wizards off and on. The other
    // screen's touches do nothing by themselves (WavesMeet.Blind), as if everybody stood a little further off there.
    //   hits-<co-op|versus>, taken-<..>, loses-<..>   on the host it hits somebody, a shield takes it away, it meets a stronger wave: the guest's
    //                             must end too, at most Late rocks further on
    //   hits-there-<..>, taken-there-<..>, loses-there-<..>   the same on the guest's screen only: the guest's must run on as the host's does
    //   cast-, wall-, churning-, leap-, seekers-<..>   the waves of an arcana of the host's wizard have the same numbers on both screens; without
    //                             one a wave would end by each screen's own touch
    //   thrown-<..>               the same for the two walls of the fire that a flame archer throws
    //   put-out-<..>, put-out-there-<..>   the walls of a flame knight have come up whole and meet a stronger wave, on the host or on the guest only
    //   dash-<..>                 the host's wizard is struck out of its Fire Dash: no more flames stay on the guest's screen than on the host's
    //   evaded-<..>, touched-<..>   the rocks of the host's Earth Dash touch an enemy (in versus the guest's wizard) that evades on the host only, or on the guest only: they burst there on
    //                             both screens or on none. Each screen touches through the game's own Attack.ExecuteAttack, with its own roll
    //   broken-arrow-<..>         an arrow of a Multi Shot has broken as its picture shoots it off: it does not go, on neither screen
    // Without the fix: in WavesMeet.cs, MayHit, "return true;" for the rocks that run on: evaded-* and touched-* fail. In RefusedLooks.cs, ArrowGoes without its first line: broken-arrow-* fail.
    // In all of them the number of the wave must be the same on both screens. Fire Dash and Earth Dash make theirs in the same way; the flame rogue
    // and the fire boss too, but they are not tried here (tools/PatchCheck/Waves.cs sees that they are in the list).
    // Without the fix: in WavesMeet.cs, Tell, begin with "return;": hits-*, taken-* and loses-* fail (not the *-there-* ones), the guest's runs on.
    // Without the fix: in WavesMeet.cs, "IsGuest => false" and MayHit without "if (!NetManager.IsHost) return known.Own;": *-there-* fail, the guest's ends.
    // Without the fix: in WavesMeet.cs, AttackOf, "return null;" for a Player.SkillState: cast-*, wall-*, churning-*, leap-* fail, no number; for an IceSeeker
    // seekers-*, for a ThrownFireTrail thrown-*.
    // Without the fix: in WavesMeet.cs, CanLose, "=> wave.IsSpawning": put-out-* fail, the guest's burn on. In DashHasEnded "return;" first: dash-* fail.
    [Scenario("waves-meet")]
    internal sealed class WavesMeetProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string Skill2 = "Skill2", DashKey = "Skill1", None = "none", Other = "WavesMeetTest";
        private const int DashSlot = 1, ArcanaSlot = 2, OtherNumber = 77778;
        private const float ReadySec = 12f, RunSec = 10f, HoldSec = 0.1f, RetrySec = 1.5f, SeeSec = 3f, SettleSec = 0.15f; // a wall of fire that has stopped burns on for 0.4 s
        private const int MeetsAt = 3, Late = 3, RanOn = 8, Flames = 10; // rocks; the wave has 20, the wall of a Fire Dash 10
        private const int Hits = 0, HitsThere = 1, Taken = 2, TakenThere = 3, Loses = 4, LosesThere = 5, Cast = 6, Wall = 7, Churning = 8, Leap = 9, Seekers = 10,
            Thrown = 11, PutOut = 12, PutOutThere = 13, Dash = 14, Evaded = 15, Touched = 16, BrokenArrow = 17;
        private static readonly string[] Names = { "hits", "hits-there", "taken", "taken-there", "loses", "loses-there", "cast", "wall", "churning", "leap", "seekers", "thrown", "put-out", "put-out-there", "dash", "evaded", "touched", "broken-arrow" };
        private static readonly MethodInfo Strikes = AccessTools.DeclaredMethod(typeof(Attack), "ExecuteAttack");
        private static readonly AccessTools.FieldRef<Wave, Attack[]> Pieces = AccessTools.FieldRefAccess<Wave, Attack[]>("wavePoolAttacks");
        private static readonly AccessTools.FieldRef<EarthWave, bool> Burst = AccessTools.FieldRefAccess<EarthWave, bool>("stopped");
        private static readonly AccessTools.FieldRef<MultiShotArrow, bool> Gone = AccessTools.FieldRefAccess<MultiShotArrow, bool>("isReleased");
        private static readonly MethodInfo Hit = AccessTools.DeclaredMethod(typeof(Wave), "HandleCollision");
        private static readonly MethodInfo Met = AccessTools.DeclaredMethod(typeof(Wave), "OnWaveCollision");
        private static readonly MethodInfo Takes = AccessTools.DeclaredMethod(typeof(NegateWaves), "OnTriggerEnter2D");
        private static readonly AccessTools.FieldRef<Wave, int> Step = AccessTools.FieldRefAccess<Wave, int>("wavesElapsed");
        private static readonly AccessTools.FieldRef<Wave, Transform[]> Pool = AccessTools.FieldRefAccess<Wave, Transform[]>("wavePoolTrans");
        private static readonly AccessTools.FieldRef<Wave, int> Damage = AccessTools.FieldRefAccess<Wave, int>("calculatedDamage");

        private readonly BoolVarStatMod _survive = new BoolVarStatMod(Other, true, 0);
        private readonly NumVarStatMod _sure = new NumVarStatMod(Other, 2f, 10, VarStatModType.Additive, false), _hardly = new NumVarStatMod(Other, 0.0001f, 10, VarStatModType.Additive, false);
        private Health? _evader; // on this screen, of this step
        private readonly HashSet<int> _before = new HashSet<int>();
        private readonly List<Wave> _waves = new List<Wave>(); // of this step on this screen
        private readonly List<int> _numbers = new List<int>();
        private Wave? _wave, _other;
        private Enemy? _stands; // host: the enemy of this step
        private float _standsOff; // and how far right of the middle it stands
        private int _number, _steps;
        private bool _found, _met, _over, _cast, _held;
        private float _pressAt, _releaseAt, _foundAt, _stoppedAt;
        private int _kind;
        private BossRoomEventHandler? _room;
        private int _done;

        public WavesMeetProof(IScenarioHost test) : base(test, false)
        {
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true;
        }

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            foreach (bool versus in new[] { false, true })
            {
                if (versus)
                {
                    GameController.TogglePvpMode(true); // the guest follows
                    yield return Wait(1f);
                }
                for (int kind = Hits; kind < Names.Length; kind++)
                    yield return Only(NameOfStep(kind, versus), () => WaveStep(kind, versus));
            }
            GameController.TogglePvpMode(false);
        }

        private Vector2 Middle => _room!.transform.Find("BossSpawnPosition").position;

        // The arcana that makes the wave, "" where an enemy does.
        private static string ArcanaOf(int kind)
        {
            switch (kind)
            {
                case Cast: return Player.UseCombustionWave.staticID;
                case Wall: return Player.SummonFireWall.staticID;
                case Churning: return Player.SummonChurningEarth.staticID;
                case Leap: return Player.UseFlameLeap.staticID;
                case Seekers: return Player.SummonIceSeekersState.staticID;
                case Dash: return Player.FireDashState.staticID;
                case Evaded: case Touched: return Player.EarthDashState.staticID;
                case BrokenArrow: return Player.MultiShotState.staticID;
                default: return "";
            }
        }

        // Who is there: for the seekers somebody to hunt.
        private static bool IsTouch(int kind) => kind == Evaded || kind == Touched;
        private static bool IsDash(int kind) => kind == Dash || IsTouch(kind);

        private static System.Type? EnemyOf(int kind) => kind == Thrown ? typeof(FlameArcher) : kind == PutOut || kind == PutOutThere ? typeof(FlameKnight)
            : kind == Seekers || IsTouch(kind) || ArcanaOf(kind) == "" ? typeof(EarthMage) : null;

        private static System.Type AttackOf(int kind) => kind == Thrown ? typeof(FlameArcher.FlameArcherThrowFlameState)
            : kind == PutOut || kind == PutOutThere ? typeof(FlameKnight.FlameKnightFireWallState) : typeof(EarthMage.EarthMageEarthWaveState);

        private static bool IsOfKind(int kind, Wave wave) => kind == Cast ? wave is CombustionWave : kind == Churning ? wave is ChurningEarth : IsTouch(kind) ? wave is EarthWave
            : kind == Seekers ? wave is IceWaveBase : kind < Cast ? wave is EarthWave : wave is FireWall;

        // Only the numbers are looked at.
        private static bool OnlyNumbers(int kind) => kind >= Cast && kind <= Thrown;

        private static string NameOfStep(int kind, bool versus) => Names[kind] + (versus ? "-versus" : "-co-op");

        private IEnumerator WaveStep(int kind, bool versus)
        {
            PlaceEverywhere(Wizard(0), Middle + 5f * Vector2.left);
            PlaceEverywhere(Wizard(Guest), Middle + 5f * Vector2.left + 3f * Vector2.down);
            Enemy? mage = null;
            var problems = new List<string>();
            string state = "";
            if (EnemyOf(kind) is System.Type who)
            {
                // A seeker hunts what is within 10 units of it, and the host's wizard stands 5 left of the middle. With the mage 5 right of it, no
                // seeker hunted it, and no wave came (waves-meet 2026-12-28_16-34-10; in versus the guest's wizard is 3 units off).
                _standsOff = kind == Seekers ? 0f : 5f;
                mage = Enemy.Spawn(who.Name, Middle + _standsOff * Vector2.right, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(mage);
                // It would walk up to the wizards, and its first rock would hit one before the step begins (waves-meet 2026-12-28_14-20-39).
                _stands = mage;
                yield return Within(5f, () => EnemyStateSync.HasId(mage) && mage.fsm != null && mage.fsm.currentState != null);
                yield return Wait(1.5f); // it is there on the guest too
                if (ArcanaOf(kind) == "")
                {
                    state = mage.fsm == null ? "" : AttackMeetsProof.StateOf(mage, AttackOf(kind));
                    if (state == "") problems.Add($"the {who.Name} has no such attack");
                }
            }
            Order("arm", kind.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            if (!HostSays("ready") || GuestSays() != "ready") problems.Add("not ready on both screens");
            Order("go", kind.ToString());
            yield return Wait(0.3f);
            if (mage != null && state != "") yield return BeginAsInGame(mage, state);
            yield return Within(RunSec, () => _over && GuestSays() != "");
            string there = GuestSays();
            if (!_over || there == "") problems.Add($"no wave, or it never ended, on {(_over ? "the guest" : "the host")}");
            else if (OnlyNumbers(kind)) CompareNumbers(kind, there.Split(',')[0], problems);
            else if (kind == PutOut || kind == PutOutThere)
            {
                string[] its = there.Split(',');
                int here = _waves.Count(IsOut), out_ = int.Parse(its[1]), all = int.Parse(its[0]);
                if (kind == PutOut ? !_met : its[2] != "met") problems.Add("they met nothing, so this shows nothing");
                if (kind == PutOut && here < _waves.Count) problems.Add("the host's burnt on, so this shows nothing");
                if (kind == PutOutThere && here > 0) problems.Add("the host's went out, so this shows nothing");
                if (all != _waves.Count) problems.Add("not as many walls on the guest");
                if (kind == PutOut && out_ < all) problems.Add("the guest's burnt on");
                if (kind == PutOutThere && out_ > 0) problems.Add("the guest's went out there");
            }
            else if (IsTouch(kind) || kind == BrokenArrow)
            {
                string[] its = there.Split(',');
                if (IsTouch(kind) && (its[0] != _number.ToString() || _number == 0)) problems.Add("another number on the guest, or none");
                if (!_met || its[2] != "met") problems.Add("it was not tried on both screens, so this shows nothing");
                if (IsTouch(kind) && _steps != (kind == Touched ? 1 : 0)) problems.Add("the host's did not do its part, so this shows nothing");
                if (kind == BrokenArrow && _steps != 0) problems.Add("the host's broken arrow went");
                if (its[1] != _steps.ToString()) problems.Add(kind == BrokenArrow ? "the guest's broken arrow went" : _steps == 1 ? "the guest's did not burst" : "only the guest's burst");
            }
            else if (kind == Dash)
            {
                string[] its = there.Split(',');
                if (its[0] != _number.ToString() || _number == 0) problems.Add("another number on the guest, or none");
                if (!_met || _steps >= Flames) problems.Add("the host's was not cut off, so this shows nothing");
                if (int.Parse(its[1]) == 0) problems.Add("no flame was left on the guest's screen to count");
                if (int.Parse(its[1]) > _steps) problems.Add("more flames stay on the guest's screen");
            }
            else
            {
                string[] its = there.Split(',');
                int number = int.Parse(its[0]), steps = int.Parse(its[1]);
                if (_number == 0) problems.Add("the wave has no number on the host");
                if (number != _number) problems.Add("another number on the guest");
                bool onHost = kind == Hits || kind == Taken || kind == Loses;
                if (onHost ? !_met : its[2] != "met") problems.Add("it met nothing, so this shows nothing");
                if (onHost && _steps >= RanOn) problems.Add("the host's did not end, so this shows nothing");
                if (!onHost && _steps < RanOn) problems.Add("the host's ended, so this shows nothing");
                if (onHost && steps > _steps + Late) problems.Add("the guest's ran on");
                if (!onHost && steps < RanOn) problems.Add("the guest's ended there");
            }
            string name = NameOfStep(kind, versus), detail = $"on the host {Result(kind)}; on the guest {there}";
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;
            Order("rest", kind.ToString());
            _stands = null;
            if (mage != null) mage.health.TakeDamage(new AttackInfo { skillID = Other, damage = 99999 });
            yield return Wait(1.5f);
        }

        private void CompareNumbers(int kind, string there, List<string> problems)
        {
            var its = there.Split('/').Select(int.Parse).ToList();
            if (_numbers.Count == 0 || its.Count == 0) problems.Add("no wave");
            if (_numbers.Contains(0)) problems.Add("a wave has no number on the host");
            if (its.Contains(0)) problems.Add("a wave has no number on the guest");
            // Of several seekers one can go off after a screen has stopped looking.
            if (kind == Seekers ? !its.Intersect(_numbers).Any() : !new HashSet<int>(its).SetEquals(_numbers)) problems.Add("other numbers on the guest");
        }

        // -- Both copies -------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            if (_stands != null && _stands.rigidbody2D != null)
                EnemyPlaces.Put(_stands, Middle + _standsOff * Vector2.right);
            base.Tick(now);
        }

        // order: number, stage, which kind
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            int kind = int.Parse(order[2]);
            bool decides = (kind < Cast || kind == PutOut || kind == PutOutThere)
                && Test.IsHostRole == (kind == Hits || kind == Taken || kind == Loses || kind == PutOut);
            switch (order[1])
            {
                case "arm":
                    if (isNew) Arm(kind, decides);
                    if (!IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return;
                    if (ArcanaOf(kind) != "" && PlayerConfigSync.ArcanaOf(Wizard(0).assignedSkills[SlotOf(kind)]).Id != ArcanaOf(kind)) return;
                    if (EnemyOf(kind) is System.Type who && !EnemyStateSync.SnapshotIds().Values.Any(e => who.IsInstanceOfType(e))) return;
                    Wizard(0).cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    break;
                case "go":
                    if (_over) return;
                    _cast = ArcanaOf(kind) != "" && Test.IsHostRole && !_found;
                    Follow(kind, decides);
                    if (_over) Answer(order, Result(kind));
                    break;
                case "rest":
                    if (!isNew) return;
                    _cast = WavesMeet.Blind = false;
                    LetHit();
                    if (_other != null) Object.Destroy(_other.gameObject);
                    break;
            }
        }

        private static int SlotOf(int kind) => IsDash(kind) ? DashSlot : ArcanaSlot;

        // Of this screen: numbers, how many rocks, walls that are out or flames that stay, and whether it met something.
        private string Result(int kind) => (OnlyNumbers(kind) ? string.Join("/", _numbers.Select(n => n.ToString()).ToArray())
                : kind == PutOut || kind == PutOutThere ? _waves.Count.ToString() : _number.ToString())
            + "," + (kind == PutOut || kind == PutOutThere ? _waves.Count(IsOut) : _steps) + "," + (_met ? "met" : None);

        // Readable also when the game has taken the wall away.
        private static bool IsOut(Wave wall) => Damage(wall) <= 0;

        private void Arm(int kind, bool decides)
        {
            _kind = kind;
            _waves.Clear();
            _numbers.Clear();
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            _wave = _other = null;
            _number = _steps = 0;
            _found = _met = _over = _cast = false;
            _before.Clear();
            foreach (var wave in SceneThings.All<Wave>()) _before.Add(wave.GetInstanceID());
            WavesMeet.Blind = (kind < Cast || kind == PutOut || kind == PutOutThere) && !decides;
            if (ArcanaOf(kind) == "" || !Test.IsHostRole) return;
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, SlotOf(kind), new RunArcana { Id = ArcanaOf(kind), Upgraded = kind == Seekers }); // only then a seeker makes a wave
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private void Follow(int kind, bool decides)
        {
            if (kind >= Cast)
                foreach (var wave in SceneThings.All<Wave>())
                    if (IsOfKind(kind, wave) && _before.Add(wave.GetInstanceID()))
                    {
                        if (!_found) _foundAt = Time.time;
                        _found = true;
                        _waves.Add(wave);
                        _numbers.Add(WavesMeet.Number(wave));
                    }
            if (OnlyNumbers(kind))
            {
                _over = _found && Time.time > _foundAt + SeeSec;
                return;
            }
            if (kind == PutOut || kind == PutOutThere)
            {
                FollowWalls(decides);
                return;
            }
            if (kind == Dash)
            {
                FollowDash();
                return;
            }
            if (IsTouch(kind))
            {
                FollowTouch(kind);
                return;
            }
            if (kind == BrokenArrow)
            {
                FollowArrow();
                return;
            }
            if (!_found)
            {
                _wave = SceneThings.All<Wave>().FirstOrDefault(w => !_before.Contains(w.GetInstanceID()) && IsOfKind(kind, w));
                if (_wave == null) return;
                _found = true;
                _number = WavesMeet.Number(_wave);
            }
            if (_wave != null) _steps = Mathf.Max(_steps, Step(_wave));
            if (_wave == null || !_wave.IsSpawning)
            {
                _over = true;
                return;
            }
            if (!decides || _met) return;
            bool loses = kind == Loses || kind == LosesThere;
            if (loses && _other == null) _other = Stronger();
            if (_steps < MeetsAt) return;
            if (kind == Hits || kind == HitsThere) Hit.Invoke(_wave, new object?[] { null });
            else if (!loses) TakeAway(_wave);
            else if (!Beats(_other!, _wave)) return;
            _met = true;
        }

        private void FollowWalls(bool decides)
        {
            if (!_found) return;
            if (_waves.All(wall => wall == null || IsOut(wall)))
            {
                _over = true;
                return;
            }
            if (!decides || _met) return;
            if (_other == null) _other = Stronger();
            if (_waves.Any(wall => wall == null || wall.IsSpawning)) return;
            foreach (var wall in _waves)
                if (!Beats(_other, wall)) return;
            _met = true;
        }

        // The host strikes its wizard out of the dash; what counts are the flames that this screen shows a moment after its wall has stopped.
        private void FollowDash()
        {
            if (!_found) return;
            var wall = _waves[0];
            _number = _numbers[0];
            if (Test.IsHostRole && !_met && wall != null && wall.IsSpawning && Step(wall) >= MeetsAt)
            {
                _met = true;
                Wizard(0).fsm.ChangeState("Hurt", false);
            }
            if (wall != null && wall.IsSpawning)
            {
                _stoppedAt = Time.time;
                return;
            }
            if (Time.time < _stoppedAt + SettleSec) return; // the word can come a moment after the blow
            _steps = Test.IsHostRole ? Step(_waves[0]) : Pool(_waves[0]).Count(piece => piece != null && piece.gameObject.activeSelf);
            _over = true;
        }

        // One of its rocks strikes, as the game lets it, whoever stands there: only the roll is different here and there.
        private void FollowTouch(int kind)
        {
            if (!_found) return;
            var rocks = _waves[0] as EarthWave;
            _number = _numbers[0];
            if (rocks != null)
            {
                if (!_met && Step(rocks) >= MeetsAt)
                {
                    Entity target = GameController.pvpOn ? (Entity)Wizard(Guest) : EnemyStateSync.SnapshotIds().Values.First(e => e is EarthMage, "the earth mage of this step");
                    _evader = target.health;
                    _evader.evadeStat.AddMod(Test.IsHostRole == (kind == Evaded) ? _sure : _hardly);
                    var body = target.GetComponentsInChildren<Collider2D>(true).First(c => c.GetComponent<Health>() != null || c.transform.parent != null && c.transform.parent.GetComponent<Health>() != null, "the body of whom the rocks touch");
                    var piece = Pieces(rocks).First(p => p != null && p.gameObject.activeInHierarchy, "a rock that is up");
                    Strikes.Invoke(piece, new object[] { body });
                    _met = true;
                }
                if (Burst(rocks)) _steps = 1;
            }
            if (_met && Time.time > _foundAt + SeeSec) _over = true;
        }

        private void LetHit()
        {
            if (_evader == null) return;
            _evader.evadeStat.RemoveMod(_sure);
            _evader.evadeStat.RemoveMod(_hardly);
            _evader = null;
        }

        // As the event in its picture calls it, in the frame in which it broke.
        private void FollowArrow()
        {
            var arrow = SceneThings.All<MultiShotArrow>().FirstOrDefault(a => a != null && a.gameObject.activeInHierarchy && !Gone(a));
            if (arrow == null) return;
            _found = _met = _over = true;
            arrow.ResetProjectile();
            arrow.SpeedUp();
            _steps = Gone(arrow) ? 1 : 0;
        }

        // A stronger wave that only this screen has, far off. It must be a wall of fire: the game finds a wave by the parts of its pieces, and most
        // waves have only one part at their head, which it does not find (the same run: against a Combustion Wave nothing ended). The guest leaves the end to the host only if both waves are known.
        private Wave Stronger()
        {
            var wave = Object.Instantiate(FireWall.Prefab, Middle + 40f * Vector2.up, Quaternion.identity).GetComponent<Wave>();
            wave.SetSkillData(Wizard(0).skillCategory, Player.SummonFireWall.staticID, 1, false, false);
            wave.maxWaveCount = 1000;
            _before.Add(wave.GetInstanceID()); // none of the walls that are looked at
            WavesMeet.Give(wave, OtherNumber);
            return wave;
        }

        private static bool Beats(Wave stronger, Wave wave)
        {
            // The game knows a wave by the collider of one of its parts.
            var part = stronger.GetComponentsInChildren<WaveCollisionDetector>(true).FirstOrDefault(d => d.transform.parent != null && d.transform.parent.parent == stronger.transform);
            if (part == null) return false; // they are made in its first frame
            Damage(stronger) = 100000;
            Met.Invoke(wave, new object[] { part.GetComponent<Collider2D>() });
            return true;
        }

        private static void TakeAway(Wave wave)
        {
            var shield = new GameObject(Other).AddComponent<NegateWaves>();
            shield.skillCategory = Other;
            try { Takes.Invoke(shield, new object[] { wave.GetComponentInChildren<WaveCollisionDetector>(true).GetComponent<Collider2D>() }); }
            finally { Object.Destroy(shield.gameObject); }
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            string key = IsDash(_kind) ? DashKey : Skill2;
            if (_cast && IsDash(_kind)) state.MoveVector = Vector2.right;
            float now = Time.unscaledTime;
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(key);
            }
            else if (_held) state.HeldButtons.Add(key);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                _releaseAt = now + HoldSec;
                state.PressedButtons.Add(key);
                state.HeldButtons.Add(key);
            }
            return state;
        }

        public override System.Func<IEnumerable<string>> StepNames => () => Enumerable.Range(0, Names.Length).SelectMany(kind => new[] { false, true }.Select(versus => NameOfStep(kind, versus)));

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            int steps = Enumerable.Range(0, Names.Length).Sum(kind => new[] { false, true }.Count(versus => Test.Wants(NameOfStep(kind, versus))));
            steps *= Test.Times;
            if (_done == steps) Test.Pass("all-tried", $"{_done} steps");
            else Test.Fail("all-tried", $"{_done} steps of {steps}");
        }
    }
}
#endif
