using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace WolMultiplayer
{
    // The map on the loading screen has pieces for two wizards, and the second one gets the colour of
    // whoever comes last. With three or four players everybody has a piece here.
    [ModFeature]
    internal static class MapPieces
    {
        private const int GameSlots = 2;
        private const string PieceImage = "PlayerPieceBase/PlayerImage", PieceCrown = "PlayerPieceBase/CrownImage";

        private static readonly Vector2[] _gameOffsets = new Vector2[GameSlots];
        private static readonly MapPiece?[] _extra = new MapPiece?[Network.NetManager.MaxSlots - GameSlots];
        private static readonly List<int> _shown = new List<int>(); // slots, not wizards: those would stay in memory after their floor

#if DEBUG
        internal static int LastShown; // pieces on the map of the last loading screen
#endif

        private static void Patch(Harmony h)
        {
            // Between the order of the stages and the fade-in, which has to know every image.
            h.Patch(AccessTools.Method(typeof(GameProgressBoard), "SetPlayerColors"), postfix: Of(nameof(Arrange)));
            h.Patch(AccessTools.Method(typeof(GameProgressBoard), "SetPlayerPiece"), postfix: Of(nameof(Crown)));
            h.Patch(AccessTools.Method(typeof(GameProgressBoard), "Enable"), finalizer: Of(nameof(LoadWithoutMap)));
        }

        private static HarmonyMethod Of(string name) => new HarmonyMethod(typeof(MapPieces), name);

        private static FieldInfo Field(string name) => AccessTools.Field(typeof(GameProgressBoard), name);
        private static T Get<T>(GameProgressBoard board, string name) => (T)Field(name).GetValue(board);

        // The loading screen stays until the piece has arrived, and an error here ends the first half of the level load.
        private static Exception? LoadWithoutMap(GameProgressBoard __instance, Exception? __exception)
        {
            if (__exception == null) return null;
            Pump.Fault($"loading map (loop {GameController.loopCount} tier {GameController.tierCount} stage {GameController.stageCount})", __exception);
            __instance.pieceFinishedMoving = true;
            return null;
        }

        private static void Arrange(GameProgressBoard __instance)
        {
            var offsets = Get<Vector2[]>(__instance, "coopPieceOffset");
            if (_extra[0] == null) offsets.CopyTo(_gameOffsets, 0);

            var wizards = new List<Player>(GameController.activePlayers);
            wizards.Sort((a, b) => a.playerID.CompareTo(b.playerID));
            _shown.Clear();
            foreach (var wizard in wizards) _shown.Add(wizard.playerID);
            bool crowd = _shown.Count > GameSlots;
            if (crowd && _extra[0] == null) AddPieces(__instance);

            // From left to right, every second one further back.
            float step = Mathf.Abs(Get<RectTransform>(__instance, "iceLevel1").position.x
                                   - Get<RectTransform>(__instance, "iceLevel0").position.x) / 2f;
            Vector2 Offset(int place) => new Vector2((place - (_shown.Count - 1) / 2f) * step,
                place % 2 == 0 ? _gameOffsets[0].y : _gameOffsets[1].y);
            for (int i = 0; i < GameSlots; i++) offsets[i] = crowd ? Offset(i) : _gameOffsets[i];
            for (int i = 0; i < _extra.Length; i++)
            {
                MapPiece? piece = _extra[i];
                if (piece == null) continue;
                piece.gameObject.SetActive(GameSlots + i < _shown.Count);
                piece.FromModel = Offset(GameSlots + i) - offsets[1];
            }
            if (!crowd) return;
            for (int place = 0; place < _shown.Count; place++)
                PieceOf(__instance, place).Find(PieceImage).GetComponent<Image>().material
                    .SetFloat("_PaletteIndex", wizards[place].outfitColorIndex);
        }

        private static Transform PieceOf(GameProgressBoard board, int place) =>
            place < GameSlots ? Get<RectTransform>(board, place == 0 ? "p1Piece" : "p2Piece") : _extra[place - GameSlots]!.transform;

        // New ones of the game's own piece, as the board makes its two. Not copies of the second: that one is hidden while
        // one plays alone, and a copy of a hidden piece takes what hides it for its normal look and is never seen.
        // They move and land as the second does.
        private static void AddPieces(GameProgressBoard board)
        {
            var graphics = new List<Graphic>(Get<Graphic[]>(board, "graphicComps"));
            var model = Get<RectTransform>(board, "p2Piece");
            var prefab = (GameObject)AccessTools.Property(typeof(GameProgressBoard), "GamePiecePrefab").GetValue(board, null);
            for (int i = 0; i < _extra.Length; i++)
            {
                GameObject copy = UnityEngine.Object.Instantiate(prefab, model.parent, false);
                copy.name = $"P{GameSlots + i + 1}Piece";
                if (i % 2 == 1) copy.transform.SetSiblingIndex(model.GetSiblingIndex()); // further back
                var image = copy.transform.Find(PieceImage).GetComponent<Image>();
                image.material = new Material(image.material); // carries the colour
                foreach (Graphic graphic in copy.GetComponentsInChildren<Graphic>(true))
                {
                    graphic.canvasRenderer.SetAlpha(0f); // fades in with the others
                    graphics.Add(graphic);
                }
                _extra[i] = copy.AddComponent<MapPiece>();
                _extra[i]!.Model = model;
            }
            Field("graphicComps").SetValue(board, graphics.ToArray());
        }

        private static void Crown(GameProgressBoard __instance)
        {
#if DEBUG
            LastShown = 0;
            for (int place = 0; place < Math.Max(_shown.Count, GameSlots); place++)
                if (PieceOf(__instance, place).gameObject.activeInHierarchy) LastShown++;
#endif
            if (Network.MapCrowns.GameKnows(_shown, GameSlots)) return;
            bool anyone = !Level.isBossRushMode && GameController.tierCount + GameController.stageCount > 0;
            for (int place = 0; place < _shown.Count; place++)
                PieceOf(__instance, place).Find(PieceCrown).GetComponent<Image>().enabled =
                    anyone && (EveryoneSummary.LastWinners & 1 << _shown[place]) != 0;
        }
    }

    // Moves and lands with the piece it was copied from.
    internal sealed class MapPiece : MonoBehaviour
    {
        internal Transform? Model;
        internal Vector2 FromModel;

        private void LateUpdate()
        {
            transform.position = Model!.position + (Vector3)FromModel;
            AnimatorStateInfo state = Model.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0);
            GetComponent<Animator>().Play(state.fullPathHash, 0, state.normalizedTime);
        }
    }
}
