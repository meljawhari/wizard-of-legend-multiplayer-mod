using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An earth rogue throws seven caltrops, which lie on the floor and hurt. All screens aim them alike (GroundAims), but each flies only as far as
    // the way is free. Something stood in the way of the first one on the host and was gone on one guest: it lay 5.4 units from where it
    // hurt (playthrough-hard 2026-12-28_06-41-42, 282.5 s). So the host says where each comes down, and a guest's goes there: from the start if that
    // is known, else it turns in flight, as an earth axe does (AxeLanding). It never waits for the word.
    [ModFeature]
    internal static class CaltropLanding
    {
        private sealed class Thrown
        {
            public ThrownCaltrop It = null!;
            public int Enemy;
            public byte State, Number;
        }

        private const float WordSec = 6f;  // a copy that passed over its aim throws up to 5 s later (GroundAims)
        private const int MostWords = 128; // seven for each rogue
        private static readonly List<Thrown> _thrown = new List<Thrown>(); // on the host until it flies, on a guest until the word is here
        private static readonly EarlyNews<ShotPlace> _words = new EarlyNews<ShotPlace>(WordSec, MostWords); // guest

        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueEarthCaltropState, ThrownCaltrop> Made =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueEarthCaltropState, ThrownCaltrop>("currentTC");
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueEarthCaltropState, int> Out =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueEarthCaltropState, int>("throwCount");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> Goal = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, bool> StopsShort = AccessTools.FieldRefAccess<ThrownItem, bool>("useLineCastPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, float> Scatter = AccessTools.FieldRefAccess<ThrownItem, float>("randomOffset");

#if DEBUG
        /// <summary>Guest, for the ground-aims scenario: its own caltrops would come down so far beside the host's.</summary>
        internal static Vector2 Shift;
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "caltrops", Tick); // the news is delivered at 650

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthRogue.EarthRogueEarthCaltropState), "CreateCaltrop"), postfix: new HarmonyMethod(typeof(CaltropLanding), nameof(Created)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), "InitThrow"),
                prefix: new HarmonyMethod(typeof(CaltropLanding), nameof(Flies)), postfix: new HarmonyMethod(typeof(CaltropLanding), nameof(FliesNow)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _thrown.Clear();
            _words.Clear();
        }

        internal static void Hear(ShotPlace word) => _words.Add(word, Time.time);

        /// <summary>Guest: the host's rogue threw this one, and it is not thrown here yet.</summary>
        internal static bool IsTold(int enemy, byte state, int number) => _words.Count > 0 && _words.Has(word => word.IsCaltropOf(enemy, state, (byte)number));

        // The game and GroundAims count it only after this call. It flies from its first frame on, and the rogue can be in another state by then.
        private static void Created(EarthRogue.EarthRogueEarthCaltropState __instance)
        {
            if (!IsGuest && !(NetManager.IsHost && NetManager.SessionActive)) return;
            if (Made(__instance) == null || !EnemyStateSync.StateNumber(__instance.fsm, out int id, out byte state)) return;
            if (GroundAims.LateState >= 0) state = (byte)GroundAims.LateState;
            _thrown.RemoveAll(one => one.It == null);
            _thrown.Add(new Thrown { It = Made(__instance), Enemy = id, State = state, Number = (byte)Out(__instance) });
        }

        private static void Flies(ThrownItem __instance)
        {
            if (!(__instance is ThrownCaltrop) || !IsGuest) return;
            var one = _thrown.Find(t => ReferenceEquals(t.It, __instance));
            if (one == null || !(WordFor(one) is Vector2 place)) return;
            _thrown.Remove(one);
            Goal(__instance) = place;
            StopsShort(__instance) = false; // what stands in the way here does not on the host
            Scatter(__instance) = 0f;
        }

        private static void FliesNow(ThrownItem __instance)
        {
            if (!(__instance is ThrownCaltrop)) return;
            var one = _thrown.Find(t => ReferenceEquals(t.It, __instance));
            if (one == null) return; // on a guest: it goes to the host's place already
            if (!NetManager.IsHost)
            {
#if DEBUG
                Goal(__instance) += Shift;
#endif
                return;
            }
            _thrown.Remove(one);
            Vector2 place = Goal(__instance);
            NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
            {
                What = ShotEvent.CaltropLands, By = ShotPlace.Boss, Enemy = (ushort)one.Enemy, State = one.State, Number = one.Number, X = place.x, Y = place.y
            }));
        }

        private static void Tick()
        {
            if (!IsGuest) return;
            for (int i = _thrown.Count - 1; i >= 0; i--)
            {
                var one = _thrown[i];
                if (one.It == null) _thrown.RemoveAt(i);
                else if (one.It.throwInitiated && WordFor(one) is Vector2 place)
                {
                    _thrown.RemoveAt(i);
                    ComesDownAt(one.It, place);
                }
            }
            if (_words.Count > 0) _words.Show(Time.time, _ => false); // forgets those that nobody needed
        }

        private static Vector2? WordFor(Thrown one)
        {
            Vector2? place = null;
            _words.Show(Time.time, word =>
            {
                if (place != null || !word.IsCaltropOf(one.Enemy, one.State, one.Number)) return false;
                place = new Vector2(word.X, word.Y);
                return true;
            });
            return place;
        }

        private static void ComesDownAt(ThrownCaltrop caltrop, Vector2 place)
        {
            Vector2 old = Goal(caltrop);
            if (Vector2.Distance(old, place) <= LeapTurn.SamePlace) return;
            if (!caltrop.throwComplete) AxeLanding.TurnInFlight(caltrop, place, Vector2.zero);
            else
            {
                Goal(caltrop) = place;
                var body = caltrop.transform;
                body.position = new Vector3(place.x, place.y, body.position.z);
                if (caltrop.GetComponent<Rigidbody2D>() is Rigidbody2D rigid && rigid != null) rigid.position = place;
                if (SyncRecorder.On) SyncRecorder.ThrownTurned(caltrop, old, place);
            }
            ThrottledLog.Info("caltrop-turned", $"[EnemySync] A caltrop comes down at {place} instead of {old}, as the host's does", burst: 5);
        }
    }
}
