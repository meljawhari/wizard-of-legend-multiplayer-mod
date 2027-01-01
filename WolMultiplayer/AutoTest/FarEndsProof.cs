#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Shots that burst as their flight ends, whose copy on the guest's screen ended elsewhere (FarBursts.cs). In an empty room, so that nobody else stops one.
    //   guest-met-<arcana>-<co-op or versus>-<caster>   the guest's copy is told as it flies that it has met somebody. It bursts and is over; the host's flies until its time is up. The guest
    //                             has to show that burst too, once and at the host's place. Without the fix (FarBursts.Ends: the host tells nothing) all fail, "burst 0 times".
    //   host-met-FireBounceBasic-<co-op or versus>-<caster>   the other way about: the host's meets somebody as it flies, and the guest's flies on. It has to end where the host's did.
    //                             Without the fix (the same) they fail, "ended elsewhere on the guest". The others are told by PropSync, see crate-shot.
    //   in-hand-<co-op or versus>-<caster>   a blow on the host takes a Hammer Throw out of the hand while the guest's copy is a third of a turn further in its swing. It bursts at the
    //                             host's place. Without the fix (HandBursts.Hear begins with "return;") all fail, "burst elsewhere on the guest".
    //   no-hammer-yet-<co-op or versus>-<caster>   the same before the guest's copy has made its hammer: the burst is seen there too. Without the fix (the same) all fail, "no burst on the guest".
    //   carried-<co-op or versus>-guest   the guest's own Blazing Combo carries a knight along, and the guest's copy of that knight lies in the way of the thrown fist. It has to fly past and end
    //                             where the host's does, with one burst. Without the fix (CarriedByFists.MayStrike begins with "return true;") both fail, "ended ... units from the host's".
    [Scenario("far-ends")]
    internal sealed class FarEndsProof : SweepSession, IAutoTestScenario
    {
        private sealed class Arcana
        {
            public string Id = "";
            public Type Type = typeof(Projectile);
            public int Slot = ArcanaSlot;
            public float FromWizard; // a hammer is swung around first
            public bool Signature; // with a full meter: only then are there shadows, and only they shoot
        }

        private sealed class Row
        {
            public string Name = "";
            public int Index, Caster;
            public bool HostMeets, Versus;
            public string Hand = ""; // InHand or NoHammer: a blow instead of a meeting; Carried
        }

        private struct End
        {
            public Vector2 At;
            public bool Met;
        }

        private const int ArcanaSlot = 2;
        private static readonly Arcana[] All =
        {
            new Arcana { Id = "FireBounceBasic", Type = typeof(FireBounce), Slot = 0 },
            new Arcana { Id = "WaterArcBasic", Type = typeof(WaterArcProjectile), Slot = 0 },
            new Arcana { Id = "UseFlakField", Type = typeof(FlakFieldProjectile) },
            new Arcana { Id = "UseBlazingCombo", Type = typeof(BlazingComboProjectile) },
            new Arcana { Id = "UseHammerThrow", Type = typeof(EarthHammer), FromWizard = 2f },
            new Arcana { Id = "UseChaosDrop", Type = typeof(ChaosHado), Signature = true },
        };

        private const string RoomScene = "IceBossLevel", GuestMet = "guest-met", HostMet = "host-met", InHand = "in-hand", NoHammer = "no-hammer-yet", Carried = "carried", Arm = "arm", Go = "go";
        private const float ReadySec = 10f, AppearSec = 8f, SettleSec = 1.5f, RetrySec = 1.5f, HoldSec = 0.1f, AnswerSec = 0.1f;
        private const int EmptyTries = 2; // a step ends after so many in which no shot ended on either screen: more of them would show nothing else
        private const float GuestAfter = 0.3f, HostAfter = 3f, SamePlace = 0.3f, Near = 1.5f; // how far a shot has flown as it meets somebody; the same burst; the end of a copy

        private readonly SortedDictionary<int, End> _ends = new SortedDictionary<int, End>();
        private readonly List<KeyValuePair<int, Vector2>> _shown = new List<KeyValuePair<int, Vector2>>();
        private readonly Dictionary<Projectile, Vector2> _from = new Dictionary<Projectile, Vector2>();
        private readonly HashSet<Projectile> _hasMet = new HashSet<Projectile>();
        private static readonly System.Reflection.MethodInfo FireTouches = AccessTools.DeclaredMethod(typeof(FireBounce), "OnTargetHit");
        private Type _type = typeof(Projectile);
        private BossRoomEventHandler? _room;
        private string _skill = "Skill2";
        private bool _cast, _held;
        private float _releaseAt, _pressAt, _answerAt;
        private int _done, _empty;
        private const int HammerIndex = 4, ComboIndex = 3; // in All
        private const float KnightAhead = 2.5f, InTheWay = 0.4f, ReadyKnightSec = 3f;
        private Enemy? _knight;
        private BlazingComboProjectile? _fist; // guest: the thrown one that has carried the knight
        private int _fistId;
        private const float SwingSec = 0.15f, FurtherDegrees = 120f, HandSame = 0.5f; // the wizards stand up to a few tenths apart
        private static FarEndsProof? _running;
        private static string _hand = ""; // of the step that runs
        private static int _swinger;
        private readonly List<EarthBurst> _handBursts = new List<EarthBurst>();
        private readonly List<Vector2> _handPlaces = new List<Vector2>();
        private float _swingsSince;
        private bool _struck, _saidNone;
        private Component? _turned;
        private float _lastEnd;

        public FarEndsProof(IScenarioHost test) : base(test, false)
        {
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true;
            FarBursts.Ended = (shot, id, at, met) => { if (shot.GetType() == _type && !_ends.ContainsKey(id)) { _ends[id] = new End { At = at, Met = met }; _lastEnd = Time.unscaledTime; } };
            _running = this;
            _hand = "";
            foreach (var way in new[] { new[] { typeof(Vector3), typeof(AttackInfo), typeof(float) }, new[] { typeof(Vector3), typeof(string), typeof(string), typeof(int), typeof(float) } })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthBurst), "CreateBurst", way), postfix: new HarmonyMethod(typeof(FarEndsProof), nameof(Bursts)));
            if (!test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseHammerThrow), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(FarEndsProof), nameof(MaySwing)));
            FarBursts.Shown = (id, at) => _shown.Add(new KeyValuePair<int, Vector2>(id, at));
        }

        private static List<Row> AllRows()
        {
            var rows = new List<Row>();
            foreach (bool versus in new[] { false, true })
            {
                foreach (bool hostMeets in new[] { false, true })
                    for (int i = 0; i < (hostMeets ? 1 : All.Length); i++)
                        foreach (int caster in new[] { 0, Guest })
                            rows.Add(new Row
                            {
                                Name = $"{(hostMeets ? HostMet : GuestMet)}-{All[i].Id}-{(versus ? "versus" : "co-op")}-{NameOf(caster)}", Index = i, Caster = caster, HostMeets = hostMeets, Versus = versus
                            });
                foreach (string hand in new[] { InHand, NoHammer })
                    foreach (int caster in new[] { 0, Guest })
                        rows.Add(new Row { Name = $"{hand}-{(versus ? "versus" : "co-op")}-{NameOf(caster)}", Index = HammerIndex, Caster = caster, Versus = versus, Hand = hand });
                rows.Add(new Row { Name = $"{Carried}-{(versus ? "versus" : "co-op")}-{NameOf(Guest)}", Index = ComboIndex, Caster = Guest, Versus = versus, Hand = Carried });
            }
            return rows;
        }

        public override Func<IEnumerable<string>> StepNames => () => AllRows().Select(row => row.Name);

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            foreach (var row in AllRows())
            {
                if (!Test.Wants(row.Name)) continue;
                if (row.Versus != GameController.pvpOn)
                {
                    GameController.TogglePvpMode(row.Versus); // the guest follows
                    yield return Wait(1f);
                }
                yield return EachTime(() => UntilMet(row.Name, attempt => Step(attempt, row)));
                _done++;
            }
            GameController.TogglePvpMode(false);
        }

        private IEnumerator Step(Attempt attempt, Row row)
        {
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            PlaceEverywhere(Wizard(row.Caster), middle + 2f * Vector2.left);
            PlaceEverywhere(Wizard(1 - row.Caster), middle + new Vector2(-7f, -4f)); // out of every way
            string who = row.Hand.Length > 0 ? row.Hand : row.HostMeets ? HostMet : GuestMet, index = row.Index.ToString(), slot = row.Caster.ToString();
            Order(Arm, who, index, slot);
            if (attempt.Number == 1) _empty = 0;
            yield return Within(ReadySec, () =>
            {
                Wizard(row.Caster).OverdriveProgress = All[row.Index].Signature ? 100f : 0f; // the meter is the host's to give
                return HostSays("ready") && GuestSays() == "ready";
            });
            if (!HostSays("ready") || GuestSays() != "ready") { Test.Fail(row.Name, $"the arcana was not there: the guest says \"{GuestSays()}\""); yield break; }
            if (row.Hand == Carried)
            {
                yield return CarriedStep(attempt, row, middle, index, slot);
                yield break;
            }
            Order(Go, who, index, slot);
            if (row.Hand.Length > 0)
            {
                yield return Within(AppearSec, () => _struck);
                yield return Wait(SettleSec);
                JudgeHand(attempt, row);
                yield break;
            }
            yield return Within(AppearSec, () => _ends.Count > 0);
            if (_ends.Count > 0) yield return Within(AppearSec, () => Time.unscaledTime - _lastEnd >= SettleSec); // the shadows shoot twenty
            else yield return Wait(SettleSec);

            string says = GuestSays(), detail = $"host {Text()}; guest {says}";
            string[] parts = says.Split(';');
            if (parts.Length != 2) { Test.Fail(row.Name, "the guest says nothing of its shots: " + detail); yield break; }
            var guest = Read(parts[0]);
            var shown = Read(parts[1]);
            var problems = new List<string>();
            int moments = 0;
            foreach (var host in _ends)
            {
                if (host.Value.Met != row.HostMeets) continue;
                var there = guest.Where(end => end.Key == host.Key).ToList();
                if (there.Count == 0) { problems.Add($"{host.Key} did not end on the guest"); continue; }
                var bursts = shown.Where(burst => burst.Key == host.Key).ToList();
                float apart = Vector2.Distance(there[0].Value.At, host.Value.At);
                if (row.HostMeets)
                {
                    moments++;
                    if (apart > Near) problems.Add($"{host.Key} ended elsewhere on the guest, {apart:F1} units away");
                    if (bursts.Count > 0) problems.Add($"{host.Key} burst once more on the guest");
                    continue;
                }
                if (!there[0].Value.Met || apart < FlightLog.Near) continue; // over before the test had it meet somebody, or right at the end
                moments++;
                if (bursts.Count != 1) problems.Add($"{host.Key} burst {bursts.Count} times on the guest where the host's time was up");
                else if (Vector2.Distance(bursts[0].Value.At, host.Value.At) > SamePlace) problems.Add($"{host.Key} burst elsewhere on the guest");
            }
            if (problems.Count > 0) Test.Fail(row.Name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            else if (_ends.Count == 0 && guest.Count == 0 && ++_empty == EmptyTries && attempt.Number == EmptyTries)
                Test.Fail(row.Name, $"nothing was tested: in {EmptyTries} tries no shot ended on either screen, so the step stops here. The host saw {_from.Count} fly in the last one: "
                    + (_from.Count > 0 ? "they have no number (AttackDice.Table), and the mod says nothing of them in play either" : "the cast makes none of them"));
            else if (moments == 0) attempt.Miss("no shot ended in two places: " + detail);
            else Test.Pass(row.Name, $"{moments} shots, {detail}");
        }

        private IEnumerator CarriedStep(Attempt attempt, Row row, Vector2 middle, string index, string slot)
        {
            var knight = Enemy.Spawn("Knight", middle + (KnightAhead - 2f) * Vector2.right, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            yield return Within(ReadyKnightSec, () => EnemyStateSync.HasId(knight));
            yield return Wait(0.5f); // the guest has it too
            Order(Go, Carried, index, slot);
            yield return Within(AppearSec, () => _ends.Count > 0);
            yield return Wait(SettleSec);
            string says = GuestSays(), detail = $"host {Text()}; guest {says}";
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "FarEnds", damage = 99999 });
            string[] parts = says.Split(';');
            if (parts.Length != 3 || !int.TryParse(parts[2], out int id) || id == 0) attempt.Miss("the guest's fist carried nobody: " + detail);
            else if (!_ends.TryGetValue(id, out var host)) attempt.Miss("the host's fist did not end: " + detail);
            else if (host.Met) attempt.Miss("the host's fist met somebody: " + detail);
            else
            {
                var there = Read(parts[0]).Where(end => end.Key == id).ToList();
                float apart = there.Count == 0 ? 0f : Vector2.Distance(there[0].Value.At, host.At);
                int again = Read(parts[1]).Count(burst => burst.Key == id);
                if (there.Count == 0) Test.Fail(row.Name, "the fist did not end on the guest: " + detail);
                else if (apart > Near || again > 0) Test.Fail(row.Name, $"the guest's fist ended {apart:F1} units from the host's and burst {again} times more: {detail}");
                else Test.Pass(row.Name, $"past the knight, {apart:F1} units from the host's: {detail}");
            }
            yield return Wait(0.5f);
        }

        // Guest: the copy of the knight that the own fist has carried lies in its way, as one does whose news is on the way.
        private void PutInTheWay(string[] order, bool isNew, int caster, float now)
        {
            if (isNew)
            {
                _knight = null;
                _fist = null;
                _fistId = 0;
            }
            if (!_held) _skill = "Skill" + ArcanaSlot;
            var fists = SceneThings.All<BlazingComboProjectile>();
            foreach (var one in fists) if (!_from.ContainsKey(one)) _from[one] = one.transform.position;
            _cast = _from.Count == 0 && _ends.Count == 0 && caster == InputCapture.LocalSlot;
            if (Test.IsHostRole) return;
            if (_knight == null) _knight = SceneThings.All<Knight>().FirstOrDefault(k => EnemyStateSync.HasId(k));
            if (_knight != null && _fistId == 0)
            {
                _fist = fists.FirstOrDefault(one => CarriedByFists.IsThrown(one) && CarriedByFists.Carries(one, _knight));
                if (_fist != null)
                {
                    _fistId = AttackDice.SeedOf(_fist);
                    SyncRecorder.StepApart("a knight lies in the way of a fist on one screen");
                }
            }
            if (_knight != null && _fist != null && !_ends.ContainsKey(_fistId))
            {
                Vector2 way = (Vector2)_fist.transform.position + InTheWay * _fist.moveVector.normalized + 0.9f * Vector2.down; // a fist flies at the height of the hand
                EnemyPlaces.Put(_knight, way);
            }
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, Text() + ";" + string.Join(" ", _shown.Select(burst => Text(burst.Key, burst.Value, true)).ToArray()) + ";" + _fistId);
        }

        private void JudgeHand(Attempt attempt, Row row)
        {
            string says = GuestSays(), host = string.Join(" ", _handPlaces.Select(TextOf).ToArray()), detail = $"host \"{host}\", guest \"{says}\"";
            if (!_struck || _handPlaces.Count != 1) { attempt.Miss($"the host's hammer did not end in the hand (blow {_struck}): {detail}"); return; }
            var there = says.Split(' ').Where(one => one.Contains(",")).Select(one => one.Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray()).Select(n => new Vector2(n[0], n[1])).ToList();
            if (there.Count == 0) Test.Fail(row.Name, "no burst on the guest: " + detail);
            else if (there.Count > 1) Test.Fail(row.Name, $"burst {there.Count} times on the guest: {detail}");
            else if (there.Count == 1 && Vector2.Distance(there[0], _handPlaces[0]) <= HandSame) Test.Pass(row.Name, detail);
            else Test.Fail(row.Name, $"burst elsewhere on the guest, {Vector2.Distance(there[0], _handPlaces[0]):F1} units away: {detail}");
        }

        private static string TextOf(Vector2 at) => string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2}", at.x, at.y);

        // One way of making it calls the other.
        private static void Bursts(EarthBurst __result, Vector3 __0)
        {
            if (_running == null || _hand.Length == 0 || __result == null || _running._handBursts.Contains(__result)) return;
            _running._handBursts.Add(__result);
            _running._handPlaces.Add(__0);
        }

        // Guest: its copy makes no hammer until the blow is here.
        private static bool MaySwing(Player.SkillState __instance)
        {
            if (_running == null || _hand != NoHammer || __instance.parent == null || __instance.parent.playerID != _swinger) return true;
            if (!_running._saidNone) SyncRecorder.StepApart("a hammer is not made on one screen");
            _running._saidNone = true;
            return false;
        }

        private static readonly AccessTools.FieldRef<Player.UseHammerThrow, Vector3> SwingFrom = AccessTools.FieldRefAccess<Player.UseHammerThrow, Vector3>("startRoteVec"),
            SwingTo = AccessTools.FieldRefAccess<Player.UseHammerThrow, Vector3>("endRoteVec");

        private void SwingAndStrike(string[] order, bool isNew, int caster, float now)
        {
            if (isNew)
            {
                _hand = order[2];
                _swinger = caster;
                _struck = _saidNone = false;
                _swingsSince = 0f;
                _turned = null;
                _handBursts.Clear();
                _handPlaces.Clear();
            }
            var wizard = Wizard(caster);
            var swing = wizard.fsm.currentState as Player.UseHammerThrow;
            var hammer = swing != null ? HeldShots.HammerIn(swing) : null;
            if (hammer != null && _swingsSince == 0f) _swingsSince = now;
            if (!_held) _skill = "Skill" + ArcanaSlot;
            _cast = swing == null && _swingsSince == 0f && _handPlaces.Count == 0 && caster == InputCapture.LocalSlot && wizard.fsm.currentStateName != "Hurt";
            if (Test.IsHostRole)
            {
                if (_struck || hammer == null || now - _swingsSince < SwingSec) return;
                _struck = true;
                var by = Wizard(1 - caster);
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo { entity = by, skillID = "FarEnds", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position }, by);
                return;
            }
            if (hammer != null && !ReferenceEquals(hammer, _turned))
            {
                _turned = hammer;
                SwingFrom(swing!) += FurtherDegrees * Vector3.forward;
                SwingTo(swing!) += FurtherDegrees * Vector3.forward;
                SyncRecorder.StepApart("a hammer is further in its swing on one screen");
            }
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, "bursts " + string.Join(" ", _handPlaces.Select(TextOf).ToArray()));
        }

        // number:x,y:1 if it met somebody
        private string Text() => string.Join(" ", _ends.Select(end => Text(end.Key, end.Value.At, end.Value.Met)).ToArray());

        private static string Text(int id, Vector2 at, bool met) =>
            string.Format(CultureInfo.InvariantCulture, "{0}:{1:F2},{2:F2}:{3}", id, at.x, at.y, met ? 1 : 0);

        private static List<KeyValuePair<int, End>> Read(string text) => text.Split(' ').Select(one => one.Split(':')).Where(one => one.Length == 3).Select(one =>
        {
            var place = one[1].Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
            return new KeyValuePair<int, End>(int.Parse(one[0]), new End { At = new Vector2(place[0], place[1]), Met = one[2] == "1" });
        }).ToList();

        // -- Both copies -------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        // order: number, stage, who meets somebody, which arcana, slot of the caster
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            var arcana = All[int.Parse(order[3])];
            int caster = int.Parse(order[4]);
            var wanted = new RunArcana { Id = arcana.Id, Upgraded = arcana.Signature, Signature = arcana.Signature };
            if (order[1] == Arm)
            {
                if (isNew)
                {
                    _cast = false;
                    _type = arcana.Type;
                    if (caster == InputCapture.LocalSlot) Equip(wanted, arcana.Slot);
                }
                _hand = "";
                _ends.Clear();
                _shown.Clear();
                _from.Clear();
                _hasMet.Clear();
                if (!IsFree(Wizard(0)) || !IsFree(Wizard(Guest)) || !PlayerConfigSync.Is(Wizard(caster).assignedSkills[arcana.Slot], wanted) || SceneThings.All(arcana.Type).Any()) return;
                if (arcana.Signature && !Wizard(caster).overdriveReady || SceneThings.All<ChaosDropClone>().Any()) return;
                Wizard(caster).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (order[2] == Carried)
            {
                PutInTheWay(order, isNew, caster, now);
                return;
            }
            if (order[2] == InHand || order[2] == NoHammer)
            {
                SwingAndStrike(order, isNew, caster, now);
                return;
            }
            bool hostMeets = order[2] == HostMet;
            foreach (Projectile flying in SceneThings.All(arcana.Type))
            {
                Vector2 at = flying.transform.position;
                if (!_from.TryGetValue(flying, out var from)) _from[flying] = from = at;
                if (hostMeets != Test.IsHostRole || _hasMet.Contains(flying) || Vector2.Distance(from, at) < (hostMeets ? HostAfter : GuestAfter)) continue;
                if (Vector2.Distance(at, Wizard(caster).transform.position) < arcana.FromWizard) continue;
                _hasMet.Add(flying);
                SyncRecorder.StepApart("a shot meets somebody on one screen");
                // As at a touch: a Fire Bounce ends within it, the others in their next frame.
                if (flying is FireBounce) FireTouches.Invoke(flying, new object?[] { null });
                else flying.flagForReset = true;
            }
            if (!_held) _skill = "Skill" + arcana.Slot;
            _cast = _from.Count == 0 && _ends.Count == 0 && caster == InputCapture.LocalSlot;
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, Text() + ";" + string.Join(" ", _shown.Select(burst => Text(burst.Key, burst.Value, true)).ToArray()));
        }

        private static void Equip(RunArcana wanted, int slot)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, slot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            float now = Time.unscaledTime;
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(_skill);
            }
            else if (_held) state.HeldButtons.Add(_skill);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                _releaseAt = now + HoldSec;
                state.PressedButtons.Add(_skill);
                state.HeldButtons.Add(_skill);
            }
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            if (_done > 0) Test.Pass("all-ended", $"{_done} steps");
            else Test.Fail("all-ended", "no step was done");
        }
    }
}
#endif
