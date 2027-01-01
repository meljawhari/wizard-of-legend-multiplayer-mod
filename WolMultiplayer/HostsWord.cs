using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A guest's shot whose end the host decides: it stands still where it would end until the host's word is here, and without
    // one it ends by itself a little later. Then also one that the host never had goes out.
    // What it changes on a shot must not outlast that flight, nor get lost at its beginning:
    // - A boss takes its shots from a pool. One that ended while it was held went back with its steering off, and in every later use it hung in the air: of the ice boss's rings of twelve
    //   none in the first five, then up to nine (ground-aims 2026-12-30_12-08-28). The game gives it back its steering nowhere, so a shot that comes up again gets it back here.
    // - A shot that a state makes in a step of the bodies touches in that very step, before its Start. That sets its clocks anew, and some kinds set their speed there: a friend's Frost Fan
    //   ended 3.5 units short (playthrough-earth 2026-12-30_14-49-56, 1122.4 s).
    // - A shot that ends before its Start flew on for its whole time, for Start sets its clocks anew. The host's word that an Air Trap Dash had gone off, and its word that a blade had taken
    //   the wind of it, came in one message: made and taken in the same frame, the wind flew on over every guest's screen (soak-versus-4p 2026-12-30_15-26-47, 568.4 s). One that the word
    //   turns in the frame in which it was made is the same case.
    [ModFeature]
    internal static class HostsWord
    {
        private sealed class Stood
        {
            public Projectile Shot = null!;
            public Flight Flight; // before it stood
            public bool StartedMeanwhile;
        }

        private static readonly Dictionary<int, Stood> _stood = new Dictionary<int, Stood>();
        private static readonly EarlyTime _early = new EarlyTime();
        private static readonly Dictionary<int, Collider2D> _off = new Dictionary<int, Collider2D>(); // by shot: blows that StopBlow has switched off

        /// <summary>The time of the last frame whose news has been read. The game's own part of a frame comes before that, see AwaitWord. Without a connection there is no news to wait for: then all of it counts as read.</summary>
        internal static float ReadAt => _readAt == 0f || !NetManager.IsConnected ? float.MaxValue : _readAt;
        private static float _readAt; // 0: none yet

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(651, "news was read", () => { if (NetManager.IsConnected) _readAt = Time.time; }); // the news is delivered at 650

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_stood, (_, one) => one.Shot == null);
            GoneThings.Sweep(_off, (_, blow) => blow == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "OnEnable"), prefix: new HarmonyMethod(typeof(HostsWord), nameof(ComesUp)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "Start"), postfix: new HarmonyMethod(typeof(HostsWord), nameof(ClocksStart)));
            // These set speed or steering there, all others only their clocks.
            foreach (var type in new[] { typeof(BubbleProjectile), typeof(WaterBounceProjectile), typeof(WindArrowBall) })
                h.Patch(AccessTools.DeclaredMethod(type, "Start"), postfix: new HarmonyMethod(typeof(HostsWord), nameof(FlightStarts)));
        }

        // One that lies in a pool comes up again after the session too. Those in the air belong to whoever holds them.
        private static void OnSessionEnd()
        {
            foreach (var one in _stood.Values)
                if (one.Shot != null && !one.Shot.gameObject.activeInHierarchy) GiveBack(one.Shot, one.Flight);
            _stood.Clear();
            foreach (var blow in _off.Values)
                if (blow != null) blow.enabled = true;
            _off.Clear();
            _early.Clear();
            _readAt = 0f;
        }

        private static void ComesUp(Projectile __instance)
        {
            BlowAgain(__instance);
            int id = __instance.GetInstanceID();
            if (!_stood.TryGetValue(id, out var was)) return;
            _stood.Remove(id);
            GiveBack(__instance, was.Flight);
        }

        // A pool calls it too, for a shot that is not up yet: what was changed before belongs to its last flight.
        private static void ClocksStart(Projectile __instance)
        {
            float sec = _early.Take(__instance.GetInstanceID(), Time.frameCount);
            if (NetManager.SessionActive && __instance.gameObject.activeInHierarchy && (EarlyTime.IsOver(sec) || __instance.forcedReturn))
            {
                ChaosStopwatch.Stop(FlightClock(__instance));
                return;
            }
            if (sec != 0f && !EarlyTime.IsOver(sec) && __instance.gameObject.activeInHierarchy) AddTime(__instance, sec);
        }

        private static void FlightStarts(Projectile __instance)
        {
            if (!_stood.TryGetValue(__instance.GetInstanceID(), out var was) || !__instance.gameObject.activeInHierarchy) return;
            was.Flight = FlightOf(__instance);
            was.StartedMeanwhile = true;
            Stop(__instance);
        }

        private const float HoldSec = AwaitWord.WaitSec; // on top of the round trip: the host's wizard casts and aims a little later

        /// <summary>How long a shot waits for the word.</summary>
        internal static float PatienceSec => AwaitWord.Patience(NetManager.LastRttMs);

        /// <summary>Whether it still waits.</summary>
        /// <param name="until">Until when; 0 = it begins to wait now.</param>
        /// <param name="holdsWizard">The own wizard stands there meanwhile. That one does not wait until the host's game goes on: its player would lose the controls.</param>
        internal static bool IsAwaited(ref float until, bool holdsWizard = false)
        {
            return AwaitWord.IsAwaited(ref until, Time.time, PatienceSec, ReadAt, holdsWizard ? null : WhileSilent);
        }

        /// <summary>Longer, for the waits that have no Unity type.</summary>
        internal static readonly System.Func<float, float> WhileSilent = Longer;

        /// <summary>A wait that was to last until then is over. While nothing comes from the host, no word does not say that its own missed, flew past or stands elsewhere.</summary>
        internal static bool IsPast(float until) => AwaitWord.IsPast(until, Time.time, PatienceSec, WhileSilent);

        /// <summary>For so long something has waited for the host's word, without the time in which the host's game could say none.</summary>
        internal static float Waited(float since) => AwaitWord.Waited(Time.time - since, WhileSilent);

        /// <summary>By how much longer something waits that has waited so long, because nothing came from the host (AwaitWord.Longer).</summary>
        internal static float Longer(float waitedSec)
        {
            if (NetManager.IsHost || !NetManager.IsConnected) return 0f;
            int quietMs = NetManager.HostQuietMs(out int gapMs, out int sinceGapMs);
            return AwaitWord.Longer(waitedSec, quietMs, gapMs, sinceGapMs);
        }

        internal static void StandStill(Projectile shot)
        {
            int id = shot.GetInstanceID();
            if (!_stood.ContainsKey(id)) _stood[id] = new Stood { Shot = shot, Flight = FlightOf(shot) };
            Stop(shot);
        }

        private static void Stop(Projectile shot)
        {
            shot.updateVelocity = false;
            shot.rigidbody2D.velocity = Vector2.zero;
        }

        /// <summary>
        /// Guest: it is over by its own clock and waits for where the host's ends. The host's may be gone by now, so whoever comes to this one is touched on this screen alone. A dragon touched a
        /// wizard whom the host's never reached (DragonFlights). Whoever makes something wait says in coverage/waiting-blows.tsv what its blow does meanwhile.
        /// </summary>
        internal static void StopBlow(Projectile shot)
        {
            var blow = shot.attackBox != null ? shot.attackBox.collider : null;
            if (blow == null || !blow.enabled) return;
            blow.enabled = false;
            _off[shot.GetInstanceID()] = blow;
        }

        /// <summary>It waits no more.</summary>
        internal static void BlowAgain(Projectile shot)
        {
            int id = shot.GetInstanceID();
            if (_off.Count == 0 || !_off.TryGetValue(id, out var blow)) return;
            _off.Remove(id);
            if (blow != null) blow.enabled = true;
        }

        /// <summary>How a shot flew before it stood still. One that the game does not steer in every frame (Projectile.updateVelocity) has its flight only in its body:
        /// four bubbles of a friend's Bubble Barrage touched a knight on this screen only and never went on (spells-water 2026-12-28_23-32-05, 73.7 s).</summary>
        internal struct Flight
        {
            public bool Steered, Slows;
            public Vector2 Velocity;
            public float Drag;
        }

        // A bubble takes standing still for its slowest speed, and slows down no more from then on.
        private static readonly AccessTools.FieldRef<BubbleProjectile, bool> IsSlowest = AccessTools.FieldRefAccess<BubbleProjectile, bool>("isMinVelocity");

        internal static Flight FlightOf(Projectile shot) => new Flight
        {
            Steered = shot.updateVelocity, Velocity = shot.rigidbody2D.velocity, Drag = shot.rigidbody2D.drag, Slows = shot is BubbleProjectile bubble && !IsSlowest(bubble)
        };

        internal static void GoOn(Projectile shot, Flight flight)
        {
            int id = shot.GetInstanceID();
            if (_stood.TryGetValue(id, out var was))
            {
                _stood.Remove(id);
                if (was.StartedMeanwhile) flight = was.Flight; // what it had before its Start is not how it flies
            }
            GiveBack(shot, flight);
        }

        private static void GiveBack(Projectile shot, Flight flight)
        {
            shot.updateVelocity = flight.Steered;
            if (flight.Steered) return;
            shot.rigidbody2D.velocity = flight.Velocity;
            shot.rigidbody2D.drag = flight.Drag;
            if (flight.Slows && shot is BubbleProjectile bubble) IsSlowest(bubble) = false;
        }

        /// <summary>The same for no longer than that. Its flight lasts as much longer, or one that then goes on is over too soon: a fireball that had stood still for 0.12 s
        /// ended four units before the host's (crate-shot 2026-12-28_23-06-27, enemy-alone-*).</summary>
        internal static void StandStill(Projectile shot, float sec)
        {
            StandStill(shot);
            Lengthen(shot, sec);
        }

        /// <summary>Its flight lasts so much longer, or shorter. One that is over already stays so.</summary>
        internal static void Lengthen(Projectile shot, float sec)
        {
            _early.Add(shot.GetInstanceID(), sec, Time.frameCount);
            AddTime(shot, sec);
        }

        /// <summary>Its flight is over: with its next Update it ends, or turns if it is a boomerang. Also if its Start is still to come.</summary>
        internal static void EndFlight(Projectile shot)
        {
            _early.Add(shot.GetInstanceID(), EarlyTime.Over, Time.frameCount);
            ChaosStopwatch.Stop(FlightClock(shot));
        }

        private static void AddTime(Projectile shot, float sec)
        {
            ChaosStopwatch.AddToRemaingTime(FlightClock(shot), sec, true);
            ChaosStopwatch.AddToRemaingTime(LifeClock(shot), sec, true);
        }

        /// <summary>So long it still flies if nothing stops it, in seconds.</summary>
        internal static float FlightLeft(Projectile shot) =>
            Mathf.Max(0f, Mathf.Min(ChaosStopwatch.GetRemainingTime(FlightClock(shot)), ChaosStopwatch.GetRemainingTime(LifeClock(shot))));

        /// <summary>So long it has been there, in seconds.</summary>
        internal static float Flown(Projectile shot) => ChaosStopwatch.entries.TryGetValue(FlightClock(shot), out var clock) ? LastingThings.Ran(clock) ?? 0f : 0f;

        /// <summary>It stood still for a given time and goes on now: its flight is longer by as much as it stood, not by as much as was thought. It goes on sooner by a word, and later by up
        /// to a whole frame: one of 56 ms took a third of the flight of a shard of 0.15 s, on both screens (ground-aims-versus 2026-12-30_21-43-00).</summary>
        /// <param name="until">Until when it was to stand (Time.time).</param>
        internal static void GoesOnNow(Projectile shot, float until) => Lengthen(shot, Time.time - until);

        /// <summary>Both: it flies as before, and as long as it would have without standing still.</summary>
        internal static void GoOn(Projectile shot, Flight flight, float until)
        {
            GoOn(shot, flight);
            GoesOnNow(shot, until);
        }

        private static readonly AccessTools.FieldRef<Projectile, int> FlightClock = AccessTools.FieldRefAccess<Projectile, int>("flyStopwatchID"),
            LifeClock = AccessTools.FieldRefAccess<Projectile, int>("lifeStopwatchID");

        /// <summary>The host's cast had fewer. It goes without the blast of its end: a missile too many blew up with light and sound on the guest's screen only (missile-cloud 2026-12-28_10-40-27, 22.6 s). False: it was over already.</summary>
        internal static bool GoOut(Projectile? shot, int caster, float shownFor)
        {
            if (shot == null || !shot.gameObject.activeSelf) return false;
            if (SyncRecorder.On) SyncRecorder.ProjectileTakenBack(shot, GameController.playerScripts[caster], shownFor, true);
            ShotTakeBack.NeverWas(shot);
            return true;
        }
    }
}
