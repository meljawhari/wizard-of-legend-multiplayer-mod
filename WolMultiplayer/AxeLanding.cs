using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The earth axe comes down and leaps on once more, and its second blow is the big one. It leaps only as far as the way is free. In the
    // playthrough of 2026-12-27_20-52-37, 357.5 s, a tree stood there on both guests that another wizard's shot had broken on the host 12 ms
    // before: the axe came down 3 units short of where the host's did.
    // So the host says where it leaps to. A guest's axe that has something breakable in its way lies there until it knows, the others leap at
    // once and turn to the host's place in flight. Each is told apart by the seed of its dice (AttackDice).
    // The first throw, onto the ground before the wizard, goes only as far as the way is free as well. In versus-match 2026-12-28_04-11-52, 255.4 s, the
    // host's wizard stood just past the corner of a wall and its copies 0.5 units before it: the axe came down 2.5 units off on both. So the host
    // says that place too, and a guest's axe turns to it in flight. It never waits for that: the first blow must follow the button.
    [ModFeature]
    internal static class AxeLanding
    {
        private sealed class Leap
        {
            public EarthAxe It = null!;
            public int Id;
            public Vector2 Wanted;   // as the game calls it, before anything in its way
            public float Until;      // of the wait for the host's word
            public bool Waits;
            public bool First;       // it is thrown, and does not leap on yet
        }

        private static readonly List<Leap> _leaps = new List<Leap>(); // guest
        private static readonly EarlyNews<Rebound> _words = new EarlyNews<Rebound>(); // guest
        private static Vector2? _goal; // it leaps to the host's place now
        private static bool _alone;    // it leaps as the game does it now

        private static readonly AccessTools.FieldRef<EarthAxe, bool> FirstDrop = AccessTools.FieldRefAccess<EarthAxe, bool>("isFirstDrop");
        private static readonly AccessTools.FieldRef<EarthAxe, Vector2> Offset = AccessTools.FieldRefAccess<EarthAxe, Vector2>("positionOffset");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> Start = AccessTools.FieldRefAccess<ThrownItem, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> Goal = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, float> Done = AccessTools.FieldRefAccess<ThrownItem, float>("percentComplete");
        private static readonly AccessTools.FieldRef<ThrownItem, Fall> FallOf = AccessTools.FieldRefAccess<ThrownItem, Fall>("fall");
        private static readonly AccessTools.FieldRef<ThrownItem, BoolVarStatMod> Hovers = AccessTools.FieldRefAccess<ThrownItem, BoolVarStatMod>("ignoreFallMod");
        private static readonly AccessTools.FieldRef<ThrownItem, bool> StopsShort = AccessTools.FieldRefAccess<ThrownItem, bool>("useLineCastPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, LayerMask> Obstacles = AccessTools.FieldRefAccess<ThrownItem, LayerMask>("layerMask");

#if DEBUG
        internal static int StatWaited, StatTurned, StatAlone, StatThrown; // StatThrown: first throws that turned by more than a unit
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "earth axes", Tick); // the news is delivered at 650

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthAxe), "ThrowToTargetVector"),
                prefix: new HarmonyMethod(typeof(AxeLanding), nameof(MayLeap)), postfix: new HarmonyMethod(typeof(AxeLanding), nameof(Leapt)));

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _leaps.Clear();
            _words.Clear();
        }

        internal static void Hear(Rebound word) => _words.Add(word, Time.time);

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static bool MayLeap(EarthAxe __instance, Vector2 __0, out bool __state)
        {
            __state = false;
            if (_goal != null || _alone || !IsGuest) return true;
            int id = AttackDice.SeedOf(__instance);
            if (id == 0) return true;
            bool first = FirstDrop(__instance);
            _leaps.RemoveAll(one => one.It == __instance); // it has come down: a late word about the throw must not turn the leap
            var leap = new Leap { It = __instance, Id = id, Wanted = __0, First = first };
            _leaps.Add(leap);
            if (first) return true;
            if (!_words.Has(word => word.Flight == id && word.IsLeap) && !SomethingBreakableStandsThere(__instance, __0)) return true;
            leap.Waits = true;
            leap.Until = Time.time + HostsWord.PatienceSec;
            __state = true;
            HoldOverPits(leap.It, true); // the game has just let it go, and the leap would hold it again in the same call
            Look(leap);
            return false;
        }

        // Runs also when the prefix has skipped the game's method.
        private static void Leapt(EarthAxe __instance, bool __state)
        {
            if (__state) return;
            if (_goal != null) Goal(__instance) = _goal.Value;
            if (!NetManager.IsHost || !NetManager.SessionActive) return;
            int id = AttackDice.SeedOf(__instance);
            if (id == 0) return;
            Vector2 goal = Goal(__instance);
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = id, Target = Rebound.Nobody, EnemyId = FirstDrop(__instance) ? Rebound.Throw : Rebound.Leap, X = goal.x, Y = goal.y }));
        }

        private static void HoldOverPits(EarthAxe axe, bool holds)
        {
            var fall = FallOf(axe);
            if (fall == null) return;
            if (holds) fall.ignoreFall.AddMod(Hovers(axe));
            else fall.ignoreFall.RemoveMod(Hovers(axe));
        }

        private static bool SomethingBreakableStandsThere(EarthAxe axe, Vector2 goal)
        {
            if (!StopsShort(axe)) return false;
            var there = Physics2D.Linecast(axe.transform.position, goal, Obstacles(axe)).collider;
            return there != null && there.GetComponentInParent<Destructible>() != null;
        }

        private static void Tick()
        {
            if (!IsGuest) return;
            for (int i = _leaps.Count - 1; i >= 0; i--)
                if (_leaps[i].It == null || !_leaps[i].Waits && _leaps[i].It.throwComplete || Look(_leaps[i])) _leaps.RemoveAt(i);
            _words.Show(Time.time, _ => false); // forgets those that nobody needed
        }

        // True: nothing more to do for it.
        private static bool Look(Leap leap)
        {
            Rebound? found = null;
            _words.Show(Time.time, word =>
            {
                if (word.Flight != leap.Id || word.IsThrow != leap.First) return false;
                found = word;
                return true;
            });
            if (found is Rebound word)
            {
                var goal = new Vector2(word.X, word.Y);
                if (leap.Waits) LeapTo(leap, goal);
                else TurnTo(leap, goal);
                return true;
            }
            if (!leap.Waits || !HostsWord.IsPast(leap.Until)) return false;
            // Without the host's word as the game does it.
            leap.Waits = false;
            HoldOverPits(leap.It, false);
            ThrottledLog.Info("axe-alone", "[Rebound] An earth axe leaps on without the host's word", burst: 5);
#if DEBUG
            StatAlone++;
#endif
            _alone = true; // so that it does not wait again
            try { leap.It.ThrowToTargetVector(leap.Wanted); }
            finally { _alone = false; }
            return true;
        }

        private static void LeapTo(Leap leap, Vector2 goal)
        {
            leap.Waits = false;
            HoldOverPits(leap.It, false);
            bool stops = StopsShort(leap.It);
            StopsShort(leap.It) = false; // what stands in the way here does not on the host
            _goal = goal;
            try { leap.It.ThrowToTargetVector(goal - Offset(leap.It)); }
            finally
            {
                _goal = null;
                StopsShort(leap.It) = stops;
            }
#if DEBUG
            StatWaited++;
#endif
        }

        // The last two steps of a flight: the game has worked out the end of the way and asks for the goal no more. Five caltrops of a boulder that burst 0.1 s early on the guest stayed
        // where that screen had meant them to land (throws-land 2026-12-30_06-15-08, 96.2 s).
        private static readonly AccessTools.FieldRef<ThrownItem, bool> WayIsOver = AccessTools.FieldRefAccess<ThrownItem, bool>("throwCompletedLastFrame");
        private static readonly AccessTools.FieldRef<ThrownItem, bool> LandsNext = AccessTools.FieldRefAccess<ThrownItem, bool>("frameDelayActive");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> NextPlace = AccessTools.FieldRefAccess<ThrownItem, Vector2>("lineLerpPosition");

        /// <summary>
        /// How much of its way it has done. The game works it out in each step of the physics, so until the first one of a second throw it still says how much of the throw before was done: all of it.
        /// The host's word came in that one frame of an axe's leap, which then set off 18 units beside its way (versus-match-chaos 2027-01-01_06-46-31, 99.2 s). The clock of the throw begins at once.
        /// </summary>
        internal static float Share(ThrownItem item) => Mathf.Min(Done(item), item.PercentComplete);

        /// <summary>It is about to land, and its goal counts no more.</summary>
        internal static bool IsAboutToLand(ThrownItem item) => !item.throwComplete && (WayIsOver(item) || LandsNext(item));

        /// <summary>
        /// After every change of the goal of something that may be in flight: about to land, it goes there all the same.
        /// bringsBody: at once, since it lands before the physics moves it again. Not if the caller has moved the body.
        /// </summary>
        internal static void CountsToTheEnd(ThrownItem item, bool bringsBody = true)
        {
            if (!IsAboutToLand(item)) return;
            Vector2 by = Goal(item) - NextPlace(item);
            NextPlace(item) = Goal(item);
            if (bringsBody) BodyMoves.By(item.transform, item.GetComponent<Rigidbody2D>(), by);
        }

        /// <summary>Guest: something thrown goes on from where it is and comes down at this place, at the same time.</summary>
        internal static void TurnInFlight(ThrownItem item, Vector2 goal, Vector2 back)
        {
            Vector2 from = Start(item), old = Goal(item);
            LeapTurn.Start(from.x, from.y, old.x, old.y, goal.x, goal.y, Share(item), out float x, out float y);
            Start(item) = new Vector2(x, y);
            Goal(item) = goal;
            CountsToTheEnd(item);
            if (SyncRecorder.On) SyncRecorder.ThrownTurned(item, old - back, goal - back);
        }

        private static void TurnTo(Leap leap, Vector2 goal)
        {
            var axe = leap.It;
            if (Vector2.Distance(Goal(axe), goal) <= LeapTurn.SamePlace) return;
            Vector2 old = Goal(axe);
            TurnInFlight(axe, goal, Offset(axe)); // it is written down as thrown before the game adds this
            ThrottledLog.Info("axe-turned", $"[Rebound] An earth axe {(leap.First ? "flies" : "leaps")} to {goal} instead of {old}, as the host's does", burst: 5);
#if DEBUG
            StatTurned++;
            if (leap.First && Vector2.Distance(old, goal) > 1f) StatThrown++;
#endif
        }
    }
}
