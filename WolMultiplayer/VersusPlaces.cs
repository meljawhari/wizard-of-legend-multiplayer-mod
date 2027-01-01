using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Where each wizard begins a versus round. The game has two places and puts everybody but the
    // first player at the second one. Each screen works the places out from the arena and the list of
    // players, which are the same everywhere.
    [ModFeature]
    internal static class VersusPlaces
    {
        private const float WizardRadius = 0.5f;

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(PvpController), "ResetPlayers"),
                transpiler: new HarmonyMethod(typeof(VersusPlaces), nameof(OwnPlace)));

        // ResetPlayers: wizard.myOrigin = first player ? p1StartPos : p2StartPos. All that follows uses
        // myOrigin: the checkpoint, the move and the portal the wizard comes out of.
        private static IEnumerable<CodeInstruction> OwnPlace(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo origin = AccessTools.Field(typeof(Entity), "myOrigin");
            int changed = 0;
            foreach (CodeInstruction code in instructions)
            {
                if (code.opcode == OpCodes.Stfld && Equals(code.operand, origin))
                {
                    var wizard = new CodeInstruction(OpCodes.Ldloc_0) { labels = new List<Label>(code.labels) };
                    code.labels.Clear();
                    yield return wizard;
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(VersusPlaces), nameof(PlaceOf)));
                    changed++;
                }
                yield return code;
            }
            if (changed != 1) Plugin.Log.LogError($"[Pvp] Start places: {changed} spots found in ResetPlayers, expected 1");
        }

        private static Vector3 PlaceOf(Vector3 vanilla, Player wizard)
        {
            if (!NetManager.IsConnected || PvpMatchEnd.Controller == null) return vanilla;
            Vector2 place = Of(PvpMatchEnd.Controller, wizard.playerID);
            return new Vector3(place.x, place.y, vanilla.z);
        }

        internal static Vector2 Of(PvpController arena, int slot)
        {
            List<int> slots = Players();
            return FairPlaces.Around(StartPos(arena, "p1StartPos"), StartPos(arena, "p2StartPos"), slots.Count, IsFree)[slots.IndexOf(slot)];
        }

        private static Vector2 StartPos(PvpController arena, string name) =>
            (Vector3)AccessTools.Field(typeof(PvpController), name).GetValue(arena);

        // Everybody in the session, also those whose wizard this screen has not made yet.
        private static List<int> Players()
        {
            var slots = new List<int>();
            foreach (LobbyPlayer player in Lobby.Players())
                if (!player.Away) slots.Add(player.Slot);
            foreach (Player wizard in GameController.activePlayers)
                if (!slots.Contains(wizard.playerID)) slots.Add(wizard.playerID);
            slots.Sort();
            return slots;
        }

        // Walls, pits and obstacles only: they are the same on every screen.
        private static bool IsFree(Vector2 middle, Vector2 place) =>
            Globals.CheckCircle(place, WizardRadius, ChaosCollisions.layerAll)
            && Entity.HasLineOfSight(middle, place, Vector2.Distance(middle, place) + 2f, ChaosCollisions.layerAllWall, false);
    }
}
