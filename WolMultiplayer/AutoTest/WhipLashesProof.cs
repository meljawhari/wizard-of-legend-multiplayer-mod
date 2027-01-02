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
    // whip-lashes          in an empty boss room, at two knights
    // whip-lashes-versus   in the arena, at a knight and the other wizard
    // A wizard's Shock Whip meets the first one, who stands before it. The second one stands aside, and the test lets the whip touch him too. The slam lashes three times at each one met by then.
    //   second-later-host    the host's touches him just after its first lash, the guest's copy touched him before that. He gets two lashes on both screens
    //   words-late-host      both touch him just before their first lash, and the host's word about him is let through once the copy's first lash has begun: he gets that one with the word, so three
    //   own-at-once-guest    the guest's own whip touches both, the host's words come 0.15 s late, and it waits for nothing: its first lash is at both
    // Without the fix (WhipLashes.Begins: return at once) second-later-host fails: three lashes at him on the guest. Without WhipLashes.MakeUp (return at once) words-late-host does.
    [Scenario("whip-lashes")]
    [Scenario("whip-lashes-versus")]
    internal sealed class WhipLashesProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", Whip = "UseShockWhip", Later = "second-later", WordsLate = "words-late", AtOnce = "own-at-once";
        private static readonly KeyValuePair<string, int>[] Cases =
        {
            new KeyValuePair<string, int>(Later, 0), new KeyValuePair<string, int>(WordsLate, 0), new KeyValuePair<string, int>(AtOnce, Guest),
        };
        private const int Slot = 2, Lashes = 3;
        private const float LimitSec = 20f, CastSec = 8f, AfterSec = 1.5f, Near = 2f, Aside = 4f, Apart = 2f, SpawnSec = 3f, StandsSec = 0.3f, SamePlace = 0.3f, HoldSec = 0.1f, AgainSec = 1f, LateSec = 0.15f;
        private static readonly System.Reflection.MethodInfo Touch = AccessTools.DeclaredMethod(typeof(Player.UseShockWhip), nameof(Player.UseShockWhip.OnTargetHit));

        private static WhipLashesProof? _running;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("WhipLashes", true, 0);
        private BossRoomEventHandler? _room;
        private Vector2 _stand, _otherStand; // of the caster, of the other wizard
        private string _mine = "", _case = "";
        private int _caster = -1;
        private bool _go, _down;
        private float _lashedAt, _downAt, _notReadyAt;
        private int _slams, _first, _second, _metBefore, _atOnce; // lashes of the row; how many burst at each; whom it had met by the first one; how many that one was for

        public WhipLashesProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            GuestClaims.BelieveAll = true; // the guest gives itself another arcana
            InputCapture.SetScriptedProvider(Poll);
            HarmonyMethod Mine(string name, int priority) => new HarmonyMethod(typeof(WhipLashesProof), name) { priority = priority };
            F4Patches.Harmony.Patch(Touch, postfix: Mine(nameof(HasTouched), Priority.Last));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockWhip), nameof(Player.UseShockWhip.CreateGroundShock)), prefix: Mine(nameof(Slams), Priority.First), postfix: Mine(nameof(HasSlammed), Priority.Last));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningBurst), nameof(LightningBurst.CreateBurst), new[] { typeof(Vector3), typeof(string), typeof(string), typeof(int), typeof(float), typeof(bool) }),
                postfix: Mine(nameof(Bursts), Priority.Normal));
        }

        private bool SecondComesLater => _case == Later && Test.IsHostRole;
        private bool SecondComesWithTheSlam => _case == WordsLate;

        private static Entity? First => Knights().FirstOrDefault();
        private Entity? Second => Versus ? Wizard(1 - _caster) : Knights().Skip(1).FirstOrDefault();

        private static bool IsMine(Player.SkillState whip) => _running is { _go: true } test && whip.parent.playerID == test._caster;

        // The first one was met: the second one is too, but for the host in second-later.
        private static void HasTouched(Player.UseShockWhip __instance, Entity __0)
        {
            if (IsMine(__instance) && !_running!.SecondComesLater && !_running.SecondComesWithTheSlam && ReferenceEquals(__0, First)) _running.TouchSecond(__instance);
        }

        private void TouchSecond(Player.UseShockWhip whip)
        {
            if (Second is Entity second && second != null) whip.OnTargetHit(second);
        }

        private static void Slams(Player.UseShockWhip __instance, List<Transform> ___targetList)
        {
            if (!IsMine(__instance) || WhipLashes.IsMakingUp) return;
            if (_running!._slams == 0)
            {
                if (_running.SecondComesWithTheSlam) _running.TouchSecond(__instance);
                _running._metBefore = ___targetList.Count;
            }
            _running._slams++;
            _running._lashedAt = Time.unscaledTime;
        }

        private static void HasSlammed(Player.UseShockWhip __instance)
        {
            if (!IsMine(__instance) || WhipLashes.IsMakingUp || _running!._slams != 1) return;
            _running._atOnce = _running._first + _running._second;
            if (_running.SecondComesLater) _running.TouchSecond(__instance);
        }

        private static void Bursts(Vector3 __0, string __2)
        {
            if (!(_running is { _go: true } test) || __2 != Whip || !(First is Entity first) || !(test.Second is Entity second)) return;
            if (Vector2.Distance(__0, first.transform.position) <= Vector2.Distance(__0, second.transform.position)) test._first++;
            else test._second++;
        }

        // The word about the second one waits for the first lash of this screen.
        private bool Holds(TargetCaught word) => _go && _slams == 0 && word.By == Catcher.ShockWhip && Second is Entity second && ReferenceEquals(TargetCaughtSync.TargetOf(word), second);

        // By their numbers, which both screens share: the first one was made first.
        private static Knight[] Knights() => EnemyStateSync.SnapshotIds().Where(one => one.Value is Knight && one.Value != null).OrderBy(one => one.Key).Select(one => (Knight)one.Value).ToArray();
        private int HowMany => Versus ? 1 : 2;

        private static string NameOfStep(string what, int caster) => $"{what}-{NameOf(caster)}";
        public override Func<IEnumerable<string>> StepNames => () => Cases.Select(one => NameOfStep(one.Key, one.Value));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            // In the boss room there is no floor four units beside the entrance: the second knight fell into the pit there (2026-12-30_17-25-35).
            Vector2 middle = Versus ? default : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
            _stand = Versus ? (Vector2)Wizard(0).transform.position : middle;
            _otherStand = Versus ? (Vector2)Wizard(Guest).transform.position : middle + 6f * Vector2.right;
            // The same ones in all steps. A body of one that was killed after its step lay where the next one stood, and the whip met it too (2026-12-30_17-26-45).
            foreach (var off in new[] { Near * Vector2.up, Aside * Vector2.left }.Take(HowMany))
            {
                var knight = Enemy.Spawn("Knight", Ground.Near(_stand + off) ?? _stand + off, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(knight);
                knight.health.deathProof.AddMod(_survive);
                knight.GetComponent<Rigidbody2D>().constraints = RigidbodyConstraints2D.FreezeAll;
                yield return Until("knight-is-there", SpawnSec, () => EnemyStateSync.HasId(knight)); // so that the first one has the lower number
            }
            foreach (var one in Cases)
            {
                string name = NameOfStep(one.Key, one.Value);
                yield return Only(NameOfStep(one.Key, one.Value), () => UntilMet(name, attempt => Step(attempt, name, one.Key, one.Value)));
            }
        }

        private IEnumerator Step(Attempt attempt, string name, string what, int caster)
        {
            string number = attempt.Number.ToString();
            PlaceEverywhere(Wizard(caster), _stand);
            PlaceEverywhere(Wizard(1 - caster), _otherStand);
            Order("arm", what, caster.ToString(), number);
            yield return Within(LimitSec, () => _mine == "ready" && GuestSays() == "ready", orNot: "the try is missed then");
            if (_mine != "ready" || GuestSays() != "ready")
            {
                attempt.Miss($"not all stood at their places: host '{_mine}', guest '{GuestSays()}'");
                yield break;
            }
            Order("go", what, caster.ToString(), number);
            yield return Within(LimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal), orNot: "the try is missed then");
            string here = _mine, there = GuestSays(), saw = $"host '{here}', guest '{there}'";
            Order("over", what, caster.ToString(), number);
            yield return Within(LimitSec, () => GuestSays() == "over");
            string missed = NotTested(what, here, there);
            if (missed != "")
            {
                attempt.Miss($"nothing was tested, {missed}: {saw}");
                yield break;
            }
            string problem = Problem(what, there);
            if (problem == "") Test.Pass(name, saw);
            else Test.Fail(name, $"{problem}: {saw}");
        }

        // "saw <slams> <bursts at the first> <at the second> <met by the first slam> <bursts of that one>"
        private static string Wanted(string what) => what == Later ? $"{Lashes} {Lashes - 1}" : $"{Lashes} {Lashes}";

        private static string NotTested(string what, string here, string there)
        {
            string[] host = here.Split(' '), guest = there.Split(' ');
            if (host.Length != 6 || guest.Length != 6) return "not both screens have seen a cast";
            if (host[1] != Lashes.ToString() || guest[1] != Lashes.ToString()) return "not three lashes on each screen";
            if (host[4] != (what == Later ? "1" : "2")) return "the host's had met others by its first lash";
            if (guest[4] != "2") return "the guest's had not met just these two by its first lash";
            if (host[2] + " " + host[3] != Wanted(what)) return "the host's lashed otherwise";
            return what == WordsLate && guest[5] != "1" ? "the first lash did not come between his touch and the word" : "";
        }

        private static string Problem(string what, string there)
        {
            string[] guest = there.Split(' ');
            return what == AtOnce && guest[5] != "2" ? "the own whip waited" : guest[2] + " " + guest[3] != Wanted(what) ? "the guest's lashed another number of times" : "";
        }

        // On this screen the caster stands before the first one, the second one is well away from him, and nobody else is near.
        private string NotAtTheirPlaces()
        {
            if (!IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return "a wizard is busy";
            if (!(First is Entity first) || !(Second is Entity second) || Knights().Length != HowMany) return "not all targets are there";
            Vector2 stand = Wizard(_caster).transform.position;
            if (Vector2.Distance(first.transform.position, stand + Near * Vector2.up) > SamePlace) return "the first one is not before the caster";
            if (Vector2.Distance(first.transform.position, second.transform.position) < Apart) return "the two are close together";
            return LivingEnemies().Any(enemy => enemy != first && enemy != second && Vector2.Distance(enemy.transform.position, stand) < Aside) ? "somebody else is near" : "";
        }

        public new void Tick(float now)
        {
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private void Reply(string[] order, string what)
        {
            _mine = what;
            if (!Test.IsHostRole) Answer(order, what);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            if (!Test.IsHostRole) KeepKnightsAlive(_survive, true);
            if (isNew) _mine = "";
            _case = order[2];
            _caster = int.Parse(order[3]);
            var wizard = Wizard(_caster);
            if (order[1] == "arm")
            {
                _go = false;
                var wanted = new RunArcana { Id = Whip };
                if (isNew && wizard == Own && !PlayerConfigSync.Is(wizard.assignedSkills[Slot], wanted)) Equip(wanted);
                if (IsFree(wizard)) wizard.cooldownManager.ResetCooldowns();
                string why = PlayerConfigSync.Is(wizard.assignedSkills[Slot], wanted) ? NotAtTheirPlaces() : "it has not the whip yet";
                if (isNew || why != "") _notReadyAt = now;
                string says = now - _notReadyAt >= StandsSec ? "ready" : why == "" ? "wait" : why;
                if (says != _mine) Reply(order, says);
            }
            else if (order[1] == "over")
            {
                _go = false;
                ArcanaMeets.WordLate = 0f;
                ArcanaMeets.HoldsWord = null;
                if (isNew) Reply(order, "over");
            }
            else
            {
                if (isNew)
                {
                    _slams = _first = _second = _metBefore = _atOnce = 0;
                    _down = false;
                    _downAt = -AgainSec;
                    _lashedAt = now;
                    if (!Test.IsHostRole && _case != Later)
                    {
                        if (_case == AtOnce) ArcanaMeets.WordLate = LateSec;
                        else ArcanaMeets.HoldsWord = Holds;
                        Diagnostics.SyncRecorder.StepApart("the host's words about whom a whip met come late");
                    }
                    _go = true;
                }
                if (_mine == "" && now - _lashedAt > (_slams > 0 ? AfterSec : CastSec)) Reply(order, $"saw {_slams} {_first} {_second} {_metBefore} {_atOnce}");
            }
        }

        private static void Equip(RunArcana wanted)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, Slot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        // Pressed for a moment, and again if no cast came of it.
        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector3.up };
            string button = InputCapture.GameplayActions[Slot];
            float now = Time.unscaledTime;
            bool mayCast = _go && _slams == 0 && _caster == InputCapture.LocalSlot;
            bool wants = _down ? now - _downAt < HoldSec : mayCast && now - _downAt > AgainSec;
            if (wants && !_down)
            {
                state.PressedButtons.Add(button);
                _downAt = now;
            }
            if (wants) state.HeldButtons.Add(button);
            else if (_down) state.ReleasedButtons.Add(button);
            _down = wants;
            return state;
        }

        protected override void Judge(bool isHost) // the host asks the guest on the way
        {
            ArcanaMeets.WordLate = 0f;
            ArcanaMeets.HoldsWord = null;
            _running = null;
        }
    }
}
#endif
