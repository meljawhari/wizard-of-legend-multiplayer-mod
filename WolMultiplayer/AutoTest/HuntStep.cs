#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // For the steps hunts-* of helpers, on both screens: how long the seekers of this cast rolled at the pace of the hunt, and at the ordinary one. On one of the two screens
    // they see nobody in that time, as a copy does whose places are a little others.
    internal sealed class HuntStep
    {
        internal const string OnlyHost = HelpersPlan.OnlyHostHunts, OnlyGuest = HelpersPlan.OnlyGuestHunts, Mark = "rolled ";
        private const float SeesNobody = 0.01f; // units
        private const float LooksFor = 2.5f;    // s
        private const float Quick = 2f;         // the game's own are 1 and 4
        private const float Enough = 0.15f;     // s: nine pictures
        private const float Late = 0.1f;        // s: a word is on its way, and the next sending can be 50 ms away

        private readonly Dictionary<Seeker, float> _saw = new Dictionary<Seeker, float>(); // how far each saw before
        private static readonly AccessTools.FieldRef<Seeker.SeekerIdleState, bool> Hunts = AccessTools.FieldRefAccess<Seeker.SeekerIdleState, bool>("homing");
        private bool _blind;
        private float _begunAt, _quick, _slow;
        private int _sawSomebody;

        internal bool HasBegun { get; private set; }
        internal bool IsOver => HasBegun && Time.unscaledTime - _begunAt > LooksFor;

        internal static bool Is(string kind) => kind == OnlyHost || kind == OnlyGuest;

        internal void Arm(string kind, bool isHost)
        {
            Free();
            _blind = isHost ? kind == OnlyGuest : kind == OnlyHost;
            HasBegun = false;
            _quick = _slow = 0f;
            _sawSomebody = 0;
        }

        // In each frame.
        internal void Look(IEnumerable<Seeker> seekers)
        {
            foreach (var seeker in seekers)
            {
                if (!HasBegun)
                {
                    HasBegun = true;
                    _begunAt = Time.unscaledTime;
                }
                if (IsOver) return;
                if (_blind)
                {
                    Diagnostics.SyncRecorder.StepApart("the seekers see nobody on this screen");
                    // Again and again: the game sets it as a seeker starts.
                    if (seeker.homingRadius > SeesNobody) _saw[seeker] = seeker.homingRadius;
                    seeker.homingRadius = SeesNobody;
                }
                if (seeker.fsm == null || seeker.fsm.currentStateName != "Idle") continue;
                if (seeker.fsm.currentState is Seeker.SeekerIdleState look && Hunts(look)) _sawSomebody++; // this screen's own look
                if ((int)seeker.facingDirection > 3) continue; // it does not roll yet
                if (seeker.anim.speed > Quick) _quick += Time.deltaTime;
                else _slow += Time.deltaTime;
            }
        }

        /// <summary>They see as far as before.</summary>
        internal void Free()
        {
            foreach (var one in _saw)
                if (one.Key) one.Key.homingRadius = one.Value;
            _saw.Clear();
            _blind = false;
        }

        internal string Text() => Mark + string.Join(" ", new[] { _quick, _slow, _sawSomebody }.Select(n => n.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        internal static List<string> Judge(string kind, string host, string guest)
        {
            var problems = new List<string>();
            float[]? here = Read(host), there = Read(guest);
            if (here == null || there == null)
            {
                problems.Add("no seeker was looked at");
                return problems;
            }
            float[] sees = kind == OnlyHost ? here : there, blind = kind == OnlyHost ? there : here;
            if (sees[2] <= 0f) problems.Add("proves nothing: none saw anybody on the screen on which they can");
            if (blind[2] > 0f) problems.Add("proves nothing: one saw somebody on the screen on which they cannot");
            if (here[0] + here[1] < Enough || there[0] + there[1] < Enough) problems.Add("proves nothing: they hardly rolled");
            if (kind == OnlyHost)
            {
                if (here[0] < Enough) problems.Add("proves nothing: the host's hardly hunted");
                else if (there[0] < here[0] / 2f) problems.Add("the guest's rolled at the ordinary pace while the host's hunted");
            }
            else if (here[0] > 0f) problems.Add("proves nothing: the host's hunted");
            else if (there[0] > Late) problems.Add("the guest's rolled at the pace of the hunt, the host's never did");
            return problems;
        }

        private static float[]? Read(string text)
        {
            if (!text.StartsWith(Mark, StringComparison.Ordinal)) return null;
            var parts = text.Substring(Mark.Length).Split(' ');
            return parts.Length != 3 ? null : parts.Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
        }
    }
}
#endif
