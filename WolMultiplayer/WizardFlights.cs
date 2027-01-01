using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game moves a wizard by itself in two ways. By speed (every dash but one, Blazing Blitz, Flame Wolf, Earth Drill ...): a correction adds to that
    // and costs nothing. Or by the clock, between two places that are settled as the way begins (Rigidbody2D.MovePosition): all leaps, Wind Slam, the
    // chaos dash, Tele Strike, Thunder Drop, Chaos Drop. There a correction in the same step takes the step's place. With one in every step the
    // wizard stays where it is, and what it does as it comes down begins there: Wind Slam's signature lay up to four units beside the host's (refused-sweep-air
    // 2026-12-28_10-13-25, 260.2 s), the ordinary one five (swap-press 2026-12-28_13-55-40, 34.4 s). And a picture's time between two screens is up to a unit there,
    // which is no error. So on a guest nothing is taken back in a flight, and the host's place is not compared until it is over (Flight), for the own wizard
    // (OwnActionPrediction) and for copies (WizardCopies). coverage/moves.tsv has every way in which the game moves its wizards.
    [ModFeature]
    internal static class WizardFlights
    {
        // Whatever moves its own wizard by the clock.
        private static readonly string[] Movers =
        {
            "ThrownItem:FixedUpdate", // every leap; things too, which are nobody's body
            "Player+ChaosDashState:FixedUpdate", "Player+TeleStrikeState:FixedUpdate", "Player+TeleStrikeState:Update",
            "Player+UseThunderDrop:FixedUpdate", "Player+UseChaosDrop:FixedUpdate",
        };

        // Read in the game: these fly, and then stand until the cast is over. The field says that the last flight is over. Chaos Drop was missing: its wizard, pushed as it cast,
        // slid 2.3 units on while nobody saw it, stood there in sight again and only then jumped to the host's place (moments-random-fight 2026-12-31_02-18-57, 193.1 s).
        private static readonly Dictionary<Type, FieldInfo> Stands = new Dictionary<Type, FieldInfo>
        {
            { typeof(Player.UseWaterSlam), Flag(typeof(Player.BaseJumpState), "hasLanded") }, { typeof(Player.UseFlameLeap), Flag(typeof(Player.BaseJumpState), "hasLanded") },
            { typeof(Player.UseEarthJump), Flag(typeof(Player.BaseJumpState), "hasLanded") }, { typeof(Player.UseRisingDragon), Flag(typeof(Player.BaseJumpState), "hasLanded") },
            { typeof(Player.UseWhirlpool), Flag(typeof(Player.BaseJumpState), "hasLanded") }, { typeof(Player.UseThunderDrop), Flag(typeof(Player.BaseJumpState), "hasLanded") },
            { typeof(Player.UseChaosDrop), Flag(typeof(Player.UseChaosDrop), "moveCompleted") }, { typeof(Player.UseHeroicLeap), Flag(typeof(Player.UseHeroicLeap), "hasLanded") },
        };

        // These fly again in the same cast, move on by themselves, or are over as they arrive. PatchCheck (Leaping.Standing) wants each arcana that flies here or in Stands.
        private static readonly HashSet<Type> GoOn = new HashSet<Type>
        {
            typeof(Player.UseWindSlam), typeof(Player.UseEarthRebound), // fly again
            typeof(Player.UseFrostSurf), typeof(Player.UseVineJump), typeof(Player.UseFlamePunch), typeof(Player.UsePentaVortex), // walk, slide or dash on
            typeof(Player.ChaosDashState), typeof(Player.TeleStrikeState), // over
        };

        private static FieldInfo Flag(Type type, string name) => AccessTools.DeclaredField(type, name) ?? throw new MissingFieldException(type.Name, name);

        private static readonly Flight[] _flights = Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new Flight()).ToArray();
        private static readonly MethodInfo ByTheGame = AccessTools.Method(typeof(Rigidbody2D), "MovePosition", new[] { typeof(Vector2) });

        private static void Patch(Harmony h)
        {
            foreach (string mover in Movers)
            {
                string[] name = mover.Split(':');
                var type = typeof(Player).Assembly.GetType(name[0]);
                var method = type == null ? null : AccessTools.DeclaredMethod(type, name[1]);
                if (method == null) throw new MissingMethodException(name[0], name[1]);
                h.Patch(method, transpiler: new HarmonyMethod(typeof(WizardFlights), nameof(Noted)));
            }
        }

        private static IEnumerable<CodeInstruction> Noted(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            var all = code.ToList();
            var moves = all.Where(one => Equals(one.operand, ByTheGame)).ToList();
            if (moves.Count == 0) throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} moves nobody");
            foreach (var move in moves)
            {
                move.opcode = OpCodes.Call;
                move.operand = AccessTools.Method(typeof(WizardFlights), nameof(MoveTo));
            }
            return all;
        }

        private static void MoveTo(Rigidbody2D body, Vector2 place)
        {
            body.MovePosition(place);
            var wizards = GameController.playerScripts;
            if (!NetManager.IsConnected || wizards == null) return;
            for (int id = 0; id < wizards.Length && id < _flights.Length; id++)
                if (wizards[id] != null && ReferenceEquals(wizards[id].rigidbody2D, body))
                {
                    _flights[id].Step(wizards[id].fsm?.currentState, Time.time);
                    return;
                }
        }

        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> NextPlace = AccessTools.FieldRefAccess<ThrownItem, Vector2>("lineLerpPosition");

        /// <summary>A flight that is over before its time, here. Each step of the physics moves the wizard to the place that the step before has worked out, once more after the end: it went back into
        /// the middle of its leap for a step, and the signature that ended the leap began there, 3.6 units off (landing-cut at 120 pictures a second, 2026-12-31_16-41-56, 71.9 s).</summary>
        internal static void EndAt(ThrownItem flight, Vector2 at)
        {
            if (flight.throwInitiated && !flight.throwComplete) NextPlace(flight) = at;
            flight.EndThrow(at);
        }

        private static void OnSceneLoaded(string scene) => Forget();

        private static void OnSessionEnd() => Forget();

        private static void Forget()
        {
            foreach (var flight in _flights) flight.Clear();
        }

        /// <summary>In this moment the game carries it from one place to another.</summary>
        internal static bool Goes(Player wizard) =>
            wizard.playerID >= 0 && wizard.playerID < _flights.Length && _flights[wizard.playerID].Goes(wizard.fsm?.currentState, Time.time);

        /// <summary>The same, and until the host's has come down too.</summary>
        internal static bool Covers(Player wizard) =>
            wizard.playerID >= 0 && wizard.playerID < _flights.Length && _flights[wizard.playerID].Covers(wizard.fsm?.currentState, Time.time, Time.unscaledTime, WasLast(wizard.fsm?.currentState));

        private static bool WasLast(object? cast) => cast != null && Stands.TryGetValue(cast.GetType(), out var over) && (bool)over.GetValue(cast);

        /// <summary>Its signature slows the time down from now on.</summary>
        internal static void SignatureBegins(int slot)
        {
            if (slot >= 0 && slot < _flights.Length) _flights[slot].SignatureBegins(Time.unscaledTime);
        }
    }
}
