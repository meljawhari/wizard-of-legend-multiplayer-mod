#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The host orders one step after the other and both copies obey: "arm" = put it on, "go" = use it,
    // "rest" = let go of the button at its time and press no more. The spell sweep says "targets" before it makes knights.
    // The guest answers what its own screen shows. Orders and answers go through files, past the mod.
    internal abstract partial class SweepSession : SoakSession, IAutoTestScenario
    {
        protected const int Guest = 1;
        private readonly StageFile _orders = new StageFile("sweep-orders");
        private readonly StageFile[] _answers = Enumerable.Range(0, NetManager.MaxSlots).Select(slot => new StageFile("sweep-answers" + slot)).ToArray();
        private string _order = "", _obeyed = "", _hostSays = "";
        private readonly OrderWords _words = new OrderWords();
        private readonly OrderWords.Parts _obeyedParts = new OrderWords.Parts(), _orderParts = new OrderWords.Parts();
        private readonly OrderWords.LastRead[] _said = Enumerable.Range(0, NetManager.MaxSlots).Select(slot => new OrderWords.LastRead()).ToArray();
        private string[]? _answered; // the order that was answered last, and with what: some answer in every frame
        private string _answeredWith = "";
        private string _where = "", _whereOrder = "", _whereSays = "";

        protected SweepSession(IScenarioHost test, bool versus) : base(test, versus)
        {
            if (!test.IsHostRole) return;
            _orders.Clear();
            foreach (var answer in _answers) answer.Clear();
        }

        protected override string? CannotRun => Guests == 1 ? null : "this test is written for one guest";

        public new void Tick(float now)
        {
            base.Tick(now);
            if (!ScriptRuns) return; // orders are for wizards that are there; what an earlier run left in the file is not for this one
            string order = Test.IsHostRole ? _order : _orders.Read();
            if (!OrderWords.IsWhole(order)) return;
            bool isNew = order != _obeyed;
            _obeyed = order;
            string[] words = _obeyedParts.Of(order);
            if (!ObeysQuiet(words, isNew, now)) Obey(words, isNew, now);
        }

        // Both copies, every frame. order[0] is the number of the step, order[1] what to do. The last one is the number of the order and the mark of its end.
        protected abstract void Obey(string[] order, bool isNew, float now);

        protected void Order(string stage, params string[] what)
        {
            _order = _words.Order(stage, what);
            _orders.Write(_order);
        }

        protected void Answer(string[] order, string what)
        {
            if (ReferenceEquals(order, _answered) && what == _answeredWith) return;
            // The host would not know such an answer and go on as if there were none (crate-shot 2026-12-27_20-02-44).
            if (what.IndexOf('|') >= 0) throw new ArgumentException("'|' parts the answers and cannot be in one: " + what);
            if (!OrderWords.Knows(_obeyed, order)) throw new ArgumentException($"the host asked for {_obeyed} and does not know an answer to {order[1]}");
            string answer = OrderWords.Answer(order, what);
            if (Test.IsHostRole) _hostSays = answer;
            else _answers[InputCapture.LocalSlot].Write(answer);
            _answered = order;
            _answeredWith = what;
        }

        // Host: whether its own copy has answered this to the present order. The guest can be ready first. Told to go on at once, the
        // host's copy never ended the cooldowns, and Aqua Prison begins a wait of 0.125 s when it is put on: the host
        // refused the guest's cast (caught 2026-12-27_20-22-51).
        protected bool HostSays(string what) => OrderWords.Says(_hostSays, _orderParts.Of(_order), what);

        // Host: what this guest says about the present order; "" = nothing yet.
        protected string GuestSays(int guest = Guest) => _said[guest].Of(_answers[guest].Read(), _order);

        // Null while there is nobody: at the title the game has not even the list.
        protected static Player Wizard(int slot) => GameController.playerScripts is { } all && slot < all.Length ? all[slot] : null!;
        protected static Player Own => Wizard(InputCapture.LocalSlot);

        // The host's test makes its knights unable to die. The guest's does the same to its copies: the comparison of the
        // screens reads that number too.
        protected static void KeepKnightsAlive(BoolVarStatMod survive, bool on)
        {
            foreach (var enemy in EnemyStateSync.SnapshotIds().Values)
                if (enemy is Knight) KeepAlive(enemy.health, survive, on);
        }

        protected static void KeepAlive(Health health, BoolVarStatMod survive, bool on)
        {
            if (health.deathProof.CurrentValue == on) return;
            if (on) health.deathProof.AddMod(survive);
            else health.deathProof.RemoveMod(survive.ID);
        }

        protected static string NameOf(int slot) => slot == 0 ? "host" : slot == Guest ? "guest" : "guest" + slot;
        protected static bool IsFree(Player wizard) => wizard.fsm != null && (wizard.fsm.currentStateName == "Idle" || wizard.fsm.currentStateName == "Run"); // it has none before its Start

        /// <summary>
        /// An enemy begins a state where the game lets it: in its own update, before the animators. A scenario runs after them. What it changes there reads,
        /// in its first frame, the time of the picture before it, and some states go by that: the ordinary attack was over at once (a super rogue,
        /// enemies-super-1 2026-12-28_04-37-49) or a knight's sounded with its first frame. For any state that asks AnimPlayed or GetAnimTime in its first update.
        /// It has begun when this returns.
        /// </summary>
        protected IEnumerator BeginAsInGame(Enemy enemy, string state)
        {
            enemy.fsm.QueueChangeState(state, true);
            yield return Within(1f, () => enemy == null || enemy.fsm == null || enemy.fsm.queuedState != state);
        }

        // Not "": the steps of this scenario try more than once and count the tries that met their moment themselves. How they say so if none did.
        protected virtual string OwnTries => "";

        /// <summary>
        /// Waits, but goes on when the time is up: one bad step must not hide the others. It says for what it waited, and the next check cannot pass (Moments).
        /// </summary>
        /// <param name="orNot">Why the check is right without it too. Then it is only noted.</param>
        /// <param name="what">Written by the compiler.</param>
        protected object Within(float sec, Func<bool> done, string orNot = "", [CallerArgumentExpression("done")] string what = "")
        {
            string name = InShort(what);
            var limit = LaneLink.HeldUp.Begin(Time.unscaledTime, sec); // not used up while a game stands still
            return Until(name, sec + HeldUp.MostSec + 1f, () =>
            {
                bool late = limit.Over(Time.unscaledTime);
                if (!late && !done()) return false;
                if (!late)
                {
                    if (orNot == "") Test.Moments.Came();
                    return true;
                }
                Plugin.Log.LogInfo($"[AUTOTEST] note gave-up after {sec:F0} s of waiting for {name}{(_order == "" ? "" : $" (at {_order})")}{(orNot == "" ? "" : ". Allowed: " + orNot)}");
                // A sweep gives its verdicts at the end, and all that was waited for in vain is counted against the first: the order tells which step it was.
                if (orNot == "" && OwnTries == "") Test.Moments.InVain(_order == "" ? name : $"{name} (at {_order})");
                return true;
            });
        }

        private static string InShort(string code)
        {
            string line = string.Join(" ", code.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
            if (line.StartsWith("() => ", StringComparison.Ordinal)) line = line.Substring(6);
            return line.Length > 160 ? line.Substring(0, 160) + "..." : line;
        }

        protected override string Whereabouts
        {
            get
            {
                string order = Test.IsHostRole ? _order : _obeyed, says = Test.IsHostRole && _order != "" ? GuestSays() : "";
                if (_where != "" && ReferenceEquals(order, _whereOrder) && ReferenceEquals(says, _whereSays)) return _where;
                _whereOrder = order;
                _whereSays = says;
                return _where = Test.IsHostRole ? $"order {order}, the guest says \"{says}\"" : $"obeys {order}";
            }
        }
    }

    // Does every arcana of the game come out, hit, and look the same on both screens? The list is the
    // game's own (Player.skillsDict), so a new or forgotten arcana cannot be missing. Each is cast
    //   normal      as found
    //   empowered   upgraded; as the signature where the arcana can be one
    //   ultimate    the signature with a full meter, only where the arcana can be one
    // with button presses through the usual input path, after its owner has put it on.
    //   spells-<element>                   co-op: both wizards at once, each with another arcana and an
    //                                      enemy of its own that cannot die
    //   spells-versus-<element>-<caster>   in the arena, at the other wizard
    // Every element has its part; the last one takes whatever is left over.
    //   spell-<id>-<caster>  came out in every form on both screens, each form took health, and the guest saw that health go. A form that took none is
    //                        cast once more, in co-op with the other wizard casting nothing, so that nothing of its can disturb it. Which arcana hurt
    //                        nobody by themselves, and why, says SpellSweepPlan
    //   nothing-hunted-on    as the targets were put back for the next cast, nothing that looks for somebody by itself was still there (SpellSweepPlan.Hunters). Without the fix, StillHunt
    //                        not asked in Rests: the last ring of homing missiles sets off right after it, in each of six runs of spells-fire
    //   nothing-searched-for what a step waits for is noted from the title screen on, so no search of the whole scene falls into the end of a cast. Without the fix: in
    //                        SpellSweepPlan.LookedForBy return none.
    //   nothing-went-along   as the wizards were put back for the next cast, nothing that an arcana had made went with one of them (WentAlong): the
    //                        step waits for those in SpellSweepPlan.FollowsItsWizard. Without the fix: an empty list there
    //   all-cast             the number of arcana in the list, none left out
    //   stuns-shown          versus: hits stopped the target, on both screens
    //   seeker-strikes       versus, lightning: the thunder seekers struck as often on both screens
    // The recordings of the run show the rest (tools/SyncCompare).
    [Scenario("spells-fire", (int)ElementType.Fire)]
    [Scenario("spells-water", (int)ElementType.Water)]
    [Scenario("spells-air", (int)ElementType.Air)]
    [Scenario("spells-lightning", (int)ElementType.Lightning)]
    [Scenario("spells-earth", (int)ElementType.Earth)]
    [Scenario("spells-chaos", (int)ElementType.Chaos)]
    [Scenario("spells-versus-fire-host", (int)ElementType.Fire)]
    [Scenario("spells-versus-fire-guest", (int)ElementType.Fire)]
    [Scenario("spells-versus-water-host", (int)ElementType.Water)]
    [Scenario("spells-versus-water-guest", (int)ElementType.Water)]
    [Scenario("spells-versus-air-host", (int)ElementType.Air)]
    [Scenario("spells-versus-air-guest", (int)ElementType.Air)]
    [Scenario("spells-versus-lightning-host", (int)ElementType.Lightning)]
    [Scenario("spells-versus-lightning-guest", (int)ElementType.Lightning)]
    [Scenario("spells-versus-earth-host", (int)ElementType.Earth)]
    [Scenario("spells-versus-earth-guest", (int)ElementType.Earth)]
    [Scenario("spells-versus-chaos-host", (int)ElementType.Chaos)]
    [Scenario("spells-versus-chaos-guest", (int)ElementType.Chaos)]
    internal sealed class SpellSweepProof : SweepSession, IAutoTestScenario
    {
        private enum Form { Normal, Empowered, Ultimate }

        private struct Cast
        {
            public string Id; // "" = this wizard casts nothing
            public Form Form;
        }

        // What became of one arcana of one wizard, over all its forms.
        private sealed class Result
        {
            public readonly List<string> Forms = new List<string>();
            public readonly List<string> Problems = new List<string>();
            public readonly Dictionary<string, int> Zeros = new Dictionary<string, int>(); // form -> how often it hit nothing, though it has to
            public int Damage;
        }

        private const string RoomScene = "IceBossLevel"; // a wide, empty room, always the same
        private const string Target = "Knight";
        private const string Basic = "WindSlashBasic", Dash = "Dash";
        private const int BasicSlot = 0, DashSlot = 1, ArcanaSlot = 2;
        private const float ArmLimitSec = 15f;     // the chaos weapons of the last step stay for 10 s
        private const float PlaceLimitSec = 1.5f;
        private const float CalmSec = 0.25f;       // no blow has moved the targets, and no ice, fire or poison was on them, for so long
        private const float NearEnough = 0.7f;
        private const float CastLimitSec = 5f;      // longer than anything needs to its first hit
        private const float ShortSec = 0.6f;        // for the end of a projectile's flight
        private const float ComboSec = 1.3f;        // one whole combo of a basic arcana
        private const float HoldSec = 0.6f;
        private const float TapSec = 0.1f;
        private const float GapSec = 0.15f;
        private const float RetrySec = 0.5f;
        private const int Presses = 3;              // for arcana with charges or a second press
        private const float ApproachAfterSec = 1f;
        private const float ApproachTo = 1.2f;
        private const float StepOnto = 0.4f;        // the place where a dash began
        private const float RoomApart = 5f;         // from the middle of the room to each pair

        private static readonly int[] _damage = new int[2]; // host: by the arcana now being cast, per caster
        private static SpellSweepProof? _running;

        private readonly ElementType _element;
        private readonly int _onlyCaster; // versus; -1 = both
        private readonly Dictionary<string, Result> _results = new Dictionary<string, Result>();
        private int _expected, _hostStuns, _guestStuns;

        // Host
        private readonly Enemy?[] _enemies = new Enemy?[2];
        private readonly HarmlessEnemy.Ways[] _ways = new HarmlessEnemy.Ways[2]; // of the enemies
        private readonly WentAlong _along = new WentAlong();
        private readonly bool[] _unhurt = new bool[2];  // nothing burned the target as the step began
        private readonly Vector2[] _middle = new Vector2[2]; // between caster and target
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("SpellSweep", true, 0);

        // Both copies: the present step.
        private readonly Cast[] _casts = new Cast[2];
        private readonly int[] _targetIds = new int[2];
        private readonly bool[] _entered = new bool[2], _hurtShown = new bool[2];
        private readonly Vector2[] _beganAt = new Vector2[2]; // where each stood as its cast began
        private readonly int[] _mostHealth = new int[2];
        private readonly Player?[] _watched = new Player?[2];
        private byte _placings; // so often the host has placed the guest's wizard
        private static int _strikes; // of ordinary thunder seekers, on this screen
        private int _guestStrikes;
        private bool _go, _rest, _dressed, _stunned;
        private float _goAt;
        private BossRoomEventHandler? _room;

        // The finger of this copy's wizard.
        private string? _held;
        private float _releaseAt, _pressAt;
        private int _presses;
        private bool _basicAfterwards;

        public SpellSweepProof(IScenarioHost test, int element) : base(test, test.ScenarioName.StartsWith("spells-versus"))
        {
            _element = (ElementType)element;
            _onlyCaster = !Versus ? -1 : test.ScenarioName.EndsWith("-host") ? 0 : Guest;
            _running = this;
            GuestClaims.BelieveAll = true; // the guest gives itself upgraded arcana
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(Health), "TakeDamage"),
                    prefix: new HarmonyMethod(typeof(SpellSweepProof), nameof(BeforeHit)) { priority = Priority.First },
                    postfix: new HarmonyMethod(typeof(SpellSweepProof), nameof(AfterHit)));
            _strikes = 0;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderSeeker), "HandleCollision"),
                postfix: new HarmonyMethod(typeof(SpellSweepProof), nameof(SeekerStrikes)));
            InputCapture.SetScriptedProvider(Poll);
        }

        private static void SeekerStrikes(ThunderSeeker __instance, Entity __0, bool __runOriginal)
        {
            if (__runOriginal && __0 != null && !__instance.isEnemy && !__instance.isEmpowered) _strikes++;
        }

        // -- The list ----------------------------------------------------------------------------

        internal static bool IsOffered(string id) =>
            LootManager.chaosSkillList.Contains(id) || LootManager.skillTierDict.Values.Any(tier => tier.Contains(id));

        private bool IsMine(Player.SkillState skill) => _element == ElementType.Chaos
            ? !new[] { ElementType.Fire, ElementType.Water, ElementType.Air, ElementType.Lightning, ElementType.Earth }.Contains(skill.element)
            : skill.element == _element;

        private List<Cast> CastList()
        {
            var list = new List<Cast>();
            foreach (var skill in Own.skillsDict.Values.Where(IsMine).OrderBy(s => s.skillID, StringComparer.Ordinal))
            {
                if (!IsOffered(skill.skillID))
                {
                    Test.Note("not-castable", $"{skill.skillID}: the game never offers it to a player");
                    continue;
                }
                _expected++;
                list.Add(new Cast { Id = skill.skillID, Form = Form.Normal });
                if (HasEmpowered(skill)) list.Add(new Cast { Id = skill.skillID, Form = Form.Empowered });
                if (skill.hasSignatureVariant) list.Add(new Cast { Id = skill.skillID, Form = Form.Ultimate });
            }
            return list;
        }

        // Chaos arcana are never found weaker; for those the form is only another one as the signature.
        private static bool HasEmpowered(Player.SkillState skill) => skill.hasSignatureVariant || !PlayerConfigSync.IsAlwaysStrong(skill);

        // The game's data has a number for each part of an arcana.
        private static bool DealsDamage(Player.SkillState skill) =>
            skill.skillData.statDict.TryGetValue(StatData.damageStr, out object numbers)
            && numbers is List<int> parts && parts.Any(n => n > 0);

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            FindPlaces();

            var list = CastList();
            if (Test.OnlySome)
            {
                foreach (var forms in list.GroupBy(cast => cast.Id).Select(same => same.ToArray()))
                    foreach (int slot in Versus ? new[] { _onlyCaster } : new[] { 0, Guest })
                        yield return Only(NameOfStep(forms[0].Id, slot), () => Alone(forms, slot));
                yield break;
            }
            // The guest begins in the middle of the list, so that the two never cast the same.
            int half = list.FindIndex(list.Count / 2, cast => cast.Form == Form.Normal);
            for (int i = 0; i < list.Count; i++)
            {
                var casts = new[] { list[i], list[(i + half) % list.Count] };
                if (Versus)
                {
                    casts[_onlyCaster] = list[i];
                    casts[1 - _onlyCaster] = new Cast { Id = "" };
                }
                yield return Step(casts);
                foreach (var again in Missed(casts)) yield return Step(again);
            }
            TellResults();
        }

        private void TellResults()
        {
            foreach (var pair in _results)
            {
                pair.Value.Problems.AddRange(pair.Value.Zeros.Where(zero => zero.Value > 1).Select(zero => $"{zero.Key}: hit nothing, {zero.Value} times"));
                string name = "spell-" + pair.Key, detail = string.Join(", ", pair.Value.Forms.ToArray());
                if (pair.Value.Problems.Count == 0) Test.Pass(name, detail);
                else Test.Fail(name, $"{string.Join("; ", pair.Value.Problems.ToArray())} ({detail})");
            }
        }

        // Some arcana by name, "spell-UseWindSlam-guest": all its forms, and the other wizard casts nothing. In the sweep in co-op both cast at once.
        public override Func<IEnumerable<string>> StepNames => () => Own.skillsDict.Values.Where(skill => IsMine(skill) && IsOffered(skill.skillID))
            .SelectMany(skill => (Versus ? new[] { _onlyCaster } : new[] { 0, Guest }).Select(slot => NameOfStep(skill.skillID, slot)));

        private static string NameOfStep(string id, int slot) => $"spell-{id}-{NameOf(slot)}";

        private IEnumerator Alone(Cast[] forms, int slot)
        {
            _results.Clear();
            foreach (var form in forms)
            {
                var casts = new Cast[2];
                casts[slot] = form;
                casts[1 - slot] = new Cast { Id = "" };
                yield return Step(casts);
                foreach (var again in Missed(casts)) yield return Step(again);
            }
            TellResults();
        }

        // The casts of this step that hit nothing though they have to, each by itself.
        private List<Cast[]> Missed(Cast[] casts) => Enumerable.Range(0, 2).Where(slot => casts[slot].Id != "" && _damage[slot] == 0 && MustHurt(casts[slot]))
            .Select(slot => Enumerable.Range(0, 2).Select(s => s == slot ? casts[s] : new Cast { Id = "" }).ToArray()).ToList();

        private IEnumerator Step(Cast[] casts)
        {
            if (!Versus) yield return KeepTargets(casts);
            string[] what = Describe(casts);
            Order("arm", what);
            // What is taken off here can strike once more: an upgraded Berserk bursts, and its target burned as it was put back (spells-fire 2027-01-01_16-26-20, 19.8 s).
            yield return Within(ArmLimitSec, () =>
            {
                FillMeters(casts);
                bool free = NoTargetIsHeld();
                return _dressed && GuestSays() == "ready" && free;
            });
            bool dressed = _dressed, guestDressed = GuestSays() == "ready";
            // The knights went after their wizards and pushed them on, up to four units. If the guest's picture was not right within a moment, it never was, and the
            // casts began wherever the wizards were by then (spells-earth 2026-12-29_00-43-43, 202.5 s; spells-water 00-44-04, 178.2 and 198.7 s).
            for (int tried = 0; tried < 2; tried++)
            {
                _along.Look(Enumerable.Range(0, 2).Select(slot => Wizard(slot)).ToArray(), Enumerable.Range(0, 2).Select(slot => PlaceOf(casts, slot)).ToArray());
                LookForHunters(string.Join(" ", what));
                PutInPlace(casts);
                HoldKnights(true);
                yield return Within(PlaceLimitSec, () => { FillMeters(casts); FetchStrays(casts); return GuestStandsRight(casts, 0) && GuestStandsRight(casts, Guest); },
                    orNot: "they are put there once more, and then it is a problem of the arcana below");
                _along.Judge(string.Join(" ", what));
                if (GuestStandsRight(casts, 0) && GuestStandsRight(casts, Guest)) break;
            }
            var placed = new[] { GuestStandsRight(casts, 0), GuestStandsRight(casts, Guest) };
            HoldKnights(false);
            var wrong = new[] { WrongWithTarget(casts, 0), WrongWithTarget(casts, Guest) };
            for (int slot = 0; slot < 2; slot++)
            {
                _damage[slot] = 0;
                _unhurt[slot] = !Suffers(TargetOf(slot));
                // A knight's blow breaks the seekers before they reach it, or not, by when it began. So here it does not strike.
                if (!Versus && !(casts[slot].Id != "" && Skill(slot, casts[slot]) is Player.UseSeekers)) HarmlessEnemy.Restore(_enemies[slot]!, _ways[slot]);
            }

            // The word of the new place and this order go different ways. In versus-lightning-guest 2026-12-27_23-35-45 (18.7 s) the guest's wizard
            // was put back to its place in the middle of its dash, on its own screen only.
            Order("go", what.Concat(new[] { Say.Placed[Guest].ToString() }).ToArray());
            float start = Time.unscaledTime, least = LeastSec(casts);
            yield return Within(CastLimitSec, () =>
            {
                EmptyMeters(casts);
                float spent = Time.unscaledTime - start;
                HoldAtBait(casts);
                if (spent > ApproachAfterSec) FetchTargets(casts);
                if (spent < least || !IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return false;
                return Enumerable.Range(0, 2).All(slot => casts[slot].Id == "" || CameOut(casts, slot) == "");
            }, orNot: "each thing that did not come is a problem of its arcana below, and a form that hit nothing is cast again");

            for (int slot = 0; slot < 2; slot++)
            {
                if (casts[slot].Id == "") continue;
                string key = $"{casts[slot].Id}-{NameOf(slot)}";
                if (!_results.TryGetValue(key, out var result)) _results[key] = result = new Result();
                string form = NameOf(casts[slot].Form);
                string why = _damage[slot] > 0 ? "" : SpellSweepPlan.WhyNoDamage(casts[slot].Id, form, Versus);
                result.Forms.Add($"{form} {_damage[slot]}{(why == "" ? "" : $" ({why})")}");
                if (_damage[slot] == 0 && why == "")
                {
                    result.Zeros.TryGetValue(form, out int zeros);
                    result.Zeros[form] = zeros + 1;
                }
                result.Damage += _damage[slot];
                if (!dressed || !guestDressed) result.Problems.Add($"{form}: not ready on the {(dressed ? "guest" : "host")}'s screen");
                if (!placed[slot]) result.Problems.Add($"{form}: not tested, on the guest's screen it or its target stands elsewhere");
                if (wrong[slot] != "") result.Problems.Add($"{form}: not tested, its target {wrong[slot]}");
                if (!_entered[slot]) result.Problems.Add($"{form}: did not come out on the host's screen");
                if (!GuestSaw(slot, 0)) result.Problems.Add($"{form}: did not come out on the guest's screen");
                if (_damage[slot] > 0 && !GuestSaw(slot, 1)) result.Problems.Add($"{form}: the guest does not show the damage");
                var skill = Skill(slot, casts[slot]);
                bool last = casts[slot].Form == (skill.hasSignatureVariant ? Form.Ultimate : HasEmpowered(skill) ? Form.Empowered : Form.Normal);
                if (last && result.Damage == 0 && MustHurt(skill)) result.Problems.Add("no damage in any form");
            }
            if (Versus && _stunned) _hostStuns++;
            if (Versus && GuestSays().EndsWith("1", StringComparison.Ordinal)) _guestStuns++;

            // The next step takes the arcana away and fills the meter. With a button still down that would be
            // one more cast on the screen that hears of the release later.
            // An enemy that strikes as it is put beside its wizard strikes on the guest's screen while it slides there.
            if (!Versus) foreach (var enemy in _enemies) if (enemy != null) HarmlessEnemy.Make(enemy);
            Order("rest", what);
            _stirredAt = Time.unscaledTime;
            yield return Within(SpellSweepPlan.RestSec(casts.Select(cast => cast.Id).ToArray()), () =>
            {
                EmptyMeters(casts);
                bool calm = TargetsAreCalm();
                return _rest && Rests() && GuestRests() && calm;
            }, orNot: "the cast is judged by now, and the next one waits until both are ready");
            if (StillHunt().Length > 0) yield return Within(SpellSweepPlan.LongestFollowerSec, () =>
            {
                EmptyMeters(casts);
                bool calm = TargetsAreCalm();
                return _rest && Rests() && GuestRests() && calm;
            }, orNot: "what hunts on is named below, and by nothing-hunted-on");
            string left = string.Join(", ", StillFollow().Concat(StillHunt()).ToArray());
            if (left != "") Test.Note("not-over", $"{left} still there after {SpellSweepPlan.RestSec(casts.Select(cast => cast.Id).ToArray()):F0} s ({string.Join(" ", what)})");
        }

        // A knight that is still held or struck must not be put elsewhere: what holds it pulls it back, and strikes that
        // follow it (UseLightningSword) come down at the old place on one screen and at the new one on the other.
        private bool IsStruck(int slot) => !Versus && _enemies[slot] != null && _enemies[slot]!.fsm.currentStateName == "Hurt";

        // Its ice breaks and its fire goes out where it stands, a moment later on the other screen (the calm is longer than that moment). After a Frost Surf a knight
        // was still frozen as it was put back (spells-water 2027-01-01_16-32-06, 41.9 s).
        private bool IsHeld(int slot)
        {
            Entity? on = Versus ? Wizard(1 - slot) : _enemies[slot];
            return on != null && (Suffers(on) || on.fsm.currentStateName == "Frozen" || SceneThings.All<PoisonEffect>().Any(cloud => cloud.entity == on));
        }

        private float _stirredAt, _heldAt;

        private bool TargetsAreCalm()
        {
            for (int slot = 0; slot < 2; slot++) if (IsStruck(slot)) _stirredAt = Time.unscaledTime;
            return NoTargetIsHeld() && Time.unscaledTime - _stirredAt >= CalmSec;
        }

        // Blows alone end at no place: a ward or a shark that strikes on for ten seconds is not waited for here.
        private bool NoTargetIsHeld()
        {
            for (int slot = 0; slot < 2; slot++) if (IsHeld(slot)) _heldAt = Time.unscaledTime;
            return Time.unscaledTime - _heldAt >= CalmSec;
        }

        // The vine takes hold of the game's enemies only. In the original game too it never touches the other player.
        private const string EnemiesOnly = "VinePullDash";

        private bool MustHurt(Player.SkillState skill) => DealsDamage(skill) && !(Versus && skill.skillID == EnemiesOnly);
        private bool MustHurt(Cast cast) => SpellSweepPlan.WhyNoDamage(cast.Id, NameOf(cast.Form), Versus) == "";
        private static string NameOf(Form form) => form.ToString().ToLowerInvariant();

        private const string Resting = "rests ";

        private bool GuestRests()
        {
            string says = GuestSays();
            if (!says.StartsWith(Resting, StringComparison.Ordinal)) return false;
            _guestStrikes = int.Parse(says.Substring(Resting.Length));
            return true;
        }

        // On this screen: the button is up, nobody casts, and nothing that these arcana made goes with its wizard any more.
        private bool Rests() => _held == null && IsFree(Wizard(0)) && IsFree(Wizard(Guest)) && StillFollow().Length == 0 && StillHunt().Length == 0;

        // Put back before such a thing is over, a wizard takes it along, and it ends at the old place on one screen and at the new one on the other.
        private string[] StillFollow()
        {
            // Two of them have no Awake to be noted by, and a search in every frame is dear.
            if (Time.unscaledTime - _lookedAt < 0.1f) return _still;
            _lookedAt = Time.unscaledTime;
            return _still = _casts.SelectMany(cast => SpellSweepPlan.FollowsItsWizard(cast.Id ?? "")).Distinct().Where(name => SceneThings.All(ThingOf(name)).Length > 0).ToArray();
        }

        // The same with what hunts a target by itself. Asked only when everything else is at rest: what the sweep then still waits is the price of it (note waited-for).
        private string[] StillHunt()
        {
            float since = Time.unscaledTime - _huntedAt;
            if (since < 0.1f) return _hunts;
            if (since < 0.3f) foreach (string kind in _hunts) _waited[kind] = (_waited.TryGetValue(kind, out float before) ? before : 0f) + since;
            _huntedAt = Time.unscaledTime;
            return _hunts = HuntersNow();
        }

        private static string[] HuntersNow() => SpellSweepPlan.Hunters.Where(name => SceneThings.All(ThingOf(name)).Any(one => one.gameObject.activeInHierarchy)).ToArray();

        // Just before the targets are put back.
        private void LookForHunters(string step)
        {
            _targetsPut++;
            var there = HuntersNow();
            if (there.Length > 0) _huntedOn.Add($"{string.Join(", ", there)} before {step}");
        }

        private float _huntedAt = -1f;
        private string[] _hunts = new string[0];
        private readonly Dictionary<string, float> _waited = new Dictionary<string, float>();
        private readonly List<string> _huntedOn = new List<string>();
        private int _targetsPut;

        private float _lookedAt = -1f;
        private string[] _still = new string[0];

        private static readonly Dictionary<string, Type> _thingOf = new Dictionary<string, Type>();

        private static Type ThingOf(string name)
        {
            if (!_thingOf.TryGetValue(name, out var type))
                _thingOf[name] = type = typeof(GameController).Assembly.GetType(name) ?? throw new ArgumentException("SpellSweepPlan: the game has no " + name);
            return type;
        }

        // It burns, is poisoned or the like.
        private static bool Suffers(Entity? target) => target != null && target.dotManager.ActiveDotCount > 0;

        // "" = nothing is missing any more.
        private string CameOut(Cast[] casts, int slot)
        {
            if (!_entered[slot] || !GuestSaw(slot, 0)) return "state";
            if (_damage[slot] > 0) return GuestSaw(slot, 1) ? "" : "guest's damage";
            return MustHurt(casts[slot]) || SpellSweepPlan.ByChance(casts[slot].Id, NameOf(casts[slot].Form)) ? "damage" : "";
        }

        // The guest's answer: for each wizard "came out" and "damage shown", then "stunned".
        private bool GuestSaw(int slot, int what)
        {
            string says = GuestSays();
            return says.Length == 5 && says[2 * slot + what] == '1';
        }

        private static float LeastSec(Cast[] casts)
        {
            float least = 0f;
            for (int slot = 0; slot < 2; slot++)
            {
                if (casts[slot].Id == "") continue;
                var skill = Skill(slot, casts[slot]);
                least = Mathf.Max(least, skill.isBuffSkill ? 2f * ComboSec : skill.isBasic || skill.isChargeSkill ? ComboSec + ShortSec : ShortSec);
            }
            return least;
        }

        private string[] Describe(Cast[] casts) => Enumerable.Range(0, 2).SelectMany(slot => new[]
        {
            casts[slot].Id, ((int)casts[slot].Form).ToString(),
            Versus ? "0" : _enemies[slot]!.GetComponent<EnemyNetId>().Id.ToString(),
        }).ToArray();

        // The meter belongs to the host. Hits fill it, and it must not be full in the other forms.
        private static void FillMeters(Cast[] casts)
        {
            EmptyMeters(casts);
            for (int slot = 0; slot < 2; slot++)
                if (casts[slot].Form == Form.Ultimate) Wizard(slot).OverdriveProgress = 100f;
        }

        private static void EmptyMeters(Cast[] casts)
        {
            for (int slot = 0; slot < 2; slot++)
                if (casts[slot].Form != Form.Ultimate) Wizard(slot).OverdriveProgress = 0f;
        }

        // The eraser holds its enemy, shrunk and helpless, until that dies. So for this one the knights can die, and both are
        // replaced: the ultimate reaches the other one too.
        private const string Eraser = "UseChaosEraser";
        private const string Targets = "targets";
        private bool _erased;

        private IEnumerator KeepTargets(Cast[] casts)
        {
            if (_erased)
                foreach (var enemy in _enemies)
                    if (enemy != null && enemy.fsm.currentStateName != "Dead")
                    {
                        enemy.health.TakeDamage(new AttackInfo { skillID = "SpellSweepTest", damage = 99999 });
                        yield return Within(2f, () => enemy == null || enemy.fsm.currentStateName == "Dead");
                    }
            _erased = casts.Any(cast => cast.Id == Eraser);
            Order(Targets, _erased ? "erased" : "stay"); // before they appear: the guest's copies are the same from the start
            for (int slot = 0; slot < 2; slot++)
            {
                if (_enemies[slot] != null && _enemies[slot]!.fsm.currentStateName != "Dead") continue;
                var enemy = _enemies[slot] = Enemy.Spawn(Target, _middle[slot] + Vector2.right, Level.levelContainer, false, true, false, true, false);
                if (!_erased) enemy.health.deathProof.AddMod(_survive);
                yield return Wait(0.5f); // Enemy.Start sets the health
                _ways[slot] = HarmlessEnemy.Make(enemy); // like the others until the step begins: it is put beside its wizard now
                yield return Until("enemy-has-a-number", 5f, () => enemy.GetComponent<EnemyNetId>() != null);
            }
            if (_erased) foreach (var enemy in _enemies) KeepAlive(enemy!.health, _survive, false);
        }

        private void FindPlaces()
        {
            if (Versus)
            {
                var arena = PvpMatchEnd.Controller!;
                _middle[0] = _middle[1] = OpenPlace(0.5f * (VersusPlaces.Of(arena, 0) + VersusPlaces.Of(arena, Guest)));
                foreach (int slot in Party()) Wizard(slot).health.deathProof.AddMod(_survive);
                return;
            }
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            _middle[0] = OpenPlace(middle + RoomApart * Vector2.left);
            _middle[1] = OpenPlace(middle + RoomApart * Vector2.right);
        }

        // The nearest spot with the most room around it: no wall, pit or obstacle.
        internal static Vector2 OpenPlace(Vector2 near)
        {
            for (float room = 3f; room >= 1.5f; room -= 0.5f)
                for (float away = 0f; away <= 4f; away += 0.5f)
                    for (int angle = 0; angle < 360; angle += 30)
                    {
                        Vector2 at = near + (Vector2)(Quaternion.Euler(0f, 0f, angle) * Vector3.right * away);
                        if (Globals.CheckCircle(at, room, ChaosCollisions.layerAll)) return at;
                    }
            return near;
        }

        // Where they strike.
        private static float Apart(Player.SkillState skill) => SpellSweepPlan.LandsAt(skill.skillID) is float away ? away : skill.skillID == "UseWaterSlam" ? 6f
            : skill.skillID == "UseAquaCooling" ? 1.2f : skill.isDash ? 1.2f : skill.isMeleeSkill || skill.isBasic ? 1.5f : 2.5f;

        private static float Apart(Cast[] casts, int slot) => casts[slot].Id == "" ? 2.5f : Apart(Skill(slot, casts[slot]));

        // Where the wizard of this slot begins the step.
        private Vector2 PlaceOf(Cast[] casts, int slot)
        {
            bool casting = casts[slot].Id != "" || !Versus; // in co-op each has its own place, also one that casts nothing
            int caster = casting ? slot : 1 - slot;
            return _middle[caster] + (casting ? -0.5f : 0.5f) * Apart(casts, caster) * Vector2.right;
        }

        private void PutInPlace(Cast[] casts)
        {
            for (int slot = 0; slot < 2; slot++)
            {
                Vector2 at = PlaceOf(casts, slot);
                at = HostPlaces.Put(Wizard(slot), at); // counted: else a friend's copy slid the 5 units, and the cast began in between (spells-lightning 2026-12-28_09-32-50, 285.3 s)
                Wizard(slot).lastCheckpoint = at;
                Say.PlacedAt[slot] = at;
                Say.Placed[slot]++;
                Heal(Wizard(slot));
                if (Versus) continue;
                var enemy = _enemies[slot]!;
                PutAt(enemy, at + Apart(casts, slot) * Vector2.right);
                Heal(enemy);
            }
        }

        // Until the cast is ordered. The guest's copies go by the host's places.
        private void HoldKnights(bool still)
        {
            for (int slot = 0; !still && slot < 2; slot++)
                if (_stood[slot] is KeyValuePair<Rigidbody2D, RigidbodyConstraints2D> was)
                {
                    if (was.Key != null) was.Key.constraints = was.Value;
                    _stood[slot] = null;
                }
            for (int slot = 0; still && !Versus && slot < 2; slot++)
            {
                if (_enemies[slot] == null || _stood[slot] != null) continue;
                var body = _enemies[slot]!.GetComponent<Rigidbody2D>();
                _stood[slot] = new KeyValuePair<Rigidbody2D, RigidbodyConstraints2D>(body, body.constraints);
                body.constraints = RigidbodyConstraints2D.FreezeAll;
            }
        }

        private readonly KeyValuePair<Rigidbody2D, RigidbodyConstraints2D>?[] _stood = new KeyValuePair<Rigidbody2D, RigidbodyConstraints2D>?[2]; // what the game had

        private static void PutAt(Enemy enemy, Vector2 at)
        {
            var body = enemy.GetComponent<Rigidbody2D>();
            body.position = at;
            body.velocity = Vector2.zero;
            if (EnemyStateSync.IdOf(enemy.fsm) is EnemyNetId known) Diagnostics.SyncRecorder.EnemyPut(known.Id);
            enemy.transform.position = new Vector3(at.x, at.y, enemy.transform.position.z);
        }

        // UseMindControlCloud charms the knight that it hits for five minutes: it leaves its wizard and fights the other knight. In
        // spells-air 2026-12-27_21-52-33 four arcana cast in that time hurt nobody, and others hit by luck. Every copy ends it after the
        // step, as the game does when the arrow charms another one.
        internal static bool EndsCharm()
        {
            bool any = false;
            foreach (var enemy in EnemyStateSync.SnapshotIds().Values)
                if (enemy is Knight && enemy.dotManager.HasDot(MindControlCloudDotEffect.mindControlStr))
                {
                    enemy.dotManager.RemoveDot(MindControlCloudDotEffect.mindControlStr); // it is gone within half a second
                    any = true;
                }
            return any;
        }

        private float AwayFromPlace(Cast[] casts, int slot) => Vector2.Distance(_enemies[slot]!.transform.position, PlaceOf(casts, slot));

        // It may come closer to its wizard, but not go away before the cast begins.
        private void FetchStrays(Cast[] casts)
        {
            for (int slot = 0; !Versus && slot < 2; slot++)
            {
                if (_enemies[slot] == null) continue;
                float apart = Apart(casts, slot);
                if (AwayFromPlace(casts, slot) > apart + 0.3f) PutAt(_enemies[slot]!, PlaceOf(casts, slot) + apart * Vector2.right);
            }
        }

        // Host, as the cast is ordered: "" = its target is there and can be hurt.
        private string WrongWithTarget(Cast[] casts, int slot)
        {
            if (Versus) return "";
            var enemy = _enemies[slot];
            if (enemy == null || enemy.fsm.currentStateName == "Dead") return "is dead";
            if (enemy.targetGroup != GameController.allies) return "does not fight the wizards";
            if (enemy.health.invulnerable) return "cannot be hurt";
            float away = AwayFromPlace(casts, slot);
            return away > Apart(casts, slot) + NearEnough ? $"is {away:F1} units away" : "";
        }

        // The knight would walk to its wizard, away from the bait, before the shark bites, or out from under a jump before it lands.
        private void HoldAtBait(Cast[] casts)
        {
            for (int slot = 0; !Versus && slot < 2; slot++)
                if (SpellSweepPlan.LandsAt(casts[slot].Id) != null && _damage[slot] == 0 && _enemies[slot] != null)
                    PutAt(_enemies[slot]!, PlaceOf(casts, slot) + Apart(Skill(slot, casts[slot])) * Vector2.right);
        }

        // A knight that a wizard has dashed past may lose interest and stand still. A trap that the dash left behind
        // lies where the wizard is, so the knight comes there.
        private void FetchTargets(Cast[] casts)
        {
            for (int slot = 0; !Versus && slot < 2; slot++)
                if (casts[slot].Id != "" && SpellSweepPlan.LandsAt(casts[slot].Id) == null && _damage[slot] == 0 && _enemies[slot] != null && _enemies[slot]!.fsm.currentStateName == "Idle" && DealsDamage(Skill(slot, casts[slot])))
                    PutAt(_enemies[slot]!, Wizard(slot).transform.position);
        }

        private static void Heal(Entity who) => who.health.CurrentHealthValue = (int)who.health.healthStat.ModifiedValue;

        private bool GuestStandsRight(Cast[] casts, int slot) => EveryGuest(g => g.World.Wizards.TryGetValue(slot, out var body)
            && Vector2.Distance(new Vector2(body.X, body.Y), PlaceOf(casts, slot)) < NearEnough
            && (Versus || KnightStandsRight(g.World, slot)));

        // An arcana that is aimed at the knight's old place flies there. It may walk meanwhile, so this asks where it is now.
        private bool KnightStandsRight(WorldView guest, int slot) =>
            guest.Enemies.TryGetValue(_enemies[slot]!.GetComponent<EnemyNetId>().Id, out var body)
            && Vector2.Distance(new Vector2(body.X, body.Y), _enemies[slot]!.transform.position) < NearEnough;

        private static void BeforeHit(Health __instance, out int __state) => __state = __instance.CurrentHealthValue;

        private static void AfterHit(Health __instance, AttackInfo givenAttackInfo, Entity attackEntity, int __state)
        {
            var test = _running;
            int lost = __state - __instance.CurrentHealthValue;
            if (test == null || !test._go || lost <= 0) return;
            // The knights strike each other when an arcana has pushed them together.
            if ((attackEntity != null ? attackEntity : givenAttackInfo.entity) is Enemy striker && !WizardHelpers.IsOne(striker)) return;
            for (int slot = 0; slot < 2; slot++)
                if (test._casts[slot].Id != "" && test.TargetOf(slot) == __instance.entityScript && Belongs(givenAttackInfo, test._casts[slot].Id, test._unhurt[slot]))
                    _damage[slot] += lost;
        }

        // Parts of an arcana can have a name of their own. What an earlier one left behind has its own
        // name, or it is a burning, poison or shock. Some do nothing but burn (FireDash).
        private static bool Belongs(AttackInfo hit, string id, bool unhurt)
        {
            string name = hit.skillID ?? "";
            return name == id || ((unhurt || !hit.isStatusEffect) && !name.StartsWith("WindSlash") && !Wizard(0).skillsDict.ContainsKey(name));
        }

        // -- Both copies -------------------------------------------------------------------------

        private static Player.SkillState Skill(int slot, Cast cast) => Wizard(slot).skillsDict[cast.Id];

        private Entity? TargetOf(int slot) => Versus ? Wizard(1 - slot)
            : EnemyStateSync.SnapshotIds().Where(pair => pair.Key == _targetIds[slot]).Select(pair => pair.Value).FirstOrDefault();

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (!Versus && _room == null && SceneManager.GetActiveScene().name == RoomScene)
                _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) { _go = false; return; }
            for (int slot = 0; slot < 2; slot++) Watch(slot);
            // The knights hit back. They may, but a stunned wizard casts nothing.
            if (!Versus) for (int slot = 0; slot < 2; slot++) Wizard(slot).health.invulnerable = true;
            if (order[1] == Targets) _erased = order[2] == "erased";
            if (!Test.IsHostRole)
            {
                if (Versus) foreach (int slot in Party()) KeepAlive(Wizard(slot).health, _survive, true);
                else KeepKnightsAlive(_survive, !_erased);
            }
            if (order[1] == Targets) return;
            _rest = order[1] == "rest";
            if (!Versus && order[1] != "go") EndsCharm();
            if (isNew && !_rest)
            {
                _go = order[1] == "go";
                if (_go) _placings = byte.Parse(order[8]);
                _goAt = _pressAt = now;
                _presses = 0;
                _basicAfterwards = _stunned = false;
                if (!_go)
                {
                    _dressed = false;
                    TakeTrapsAway();
                }
                for (int slot = 0; slot < 2; slot++)
                {
                    _casts[slot] = new Cast { Id = order[2 + 3 * slot], Form = (Form)int.Parse(order[3 + 3 * slot]) };
                    _targetIds[slot] = int.Parse(order[4 + 3 * slot]);
                    _entered[slot] = _hurtShown[slot] = false;
                    _mostHealth[slot] = 0;
                }
                // With the knights still standing the order "targets" is replaced in the same frame, and no guest reads it.
                _erased = _casts.Any(cast => cast.Id == Eraser);
            }
            if (_rest)
            {
                if (Rests()) Answer(order, Resting + _strikes);
            }
            else if (!_go) Arm(order);
            else Look(order);
        }

        // A flame trap that nobody stepped on lies there into the next step. The host puts the knights elsewhere then, and a guest's copies
        // slide there, through the trap: it went off on the guest only (spells-fire 2026-12-27_17-07-09, 133.3 s, and two runs before).
        private static void TakeTrapsAway()
        {
            foreach (var trap in SceneThings.All<FlameTrap>()) UnityEngine.Object.Destroy(trap.gameObject);
        }

        private void Arm(string[] order)
        {
            if (_dressed || !IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return;
            int own = InputCapture.LocalSlot;
            var cast = _casts[own];
            if (cast.Id != "" && !Wears(own))
            {
                PlayerConfigSync.GiveArcana(Own, Loadout(own), new RunArcana { Id = "" });
                PlayerConfigSync.Hurry();
            }
            bool ready = Versus || !EndsCharm();
            for (int slot = 0; slot < 2; slot++)
            {
                bool ultimate = _casts[slot].Form == Form.Ultimate;
                // Left over on this screen when the last ultimate did not come out here.
                if (!ultimate && Wizard(slot).overdriveReady) Wizard(slot).ForceOverdriveExpire();
                ready &= Wears(slot) && Wizard(slot).overdriveReady == ultimate && !EndsBuffs(Wizard(slot)) && !HasOrbitals(Wizard(slot));
            }
            if (!ready) return;
            for (int slot = 0; slot < 2; slot++) Wizard(slot).cooldownManager.ResetCooldowns();
            _dressed = true;
            Answer(order, "ready");
        }

        private static readonly AccessTools.FieldRef<Player.UseVortexOrbital, bool> OrbitalsReady =
            AccessTools.FieldRefAccess<Player.UseVortexOrbital, bool>("skillReady");

        // While they circle, the game refuses this arcana whatever its cooldown says.
        internal static bool HasOrbitals(Player wizard)
        {
            foreach (var arcana in wizard.skillsDict.Values)
                if (arcana is Player.UseVortexOrbital orbitals && !OrbitalsReady(orbitals)) return true;
            return false;
        }

        private static readonly System.Reflection.MethodInfo ShiftIsOpen = AccessTools.PropertyGetter(typeof(Player.UseVoidShift), "DetonateAvailable");

        /// <summary>
        /// Such an arcana begins its cooldown only when what it made is gone. If the screens set all cooldowns back in between, each a moment apart, it cools down on one of them
        /// only (moments-versus 2026-12-29_03-12-04: the host's axe ended 12 ms after that, the guests' 6 ms before). True until nothing of the kind is left; axes end now.
        /// </summary>
        internal static bool CooldownIsToCome(Player wizard)
        {
            bool comes = HasOrbitals(wizard);
            foreach (var arcana in wizard.skillsDict.Values)
            {
                // Only of the one that has any: this runs in every frame, and an empty list for each arcana of the game was 40 KB of garbage in each.
                if (arcana is Player.UseWhirlingAxe)
                    foreach (var axe in OldAxes.Of(arcana))
                    {
                        axe.Reset();
                        comes = true;
                    }
                comes |= arcana is Player.UseSeekers seekers && seekers.SeekersActive || arcana is Player.UseVoidShift shift && (bool)ShiftIsOpen.Invoke(shift, null);
            }
            return comes;
        }

        // Their buff turns the weapons with the wizard. Without it each screen would keep them as they stood when it ended
        // there, and they would strike from different places. So this one runs to its own end.
        private const string RunsOut = "UseChaosWeapons";

        internal static bool HasBuff(Player wizard) => wizard.skillsDict.Values.OfType<Player.UseBuffSkill>().Any(buff => buff.buffIsActive);

        // A buff that still runs refuses to be cast again. True until the last one is over.
        private static bool EndsBuffs(Player wizard)
        {
            bool runs = false;
            foreach (var buff in wizard.skillsDict.Values.OfType<Player.UseBuffSkill>().Where(b => b.buffIsActive))
            {
                if (buff.skillID != RunsOut) buff.durationStopwatch.IsRunning = false;
                runs = true;
            }
            return runs;
        }

        private static int SlotFor(Player.SkillState skill) => skill.isBasic ? BasicSlot : skill.isDash ? DashSlot : ArcanaSlot;

        private RunArcana[] Loadout(int slot)
        {
            var slots = new RunArcana[PlayerConfig.SkillSlots];
            for (int i = 0; i < slots.Length; i++) slots[i].Id = i == BasicSlot ? Basic : i == DashSlot ? Dash : "";
            var skill = Skill(slot, _casts[slot]);
            bool better = _casts[slot].Form != Form.Normal;
            slots[SlotFor(skill)] = new RunArcana { Id = skill.skillID, Upgraded = better, Signature = better && skill.hasSignatureVariant };
            return slots;
        }

        private bool Wears(int slot)
        {
            if (_casts[slot].Id == "") return true;
            var wanted = Loadout(slot);
            for (int i = 0; i < wanted.Length; i++)
                if (!PlayerConfigSync.Is(Wizard(slot).assignedSkills[i], wanted[i])) return false;
            return true;
        }

        private void Watch(int slot)
        {
            var wizard = Wizard(slot);
            if (_watched[slot] == wizard) return;
            _watched[slot] = wizard;
            wizard.skillEnterEventHandlers += skill => Entered(slot, skill);
        }

        private void Entered(int slot, Player.SkillState skill)
        {
            var cast = _casts[slot];
            if (!_go || skill.skillID != cast.Id) return;
            if (cast.Form == Form.Normal || (skill.IsEmpowered && (cast.Form != Form.Ultimate || skill.isUltimate)))
            {
                if (!_entered[slot]) _beganAt[slot] = Wizard(slot).transform.position;
                _entered[slot] = true;
            }
        }

        private void Look(string[] order)
        {
            for (int slot = 0; slot < 2; slot++)
            {
                var target = _casts[slot].Id != "" ? TargetOf(slot) : null;
                if (target == null || target.fsm.currentStateName == "Dead")
                {
                    _hurtShown[slot] |= _mostHealth[slot] > 0; // one that is gone took damage
                    continue;
                }
                int health = target.health.CurrentHealthValue;
                _mostHealth[slot] = Mathf.Max(_mostHealth[slot], health);
                _hurtShown[slot] |= health < _mostHealth[slot];
                _stunned |= Versus && target.fsm.currentStateName == "Hurt";
            }
            Answer(order, string.Concat(Bit(_entered[0]), Bit(_hurtShown[0]), Bit(_entered[1]), Bit(_hurtShown[1])) + Bit(_stunned));
        }

        private static string Bit(bool on) => on ? "1" : "0";

        // -- The finger --------------------------------------------------------------------------

        private InputState Poll()
        {
            var state = new InputState();
            float now = Time.unscaledTime;
            if (_held != null && (now >= _releaseAt || !_go))
            {
                state.ReleasedButtons.Add(_held);
                _held = null;
                _pressAt = now + GapSec;
                return state;
            }
            int own = InputCapture.LocalSlot;
            if (!_go || (_rest && _held == null) || Wizard(0) == null || Wizard(Guest) == null) return state;
            if (!Test.IsHostRole && PlacedHere != _placings) return state;

            bool casting = _casts[own].Id != "";
            var other = casting ? TargetOf(own) : Wizard(1 - own);
            if (other == null) return state;
            Vector2 to = other.transform.position - Own.transform.position;
            state.AimVector = to.sqrMagnitude > 0.01f ? to.normalized : Vector2.right;
            if (!casting)
            {
                // Some arcana miss a target that stands still. A knight comes closer by itself.
                if (!Versus) return state;
                if (now - _goAt <= ApproachAfterSec) return state;
                int caster = 1 - own;
                bool toItsStart = _entered[caster] && SpellSweepPlan.StrikesWhereItBegan(_casts[caster].Id, _casts[caster].Form.ToString().ToLowerInvariant());
                Vector2 way = toItsStart ? _beganAt[caster] - (Vector2)Own.transform.position : to;
                if (way.magnitude > (toItsStart ? StepOnto : ApproachTo)) state.MoveVector = way.normalized;
                return state;
            }
            var skill = Skill(own, _casts[own]);
            if (skill.isDash) state.MoveVector = _held != null || !_entered[own] ? state.AimVector : Vector2.zero;
            if (_held != null) state.HeldButtons.Add(_held);
            else if (now >= _pressAt) PressNext(state, skill, now);
            return state;
        }

        private void PressNext(InputState state, Player.SkillState skill, float now)
        {
            bool entered = _entered[InputCapture.LocalSlot];
            // Its copy on the guest's screen can be faster than the order, and that cast would not count there.
            if (_presses == 0 && Test.IsHostRole && GuestSays() == "") return;
            if (_presses == 0 && skill.isChargeSkill && !SpellSweepPlan.MayPress(skill.cooldownRef.chargeCount, skill.cooldownRef.MaxChargeCount, now - _goAt)) return;
            if (entered && skill.isBuffSkill)
            {
                // Most of them only make the next blows stronger.
                if (_basicAfterwards || !IsFree(Own)) return;
                _basicAfterwards = true;
                Press(state, BasicSlot, ComboSec, now);
                return;
            }
            bool once = skill.isBasic || skill.isDash || skill.isBuffSkill;
            if (entered && (once || _presses >= Presses)) return;
            // Not out yet: a person presses again as well.
            if (!entered && _presses > 0 && now < _pressAt - GapSec + RetrySec) return;
            _presses++;
            Press(state, SlotFor(skill), skill.isBasic ? ComboSec : skill.isDash ? TapSec : HoldSec, now);
        }

        private void Press(InputState state, int slot, float sec, float now)
        {
            _held = "Skill" + slot;
            _releaseAt = now + sec;
            state.PressedButtons.Add(_held);
            state.HeldButtons.Add(_held);
        }

        // ----------------------------------------------------------------------------------------

        protected override void Judge(bool isHost)
        {
            var searched = SceneThings.SearchedInVain(SpellSweepPlan.LookedFor);
            Test.None("nothing-searched-for", searched.Length, SpellSweepPlan.LookedFor.Length,
                $"kinds that a step waits for were searched for in the whole scene, which makes pictures long{(searched.Length == 0 ? "" : ": " + string.Join(", ", searched))}");
            if (!isHost)
            {
                if (SyncWatch.Compared > 0) Test.Pass("compared-all-along", $"{SyncWatch.Compared} comparisons with the host");
                else Test.Fail("compared-all-along", "no comparison with the host");
                // Every lunge of this sweep is seen here.
                Test.None("no-marks-again", LungeMarks.Made, LungeMarks.Told, "hits of a lunge began its marks for the host's news alone",
                    Versus && _element == ElementType.Chaos ? null : "no lunge hits a wizard here");
                return;
            }
            Test.None("nothing-went-along", _along.Found.Count, _along.PutBack, $"times that a wizard was put back, something of an arcana went with it{_along.Said}",
                Test.OnlySome ? "no wizard was put back from far" : null);
            if (_along.FlewOn.Count > 0) Test.Note("flew-on", $"by themselves, as far as a wizard was put back: {string.Join("; ", _along.FlewOn.Take(6).ToArray())}");
            Test.None("nothing-hunted-on", _huntedOn.Count, _targetsPut, $"times that the targets were put back, something of an arcana still looked for one{(_huntedOn.Count == 0 ? "" : ": " + string.Join("; ", _huntedOn.Take(6).ToArray()))}", null);
            Test.Note("waited-for", _waited.Count == 0 ? "nothing that hunts" : string.Join(", ", _waited.OrderByDescending(one => one.Value).Select(one => $"{one.Key} {one.Value:F1} s").ToArray()));
            if (Test.OnlySome) return; // what follows counts the whole sweep
            int wanted = _expected * (Versus ? 1 : 2);
            if (_expected > 0 && _results.Count == wanted) Test.Pass("all-cast", $"{_expected} arcana of {_element}, {_results.Count} results");
            else Test.Fail("all-cast", $"{_results.Count} results, expected {wanted}");
            if (!Versus) return;
            // helpers asks the same in co-op. Without the wizards in SeekerSync.WhomItHunts the guest shows none.
            if (_element == ElementType.Lightning)
            {
                string strikes = $"{_strikes} strikes of thunder seekers on the host's screen, {_guestStrikes} on the guest's";
                if (_strikes > 0 && _strikes == _guestStrikes) Test.Pass("seeker-strikes", strikes);
                else Test.Fail("seeker-strikes", strikes);
            }
            string stuns = $"the target was stunned in {_hostStuns} casts on the host's screen, in {_guestStuns} on the guest's";
            if (_hostStuns > 0 && _guestStuns > 0) Test.Pass("stuns-shown", stuns);
            else Test.Fail("stuns-shown", stuns);
        }
    }

    // outfits: each wizard puts on every outfit of the game once, and the other screen shows it.
    // The two begin at different ends of the list, because the first two robes cannot be worn twice.
    // Then every number that the outfit's own list says it changes must be changed by it, for both wizards on both screens (OutfitMods). An outfit that
    // changes none is named. Without the fix: in Works, look at the wizard before the outfit is on: every outfit fails.
    // Both screens have to give each wizard the same changes with the same values. "Hope" and "Patience" do nothing until their player has unlocked five other
    // robes, and the one behind the last boss (here "Chaos=Vigor") does what the robe before it did: OutfitPowers. These steps come after the list, with a save on the
    // other screen that has nothing of it.
    // Without the fix: in OwnOutfit.PowersOf return "" at once: the steps robe-* fail, but for the last.
    // The robe behind the last boss would take over what its player wore last, never what a friend put on after that. Without the fix (OwnOutfit.BorrowPrefix: return true) most steps fail
    // ("would take over").
    [Scenario("outfits")]
    internal sealed class OutfitSweepProof : SweepSession, IAutoTestScenario
    {
        private const float WearLimitSec = 5f;
        private const float LookSec = 1.5f; // longer than the comparison waits for the other screen
        private bool _worn;
        private int _shown, _expected;

        public OutfitSweepProof(IScenarioHost test) : base(test, false) { }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            var ids = Outfit.OutfitList.Select(o => o.outfitID).ToArray();
            var steps = ids.Select((id, i) => new[] { id, ids[(i + ids.Length / 2) % ids.Length] }).Concat(BySave).ToList();
            _expected = steps.Count;
            foreach (string[] step in steps)
            {
                string host = step[0], guest = step[1], name = BySave.Contains(step) ? $"robe-{host}-with-{guest}" : "outfit-" + host;
                Order("arm", host, guest);
                yield return Within(WearLimitSec, () => _worn && GuestSays() != "");
                string says = GuestSays();
                if (!_worn || says == "") Test.Fail(name, $"host wanted {host}, guest {guest}; the host's screen shows {Wizard(0).outfitID} and {Wizard(Guest).outfitID}, the guest's says '{says}'");
                else if (_faults != "") Test.Fail(name, "on the host: " + _faults);
                else if (says.StartsWith(Faulty)) Test.Fail(name, "on the guest: " + says.Substring(Faulty.Length));
                else if (says != _changes) Test.Fail(name, $"not the same changes: {_changes} on the host, {says} on the guest");
                else
                {
                    _shown++;
                    Test.Pass(name, BySave.Contains(step) ? $"the same on both screens: {_changes}" : $"worn by the host, {guest} by the guest, the same on both screens: {_changes}");
                }
                yield return Wait(LookSec);
            }
        }

        // A robe, a robe with the powers that come with other robes ("+"), or the one behind the last boss with those of another one ("="): host, guest.
        private const string Borrower = "Chaos", Faulty = "faults: ";
        private static readonly string[][] BySave =
        {
            new[] { "Hope+", "Vigor" }, new[] { "Fury", "Hope+" }, new[] { "Patience+", "Hope" }, new[] { "Hope", "Patience+" },
            new[] { "Chaos=Vigor", "Rule" }, new[] { "Grit", "Chaos=Hope+" }, new[] { "Chaos=Greed", "Chaos=Pace" }, new[] { "Hope", "Vigor" }, // and out of it again
        };
        private static readonly string[] Opens = { "Vigor", "Venture", "Pace", "Awe", "Rule", "Grit", "Switch", "Tempo" }; // Outfit.UpdateStarterOutfits

        private static string NameIn(string robe) => robe.Split('=', '+')[0];
        private static string PowersIn(string robe) => robe.Contains("=") ? robe.Split('=')[1] : robe.EndsWith(OutfitPowers.Strong) ? robe : "";

        // The own save as it has to be for this robe (the sandbox save), and nothing of the other player's.
        private static void PutOn(string robe)
        {
            string powers = PowersIn(robe);
            foreach (string other in Opens) Outfit.OutfitDict[other].unlocked = powers.EndsWith(OutfitPowers.Strong);
            Outfit.OutfitDict.Remove(Borrower);
            Outfit.UpdateStarterOutfits("Hub");
            string first = robe.Contains("=") ? NameIn(powers) : NameIn(robe);
            Outfit.OutfitDict[first].unlocked = true;
            Own.EquipOutfit(first);
            if (first != NameIn(robe))
            {
                Outfit.SetNormal(); // as the last boss's defeat does
                Own.EquipOutfit(Borrower); // only now it takes over what was worn (Player.EquipOutfit: HandleNOutfit with the robe that comes off)
            }
            _wouldTake = WouldTake();
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            if (isNew)
            {
                _worn = false;
                PutOn(order[2 + InputCapture.LocalSlot]);
                PlayerConfigSync.Hurry();
            }
            if (_worn || Enumerable.Range(0, 2).Any(slot => Wizard(slot).outfitID != NameIn(order[2 + slot]) || OwnOutfit.PowersOf(Wizard(slot)) != PowersIn(order[2 + slot]))) return;
            _worn = true;
            OutfitWays.Worn(Test, "Wardrobe", 0, Guest);
            CoverageProbe.Hit("outfit." + NameIn(order[2]));
            CoverageProbe.Hit("outfit." + NameIn(order[3]));
            _changes = $"P0 {Works(Wizard(0), out string host)}; P1 {Works(Wizard(Guest), out string guest)}";
            foreach (int slot in new[] { 0, Guest })
                if (PowersIn(order[2 + slot]) != "" && Wizard(slot).equippedOutfit.modList.Count < 2) host += $"P{slot}'s {order[2 + slot]} has no powers; ";
            if (WouldTake() != _wouldTake) guest += $"the own robe behind the last boss would take over {WouldTake()}, not {_wouldTake}; ";
            _faults = host + guest;
            Answer(order, (_faults == "" ? _changes : Faulty + _faults).Replace('|', '/'));
        }

        private string _changes = "", _faults = "";
        private static string _wouldTake = "";
        private static readonly System.Reflection.FieldInfo Normal = AccessTools.Field(typeof(Outfit), "normalOutfit");

        private static string WouldTake() => string.Join("+", ((Outfit)Normal.GetValue(null)).modList.Select(mod => mod.modType.ToString()).ToArray());

        private static readonly System.Reflection.FieldInfo NumberMods = AccessTools.Field(typeof(VarStat<float>), "modifiers"), SwitchMods = AccessTools.Field(typeof(VarStat<bool>), "modifiers"),
            Numbers = AccessTools.Field(typeof(OutfitModStat), "targetNumVarStatList"), Switches = AccessTools.Field(typeof(OutfitModStat), "targetBoolVarStatList"),
            OwnSwitch = AccessTools.Field(typeof(OutfitModStat), "boolModifier");

        // What the outfit changes for its wizard on this screen, and what it should and does not.
        private static string Works(Player wizard, out string faults)
        {
            var changes = new List<string>();
            faults = "";
            foreach (var mod in wizard.equippedOutfit.modList)
            {
                if (mod.modType == OutfitModStat.OutfitModType.None) continue; // the two of the beginning have this one in their list: it stands for nothing
                var wanted = new List<string>();
                if (mod.hasAddValue) wanted.Add(mod.addModifier.ID);
                if (mod.hasMultiValue) wanted.Add(mod.multiModifier.ID);
                if (mod.hasOverrideValue) wanted.Add(mod.overrideModifier.ID);
                int stats = 0, lacking = 0;
                foreach (var stat in (List<NumVarStat>)Numbers.GetValue(mod) ?? new List<NumVarStat>())
                {
                    stats++;
                    var there = ((IEnumerable)NumberMods.GetValue(stat)).Cast<object>().Select(one => ((VarStatMod<float>)one).ID).ToList();
                    if (wanted.Count == 0 || wanted.Any(id => !there.Contains(id))) lacking++;
                }
                foreach (var stat in (List<BoolVarStat>)Switches.GetValue(mod) ?? new List<BoolVarStat>())
                {
                    stats++;
                    if (!((IEnumerable)SwitchMods.GetValue(stat)).Cast<object>().Any(one => ((VarStatMod<bool>)one).ID == ((BoolVarStatMod)OwnSwitch.GetValue(mod)).ID)) lacking++;
                }
                changes.Add($"{mod.modType} {string.Join("/", new[] { mod.addModifier, mod.multiModifier, mod.overrideModifier }.Select(one => one.modValue.ToString("0.###", CultureInfo.InvariantCulture)).ToArray())} ({stats})");
                if (stats == 0 || lacking > 0) faults += $"P{wizard.playerID}'s {wizard.outfitID} should change {mod.modType}, but {(stats == 0 ? "no number is behind it" : $"{lacking} of {stats} numbers do not have it")}; ";
            }
            return $"{(changes.Count == 0 ? "nothing, by its own list" : string.Join(", ", changes.ToArray()))}, at most {wizard.health.healthStat.ModifiedValue.ToString("0", CultureInfo.InvariantCulture)} health";
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            if (_expected > 0 && _shown == _expected) Test.Pass("all-outfits", $"{_shown} by each wizard");
            else Test.Fail("all-outfits", $"{_shown} of {_expected}");
        }
    }
}
#endif
