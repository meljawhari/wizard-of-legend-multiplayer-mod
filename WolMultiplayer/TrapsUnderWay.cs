using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A trap that has just been built skips the phase in which it finds its clock, until that has said "off" once (Hazard.stateCleared). So for who joined a level, a trap looked quiet that was
    // striking on the host, where the hits are decided (pause-alone-floor 2026-12-30_14-40-02, 101.9 s: a storm that no guest saw). The host tells a joiner which clocks its traps go by already,
    // and since when each clock stands in its phase (TrapClock.ForJoiner). The joiner's traps then take part at once, behind its loading screen, where the game shows them without a sound.
    // Storms and tornados live by a time of their own, not by the phase. They wait until the level can be seen, or their time would run out behind the loading screen while the host's world
    // stands: a storm then has what is left of it, and a tornado, one blow, is over or not.
    // The circle that an ice trap draws as a warning begins as the trap is built. As the level can be seen it is set to where the host's is.
    // A piece of ice that the host's trap has thrown already is not made up for.
    [ModFeature]
    internal static class TrapsUnderWay
    {
        private const float TornadoSec = 0.25f;

        private static readonly AccessTools.FieldRef<Hazard, bool> HasBegun = AccessTools.FieldRefAccess<Hazard, bool>("stateCleared");
        private static readonly AccessTools.FieldRef<Hazard, Hazard.ActivationState> StateOf = AccessTools.FieldRefAccess<Hazard, Hazard.ActivationState>("currentState");
        private static readonly AccessTools.FieldRef<HazardIce, float> StormSec = AccessTools.FieldRefAccess<HazardIce, float>("duration");
        private static readonly AccessTools.FieldRef<HazardIce, int> StormHits = AccessTools.FieldRefAccess<HazardIce, int>("maxHitCount");
        private static readonly AccessTools.FieldRef<HazardIce, Blizzard> StormOf = AccessTools.FieldRefAccess<HazardIce, Blizzard>("currentBL");
        private static readonly AccessTools.FieldRef<HazardIce, CastingCircle> CircleOf = AccessTools.FieldRefAccess<HazardIce, CastingCircle>("currentCC");
        private static readonly AccessTools.FieldRef<HazardIce, float> CircleSec = AccessTools.FieldRefAccess<HazardIce, float>("ccDrawTime");
        private static readonly AccessTools.FieldRef<CastingCircle, Animator> PictureOf = AccessTools.FieldRefAccess<CastingCircle, Animator>("anim");
        private static readonly AccessTools.FieldRef<HazardAir, ParticleSystem> Calm = AccessTools.FieldRefAccess<HazardAir, ParticleSystem>("deactivatedEmitter");
        private static readonly AccessTools.FieldRef<HazardAir, ParticleSystem> Warning = AccessTools.FieldRefAccess<HazardAir, ParticleSystem>("windupEmitter");
        private static readonly System.Reflection.MethodInfo Strike = AccessTools.Method(typeof(Hazard), "OnActivated");

        // Both roles: since when each clock is in its phase, in the time of the game.
        private static readonly byte[] _phases = new byte[TrapClock.Phases];
        private static readonly float[] _turnedAt = new float[TrapClock.Phases];

        // Guest, from the host's word until the level that it joins can be seen.
        private static int[]? _beganMs;  // on the clock of the host's world
        private static byte _running;    // a bit for each clock
        private static int _levels;      // that this guest has loaded in this session: the word is about the first
        private static readonly HashSet<Hazard> _built = new HashSet<Hazard>();
        private static readonly List<Hazard> _waiting = new List<Hazard>();
        private static readonly List<Hazard> _early = new List<Hazard>(); // built before the word came

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            TrapClockSync.JoinerTold += Hear;
            WorldReplay.Served += (connId, slot) => NetManager.SendToSlot(slot, MsgType.TrapClock, ForJoiner());
            Pump.Add(659, "traps under way", Tick);
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(TrapsUnderWay), name);
            h.Patch(AccessTools.Method(typeof(Hazard), "HandleGlobalTime"), postfix: Own(nameof(Counted)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Hazard), "Initialize"), postfix: Own(nameof(IsBuilt)));
            h.Patch(AccessTools.DeclaredMethod(typeof(HazardIce), "OnActivated"), prefix: Own(nameof(StrikesNow)));
            h.Patch(AccessTools.DeclaredMethod(typeof(HazardAir), "OnActivated"), prefix: Own(nameof(StrikesNow)));
        }

        private static void Counted(
            Hazard.ActivationState ___globalState,
            Hazard.ActivationState ___globalAltPri, Hazard.ActivationState ___globalAltSec,
            Hazard.ActivationState ___gRapidAltPri, Hazard.ActivationState ___gRapidAltSec)
        {
            // GameController.FixedUpdate counts in every scene, also on the title screen after the session (reconnect-give-up 2026-12-30_23-52-22).
            if (!NetManager.IsHost && !NetManager.IsConnected) return;
            Turned(0, (byte)___globalState);
            Turned(1, (byte)___globalAltPri);
            Turned(2, (byte)___globalAltSec);
            Turned(3, (byte)___gRapidAltPri);
            Turned(4, (byte)___gRapidAltSec);
        }

        private static void Turned(int clock, byte phase)
        {
            if (_phases[clock] == phase) return;
            _phases[clock] = phase;
            _turnedAt[clock] = Time.time;
            if (_beganMs != null) _beganMs[clock] = (int)PauseSync.WorldMs;
        }

        private static byte[] ForJoiner()
        {
            var traps = SceneLook.All<Hazard>();
            var began = new int[TrapClock.Phases];
            byte running = 0;
            for (int i = 0; i < began.Length; i++)
            {
                began[i] = (int)PauseSync.WorldMs - Mathf.RoundToInt((Time.time - _turnedAt[i]) * 1000f);
                // Those of a level that the host has only just entered wait for their first round there too.
                if (traps.Where(trap => HazardRoomSync.ClockOf(trap) == i).All(trap => HasBegun(trap))) running |= (byte)(1 << i);
            }
            return TrapClock.ForJoiner(began, running);
        }

        private static void Hear(byte[] data)
        {
            var early = _early.ToArray();
            Over();
            TrapClockSync.ShowNow(); // what it said of the phases before; a turn of that is older than this
            var began = TrapClock.ReadForJoiner(data, out byte running);
            Plugin.Log.LogInfo($"[Traps] The host's word for who joins: clocks under way {System.Convert.ToString(running, 2)}, levels loaded {_levels}, traps built before it {early.Length}");
            if (_levels > 1) return; // it is about a level that this guest has left
            _beganMs = began;
            _running = running;
            foreach (var trap in early)
                if (trap != null) IsBuilt(trap);
        }

        // The host's words for a joiner can come in before its first level is there, or partly after it (pause-alone-floor 2026-12-30_17-11-40: two of four before, two after). So it counts
        // which level this is, and not what came first.
        private static void OnSceneLoaded(string scene)
        {
            // A scene loaded on top of the current one leaves the floor as it is.
            if (!IsGuest || scene == "TitleScreen" || SceneManager.GetActiveScene().name != scene) return;
            _early.Clear();
            if (++_levels > 1) Over();
        }

        // A group that is switched on later has a rule of its own (HazardRoomSync.Begin).
        private static void IsBuilt(Hazard __instance)
        {
            if (_levels != 1 || !IsGuest) return;
            if (_beganMs == null)
            {
                if (LoadingScreen.loading) _early.Add(__instance);
                return;
            }
            int clock = HazardRoomSync.ClockOf(__instance);
            if (clock < 0 || (_running & 1 << clock) == 0) return;
            HasBegun(__instance) = true;
            _built.Add(__instance);
        }

        private static bool StrikesNow(Hazard __instance)
        {
            if (!_built.Contains(__instance)) return true;
            if (!_waiting.Contains(__instance)) _waiting.Add(__instance);
            return false;
        }

        private static void Tick()
        {
            if (_beganMs == null || _levels != 1 || !ArrivesStanding.IsShown) return;
            var began = _beganMs;
            var waiting = _waiting.ToArray();
            int all = _built.Count;
            var warning = _built.Where(trap => trap is HazardIce && StateOf(trap) == Hazard.ActivationState.Windup).Cast<HazardIce>().ToArray();
            Over(); // from now on the game does it
            string seen = "";
            foreach (var trap in waiting)
            {
                if (trap == null || StateOf(trap) != Hazard.ActivationState.Activated || !(HazardRoomSync.ClockOf(trap) is int clock) || clock < 0) continue;
                float ago = Mathf.Max(0f, (int)((int)PauseSync.WorldMs - began[clock]) / 1000f);
                seen += $" {trap.name} after {ago:F2} s";
                if (trap is HazardIce ice) GoOn(ice, ago);
                else if (trap is HazardAir air) GoOn(air, ago);
            }
            foreach (var trap in warning)
                if (HazardRoomSync.ClockOf(trap) is int its && its >= 0 && DrawnUpTo(trap, (int)((int)PauseSync.WorldMs - began[its]) / 1000f)) seen += $" {trap.name} warns";
            Plugin.Log.LogInfo($"[Traps] {all} traps of this level go by the host's clocks from the start. Under way:{(seen == "" ? " none" : seen)}");
        }

        // In both directions: while the host's world stands, a circle runs on behind the loading screen.
        private static bool DrawnUpTo(HazardIce trap, float ago)
        {
            var circle = CircleOf(trap);
            if (circle == null || !circle.gameObject.activeInHierarchy || CircleSec(trap) <= 0f) return false;
            var picture = PictureOf(circle);
            var state = picture.GetCurrentAnimatorStateInfo(0);
            if (!state.IsName(Drawing)) return false;
            picture.Play(state.fullPathHash, 0, Mathf.Clamp01(ago / CircleSec(trap))); // the game plays it that much faster or slower
            picture.Update(0f); // its clock may stand
            return true;
        }

        private const string Drawing = "DrawInsideOut"; // HazardIce.SetCastingCircleStatus

