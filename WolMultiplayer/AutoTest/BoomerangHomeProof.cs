#if DEBUG
using System;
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
    // boomerang-home(-versus)   A blade takes a boomerang on its way out, on the host's screen only. The host's goes straight home; so must the guest's.
    //   home-<arcana>-<caster>          the guest's copy still flies out as the word comes
    //   turned-first-<arcana>-<caster>  the guest's copy has turned by itself before that, as if its time were up: an Earth Boomerang spins there for 0.6 s, an Ice Boomerang cannot be
    //                                   caught for 0.75 s, and a Shock Boomerang makes a second one, which a shield does not
    //   ended-out-<arcana>-<caster>     the host's meets another shot on its way out and is over. The guest's has flown past that place and turned as the word is read: it has to be over at
    //                                   once, and not only when it is back there; a second Shock Boomerang too
    // Each three times. Both screens say how long theirs was there.
    // Without the fix: in ShotsMeet.cs let TakesBack begin with "return false;" and GoesStraightHome with "Taken(shot, met, null); return;". Expected then: home-* and turned-first-* fail: the guest's stays 0.6 s longer, or there are two.
    // For ended-out-*: in ShotMetWire.cs let IsPast be "=> false;". Expected then: all six fail: the guest's hangs there, or the second one flies home.
    [Scenario("boomerang-home")]
    [Scenario("boomerang-home-versus")]
    internal sealed class BoomerangHomeProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", Ready = "ready", Saw = "saw ";
        private const string TurnsFirst = "a boomerang turns on this screen before a shield takes the host's";
        private const int Casts = 3, Slot = 2;
        private const float LimitSec = 20f, TapSec = 0.1f, OverSec = 0.5f, TooLongSec = 5f;
        private const float TakenAfter = 3f, TurnsAfter = 1f, Free = 6f; // units
        private const float EndedAfter = 1f, TurnsBeyond = 3f, AtOnceSec = 0.2f; // ended-out: units, both before the ordinary turn, which comes after 3.9 at the earliest; and so long after the word was read. An Ice Boomerang hangs for 0.75 s
        private const string EndedOut = "ended";
        private const string TurnedBeyond = "a boomerang turns on this screen, and the host's was over before that";
        private const float UntilTheWordSec = 0.2f; // it comes some 0.1 s after the copy has turned
        private const float SameSec = 0.3f; // half of what the shorter of the two ordinary turns takes

        private static readonly KeyValuePair<string, Type>[] All =
        {
            new KeyValuePair<string, Type>("UseEarthBoomerang", typeof(EarthBoomerang)),
            new KeyValuePair<string, Type>("UseIceBoomerang", typeof(IceBoomerang)),
            new KeyValuePair<string, Type>("UseShockBoomerang", typeof(ShockBoomerang)),
        };
        private static readonly MethodInfo Negates = AccessTools.DeclaredMethod(typeof(NegateProjectiles), "OnTriggerEnter2D");
        private static readonly AccessTools.FieldRef<NegateProjectiles, bool> IsOn = AccessTools.FieldRefAccess<NegateProjectiles, bool>("initialized");

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("BoomerangHome", true, 0);
        private readonly HashSet<Projectile> _old = new HashSet<Projectile>();
        private BossRoomEventHandler? _room;
        private Projectile? _shot, _second;
        private Vector2 _from;
        private int _caster = -1, _seen;
        private bool _go, _pressed, _down, _early, _took, _ended;
        private static bool _wordWaits; // guest, ended-out: its copy has not turned yet
        private float _readAt = -1f;
        private float _releaseAt, _seenAt, _secondAt, _secondFrom = -1f, _goneAt = -1f, _aim = 1f;
        private string _mine = "";

        public BoomerangHomeProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            InputCapture.SetScriptedProvider(Poll);
            _wordWaits = false;
            if (!test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShotsMeet), "Tick"), prefix: new HarmonyMethod(typeof(BoomerangHomeProof), nameof(MayRead)));
        }

        private static bool MayRead() => !_wordWaits;

        private static readonly string[] Ways = { "late", "early", EndedOut };
        private static string NameOfStep(string arcana, int caster, string way) => (way == EndedOut ? "ended-out-" : way == "early" ? "turned-first-" : "home-") + arcana.Substring(3) + "-" + NameOf(caster);

        public override Func<IEnumerable<string>> StepNames => () =>
            Ways.SelectMany(way => All.SelectMany(arcana => new[] { Guest, 0 }.Select(caster => NameOfStep(arcana.Key, caster, way))));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            foreach (string way in Ways)
                foreach (var arcana in All)
                    foreach (int caster in new[] { Guest, 0 })
                        yield return Only(NameOfStep(arcana.Key, caster, way), () => Step(arcana.Key, caster, way));
        }

        private IEnumerator Step(string arcana, int caster, string way)
        {
            string name = NameOfStep(arcana, caster, way), last = "";
            Vector2 at = Wizard(caster).transform.position;
            float aim = at.x >= Wizard(caster == 0 ? Guest : 0).transform.position.x ? 1f : -1f; // away from the other wizard
            if (Room(at, aim) < Free) aim = -aim;
            Test.Note("place", $"{name}: in {SceneManager.GetActiveScene().name} at {at}, {Room(at, aim):F1} units free");
            if (Room(at, aim) < Free)
            {
                Test.Fail(name, $"nothing was tested: a wall is {Room(at, 1f):F1} units to the right and {Room(at, -1f):F1} to the left of {at}. Look at the step first, not at the mod");
                yield break;
            }
            var wrong = new List<string>();
            int good = 0, idle = 0; // idle: casts in which nothing was tested; they are played again
            for (int cast = 1; cast <= Casts + idle; cast++)
            {
                string[] what = { caster.ToString(), arcana, way, (aim > 0f ? "right" : "left") + cast };
                Order("arm", what);
                yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
                Order("go", what);
                yield return Within(LimitSec, () => _mine != "" && GuestSays().StartsWith(Saw, StringComparison.Ordinal));
                last = $"host '{_mine}', guest '{GuestSays()}'";
                bool tested = Part(_mine, 1) == "1" && Part(_mine, 5) == "True" && (way == "late" || Part(GuestSays(), 5) == "True");
                if (!tested && idle < Casts)
                {
                    idle++;
                    continue;
                }
                if (!tested) wrong.Add($"cast {cast}: nothing was tested: no boomerang was taken on its way out on the host's screen, or none turned first on the guest's. Look at the step first, not at the mod. {last}");
                else if (way == EndedOut && Seconds(GuestSays(), 9) > AtOnceSec) wrong.Add($"cast {cast}: the guest's was not over as it heard that the host's was: {last}");
                else if (way == EndedOut) good++;
                else if (Part(GuestSays(), 1) != "1") wrong.Add($"cast {cast}: not one boomerang on the guest's screen: {last}");
                else if (Mathf.Abs(Seconds(GuestSays()) - Seconds(_mine)) > SameSec) wrong.Add($"cast {cast}: the guest's was not home when the host's was: {last}");
                else good++;
            }
            if (good == Casts) Test.Pass(name, $"{Casts} boomerangs, the last: {last}");
            else Test.Fail(name, string.Join("; ", wrong.ToArray()));
        }

        // "saw 1 for 0.35 sec True second 0.00 after 0.02"
        private static string Part(string said, int which)
        {
            string[] parts = said.Split(' ');
            return parts.Length > which ? parts[which] : "";
        }

        private static float Seconds(string said, int which = 3) => float.Parse(Part(said, which), System.Globalization.CultureInfo.InvariantCulture);

        private static float Room(Vector2 at, float way)
        {
            var wall = Physics2D.Raycast(at, new Vector2(way, 0f), 20f, ChaosCollisions.layerUpperWall);
            return wall.collider != null ? wall.distance : 20f;
        }

        public new void Tick(float now)
        {
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private static IEnumerable<Projectile> Boomerangs(Type kind) =>
            kind == typeof(EarthBoomerang) ? SceneThings.All<EarthBoomerang>().Cast<Projectile>() : kind == typeof(IceBoomerang) ? SceneThings.All<IceBoomerang>().Cast<Projectile>() : SceneThings.All<ShockBoomerang>().Cast<Projectile>();

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (order.Length < 6 || Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            _caster = int.Parse(order[2]);
            _early = order[4] == "early";
            _ended = order[4] == EndedOut;
            _aim = order[5].StartsWith("right", StringComparison.Ordinal) ? 1f : -1f;
            var kind = All.First(one => one.Key == order[3], "the arcana of the order").Value;
            var wizard = Wizard(_caster);
            var wanted = new RunArcana { Id = order[3] };
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _go = _pressed = _wordWaits = false;
                    _mine = "";
                    if (wizard == Own && !PlayerConfigSync.Is(wizard.assignedSkills[Slot], wanted)) Equip(wanted);
                }
                if (!PlayerConfigSync.Is(wizard.assignedSkills[Slot], wanted) || !IsFree(Wizard(0)) || !IsFree(Wizard(Guest)) || Boomerangs(kind).Any(one => one.gameObject.activeInHierarchy)) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, Ready);
                return;
            }
            if (isNew)
            {
                _go = true;
                _took = false;
                _shot = null;
                _seen = 0;
                _goneAt = -1f;
                _old.Clear();
                foreach (var one in Boomerangs(kind).Where(one => one.gameObject.activeInHierarchy)) _old.Add(one);
                _second = null;
                _secondFrom = _readAt = -1f;
                _wordWaits = _ended && !Test.IsHostRole;
            }
            if (_mine != "") return;
            if (_shot == null && _seen == 0)
            {
                _shot = Boomerangs(kind).Where(one => one.gameObject.activeInHierarchy && !_old.Contains(one)).FirstOrDefault();
                if (_shot == null) return;
                _seen = 1;
                _seenAt = Time.time;
                _from = _shot.transform.position;
            }
            bool flies = _shot != null && _shot.gameObject.activeInHierarchy;
            _second ??= Boomerangs(kind).FirstOrDefault(one => one.gameObject.activeInHierarchy && !ReferenceEquals(one, _shot) && !_old.Contains(one));
            bool secondFlies = _second != null && _second.gameObject.activeInHierarchy;
            if (secondFlies && _secondFrom < 0f) _secondFrom = Time.time;
            if (secondFlies) _secondAt = Time.time;
            if (_wordWaits && _took && ShotsMeet.WordIsHere && _shot!.boomerangReturning)
            {
                _wordWaits = false;
                _readAt = Time.time;
            }
            if (flies && !_took && !_shot!.boomerangReturning) Interfere(_shot);
            if (!flies && _goneAt < 0f) _goneAt = Time.time;
            if (_goneAt < 0f && Time.time - _seenAt < TooLongSec || _goneAt >= 0f && Time.time - _goneAt < OverSec) return;
            float lived = (_goneAt >= 0f ? _goneAt : Time.time) - _seenAt;
            float secondLived = _second != null ? _secondAt - _secondFrom : 0f;
            if (_second != null && secondLived > (_early && !Test.IsHostRole ? UntilTheWordSec : 0f)) _seen = 2; // a copy that turned first has one until the word comes
            _wordWaits = false; // it never came
            float after = _readAt < 0f ? 0f : Mathf.Max(0f, Mathf.Max(_goneAt >= 0f ? _goneAt : Time.time, _second != null ? _secondAt : 0f) - _readAt);
            if (_ended && !Test.IsHostRole) _took = _readAt >= 0f; // else nothing was tested
            if (!Test.IsHostRole && (_early || _ended)) Diagnostics.SyncRecorder.StepOver(_ended ? TurnedBeyond : TurnsFirst);
            _mine = $"{Saw}{_seen} for {lived.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)} sec {_took} second {secondLived.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)} after {after.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}";
            Answer(order, _mine);
        }

        // Host: the blade. Guest, early: its flight is over sooner than the host's.
        private void Interfere(Projectile shot)
        {
            float flown = Vector2.Distance(_from, shot.transform.position);
            if (!Test.IsHostRole)
            {
                if (!_early && !_ended || flown < (_ended ? TurnsBeyond : TurnsAfter)) return;
                _took = true;
                Diagnostics.SyncRecorder.StepApart(_ended ? TurnedBeyond : TurnsFirst, "", "");
                ChaosStopwatch.Stop(shot.flyStopwatchID); // it turns in its next Update
                return;
            }
            if (flown < (_ended ? EndedAfter : TakenAfter)) return;
            if (_ended)
            {
                shot.flagForReset = true; // as Projectile.OnProjectileCollision leaves one that has lost, and ShotsMeet.HaveMet tells it
                ShotsMeet.Tell(ShotMetKind.EndsBright, shot);
                _took = true;
                return;
            }
            var stone = UnityEngine.Object.Instantiate(BoulderShield.Prefab.transform.Find("NegateProjectiles").gameObject, shot.transform.position, Quaternion.identity);
            var blade = stone.GetComponent<NegateProjectiles>();
            IsOn(blade) = true;
            blade.reflect = false;
            blade.skillCategory = "Enemy";
            Negates.Invoke(blade, new object[] { shot.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == shot.transform, "the boomerang's own collider") });
            UnityEngine.Object.Destroy(stone);
            _took = shot.forcedReturn;
        }

        private static void Equip(RunArcana wanted)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, Slot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            float now = Time.unscaledTime;
            var state = new InputState { AimVector = _aim > 0f ? Vector3.right : Vector3.left };
            string button = InputCapture.GameplayActions[Slot];
            if (_down)
            {
                _down = now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return state;
            }
            if (!_go || _pressed || _caster != InputCapture.LocalSlot || Own == null || !IsFree(Own)) return state;
            _pressed = _down = true;
            _releaseAt = now + TapSec;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            return state;
        }

        protected override void Judge(bool isHost) => _go = _wordWaits = false;
    }
}
#endif
