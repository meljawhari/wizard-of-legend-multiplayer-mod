#if DEBUG
using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps after-<swing>-<owner> of held-casts, on both screens: a wizard holds the button of a basic arcana until its last swing goes off charged, and then holds another
    // arcana with no swing between. How long each screen had that one in the wizard's hand.
    internal sealed class AfterChargedSwing
    {
        // Every Player.NegMeleeState of the game.
        internal static readonly string[] Swings = { "UseIceChargeSwordBasic", "UseChaosScytheBasic", "UseLightningFistBasic", "UseEarthAxeBasic", "UseAirStreakBasic", "FlameStrikeBasic" };
        internal const float HoldsSec = 0.6f, LimitSec = 12f;
        private const float LongestSwingsSec = 4f, RestSec = 0.1f, SameSec = 0.15f, LeastSec = 0.3f;
        private const int SwingSlot = 0, ArcanaSlot = 2;

        private string _swing = "", _held = "", _button = "";
        private int _caster = -1;
        private bool _go, _down, _swung, _pressed, _charged, _began, _over;
        private float _releaseAt, _freeAt, _beganAt, _lasted;

        /// <summary>One that charges, and one that asks for its button by itself.</summary>
        internal static string HeldAfter(string swing) => Array.IndexOf(Swings, swing) % 2 == 0 ? "UseWaterBall" : "ThrowIceLance";

        internal void Arm(string swing, int caster)
        {
            _swing = swing;
            _held = HeldAfter(swing);
            _caster = caster;
            _go = _down = _swung = _pressed = _charged = _began = _over = false;
            _freeAt = _lasted = 0f;
            if (caster != InputCapture.LocalSlot) return;
            var own = GameController.playerScripts[caster];
            var arcana = own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, SwingSlot, new RunArcana { Id = _swing });
            Wardrobe.Put(arcana, ArcanaSlot, new RunArcana { Id = _held });
            PlayerConfigSync.GiveArcana(own, arcana, PlayerConfigSync.ArcanaOf(own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        internal bool IsWorn(Player wizard) => PlayerConfigSync.Is(wizard.assignedSkills[SwingSlot], new RunArcana { Id = _swing }) && PlayerConfigSync.Is(wizard.assignedSkills[ArcanaSlot], new RunArcana { Id = _held });

        internal void Go() => _go = true;

        // In each frame.
        internal void Watch(Player wizard, float now)
        {
            var cast = wizard.fsm.currentState as Player.SkillState;
            if (cast is Player.NegMeleeState swing && swing.skillID == _swing && !swing.useBaseMAS && swing.holdReleased && swing.isCharged) _charged = true;
            bool inHand = cast != null && cast.skillID == _held && !cast.holdReleased && !cast.skillExecuted;
            if (inHand && !_began)
            {
                _began = true;
                _beganAt = now;
            }
            if (!_began || _over) return;
            _lasted = now - _beganAt;
            _over = !inHand;
        }

        internal bool IsOver => _over;

        internal string Text() => $"{(_charged ? "charged" : "plain")} {_lasted.ToString("F2", CultureInfo.InvariantCulture)}";

        // The caster's own screen. isFree: its wizard stands or walks.
        internal InputState Poll(Player own, bool isFree, float now)
        {
            var state = new InputState { AimVector = Vector2.up };
            if (_down)
            {
                _down = now < _releaseAt && !(_button == InputCapture.GameplayActions[SwingSlot] && _charged);
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(_button);
                return state;
            }
            if (!_go || _pressed || !isFree)
            {
                _freeAt = 0f;
                return state;
            }
            if (_freeAt == 0f) _freeAt = now;
            if (now - _freeAt < RestSec || _swung && !_charged) return state; // not charged: the verdict says so
            int slot = _swung ? ArcanaSlot : SwingSlot;
            if (!own.assignedSkills[slot].IsReady()) return state;
            if (_swung) _pressed = true;
            else _swung = true;
            _down = true;
            _releaseAt = now + (_pressed ? HoldsSec : LongestSwingsSec);
            _button = InputCapture.GameplayActions[slot];
            state.PressedButtons.Add(_button);
            state.HeldButtons.Add(_button);
            return state;
        }

        /// <summary>"" = right. own, copy: what the caster's screen and the other one say (Text).</summary>
        internal static string Judge(string own, string copy)
        {
            string[] here = own.Split(' '), there = copy.Split(' ');
            if (here.Length != 2) return "proves nothing: nothing was held on its player's own screen";
            float held = float.Parse(here[1], CultureInfo.InvariantCulture);
            if (here[0] != "charged") return "proves nothing: the swing before it was not charged";
            if (held < LeastSec) return "proves nothing: it was not held";
            if (there.Length != 2) return "the other screen has not let go of it yet";
            if (there[0] != "charged") return "the swing before it was not charged on the other screen";
            return Mathf.Abs(float.Parse(there[1], CultureInfo.InvariantCulture) - held) < SameSec ? "" : "it was in the hand for another time on the other screen";
        }
    }
}
#endif
