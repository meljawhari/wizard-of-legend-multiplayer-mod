using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A Wind Falcon dives at its target again and again: past it, to a point around it, and back at it. The game reckons each of these ways from where the falcon and its
    // target are in that frame, and the next one from there. So the ways of two screens part more with every dive, most of all while others knock the target about: in
    // spells-air 2026-12-29_02-43-39 the second turns were 0.2 units apart, the third 0.9 and 69 degrees, later ones up to 4.9. The host names the place of each turn at the
    // target (Rebound, told apart by the seed of the falcon's dice), and a guest's turns there: see HeldTurn. It aims at the target as this screen shows it.
    // Whom it dives at is the word of ArcanaMeets.
    [ModFeature]
    internal static class FalconTurns
    {
        private const float KeptSec = 15f;     // longer than one flies

        private sealed class Falcon
        {
            public WindFalcon It = null!;
            public int Id;
            public float Born, Speed;
            public bool Waits;
            public HeldTurn Turn = null!;
        }

        private static readonly List<Falcon> _falcons = new List<Falcon>();
        private static readonly AccessTools.FieldRef<WindFalcon, int> Dives = AccessTools.FieldRefAccess<WindFalcon, int>("hitCount");
        private static readonly AccessTools.FieldRef<WindFalcon, bool> GoesToTurn = AccessTools.FieldRefAccess<WindFalcon, bool>("repositioning");
        private static readonly AccessTools.FieldRef<WindFalcon, Vector2> From = AccessTools.FieldRefAccess<WindFalcon, Vector2>("diveInitPos");
        private static readonly AccessTools.FieldRef<WindFalcon, Vector2> To = AccessTools.FieldRefAccess<WindFalcon, Vector2>("diveTargetPos");
        private static readonly AccessTools.FieldRef<WindFalcon, float> FarSquared = AccessTools.FieldRefAccess<WindFalcon, float>("diveReposDistSq");
        private static readonly AccessTools.FieldRef<WindFalcon, float> NearSquared = AccessTools.FieldRefAccess<WindFalcon, float>("diveMinDistSq");

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_falcons, falcon => falcon.It == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(FalconTurns), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(WindFalcon), "Start"), postfix: Own(nameof(Started)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WindFalcon), "Reposition"), prefix: Own(nameof(MayTurn)), postfix: Own(nameof(HasTurned)));
        }

#if DEBUG
        internal static int TurnedAlone, WaitedInSilenceMs; // for crate-shot: turns without the host's word, and how long nothing had come from the host at most as one waited
        internal static readonly Dictionary<int, Vector2> Turned = new Dictionary<int, Vector2>(); // for crate-shot, which empties it: where each turn was
        internal static int DivesOf(WindFalcon it) => Dives(it);
#endif

        private static void OnSceneLoaded(string scene) => _falcons.Clear();
        private static void OnSessionEnd()
        {
            _falcons.Clear();
#if DEBUG
            Turned.Clear();
            TurnedAlone = WaitedInSilenceMs = 0;
#endif
        }

        private static Falcon? Of(WindFalcon it) => _falcons.Find(f => ReferenceEquals(f.It, it));

        private static void Started(WindFalcon __instance)
        {
            int id = NetManager.SessionActive ? AttackDice.SeedOf(__instance) : 0;
            _falcons.RemoveAll(f => f.It == null && Time.time - f.Born > KeptSec);
            if (id == 0) return;
            // One that was over here is made anew (LateBursts) and has the number of the one before: the host's words are for it from now on, also those that were here first.
            var before = _falcons.Find(f => f.Id == id);
            _falcons.Remove(before);
            _falcons.Add(new Falcon { It = __instance, Id = id, Born = Time.time, Turn = before?.Turn ?? new HeldTurn() });
        }

        private static bool MayTurn(WindFalcon __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || !(Of(__instance) is Falcon falcon)) return true;
            Vector2 at = __instance.transform.position;
            bool due = falcon.Waits || (at - From(__instance)).sqrMagnitude > FarSquared(__instance) || (at - To(__instance)).sqrMagnitude < NearSquared(__instance);
            // The host's game stood still for 1.5 s, and the five falcons of both guests turned alone every 0.6 s: 4.2 units beside at last (moments-4 2026-12-31_22-17-01, 294.8 s).
            float patience = HeldTurn.Patience(NetManager.LastRttMs) + HostsWord.Longer(falcon.Turn.Waited(Time.time));
            var step = falcon.Turn.Next(Dives(__instance), due, Time.time, patience, out var there);
#if DEBUG
            if (step == HeldTurn.Step.Alone) TurnedAlone++;
            if (step == HeldTurn.Step.Wait) WaitedInSilenceMs = Mathf.Max(WaitedInSilenceMs, NetManager.HostQuietMs(out _, out _));
#endif
            if (step == HeldTurn.Step.Wait)
            {
                if (!falcon.Waits) falcon.Speed = __instance.moveSpeed;
                falcon.Waits = true;
                __instance.moveSpeed = 0f;
                // Each turn gives it a second of flight, and that runs on while it hangs: with a host that stood still for 1.5 s it was gone before the host spoke again (crate-shot+steps 2027-01-01_03-31-09).
                HostsWord.Lengthen(__instance, Time.deltaTime);
                return false;
            }
            if (falcon.Waits) __instance.moveSpeed = falcon.Speed;
            falcon.Waits = false;
            if (step != HeldTurn.Step.There) return true;
            var place = new Vector3(there.X, there.Y, __instance.transform.position.z);
            __instance.transform.position = place;
            if (__instance.rigidbody2D != null) __instance.rigidbody2D.position = place;
            To(__instance) = place; // it is there, so the game turns it now
            Dives(__instance) = there.Nth;
            return true;
        }

        private static void HasTurned(WindFalcon __instance)
        {
#if DEBUG
            if (Dives(__instance) >= 1 && !GoesToTurn(__instance) && !Turned.ContainsKey(Dives(__instance))) Turned[Dives(__instance)] = __instance.transform.position;
#endif
            if (!NetManager.IsConnected || !NetManager.IsHost || GoesToTurn(__instance) || !(Of(__instance) is Falcon falcon)) return;
            int nth = Dives(__instance);
            if (nth < 1 || nth > byte.MaxValue) return;
            Vector2 at = __instance.transform.position, way = __instance.moveVector;
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound
            {
                Flight = falcon.Id, Nth = (byte)nth, Target = Rebound.Nobody, X = at.x, Y = at.y, Way = (byte)Mathf.Max(1, Heading.Of(way.x, way.y))
            }));
        }

        /// <summary>Guest: its touch is taken back (TouchUndo), and with it the way that it was on. TouchUndo has given it its speed.</summary>
        internal static void TakenBack(WindFalcon it)
        {
            if (!(Of(it) is Falcon falcon)) return;
            falcon.Waits = false;
            falcon.Turn.StopWaiting();
        }

        /// <summary>Guest, from ReboundSync: the host's word. False: it is not about a falcon that is known here.</summary>
        internal static bool Show(Rebound word)
        {
            var falcon = _falcons.Find(f => f.Id == word.Flight);
            if (falcon == null) return false;
            falcon.Turn.Told(word);
            return true;
        }
    }
}
