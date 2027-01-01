#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The random player with a seed: three wizards do things at the same time on purpose, half of them within three frames of another, and
    // the host strikes, freezes, fells, grabs and drops them in between (MomentPlan makes the list from the seed, MomentHooks does it).
    // Every 6 s all let go, and after 1.5 s and when all is calm the screens must say the same (MomentWatch, MomentRule): where everybody is
    // and in which state, nothing left over, every number once and the same.
    //   moments-random         co-op, at two knights that cannot die and do not strike
    //   moments-random-fight   co-op, three new enemies in every stretch, which fight back
    //   moments-random-versus  the arena
    //   moments-random-refused co-op; the host holds back the press of an arcana that works step by step, and strikes that wizard before it looks at it
    //   moments-shorten        plays the stretch in the file of -MomentList until 3 of 5 plays fail, then makes it shorter while it still does
    //
    // -Seed n gives the same list again; the game itself is not the same twice. A stretch that fails is saved with the recordings of the host as
    // moments-<seed>-<stretch>.txt, and the level is loaded anew: the next stretch begins without what is left of the fault. So a file always
    // holds all that was done since the last quiet point that was well. scripts/run-moments.ps1 plays seed after seed and shortens what it finds.
    //   stretch-<n>     only one that failed, with what the screens said
    // Each wizard has an outfit, three to six relics and a hand from the seed, others in each stretch (RandomBuild): the notes build-<n> name them, a stretch that
    // fails says them again, and its file holds them. In 26 stretches every relic of the game is dealt once or more. Not all forms can have all of it:
    //   -versus   no relics: the game has none in the arena
    //   -refused  the hand only. There each press has to meet its blow, and evasion, shields and armour of a build would take blows away
    // Relics that strike or shoot by themselves all the time (Wardrobe.IsRestless) are worn from the first deed to the last only, or no point would be quiet.
    //   quiet-points    how many were judged and were well
    //   refused-in-time moments-random-refused, instead of did-something: the host struck with the press in its hands
    //   did-something   the wizards cast, and what the host does to them was done: a list that does nothing finds nothing
    //   came-up         moments-random-refused: the host refused casts whose steps were still under way on this guest
    // Without a fix that is known it must find the fault: in CastMakers.cs begin StopSteps with "return;" and play moments-random-refused. Expected:
    // came-up passes and stretches fail with "R2 made after the word on guest n: ...". moments-random itself has such a cast in one stretch of a hundred:
    // four seeds of 2026-12-28 did not have it once, with the fix or without.
    [Scenario("moments-random")]
    [Scenario("moments-random-fight")]
    [Scenario("moments-random-versus")]
    [Scenario("moments-random-refused")]
    [Scenario("moments-shorten")]
    internal sealed class MomentsRandomProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", Shorten = "moments-shorten", Refused = "moments-random-refused"; // wide and empty
        private const string Arm = "arm", Go = "go", Rest = "rest", First = "first", Again = "again", Ready = "ready", Calm = "calm", Worn = "worn";
        private const int Wizards = 3, MostFindings = 6;
        private const float LimitSec = 10f, ArmLimitSec = 30f, CalmSec = 1f, SettleLimitSec = 12f, LookEverySec = 0.2f, SecondLookSec = 0.5f;
        private const float BetweenSec = 2.5f;       // units, from the middle to each wizard
        private const float HeldSec = 0.5f;          // by then the guests show the knights where they are held, and who was pushed by one has come to rest
        private const float LeadSec = 0.4f;          // the order to go is on every screen by then
        private const float LiesSec = 0.5f;          // one that fell lies so long before it is brought back
        private const float MeterMs = 400f;          // so long before the press a signature is made ready
        private const float HoldEarlyMs = 100f, HoldLateMs = 300f; // before the press, and after the blow is due if no press has come
        private const int Lethal = 99999;
        private static readonly string[] Foes = { "Knight", "Rogue", "Lancer", "FlameArcher", "WindMage", "EarthMage", "WindRogue", "FrostArcher" };

        private readonly MomentPlan _plan;
        private readonly bool _fromFile = Plugin.AutoTestScenario.ConfigFile.Bind("AutoTest", "MomentList", "", "").Value != "";
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("Moments", true, 0);
        private BossRoomEventHandler? _room;

        // Every screen: the present stretch.
        private MomentHands? _hands;
        private readonly SpentPresses _spent = new SpentPresses(MomentPlan.Buttons);
        private float _startAt;                      // unscaled; the same moment on all screens, by the computer's clock
        private RunArcana[][] _wanted = new RunArcana[0][];
        private string[] _outfits = new string[0], _relics = new string[0];
        private string _name = "";
        private bool _armed, _calmsDown;
        private float _nextLook, _changedAt, _armAt;
        private HashSet<int> _there = new HashSet<int>();

        // Host
        private readonly List<Enemy> _foes = new List<Enemy>();
        private Vector2 _middle;
        private bool _quietNow; // host: from the end of the deeds to the next ones
        private bool _knightsHeld; // host: the knights are held in their places, see HoldKnights
        private int _plays;

        // Host, moments-random-refused: the presses that wait for their blow.
        private struct Hold { public int Slot; public float From, Strike; }
        private readonly Queue<Hold> _holds = new Queue<Hold>();
        private bool _holding;
        private float _deedsStart;
        private int _refusedInTime, _pairs;
        private int _stretchesHere; // every screen
        private static MomentsRandomProof? _running;
        private static readonly System.Reflection.FieldInfo Queues = HarmonyLib.AccessTools.Field(typeof(NetManager), "_presses");
        private bool _loaded, _calmed;
        private string _mine = "";
        private int _quiet, _well, _casts;
        private readonly int[] _asked = new int[Enum.GetValues(typeof(DeedKind)).Length], _done = new int[Enum.GetValues(typeof(DeedKind)).Length];
        private List<string> _problems = new List<string>();
        private string _names = "";
        private List<string>? _fault;                // moments-shorten: what is looked for

        public MomentsRandomProof(IScenarioHost test) : this(test, PlanOf(test)) { }

        private MomentsRandomProof(IScenarioHost test, MomentPlan plan) : base(test, plan.Form == MomentForm.Versus)
        {
            _plan = plan;
            GuestClaims.BelieveAll = true; // the guests give themselves arcana
            InputCapture.SetScriptedProvider(Poll);
            _running = this;
            if (test.IsHostRole && plan.Form == MomentForm.Refused)
                F4Patches.Harmony.Patch(HarmonyLib.AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(MomentsRandomProof), nameof(HoldThePress)));
        }

        // As MomentsProof does for its cells. The blow falls in the very frame in which the host looks at the press.
        private static bool HoldThePress()
        {
            var test = _running;
            if (test == null || test._holds.Count == 0) return true;
            var hold = test._holds.Peek();
            float ms = 1000f * (Time.unscaledTime - test._deedsStart);
            if (ms < hold.From || Wizard(hold.Slot) == null) return true;
            if (!test._holding)
            {
                test._holding = true;
                SyncRecorder.PressHeld(hold.Slot, true);
            }
            var presses = ((PressQueue[])Queues.GetValue(null))[hold.Slot];
            bool isLate = ms >= hold.Strike + HoldLateMs;
            if (presses.Count == 0 && !isLate)
            {
                MomentsProof.ForgetInput(); // the network's thread could add the press between this look and the game's own
                return false;
            }
            bool isPress = presses.Count > 0 && (presses.NextCast >= 0 || presses.NextPresses);
            if (!isPress && !isLate) return true;
            if (isPress && ms < hold.Strike) return false;
            test._holds.Dequeue();
            test._holding = false;
            if (isPress)
            {
                // No blow stops a signature: the game starts it out of a stun while the button is down.
                Wizard(hold.Slot).ForceOverdriveExpire();
                if (MomentHooks.Apply(MomentThing.Blow, hold.Slot))
                {
                    test._refusedInTime++;
                    test._done[(int)DeedKind.Blow]++;
                }
            }
            SyncRecorder.PressHeld(hold.Slot, false);
            return true;
        }

        private static MomentPlan PlanOf(IScenarioHost test)
        {
            var config = Plugin.AutoTestScenario.ConfigFile;
            string file = config.Bind("AutoTest", "MomentList", "", "").Value;
            if (file != "") return MomentPlan.Read(File.ReadAllText(file));
            if (test.ScenarioName == Refused) return MomentPlan.MakeRefused(config.Bind("AutoTest", "Seed", 1, "").Value, Wizards);
            var form = test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal) ? MomentForm.Versus
                : test.ScenarioName.EndsWith("-fight", StringComparison.Ordinal) ? MomentForm.Fight : MomentForm.Coop;
            return MomentPlan.Make(config.Bind("AutoTest", "Seed", 1, "").Value, Wizards, form);
        }

        private bool AtKnights => _plan.Form == MomentForm.Coop || _plan.Form == MomentForm.Refused;
        private bool Shortens => Test.ScenarioName == Shorten;

        protected override string? CannotRun => Guests != Wizards - 1 ? "this test needs exactly two guests"
            : Shortens && _plan.All.Count != 1 ? "this test needs -MomentList with one stretch in it" : null;

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            Test.Note("seed", $"{_plan.Seed}, {_plan.Form}, {_plan.All.Count} stretches");
            if (Shortens)
            {
                yield return MakeShorter();
                yield break;
            }
            // A list that was read has its builds in it, or was written before there were any.
            if (!_fromFile && _plan.Form != MomentForm.Refused)
                _plan.Dress(new BuildDeck(_plan.Seed, Wizards, Versus ? new List<RelicCard>() : Wardrobe.Relics(), Wardrobe.Outfits())); // the game has no relics in the arena
            Save($"moments-{_plan.Seed}-all.txt", _plan.All, "");
            int found = 0;
            foreach (var stretch in _plan.All)
            {
                yield return PlayStretch(stretch);
                if (_problems.Count == 0) continue;
                string file = $"moments-{_plan.Seed}-{stretch.Number}.txt";
                Save(file, new[] { stretch }, Remarks());
                Test.Fail("stretch-" + stretch.Number, $"{string.Join("; ", _problems.ToArray())} (seed {_plan.Seed}, {file}; {_names})");
                if (++found < MostFindings) continue;
                Test.Note("stopped", $"{found} stretches failed; those after {stretch.Number} were not played");
                break;
            }
        }

        private string Remarks() => "# " + _names + "\n" + string.Join("", _problems.Select(p => "# " + p.Replace('\n', ' ').Replace('\r', ' ') + "\n").ToArray());

        private void Save(string name, IEnumerable<MomentStretch> stretches, string remarks)
        {
            string folder = Path.Combine(BepInEx.Paths.BepInExRootPath, "wol-recordings"); // the harness keeps it with the run
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name), remarks + MomentPlan.Write(_plan.Seed, _plan.Form, stretches));
        }

        private IEnumerator MakeShorter()
        {
            var whole = _plan.All[0];
            int failed = 0, played = 0;
            IEnumerator Plays(MomentStretch stretch)
            {
                failed = played = 0;
                while (MomentShortener.Fails(failed, played) == null)
                {
                    yield return PlayStretch(stretch);
                    played++;
                    if (_problems.Count == 0) continue;
                    // The first problem of the whole stretch says which fault it is. Another one on the way is a finding of its own.
                    if (_fault == null) _fault = _problems;
                    if (MomentVerdict.SameFault(_problems, _fault)) failed++;
                    else Test.Note("another-fault", string.Join("; ", _problems.ToArray()));
                }
            }

            yield return Plays(whole);
            bool repeats = MomentShortener.Fails(failed, played) == true;
            if (!repeats)
            {
                Test.Fail("repeats", $"failed {failed} of {played} times: for the list of things seen once, with its recording");
                yield break;
            }
            Test.Pass("repeats", $"failed {failed} of {played} times: {string.Join("; ", _fault!.ToArray())}");
            var search = new MomentShortener(whole);
            while (search.Next() is MomentStretch one)
            {
                yield return Plays(one);
                bool still = MomentShortener.Fails(failed, played) == true;
                search.Say(still);
                Test.Note("shorter", $"{one.Deeds.Count} deeds: {(still ? "still fails" : "well")}, {failed} of {played}");
                // Saved at every step: a run that ends too early has shown something as well.
                if (still) Save($"moments-short-{_plan.Seed}-{whole.Number}.txt", new[] { search.Best }, Remarks());
            }
            Save($"moments-short-{_plan.Seed}-{whole.Number}.txt", new[] { search.Best }, "# " + _names + "\n" + string.Join("", _fault!.Select(p => "# " + p + "\n").ToArray()));
            Test.Pass("shortest", $"{search.Best.Deeds.Count} of {whole.Deeds.Count} deeds after {search.Tried} tries: {search.Best.Write(';')}");
        }

        // _problems: what was wrong at the quiet point after it.
        private IEnumerator PlayStretch(MomentStretch stretch)
        {
            _problems = new List<string>();
            if (!_loaded)
            {
                yield return Load(Versus ? Arena.Scene : RoomScene);
                if (Versus) yield return Bell();
                else yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
                Vector2 near = Versus ? Party().Aggregate(Vector2.zero, (sum, slot) => sum + (Vector2)Wizard(slot).transform.position) / Party().Count
                    : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
                _middle = SpellSweepProof.OpenPlace(near);
                _foes.Clear();
                _loaded = true;
            }
            yield return SetUp(stretch);
            if (_problems.Count > 0) { _loaded = false; yield break; }

            long start = DateTime.UtcNow.Ticks + (long)(LeadSec * TimeSpan.TicksPerSecond);
            Order(Go, start.ToString(), stretch.Write(';'));
            _quietNow = _knightsHeld = false;
            yield return DoTheDeeds(stretch, Time.unscaledTime + LeadSec);
            _quietNow = true;

            // The quiet point
            if (!Versus) foreach (int slot in Party()) Wardrobe.TakeOff(Wizard(slot), Wardrobe.IsRestless);
            Order(Rest);
            // Not in the frame of the death: a guest was told of both at once and showed neither the ghost nor the portal (2026-12-29_14-46-28, 424.4 s). No player can do that.
            var diedAt = new Dictionary<int, float>();
            void BringBacks()
            {
                foreach (int slot in Party())
                {
                    if (!Wizard(slot).IsDead) { diedAt.Remove(slot); continue; }
                    if (!diedAt.TryGetValue(slot, out float at)) diedAt[slot] = Time.unscaledTime;
                    else if (at >= 0f && Time.unscaledTime - at >= LiesSec) { MomentHooks.BringBack(slot); diedAt[slot] = -1f; }
                }
            }
            EndFoes();
            yield return Wait(MomentPlan.QuietMs / 1000f);
            yield return Within(SettleLimitSec + LimitSec, () =>
            {
                // One that fell just as all let go.
                if (!Versus) BringBacks();
                return EverybodySays(Calm) && (Versus || !diedAt.Values.Any(at => at >= 0f));
            });
            if (AtKnights) yield return Wait(HeldSec);
            var fallen = Party().Where(slot => Wizard(slot).IsDead).ToList();
            yield return Look(First, fallen);
            var first = _problems;
            if (first.Count > 0)
            {
                yield return Wait(SecondLookSec);
                yield return Look(Again, fallen);
                _problems = MomentVerdict.Lasting(first, _problems);
            }
            _quiet++;
            if (_problems.Count == 0) _well++;
            // In versus one that fell gets up with the next round only.
            if (_problems.Count > 0 || fallen.Count > 0) _loaded = false;
        }

        private IEnumerator SetUp(MomentStretch stretch)
        {
            yield return Within(LimitSec, () => Party().All(slot => IsFree(Wizard(slot))));
            yield return Dress(stretch);
            for (int slot = 0; slot < Wizards; slot++)
            {
                var wizard = Wizard(slot);
                Vector2 at = _middle + BetweenSec * (Vector2)(Quaternion.Euler(0f, 0f, 90f + 120f * slot) * Vector3.right);
                at = HostPlaces.Put(wizard, at);
                wizard.lastCheckpoint = at;
                wizard.health.CurrentHealthValue = (int)wizard.health.healthStat.ModifiedValue;
                wizard.OverdriveProgress = 0f;
            }
            // Those that fight come once everybody is ready. Before, they struck while the wizards were made ready: one that lost an arcana with each blow never was
            // (stretch 2), and each screen noted another beginning, a burn or a shield of the moment, against which the end is judged (stretches 1 and 9 of 2026-12-29_14-46-28).
            if (stretch.Foes.Count == 0) MakeFoes(stretch);
            var arms = stretch.Arms.Select(Wardrobe.HandOf).ToArray();
            _names = string.Join(" / ", stretch.Builds.Count == 0 ? arms : arms.Select((hand, slot) => Wardrobe.Describe(stretch.Builds[slot], hand)).ToArray());
            if (stretch.Builds.Count > 0) Test.Note("build-" + stretch.Number, $"seed {_plan.Seed}: {_names}");
            // The harness takes a line that comes again and again for a test that is stuck, and a short list is played up to five times.
            Order(Arm, arms.Concat(new[] { $"seed {_plan.Seed}, stretch {stretch.Number}, play {++_plays}" })
                .Concat(Enumerable.Range(0, Wizards).Select(slot => stretch.Builds.Count == 0 ? RandomBuild.None : stretch.Builds[slot].Outfit)).Concat(RelicsNow()).ToArray());
            yield return Within(ArmLimitSec, () => EverybodySays(Ready));
            if (!EverybodySays(Ready)) _problems.Add($"R1 not ready: host '{_mine}', {string.Join(", ", GuestSlots.Select(g => $"guest {g} '{GuestSays(g)}'").ToArray())}");
            else yield return Wear(stretch);
            if (stretch.Foes.Count > 0 && _problems.Count == 0) MakeFoes(stretch);
        }

        // Each wizard's as they are on the host: sets have formed, and some relics have put others in their place.
        private static IEnumerable<string> RelicsNow() => Enumerable.Range(0, Wizards).Select(slot => Wardrobe.Carried(Wizard(slot)));

        private const float RelicsSettleSec = 0.5f;

        // Before the wizards are made ready, all relics that let the room come to rest.
        private IEnumerator Dress(MomentStretch stretch)
        {
            if (Versus) yield break;
            foreach (int slot in Party()) Wardrobe.TakeOff(Wizard(slot));
            if (stretch.Builds.Count == 0) yield break;
            foreach (int slot in Party()) Wardrobe.PutOn(Wizard(slot), stretch.Builds[slot].Relics.Where(id => !Wardrobe.IsRestless(id)));
            yield return Wait(RelicsSettleSec);
        }

        // The others only for the deeds: what they do has no part in what is left over.
        private IEnumerator Wear(MomentStretch stretch)
        {
            if (Versus || !stretch.Builds.Any(build => build.Relics.Any(Wardrobe.IsRestless))) yield break;
            foreach (int slot in Party()) Wardrobe.PutOn(Wizard(slot), stretch.Builds[slot].Relics.Where(Wardrobe.IsRestless));
            yield return Wait(RelicsSettleSec);
            Order(Worn, RelicsNow().ToArray());
            yield return Within(LimitSec, () => EverybodySays(Worn));
            if (!EverybodySays(Worn))
                _problems.Add($"R1 other relics than on the host: {string.Join(", ", GuestSlots.Where(g => GuestSays(g) != Worn).Select(g => "guest " + g).ToArray())}, the host has {string.Join(" / ", RelicsNow().ToArray())}");
        }

        private static IEnumerable<int> GuestSlots => Enumerable.Range(1, Wizards - 1);

        private bool EverybodySays(string what) => _mine == what && GuestSlots.All(guest => GuestSays(guest) == what);

        private void MakeFoes(MomentStretch stretch)
        {
            if (Versus) return;
            _foes.RemoveAll(foe => foe == null || foe.health.CurrentHealthValue <= 0);
            bool fight = stretch.Foes.Count > 0;
            int count = fight ? stretch.Foes.Count : 2;
            for (int i = 0; i < count; i++)
            {
                Vector2 at = FoePlace(i, count);
                if (i < _foes.Count)
                {
                    EnemyPlaces.Put(_foes[i], at);
                    continue;
                }
                var foe = Enemy.Spawn(fight ? Foes[stretch.Foes[i] % Foes.Length] : "Knight", at, Level.levelContainer, false, true, false, true, false);
                if (!fight) HarmlessEnemy.Make(foe);
                _foes.Add(foe);
            }
        }

        private Vector2 FoePlace(int i, int count) =>
            _middle + (BetweenSec + 1.5f) * (Vector2)(Quaternion.Euler(0f, 0f, 30f + 360f / count * i) * Vector3.right);

        // A knight that may not strike runs on at its wizard and pushes it through the room, at 5 units a second. By the delay of the line that is up to
        // 0.8 units between the screens, which says nothing about the stretch (seed 1 2026-12-28_12-35-13, stretch 4). So at the quiet point they stand.
        private void HoldKnights()
        {
            if (!_quietNow || !AtKnights) return;
            // Not while the last casts go on. A Blazing Blitz carried a knight along, the host's was taken out of it and put back in every frame, and its fires burst
            // 10 units from the guests'; the beams of an Aqua Beam turned after it (seed 1 2026-12-29_04-32-57, 300.3 and 206.5 s).
            if (!(_knightsHeld |= _calmed)) return;
            for (int i = 0; i < _foes.Count; i++)
            {
                if (_foes[i] == null) continue;
                EnemyPlaces.Put(_foes[i], FoePlace(i, _foes.Count));
            }
        }

        // Their fight must not go on into the quiet point. The two knights stay.
        private void EndFoes()
        {
            if (_plan.Form != MomentForm.Fight) return;
            foreach (var foe in _foes)
                if (foe != null && foe.health.CurrentHealthValue > 0) foe.health.TakeDamage(new AttackInfo { skillID = "Moments", damage = Lethal });
        }

        private IEnumerator DoTheDeeds(MomentStretch stretch, float start)
        {
            var mine = new Queue<MomentDeed>(stretch.Deeds.Where(d => d.Finger(0) == null && d.Kind != DeedKind.Pause)); // they are in the order of their times
            _holds.Clear();
            _deedsStart = start;
            if (_plan.Form == MomentForm.Refused)
            {
                mine = new Queue<MomentDeed>(mine.Where(d => d.Kind != DeedKind.Blow));
                foreach (var blow in stretch.Deeds.Where(d => d.Kind == DeedKind.Blow))
                {
                    if (!(MomentPlan.CastOf(stretch, blow) is MomentDeed press)) continue;
                    _holds.Enqueue(new Hold { Slot = blow.Wizard, From = press.At - HoldEarlyMs, Strike = blow.At });
                    _pairs++;
                }
            }
            var signatures = stretch.Deeds.Where(d => d.Kind == DeedKind.Signature).ToList();
            var pauses = new Queue<MomentDeed>(stretch.Deeds.Where(d => d.Kind == DeedKind.Pause)); // each game opens its own menu (OwnMenu)
            foreach (var deed in stretch.Deeds) _asked[(int)deed.Kind]++;
            yield return Until("deeds", stretch.EndMs / 1000f + LimitSec, () =>
            {
                float ms = 1000f * (Time.unscaledTime - start);
                foreach (var deed in signatures)
                    if (ms >= deed.At - MeterMs && ms < deed.At && !Wizard(deed.Wizard).overdriveReady && !Wizard(deed.Wizard).IsDead) Wizard(deed.Wizard).OverdriveProgress = 100f;
                while (mine.Count > 0 && mine.Peek().At <= ms)
                {
                    var deed = mine.Dequeue();
                    if (Do(deed)) _done[(int)deed.Kind]++;
                }
                // Done when the host has heard of it.
                if (pauses.Count > 0 && ms >= pauses.Peek().At && PauseSync.IsMenuOpen(pauses.Peek().Wizard))
                {
                    pauses.Dequeue();
                    _done[(int)DeedKind.Pause]++;
                }
                return ms >= stretch.EndMs && mine.Count == 0 && _holds.Count == 0 && MenusAtRest && !Enumerable.Range(0, Wizards).Any(PauseSync.IsMenuOpen);
            });
        }

        private readonly Queue<MomentDeed> _pauses = new Queue<MomentDeed>(); // of the own wizard
        private int _resumeAt = -1;
        private bool MenusAtRest => _pauses.Count == 0 && _resumeAt < 0;

        // Every screen: the pause menu of the own wizard.
        private void OwnMenu(float now)
        {
            if (MenusAtRest || GameUI.pauseMenu == null) return;
            float ms = 1000f * (now - _startAt);
            if (_pauses.Count > 0 && ms >= _pauses.Peek().At)
            {
                _resumeAt = _pauses.Dequeue().End;
                if (!GameUI.pauseMenu.gameObject.activeSelf) GameUI.TogglePause();
            }
            if (_resumeAt < 0 || ms < _resumeAt) return;
            if (GameUI.pauseMenu.gameObject.activeSelf) GameUI.TogglePause(); // does nothing before the menu has the focus
            if (!GameUI.pauseMenu.gameObject.activeSelf) _resumeAt = -1;
        }

        // False: the game lets nothing touch the wizard now.
        private static bool Do(MomentDeed deed)
        {
            switch (deed.Kind)
            {
                case DeedKind.PickUp:
                    if (Wizard(deed.Wizard).IsDead) return false;
                    LootManager.DropHealth(Wizard(deed.Wizard).transform.position, 1);
                    return true;
                case DeedKind.Blow: return MomentHooks.Apply(MomentThing.Blow, deed.Wizard);
                case DeedKind.Scratch: return MomentHooks.Apply(MomentThing.Scratch, deed.Wizard);
                case DeedKind.Freeze: return MomentHooks.Apply(MomentThing.Freeze, deed.Wizard);
                case DeedKind.Death: return MomentHooks.Apply(MomentThing.Death, deed.Wizard);
                case DeedKind.Fall: return MomentHooks.Apply(MomentThing.Fall, deed.Wizard);
                case DeedKind.Grab: return MomentHooks.Apply(MomentThing.Grab, deed.Wizard);
                default: throw new InvalidOperationException("the hands do this: " + deed.Kind);
            }
        }

        private IEnumerator Look(string stage, List<int> fallen)
        {
            Order(stage);
            yield return Within(LimitSec, () => _mine != "" && GuestSlots.All(guest => GuestSays(guest) != ""));
            var prints = new MomentPrint?[Wizards];
            for (int slot = 0; slot < Wizards; slot++)
            {
                string says = slot == 0 ? _mine : GuestSays(slot);
                prints[slot] = says == "" ? null : MomentPrint.Read(says);
            }
            if (stage == First && prints[0] is MomentPrint host) _casts += host.Wizards.Sum(w => w.Casts.Values.Sum());
            // One at the most falls in versus, and nobody lies there in co-op.
            _problems = fallen.Count > 0 ? MomentRule.Judge(prints, fallen[0], MomentEnd.Dead, "") : MomentRule.Judge(prints, 0, MomentEnd.Free, "");
        }

        // -- Every screen ------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            if (Test.IsHostRole) HoldKnights();
            base.Tick(now);
            OwnMenu(now);
        }

        private void Reply(string[] order, string what)
        {
            if (Test.IsHostRole) _mine = what;
            else Answer(order, what);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizards = Enumerable.Range(0, Wizards).Select(Wizard).ToArray();
            if (wizards.Any(w => w == null)) return;
            foreach (var wizard in wizards) KeepAlive(wizard.health, _survive, true);
            if (AtKnights) KeepKnightsAlive(_survive, true);
            if (isNew)
            {
                _mine = "";
                _nextLook = 0f;
                _armed = _calmed = false;
                _calmsDown = order[1] == Rest;
                _armAt = _changedAt = now;
            }
            switch (order[1])
            {
                case Arm:
                    if (isNew)
                    {
                        _wanted = order.Skip(2).Take(Wizards).Select(Wardrobe.Arcana).ToArray();
                        _name = order[2 + Wizards];
                        _outfits = order.Skip(3 + Wizards).Take(Wizards).ToArray();
                        _relics = order.Skip(3 + 2 * Wizards).Take(Wizards).ToArray();
                    }
                    if (!_armed && (_armed = GetReady(wizards, now))) Reply(order, Ready);
                    break;
                case Worn:
                    if (_mine == "" && Enumerable.Range(0, Wizards).All(slot => Wardrobe.Carries(wizards[slot], order[2 + slot])))
                    {
                        _mine = Worn; // on a guest too, or it would write its answer in every frame
                        Reply(order, Worn);
                    }
                    break;
                case Go:
                    if (!isNew)
                    {
                        if (_plan.Form == MomentForm.Fight && now < _startAt) MomentWatch.KnowFoes();
                        break;
                    }
                    _stretchesHere++;
                    // The clock of the computer is the same for all; a frame can be long, so not from when the order was read.
                    _startAt = now + (long.Parse(order[2]) - DateTime.UtcNow.Ticks) / (float)TimeSpan.TicksPerSecond;
                    MomentWatch.BlowsFrom(_startAt);
                    var played = MomentPlan.Read(order[3]).All[0];
                    _hands = new MomentHands(played, InputCapture.LocalSlot);
                    foreach (var pause in played.Deeds.Where(d => d.Kind == DeedKind.Pause && d.Wizard == InputCapture.LocalSlot)) _pauses.Enqueue(pause);
                    break;
                case Rest:
                    if (_calmed || !(_calmed = IsCalm(wizards, now))) break;
                    Reply(order, Calm);
                    break;
                case First:
                case Again:
                    if (isNew) Reply(order, MomentWatch.Take().Write());
                    break;
            }
        }

        private bool GetReady(Player[] wizards, float now)
        {
            if (!wizards.All(IsFree)) return false;
            Wardrobe.PutOnOwn(Own, _outfits[InputCapture.LocalSlot], _wanted[InputCapture.LocalSlot]);
            bool buffed = false;
            foreach (var wizard in wizards)
                foreach (var arcana in wizard.skillsDict.Values)
                {
                    if (!(arcana is Player.UseBuffSkill buff) || !buff.buffIsActive) continue;
                    buff.durationStopwatch.IsRunning = false;
                    buffed = true;
                }
            foreach (var wizard in wizards) if (wizard.overdriveReady) wizard.ForceOverdriveExpire();
            foreach (var wizard in wizards) buffed |= SpellSweepProof.CooldownIsToCome(wizard);
            if (buffed || !Enumerable.Range(0, Wizards).All(slot => Wardrobe.Wears(wizards[slot], _outfits[slot], _wanted[slot]) && Wardrobe.Carries(wizards[slot], _relics[slot])) || !IsCalm(wizards, now)) return false;
            foreach (var wizard in wizards) wizard.cooldownManager.ResetCooldowns();
            MomentWatch.Begin(_name);
            return true;
        }

        // Everybody stands free or lies there, the hands are empty, and for a second nothing came or went. Things that make others all the time
        // (a ward, a storm) end this after SettleLimitSec.
        private bool IsCalm(Player[] wizards, float now)
        {
            if (_hands != null && !_hands.AtRest || !MenusAtRest) return false;
            if (!wizards.All(w => IsFree(w) || w.IsDead) || _calmsDown && wizards.Any(w => w.inventory.itemDict.Values.Any(Wardrobe.IsRestless))) _changedAt = now;
            if (now >= _nextLook)
            {
                _nextLook = now + LookEverySec;
                var there = new HashSet<int>(MomentWatch.InScene().Select(one => one.gameObject.GetInstanceID()));
                if (!there.SetEquals(_there)) _changedAt = now;
                _there = there;
            }
            return now - _changedAt >= CalmSec || now - _armAt >= SettleLimitSec;
        }

        private InputState Poll()
        {
            var state = new InputState();
            if (_hands == null || GameController.playerScripts == null || Own == null) return state;
            _hands.Step((int)(1000f * (Time.unscaledTime - _startAt)));
            // As with a real button: a press made in a menu, or before it closed, is not the wizard's until it is let go (seed 3 2026-12-28_13-44-49, stretch 1).
            bool menu = InputCapture.OwnPlayerInMenu();
            for (int button = 0; button < MomentPlan.Buttons; button++)
            {
                bool down = _hands.Pressed.Contains(button), held = _hands.Held.Contains(button);
                string action = InputCapture.GameplayActions[button];
                if (!_spent.IsSpent(button, menu, down))
                {
                    if (held) state.HeldButtons.Add(action);
                    if (down) state.PressedButtons.Add(action);
                    if (_hands.Released.Contains(button)) state.ReleasedButtons.Add(action);
                }
                _spent.Follow(button, menu, down, held);
            }
            _spent.EndFrame(menu);
            if (_hands.Way is int way) state.MoveVector = Quaternion.Euler(0f, 0f, way) * Vector3.right;
            state.AimVector = Aim();
            return state;
        }

        private Vector2 Aim()
        {
            Vector2 own = Own.transform.position;
            var others = Versus ? Enumerable.Range(0, Wizards).Select(Wizard).Where(w => w != null && w != Own && !w.IsDead).Cast<Entity>() : LivingEnemies();
            var nearest = others.OrderBy(e => ((Vector2)e.transform.position - own).sqrMagnitude).FirstOrDefault();
            return nearest == null ? Vector2.right : ((Vector2)nearest.transform.position - own).normalized;
        }

        protected override void Judge(bool isHost)
        {
            MomentWatch.End();
            if (!isHost && Test.ScenarioName == Refused)
                // One in each stretch at the least, of the three or more of this guest and the other: a list without any proves nothing.
                Decide("came-up", _stretchesHere > 0 && CastMakers.RefusedUnderWay >= _stretchesHere,
                    $"{CastMakers.RefusedUnderWay} refused casts had steps left in {_stretchesHere} stretches, expected one in each");
            if (!isHost || Shortens) return; // the host asks the guests
            string kinds = string.Join(", ", Enum.GetValues(typeof(DeedKind)).Cast<DeedKind>().Where(k => k >= DeedKind.PickUp)
                .Select(k => $"{k} {_done[(int)k]} of {_asked[(int)k]}").ToArray());
            Decide("quiet-points", _quiet > 0 && _well == _quiet, $"{_well} of {_quiet} were well");
            if (_plan.Form == MomentForm.Refused)
            {
                // Here the blows end the casts, so how many the host made says nothing: the good and the broken mod both failed by that number (25 to 43 in 26 stretches).
                Decide("refused-in-time", _pairs > 0 && _refusedInTime * 10 >= _pairs * 9, $"{_refusedInTime} of {_pairs} presses met the blow on the host, expected nine of ten");
                return;
            }
            // Of the blows of a list some meet a dash or one who has fallen already.
            bool did = _casts >= Wizards * _quiet && Enum.GetValues(typeof(DeedKind)).Cast<DeedKind>().All(k => k < DeedKind.PickUp || _asked[(int)k] < 5 || _done[(int)k] > 0);
            Decide("did-something", did, $"{_casts} casts on the host in {_quiet} stretches; {kinds}");
        }

        private void Decide(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
