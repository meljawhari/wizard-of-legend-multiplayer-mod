#if DEBUG
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // cast-cut / cast-cut-versus: the host's wizard throws its axe and is hit in the next moment. On the guest the
    // copy plays the throw at a fifth of the speed, so the news of the hit comes before it has thrown by itself (on a
    // busy computer it is behind by a few milliseconds, with the same result). The guest must still see the axe: the
    // host threw it, and it hurts there.
    [Scenario("cast-cut", -1)]
    [Scenario("cast-cut-versus", 2)]
    internal sealed class CastCutProof : HubScenario
    {
        private const string Button = "Skill2", Axe = "UseEarthAxe";
        private const int AxeSlot = 2; // of the arcana: what Button casts
        private const float CastAt = 2f, DoneAt = 8f, Slowed = 0.2f;

        private float _from;
        private bool _pressed, _released, _hit, _cast, _slowed, _axe, _hurt;

        public CastCutProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2) { }

        protected override void Begin(float now)
        {
            _from = now;
            // The loadout of the test has no axe: the host's wizard gets it, on every screen.
            GameController.playerScripts[0].AssignSkillSlot(AxeSlot, Axe, false, false);
        }

        protected override void Drive(InputState state)
        {
            if (!IsHost || Time.unscaledTime - _from < CastAt || _released) return;
            if (!_pressed)
            {
                _pressed = true;
                state.PressedButtons.Add(Button);
                state.HeldButtons.Add(Button);
            }
            else
            {
                _released = true;
                state.ReleasedButtons.Add(Button);
            }
        }

        protected override bool Act(float now)
        {
            var thrower = GameController.playerScripts[0];
            bool throwing = thrower.fsm.currentState is Player.UseEarthAxe;
            _cast |= throwing;
            _hurt |= _cast && thrower.fsm.currentStateName == "Hurt";
            if (IsHost)
            {
                if (!_hit && thrower.fsm.currentState is Player.UseEarthAxe state && state.skillExecuted)
                {
                    _hit = true;
                    var by = GameController.playerScripts[1];
                    thrower.health.invulnerable = false;
                    thrower.health.TakeDamage(new AttackInfo
                    {
                        entity = by, skillID = "CastCut", damage = 1, canHitStun = true,
                        hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
                    }, by);
                }
            }
            else
            {
                if (throwing) thrower.anim.speed = Slowed;
                else if (_slowed) thrower.anim.speed = 1f;
                if (throwing != _slowed) SyncRecorder.CastSlowed(0, _slowed = throwing);
                _axe |= SceneThings.All<EarthAxe>().Length > 0;
            }
            if (now - _from < DoneAt) return false;

            var held = thrower.assignedSkills[AxeSlot];
            Check("cast-and-cut", _cast && _hurt, $"cast={_cast} hurt={_hurt} holds={(held != null ? held.skillID : "nothing")}");
            if (!IsHost)
                Check("cut-cast-still-throws", _axe, _axe ? "the axe was thrown here too"
                    : _cast ? "the host's wizard cast here, but this screen never had an axe" : "the host's wizard never cast here");
            return true;
        }
    }

    // cast-back / cast-back-versus: the other way round. A guest throws its axe, and on the host its wizard is hit before it has
    // thrown (there it moves at a tenth of the speed). The guest has seen its axe by then: it must be gone with the blow.
    // Without the fix it went on and struck twice more, through enemies that it did not hurt.
    // cast-back-sword: the same with Lightning Sword. In versus the way is the same as for the axe.
    // cast-back-flak: a shot that has already made something by then: the blow comes as soon as the guest sees it (after a fixed 0.4 s the shot still flew). The field of Flak Field stayed and struck on guests alone.
    // cast-back-flak-early: that shot still flies on the guest (the test lets it hang there) as the word comes. The game opens the field whenever the shot ends, so also when it is
    // taken back. Without the line at the end of ShotTakeBack.Finish: "no-field" fails.
    // cast-back-dragon: Dragon Grade, which works in steps and keeps its dragon in no field. Without CutBefore "taken-back" fails: the dragon comes down on the guest alone.
    // Its opening and its roar begin with it: without RefusedSounds.GoesOut ("return;") "sounds-end" fails.
    // cast-back-anchor: the same with Thunder Anchor, of those that say at once that their work is done.
    // cast-back-ball, cast-back-lance: shots that begin in the hand. The host's wizard is hit while it still holds its own, and drops it, and the guest has thrown its by then.
    // The blow comes as soon as the guest has thrown: 0.6 s after the cast had begun, the guest's lance had hit the wall 0.1 s before the blow (2026-12-29_14-15-26), and nothing was tested.
    // "in-flight" fails then: what is taken back has to be there still.
    // Without the fix the host's word counted the one that it dropped, and the guest's flew on: in LateShots.cs, Dropped, begin with "return;": "taken-back" fails.
    // cast-back-seekers, -minions (and -versus): helpers. Without UseSeekers and UseBaseMinion in CutBefore.AtOnce "taken-back" fails: they stay for two seconds, until WizardHelpers gives them up.
    // cast-back-storm, -storm-versus: an arcana that does its work in a coroutine, which a blow does not stop. Without UseChaosSwordStorm in CutBefore.AtOnce
    // "taken-back" fails: the swords go on falling, on the guest alone. The host's wizard holds its work back until the blow has come: its storm began 20 ms after the cast, however slowly
    // the picture ran, so it rained rightly on both screens and nothing was tested (2026-12-30_10-54-54, "cut-before-the-throw" thrown=True).
    // cast-back-lancers (and -versus): Phantom Lancers come with a portal, a burst of lightning and one of chaos each, and a roar. All of it must go with them.
    // Without RefusedLooks.GoesOut ("return;") "looks-end" fails, without RefusedSounds.WorkNeverCame ("return;") "roar-ends".
    // cast-back-arc: the guest's Water Arc is taken back before its splash is due, 0.1 s after it was made. Without RefusedLooks.CameWith ("return;") "no-splash" fails.
    // cast-back-water (and the five after it, each with -versus): package AFTERBLOW. The host's wizard still holds its ball of water, and the guest has thrown its own: that ends with the
    // drops and the sound of a ball that ends in the hand. Without the second GoOut of LateShots.EndCast: "ends-as-there" fails.
    // cast-back-hammer: the guest's wizard has its hammer already, the host's not yet. Without HeldShots.LetGo ("return;") "no-burst" fails: the game ends the hammer, and it bursts.
    // cast-back-swords: the guest's ice sword has swung, the host's not. Without the row of UseIceChargeSwordBasic in CastThings.Makers "taken-back" and "no-burst" fail,
    // and without swordsBreak in LateShots.EndCast "ends-as-there" fails: it vanishes without splinters.
    // cast-back-spinner: the host has not met the press at all when the blow comes, and the guest's wizard is out of its cast. Without LateShots.TakeNeverBegun ("return false;")
    // "taken-back" fails: the spinner goes round the guest's wizard alone.
    // cast-back-nova: the host's nova is still charging, the guest's has begun to strike. Without the line with HeldShots.NeverSetOff in LateShots.EndCast "taken-back" fails.
    // It strikes a practice dummy of the hub, or the host's wizard in versus: the sparks of that blow, which the guest's screen shows at once, go with the nova (clear-view-versus-4p
    // 2027-01-02_05-06-31, 50.1 and 73.7 s). Without them in RefusedLooks.Note ("if (false && effect is ParticleEffect") "sparks-go" fails.
    // cast-back-combo: the host's fist of a Blazing Combo is in the hand, the guest's has flown. Without its row in HeldShots.Droppers "taken-back" fails.
    // cast-back-ball-bent-versus: the host's wizard has a magnetic sphere around it, and the guest throws its ball within it: the sphere takes the ball from its wizard, before the
    // blow is known. Without SameShot.IsStill ("active && itsMakers") "taken-back" fails: the ball flies on for the guest alone. In versus only: the game's sphere leaves a friend's shots alone.
    [Scenario("cast-back-nova", Nova)]
    [Scenario("cast-back-nova-versus", Nova + 1)]
    [Scenario("cast-back-combo", Combo)]
    [Scenario("cast-back-combo-versus", Combo + 1)]
    [Scenario("cast-back-water", Water)]
    [Scenario("cast-back-water-versus", Water + 1)]
    // cast-back-cooling (and -versus): the upgraded Aqua Cooling works on the guest, and the host's wizard is hit before it. Without RefusedLooks.WorkNeverCame ("return;") "looks-end" fails, without
    // RefusedCasts.GiveBack ("return;") "cooldowns-back": of two arcana that rest, one for long and one that the cooling makes ready.
    [Scenario("cast-back-cooling", Cooling)]
    [Scenario("cast-back-cooling-versus", Cooling + 1)]
    // cast-back-cooling-lost (and -versus): the same, and the relic that takes an arcana with a blow takes the cooling with this one. Without AttackDice.CastBy ("return wizard.assignedSkills[skill];")
    // "taken-back" and "cooldowns-back" fail: the button has no arcana any more as the word of the blow is here, and the cooling goes on for 4 s.
    [Scenario("cast-back-cooling-lost", Lost)]
    [Scenario("cast-back-cooling-lost-versus", Lost + 1)]
    // cast-back-whirl (and -versus): Tornado Kick, which says that its work is done as it begins and makes its whirl a frame later. The host's wizard is hit in between, the guests have the whirl.
    // Without SwingWays.HasWorked ("HasActed(cast)" for all) "taken-back" fails: it stands on for a second. Without the row in QuietEnds "ends-quietly": its end sounds on that screen alone.
    [Scenario("cast-back-whirl", Whirl)]
    [Scenario("cast-back-whirl-versus", Whirl + 1)]
    [Scenario("cast-back-hammer", Hammer)]
    [Scenario("cast-back-hammer-versus", Hammer + 1)]
    [Scenario("cast-back-swords", Swords)]
    [Scenario("cast-back-swords-versus", Swords + 1)]
    [Scenario("cast-back-spinner", Spinner)]
    [Scenario("cast-back-spinner-versus", Spinner + 1)]
    // cast-back-arrows (and -versus): Multi Shot. The host's arrows still hang in the air as the blow comes (the test holds them there), and break; the guest's have just shot off, and one of
    // them has drawn its trail. Without RefusedLooks.ArrowGoes ("return;") "looks-end" fails. cast-back-ball asks the same of the burst with which a fire ball is thrown (BallGoes).
    // cast-back-rock (and -versus): Throw Boulder. The host's wizard still has its rock over the ground, the guest's has thrown it with a puff of air. Without RefusedLooks.RockGoes ("return;") "looks-end" fails.
    [Scenario("cast-back", -1)]
    [Scenario("cast-back-versus", 2)]
    [Scenario("cast-back-sword", Sword)]
    [Scenario("cast-back-dragon", Dragon)]
    [Scenario("cast-back-anchor", Anchor)]
    [Scenario("cast-back-flak", Flak)]
    [Scenario("cast-back-flak-early", FlakEarly)]
    [Scenario("cast-back-ball", FromTheHand)]
    [Scenario("cast-back-ball-bent-versus", BentVersus)]
    [Scenario("cast-back-lance", Lance)]
    [Scenario("cast-back-seekers", Seekers)]
    [Scenario("cast-back-seekers-versus", SeekersVersus)]
    [Scenario("cast-back-minions", Minions)]
    [Scenario("cast-back-minions-versus", MinionsVersus)]
    [Scenario("cast-back-storm", Storm)]
    [Scenario("cast-back-storm-versus", StormVersus)]
    [Scenario("cast-back-lancers", Lancers)]
    [Scenario("cast-back-lancers-versus", LancersVersus)]
    [Scenario("cast-back-arc", Arc)]
    [Scenario("cast-back-arrows", Arrows)]
    [Scenario("cast-back-arrows-versus", ArrowsVersus)]
    [Scenario("cast-back-rock", Rock)]
    [Scenario("cast-back-rock-versus", RockVersus)]
    internal sealed class CastBackProof : HubScenario
    {
        private const string Splash = "WaterHitSmallEffect";
        private readonly bool _isArc;
        private bool _splashed;
        private const int Water = 61, Hammer = 63, Swords = 65, Spinner = 67, Nova = 69, Combo = 71, Cooling = 73, Whirl = 75, Lost = 77; // the next one is each in versus
        private const int Sword = 10, Flak = 11, FlakEarly = 12, Dragon = 13, Anchor = 14, FromTheHand = 15, Lance = 16, Seekers = 17, Minions = 18, SeekersVersus = 19, MinionsVersus = 20,
            Storm = 21, StormVersus = 22, Lancers = 41, LancersVersus = 42, Arc = 43, Arrows = 44, ArrowsVersus = 45, Rock = 46, RockVersus = 47, BentVersus = 48;
        private const string Portal = "ChaosPortal", Trail = "WindTrail", ThrowBurst = "FireBurst";
        private const int PartsOfALancer = 3; // portal, lightning, chaos
        private const int AxeSlot = 2, Thrower = 1, FramesOfTheWord = 2; // it goes out as the word comes, before this looks
        private const float CastAt = 2f, GoneWithin = 0.1f, DoneAt = 8f, Slowed = 0.1f,
            SlowedForField = 0.02f, OpensWithin = 3f; // the shot flies for longer than a cast at a tenth of the speed takes

        private float _from, _enteredAt, _hurtAt, _longest;
        private bool _pressed, _released, _hit, _cast, _slowed, _seen, _executed, _thrown;
        private readonly string _arcana;
        private readonly System.Type _thing;
        private readonly bool _isMadeByAShot, _hangs, _byRefusal, _fromTheHand, _helps, _inSteps;
        private static CastBackProof? _running;
        private int _hung;
        private const string Sphere = "UseMagSphere";
        private const float SphereAt = 1f;
        // The sphere reaches 5 units (MagSphere.invertedRadius). 1.2 units beside it the ball hit the sphere's own wizard in the step after it had been taken, and nothing was tested
        // (2026-12-30_19-48-21, 16.7 s).
        private const float BesideIt = 3f;
        private const string TakenHere = "a magnetic sphere takes a ball that only this screen threw";
        private static bool _sphereSeen, _ballTaken;
        private readonly bool _isBent;
        private bool _spherePressed, _sphereReleased;
        private readonly float _hitAfter;
        private readonly int _new, _place;  // Water to Combo, or 0; the place of the arcana
        private readonly string _button;
        private int _bursts, _drops, _broken;
        private readonly List<KeyValuePair<Component, int>> _made = new List<KeyValuePair<Component, int>>(); // bursts, and the frame of each
        private readonly bool _waitsForField;
        private readonly StageFile _guestSays = new StageFile("cast-back-guest"); // "open": it sees the field. "thrown": its shot has left the hand
        private int _thereFrame = -1, _framesGone = -1; // when the thing was there last, and for how many frames it had not been as the blow came
        private int _quietBefore, _madeBefore, _backBefore, _soundsBefore, _looksBefore, _laterBefore, _roarsBefore;
        private readonly bool _isVolley, _isRock, _loses;
        private Player.SkillState? _cooling; // its wizard may lose it
        private float _chanceBefore;
        private bool _portals; // seen before the blow
        private float _portalsAfter; // for how long after it

        public CastBackProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2 || menuIndex == SeekersVersus || menuIndex == MinionsVersus || menuIndex == StormVersus || menuIndex == LancersVersus || menuIndex == ArrowsVersus || menuIndex == RockVersus || menuIndex == BentVersus || menuIndex > Water && (menuIndex - Water) % 2 == 1)
        {
            _new = menuIndex < Water ? 0 : menuIndex - (menuIndex - Water) % 2;
            _loses = _new == Lost;
            if (_loses) _new = Cooling;
            _place = _new == Swords || _new == Spinner || menuIndex == Arc ? 0 : 2;
            _button = "Skill" + _place;
            _hangs = menuIndex == FlakEarly;
            _isBent = menuIndex == BentVersus;
            if (_isBent) menuIndex = FromTheHand;
            _isArc = menuIndex == Arc;
            _helps = menuIndex >= Seekers && menuIndex <= MinionsVersus || menuIndex >= Lancers && menuIndex <= Arc;
            _inSteps = menuIndex == Storm || menuIndex == StormVersus;
            _byRefusal = menuIndex == Dragon || menuIndex == Anchor || _helps && !_isArc;
            _isMadeByAShot = menuIndex == Flak || _hangs;
            _isVolley = menuIndex == Arrows || menuIndex == ArrowsVersus;
            _isRock = menuIndex == Rock || menuIndex == RockVersus;
            _fromTheHand = menuIndex == FromTheHand || menuIndex == Lance || _isVolley || _isRock || _new == Water || _new == Nova || _new == Combo;
            _waitsForField = menuIndex == Flak || _new == Cooling || _new == Hammer || _new == Swords || _new == Spinner || _new == Whirl;
            _hitAfter = _hangs ? 0.4f : 0.2f;
            if (host.IsHostRole) _guestSays.Clear();
            _arcana = menuIndex == FromTheHand ? "ShootFireball" : menuIndex == Lance ? "ThrowIceLance" : _isMadeByAShot ? "UseFlakField" : menuIndex == Sword ? "UseLightningSword" : menuIndex == Dragon ? "UseDragonGrade" : menuIndex == Anchor ? "UseThunderAnchor" : "UseEarthAxe";
            _thing = menuIndex == FromTheHand ? typeof(Fireball) : menuIndex == Lance ? typeof(IceLance) : _isMadeByAShot ? typeof(FlakField) : menuIndex == Sword ? typeof(LightningSword) : menuIndex == Dragon ? typeof(DragonGrade) : menuIndex == Anchor ? typeof(ThunderAnchor) : typeof(EarthAxe);
            if (_inSteps) _arcana = "UseChaosSwordStorm";
            if (_new != 0)
            {
                _arcana = _new == Whirl ? "UseTornadoKick" : _new == Cooling ? "UseAquaCooling" : _new == Water ? "UseWaterBall" : _new == Hammer ? "UseHammerThrow" : _new == Swords ? "UseIceChargeSwordBasic" : _new == Nova ? "UseShockNova" : _new == Combo ? "UseBlazingCombo" : "AirSpinBasic";
                _thing = _new == Whirl ? typeof(TornadoKickBase) : _new == Water ? typeof(WaterBallProjectile) : _new == Hammer ? typeof(EarthHammer) : _new == Swords ? typeof(IceChargeSword) : _new == Nova ? typeof(ShockNova) : _new == Combo ? typeof(BlazingComboProjectile) : typeof(AirSpinner);
            }
            if (_isVolley)
            {
                _arcana = "MultiShot";
                _thing = typeof(MultiShotArrow);
            }
            if (_isRock)
            {
                _arcana = "UseThrowBoulder";
                _thing = typeof(Boulder);
            }
            if (!_helps) return;
            bool seekers = menuIndex == Seekers || menuIndex == SeekersVersus;
            _arcana = seekers ? "UseThunderSeekers" : "UseLightningMinion";
            _thing = seekers ? typeof(ThunderSeeker) : typeof(LightningMinion);
            if (menuIndex < Lancers || menuIndex > Arc) return;
            if (_isArc)
            {
                _arcana = "WaterArcBasic";
                _thing = typeof(WaterArcProjectile);
                return;
            }
            _arcana = "UsePhantomLancers";
            _thing = typeof(PhantomLancer);
        }

        // The shot itself is counted, not what it makes.
        private const int StrokesOfANova = 8;
        private const float StruckAt = 1.5f; // well within the nova, and beside what it strikes
        // The word at the nova's first stroke came 9 ms later, before the next step of the physics in which it strikes somebody (2027-01-02_05-38-33).
        private const float StrikesWithin = 0.4f;
        private const string Sparks = "LightningHitEffect";
        private int _sparksBefore;

        private int Made => _new == Nova || _new == Whirl ? RefusedThings.Made[Thrower] : _isMadeByAShot || _fromTheHand || _new == Hammer ? LateShots.Made[Thrower] : _byRefusal ? RefusedThings.Made[Thrower] : LateShots.ThingsMade[Thrower];
        private int Back => _new == Nova || _new == Whirl ? RefusedThings.TakenBack[Thrower] : _isMadeByAShot || _fromTheHand || _new == Hammer || _new == Spinner || _isArc ? LateShots.TakenBack[Thrower] : _byRefusal ? RefusedThings.TakenBack[Thrower] : LateShots.ThingsTakenBack[Thrower];

        protected override void Begin(float now)
        {
            _from = now;
            GameController.playerScripts[Thrower].AssignSkillSlot(_place, _arcana, false, false);
            if (_new == Cooling)
            {
                // Only the upgraded one cools as it begins; the plain one with the last blow of a basic combo (UseAquaCooling.SetBuffStatus, OnSkillUse).
                GameController.playerScripts[Thrower].assignedSkills[_place].SetEmpowered(true, new BoolVarStatMod("CastBackCooling", true, 10));
                if (!IsHost) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseAquaCooling), "LowerEquippedCDs"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Cools)) { priority = Priority.First },
                    postfix: new HarmonyMethod(typeof(CastBackProof), nameof(HasCooled)) { priority = Priority.Last });
                _cooling = GameController.playerScripts[Thrower].assignedSkills[_place];
                if (_loses)
                {
                    GameController.playerScripts[Thrower].inventory.AddItem(LoseArcanaRelicOnHurtChance.staticID, false, true);
                    _chanceBefore = (float)StealChance.GetValue(null);
                    StealChance.SetValue(null, 0f);
                    if (IsHost) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), "GetRandomStandardSkill"), postfix: new HarmonyMethod(typeof(CastBackProof), nameof(TakesTheCooling)));
                    if (IsHost) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Inventory), "GetRandomItem"), postfix: new HarmonyMethod(typeof(CastBackProof), nameof(TakesNoRelic)));
                }
                // Two that rest. The plain dash and the signature have no such cooldown.
                GameController.playerScripts[Thrower].AssignSkillSlot(1, "FireDash", false, false);
                GameController.playerScripts[Thrower].AssignSkillSlot(3, "UseShockNova", false, false);
            }
            if (_isBent)
            {
                GameController.playerScripts[0].AssignSkillSlot(_place, Sphere, false, false);
                _sphereSeen = _ballTaken = false;
                if (!IsHost) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(MagSphere), "HandleBiasMoveVector"), postfix: new HarmonyMethod(typeof(CastBackProof), nameof(Takes)));
                if (IsHost) HostPlaces.Put(GameController.playerScripts[Thrower], (Vector2)GameController.playerScripts[0].transform.position + Vector2.right * BesideIt);
            }
            if (_new == Nova && IsHost)
            {
                var beside = Host.ScenarioName.EndsWith("-versus", System.StringComparison.Ordinal) ? (Component)GameController.playerScripts[0] : SceneThings.All<TrainingDummy>().FirstOrDefault(one => one.gameObject.activeInHierarchy);
                if (beside != null) HostPlaces.Put(GameController.playerScripts[Thrower], (Vector2)beside.transform.position + Vector2.right * StruckAt);
            }
            _sparksBefore = RefusedLooks.EndedSparks;
            _madeBefore = Made;
            _backBefore = Back;
            _soundsBefore = RefusedSounds.EndedWithThings;
            _roarsBefore = RefusedSounds.EndedWithWork;
            _looksBefore = RefusedLooks.Ended;
            _laterBefore = RefusedLooks.EndedOfLater;
            _quietBefore = QuietEnds.Count;
            if (_hangs && !IsHost) Projectile.projectileSpawnEvent += Hang;
            _running = this;
            if (!IsHost && (_new == Hammer || _new == Swords))
            {
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthBurst), "CreateBurst", new[] { typeof(Vector3), typeof(AttackInfo), typeof(float) }), postfix: new HarmonyMethod(typeof(CastBackProof), nameof(Bursts)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IceBurst), "CreateBurst", new[] { typeof(Vector3), typeof(string), typeof(string), typeof(int), typeof(float) }), postfix: new HarmonyMethod(typeof(CastBackProof), nameof(Bursts)));
            }
            if (!IsHost && _new == Swords) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IceChargeSword), "EndAttack"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Breaks)));
            if (!IsHost && _new == Water) F4Patches.Harmony.Patch(AccessTools.Method(typeof(WaterDropEmitter), "EmitCircle"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Drops)));
            if (IsHost && _new == Spinner)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(MeetsNoPress)));
            if (IsHost && _new == Spinner) SyncRecorder.PressHeld(Thrower, true);
            if (!IsHost) return;
            if (_new == Cooling) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseBuffSkill), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Throws)));
            if (_inSteps) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosSwordStorm), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Throws)));
            if (_new == Whirl) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseTornadoKick), "Update"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Throws)));
            if (!_fromTheHand) return;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseWaterBall), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Throws)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockNova), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Throws)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseBlazingCombo), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(ThrowsFist)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.ShootFireball), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Throws)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.ThrowIceLance), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Throws)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(MultiShotArrow), "SpeedUp"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(ShootsOff)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseThrowBoulder), "Update"), prefix: new HarmonyMethod(typeof(CastBackProof), nameof(Throws)));
        }

        // Host: it holds its shot, or the storm, until the blow has come.
        private static bool Throws(Player.SkillState __instance) =>
            _running == null || _running._hit || __instance.parent == null || __instance.parent.playerID != Thrower || __instance.skillID != _running._arcana;

        private static readonly System.Reflection.FieldInfo StealChance = AccessTools.Field(typeof(LoseArcanaRelicOnHurtChance), "stealChance");

        // Host: the relic takes the arcana that is being cast, and nothing else.
        private static void TakesTheCooling(Player __instance, ref Player.SkillState? __result)
        {
            if (_running != null && _running._loses && __instance.playerID == Thrower) __result = _running._cooling;
        }

        private static void TakesNoRelic(ref Item? __result)
        {
            if (_running != null && _running._loses) __result = null;
        }

        // Host: the thrower's press waits until the blow has come.
        private static bool MeetsNoPress() => _running == null || _running._hit;

        // The first step of the cast makes the fist.
        private static bool ThrowsFist(Player.UseBlazingCombo __instance) => Throws(__instance) || SceneThings.All(typeof(BlazingComboProjectile)).Length == 0;

        // Guest: what the hammer and the sword leave when they end. One that the mod takes back in the frame in which it began was never seen (cast-back-hammer 2026-12-30_12-25-08, 12.58 s).
        private static void Bursts(Component __result)
        {
            if (_running != null) _running._made.Add(new KeyValuePair<Component, int>(__result, Time.frameCount));
        }

        private void CountBursts()
        {
            _bursts += _made.FindAll(one => one.Value < Time.frameCount && one.Key != null && one.Key.gameObject.activeInHierarchy).Count;
            _made.RemoveAll(one => one.Value < Time.frameCount);
        }

        // Guest: the splinters of an ice sword.
        private static void Breaks()
        {
            if (_running != null) _running._broken++;
        }

        // Guest: the ring of drops with which a ball of water ends. Only in the frames around the blow.
        private static void Drops()
        {
            var thrower = GameController.playerScripts[Thrower];
            if (_running != null && _running._thrown && (_running._hurtAt == 0f || Time.unscaledTime - _running._hurtAt <= GoneWithin) && thrower != null) _running._drops++;
        }

        private bool CoolingIsBack()
        {
            var thrower = GameController.playerScripts[Thrower];
            int went = RefusedLooks.Ended - _looksBefore;
            Check("thrown-here", _seen, $"the cooling worked here={_seen}");
            Check("in-flight", _framesGone >= 0 && _framesGone <= FramesOfTheWord, $"it worked until {_framesGone} frames before the blow showed");
            Check("taken-back", _seen && _hurtAt > 0f && _longest <= GoneWithin, $"it worked for {_longest:F2} s after the blow");
            Check("looks-end", went > 0 && _portals && _portalsAfter <= GoneWithin, $"{went} pictures of it went; water was seen={_portals}, and for {_portalsAfter:F2} s after the blow");
            Check("cooldowns-back", _cooled && Mathf.Abs(_restLate) <= SameRest && Mathf.Abs(_restSoon) <= SameRest,
                $"the cooling took time off here={_cooled}; after the blow {_restLate:F2} s were missing of the long rest, {_restSoon:F2} of the one that was ready with it; upgraded={_cooling?.IsEmpowered}, resting={_resting?.Length ?? 0}, the game took it off:{(_said == "" ? " never" : _said)}");
            return true;
        }

        // On both screens two arcana rest as the cooling begins. One would go on for long, one is ready with what the cooling takes off.
        private const float LongRest = 20f, ShortRest = 1.5f, SameRest = 0.15f;
        private float _restsFrom, _restLate, _restSoon;
        private bool _cooled;
        private Player.SkillState[]? _resting;

        private string _said = "";

        // What the game's own method found and left, so that a red step says which condition was missing.
        private static void Cools(Player.UseAquaCooling __instance) => Say("before", __instance);
        private static void HasCooled(Player.UseAquaCooling __instance) => Say("after", __instance);

        private static void Say(string when, Player.UseAquaCooling cooling)
        {
            if (_running == null || _running._resting == null || cooling.parent.playerID != Thrower) return;
            _running._said += $" {when}: " + string.Join(" ", _running._resting.Select(a => $"{a.skillID} {a.cooldownRef.RemainingTime:F2}").ToArray());
        }

        private void FollowRests(Player thrower, Player.SkillState? throwing)
        {
            if (_resting == null)
            {
                if (throwing == null) return;
                _resting = thrower.assignedSkills.Where(a => a != null && a.cooldownRef != null && !a.isChargeSkill && !ReferenceEquals(a, throwing)).Take(2).ToArray();
                for (int i = 0; i < _resting.Length; i++)
                {
                    _resting[i].cooldownRef.Reset();
                    _resting[i].cooldownRef.remainingTimeStopwatchID = ChaosStopwatch.Begin(i == 0 ? LongRest : ShortRest, false, 0f, 0, 0);
                    _resting[i].cooldownRef.IsCharging = true;
                }
                _restsFrom = Time.time;
                return;
            }
            if (_resting.Length < 2) return; // "took time off here=False"
            float since = Time.time - _restsFrom;
            if (_hurtAt == 0f) _cooled |= _resting[0].cooldownRef.RemainingTime < LongRest - since - 1f && _resting[1].cooldownRef.RemainingTime <= 0f;
            else if (_restLate == 0f && Time.unscaledTime - _hurtAt >= GoneWithin && since < ShortRest - SameRest)
            {
                _restLate = LongRest - since - _resting[0].cooldownRef.RemainingTime;
                _restSoon = ShortRest - since - _resting[1].cooldownRef.RemainingTime;
            }
        }

        // Guest: the moment for the host's blow.
        private bool IsAhead(bool there, Player.SkillState? throwing) =>
            _new == Swords ? Made > _madeBefore : _new == Spinner ? there && _cast && throwing == null : there;

        // Guest: the sphere has taken the ball.
        // The game's sphere leaves a shot without any owner (MagSphere.HandleBiasMoveVector sets null); two rehearsals looked for the sphere's wizard there and tested nothing.
        private static bool IsNobodys() => _ballTaken && SceneThings.All<Fireball>().Any(ball => ball.parentEntity == null);

        private static readonly AccessTools.FieldRef<MagSphere, Projectile> Caught = AccessTools.FieldRefAccess<MagSphere, Projectile>("otherScript");

        // Guest: it stands still from the call on in which the sphere takes it, or it would meet a wizard before the word is here.
        private static void Takes(MagSphere __instance)
        {
            if (!(Caught(__instance) is Fireball ball) || ball.parentEntity != null) return;
            HostsWord.StandStill(ball, DoneAt);
            if (_ballTaken) return;
            _ballTaken = true;
            SyncRecorder.StepApart(TakenHere, more: "cos/LightningHitEffect,snd/ImpactLightning"); // its sparks
        }

        private static bool ShootsOff(Projectile __instance) => _running == null || !_running._isVolley || !(__instance.parentEntity is Player by) || by.playerID != Thrower;

        private static readonly AccessTools.FieldRef<MultiShotArrow, bool> Released = AccessTools.FieldRefAccess<MultiShotArrow, bool>("isReleased");

        private static readonly AccessTools.FieldRef<Player.UseThrowBoulder, bool> RockThrown = AccessTools.FieldRefAccess<Player.UseThrowBoulder, bool>("boulderThrown");

        // An arrow that has ended strikes nothing and dissolves for a quarter of a second: so the game ends it, on every screen.
        private static readonly AccessTools.FieldRef<MultiShotArrow, bool> Dissolves = AccessTools.FieldRefAccess<MultiShotArrow, bool>("destroyQueued");

        // Arrows leave the cast as it does its work, and hang then. A rock is lifted as it does its work, and thrown later.
        private bool HasLeft(Player.SkillState cast) => _isRock ? cast is Player.UseThrowBoulder rock && RockThrown(rock) : _isVolley ? SceneThings.All<MultiShotArrow>().Any(arrow => Released(arrow)) : cast.skillExecuted;

        // What came with the throw and is still to be seen.
        private bool SeesTheThrow() => _isRock ? SceneThings.All<DashAirBurst>().Length > 0 : SceneThings.All<ParticleEffect>().Any(e => e.name.StartsWith(_isVolley ? Trail : ThrowBurst, System.StringComparison.Ordinal)
            && e.GetComponentsInChildren<ParticleSystem>().Any(p => p.particleCount > 0));

        private static bool SeesSparks() => SceneThings.All<ParticleEffect>().Any(e => e.name.StartsWith(Sparks, System.StringComparison.Ordinal) && e.GetComponentsInChildren<ParticleSystem>().Any(p => p.particleCount > 0));

        // Its clocks run by now.
        private void Hang(Projectile shot)
        {
            if (!(shot is FlakFieldProjectile)) return;
            _hung++;
            HostsWord.StandStill(shot, DoneAt);
        }

        // The host's wizard opens its sphere a second before.
        private void Opens(InputState state)
        {
            if (Time.unscaledTime - _from < SphereAt || _sphereReleased) return;
            _sphereReleased = _spherePressed;
            _spherePressed = true;
            (_sphereReleased ? state.ReleasedButtons : state.PressedButtons).Add(_button);
            if (!_sphereReleased) state.HeldButtons.Add(_button);
        }

        protected override void Drive(InputState state)
        {
            if (_isBent)
            {
                state.AimVector = Vector3.up; // not at the other wizard, where the ball would burst
                if (IsHost) Opens(state);
            }
            if (IsHost || Time.unscaledTime - _from < CastAt || _released) return;
            if (!_pressed)
            {
                _pressed = true;
                state.PressedButtons.Add(_button);
                state.HeldButtons.Add(_button);
            }
            else
            {
                _released = true;
                state.ReleasedButtons.Add(_button);
            }
        }

        protected override bool Act(float now)
        {
            CountBursts();
            if (_isBent && !IsHost) _sphereSeen |= SceneThings.All<MagSphere>().Length > 0;
            var thrower = GameController.playerScripts[Thrower];
            var throwing = thrower.fsm.currentState as Player.SkillState;
            if (throwing != null && throwing.skillID != _arcana) throwing = null;
            if (throwing != null && !_cast) { _cast = true; _enteredAt = now; }
            // What works in steps is no thing: it is there while its steps are under way, which only a guest notes.
            var arcana = _new == Cooling ? _cooling : thrower.assignedSkills[AxeSlot];
            if (_new == Cooling) FollowRests(thrower, throwing);
            bool there = _new == Cooling ? arcana is Player.UseBuffSkill { buffIsActive: true } : _inSteps ? arcana != null && CastMakers.IsUnderWay(arcana) : _isVolley ? SceneThings.All<MultiShotArrow>().Any(arrow => !Dissolves(arrow)) : SceneThings.All(_thing).Length > 0;
            if (there) _thereFrame = Time.frameCount;
            if ((_cast || IsHost && _new == Spinner && _hit) && _hurtAt == 0f && thrower.fsm.currentStateName == "Hurt")
            {
                _hurtAt = now;
                _framesGone = _thereFrame < 0 ? -1 : Time.frameCount - _thereFrame;
            }
            if (!_thrown && !IsHost && _waitsForField && IsAhead(there, throwing))
            {
                _thrown = true;
                _guestSays.Write("open");
            }
            if (there && !_thrown && !IsHost && (_isArc || _fromTheHand && throwing != null && (_new == Combo ? Made > _madeBefore && HeldShots.Of(throwing, "Hurt").Count == 0 : HasLeft(throwing)))
                && (!_isBent || IsNobodys()) && (_new != Nova || SeesSparks() || now - _enteredAt >= StrikesWithin))
            {
                // A fist flies for less than a tenth of a second.
                if (_new == Combo) foreach (var one in SceneThings.All(typeof(BlazingComboProjectile))) HostsWord.StandStill((Projectile)(object)one, DoneAt);
                _thrown = true;
                _guestSays.Write("thrown");
            }
            _seen |= there;
            if (!IsHost && _fromTheHand && _thing != typeof(IceLance) && (_new == Nova ? SeesSparks() : SeesTheThrow()))
            {
                if (_hurtAt == 0f) _portals = true;
                else _portalsAfter = Mathf.Max(_portalsAfter, now - _hurtAt);
            }
            if (!IsHost && _thing == typeof(PhantomLancer) && SceneThings.All<AnimEffect>().Any(e => e.name.StartsWith(Portal, System.StringComparison.Ordinal)))
            {
                if (_hurtAt == 0f) _portals = true;
                else _portalsAfter = Mathf.Max(_portalsAfter, now - _hurtAt);
            }
            if (!IsHost && _new == Cooling && SceneThings.All<ParticleEffect>().Any(e => e.name.StartsWith("Water", System.StringComparison.Ordinal) && e.GetComponentsInChildren<ParticleSystem>().Any(p => p.particleCount > 0)))
            {
                if (_hurtAt == 0f) _portals = _seen;
                else _portalsAfter = Mathf.Max(_portalsAfter, now - _hurtAt);
            }
            _splashed |= _isArc && !IsHost && _hurtAt > 0f && SceneThings.All<ParticleEffect>().Any(e => e.name.StartsWith(Splash, System.StringComparison.Ordinal) && e.GetComponentsInChildren<ParticleSystem>().Any(p => p.particleCount > 0));
            if (IsHost)
            {
                if (throwing != null) thrower.anim.speed = _waitsForField ? SlowedForField : _new == Combo && !there ? 1f : Slowed; // its first fist comes as soon as the guest's
                else if (_slowed) thrower.anim.speed = 1f;
                if (throwing != null != _slowed) SyncRecorder.CastSlowed(Thrower, _slowed = throwing != null);
                if ((throwing != null || _new == Spinner) && !_hit && (_waitsForField || _fromTheHand || _isArc ? _guestSays.Read() == (_fromTheHand || _isArc ? "thrown" : "open") && (there || !_fromTheHand) || _cast && now - _enteredAt >= OpensWithin
                    : now - _enteredAt >= _hitAfter))
                {
                    _hit = true;
                    if (_loses) StealChance.SetValue(null, 1f);
                    _executed = throwing != null && _new != Whirl && (_isVolley || _isRock ? HasLeft(throwing) : SwingWays.HasActed(throwing));
                    var by = GameController.playerScripts[0];
                    thrower.health.invulnerable = false;
                    thrower.health.TakeDamage(new AttackInfo
                    {
                        entity = by, skillID = "CastBack", damage = 1, canHitStun = true,
                        hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
                    }, by);
                    if (_loses) StealChance.SetValue(null, 0f);
                    if (_new == Spinner) SyncRecorder.PressHeld(Thrower, false);
                }
            }
            else if (there && _hurtAt > 0f) _longest = Mathf.Max(_longest, now - _hurtAt);
            if (now - _from < DoneAt) return false;
            if (_hangs && !IsHost) Projectile.projectileSpawnEvent -= Hang;

            var held = thrower.assignedSkills[_place];
            Check("cast-and-cut", _cast == !(IsHost && _new == Spinner) && _hurtAt > 0f, $"cast={_cast} hurt={_hurtAt > 0f} holds={(held != null ? held.skillID : "nothing")}");
            if (_loses)
            {
                StealChance.SetValue(null, _chanceBefore);
                Check("lost", held == null, held == null ? "the blow took the arcana from its wizard" : "nothing was tested: the relic took no arcana");
            }
            if (_new == Cooling && !IsHost) return CoolingIsBack();
            if (IsHost) Check("cut-before-the-throw", _hit && !_executed && _seen == (_fromTheHand || _new == Swords), $"hit={_hit} thrown={_executed} {(_inSteps ? _arcana : _thing.Name)} seen={_seen}");
            else
            {
                int made = Made - _madeBefore, back = Back - _backBefore;
                if (_inSteps)
                {
                    Check("thrown-here", _seen, $"{_arcana} was under way here={_seen}");
                    Check("in-flight", _framesGone >= 0 && _framesGone <= FramesOfTheWord, $"its steps were under way until {_framesGone} frames before the blow showed");
                    Check("taken-back", _seen && _hurtAt > 0f && _longest <= GoneWithin, $"its steps went on for {_longest:F2} s after the blow");
                    return true;
                }
                Check("thrown-here", _helps || _isVolley || _new == Combo ? made >= 1 : made == 1, $"{made} made on this screen by {_arcana}");
                if (_hangs) Check("no-field", _hung == 1 && !_seen, $"{_hung} shots hung in the air, {_thing.Name} seen here={_seen}");
                else if (_isMadeByAShot) Check("it-made-something", _seen, $"{_thing.Name} seen here={_seen}");
                if (!_hangs) Check("in-flight", _framesGone >= 0 && _framesGone <= FramesOfTheWord, $"{_thing.Name} was there until {_framesGone} frames before the blow showed");
                Check("taken-back", back == (_helps || _isVolley || _new == Combo ? made : 1) && back > 0 && (_longest <= GoneWithin || _isArc), // an arc bursts for a moment as it ends
                    $"{back} taken back, it was seen for {_longest:F2} s after the blow");
                if (_isBent) Check("bent", _thrown, _thrown ? "the sphere had taken the ball from its wizard before the blow showed" : "nothing was tested: "
                    + (!_sphereSeen ? "no sphere was open here" : made != 1 ? "the ball was not thrown here" : !_ballTaken ? "the sphere never took the ball" : "the ball had ended before the step saw it")
                    + ". Look at the step first, not at the mod");
                if (_isBent) SyncRecorder.StepOver(TakenHere);
                if (_isArc) Check("no-splash", !_splashed && RefusedLooks.Ended - _looksBefore >= 1, $"{RefusedLooks.Ended - _looksBefore} pictures went with the arc, its splash was seen={_splashed}");
                if (_isVolley || _isRock || _thing == typeof(Fireball))
                    Check("looks-end", _portals && RefusedLooks.Ended > _looksBefore && _portalsAfter <= GoneWithin,
                        _portals ? $"{RefusedLooks.Ended - _looksBefore} pictures went with what was thrown; that of the throw was seen for {_portalsAfter:F2} s after the blow"
                            : "nothing was tested: the throw had shown nothing before the blow");
                // The host's ball had sounded as it came into the hand, and nothing ends that sound there. Without hostHadIt in LateShots.EndCast this fails, and the comparison tells of it.
                if (_thing == typeof(Fireball) || _new == Combo)
                    Check("sound-stays", back > 0 && RefusedSounds.EndedWithThings == _soundsBefore, back == 0 ? "nothing was tested: no ball was taken back here"
                        : $"{RefusedSounds.EndedWithThings - _soundsBefore} sounds of what the host's wizard held too were cut off");
                if (_thing == typeof(PhantomLancer))
                {
                    // A lancer may just have begun to jump as the blow came: that flash goes too, and is counted by itself (2027-01-02_01-23-37: 12 and 1).
                    int later = RefusedLooks.EndedOfLater - _laterBefore;
                    int looks = RefusedLooks.Ended - _looksBefore - later, roars = RefusedSounds.EndedWithWork - _roarsBefore;
                    string left = string.Join(", ", RefusedThings.AfterTheWord.Where(one => one.EndsWith(" of the " + nameof(PhantomLancer))).ToArray());
                    Check("looks-end", _portals && looks == PartsOfALancer * made && left.Length == 0 && _portalsAfter <= GoneWithin,
                        $"{looks} pictures with which {made} lancers came went with them, and {later} of what they did then; left over: {(left.Length == 0 ? "nothing" : left)}; portals were seen={_portals}, and for {_portalsAfter:F2} s after the blow");
                    Check("roar-ends", roars == 1, $"{roars} sounds of the work that the host's wizard never did were cut off");
                }
                // One stroke along each of the eight sides of the ring, and the recording is told of each. Without "|| _looks[i].Later" in RefusedLooks.Note only the last one of each emitter is.
                if (_new == Nova) Check("strokes-told", RefusedLooks.EndedOfLater - _laterBefore >= StrokesOfANova, $"{RefusedLooks.EndedOfLater - _laterBefore} strokes of the nova were told as taken away, its ring has {StrokesOfANova}");
                if (_new == Nova)
                {
                    int sparks = RefusedLooks.EndedSparks - _sparksBefore;
                    Check("sparks-go", _portals && sparks >= 1 && _portalsAfter <= GoneWithin, _portals ? $"{sparks} sparks of its blows went with the nova; {Sparks} was seen for {_portalsAfter:F2} s after the host's blow"
                        : "nothing was tested: the nova struck nobody here before the blow");
                }
                if (_new == Water) Check("ends-as-there", _drops == 1, $"{_drops} rings of drops as the ball went, one on the host's screen");
                if (_new == Swords) Check("ends-as-there", _broken == 1, $"{_broken} swords broke here, one on the host's screen");
                if (_new == Hammer || _new == Swords) Check("no-burst", _bursts == 0, $"{_bursts} bursts on this screen, none on the host's");
                if (_new == Whirl) Check("ends-quietly", QuietEnds.Count == _quietBefore + 1, $"{QuietEnds.Count - _quietBefore} whirls went without the sound of their end");
                if (_thing == typeof(DragonGrade))
                    Check("sounds-end", RefusedSounds.EndedWithThings > _soundsBefore, $"{RefusedSounds.EndedWithThings - _soundsBefore} sounds that the dragon had begun ended with it");
            }
            return true;
        }
    }
}
#endif
