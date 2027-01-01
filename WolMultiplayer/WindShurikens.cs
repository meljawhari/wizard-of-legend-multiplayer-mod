using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The wind rogue's shuriken ends at whom it touches. One that has touched nobody turns when its flight is over and goes for its
    // wizard once more. Each screen decided the touch by itself: in crossing 2026-12-27_22-45-43 the guest's went out at 179.7 s
    // at a wizard whom the host's had passed, and the host's came back and hurt that wizard with nothing to see on the guest's screen; at 184.1
    // and 188.7 s the guest's came back after the host's had hit and was gone.
    // So the host says where one touched a wizard and where it turned (Rebound). A guest's flies through wizards, turns at the host's
    // place and in its direction, and ends where the host's touched. The word is mostly here before the guest's has come so far, as
    // enemies are shown a little later than the host's. Each is told apart by the seed of its dice (AttackDice).
    // One that has turned starts from standstill, and has its gust of wind once it is fast. It ends at the very place: a little before it
    // (as other shots may), the gust was missing whenever the wizard stood close by (rooms-air-1 2026-12-28, 86.8 s). The word also says
    // whether the host's had had it, and then the guest's has it first.
    [ModFeature]
    internal static class WindShurikens
    {
        private const float ComeSec = 0.3f; // so long a guest's may take to come to where the host's touched
        private const byte TouchAfterGust = 2; // Rebound.Nth of a touch, 1 before the gust

        private sealed class Flight
        {
            public WindShuriken It = null!;
            public int Id;
            public Vector2? TurnedAt;  // guest: here, before the host's word
            public Rebound? TurnsAt;   // guest: the host's word, until it turns
            public ShotEnd? End;       // guest: where the host's touched
            public byte Whom;          // guest: and which wizard
            public float EndsBy;
            public bool AfterGust;     // guest: the host's had had its gust of wind by then
            public bool IsThere;       // guest: it has come to that place
        }

        private static readonly List<Flight> _flights = new List<Flight>();
        private static readonly System.Reflection.MethodInfo Announce = AccessTools.Method(typeof(Attack), "AnnounceCollisionEvent");
        private static bool _applying;
        private static readonly AccessTools.FieldRef<WindShuriken, bool> HasTurned = AccessTools.FieldRefAccess<WindShuriken, bool>("reTargetCompleted");

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "wind shurikens", Tick); // after the host's word, 651

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(WindShurikens), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(WindShuriken), "Start"), postfix: Own(nameof(Started)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WindShuriken), "HandleSpeedUp"), prefix: Own(nameof(MayTurn)), postfix: Own(nameof(Turned)));
            h.Patch(Announce, prefix: Own(nameof(Touches)));
        }

        private static void OnSceneLoaded(string scene) => _flights.Clear();
        private static void OnSessionEnd() => _flights.Clear();

        private static void Started(WindShuriken __instance)
        {
            int id = NetManager.SessionActive ? AttackDice.SeedOf(__instance) : 0;
            if (id == 0) return;
            _flights.Add(new Flight { It = __instance, Id = id });
#if DEBUG
            Made?.Add(__instance);
#endif
        }

        /// <summary>How often it has turned: 0 or 1. For ShotsMeet, which tells where a blade, a shield or another shot ended it.</summary>
        internal static int TurnsOf(WindShuriken it) => HasTurned(it) ? 1 : 0;

        /// <summary>The host's is over: this one ends too, also while it slows down for its turn. There the game lets one go on that has hit nobody (WindShuriken.ResetProjectile).</summary>
        internal static void EndsNow(WindShuriken it) => HasHit(it) = true;

        private static readonly AccessTools.FieldRef<WindShuriken, bool> HasHit = AccessTools.FieldRefAccess<WindShuriken, bool>("targetHit");

        private static Flight? Of(WindShuriken it) => _flights.Find(f => ReferenceEquals(f.It, it));

        private static Flight? Of(Attack attack)
        {
            foreach (var flight in _flights)
                if (flight.It != null && ReferenceEquals(flight.It.attackBox, attack)) return flight;
            return null;
        }

        /// <summary>It is the attack of one of these, also in the last boss's arena.</summary>
        internal static bool Owns(Attack attack) => _flights.Count > 0 && Of(attack) != null;

        private static bool Touches(Attack __instance, Entity __1)
        {
            if (_applying || _flights.Count == 0 || !NetManager.IsConnected || !(__1 is Player wizard)) return true;
            var flight = Of(__instance);
            if (flight == null) return true;
            if (NetManager.IsHost) Tell(flight, HadGust(flight.It) ? TouchAfterGust : (byte)1, (byte)wizard.playerID);
            return NetManager.IsHost;
        }

        private static void Tell(Flight flight, byte nth, byte whom)
        {
            Vector2 at = flight.It.transform.position, way = flight.It.moveVector;
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound
            {
                Flight = flight.Id, Nth = nth, Target = whom, X = at.x, Y = at.y, Way = Heading.Of(way.x, way.y)
            }));
        }

        private static void MayTurn(WindShuriken __instance, out bool __state) => __state = !HasTurned(__instance);

        private static void Turned(WindShuriken __instance, bool __state)
        {
#if DEBUG
            if (Gusts != null && HadGust(__instance)) Gusts.Add(AttackDice.SeedOf(__instance));
#endif
            if (!__state || !HasTurned(__instance)) return;
            var flight = Of(__instance);
            if (flight == null || !NetManager.IsConnected) return;
            if (NetManager.IsHost) Tell(flight, 0, Rebound.Nobody);
            else if (flight.TurnsAt == null) flight.TurnedAt = __instance.transform.position;
            else
            {
                GoOn(flight, flight.TurnsAt.Value, __instance.transform.position);
                flight.TurnsAt = null;
            }
#if DEBUG
            if (Turns != null) Turns[flight.Id] = __instance.transform.position;
#endif
        }

        // It is moved by as much as the places where they turned differ, and flies the host's way from there.
        private static void GoOn(Flight flight, Rebound turn, Vector2 turnedAt)
        {
            var it = flight.It;
            it.transform.position += (Vector3)(new Vector2(turn.X, turn.Y) - turnedAt);
            Heading.Read(turn.Way, out float x, out float y);
            it.moveVector = new Vector2(x, y);
            it.attackBox.knockbackOverwriteVector = it.moveVector;
        }

        /// <summary>Guest: the host's word about a flight. False: it is none of these.</summary>
        internal static bool Show(Rebound turn)
        {
            var flight = _flights.Find(f => f.Id == turn.Flight);
            if (flight == null) return false;
            if (flight.It == null) return true;
            if (turn.Nth > 0)
            {
                flight.End = new ShotEnd(turn.X, turn.Y, ShotEnd.AtThePlace);
                flight.EndsBy = Time.time + ComeSec;
                flight.Whom = turn.Target;
                flight.AfterGust = turn.Nth == TouchAfterGust;
            }
            else if (flight.TurnedAt == null) flight.TurnsAt = turn;
            else GoOn(flight, turn, flight.TurnedAt.Value);
            return true;
        }

        private static void Tick()
        {
            for (int i = _flights.Count - 1; i >= 0; i--)
            {
                var flight = _flights[i];
                if (flight.It == null || !flight.It.gameObject.activeInHierarchy)
                {
                    _flights.RemoveAt(i);
                    continue;
                }
                if (flight.End == null) continue;
                Vector2 at = flight.It.transform.position;
                // One that has yet to turn as the host's did can pass the place before.
                flight.IsThere |= flight.TurnsAt == null && flight.End.Reached(at.x, at.y);
                // "At the place" is 0.1 units wide, and the step of the physics before the gust ends 0.08 units short of it. Ended there, it went out in the next picture: at 60 a step of
                // the physics, and the gust with it, always came before that, at 120 not (attack-meets-3 2026-12-31_19-48-17, 395.5 s).
                if (Time.time < flight.EndsBy && (!flight.IsThere || flight.AfterGust && !HadGust(flight.It))) continue;
                flight.End = null;
                TouchHere(flight);
            }
        }

        // The game does the rest, as on the host. The damage is WizardHitSync's.
        private static void TouchHere(Flight flight)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && flight.Whom < wizards.Length ? wizards[flight.Whom] : null;
            if (wizard == null || wizard.hurtBoxTransform == null) return;
#if DEBUG
            if (flight.AfterGust && !HadGust(flight.It)) Early?.Add(flight.Id);
#endif
            _applying = true;
            try { Announce.Invoke(flight.It.attackBox, new object[] { wizard.hurtBoxTransform.GetComponent<Collider2D>(), wizard }); }
            finally { _applying = false; }
        }

#if DEBUG
        /// <summary>For attack-meets, while not null: those made on this screen, in order, where each turned, and which had their gust.</summary>
        internal static List<WindShuriken>? Made;
        internal static Dictionary<int, Vector2>? Turns;
        internal static HashSet<int>? Gusts, Early; // Early: guest, ended here before its gust, though the host's had it
#endif
        private static readonly AccessTools.FieldRef<WindShuriken, bool> HadGust = AccessTools.FieldRefAccess<WindShuriken, bool>("reTargetEffectPlayed");
    }
}
