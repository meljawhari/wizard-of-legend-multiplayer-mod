using System;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Measures how the game feels to the player at this screen and writes it into the recording as
    /// "feel" records. Does nothing unless SyncRecorder is recording.
    ///   inputDelayMs  own skill button pressed -> own wizard starts that skill, on this screen
    ///   hostDelayMs   guest: the same press -> the host's answer that it has that input arrives here.
    ///                 A full round trip; the host's wizard acts about half of it earlier.
    ///   snapDist      guest: the host's position moved the own wizard by this much (units)
    ///   offDist       guest: how far the own wizard's predicted position was off (units), 10 times a
    ///                 second, also when it is corrected too slowly for snapDist to see
    ///   lineSilentMs  guest: so long nothing came from the host while there were wizards, noted where it arrives and not in the frames of this game
    ///   slowMs        test builds: a frame of 25 ms up to HitchMs that took half as long again as is usual
    ///   loadingMs     a frame longer than HitchMs while a level loads
    ///   hitchMs       a frame longer than HitchMs, level loads left out; in test builds with its causes (FrameCauses)
    ///   frameP95Ms, frameP99Ms   over the last FrameWindowSec
    /// Times have the resolution of one frame. A press from a keyboard or controller that is answered
    /// in the frame it arrives in counts as 0 ms, a scripted one too.
    /// </summary>
    [ModFeature]
    internal static class FeelMetrics
    {
        internal const string InputDelay = "inputDelayMs";
        internal const string HostDelay = "hostDelayMs";
        internal const string Snap = "snapDist";
        internal const string Off = "offDist";
        internal const string Silent = "lineSilentMs";
        internal const float HitchMs = 50f;
#if DEBUG
        private const float SlowMs = 25f;
        private static float _usualFrame;
#endif
        private const int LeastSilenceMs = 100; // the host sends 60 times a second

        private const int SkillButtons = 6;
        private const float FrameWindowSec = 10f;
        // A skill that has not started by then was refused (cooldown), which is not a delay.
        private const float ReactionLimitSec = 0.5f;
        private const float AnswerLimitSec = 10f;
        private const float MinSnap = 0.01f;
        private const float OffIntervalSec = 0.1f;

        private struct Press
        {
            public float At;
            public int Skill;
            public ushort Seq;
            public bool WaitsForWizard, WaitsForHost;
        }

        private static Press _press;
        private static bool _wasFree;
        private static bool _wasOn;
        private static readonly LineSilence _silence = new LineSilence();

        private static Player? _movedPlayer; // the own wizard, if a host position is about to be applied
        private static Player? _placedPlayer; // the wizard whose first host position has been applied
        private static Vector2 _positionBefore;
        private static float _nextOffAt;

        private static readonly List<float> _frames = new List<float>();
        private static float _frameWindowEnd;

#if DEBUG
        /// <summary>Every value as it is recorded, for the feel scenarios.</summary>
        internal static event Action<string, float>? Measured;
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            // Around "input capture" (100) and around "player state" (605).
            Pump.Add(101, "feel: input", () => AfterInput());
            Pump.Add(604, "feel: before player state", () => BeforePlayerState());
            Pump.Add(606, "feel: after player state", () => AfterPlayerState());
        }

        private static void Report(string metric, float value)
        {
            SyncRecorder.Feel(metric, value);
#if DEBUG
            Measured?.Invoke(metric, value);
#endif
        }

        private static Player? OwnWizard()
        {
            var players = GameController.playerScripts;
            int slot = InputCapture.LocalSlot;
            return players != null && slot < players.Length ? players[slot] : null;
        }

        private static bool AnyWizard()
        {
            var players = GameController.playerScripts;
            if (players != null)
                foreach (var player in players)
                    if (player != null) return true;
            return false;
        }

        private static void AfterInput()
        {
            if (SyncRecorder.On != _wasOn)
            {
                _wasOn = SyncRecorder.On;
                _press = new Press();
                _wasFree = false;
                _placedPlayer = null;
                _frames.Clear();
                _frameWindowEnd = Time.unscaledTime + FrameWindowSec;
            }
            if (!_wasOn) return;
            MeasureFrame();
            if (_press.WaitsForWizard || _press.WaitsForHost || !_wasFree || InputCapture.OwnPlayerInMenu()) return;

            for (int i = 0; i < SkillButtons; i++)
            {
                if (!InputCapture.AnyPlayerButtonDown(InputCapture.GameplayActions[i])) continue;
                _press = new Press
                {
                    At = Time.unscaledTime,
                    Skill = i,
                    Seq = NetManager.LastInputSeq, // a press is sent in the frame it happens
                    WaitsForWizard = true,
                    WaitsForHost = !NetManager.IsHost,
                };
                return;
            }
        }

        private static void MeasureFrame()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            if (LoadingScreen.loading)
            {
                if (ms > HitchMs) Report("loadingMs", ms); // the countdown of a versus round runs behind the loading screen already
                return;
            }
            _frames.Add(ms);
            if (ms > HitchMs)
            {
                Report("hitchMs", ms);
#if DEBUG
                FrameCauses.Report();
#endif
            }
