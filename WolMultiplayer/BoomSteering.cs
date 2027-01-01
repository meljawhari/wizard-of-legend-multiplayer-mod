using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A wizard steers its Sonic Booms after the aim as long as the cast lasts, and the game does so only while one of them flies (UseSonicBoom.HandleTracking). If all that are
    // out have struck, the steering is over for the rest of the cast, and a dash no longer cuts it short. That hangs on the frames: on the host the first ones had met
    // an enemy at once and the other five flew on at 42 degrees, on both guests all turned with the player to 90 (playthrough-earth 2026-12-29_20-50-34, 602.2 s; also at 581.8 s).
    // Now it goes on for as long as booms are to come, on every screen. After the last one the game's rule counts: until none flies or the button is up.
    //
    // Two more things let the same booms fly different ways:
    // - The game turns them by a fifth in every frame. Now it goes by the time (BoomTurn).
    // - The steering ends at another moment on each screen. A player who lets go and runs off turns the aim just then: one of three screens turned one frame longer, all of its booms flew
    //   on 8 degrees beside the others', and eight of them ended 4 to 9 units away (soak-versus-4p 2026-12-29_07-31-13, 1026.8 s). So the player's own screen tells which way its last boom flies
    //   as the steering ends (a step, as in StepWays), and the others turn all booms of that cast by what theirs is off.
    // And the booms leave their wizard the way of the aim of that moment. A copy that casts 87 ms after its player had the turned aim already for two booms that its player had thrown before
    // the turn: they left at 90 degrees and not at 0, 0.85 units aside, and ended 2.6 units from the player's (step-ways 2026-12-30_08-01-44, 29.0 s). So
    // - each throw from the second on is a step too: the player's screen tells its way, and a copy waits for that word as in StepWays. The first one takes the aim of the press.
    // - in between, a copy steers by where its player aimed at the same moment of the cast, and not by the newest aim (AimTrail). How late the copy is, the words of the throws say.
    [ModFeature]
    internal static class BoomSteering
    {
        private static readonly AccessTools.FieldRef<Player.UseSonicBoom, bool> Steers = AccessTools.FieldRefAccess<Player.UseSonicBoom, bool>("isTracking");
        private static readonly AccessTools.FieldRef<Player.UseSonicBoom, Projectile> Newest = AccessTools.FieldRefAccess<Player.UseSonicBoom, Projectile>("currentSB");
        private const int Throws = 12, TheEnd = Throws + 1; // the steps of this arcana: the game's throws, 0.05 s apart, and the end of the steering
        private const float WordSec = ToldShots.FreshMs / 1000f;

        private sealed class Cast
        {
            internal readonly List<Projectile> Booms = new List<Projectile>();
            internal Vector2 Way; // of the last boom, also when that one has struck here
            internal bool Ended;
            internal float WaitsUntil; // for the player's word, 0 = not
            internal int Thrown;       // how often
            internal Vector2 ThrownTo; // the last time
            internal FacingDirection? LookedTo; // of a copy, before a throw whose way was told turned it
            internal bool LookIsNoted; // of the throw that goes on now
            internal OnceWait Waits;   // of a copy, for the word of a throw
            internal readonly AimTrail Aims = new AimTrail(); // copy
        }
        private static readonly Cast[] _casts = Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new Cast()).ToArray();

