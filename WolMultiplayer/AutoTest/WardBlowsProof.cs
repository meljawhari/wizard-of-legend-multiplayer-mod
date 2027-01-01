#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ward-blows, ward-blows-versus (2 instances): each wizard sets down a ward, and one screen alone gives it a blow. Every kind of ward has its turn.
    //   host-hurts-<caster>    the host's loses a part of its health; the guest's must say the same
    //   guest-hits-<caster>    only the guest's is hit, by a blow that would break it: it stands on, whole, as on the host
    //   host-breaks-<caster>   the host's falls; the guest's must fall too
    //   outlives-its-wizard    the arena makes all wizards anew for each round, and a Chaos Ward stands on: here its wizard's body is taken from it on both screens. The host's throws, and the
    //                          guest's must throw too. Without the fix: in WardShots.cs let OwnerOf ask for the slot of the ward's parentObj (-1 if it is gone).
    // The number over it is the host's: critical blows on the host only, so that a number of the guest's own would be another one. A blow of the guest's
    // alone has none. Its spark comes with the host's word.
    // Each also looks whether a blow at the ground can still meet a ward at all (its AllyFloorContact and the layer of attack boxes): from the first
    // frame on that it stands, for the guest's can have fallen by the host's word before its own turn to be struck (2026-12-29_05-04-39).
    //   one-spark-<caster>     a ward, and one-spark-enemy (co-op) a knight: the guest's game is in slow motion as at a signature, the host's blow is shown by its word, and only then does
    //                          the guest's copy land it. It must be heard and seen once. Without the fix: in LateBlows.cs begin ShownByWord with "return;". Expected then: 2 sounds
    // Without the fix: in WardHealth.cs, Tick, begin with "return;": host-hurts-* and host-breaks-* fail. Appeared without AddMod and Tick without its
    // line for a guest: guest-hits-* fails. ThingHits.Number with "return true;" at the top: guest-hits-*; Show with "return;": the others.
    [Scenario("ward-blows")]
    [Scenario("ward-blows-versus")]
    internal sealed class WardBlowsProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", Blow = "WardBlowsTest";
        private const string HostHurts = "host-hurts", GuestHits = "guest-hits", HostBreaks = "host-breaks";
        private const string Outlives = "outlives", OneSpark = "one-spark", OnAnEnemy = "one-spark-enemy", Knight = "Knight", SparkWard = "UseEarthWard";
        private const float CopyAfterSec = 0.1f, Near = 1.5f, KnightSec = 1.5f; // CopyAfterSec: of the real time, once the host's blow is shown
        private const int Skill = 2, Part = 10, All = 99999, Said = 8;
        private const int AttackLayer = 29; // of 760 of the game's 789 attack boxes
        private const float LimitSec = 30f, StandsSec = 6f, HitAfterSec = 0.6f, LookSec = 0.5f; // it stands for 8 s
        private const float TapSec = 0.1f, RetrySec = 1f;

        private static readonly string[] Wards = { "UseFireWard", "UseWindWard", "UseEarthWard", "UseLightningWard", "UseWaterWard", "UseChaosWard" };
        private static readonly AccessTools.FieldRef<Ward, bool> IsOver = AccessTools.FieldRefAccess<Ward, bool>("destroyQueued");
        private static readonly AccessTools.FieldRef<Ward, Health> HealthOf = AccessTools.FieldRefAccess<Ward, Health>("health");
        private static readonly AccessTools.FieldRef<Ward, GameObject> GroundOf = AccessTools.FieldRefAccess<Ward, GameObject>("floorContactObj");

        private bool _cast, _held, _hit, _met, _ground;
        private int _whole, _numbers, _sparks;
        private float _releaseAt, _pressAt, _stoodAt = -1f, _hitAt = -1f;
        private string _seen = "";

        public WardBlowsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            InputCapture.SetScriptedProvider(Poll);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosWard), "CreateChaosCluster"), postfix: new HarmonyMethod(typeof(WardBlowsProof), nameof(Throws)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayWithDistAndSPR"), postfix: new HarmonyMethod(typeof(WardBlowsProof), nameof(Heard)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(HitSparkEmitter), "EmitSingle"), postfix: new HarmonyMethod(typeof(WardBlowsProof), nameof(Sparks)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Health), "AnnounceTakeDamageEvent"), prefix: new HarmonyMethod(typeof(WardBlowsProof), nameof(Counted)));
        }

        // Guest, one-spark: what this screen played and showed of blows at the one that is struck, whatever made it.
        private static Vector2? _struck;
        private static int _sounds, _seenSparks, _counted;
        private float _slowAt = -1f, _shownAt = -1f, _speed;
        private int _byWord;

        private static void Heard(string __0, Vector2 __1, bool __runOriginal)
        {
            if (__runOriginal && _struck is Vector2 at && __0 != HitEffects.CriticalSound && __0.StartsWith("Impact", StringComparison.Ordinal) && Vector2.Distance(at, __1) < Near) _sounds++;
        }

        private static void Counted(AttackInfo givenAtkInfo)
        {
            if (givenAtkInfo.skillID == Blow) _counted++;
        }

        private static void Sparks(Vector3 __2)
        {
            if (_struck is Vector2 at && Vector2.Distance(at, __2) < Near) _seenSparks++;
        }

        private static int _thrown; // by wards that have lost their wizard

        private static void Throws(ChaosWard __instance)
        {
            if (Body(__instance) == null) _thrown++;
        }

        private static readonly AccessTools.FieldRef<ChaosWard, GameObject?> Body = AccessTools.FieldRefAccess<ChaosWard, GameObject?>("parentObj");

        private static Ward? Standing => SceneThings.All<Ward>().FirstOrDefault(ward => !IsOver(ward));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Bell();
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            int nth = 0;
            foreach (int caster in new[] { 0, Guest })
                foreach (string who in new[] { HostHurts, GuestHits, HostBreaks })
                {
                    string ward = Wards[nth++]; // also counted on if this step is left out
                    yield return Only($"{who}-{NameOf(caster)}", () => Step(who, caster, ward));
                }
            foreach (int caster in new[] { 0, Guest }) yield return Only($"{OneSpark}-{NameOf(caster)}", () => Once($"{OneSpark}-{NameOf(caster)}", caster.ToString(), SparkWard));
            if (!Versus) yield return Only(OnAnEnemy, OnceOnAnEnemy);
            yield return Only(OutlivesIt, Outlast);
        }

        private IEnumerator OnceOnAnEnemy()
        {
            // The ward of the step before struck the knight too, on the guest's screen alone, and the host's word was taken for that blow.
            Order("arm", OneSpark, "-1", "0");
            yield return Until("no-ward-stands", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            var knight = Enemy.Spawn(Knight, Wizard(0).transform.position + 3f * Vector3.up, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            yield return Wait(KnightSec);
            knight.health.invulnerable = false;
            _target = knight;
            yield return Once(OnAnEnemy, "-1", knight.GetComponent<EnemyNetId>().Id.ToString());
            _target = null;
            if (knight != null) UnityEngine.Object.Destroy(knight.gameObject);
        }

        private Enemy? _target;

        // what: the ward's arcana, or the number of the enemy.
        private IEnumerator Once(string name, string slot, string what)
        {
            Order("arm", OneSpark, slot, what);
            yield return Until("armed", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order("go", OneSpark, slot, what);
            yield return Within(StandsSec, () => GuestSays() == "slow");
            var health = _target != null ? _target.health : Standing is Ward ward ? HealthOf(ward) : null;
            if (health != null) Blows(health);
            Order("struck", OneSpark, slot, what);
            yield return Within(StandsSec, () => GuestSays() != "" && GuestSays() != "slow");
            // sounds of the blow on the guest's screen, sparks, shown by the host's word, whether the own copy's blow counted, the speed of its game then
            string[] said = GuestSays().Split(' ');
            string seen = $"{GuestSays()} (sounds, sparks, by the host's word, the own copy's counted, speed of its game in %)";
            string problem = health == null || said.Length != 5 ? "nobody stood there on both screens, so nothing is tested"
                : said[2] != "1" ? "the host's blow was not shown by its word, so nothing is tested"
                : said[3] != "1" ? "the guest's blow did not count, so nothing is tested"
                : int.Parse(said[4]) > 50 ? "the slow motion was over, so nothing is tested"
                : said[0] != "1" || int.Parse(said[1]) > 1 ? "one blow was shown more than once" : "";
            if (problem == "") Test.Pass(name, seen);
            else Test.Fail(name, $"{problem}: {seen}");
        }

        private static void Blows(Health health) => health.TakeDamage(new AttackInfo
        {
            skillID = Blow, damage = 1, showDamageNumber = true, showDamageEffect = true, critDmgModifier = 1f, elementType = ElementType.Earth, subElementType = ElementType.Earth,
            attackerPosition = (Vector2)health.transform.position + Vector2.left,
        }, null);

        // The guest. In the real time: the game's stands nearly still.
        private void Slow(string what, string[] order, float now)
        {
            var health = int.TryParse(what, out int id) ? EnemyStateSync.EntityOf(id)?.health : Standing is Ward ward ? HealthOf(ward) : null;
            if (health == null || _seen != "") return;
            if (_slowAt < 0f)
            {
                if (order[1] != "go" || Time.time - _stoodAt < HitAfterSec) return;
                _slowAt = now;
                _struck = HitLooks.PlaceOf(health);
                _sounds = _seenSparks = 0;
                _byWord = ThingHits.ShownForHost + HitLooks.ShownForHost;
                Diagnostics.SyncRecorder.StepApart("the guest's game is in slow motion");
                TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
                Answer(order, "slow");
                return;
            }
            if (_shownAt < 0f)
            {
                if (ThingHits.ShownForHost + HitLooks.ShownForHost > _byWord) _shownAt = now;
                else if (now - _slowAt > StandsSec / 2f) _seen = "nothing";
            }
            else if (!_hit)
            {
                if (now - _shownAt < CopyAfterSec) return;
                _hit = true;
                _hitAt = now;
                _speed = Time.timeScale;
                _counted = 0;
                Blows(health);
                _met = _counted == 1;
            }
            else if (now - _hitAt >= LookSec)
                _seen = $"{_sounds} {_seenSparks} {ThingHits.ShownForHost + HitLooks.ShownForHost - _byWord} {(_met ? 1 : 0)} {Mathf.RoundToInt(100f * _speed)}";
            if (_seen != "") _struck = null;
        }

        private const string OutlivesIt = "outlives-its-wizard";
        public override Func<IEnumerable<string>> StepNames => () => new[] { 0, Guest }.SelectMany(caster => new[] { HostHurts, GuestHits, HostBreaks }.Select(who => $"{who}-{NameOf(caster)}")).Concat(new[] { 0, Guest }.Select(caster => $"{OneSpark}-{NameOf(caster)}")).Concat(Versus ? new string[0] : new[] { OnAnEnemy }).Concat(new[] { OutlivesIt });

        private IEnumerator Outlast()
        {
            Order("arm", Outlives, "0", "UseChaosWard");
            yield return Until("armed", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order("go", Outlives, "0", "UseChaosWard");
            yield return Within(StandsSec, () => _seen != "" && GuestSays() != "");
            // With a target in reach the host's throws by itself too, and the last of those can be on its way.
            string seen = $"clusters thrown: host {_seen}, guest {GuestSays()}";
            if (int.TryParse(_seen, out int here) && int.TryParse(GuestSays(), out int there) && here > 0 && there > 0) Test.Pass(OutlivesIt, seen);
            else Test.Fail(OutlivesIt, seen);
        }

        private IEnumerator Step(string who, int caster, string ward)
        {
            string slot = caster.ToString();
            Order("arm", who, slot, ward);
            yield return Until("armed", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order("go", who, slot, ward);
            yield return Within(StandsSec, () => _seen != "" && GuestSays() != "");
            string here = _seen, there = GuestSays();

            // whether it stands, its health, its health before, whether this screen's blow met it, whether a blow at the ground can,
            // how many numbers there were over it, the last one, and the blows shown by the host's word
            string[] a = here.Split(' '), b = there.Split(' ');
            string problem = a.Length != Said || b.Length != Said ? "it did not stand on both screens, so nothing is tested"
                : a[4] != "1" || b[4] != "1" ? "no attack box of the game touches it any more"
                : (who == GuestHits ? b : a)[3] != "1" ? "the blow did not meet it, so nothing is tested"
                : who == HostHurts && (a[0] != "1" || a[1] == a[2]) ? "the host's lost no part of its health, so nothing is tested"
                : who == HostBreaks && a[0] != "0" ? "the host's did not fall, so nothing is tested"
                : a[0] != b[0] ? "it stands on one screen only"
                : a[1] != b[1] ? "its health is another one"
                : who == GuestHits && a[1] != a[2] ? "the host's lost health of the guest's blow"
                : who == GuestHits && b[5] != "0" ? "the guest's has a number, and the host counted no blow"
                : who != GuestHits && a[5] != "1" ? "there was not one number over the host's, so nothing is tested"
                : who != GuestHits && !a[6].Contains("!") ? "the host's blow was no critical one, so the numbers could be alike by chance"
                : a[5] != b[5] || a[6] != b[6] ? "the number over it is another one"
                : who != GuestHits && b[7] != "1" ? "the host's blow did not show on the guest" : "";
            string name = $"{who}-{NameOf(caster)}", detail = $"{ward}: host {here}; guest {there} (stands, health, before, hit here, can be reached, numbers, the last one, blows shown by the host's word)";
            if (problem == "") Test.Pass(name, detail);
            else Test.Fail(name, $"{problem} ({detail})");
        }

        // -- Both copies -------------------------------------------------------------------------

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            string who = order[2], arcana = order[4];
            int caster = int.Parse(order[3]);
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _cast = _hit = _met = _ground = false;
                    _stoodAt = _hitAt = _slowAt = _shownAt = -1f;
                    _struck = null;
                    _seen = "";
                    _whole = 0;
                    _numbers = ThingHits.Shown;
                    _sparks = ThingHits.ShownForHost;
                    foreach (var old in SceneThings.All<Ward>()) old.DestroyWard();
                    if (caster == InputCapture.LocalSlot) Equip(arcana);
                }
                if (caster < 0)
                {
                    int enemy = int.Parse(arcana); // 0: nobody yet
                    if (SceneThings.All<Ward>().Length == 0 && (enemy == 0 || EnemyStateSync.EntityOf(enemy) != null)) Answer(order, "ready");
                    return;
                }
                if (!IsFree(Wizard(caster)) || !PlayerConfigSync.Is(Wizard(caster).assignedSkills[Skill], new RunArcana { Id = arcana }) || SceneThings.All<Ward>().Length > 0) return;
                Wizard(caster).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            var ward = Standing;
            if ((ward != null || caster < 0) && _stoodAt < 0f) _stoodAt = Time.time;
            _cast = caster == InputCapture.LocalSlot && _stoodAt < 0f;
            if (_stoodAt < 0f) return;
            if (who == OneSpark)
            {
                if (Test.IsHostRole) return;
                Slow(arcana, order, now);
                if (_seen != "") Answer(order, _seen);
                return;
            }
            if (who == Outlives)
            {
                Outlive(ward as ChaosWard, order);
                return;
            }
            if (!_hit && ward != null) LookAt(ward);
            if (!_hit && Time.time - _stoodAt >= HitAfterSec)
            {
                _hit = true;
                _hitAt = Time.time;
                if (ward != null) Strike(ward, who);
            }
            if (_hit && _seen == "" && Time.time - _hitAt >= LookSec)
                _seen = $"{(ward != null ? 1 : 0)} {(ward != null ? HealthOf(ward).CurrentHealthValue : 0)} {_whole} {(_met ? 1 : 0)} {(_ground ? 1 : 0)} "
                    + $"{ThingHits.Shown - _numbers} {(ThingHits.Shown > _numbers ? ThingHits.LastNumber : "-")} {ThingHits.ShownForHost - _sparks}";
            if (_seen != "") Answer(order, _seen);
        }

        private void Outlive(ChaosWard? ward, string[] order)
        {
            if (!_hit)
            {
                if (ward == null) return;
                _hit = true;
                _hitAt = Time.time;
                _thrown = 0;
                Body(ward) = null;
            }
            // The guest's has lost it too by then.
            if (Test.IsHostRole && !_met && ward != null && Time.time - _hitAt >= LookSec)
            {
                _met = true;
                Vector2 at = ward.transform.position;
                AccessTools.Method(typeof(ChaosWard), "CreateChaosCluster").Invoke(ward, new object[] { at, at + Vector2.right });
            }
            if (_seen == "" && Time.time - _hitAt >= 3f * LookSec) _seen = _thrown.ToString();
            if (_seen != "") Answer(order, _seen);
        }

        // In each frame until it is struck: it has its health only once its Start has run.
        private void LookAt(Ward ward)
        {
            var health = HealthOf(ward);
            var ground = GroundOf(ward);
            _whole = Math.Max(_whole, health.CurrentHealthValue);
            // As Attack.ExecuteAttack finds it: by the name of what it touches, whose parent has the health.
            _ground |= ground != null && ground.activeInHierarchy && ground.name == Globals.allyFCStr && ground.GetComponent<Collider2D>().enabled
                && !Physics2D.GetIgnoreLayerCollision(AttackLayer, ground.layer) && ground.transform.parent.GetComponent<Health>() == health && !health.invulnerable;
        }

        private void Strike(Ward ward, string who)
        {
            var health = HealthOf(ward);
            if (Test.IsHostRole == (who == GuestHits)) return;
            health.TakeDamage(new AttackInfo { skillID = Blow, damage = who == HostHurts ? Part : All, isCritical = Test.IsHostRole, showDamageNumber = true, showDamageEffect = true, critDmgModifier = 1f, attackerPosition = (Vector2)ward.transform.position + Vector2.up });
            _met = health.lastAttack is AttackInfo last && last.skillID == Blow; // the game notes it only once it counts
        }

        private static void Equip(string arcana)
        {
            var all = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(all, Skill, new RunArcana { Id = arcana });
            PlayerConfigSync.GiveArcana(Own, all, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            string button = InputCapture.GameplayActions[Skill];
            float now = Time.unscaledTime;
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(button);
            }
            else if (_held) state.HeldButtons.Add(button);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                _releaseAt = now + TapSec;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            return state;
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
