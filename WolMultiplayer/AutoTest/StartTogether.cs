#if DEBUG
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // All games of a run start together (scripts/run-autotest.ps1, 2026-12-30). Until then each began 8 s after the one before, and two things went by
    // that without saying so: the host was there before a guest dialled, and the second game had slot 1, the third slot 2. Here it is a rule: a game
    // dials when the one before it is through with its patches and, if it dialled itself, is in the session. It waits ten seconds for that at most, as
    // tests exist in which the one before never comes.
    internal static class StartTogether
    {
        internal const float LongestWaitSec = 10f;
        private const float LookSec = 0.05f;

        // Here the pace of the host's patches (8 ms a frame, as players have it) is itself tested or timed. Everywhere else a host puts them in as
        // fast as a guest does. The numbers of the longest frame are judged in every run, at either pace (Invariants.CheckPatches).
        private static readonly string[] OwnPace =
        {
            "join-quick-host",                          // starts the game with patches left
            "lobby-ready-start", "lobby-ready-start-3p", "lobby-close", "lobby-early-guest", "lobby-early-start", "lobby-early-start-versus", // the host and its patches while a guest comes
            "steam-invite", "steam-start", "steam-mixed-3p",            // what the window says meanwhile
            "steam-no-overlay", "menus-title",                          // and how evenly the picture goes on: each way to join has one here
            "feel-0", "feel-100", "feel-200",
        };

        // Here the guest is meant to come while the host still has patches to put in: it must not wait for them, and the scenario says itself when it may dial. Until 2027-01-01 it
        // waited the ten seconds in every run of these, and how many were left then was up to the computer: 1042 on a full one, 101 on an emptier one, and nothing was tested.
        private static readonly string[] ComesBefore = { "lobby-early-guest", "lobby-early-start", "lobby-early-start-versus" };

        /// <summary>The host of those calls its guest once so many of its parts are left: the same moment on every computer.</summary>
        internal const int CallsAt = 1600; // 1000 until each method was put together only once (PatchOnce): the rest then is done in a third of the time, and the guest has to come while much is left
        internal static bool MayCall => Plugin.PatchesLeft >= 0 && Plugin.PatchesLeft <= CallsAt;

        private static bool _hurries, _waits, _told;
        private static float _since, _nextLook;
        private static StageFile? _own, _before;

        /// <summary>The host's patches take 60 ms of a frame, as a waiting guest's do.</summary>
        internal static bool HostHurries => _hurries;

        /// <summary>The next game has the word that this one is through. A test that lets its game stand still waits for it: the next game would else wait for a word that cannot come.</summary>
        internal static bool HasSaidSo => _own == null || _since > 0f && !_waits && _told;

        /// <summary>n: which game of the lane this is, from 1 on; 0 = its name does not say.</summary>
        internal static void Begin(string scenario, int n)
        {
            _hurries = !OwnPace.Contains(scenario);
            if (n < 1) return;
            _own = new StageFile("arrived-" + n);
            if (n > 1 && !ComesBefore.Contains(scenario)) _before = new StageFile("arrived-" + (n - 1));
        }

        /// <summary>The patches are in.</summary>
        internal static void Patched()
        {
            _since = Time.unscaledTime;
            _waits = true;
            Tick(_since);
        }

        internal static void Tick(float now)
        {
            if (_own == null && !_waits || now < _nextLook) return;
            _nextLook = now + LookSec;
            if (_waits)
            {
                bool there = _before == null || _before.Read() != "";
                if (!there && now - _since < LongestWaitSec) return;
                _waits = false;
                Plugin.Log.LogInfo($"[AUTOTEST] note arrival {(there ? "in turn" : "the game before did not come")}, waited {(now - _since).ToString("F1", CultureInfo.InvariantCulture)} s");
                NetManager.AllowDialing();
                _told = false;
                return;
            }
            // Through: the patches are in, and it is in the session or did not want to be.
            if (_told || Plugin.PatchesLeft != 0 || NetManager.State == ConnectionState.Connecting) return;
            _told = true;
            _own!.Write("there");
        }
    }
}
#endif
