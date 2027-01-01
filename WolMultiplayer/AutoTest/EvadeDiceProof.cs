#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // evade-dice(-versus)   Somebody who evades half of all blows is struck by each wizard until it has evaded and been hit. What a wizard's own screen shows must be what the host's says.
    // At a knight in co-op, at the other wizard in versus. The screens' own dice are set against each other: the host's always say "evades" and the guest's "is hit", so only a number
    // that both share can agree.
    //   orb-<caster>    a Thunder Orb, which bursts at once at whom it touches, and flies on past somebody who evades it
    //   shot-<caster>   a fireball, which ends there
    //   blow-<caster>   a blow of the hand: known by its cast, for no thing carries it
    // Compared are the strikes at that one, in their order: "hit" or "evades". A friend's shot may wait for the host's word and pass where the host's was evaded, so of the host's casts
    // the hits count, and that each evade is heard at the target. The burst of an orb is a blow of its own and is left out.
    // Without the fix (EvadeDice.Number: "return own;" behind the lines of OwnDice): orb-guest, shot-guest, blow-guest and blow-host fail in both, "another outcome". The other two
    // fail only if a friend's shot does not wait for the word.
    // A strike that hits has to show on the guest at once as well, in the same call of the game: its own at anybody, and the host's blow of the hand at the knight. Without that
    // (EvadePushSync.InDoubt: "=> MayEvade(target);") orb-guest, shot-guest and blow-guest fail in both and blow-host in co-op, "shown only at the host's word".
    [Scenario("evade-dice")]
    [Scenario("evade-dice-versus")]
    internal sealed class EvadeDiceProof : SweepSession, IAutoTestScenario
    {
        private sealed class Kind
        {
            public string Name = "", Id = "";
            public int Slot;
            public float Away; // units
            public bool IsShot => Lands != "";
            public string Lands = ""; // the sound of a shot that hits: the burst of an orb
        }

        private static readonly Kind[] Kinds =
        {
            new Kind { Name = "orb", Id = "ThunderOrbBasic", Slot = 0, Away = 2.5f, Lands = "LightningBurst" },
            new Kind { Name = "shot", Id = "ShootFireball", Slot = 2, Away = 2.5f, Lands = "ImpactFire" },
            new Kind { Name = "blow", Id = "ShockTouchBasic", Slot = 0, Away = 1.1f },
        };

        private const string RoomScene = "IceBossLevel", Ready = "ready", Saw = "saw ", Nothing = "nothing", Hit = "hit", Evades = "evades", EvadeSound = "ImpactEvade";
        private const int LeastCasts = 3, MostCasts = 12, MostIdle = 6, Wrongs = 2;
        private const float LimitSec = 15f, AfterSec = 1.2f, TapSec = 0.1f, NearEnough = 0.3f, Chance = 0.5f, AtTarget = 1.5f, SamePlace = 0.3f;
        private const string EvadeId = "EvadeDiceProof";

        private readonly BoolVarStatMod _survive = new BoolVarStatMod(EvadeId, true, 0);
        private static EvadeDiceProof? _running;
        private BossRoomEventHandler? _room;
        private Enemy? _knight; // host
        private Kind _kind = Kinds[0];
        private int _caster = -1;
        private Vector2 _stood; // the target, as the cast began
        private bool _go, _pressed, _down;
        private float _releaseAt, _castAt = -1f;
        private readonly List<string> _strikes = new List<string>();
        private string _mine = "";
        private readonly List<Vector2> _evadesHeard = new List<Vector2>(); // where the sound of an evade came from
        private AttackInfo? _hit; // the last strike of the caster at the target that hit
        private int _atOnce, _late;

        public EvadeDiceProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            EvadeDice.OwnDice = test.IsHostRole ? 0f : 0.9999f;
            _running = this;
            var h = F4Patches.Harmony;
            h.Patch(AccessTools.Method(typeof(Attack), "EvadeAttack"), prefix: new HarmonyMethod(typeof(EvadeDiceProof), nameof(IsEvaded)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(Attack), "AnnounceCollisionEvent"), prefix: new HarmonyMethod(typeof(EvadeDiceProof), nameof(Touches)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(Health), "TakeDamage"), postfix: new HarmonyMethod(typeof(EvadeDiceProof), nameof(Lands)) { priority = Priority.Last });
            h.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), prefix: new HarmonyMethod(typeof(EvadeDiceProof), nameof(Sounds)) { priority = Priority.First });
            InputCapture.SetScriptedProvider(Poll);
        }

        // On the guest a shot of the host's may touch nobody by itself: the orb of a friend asks first, and a hit on a wizard is the host's word. What its player gets to see
        // and hear there is the landing at the target, and that is asked for (evade-dice 2026-12-30_19-05-56: "nothing", with spark, sound and stagger 7 to 30 ms after the host's).
        // From where the target stood as the cast began: a knight that the host's fireball threw back is 2.6 units further on the guest's screen before the landing is shown, at the old
        // place (2026-12-30_19-47-24: 180 ms after the host's; the step looked where the knight was by then and saw "nothing"). An evade has its own sound, there too.
        private bool ByWhatIsShown => InputCapture.LocalSlot != 0 && _caster == 0 && _kind.IsShot;

        private static void Sounds(string __0, Vector2? __1, Transform? __2)
        {
            var step = _running;
            if (step == null || !step._go || __0 != step._kind.Lands && __0 != EvadeSound) return;
            Vector2? at = __2 != null ? (Vector2)__2.position : __1;
            if (!at.HasValue) return;
            if (__0 == EvadeSound) step._evadesHeard.Add(at.Value);
            // The sound of an evade is where the shot was as it reached the target, up to two units before its middle; nothing else is evaded in this step.
            if (step.ByWhatIsShown && (__0 == EvadeSound || Vector2.Distance(at.Value, step._stood) <= AtTarget)) step._strikes.Add(__0 == EvadeSound ? Evades : Hit);
        }

        private static readonly AccessTools.FieldRef<Attack, Health> TargetOf = AccessTools.FieldRefAccess<Attack, Health>("targetHealth");

        private static void IsEvaded(Attack __instance) => _running?.Note(__instance, Evades);
        private static void Touches(Attack __instance)
        {
            var step = _running;
            if (step != null && step.Note(__instance, Hit)) step._hit = InfoOf(__instance);
        }

        private static readonly AccessTools.FieldRef<Attack, AttackInfo> InfoOf = AccessTools.FieldRefAccess<Attack, AttackInfo>("onHitAtkInfo");

        // The game's call does not run for a hit that waits for the host's word.
        private static void Lands(AttackInfo givenAttackInfo, bool __runOriginal)
        {
            var step = _running;
            if (step == null || step._hit == null || !ReferenceEquals(givenAttackInfo, step._hit)) return;
            step._hit = null;
            if (__runOriginal) step._atOnce++;
            else step._late++;
        }

        private bool Note(Attack attack, string how)
        {
            if (!_go || _caster < 0 || ByWhatIsShown || attack.atkInfo == null || !ReferenceEquals(attack.atkInfo.entity, Wizard(_caster))) return false;
            var target = TargetOf(attack);
            if (target == null || !ReferenceEquals(target.entityScript, Target())) return false;
            if (_kind.IsShot && attack.GetComponentInParent<Projectile>() == null) return false;
            _strikes.Add(how);
            return true;
        }

        private Entity? Target()
        {
            if (Versus) return Wizard(1 - _caster);
            if (Test.IsHostRole) return _knight;
            return EnemyStateSync.Puppets.FirstOrDefault(p => p.Entity is Knight && !p.HostDead)?.Entity;
        }

        private static string NameOfStep(Kind kind, int caster) => kind.Name + "-" + NameOf(caster);

        public override Func<IEnumerable<string>> StepNames => () => Kinds.SelectMany(kind => new[] { Guest, 0 }.Select(caster => NameOfStep(kind, caster)));

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => _room != null && Party().All(slot => IsFree(Wizard(slot))));
            Vector2 middle = Versus ? (Vector2)(Wizard(0).transform.position + Wizard(Guest).transform.position) / 2f : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
            middle = SpellSweepProof.OpenPlace(middle);
            if (!Versus)
            {
                _knight = Enemy.Spawn("Knight", middle, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(_knight);
                yield return Within(2f, () => EnemyStateSync.HasId(_knight!));
            }
            foreach (var kind in Kinds)
                foreach (int caster in new[] { Guest, 0 })
                    yield return Only(NameOfStep(kind, caster), () => Step(kind, caster, middle));
        }

        private IEnumerator Step(Kind kind, int caster, Vector2 middle)
        {
            string name = NameOfStep(kind, caster), slot = caster.ToString(CultureInfo.InvariantCulture), number = Array.IndexOf(Kinds, kind).ToString(CultureInfo.InvariantCulture);
            var wrong = new List<string>();
            var all = new List<string>();
            int idle = 0, hits = 0, evades = 0, atOnce = 0;
            bool showsAtOnce = caster == Guest || !kind.IsShot && !Versus; // a friend's shot is judged by its landing, and a hit on the own wizard is the host's word
            Vector2 from = middle + kind.Away / 2f * Vector2.left, to = middle + kind.Away / 2f * Vector2.right;
            for (int cast = 1; cast <= MostCasts + idle && wrong.Count < Wrongs && (hits == 0 || evades == 0 || cast - idle <= LeastCasts); cast++)
            {
                HostPlaces.Put(Wizard(caster), from);
                if (Versus) HostPlaces.Put(Wizard(1 - caster), to);
                else
                {
                    HostPlaces.Put(Wizard(1 - caster), middle + 3f * Vector2.up);
                    EnemyKept.Still(_knight!, true);
                    EnemyPlaces.Put(_knight!, to);
                }
                string count = cast.ToString(CultureInfo.InvariantCulture);
                Order("arm", slot, number, count);
                yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
                Order("go", slot, number, count);
                yield return Within(LimitSec, () => _mine != "" && GuestSays().StartsWith(Saw, StringComparison.Ordinal));
                string host = _mine == "" ? "" : _mine.Substring(Saw.Length), guest = GuestSays().StartsWith(Saw, StringComparison.Ordinal) ? GuestSays().Substring(Saw.Length) : "";
                string[] parts = guest.Split('+'); // what it saw, and how many of the hits showed at once and later
                guest = parts[0];
                int shown = parts.Length == 4 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 0, late = parts.Length == 4 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : 0;
                all.Add($"{host}/{guest}");
                string heard = Heard(), there = parts.Length == 4 ? parts[3] : "";
                if (_evadesHeard.Count > 0 && there != "" && !AllAtOnePlace(there)) wrong.Add($"cast {cast}: the evade was heard at {heard} on the host and at {there} on the guest");
                if (host == "" || guest == "" || host == Nothing)
                {
                    if (idle++ < MostIdle) continue;
                    wrong.Add("nothing was tested: the host's struck nobody, or a screen did not answer. Look at the step first, not at the mod");
                    break;
                }
                if (host.Contains(Hit)) hits++;
                if (host.Contains(Evades)) evades++;
                atOnce += shown;
                if (showsAtOnce && late > 0) wrong.Add($"cast {cast}: {late} hits were shown only at the host's word");
                if (caster == 0 ? HitsOf(host) != HitsOf(guest) || kind.IsShot && EvadeUnheard(host, guest) : host != guest) wrong.Add($"cast {cast}: another outcome, the host's {host}, the guest's {guest}");
            }
            if (!Versus) EnemyKept.Still(_knight!, false);
            // Only if the host's struck somebody and somebody evaded it too can the screens have differed in both ways.
            int judged = wrong.Count > 0 || hits > 0 && evades > 0 ? all.Count - idle : 0;
            if (showsAtOnce && wrong.Count == 0 && judged > 0 && atOnce == 0) wrong.Add("no hit of the guest's screen was seen to land");
            string faults = wrong.Count > 0 ? ": " + string.Join("; ", wrong.ToArray()) : "";
            Test.None(name, wrong.Count, judged, $"casts had another outcome on the guest ({hits} with a hit and {evades} with an evade on the host, {atOnce} hits shown at once on the guest; {string.Join(" ", all.ToArray())}){faults}");
        }

        // The other way round it says nothing: the burst of an orb that landed can be evaded in its turn, which is heard on the guest's screen but is no strike of the orb.
        private static bool EvadeUnheard(string host, string guest) => host.Contains(Evades) && !guest.Contains(Evades);

        private string Heard() => string.Join(";", _evadesHeard.Select(at => at.x.ToString("F2", CultureInfo.InvariantCulture) + ":" + at.y.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        // Each that the guest heard is one of the host's. How many there are is asked elsewhere.
        private bool AllAtOnePlace(string there) => there.Split(';').Select(place => place.Split(':').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray())
            .All(place => _evadesHeard.Any(at => Vector2.Distance(at, new Vector2(place[0], place[1])) <= SamePlace));

        private static int HitsOf(string strikes) => strikes.Split(',').Count(s => s == Hit);

        // -- Both --------------------------------------------------------------------------------

        public new void Tick(float now)
        {
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (order.Length < 5 || Wizard(0) == null || Wizard(Guest) == null) return;
            _caster = int.Parse(order[2], CultureInfo.InvariantCulture);
            _kind = Kinds[int.Parse(order[3], CultureInfo.InvariantCulture)];
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            KeepKnightsAlive(_survive, true);
            var target = Target();
            if (target == null) return;
            foreach (int slot in new[] { 0, Guest }) MayEvade(Wizard(slot), ReferenceEquals(Wizard(slot), target));
            MayEvade(target, true);
            if (order[1] == "arm")
            {
                var wizard = Wizard(_caster);
                var wanted = new RunArcana { Id = _kind.Id };
                if (isNew)
                {
                    _go = _pressed = false;
                    _mine = "";
                    if (wizard == Own && !PlayerConfigSync.Is(wizard.assignedSkills[_kind.Slot], wanted)) Equip(wanted, _kind.Slot);
                }
                Vector2 apart = target.transform.position - wizard.transform.position;
                if (Vector2.Distance(apart, _kind.Away * Vector2.right) > NearEnough || !PlayerConfigSync.Is(wizard.assignedSkills[_kind.Slot], wanted)) return;
                if (!IsFree(Wizard(0)) || !IsFree(Wizard(Guest)) || SceneThings.All<Projectile>().Any(shot => ReferenceEquals(shot.parentEntity, wizard) && shot.enabled)) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, Ready);
                return;
            }
            if (isNew)
            {
                _strikes.Clear();
                _evadesHeard.Clear();
                _hit = null;
                _atOnce = _late = 0;
                _stood = target.transform.position;
                _castAt = -1f;
                _go = true;
            }
            if (_castAt < 0f && (_strikes.Count > 0 || Wizard(_caster).fsm.currentState is Player.SkillState)) _castAt = now;
            if (_castAt < 0f || now - _castAt < AfterSec || _mine != "") return;
            _mine = Saw + (_strikes.Count == 0 ? Nothing : string.Join(",", _strikes.ToArray()));
            Answer(order, _mine + "+" + _atOnce.ToString(CultureInfo.InvariantCulture) + "+" + _late.ToString(CultureInfo.InvariantCulture) + "+" + Heard());
        }

        private static void MayEvade(Entity one, bool on)
        {
            var stat = one.health.evadeStat;
            if (stat.GetModIndex(EvadeId) >= 0 == on) return;
            if (on) stat.AddMod(new NumVarStatMod(EvadeId, Chance, 10, VarStatModType.Additive, false));
            else stat.RemoveMod(EvadeId);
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
            float now = Time.unscaledTime;
            var state = new InputState { AimVector = Vector3.right };
            string button = InputCapture.GameplayActions[_kind.Slot];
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

        protected override void Judge(bool isHost)
        {
            EvadeDice.OwnDice = null;
            _running = null;
        }
    }
}
#endif