#if DEBUG
            // The comparison asks which entries were made in one frame, and a slow one takes longer over them (SyncCompare, Recording.SameFrame).
            else if (ms > SlowMs && ms > 1.5f * _usualFrame) Report("slowMs", ms);
            _usualFrame = _usualFrame <= 0f ? ms : Mathf.Lerp(_usualFrame, Mathf.Min(ms, HitchMs), 0.05f);
#endif
            if (Time.unscaledTime < _frameWindowEnd) return;
            Report("frameP95Ms", Percentile(_frames, 0.95f));
            Report("frameP99Ms", Percentile(_frames, 0.99f));
            _frames.Clear();
            _frameWindowEnd = Time.unscaledTime + FrameWindowSec;
        }

        // An arena makes its wizards anew for each round.
        private static void ForgetGone()
        {
            if (_placedPlayer == null) _placedPlayer = null; // Unity's null: one that is gone
            if (_movedPlayer == null) _movedPlayer = null;
        }

        private static void BeforePlayerState()
        {
            _movedPlayer = null;
            if (!_wasOn || NetManager.IsHost || NetManager.PendingPlayerState == null) return;
            var own = OwnWizard();
            if (own == null) return;
            _movedPlayer = own;
            _positionBefore = PositionOf(own);
        }

        private static void AfterPlayerState()
        {
            int silence = _silence.Counts(NetManager.TakeLongestSilenceMs(), AnyWizard(), NetManager.LocalClockMs);
            if (!_wasOn) return;
            if (silence >= LeastSilenceMs && !LoadingScreen.loading) Report(Silent, silence);
            if (_movedPlayer != null)
            {
                float distance = Vector2.Distance(_positionBefore, PositionOf(_movedPlayer));
                // The first position of a new wizard puts it in its place, that is not a correction.
                if (distance > MinSnap && ReferenceEquals(_placedPlayer, _movedPlayer)) Report(Snap, distance);
                _placedPlayer = _movedPlayer;
                if (Time.unscaledTime >= _nextOffAt)
                {
                    _nextOffAt = Time.unscaledTime + OffIntervalSec;
                    Report(Off, OwnActionPrediction.OffBy);
                }
            }

            var state = OwnWizard()?.fsm?.currentState;
            float waited = Time.unscaledTime - _press.At;
            if (_press.WaitsForWizard)
            {
                if (state is Player.SkillState skill && skill.skillSlot == _press.Skill)
                {
                    _press.WaitsForWizard = false;
                    Report(InputDelay, waited * 1000f);
                }
                else if (waited > ReactionLimitSec) _press.WaitsForWizard = false;
            }
            if (_press.WaitsForHost)
            {
                if (Reached(PlayerStateSync.AppliedInputSeq, _press.Seq))
                {
                    _press.WaitsForHost = false;
                    Report(HostDelay, waited * 1000f);
                }
                else if (waited > AnswerLimitSec) _press.WaitsForHost = false;
            }
            _wasFree = state != null && (state.name == "Idle" || state.name == "Run");
        }

        // The counter wraps at 65536.
        private static bool Reached(ushort applied, ushort wanted) => unchecked((short)(applied - wanted)) >= 0;

        // The physics body, as PlayerStateSync does: the transform follows it later.
        private static Vector2 PositionOf(Player player)
        {
            var body = player.GetComponent<Rigidbody2D>();
            return body != null ? body.position : (Vector2)player.transform.position;
        }

        /// <summary>-1 without values.</summary>
        internal static float Percentile(List<float> values, float q)
        {
            if (values.Count == 0) return -1f;
            var sorted = new List<float>(values);
            sorted.Sort();
            return sorted[(int)(q * (sorted.Count - 1))];
        }
    }
}
