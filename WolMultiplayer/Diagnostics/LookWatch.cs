using System;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: which picture (animation clip) one wizard or enemy shows, and how evenly it moves, looked at in every frame.
    /// Makes no garbage but for one record a second and one for each clip that was shown, and for the name of each clip once.
    /// </summary>
    internal sealed class LookWatch
    {
        private const float EverySec = 1f, Back = 0.02f, LongestSec = 1000f; // endless while it is held still
        private const int NameTries = 20;
        private static readonly Dictionary<int, string> _names = new Dictionary<int, string>(); // by the state of the animator
        private static readonly Dictionary<int, int> _tries = new Dictionary<int, int>();

        private readonly MotionMeter _meter = new MotionMeter();
        private Entity? _body;
        private int _state, _puts, _frame;
        private float _shown, _nextAt;
        private long _since; // by the recorder's clock, which each row has: another one differs by all that this frame had done before
        private float _from, _played; // of the clip shown now: how far it was at first, and for how long in the game's time
        private float _mirrored; // of _played
        private float _length;   // of the clip, in seconds
        private float _stoodAt = Moved; // it stood still there from its first frame to the one before the last, and was put further on in that; else Moved
        private const float Moved = -1f;
        // Of one that was there for a single frame nothing is counted; by the frame in which it is over the body has turned for the next one: knights seemed
        // to strike to the other side for 21 ms (helpers 2026-12-28_06-31-17, 95.1 s, and spells-chaos 06-33-36, 29.8 s).
        private ShownSide _side;
        private bool _beganLeft;
        private string[]? _over;

        /// <summary>The game has destroyed whom it looked at last. No body yet: false.</summary>
        internal bool BodyIsGone => _body is object && _body == null;

        /// <summary>Names nobody any more. The next one begins as a new body does.</summary>
        internal void LetGo()
        {
            _body = null;
            States = null;
        }

        internal string Key = ""; // of a helper
        internal FSM? States;     // of a helper: the machine whose states are recorded
        internal string Clip { get; private set; } = "";

        /// <summary>The fields of a "pic" record, once after a clip was over or began again: its name, how far it was as it came and as it went
        /// (1 = its end, a round one counts on), how long it was shown, in the game's time and in real time, and which part of that it was mirrored: the game
        /// has no pictures to the left and takes those to the right. Then how long the whole clip is.</summary>
        internal string[]? TakeOver()
        {
            var row = _over;
            _over = null;
            return row;
        }

        /// <summary>The same for the clip that is still shown as the body goes: a dead enemy can be gone before another one begins, and its last was missing then.</summary>
        internal string[]? TakeLast()
        {
            if (_played <= 0f) return null;
            Over();
            _played = 0f;
            return TakeOver();
        }

        private void Over()
        {
            if (Clip.Length > 0)
                _over = new[]
                {
                    Clip, RecordWriter.Num(_from), RecordWriter.Num(_stoodAt != Moved ? _stoodAt : _shown), RecordWriter.Int(Mathf.RoundToInt(_played * 1000f)),
                    RecordWriter.Int((int)(SyncRecorder.HostMs() - _since)),
                    RecordWriter.Num(_played > 0f ? _mirrored / _played : _beganLeft ? 1f : 0f),
                    RecordWriter.Int(_length < LongestSec ? Mathf.RoundToInt(_length * 1000f) : 0)
                };
        }

        private void Begins(float at)
        {
            _from = at;
            _played = _mirrored = 0f;
            _stoodAt = Moved;
            _frame = 0;
            _since = SyncRecorder.HostMs();
            _beganLeft = _side.Left;
        }

        /// <summary>The fields of a "move" record when one is due, else null.</summary>
        /// <param name="puts">How often a wizard has been put somewhere else at once (WizardMoves.PutsOf).</param>
        internal string[]? Frame(Entity body, int puts = 0)
        {
            if (puts != _puts) _meter.Placed();
            _puts = puts;
            if (!ReferenceEquals(body, _body) || LoadingScreen.loading || !body.gameObject.activeInHierarchy)
            {
                _body = body;
                _meter.Forget();
                _state = 0;
                Clip = "";
                _nextAt = Time.unscaledTime + EverySec;
                return null;
            }
            // Entity.SetXScale. While Chaos Drop has the wizard out of sight it turns unseen, and at another moment on each screen (refused-sweep-chaos
            // 2026-12-28_07-39-31, 88.1 s): the side that was seen last counts.
            _side.Look(body.spriteRenderer == null || body.spriteRenderer.gameObject.activeInHierarchy ? body.transform.localScale.x < 0f : (bool?)null);
            var picture = Look(body.anim);
            Vector3 at = body.transform.position;
            // Slow motion and a pause slow down the pictures and the ways alike.
            _meter.Frame(at.x, at.y, Time.deltaTime, picture);
            if (Time.unscaledTime < _nextAt) return null;
            _nextAt = Time.unscaledTime + EverySec;
            string[]? row = !_meter.SaysSomething ? null : new[]
            {
                RecordWriter.Num(_meter.Way), RecordWriter.Int(_meter.BackSteps), RecordWriter.Num(_meter.LongestBack), RecordWriter.Num(_meter.Jump),
                RecordWriter.Int(_meter.Uneven), RecordWriter.Int(_meter.GlideMs), RecordWriter.Int(_meter.TreadMs), RecordWriter.Int(_meter.Restarts),
                RecordWriter.Num(_meter.StoodWay)
            };
            _meter.Clear();
            return row;
        }

        private MotionMeter.Picture Look(Animator? anim)
        {
            if (anim == null || !anim.isActiveAndEnabled || anim.runtimeAnimatorController == null || anim.layerCount == 0) return MotionMeter.Picture.Other;
            var state = anim.GetCurrentAnimatorStateInfo(0);
            int id = state.shortNameHash;
            // One that goes round counts on; only a new start sets it back.
            bool again = id == _state && state.normalizedTime < _shown - Back;
            if (again) _meter.Restarted();
            if (again || id != _state)
            {
                Over();
                Begins(state.normalizedTime);
            }
            else
            {
                float stood = _shown == _from ? _played : -1f;
                _played += Time.deltaTime;
                _mirrored += _side.LeftSec(Time.deltaTime);
                bool put = (_frame <= PictureStart.Frames || stood >= 0f) && PictureStart.IsPut(++_frame, _shown, state.normalizedTime, state.length, Time.deltaTime, stood);
                if (put) _from = state.normalizedTime;
                _stoodAt = !put && stood >= 0f && PictureStart.Jumps(_shown, state.normalizedTime, state.length, Time.deltaTime) ? _shown : Moved;
            }
            _shown = state.normalizedTime;
            _length = state.length;
            if (id != _state || Clip.Length == 0)
            {
                _state = id;
                Clip = NameOf(id, anim);
            }
            return Clip.StartsWith("Idle", StringComparison.Ordinal) ? MotionMeter.Picture.Stands
                : Clip.StartsWith("Run", StringComparison.Ordinal) || Clip.StartsWith("Walk", StringComparison.Ordinal) ? MotionMeter.Picture.Walks
                : MotionMeter.Picture.Other;
        }

        // An animator can have no clip for a frame or two; one without a name goes by its number.
        private static string NameOf(int state, Animator anim)
        {
            if (_names.TryGetValue(state, out string name)) return name;
            var clips = anim.GetCurrentAnimatorClipInfo(0);
            if (clips.Length > 0 && clips[0].clip != null) return _names[state] = clips[0].clip.name;
            _tries.TryGetValue(state, out int tries);
            _tries[state] = tries + 1;
            return tries < NameTries ? "" : _names[state] = "#" + RecordWriter.Int(state);
        }
    }
}
