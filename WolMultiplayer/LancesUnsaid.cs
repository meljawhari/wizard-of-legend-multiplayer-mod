using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: a lance of ice that is not the own wizard's has touched one that it cannot carry, and breaks there by the host's word alone (PropSync.LanceWaits). Until then it flies on, which is a frame
    // or two. While the host's game stands still there is no word about anything, and it flew on through that one to the wall. So once nothing comes from the host it stands where it touched, and
    // breaks there if that lasts, as a friend's other shots do (FriendTouch.WhenOver).
    internal static class LancesUnsaid
    {
        private sealed class Touch
        {
            public IceLance It = null!;
            public Entity Whom = null!;
            public Vector2 At;
            public float Since, StandsUntil; // 0: it flies
            public HostsWord.Flight Flight;
        }

        private static readonly List<Touch> _touches = new List<Touch>();
        private static readonly System.Reflection.MethodInfo Grab = AccessTools.DeclaredMethod(typeof(IceLance), "GrabTargetOnContact");
        private static bool _breaks;

        /// <summary>It has touched this one. True: it breaks at once, for the host has said nothing for a while.</summary>
        internal static bool BreaksNow(IceLance lance, Entity whom)
        {
            if (_breaks) return true;
            if (Asks(lance) == FriendTouch.Unanswered.EndsHere)
            {
                _touches.RemoveAll(one => ReferenceEquals(one.It, lance));
                Note();
                return true;
            }
            if (!_touches.Exists(one => ReferenceEquals(one.It, lance)))
                _touches.Add(new Touch { It = lance, Whom = whom, At = lance.transform.position, Since = Time.time });
            return false;
        }

        internal static void Tick()
        {
            for (int i = _touches.Count - 1; i >= 0; i--)
            {
                var touch = _touches[i];
                var lance = touch.It;
                if (lance == null || lance.flagForReset || !lance.gameObject.activeInHierarchy || PropSync.HasBroken(lance))
                {
                    _touches.RemoveAt(i);
                    continue;
                }
                var turn = Asks(lance);
                if (turn == FriendTouch.Unanswered.FliesOn)
                {
                    if (touch.StandsUntil > 0f) GoesOn(touch);
                    touch.StandsUntil = 0f;
                    if (Time.time - touch.Since >= HeldLances.LongestSec) _touches.RemoveAt(i); // the host's flew on
                    continue;
                }
                const float More = 2f * FriendTouch.QuietMs / 1000f;
                if (touch.StandsUntil == 0f)
                {
                    lance.transform.position = new Vector3(touch.At.x, touch.At.y, lance.transform.position.z);
                    touch.Flight = HostsWord.FlightOf(lance);
                    HostsWord.StandStill(lance, More);
                    HostsWord.StopBlow(lance);
                    touch.StandsUntil = Time.time + More;
                }
                else
                {
                    HostsWord.Lengthen(lance, Time.time + More - touch.StandsUntil);
                    touch.StandsUntil = Time.time + More;
                }
                if (turn != FriendTouch.Unanswered.EndsHere) continue;
                _touches.RemoveAt(i);
                GoesOn(touch);
                if (touch.Whom == null) continue;
                Note();
                _breaks = true;
                try { Grab.Invoke(lance, new object[] { touch.Whom }); }
                finally { _breaks = false; }
            }
        }

        private static void GoesOn(Touch touch)
        {
            HostsWord.BlowAgain(touch.It);
            HostsWord.GoOn(touch.It, touch.Flight, touch.StandsUntil);
        }

        /// <summary>With the floor or the session: one that still stands goes on, for no word can come any more.</summary>
        internal static void Clear()
        {
            foreach (var touch in _touches) if (touch.StandsUntil > 0f && touch.It != null) GoesOn(touch);
            _touches.Clear();
            _breaks = false;
        }

        private static FriendTouch.Unanswered Asks(IceLance lance)
        {
            int quietMs = NetManager.HostQuietMs(out int gapMs, out int sinceGapMs);
            return FriendTouch.WhenOver(quietMs, gapMs, sinceGapMs, Mathf.RoundToInt(1000f * HostsWord.Flown(lance)));
        }

        private static void Note()
        {
            ThrottledLog.Info("lance-unsaid", "[Props] A lance breaks at whom it touched here: nothing came from the host");
        }
    }
}
