using Chaos.AnimatorExtensions;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: the own wizard acts at once on this screen; the host's version of it only corrects.
    // Here: its position, the signature charge and the presses around a hit stun. Its hits: HitEffects.cs.
    [ModFeature]
    internal static class OwnActionPrediction
    {
        // Slower than this a push has come to rest.
        private const float RestSpeed = 0.5f;
        // An attack that begins during a push gives the wizard a speed of its own.
        private const float LongestPushSec = 1f;
        // A dash that starts a moment later on the host is far off for its duration and right again
        // after it. Only a difference that stays is real.
        private const float SettleSec = 0.25f;
        // Worth a line in the log when a hit begins (units).
        private const float ReportOff = 1.5f;
        // No delay explains this much: the host put the wizard somewhere else.
        private const float FarOff = 6f;

        private static readonly PositionHistory _history = new PositionHistory();
        private static readonly HangWatch _hang = new HangWatch();
        private static readonly GrabFollow _follow = new GrabFollow();
        private static readonly LedBack _led = new LedBack();
        private static readonly PlayedTime _played = new PlayedTime();
        /// <summary>For a wait that a standstill of the game must not use up by itself.</summary>
        internal static float PlayedNow => _played.Now;
        internal static PlayedTime Played => _played;
        private static readonly OwnLanding _landing = new OwnLanding();
        private static bool _held; // it follows because of a grab, not because of a hit
        private static HeldPush _push; // of the hit it follows because of
        private static Vector2 _thrown; // the speed that a stunning blow gave it, until it follows the host's or is free
        private static Vector2 _pushedFrom, _missing; // where it was as that began; what is still missing of the push
        private static Vector2 _behind; // while it slides on after the stun: from here to the host's newest place, for nothing is compared then
        private static float _missingUntil; // unscaled time
        private static float _blowAt = float.MinValue; // unscaled time when it last stopped following because of a hit
        private static float _pushedUntil; // unscaled time; a push without a hit (EvadePushSync)
        private static ushort _recordedSeq;
        private static Vector2 _drift;
        private static bool _stands; // the drift is that of a wizard that only stood
        private static float _offSince = -1f; // played time, negative = not off

        // Presses around a hit stun (OwnPresses).
        private const int SkillButtons = InputState.Skills;
        private static readonly OwnPresses _presses = new OwnPresses();
        private static readonly List<OwnPresses.Press> _new = new List<OwnPresses.Press>(); // of this frame
        private static readonly bool[] _owed = new bool[SkillButtons]; // the cooldown of a cast that did not happen
        private static readonly int[] _unmade = new int[SkillButtons]; // 1 + the press of such a cast, whose things are still here; 0 = none
        private static bool _metStun, _wasFree;
        private static int _waiting; // bit n: the press of button n in this frame waits (OwnPresses.MustWait)
        private static Player.SkillState? _castBefore; // of the own wizard, before it saw the buttons of this frame
        private static readonly FlightInputs _flight = new FlightInputs();
        private static Player.SkillState? _entered;

        private static readonly SpentMeter[] _meters = { new SpentMeter(), new SpentMeter(), new SpentMeter(), new SpentMeter() }; // per slot
        private static readonly AccessTools.FieldRef<Player, float> MeterEmpty = AccessTools.FieldRefAccess<Player, float>("overdriveMinValue");

        /// <summary>Signatures that were ready on this screen only.</summary>
        internal static int StatTakenBack { get; private set; }

        /// <summary>How far the prediction was off at the last state from the host (units).</summary>
        internal static float OffBy { get; private set; }

        /// <summary>The own wizard is on its way to the host's place, and the bodies of enemies do not stop it (BodyOverlaps).</summary>
        internal static bool IsLed => _led.Active;

        /// <summary>That, or it goes where the host's is stunned, held or shoved. Either way the host's place is the only one it has, and no body here changes it.</summary>
        internal static bool GoesWithHosts => _led.Active || Follows;

#if DEBUG
        /// <summary>For the tests: how often that began, and how often the own wizard was put a unit or more away instead.</summary>
        internal static int TimesLed { get; private set; }
        internal static int TimesPut { get; private set; }
        internal static int StunsEndedByNews { get; private set; } // of the own wizard: Correct came before its own frame saw the end
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            Pump.Add(99, "repeated press over", PressesOver); // "input capture" is 100
            Pump.Add(98, "played time", () => _played.Frame(Time.unscaledDeltaTime, Time.unscaledTime));
            Pump.Add(101, "own presses", () => NumberPresses());
            Pump.Add(102, "own position", () => RecordPosition());
            Pump.Add(606, "own presses answered", () => AnswerPresses()); // "player state" is 605
            Forget();
        }

        private static void PressesOver() => _presses.FrameOver(Time.unscaledTime);

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(OwnActionPrediction), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), "FixedUpdate"), postfix: Own(nameof(Drift)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), "Update"), prefix: Own(nameof(BeforeButtons)), postfix: Own(nameof(AfterButtons)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), "HandleOverdrive"), prefix: Own(nameof(BeforeSignature)), postfix: Own(nameof(AfterSignature)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "BaseOnEnter"), postfix: Own(nameof(Entered)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Movement), "MoveToMoveVector"), postfix: Own(nameof(Walked)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Movement), "EndMovement"), postfix: Own(nameof(Stopped)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Health), "HandleOverdriveProgress"), prefix: Own(nameof(BeforeFilling)), postfix: Own(nameof(AfterFilling)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerTeleToLocState), "OnExit"), postfix: Own(nameof(Landed)));
        }

        private static void OnSessionEnd()
        {
            _castSteers = false;
            _waiting = 0;
            Forget();
            for (int slot = 0; slot < NetManager.MaxSlots; slot++) ForgetSlot(slot);
        }

        /// <summary>Guest: another wizard in this slot.</summary>
        internal static void ForgetSlot(int slot)
        {
            _hostMayUse[slot] = false;
            _filledIn[slot] = -1;
        }

        // Also for a new wizard.
        internal static void Forget()
        {
            _flight.Clear();
            _castWalk.Clear();
            _history.Clear();
            _hang.Clear();
            _led.Clear();
            _follow.End();
            _landing.Clear();
            _held = false;
            _push = new HeldPush();
            _pushedFrom = _missing = _behind = _thrown = Vector2.zero;
            _missingUntil = 0f;
            _blowAt = float.MinValue;
            _pushedUntil = 0f;
            _drift = Vector2.zero;
            _offSince = -1f;
            _elsewhereUntil = float.MinValue;
            _movedAlone = _wentAlone = null;
            foreach (var meter in _meters) meter.Clear();
            _presses.Clear();
            _start.Clear();
            _queued = "";
            _noSignature = -1;
            _new.Clear();
            System.Array.Clear(_owed, 0, _owed.Length);
            System.Array.Clear(_unmade, 0, _unmade.Length);
            OffBy = 0f;
        }

        /// <summary>For each news of the host, before Correct: PositionHistory.HostHas.</summary>
        internal static void HostHas(ushort applied, int news) => _history.HostHas(applied, news, Time.unscaledTime);

        // The game has just put it somewhere else: where it was before says nothing any more.
        internal static void ForgetPath() => _history.Clear();

        /// <summary>Guest, own wizard: how old the cast of this press was on the host when its wizard had met that input.</summary>
        internal static bool TryGetAge(ushort press, ushort met, out float sec) => _history.TryGetAge(press, met, out sec);

        private static void Landed(Player ___parent)
        {
            if (IsOwn(___parent)) _landing.Landed(Time.time, NetManager.LastRttMs); // the host's flies back by the time of the game
        }

        /// <summary>
        /// The own wizard falls or flies back from a fall, or is back and the host's is not: there is nothing to compare. In co-op the game puts
        /// a wizard that fell beside a friend who is more than 10 units away. The host's was back a moment sooner, the own one was put there while it
        /// still fell, so the friend was near, and the game flew it back to the pit: 17 units away for a moment (playthrough-loop
        /// 2026-12-27_14-10-38, 441.7 s, both guests; smooth 2026-12-28_00-51-44, 98.3 s).
        /// </summary>
        internal static bool HostsPlaceIsOld(Player own, bool isBack)
        {
            bool flies = own.fsm != null && OwnLanding.IsOnItsWay(own.fsm.currentStateName);
            if (!_landing.HostsPlaceIsOld(flies, isBack, Time.time)) return false;
            _drift = Vector2.zero;
            _led.End();
            _offSince = -1f;
            return true;
        }

        private static void RecordPosition()
        {
            if (!NetManager.IsConnected || NetManager.IsHost || NetManager.LastInputSeq == _recordedSeq) return;
            _recordedSeq = NetManager.LastInputSeq;
            var own = Own();
            if (own == null) return;
            if (WizardFlights.Covers(own)) _flight.Flies(_recordedSeq);
            if (_wentAlone != null && !IsStillAlone(own))
            {
                _wentAlone = null;
                _history.AloneNoMore();
            }
            bool moved = Follows || IsPushed(own);
            _history.Record(_recordedSeq, own.transform.position, !moved && own.fsm != null && (own.fsm.currentStateName == "Run" || WalksInCast(own)),
                own.fsm != null && own.fsm.currentStateName == "Idle", Time.unscaledTime,
                Time.realtimeSinceStartup - Time.unscaledTime); // the host sends the transform too
            if (!moved) return;
            _history.Reacted(_recordedSeq);
            _missingUntil = Time.unscaledTime + HeldPush.OwedForSec + Mathf.Max(0, NetManager.LastRttMs) / 1000f;
        }

        // A Whirlwind walks as a run does. Its player's own went past a corner that held the host's and spun 2 units beside it for a second (moments-random-fight
        // 2026-12-29_14-46-28, 363 s). Frost Surf, a held charge and others walk in the same way: whatever sets its wizard's way and speed at every step. Not a dash: it has
        // an end, so the difference stops growing, and one that starts late looks like one that hangs.
        private static readonly SteadyWalk _castWalk = new SteadyWalk();

        // The Whirlwind by its name: it walks from its first moment to its last, and a slow picture must not end the watch.
        private static bool WalksInCast(Player own) => own.fsm.currentState is Player.UseWhirlwind || _castWalk.Walks(own.fsm.currentState, Time.time);

        private static void Walked(Movement __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            var own = Own();
            if (own == null || !ReferenceEquals(own.movement, __instance)) return;
            _castSteers = true;
            _castWalk.Step(own.fsm?.currentState as Player.SkillState, Time.time);
        }

        private static bool _castSteers; // the own wizard's cast has given it a speed or stopped it since it began

        private static void Stopped(Movement __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            var own = Own();
            if (own != null && ReferenceEquals(own.movement, __instance)) _castSteers = true;
        }

        /// <summary>
        /// Guest, own wizard: a blow that does not stop its signature pushes it all the same. On the host the blow came first: the wizard was thrown, began the signature
        /// out of the stun and slid on in it. Its player saw it stand, and after the slow motion jump: 1.3 units beside the host's, with the beams of Aqua Beam
        /// (moments-random-fight 2026-12-29_18-57-21, 36 s). Not if the cast itself has steered it since it began, for on the host that came after the push.
        /// </summary>
        internal static void PushInCast(Player wizard, AttackInfo blow)
        {
            if (!IsOwn(wizard) || _castSteers || !wizard.ApplyKnockback(blow)) return;
            Pushed();
            ThrottledLog.Info("push-in-cast", $"[Input] a blow from before the own signature pushes the wizard in it: {blow.knockbackVector}");
        }

        /// <summary>The host's wizard is in the same such cast.</summary>
        internal static bool BothWalkInCast(Player own, int casting) => own.fsm != null && casting >= 0 && casting < own.assignedSkills.Length && WalksInCast(own)
            && ReferenceEquals(own.assignedSkills[casting], own.fsm.currentState);

        // ---- presses around a hit stun ----

        private static bool IsOwn(Player wizard) =>
            NetManager.IsConnected && !NetManager.IsHost && ReferenceEquals(wizard, Own());

        /// <summary>News of the host's own-slot wizard; casting: the slot of the arcana, or -1.</summary>
        internal static void HostCasts(ushort met, int casting)
        {
            _presses.HostCasts(met, casting, Time.unscaledTime);
            WaitsForItsCast(); // this news was compared a moment ago, before it was known that the cast is the press that waits here
        }

        /// <summary>
        /// The host's wizard casts with a press that still waits here (OwnPresses.MetRefusal), so it may be on its way already. The own one goes that way with its own cast. Led
        /// after the host's meanwhile, it went both: it dashed from 1.9 units further on, came down 2.1 units too far and slid back (tap-edge-versus 2026-12-30_08-51-42).
        /// </summary>
        private static bool WaitsForItsCast()
        {
            if (!_presses.WaitsForCooldown) return false;
            _led.End();
            _drift = Vector2.zero;
            _offSince = -1f;
            return true;
        }

        private static void Entered(Player.SkillState __instance)
        {
            _entered = __instance;
            if (IsOwn(__instance.parent)) _castSteers = false;
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            _castWalk.ForgetIf(GoneThings.IsGone);
            if (_entered != null && _entered.parent == null) _entered = null;
            if (_castBefore != null && _castBefore.parent == null) _castBefore = null;
            if (_movedAlone != null && _movedAlone.parent == null) _movedAlone = null;
            if (_wentAlone != null && _wentAlone.parent == null) _wentAlone = null;
        }

        private static void BeforeButtons(Player __instance)
        {
            if (!IsOwn(__instance)) return;
            _metStun = __instance.fsm != null && StunnedInput.MeetsStun(__instance.fsm.currentStateName, __instance.fsm.queuedState);
            // Nor is one that is about to fall.
            _wasFree = PlayerStateSync.IsFree(__instance) && !StunnedInput.TakesNoPress(__instance.fsm!.currentStateName, __instance.fsm.queuedState);
            _castBefore = __instance.fsm != null ? __instance.fsm.currentState as Player.SkillState : null;
            _entered = null;
            _new.Clear();
            _waiting = 0;
            for (int skill = 0; skill < SkillButtons; skill++)
            {
                string button = InputCapture.GameplayActions[skill];
                if (InputCapture.AnyPlayerButtonUp(button))
                {
                    _presses.Released(skill, Time.unscaledTime, NetManager.NextInputSeq);
                    if (_presses.IsHeld(skill) && _presses.HeldOn(Time.unscaledTime) > 0f)
                        ThrottledLog.Info("own-held-on", $"[Input] Skill{skill} was let go and counts as down for {_presses.HeldOn(Time.unscaledTime) * 1000f:F0} ms more: its press came as much later, in another cast.");
                }
                if (!InputCapture.AnyPlayerButtonDown(button)) continue;
                _presses.Pressed(skill);
                bool signs = BeginsSignature(__instance, skill);
                // It begins only after the dash. The host's wizard can be down before that, or in a stun that is not heard of here, and with the button held it cast the ordinary arcana (OrdersTests).
                bool inTheAir = _castBefore != null && (InTheAir(__instance) & 1 << System.Array.IndexOf(__instance.assignedSkills, _castBefore)) != 0;
                // A press that met the stun is kept anyway. Not so the signature, which would end the stun here: its player's wizard did that from out of the stun in which it had pressed its dash
                // (moments-random-fight 2026-12-30_20-48-26, 224.5 s).
                bool waits = (!_metStun || signs) && !NetManager.IsHost
                    && _presses.MustWait(skill, PlayerStateSync.StunsOf(NetManager.OwnSlot), PlayerStateSync.IsStunned(__instance), Time.unscaledTime, signs ? InTheAir(__instance) : -1);
                if (waits)
                {
                    _waiting |= 1 << skill;
                    ThrottledLog.Info("own-waits", $"[Input] Skill{skill} waits: the host has not said yet what became of the press before it, in the stun.");
                }
                _new.Add(new OwnPresses.Press
                {
                    Waits = waits,
                    Signs = signs && (waits || inTheAir),
                    Skill = skill,
                    At = Time.unscaledTime // its number and its aim: NumberPresses
                });
            }
        }

        // It ends a stun and cuts any other arcana short that stands on the ground, so it waits only behind one that does not.
        private static bool BeginsSignature(Player own, int skill) =>
            own.overdriveReady && !own.overdriveForceInstead.CurrentValue && ReferenceEquals(own.GetSignatureSkill(), own.assignedSkills[skill]);

        // The buttons whose arcana lift the wizard: the game begins no signature then (Player.HandleOverdrive).
        private static int InTheAir(Player own)
        {
            int buttons = 0;
            for (int skill = 0; skill < SkillButtons; skill++)
                if (Lifts(own, skill)) buttons |= 1 << skill;
            return buttons;
        }

        internal static bool Lifts(int slot, int skill)
        {
            var wizards = GameController.playerScripts;
            return wizards != null && slot < wizards.Length && wizards[slot] != null && Lifts(wizards[slot], skill);
        }

        private static bool Lifts(Player wizard, int skill) =>
            wizard.assignedSkills[skill] is Player.BaseDashState or Player.BaseJumpState or Player.UseHeroicLeap or Player.TeleStrikeState;

        /// <summary>The own wizard's press of this frame is its signature, but waits behind another (OwnPresses.MustWait) or for the end of a dash. The others are told now.</summary>
        internal static bool SignsLater(int skill)
        {
            for (int i = 0; i < _new.Count; i++) if (_new[i].Skill == skill && _new[i].Signs) return true;
            return false;
        }

        /// <summary>That one waits for nobody's answer, only for the end of a dash: it begins if its button is still down then.</summary>
        internal static bool SignsAfterTheDash(int skill)
        {
            for (int i = 0; i < _new.Count; i++) if (_new[i].Skill == skill && _new[i].Signs && !_new[i].Waits) return true;
            return false;
        }

        private static bool Casts(Player own, int skill) =>
            _entered != null && ReferenceEquals(_entered, own.assignedSkills[skill]);

        // Every screen counts the cooldowns itself, and so it does with all else that an arcana asks for. With a press in the last moment of that the host's wizard may cast and
        // the own one not. Not for the meter: a signature says itself where it begins (SignatureStart).
        private static bool MetRefusal(Player own, int skill) => own.assignedSkills[skill] is Player.SkillState arcana && !arcana.isUltimate
            && OwnPresses.MetRefusal(_wasFree && PlayerStateSync.IsFree(own), arcana.IsReady(), arcana is Player.BaseDashState, PlayerStateSync.ColdRest(own, skill), Time.unscaledTime - _castAt[skill]);

        // In the middle of another cast. If the press reaches the host late, its wizard is through with that one and casts. It can be the same arcana again: at the end
        // of a signature of whirling axes the host's threw one more, and its player's did not (spells-earth 2026-12-29_02-44-04, 141.4 s).
        private static bool MetAnotherCast(Player own, int skill) =>
            _castBefore != null && ReferenceEquals(_castBefore, own.fsm.currentState)
            && OwnPresses.CanMeet(ReferenceEquals(_castBefore, own.assignedSkills[skill]), _castBefore is Player.SkillState { isBasic: true }, Time.unscaledTime - _castAt[skill]);

        // On its way back from a pit, or sliding. The host's can be through already, and casts: then so does the own one (moments-random 2026-12-28_13-49-05, 290.2 s: a
        // Whirling Axe that its player never saw). Not for the basic arcana, where a press asks for the next blow of a series, and not for one that
        // was cast a moment ago: the host's would be that cast.
        private static bool MayFollow(Player own, int skill) =>
            skill > 0 && !_wasFree && _castBefore == null && !own.IsDead && own.assignedSkills[skill] != null
            && !OwnPresses.IsThatCast(own.assignedSkills[skill] is Player.BaseDashState, Time.unscaledTime - _castAt[skill]);

        private static readonly float[] _castAt = new float[SkillButtons];

        // What became of them: a cast, nothing because of a stun, an arcana that was not ready, another cast, or nothing for
        // another reason, which the host's wizard has too.
        private static void AfterButtons(Player __instance)
        {
            if (!IsOwn(__instance)) return;
            LetGoIfFree(__instance);
            if (_presses.Repeating >= 0 && Casts(__instance, _presses.Repeating))
            {
                if (_presses.RepeatedCold) PlayerStateSync.CountLateCast(__instance, _presses.Repeating);
                _presses.RepeatWorked();
            }
            else if (_presses.Repeating >= 0 && !_presses.RepeatedCold && !_metStun && MetAnotherCast(__instance, _presses.Repeating)) _presses.RepeatMetCast();
            if (_start.Skill >= 0) _new.Add(new OwnPresses.Press { Skill = _start.Skill, Seq = NetManager.NextInputSeq, Aim = InputCapture.LastAim, At = Time.unscaledTime });
            if (_entered != null)
            {
                int began = System.Array.IndexOf(__instance.assignedSkills, _entered);
                _presses.Began(began, HeldPress(began), Time.unscaledTime);
            }
            for (int skill = 0; skill < SkillButtons; skill++)
                if (Casts(__instance, skill)) _castAt[skill] = Time.unscaledTime;
            for (int i = _new.Count - 1; i >= 0; i--)
            {
                var press = _new[i];
                if (press.Waits) continue;
                press.Cast = Casts(__instance, press.Skill); // out of a stun too: the signature
                press.Cast |= press.Skill == _start.Skill;
                press.InCast = !press.Cast && !_metStun && MetAnotherCast(__instance, press.Skill);
                press.Cold = press.InCast || !press.Cast && !_metStun && (MetRefusal(__instance, press.Skill) || MayFollow(__instance, press.Skill));
                if (press.Cast || _metStun || press.Cold) _new[i] = press;
                else _new.RemoveAt(i);
            }
        }

        // The own wizard has begun an arcana with a button that was down since an earlier input, for the first time since then. 0: not so. Nor if the host refused that
        // press and its wizard is free again: then both cast with the button that is still down.
        private static ushort HeldPress(int skill)
        {
            var cast = AttackDice.LastCast(NetManager.OwnSlot, skill);
            return skill > 0 && cast.IsKnown && cast.Number == 1 && (short)(NetManager.LastInputSeq - cast.Press) >= 0 && _presses.Repeating != skill
                && (PlayerStateSync.IsStunnedOnHost(NetManager.OwnSlot) || !PlayerStateSync.StunsOf(NetManager.OwnSlot).Refuses(cast.Press, skill))
                ? cast.Press : (ushort)0;
        }

        private static void NumberPresses()
        {
            _start.Over();
            if (_new.Count == 0) return;
            // They went out just now, but not from inside a menu.
            if (NetManager.IsConnected && !InputCapture.OwnPlayerInMenu())
                foreach (var one in _new)
                {
                    var press = one;
                    press.Seq = NetManager.LastInputSeq;
                    press.Aim = InputCapture.LastAim;
                    press.AimRests = InputCapture.LastAimRests;
                    press.Near = InputCapture.LastNear;
                    _presses.Add(press);
                }
            _new.Clear();
            _waiting = 0;
        }

        private static void AnswerPresses()
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            var own = Own();
            if (own == null || own.fsm == null) return;
            var news = PlayerStateSync.StunsOf(NetManager.OwnSlot);
            int ready = 0;
            if (_presses.WaitsForCooldown && !InputCapture.OwnPlayerInMenu())
                for (int skill = 0; skill < SkillButtons; skill++)
                    if (own.assignedSkills[skill] != null && own.assignedSkills[skill].IsReady() && PlayerStateSync.CanBegin(own, own.assignedSkills[skill])
                        // In the slide after the dash too, as in the game (Player.HandleOverdrive). Only once it stood, the time for it could be over (OrdersTests.ABlowBehindASignatureInADash).
                        || _presses.WaitsToSign(skill) && BeginsSignature(own, skill) && !own.airborneStat.CurrentValue) ready |= 1 << skill;
            OwnPresses.Step step;
            while ((step = _presses.Next(news, NetManager.LastInputSeq, PlayerStateSync.IsStunned(own), Time.unscaledTime, out var press, ready, Played))
                != OwnPresses.Step.None)
            {
                if (step == OwnPresses.Step.GiveBack)
                {
                    _owed[press.Skill] = true;
                    _unmade[press.Skill] = 1 + press.Seq;
                    MovedAlone(own.assignedSkills[press.Skill], press.Seq); // also for a press that the host left out as an old one: PlayerStateSync passes over those
                    WizardHitSync.StunAfterAll(own, press.Skill, press.Seq);
                    continue;
                }
                if (step == OwnPresses.Step.Pay)
                {
                    Pay(own.assignedSkills[press.Skill]);
                    continue;
                }
                if (step == OwnPresses.Step.EndStunAndRepeat) PlayerStateSync.EndStun(NetManager.OwnSlot);
                ThrottledLog.Info("own-press", $"[Input] Skill{press.Skill} met a {(press.Cold ? "cooldown, another condition of the arcana or a cast" : "stun")} here but not on the host; it works now, "
                    + $"{(Time.unscaledTime - press.At) * 1000f:F0} ms after the press.");
            }
            for (int skill = 0; skill < _owed.Length; skill++)
            {
                if (_owed[skill] && GiveBack(own, own.assignedSkills[skill])) _owed[skill] = false;
                // After its state: that may still make something, or look at what it made.
                if (_unmade[skill] == 0 || ReferenceEquals(own.fsm.currentState, own.assignedSkills[skill])) continue;
                LateShots.TakeRefused(own, skill, (ushort)(_unmade[skill] - 1));
                _unmade[skill] = 0;
            }
        }

        /// <summary>The press with which the own wizard is casting although the host refused it, or 0. Not one that it cast again with a later press.</summary>
        internal static ushort RefusedCast(Player own)
        {
            int skill = PlayerStateSync.CastingSlot(own);
            if (skill <= 0 || skill >= _unmade.Length || _unmade[skill] == 0) return 0;
            var press = (ushort)(_unmade[skill] - 1);
            var cast = AttackDice.LastCast(own.playerID, skill);
            return cast.Press == press && cast.Number == 1 ? press : (ushort)0;
        }

        /// <summary>No blow comes that would end that cast (CopiedCast.EndsWithoutABlow). What it made goes with it, in AnswerPresses.</summary>
        internal static void EndRefused(Player own)
        {
            string skill = own.fsm.currentStateName;
            UnthrownBalls.EndsHere(own);
            own.fsm.ChangeState(own.fsm.defaultStateName);
            ThrottledLog.Info("own-refused", $"[Input] P{own.playerID}: the host left out the press of {skill} and no blow ended it here, so it ends now.");
        }

        // The hit that stopped the cast on the host ends it here too; some arcana pay only then.
        // Also for the copy of another player's wizard (PlayerStateSync.GiveBackWithHost).
        internal static bool GiveBack(Player own, Player.SkillState? skill)
        {
            // Charges are taken over from the host (SkillCharges). A signature begins its arcana's cooldown like any cast, and still counts as one until the wizard's next frame: so its
            // cooldown was never given back if the word itself ended the cast (moments-random-refused 2026-12-29_17-04-36: 4 s on both guests, none on the host).
            if (skill == null || skill.cooldownRef == null || skill.isChargeSkill) return true;
            if (ReferenceEquals(own.fsm.currentState, skill)) return false;
            int at = System.Array.IndexOf(own.assignedSkills, skill);
            if (at < 0 || at >= InputState.Skills) skill.cooldownRef.Reset();
            else CastCosts.GiveBack(skill, own.playerID, at);
            ThrottledLog.Info("own-refund", $"[Input] P{own.playerID}: {skill.skillID} was cast here only: the host's wizard could not. Its cost is given back.");
            return true;
        }

        // The host's wizard cast and was hit out of it before this one could begin. The game starts the cooldown
        // as the cast begins or ends, whatever ended it. Those with disableStartCooldown each have a rule of their own.
        internal static void Pay(Player.SkillState? skill)
        {
            if (skill == null || skill.cooldownRef == null || skill.isUltimate || skill.isChargeSkill
                || skill.disableStartCooldown || !skill.cooldownRef.Ready) return;
            skill.cdStarted = false; // as when a cast begins
            skill.StartCooldownTimer(-1f, true);
            ThrottledLog.Info("own-pay", $"[Input] {skill.skillID}: the host's wizard was hit out of a cast that never began here; only its cooldown does.");
        }

        private static int SkillOf(string button) => System.Array.IndexOf(InputCapture.GameplayActions, button, 0, SkillButtons);

        /// <summary>What the own wizard's device answers for a press that is repeated.</summary>
        internal static bool RepeatsDown(string button) { int skill = SkillOf(button); return skill >= 0 && _presses.IsDown(skill); }
        internal static bool RepeatsHeld(string button) { int skill = SkillOf(button); return skill >= 0 && _presses.IsHeld(skill); }
        internal static bool RepeatsUp(string button) { int skill = SkillOf(button); return skill >= 0 && _presses.IsUp(skill); }
        /// <summary>The own wizard does not feel this button: its press waits for the word about the one before it.</summary>
        internal static bool Hides(string button) { int skill = SkillOf(button); return skill >= 0 && ((_waiting & 1 << skill) != 0 || _presses.Hides(skill)); }
        internal static ushort RepeatedSeq => _presses.RepeatedSeq;
        internal static bool RepeatsAim(out Vector2 aim) => _presses.Aims(out aim);
        internal static bool RepeatsWithoutAim => _presses.AimsNowhere;
        internal static bool RepeatsPointer(out byte near) => _presses.Points(out near);

        /// <summary>The host's wizard is held by something, and the own one follows it.</summary>
        internal static bool Held => _held && Follows;

        private static bool Follows => _follow.Active(Time.unscaledTime);

        /// <summary>The host's push has just been given to the own wizard.</summary>
        internal static void Pushed()
        {
            _pushedUntil = Time.unscaledTime + LongestPushSec;
            _history.Reacted(NetManager.LastInputSeq);
        }

        private static bool IsPushed(Player own)
        {
            var body = own.GetComponent<Rigidbody2D>();
            bool moves = body != null && body.velocity.magnitude > RestSpeed;
            // Walking sets the speed anew, which ends a push, and so does a dash.
            if (HeldPush.IsOver(moves, own.fsm != null && own.fsm.currentStateName == "Run", own.fsm != null && own.fsm.currentState is Player.SkillState { isDash: true })) _pushedUntil = 0f;
            return moves && Time.unscaledTime < _pushedUntil;
        }

        // Instead of Correct, while the host says that the wizard is held, or while it is stunned by a
        // hit. A push of its own would start from another place and meet other bodies than on the host,
        // and no input counts until it is over. The news of the hit and the positions after it take the
        // same time to get here, so following costs none.
        internal static void Follow(Player own, Vector2 hostPosition, bool held)
        {
            float now = Time.unscaledTime;
            Vector2 before = own.transform.position;
            if (!Follows && !held && Vector2.Distance(before, hostPosition) > ReportOff)
                ThrottledLog.Info("own-hit", $"[Sync] The own wizard was hit on the host at {hostPosition}, here it was at {before}");
            else if (held && !Held)
                ThrottledLog.Info("own-held", $"[Sync] The own wizard is held or shoved on the host, at {hostPosition}");
            _held = held;
            _thrown = Vector2.zero;
            bool wasFollowing = Follows;
            Vector2 at = _follow.Next(before, hostPosition, now);
            var body = own.GetComponent<Rigidbody2D>();
            if (body != null)
            {
                if (!wasFollowing)
                {
                    _push = new HeldPush();
                    _pushedFrom = before;
                }
                _missing = Vector2.zero;
                TakePush(own, body);
                body.position = at;
                body.velocity = Vector2.zero;
            }
            own.transform.position = new Vector3(at.x, at.y, own.transform.position.z);
            _history.Reacted(_recordedSeq);
            _drift = Vector2.zero;
            _led.End();
            _offSince = -1f;
            OffBy = 0f;
        }

        // Other states that it follows in move the body themselves, and that ends with them.
        private static void TakePush(Player own, Rigidbody2D body)
        {
            if (!_held && own.fsm != null && own.fsm.currentStateName == "Hurt") _push.Take(body.velocity);
        }

        // The stun is over. The game takes no speed from a wizard then: the host's slides on, 1.2 units after a stun of
        // 40 ms (versus-match, 2026-12-27), and this one stood still. With blow after blow that added up.
        private static void LetGo(Player own)
        {
            if (!Follows) // no place of the host's came during the stun, so nothing was counted
            {
                _push = new HeldPush();
                _push.Take(_thrown);
                _pushedFrom = own.transform.position;
            }
            _follow.End();
            _thrown = Vector2.zero;
            _blowAt = Time.unscaledTime;
            _missing = _push.Missing((Vector2)own.transform.position - _pushedFrom);
            var body = own.GetComponent<Rigidbody2D>();
            bool casts = own.fsm.currentState is Player.SkillState; // the signature, which the host's begins later
            if (body != null) _missing += _push.GoesOn(body.drag, HeldPush.CutSec + Mathf.Max(0, NetManager.LastRttMs) / 1000f);
            var speed = _push.GiveBack();
            if (speed.magnitude <= RestSpeed || body == null) return;
            // The host's slides on in its signature too (PushInCast), unless the cast steers it.
            if (casts ? _castSteers : own.fsm.currentStateName != "Idle") return;
            body.velocity = speed;
            Pushed();
        }

        // Whatever ends the stun: the wizard's own frame, or the host's news. In slow pictures the news of the end comes first, and Correct with it. That ended the following
        // without LetGo, so the whole push was lost: 2.2 units (stun-edge 2026-12-29_23-46-28, short-stun-slow).
        private static void LetGoIfFree(Player own, bool byNews = false)
        {
            if (!(Follows ? !_held : _thrown != Vector2.zero) || WizardHitSync.Reacting(own)) return;
#if DEBUG
            if (byNews) StunsEndedByNews++;
#endif
            LetGo(own);
        }

        /// <summary>Guest: a blow of the host's has just stunned this wizard here. The next news of its place can come after the stun is over.</summary>
        internal static void Thrown(Player wizard)
        {
            if (Follows || !IsOwn(wizard) || wizard.fsm == null || wizard.fsm.currentStateName != "Hurt") return;
            var body = wizard.GetComponent<Rigidbody2D>();
            _thrown = body != null ? body.velocity : Vector2.zero;
        }

        private static Player? Own()
        {
            var wizards = GameController.playerScripts;
            int slot = NetManager.OwnSlot;
            return wizards != null && slot >= 0 && slot < wizards.Length ? wizards[slot] : null;
        }

        // place: the first position of a new wizard, or the host put it somewhere else. Always taken over.
        // hostFree: the host's wizard stands or walks. bothWalk: both are in a cast that walks (BothWalkInCast).
        internal static void Correct(Player own, Vector2 hostPosition, ushort applied, bool place, float limit, bool hostFree, bool bothWalk = false)
        {
            LetGoIfFree(own, true);
            _follow.End();
            if (!place && WaitsForItsCast()) return;
            LooksForAWayAlone(own);
            Vector2 now = own.transform.position;
            bool known = _history.TryGetNear(applied, hostPosition, hostFree || bothWalk, out Vector2 then);
            Vector2 off = hostPosition - (known ? then : now);
            OffBy = off.magnitude;
            _behind = _missing != Vector2.zero && IsPushed(own) ? hostPosition - now : Vector2.zero;
            _drift = Vector2.zero;
            bool ran = _history.TryGetRun(applied, out Vector2 way) && _history.Comparable(applied);
            bool hangs = _hang.Hear(hostPosition, way, ran && (hostFree || bothWalk) && !place && !WizardMoves.AheadOfHost && Time.timeScale > 0f, applied);
            if (!place && known && _history.Comparable(applied) && !WizardMoves.AheadOfHost && OffBy < FarOff) hangs &= !Lead(own, off, limit);
            else _led.End();
            if (_led.Active)
            {
                _hang.Clear();
                _offSince = -1f;
                _drift = off;
                return;
            }
            if (hangs)
            {
                ThrottledLog.Info("own-hung", $"[Sync] A corner holds the own wizard on one screen only: from {now} to the host's {hostPosition}");
#if DEBUG
                Plugin.Log.LogInfo($"[Sync] A corner, each find: {_hang.Found}, {Vector2.Distance(now, hostPosition):F2} units from the host's by now");
#endif
                _hang.Clear();
                _history.Clear(); // the steps since then began on the wrong side of the corner
                _offSince = -1f;
                Move(own, hostPosition);
                return;
            }
            _stands = known && _history.StandsSince(applied);
            if (!place)
            {
                if (WizardMoves.AheadOfHost)
                {
                    _offSince = -1f;
                    return;
                }
                // Not known: from before the history was cleared. The wizard has walked on since then.
                if (OffBy < FarOff && (!known || !_history.Comparable(applied)))
                {
                    _offSince = -1f;
                    return;
                }
                if (OffBy <= limit)
                {
                    _offSince = -1f;
                    if (OffBy > PositionHistory.Tolerance(_stands && hostFree)) _drift = off;
                    return;
                }
                if (_offSince < 0f) _offSince = _played.Now;
                if (OffBy < FarOff && !Stays)
                {
                    if (_stands || AfterBlow(own)) _drift = off;
                    return;
                }
            }
            _offSince = -1f;

            // What moved it since then, though it did nothing itself, is not its own: three wizards that a portal put on one spot pushed
            // each other apart, and the one here went 2.4 units past the host's place (playthrough-fire 2026-12-27_17-30-53, 425.2 s).
            Vector2 target = place && _stands ? hostPosition : now + off;
            if (OffBy >= FarOff)
            {
                // Moved to another place on one of the two PCs: the positions before say nothing any
                // more, and when both have moved it there is nothing left to do.
                _history.Clear();
                if (!place && Vector2.Distance(now, hostPosition) < FarOff) return;
                target = hostPosition;
            }
            // What the wizard did since then still counts, unless it leads through a wall.
            else if (Physics2D.Linecast(hostPosition, target, ChaosCollisions.layerAllWallAndObst).collider != null)
                target = hostPosition;
            bool overPit = WouldFall(own); // in the middle of a dash
            Move(own, target);
            // The host's wizard stopped at the edge of a pit, and this one walked past it: the steps since
            // then would end in the pit.
            if (!overPit && target != hostPosition && WouldFall(own))
            {
                target = hostPosition;
                Move(own, target);
            }
            _history.Corrected(target - now);
        }

        /// <summary>The host's place of this input says nothing about one that flies (WizardFlights): it is compared again once it has come down.</summary>
        internal static bool IsInFlight(Player own, ushort applied)
        {
            if (!_flight.Covers(WizardFlights.Covers(own), NetManager.LastInputSeq, applied)) return false;
            _follow.End();
            _led.End();
            _drift = Vector2.zero;
            _offSince = -1f;
            OffBy = 0f;
            return true;
        }

        private static bool Stays => _offSince >= 0f && (_played.Now - _offSince >= SettleSec || _played.Now < _elsewhereUntil);

        // SettleSec is there because most differences go by themselves. One that the host has named does not: its wizard met somebody and this one did not,
        // or the other way round. So it is led to the host's place as soon as the states show how far. They do once the leap is over and its last input has
        // come back: 0.3 s of a Flame Punch's leap, and a round trip.
        private const float ElsewhereSec = 0.75f;
        private static float _elsewhereUntil = float.MinValue; // played time

        /// <summary>The host's word shows that the own wizard's cast took it elsewhere.</summary>
        internal static void IsElsewhere() => _elsewhereUntil = _played.Now + ElsewhereSec + Mathf.Max(0, NetManager.LastRttMs) / 1000f;

        private static Player.SkillState? _movedAlone;

        /// <summary>
        /// The host refused the own wizard's dash. No blow stopped it here either, so it dashed to its end and then slid on 5 units away for 0.2 s until the difference
        /// had lasted long enough (moments-3 2026-12-28_23-26-28, 150.9 s). It is led back once the dash is over, not out of it. The same for every other
        /// arcana that takes its wizard along (a lunge, a leap).
        /// </summary>
        internal static void MovedAlone(Player.SkillState? arcana, ushort press)
        {
            _movedAlone = _wentAlone = arcana;
            var others = new ushort[InputState.Skills];
            for (int skill = 0; skill < others.Length; skill++) others[skill] = AttackDice.LastCast(NetManager.OwnSlot, skill).Press;
            _history.WentAlone(press, OwnPresses.FirstAfter(press, NetManager.NextInputSeq, others)); // a cast of this frame has that number
        }

        private static Player.SkillState? _wentAlone; // while its way, and the slide after it, is still being written down

        private static bool IsStillAlone(Player own) => own.fsm != null && (ReferenceEquals(own.fsm.currentState, _wentAlone) || own.fsm.currentStateName == "PlayerSlide");

        private static void LooksForAWayAlone(Player own)
        {
            if (_movedAlone == null || own.fsm != null && own.fsm.currentState is Player.SkillState skill && (skill.isDash || ReferenceEquals(skill, _movedAlone))) return;
            _movedAlone = null;
            IsElsewhere();
        }

        private static bool Lead(Player own, Vector2 off, float limit)
        {
            Vector2 now = own.transform.position;
            bool far = off.magnitude >= LedBack.From, was = _led.Active;
            bool leads = _led.Hear(off, far && BodyOverlaps.IsBodyNear(own, now, now + off), off.magnitude > limit && Stays, (far || was) && IsOpen(own, now, now + off),
                own.fsm != null && own.fsm.currentState is Player.SkillState skill && skill.isDash, Mathf.Max(0, NetManager.LastRttMs) / 1000f, _played.Now);
            if (!leads || was) return leads;
#if DEBUG
            TimesLed++;
#endif
            ThrottledLog.Info("own-led", $"[Sync] The own wizard is led from {now} to {now + off}, where the host has it");
            return true;
        }

        private static bool IsOpen(Player own, Vector2 from, Vector2 to) =>
            Physics2D.Linecast(from, to, ChaosCollisions.layerAllWallAndObst).collider == null && !PitReturn.IsPitBetween(own, from, to);

        // A dash that starts a moment later on the host is right again after it.
        private static bool AfterBlow(Player own) => Time.unscaledTime - _blowAt < PositionHistory.AfterBlowSec
            && !(own.fsm != null && own.fsm.currentState is Player.SkillState skill && skill.isDash);

        private static bool WouldFall(Player own) => own.fall != null && own.fall.CheckForFall();

        private static void Move(Player own, Vector2 to)
        {
#if DEBUG
            if (Vector2.Distance(own.transform.position, to) >= 1f) TimesPut++;
#endif
            var body = own.GetComponent<Rigidbody2D>();
            if (body != null) body.position = to;
            own.transform.position = new Vector3(to.x, to.y, own.transform.position.z);
        }

        private static readonly System.Reflection.MethodInfo TransitionToFall = HarmonyLib.AccessTools.Method(typeof(global::Fall), "TransitionToFall");

        private static readonly System.Reflection.MethodInfo IsOnPit = HarmonyLib.AccessTools.Method(typeof(global::Fall), "CheckOnPit");

        // Asked only while the host's wizard falls.
        internal static bool StandsFirmly(Player own) =>
            own.fsm != null && own.fsm.currentStateName == "Idle" && own.fall != null && !(bool)IsOnPit.Invoke(own.fall, null);

        // The host's wizard fell into a pit and this one did not: it goes to the same place and falls the game's way.
        internal static void Fall(Player own, Vector2 hostPosition)
        {
            if (own.fall == null) return;
            ThrottledLog.Info("own-fall", $"[Pit] The own wizard fell on the host at {hostPosition} and not here; it falls now.");
            GoToHosts(own, hostPosition);
            LetFall(own);
        }

        internal static void GoToHosts(Player own, Vector2 hostPosition)
        {
            Move(own, hostPosition);
            _history.Reacted(_recordedSeq);
            _drift = Vector2.zero;
            _offSince = -1f;
        }

        internal static void LetFall(Player wizard)
        {
            if (wizard.fall != null) TransitionToFall.Invoke(wizard.fall, null);
        }

        // The host put it somewhere else after its flight back out of a pit, or the pull of a room, had ended there. Here that flight still runs, and its last
        // step took the wizard to the end of the flight all the same, up to three units away; from there it glided back (last-shots-3 2026-12-29_20-16-36, 284.0 s).
        // So the flight ends, with its portal where it was going to. While the host's still falls it goes on, but to the new place.
        internal static void LandHere(Player own, bool hostFalls)
        {
            bool flies = own.fsm?.currentState is Player.PlayerTeleToLocState;
            if (FlightHome.EndsAtOnce(flies, hostMovedIt: true, hostFalls, hostFlies: false, hostDead: false)) PitReturn.EndFlight(own);
            else if (flies) SurvivalRoomSync.PulledTo.SetValue(own, (Vector2)own.transform.position);
        }

        // Dead on the host: nothing is left to predict, and the body lies where the host's lies. In a pit
        // the game would make it fall again and again.
        internal static void Lie(Player own, Vector2 hostPosition)
        {
            _follow.End();
            _thrown = Vector2.zero;
            _held = false;
            _drift = Vector2.zero;
            _offSince = -1f;
            OffBy = 0f;
            _history.Reacted(_recordedSeq);
            PlayerStateSync.Place(own, hostPosition);
        }

        /// <summary>Guest: what is still to be walked off, from the own wizard to the host's place (as WizardCopies.StillOff for the others).</summary>
        internal static Vector2 StillOff => _drift;

        // In the physics step, where moving the body does not disturb its smoothing.
        private static void Drift(Player __instance)
        {
            if ((_drift == Vector2.zero && _missing == Vector2.zero && !Follows) || !ReferenceEquals(__instance, Own())) return;
            var body = __instance.GetComponent<Rigidbody2D>();
            if (body == null) return;
            if (Follows)
            {
                // Its state ran just before and may have started to walk.
                TakePush(__instance, body);
                _push.Step(body.drag, Time.fixedDeltaTime);
                body.velocity = Vector2.zero;
                if (_follow.Moves(Time.unscaledTime)) body.position = _follow.At(Time.unscaledTime);
                return;
            }
            if (WizardFlights.Goes(__instance)) return; // it would lose this step of its way
            bool runs = __instance.fsm != null && __instance.fsm.currentStateName == "Run";
            float sec = PositionHistory.RealSec(Time.fixedDeltaTime, Time.timeScale);
            PayPush(__instance, body, sec);
            if (_led.Active)
            {
                Vector2 led = _led.Step(_drift, sec);
                body.position += led;
                _drift -= led;
                _history.Corrected(led);
                return;
            }
            Vector2 run = runs ? body.velocity * Mathf.Min(1f, Time.timeScale) : Vector2.zero;
            float speed = AfterBlow(__instance) ? PositionHistory.WalkedOffAfterBlow(_drift, run)
                : _stands && !runs ? PositionHistory.WalkedOffStanding(_drift.magnitude) : PositionHistory.WalkedOffPerSec(run.magnitude);
            Vector2 step = Vector2.ClampMagnitude(_drift, speed * sec);
            body.position += step;
            _drift -= step;
            _history.Corrected(step);
        }

        // What a stun was too short for. Not in a dash, where the host's can be behind in time only (AfterBlow). While it slides, the host's newest place is an older one of the
        // same slide, so it is never too far.
        private static void PayPush(Player own, Rigidbody2D body, float sec)
        {
            if (_missing == Vector2.zero) return;
            if (Time.unscaledTime > _missingUntil) _missing = Vector2.zero;
            if (!AfterBlow(own)) return;
            bool slides = _behind != Vector2.zero;
            Vector2 step = HeldPush.PayBack(_missing, slides ? _behind : _drift, sec);
            if (step == Vector2.zero) return;
            body.position += step;
            _missing -= step;
            if (slides) _behind -= step;
            else _drift -= step;
            _history.Corrected(step);
        }

        private static readonly AccessTools.FieldRef<Player, float> MeterValue = AccessTools.FieldRefAccess<Player, float>("overdriveValue");

        /// <summary>
        /// What the host says, or what stood there before, goes into the meter. The game's own setter takes no gain while the wizard carries DamageUpNoOverdrive. The host's meter can be
        /// full all the same, filled before that relic came, and then nobody but the host saw the signature ready, its owner included (soak-coop-3p 2026-12-30_16-33-58, 1427.3 s, for 21 s).
        /// </summary>
        internal static void SetMeter(Player wizard, float charge)
        {
            if (charge > wizard.OverdriveProgress && wizard.ignoreODValMod.CurrentValue) MeterValue(wizard) = Mathf.Clamp(charge, 0f, 100f);
            else wizard.OverdriveProgress = charge;
        }

        // Hits charge the signature, and only the host decides hits. Without this a guest's signature
        // would never be ready on the own screen, nor anyone else's.
        internal static void ApplyCharge(Player wizard, int slot, PlayerRow host, ushort applied)
        {
            float charge = host.Charge;
            bool charged = host.Charged;
            _hostMayUse[slot] = charged || host.Casting >= 0;
            ushort newest = slot == NetManager.OwnSlot ? NetManager.LastInputSeq : NetManager.RemoteInputs[slot].Seq;
            // The game calls a full meter ready in the next frame.
            bool full = HasSignature(wizard) || wizard.OverdriveProgress >= 100f;
            bool old = _meters[slot].IsOld(full, newest, applied);
            // Not if the copy is in that arcana already, as an ordinary cast: it cannot begin once more.
            if (_meters[slot].MissedFull(host.Uses, full) && slot != NetManager.OwnSlot && !CastsItsSignature(wizard))
            {
                Plugin.Log.LogInfo($"[Sync] P{slot} used its signature before this screen saw the meter full (input {applied} of {newest}): full now.");
                FillForUse(wizard, slot);
                return;
            }
            if (old)
            {
                _meters[slot].LeftAside(charged || charge >= 100f);
                return;
            }
            bool mistaken = _meters[slot].IsMistaken(wizard.overdriveReady, charged, Time.unscaledTime);
            // Ready here and not on the host: the button press that used it there is about to arrive. If it does not, this
            // wizard could use on this screen a signature that never happens.
            if (wizard.overdriveReady && !charged)
            {
                if (!mistaken) return;
                Plugin.Log.LogInfo($"[Sync] P{slot}'s signature was ready here only ({wizard.OverdriveProgress:F0}, host {charge:F0}): taken back. " +
                    (_usedIn[slot] < 0 ? "Never used here." : $"Last used here {Time.frameCount - _usedIn[slot]} frames ago (input {applied} of {newest})."));
                StatTakenBack++;
                wizard.ForceOverdriveExpire();
            }
            // Full and used up by news of one frame: the game has had no look at the full one yet, and the press that used it needs it.
            if (!charged && !wizard.overdriveReady && _filledIn[slot] == Time.frameCount) return;
            // The game makes it ready when it sees a full charge.
            bool fills = charged && !wizard.overdriveReady;
            SetMeter(wizard, fills ? 100f : charge);
            SignatureGivenBack.Heard(slot, fills && _meters[slot].IsGivenBack(applied));
            if (fills && _meters[slot].IsSoonAfterSpent(applied))
                Plugin.Log.LogInfo($"[Sync] P{slot}'s signature is ready again soon after it was used (input {applied} of {newest}).");
            _meters[slot].Took(wizard.OverdriveProgress, applied);
            if (wizard.OverdriveProgress >= 100f) _filledIn[slot] = Time.frameCount;
        }

        // Blows on enemies and wizards fill no meter here, as the host decides them. The things of a room take
        // theirs on every screen, as did the practice dummies then, and one of those filled the last bit of a meter that stood at 98 on the host: the signature glowed and sounded ready
        // for half a second, and ran out again (swing-turn 2026-12-28_16-12-24, 63.2 and 66.8 s). The host's number comes a moment later anyway.
        private static void BeforeFilling(AttackInfo __0, out float __state) =>
            __state = NetManager.IsConnected && !NetManager.IsHost && __0.entity is Player wizard ? wizard.OverdriveProgress : -1f;

        private static void AfterFilling(AttackInfo __0, float __state)
        {
            if (__state >= 0f && __0.entity is Player wizard && wizard.OverdriveProgress > __state) SetMeter(wizard, __state);
        }

        // The game calls a full meter ready in one frame and looks for the button of the signature in the next. When the news of the full meter and the press come
        // in one frame, a friend's copy cast the ordinary arcana with that press: 14 arrows were missing, the slow motion too, and half a second later the
        // meter ran out with its sound (refused-sweep-air 2026-12-28_10-13-25, 41.0 s, the third game). So the game's next look comes at once.
        private static bool BeforeSignature(Player __instance, out bool __state)
        {
            __state = __instance.overdriveReady;
            _couldUse = HasSignature(__instance);
            int slot = __instance.playerID;
            if (!_seesSpent && NetManager.IsConnected && __instance.fsm != null && StunnedInput.IceWins(__instance.fsm.queuedState)) return false;
            // The game casts a signature out of a stun while its button is down. A friend's meter that ran out on the host in the frame of the blow is still full here for
            // a moment (IsMistaken): the copy left its stun for a cast that never was (refused-sweep-earth 2026-12-28_08-23-47, 210.9 s, the third game).
            _queued = "";
            _noSignature = -1;
            _noSignature = __state && !(slot == NetManager.OwnSlot && NetManager.IsConnected ? OwnBegins(__instance) : MayBeginSignature(__instance)) ? slot : -1;
            return !__state || !NetManager.IsConnected || NetManager.IsHost || slot == NetManager.OwnSlot || slot < 0 || slot >= _meters.Length || _hostMayUse[slot]
                || __instance.fsm == null || __instance.fsm.currentStateName != "Hurt";
        }

        private static readonly SignatureStart _start = new SignatureStart();
        private static string _queued = "";
        private static int _noSignature = -1;

        /// <summary>While the game looks whether this wizard begins its signature: not now. The rest of that look goes on, for the meter runs out in it.</summary>
        internal static bool HidesSignatureButton(int slot) => slot == _noSignature;

        /// <summary>The button of the own wizard's signature, if it begins in this frame while that button was down already, else -1. The next input tells it as a press.</summary>
        internal static int StartsAnew => _start.Skill;
        internal static void PressSent(ushort seq, int signs) => _start.Sent(seq, signs);

        // The own wizard goes by the button, as in the game. False: not with a press that is repeated (OwnPresses), unless it was told as the signature. The host's wizard cast the
        // ordinary arcana with that one. If the button is still down after it, the signature begins with a press of its own.
        private static bool OwnBegins(Player own)
        {
            int skill = System.Array.IndexOf(own.assignedSkills, own.GetSignatureSkill());
            _queued = own.fsm != null ? own.fsm.queuedState ?? "" : "";
            if (skill < 0 || skill >= InputState.Skills || own.overdriveForceInstead.CurrentValue || !IsSignatureHeld(own)) return true;
            if (_presses.IsDown(skill)) return _presses.RepeatedSigns; // the others know of it by its first number
            _start.Begins(skill, InputCapture.AnyPlayerButtonDown(InputCapture.GameplayActions[skill]),
                NetManager.LastPress(own.playerID, skill), AttackDice.CastsSincePress(own.playerID, skill));
            return true;
        }

        // The game has just asked for the state of the signature.
        private static bool HasBegun(Player own) =>
            own.fsm != null && own.GetSignatureSkill() is Player.SkillState signature && signature.isUltimate && own.fsm.queuedState == signature.skillID && _queued != signature.skillID;

        /// <summary>
        /// Another player's wizard begins its signature only by a press that says so (SignatureStart). With the relic that gives something else for a full meter, that
        /// press is an ordinary cast too, and the button counts as in the game.
        /// </summary>
        internal static bool MayBeginSignature(Player wizard)
        {
            int slot = wizard.playerID;
            if (!NetManager.IsConnected || slot == NetManager.OwnSlot || slot < 0 || slot >= _meters.Length || wizard.overdriveForceInstead.CurrentValue) return true;
            int skill = System.Array.IndexOf(wizard.assignedSkills, wizard.GetSignatureSkill());
            return skill < 0 || skill >= InputState.Skills || !IsSignatureHeld(wizard)
                || SignatureStart.CopyBegins(NetManager.IsSignaturePress(slot, skill), NetManager.RemoteInputs[slot].PressedButtons.Contains(InputCapture.GameplayActions[skill]),
                    NetManager.IsHost || _hostMayUse[slot]);
        }

        private static bool IsSignatureHeld(Player wizard) =>
            wizard.inputDevice != null && wizard.GetSignatureSkill() is Player.SkillState signature && wizard.inputDevice.GetButton("Skill" + signature.skillSlot);

        private static void AfterSignature(Player __instance, bool __state)
        {
            _noSignature = -1;
            int slot = __instance.playerID;
            if (slot == NetManager.OwnSlot)
            {
                if (HasBegun(__instance)) _usedIn[slot] = Time.frameCount; // with two relics the meter stays full
                else _start.Over();
            }
            // Only a use empties the meter in here.
            if (_couldUse && !HasSignature(__instance) && slot >= 0 && slot < _uses.Length)
            {
                if (NetManager.IsHost) _uses[slot] = !_uses[slot];
                _usedIn[slot] = Time.frameCount;
                _meters[slot].Used();
            }
            if (slot >= 0 && slot < _mayUse.Length) _mayUse[slot] = HasSignature(__instance);
            if (__state || !__instance.overdriveReady || !NetManager.IsConnected || NetManager.IsHost || slot == NetManager.OwnSlot || slot < 0 || slot >= _meters.Length) return;
            int skill = System.Array.IndexOf(__instance.assignedSkills, __instance.GetSignatureSkill());
            if (skill < 0 || skill >= InputState.Skills || !_meters[slot].IsForSignature(NetManager.LastPress(slot, skill)) || !MayBeginSignature(__instance)) return;
            HandleOverdrive.Invoke(__instance, null);
        }

        private static bool CastsItsSignature(Player wizard)
        {
            var signature = wizard.GetSignatureSkill();
            return signature != null && wizard.fsm != null && wizard.fsm.currentState == signature;
        }

        private static bool _couldUse;
        private static readonly bool[] _uses = new bool[NetManager.MaxSlots]; // host: changes with each use of that wizard's signature
        internal static bool UsesOf(int slot) => slot < _uses.Length && _uses[slot];

        private static readonly int[] _usedIn = { -1, -1, -1, -1 }; // the picture in which each wizard used its signature here
        private static readonly bool[] _mayUse = new bool[NetManager.MaxSlots];

        /// <summary>This press of the own wizard, in this picture, used its signature.</summary>
        internal static bool UsedSignature(int slot, int skill) => _usedIn[slot] == Time.frameCount && IsSignature(slot, skill);

        /// <summary>From any thread: the signature of this wizard is ready here.</summary>
        internal static bool MayUseSignature(int slot) => _mayUse[slot];

        private static Player? WizardIn(int slot)
        {
            var players = GameController.playerScripts;
            return players != null && slot < players.Length ? players[slot] : null;
        }

        private static bool IsSignature(int slot, int skill)
        {
            var wizard = WizardIn(slot);
            var signature = wizard != null ? wizard.GetSignatureSkill() : null;
            return signature != null && ReferenceEquals(wizard!.assignedSkills[skill], signature);
        }

        /// <summary>Guest: the copy meets a press that used the signature, and its meter need not be full yet: that news can come later, or never.</summary>
        internal static void UseWithPress(int slot)
        {
            var wizard = WizardIn(slot);
            if (wizard == null || HasSignature(wizard)) return;
            Plugin.Log.LogInfo($"[Sync] P{slot}'s press used the signature before this screen knew that it was ready ({wizard.OverdriveProgress:F0}).");
            FillForUse(wizard, slot);
        }

        private static void FillForUse(Player wizard, int slot)
        {
            SetMeter(wizard, 100f);
            _meters[slot].FilledForUse();
            _filledIn[slot] = Time.frameCount;
        }

        private static readonly bool[] _hostMayUse = new bool[NetManager.MaxSlots]; // its meter is full there, or it casts
        private static readonly int[] _filledIn = new int[NetManager.MaxSlots]; // the picture in which news filled the meter
        private static bool _seesSpent;

        /// <summary>
        /// Guest: the slow motion of this wizard's refused signature is about to end. The game takes a used meter for one that has run out as it looks at it in the next frame, and plays the
        /// sound of that only while the time runs at its full pace. If the word comes in that very frame, before the look, or ice keeps the game from looking, a signature that comes back
        /// a moment later ran out aloud (moments-random 2026-12-31_01-53-58, 81.0 s). So the game looks now.
        /// </summary>
        internal static void SeesSpentMeter(int slot)
        {
            var wizard = WizardIn(slot);
            if (wizard == null || !wizard.overdriveReady || HasSignature(wizard)) return;
            _seesSpent = true;
            try { HandleOverdrive.Invoke(wizard, null); }
            finally { _seesSpent = false; }
        }

        private static readonly System.Reflection.MethodInfo HandleOverdrive = AccessTools.DeclaredMethod(typeof(Player), "HandleOverdrive");

        // The game empties the meter when the signature is used, but calls it ready until the next frame.
        internal static bool HasSignature(Player wizard) => wizard.overdriveReady && wizard.OverdriveProgress > MeterEmpty(wizard);
    }
}
