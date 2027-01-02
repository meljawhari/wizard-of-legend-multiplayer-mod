#if DEBUG
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps whirl-behind-<caster> of whirl-behind(-versus), on both screens: a wizard whirls to the right against a wall (Whirlwind), its player lets go of the stick and holds the basic arcana, aimed to the
    // left. The own wizard goes over to that as soon as the whirl allows it, and looks to the left then. Its copy on the other screen is kept in the whirl for LateSec longer, as one that is behind
    // by so much (moments-random 2026-12-30_20-39-04, 134.1 s: 0.12 s). It has to go on as it went.
    internal sealed class WhirlBehind
    {
        internal const string Arcana = "UseWhirlwind";
        internal const string RoomScene = "IceBossLevel"; // a wide, empty room: in the hub no place has so much ground before a wall
        internal const float WallAhead = 3f, RoomBehind = 3f;
        internal const string Good = "ok";
        private const int WhirlSlot = 2, SwingSlot = 0;
        private const float LateSec = 0.15f;       // at 12 to 14 units a second that is two units
        private const float MostBack = 0.3f;       // two physics steps of the whirl
        private const int FewestPictures = 4;
        private const float StickSec = 0.3f, TapSec = 0.1f, OverSec = 0.5f, LongestSec = 6f;

        private static WhirlBehind? _running;
        private Player? _wizard;
        private bool _go, _pressed, _whirled, _swung, _whirlDown, _swingDown;
        private float _pressedAt, _whirlAt, _overAt, _swungAt;
        private float _behindSince, _farthest, _back;
        private int _pictures, _turned;

        internal string Said { get; private set; } = "";

        internal WhirlBehind()
        {
            _running = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseWhirlwind), nameof(Player.UseWhirlwind.Update)),
                prefix: new HarmonyMethod(typeof(WhirlBehind), nameof(StaysInIt)), postfix: new HarmonyMethod(typeof(WhirlBehind), nameof(Looked)));
        }

        internal static bool IsWorn(Player wizard) => PlayerConfigSync.Is(wizard.assignedSkills[WhirlSlot], new RunArcana { Id = Arcana });

        internal static void Wear(Player own)
        {
            var arcana = own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, WhirlSlot, new RunArcana { Id = Arcana });
            PlayerConfigSync.GiveArcana(own, arcana, PlayerConfigSync.ArcanaOf(own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        internal void Arm(Player wizard)
        {
            _wizard = wizard;
            _go = _pressed = _whirled = _swung = _whirlDown = _swingDown = false;
            _overAt = _behindSince = _back = 0f;
            _pictures = _turned = 0;
            Said = "";
        }

        internal void Go() => _go = true;

        internal bool IsAt(Player own) => (_go || _whirlDown || _swingDown) && own != null && own == _wizard;

        internal void Stop() => _go = false;

        // The caster's own screen.
        internal void Press(InputState state, Player own, bool isFree, float now)
        {
            string whirl = InputCapture.GameplayActions[WhirlSlot], swing = InputCapture.GameplayActions[SwingSlot];
            bool rests = _whirled && now - _whirlAt >= StickSec;
            state.AimVector = rests ? Vector2.left : Vector2.right;
            if (_go && !rests) state.MoveVector = Vector2.right;
            if (_whirlDown)
            {
                _whirlDown = now - _pressedAt < TapSec;
                (_whirlDown ? state.HeldButtons : state.ReleasedButtons).Add(whirl);
            }
            else if (_go && !_pressed && isFree && own.assignedSkills[WhirlSlot].IsReady())
            {
                _pressed = _whirlDown = true;
                _pressedAt = now;
                state.PressedButtons.Add(whirl);
                state.HeldButtons.Add(whirl);
            }
            if (_swingDown)
            {
                _swingDown = _go && !(_swung && now - _swungAt > TapSec);
                (_swingDown ? state.HeldButtons : state.ReleasedButtons).Add(swing);
            }
            else if (_go && rests && !_swung)
            {
                _swingDown = true;
                state.PressedButtons.Add(swing);
                state.HeldButtons.Add(swing);
            }
        }

        /// <summary>Every frame, on both screens.</summary>
        internal void Look(float now, bool isOwn)
        {
            if (!_go || Said != "" || _wizard == null) return;
            var state = _wizard.fsm.currentState;
            if (state is Player.UseWhirlwind)
            {
                if (!_whirled) _whirlAt = now;
                _whirled = true;
                return;
            }
            if (!_whirled) return;
            if (_overAt == 0f) _overAt = now;
            if (state is Player.MeleeAttackState && !_swung)
            {
                _swung = true;
                _swungAt = now;
            }
            if (now - _overAt < OverSec) return;
            if (isOwn) Said = _swung ? Good : "nothing was tested, the own wizard did not go over to the next arcana";
            else if (_pictures < FewestPictures) Said = $"nothing was tested, the copy was behind for {_pictures} pictures";
            else Said = _back <= MostBack && _turned == 0 ? Good : $"the copy went {Hundredths(_back)} back and looked to the left in {_turned} of {_pictures} pictures";
        }

        private static string Hundredths(float number) => number.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

        private static bool IsTheCopy(Player.UseWhirlwind whirl) =>
            _running is { _go: true, _wizard: not null } && ReferenceEquals(whirl.parent, _running._wizard) && whirl.parent.playerID != NetManager.OwnSlot;

        // Until LateSec after its player's own wizard has gone on, the copy's whirl does not come to the part in which another arcana may begin.
        private static void StaysInIt(Player.UseWhirlwind __instance, ref bool ___intervalThresholdHit, ref bool ___movementDone)
        {
            if (!IsTheCopy(__instance)) return;
            float now = Time.time;
            if (now - _running!._whirlAt > LongestSec) return;
            if (_running._behindSince == 0f && CastHands.IsBehindItsPlayer(__instance.parent.playerID))
            {
                _running._behindSince = now;
                _running._farthest = __instance.parent.transform.position.x;
            }
            if (_running._behindSince > 0f && now - _running._behindSince >= LateSec) return;
            if (___intervalThresholdHit || ___movementDone) Diagnostics.SyncRecorder.StepApart("the copy of a wizard is kept in its Whirlwind for longer");
            ___intervalThresholdHit = ___movementDone = false;
        }

        private static void Looked(Player.UseWhirlwind __instance)
        {
            if (!IsTheCopy(__instance) || _running!._behindSince == 0f || !ReferenceEquals(__instance.parent.fsm.currentState, __instance)) return;
            _running._pictures++;
            if (__instance.parent.facingDirection == FacingDirection.Left) _running._turned++;
            float x = __instance.parent.transform.position.x;
            _running._farthest = Mathf.Max(_running._farthest, x);
            _running._back = Mathf.Max(_running._back, _running._farthest - x);
        }
    }
}
#endif