#if DEBUG
        // Host, for pause-alone-floor, while its world stands: this clock has been in this phase for so long, and the traps that go by it have followed, as in the game. Without that
        // one of the floor began its warning only as the world ran again, and for who came back it had begun long before (pause-alone-floor 2026-12-31_04-34-49).
        internal static void StandsAt(int clock, Hazard.ActivationState phase, float sec, Hazard[] traps)
        {
            _phases[clock] = (byte)phase;
            _turnedAt[clock] = Time.time - sec;
            foreach (var trap in traps)
            {
                if (HazardRoomSync.ClockOf(trap) != clock || !HasBegun(trap) || StateOf(trap) == phase) continue;
                StateOf(trap) = phase;
                AccessTools.Method(trap.GetType(), "HandleStateChange").Invoke(trap, new object[] { phase });
            }
        }

        internal static void Begins(Hazard trap) => HasBegun(trap) = true;

        // How much of the warning is drawn, -1: there is none.
        internal static float Drawn(HazardIce trap)
        {
            var circle = CircleOf(trap);
            if (circle == null || !circle.gameObject.activeInHierarchy) return -1f;
            var state = PictureOf(circle).GetCurrentAnimatorStateInfo(0);
            return state.IsName(Drawing) ? state.normalizedTime : -1f;
        }
#endif

        private static void GoOn(HazardIce trap, float ago)
        {
            float whole = StormSec(trap), left = whole - ago;
            int hits = StormHits(trap);
            if (left <= 0f) return;
            StormSec(trap) = left;
            StormHits(trap) = TrapClock.HitsLeft(hits, whole, left);
            try { Strike.Invoke(trap, null); }
            finally
            {
                StormSec(trap) = whole;
                StormHits(trap) = hits;
            }
            if (StormOf(trap) != null) StormOf(trap).playSound = false; // that of its beginning, before its own Start
        }

        private static void GoOn(HazardAir trap, float ago)
        {
            if (ago < TornadoSec)
            {
                Strike.Invoke(trap, null);
                return;
            }
            Calm(trap).Stop();
            Warning(trap).Stop();
        }

        private static void OnSessionEnd()
        {
            Over();
            _levels = 0;
            System.Array.Clear(_phases, 0, _phases.Length);
            System.Array.Clear(_turnedAt, 0, _turnedAt.Length);
        }

        private static void Over()
        {
            _beganMs = null;
            _running = 0;
            _built.Clear();
            _early.Clear();
            _waiting.Clear();
        }
    }
}