#if DEBUG
        internal static bool NoneFlies; // step-ways: here the booms of another's wizard seem to have struck at once, and its aim turns away one frame before the steering ends
        internal sealed class Flight { internal float From, At; }
        private static readonly List<KeyValuePair<Projectile, Flight>> _inTheAir = new List<KeyValuePair<Projectile, Flight>>();
        internal static readonly List<Flight>[] Flights = Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new List<Flight>()).ToArray(); // of the newest cast
        private const int BeforeTheTurn = 5; // so many booms are thrown before the aim turns

        /// <summary>step-ways throws to the right and turns up: how far to the right the first booms of the newest cast came, the middle one of them. -1: too few.</summary>
        internal static float Aside(int slot)
        {
            var ways = Flights[slot].Take(BeforeTheTurn).Select(one => one.At - one.From).OrderBy(way => way).ToArray();
            return ways.Length < BeforeTheTurn ? -1f : ways[BeforeTheTurn / 2];
        }

        private static void LookAtFlights()
        {
            _inTheAir.RemoveAll(one => one.Key == null || !one.Key.gameObject.activeInHierarchy);
            foreach (var one in _inTheAir) one.Value.At = one.Key.transform.position.x;
        }

        internal static readonly Vector2[] LastWay = new Vector2[NetManager.MaxSlots]; // likewise: the way of the last boom at the end
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "sonic booms", HearTheWay);

        private static readonly System.Reflection.MethodInfo Steering = AccessTools.DeclaredMethod(typeof(Player.UseSonicBoom), "HandleTracking");
        private static readonly AccessTools.FieldRef<Player.UseSonicBoom, bool> HasBegun = AccessTools.FieldRefAccess<Player.UseSonicBoom, bool>("atkStarted");
        private static readonly AccessTools.FieldRef<Player.UseSonicBoom, int> Clock = AccessTools.FieldRefAccess<Player.UseSonicBoom, int>("atkStopwatchID");

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(BoomSteering), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseSonicBoom), "OnEnter"), prefix: Own(nameof(Begins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseSonicBoom), "CreateSonicBoom"), postfix: Own(nameof(IsOut)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseSonicBoom), "ExecuteSkill"), prefix: Own(nameof(MayThrow)), postfix: Own(nameof(HasThrown)));
            h.Patch(Steering, prefix: Own(nameof(BeforeSteering)), postfix: Own(nameof(StillSteers)),
                transpiler: Own(nameof(ByTheTime)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseSonicBoom), "OnExit"), prefix: Own(nameof(Ends)));
        }

        private static void OnSessionEnd()
        {
            ForgetGone();
#if DEBUG
            Array.Clear(LastWay, 0, LastWay.Length);
            foreach (var flights in Flights) flights.Clear();
            _inTheAir.Clear();
#endif
        }

        // They went with their floor.
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _casts.Length; slot++) _casts[slot] = new Cast();
        }

        private static void Forget(Cast cast)
        {
            cast.Booms.Clear();
            cast.Ended = false;
            cast.WaitsUntil = 0f;
            cast.Thrown = 0;
            cast.ThrownTo = Vector2.zero;
            cast.LookedTo = null;
            cast.Waits = default;
            cast.Aims.Clear();
        }

        /// <summary>Booms of the own wizard are out, and its aim still steers them (SteeredAim).</summary>
        internal static bool OwnSteers => NetManager.OwnSlot >= 0 && NetManager.OwnSlot < _casts.Length && _casts[NetManager.OwnSlot].Booms.Count > 0 && !_casts[NetManager.OwnSlot].Ended;

        private static Cast? Of(Player.UseSonicBoom arcana)
        {
            int slot = arcana.parent != null ? arcana.parent.playerID : -1;
            return NetManager.SessionActive && slot >= 0 && slot < _casts.Length ? _casts[slot] : null;
        }

        private static IEnumerable<CodeInstruction> ByTheTime(IEnumerable<CodeInstruction> code)
        {
            var all = code.ToList();
            var shares = all.Where(one => one.operand is float share && share == BoomTurn.GamesShare).ToList();
            if (shares.Count != 1) throw new InvalidOperationException($"the sonic booms are steered by {shares.Count} shares of the aim, not one");
            shares[0].opcode = System.Reflection.Emit.OpCodes.Call;
            shares[0].operand = AccessTools.Method(typeof(BoomSteering), nameof(Share));
            var asks = AccessTools.DeclaredMethod(typeof(Player), "GetInputVector", new[] { typeof(bool), typeof(bool), typeof(bool) });
            var aims = all.Where(one => Equals(one.operand, asks)).ToList();
            if (aims.Count != 1) throw new InvalidOperationException($"the sonic booms ask {aims.Count} times for the aim, not once");
            aims[0].opcode = System.Reflection.Emit.OpCodes.Call;
            aims[0].operand = AccessTools.Method(typeof(BoomSteering), nameof(AimOfThatMoment));
            return all;
        }

        private static float Share() => NetManager.SessionActive ? BoomTurn.Share(Time.deltaTime) : BoomTurn.GamesShare;

        private static void Begins(Player.UseSonicBoom __instance)
        {
            var cast = Of(__instance);
            if (cast != null) Forget(cast);
#if DEBUG
            if (cast != null) Flights[__instance.parent.playerID].Clear();
#endif
        }

        // Instead of Player.GetInputVector, once in each frame of the steering.
        private static Vector2 AimOfThatMoment(Player wizard, bool mouse, bool move, bool facing)
        {
            var aim = wizard.GetInputVector(mouse, move, facing);
            int slot = wizard.playerID;
            if (!NetManager.SessionActive || slot == NetManager.OwnSlot || slot < 0 || slot >= _casts.Length) return aim;
            var cast = _casts[slot];
            cast.Aims.Note(Time.time, aim.x, aim.y); // the game's time, as the age of the words
            return cast.Aims.Then(Time.time, out float x, out float y) ? new Vector2(x, y) : aim;
        }

        private static bool IsDue(Player.UseSonicBoom arcana) => HasBegun(arcana) && ChaosStopwatch.GetRemainingCharges(Clock(arcana)) > 0;

        private static bool MayThrow(Player.UseSonicBoom __instance, out int __state)
        {
            var cast = Of(__instance);
            __state = cast?.Booms.Count ?? 0;
            if (cast == null) return true;
            cast.LookIsNoted = cast.Thrown == 0; // the first one takes the aim of the press
            int slot = __instance.parent.playerID, step = cast.Thrown + 1;
            if (slot == NetManager.OwnSlot) return true;
            // What the player aimed at before the copy began to steer is not known, but for the press.
            if (cast.Thrown == 0) cast.Aims.Note(Time.time, __instance.inputVector.x, __instance.inputVector.y);
            if (step == 1 || step > Throws || !IsDue(__instance)) return true;
            if (!StepShots.MakesNow(slot) && cast.Waits.Holds(false, NetManager.AwaitsStep(slot, step), Time.unscaledTime, AwaitWord.WaitSec))
            {
                Steering.Invoke(__instance, null); // those that are out turn on, and a dash ends the cast
                return false;
            }
#if DEBUG
            if (NoneFlies) __instance.inputVector = -__instance.inputVector;
#endif
            if (NetManager.StepTold(slot, step, out var told))
            {
                __instance.inputVector = told;
                cast.LookedTo = __instance.parent.facingDirection;
#if DEBUG
                if (StepWays.LooksAway) StepWays.Face(__instance.parent, -told);
#endif
                // The steering turns the wizard to the newest aim. After a long frame a throw comes late, and its picture began to the side of an aim that its player had only later
                // (step-ways 2026-12-30_16-02-02, 268.9 s).
                StepWays.Face(__instance.parent, told);
                cast.Aims.CopyThrows(NetManager.SecSinceStepTold(slot, step));
#if DEBUG
                StepWays.Told++;
#endif
            }
            else
            {
#if DEBUG
                StepWays.Untold++;
#endif
                ThrottledLog.Info("boom-untold", $"[Volley] slot {slot}: throw {step} of the sonic booms goes without its player's word of it");
            }
            return true;
        }

        private static void HasThrown(Player.UseSonicBoom __instance, int __state)
        {
            var cast = Of(__instance);
            if (cast == null) return;
            int slot = __instance.parent.playerID;
            bool thrown = cast.Booms.Count > __state;
            if (!thrown) return;
            cast.Thrown++;
            if (slot == NetManager.OwnSlot && cast.Thrown > 1) VolleyShots.TellStep(cast.Thrown, cast.ThrownTo);
            StepWays.NoteWay(slot, cast.ThrownTo);
        }

        private static void IsOut(Player.UseSonicBoom __instance)
        {
            var cast = Of(__instance);
            if (cast == null) return;
            cast.Booms.Add(Newest(__instance));
#if DEBUG
            var made = Newest(__instance);
            _inTheAir.RemoveAll(one => ReferenceEquals(one.Key, made)); // it had struck, and the game took it out of its store again
            float from = made.transform.position.x;
            var flight = new Flight { From = from, At = from };
            Flights[__instance.parent.playerID].Add(flight);
            _inTheAir.Add(new KeyValuePair<Projectile, Flight>(made, flight));
#endif
            cast.Way = cast.ThrownTo = __instance.inputVector;
            // The picture has begun just before this. After the throw the game steers in the same call, and that may turn the wizard already.
            if (cast.LookIsNoted) return;
            cast.LookIsNoted = true;
            StepWays.NoteLook(__instance.parent.playerID, __instance.parent, cast.ThrownTo);
        }

        private static void BeforeSteering(Player.UseSonicBoom __instance, out bool __state)
        {
            __state = Steers(__instance);
            // Only the picture goes by the throw. With the aim at rest the game steers to where the wizard looks, and that is the newest.
            var cast = Of(__instance);
            if (cast == null) return;
            if (cast.LookedTo is FacingDirection to) StepWays.Face(__instance.parent, Entity.GetFacingDirectionVector(to));
            cast.LookedTo = null;
        }

        private static void StillSteers(Player.UseSonicBoom __instance, bool __state)
        {
            var cast = Of(__instance);
            if (cast == null) return;
            if (__state) Steer(cast, __instance.inputVector);
#if DEBUG
            if (NoneFlies && __instance.parent.playerID != NetManager.OwnSlot) Steers(__instance) = false;
#endif
            if (!__instance.skillExecuted) Steers(__instance) = true;
            else if (!Steers(__instance)) End(cast, __instance.parent);
        }

        // As the game has just steered those that fly.
        private static void Steer(Cast cast, Vector2 aim) => BoomTurn.Turn(ref cast.Way.x, ref cast.Way.y, aim.x, aim.y, Share());

        // A blow or a dash also ends it.
        private static void Ends(Player.UseSonicBoom __instance)
        {
            var cast = Of(__instance);
            if (cast == null) return;
            End(cast, __instance.parent);
            StepWays.NoteWay(__instance.parent.playerID, __instance.inputVector);
        }

        private static void End(Cast cast, Player wizard)
        {
            if (cast.Ended || cast.Booms.Count == 0) return;
            cast.Ended = true;
#if DEBUG
            LastWay[wizard.playerID] = cast.Way;
#endif
            if (wizard.playerID == NetManager.OwnSlot)
            {
                VolleyShots.TellStep(TheEnd, cast.Way);
                cast.Booms.Clear();
                return;
            }
#if DEBUG
            if (NoneFlies)
            {
                var aside = Globals.GetPerpendicular(cast.Way, true);
                foreach (var boom in Flying(cast, wizard)) BoomTurn.Turn(ref boom.moveVector.x, ref boom.moveVector.y, aside.x, aside.y, BoomTurn.GamesShare);
                BoomTurn.Turn(ref cast.Way.x, ref cast.Way.y, aside.x, aside.y, BoomTurn.GamesShare);
                LastWay[wizard.playerID] = cast.Way;
            }
#endif
            cast.WaitsUntil = Time.unscaledTime + WordSec;
        }

        // Those that struck are in the game's store, and the next cast of anyone may have taken them out again.
        private static IEnumerable<Projectile> Flying(Cast cast, Player wizard) =>
            cast.Booms.Where(boom => boom != null && boom.gameObject.activeInHierarchy && ReferenceEquals(boom.parentEntity, wizard));

        private static void HearTheWay()
        {
#if DEBUG
            LookAtFlights();
#endif
            for (int slot = 0; slot < _casts.Length; slot++)
            {
                var cast = _casts[slot];
                if (cast.WaitsUntil <= 0f) continue;
                bool told = NetManager.StepTold(slot, TheEnd, out var way);
                if (!told && Time.unscaledTime < cast.WaitsUntil) continue;
                cast.WaitsUntil = 0f;
                if (told) TurnAll(cast, slot, way);
                cast.Booms.Clear();
            }
        }

        // All by the same angle: they were launched at other moments and need not fly side by side.
        private static void TurnAll(Cast cast, int slot, Vector2 way)
        {
            var wizard = slot < GameController.playerScripts.Length ? GameController.playerScripts[slot] : null;
            if (wizard == null || way == Vector2.zero || cast.Way == Vector2.zero) return;
            var by = Quaternion.FromToRotation(cast.Way, way);
            foreach (var boom in Flying(cast, wizard)) boom.moveVector = by * boom.moveVector;
#if DEBUG
            LastWay[slot] = Flying(cast, wizard).Select(boom => boom.moveVector).DefaultIfEmpty(way).Last();
#endif
            cast.Way = way;
        }
    }
}
