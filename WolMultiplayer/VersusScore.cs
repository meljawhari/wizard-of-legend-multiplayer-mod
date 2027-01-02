using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The rounds won in versus stand beside the health bar of whoever won them (ScorePlaces.cs), with an empty place for each that is
    // still missing. The game hangs them up by slot: player 1 at the left, player 2 at the right. In a session the left bar is the own
    // one on every screen and the others are in the list (FriendBars), so there they would stand beside somebody else's, or beside nobody's.
    // Each row of the game goes into a frame of ours, which follows the bar and is gone while the bar is. The tokens stay the game's own.
    [ModFeature]
    internal static class VersusScore
    {
        private static readonly AccessTools.FieldRef<PvpController, int> Rounds = AccessTools.FieldRefAccess<PvpController, int>("maxRoundCount");
        private static readonly AccessTools.FieldRef<PvpController, GameObject> Token = AccessTools.FieldRefAccess<PvpController, GameObject>("winCountTokenPrefab");

        private sealed class Frame
        {
            internal RectTransform Place = null!, Empty = null!;
            internal Transform? Row;
            internal ScreenBox At;
            internal Vector2 Canvas;
            internal int Places, Tokens = -1;
            internal bool Own, Shown;
        }

        private static readonly Frame?[] _frames = new Frame?[NetManager.MaxSlots];

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(747, "versus score", Tick); // after the friends' bars

        private static void OnSessionEnd()
        {
            System.Array.Clear(_frames, 0, _frames.Length);
#if DEBUG
            PlaceAsCameraMoves = Vector3.zero;
            PlacedMoving = 0;
#endif
        }

        // The frames go with their arena.
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _frames.Length; slot++)
                if (_frames[slot] != null && _frames[slot]!.Place == null) _frames[slot] = null;
        }

        /// <summary>What a player's score is drawn in. Null = there is none yet.</summary>
        internal static Transform? FrameOf(int slot) => _frames[slot] is Frame frame && frame.Place != null ? frame.Place : null;

        /// <summary>In screen pixels, y down. Null = it is not shown.</summary>
        internal static ScreenBox? BoxOf(int slot) => _frames[slot] is Frame frame && frame.Place != null && frame.Shown ? frame.At : (ScreenBox?)null;

        private static void Tick()
        {
            PvpController? match = PvpMatchEnd.Controller;
            if (match == null || !NetManager.SessionActive) return;
#if DEBUG
            if (PlaceAsCameraMoves != Vector3.zero) { PlaceMoving(match); return; }
#endif
            for (int slot = 0; slot < _frames.Length; slot++) Follow(match, slot);
        }

#if DEBUG
        // For a test: every score is placed anew once, in a picture in which the camera has moved on by this much and the canvas has not followed yet.
        internal static Vector3 PlaceAsCameraMoves;
        internal static int PlacedMoving; // scores placed that way

        private static void PlaceMoving(PvpController match)
        {
            Transform camera = Camera.main.transform;
            Vector3 stood = camera.position, by = PlaceAsCameraMoves;
            PlaceAsCameraMoves = Vector3.zero;
            camera.position = stood + by;
            try
            {
                for (int slot = 0; slot < _frames.Length; slot++)
                {
                    if (!(_frames[slot] is Frame frame)) continue;
                    frame.Tokens = -1;
                    Follow(match, slot);
                    if (frame.Tokens >= 0) PlacedMoving++;
                }
            }
            finally { camera.position = stood; }
        }
#endif

        private static void Follow(PvpController match, int slot)
        {
            bool own = slot == InputCapture.LocalSlot;
            ScreenBox? bar = own ? OwnStatusBar.FrameBox : FriendBars.FrameOf(slot);
            Frame? frame = _frames[slot];
            if (frame == null || frame.Place == null)
            {
                if (bar == null) return;
                _frames[slot] = frame = NewFrame(match, slot);
            }
            Transform row = PvpWinTokenWidenPatch.RowFor(match, slot);
            int tokens = row.childCount;
            int places = ScorePlaces.Count(Rounds(match), tokens);
            ScreenBox at = bar is ScreenBox held ? ScorePlaces.Row(held, own, places) : default;
            bool shown = bar != null && !EquipmentPanel.Hides(at);
            if (shown != frame.Shown)
            {
                frame.Shown = shown;
                frame.Place.localScale = shown ? Vector3.one : Vector3.zero;
            }
            if (!shown) return;
            var canvas = (RectTransform)frame.Place.GetComponentInParent<Canvas>().rootCanvas.transform;
            if (frame.Row == row && frame.Tokens == tokens && frame.Places == places && frame.Own == own && frame.Canvas == canvas.rect.size && Same(frame.At, at)) return;
            if (row.parent != frame.Place) Fill((RectTransform)row, frame.Place);
            if (frame.Places != places || frame.Own != own) Empties(match, frame, own, places);
            frame.Row = row;
            frame.Tokens = tokens;
            frame.Places = places;
            frame.Own = own;
            frame.Canvas = canvas.rect.size;
            frame.At = at;
            Put(frame.Place, at, canvas);
            for (int win = 0; win < tokens; win++) Cell((RectTransform)row.GetChild(win), win, own, places);
        }

        private static bool Same(ScreenBox a, ScreenBox b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

        private static Frame NewFrame(PvpController match, int slot)
        {
            var ui = match.transform.Find("PvPUI");
            var frame = new Frame { Place = Part("Score" + slot, ui), Shown = true };
            frame.Place.anchorMin = frame.Place.anchorMax = 0.5f * Vector2.one;
            frame.Place.pivot = Vector2.zero;
            frame.Empty = Part("Empty", frame.Place);
            Fill(frame.Empty, frame.Place);
            return frame;
        }

        private static RectTransform Part(string name, Transform under)
        {
            var part = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            part.gameObject.layer = under.gameObject.layer;
            part.SetParent(under, false);
            return part;
        }

        private static void Fill(RectTransform part, RectTransform whole)
        {
            part.SetParent(whole, false);
            part.localScale = Vector3.one;
            part.pivot = 0.5f * Vector2.one;
            part.anchorMin = Vector2.zero;
            part.anchorMax = Vector2.one;
            part.offsetMin = part.offsetMax = Vector2.zero;
        }

        private static void Cell(RectTransform part, int win, bool own, int places)
        {
            float from = ScorePlaces.Begin(win, own, places);
            part.anchorMin = new Vector2(from, 0f);
            part.anchorMax = new Vector2(from + 1f / places, 1f);
            part.offsetMin = part.offsetMax = Vector2.zero;
        }

        // The round ground of the game's own token, dark and without a face.
        private static void Empties(PvpController match, Frame frame, bool own, int places)
        {
            Sprite round = Token(match).transform.Find("Circle").GetComponent<Image>().sprite;
            while (frame.Empty.childCount < places)
            {
                // With a light rim, as a token has one: where the arena ends the screen is black.
                Image rim = Disc(Part("RoundToWin", frame.Empty), round, new Color(0.55f, 0.55f, 0.55f, 0.9f));
                Image ground = Disc(Part("Ground", rim.transform), round, new Color(0.1f, 0.1f, 0.1f, 1f));
                Fill(ground.rectTransform, rim.rectTransform);
                ground.rectTransform.anchorMin = 0.08f * Vector2.one;
                ground.rectTransform.anchorMax = 0.92f * Vector2.one;
            }
            for (int i = 0; i < frame.Empty.childCount; i++)
            {
                var place = (RectTransform)frame.Empty.GetChild(i);
                place.gameObject.SetActive(i < places);
                if (i >= places) continue;
                Cell(place, i, own, places);
                float edge = 0.05f / places; // a little smaller than a token
                place.anchorMin += new Vector2(edge, 0.05f);
                place.anchorMax -= new Vector2(edge, 0.05f);
            }
        }

        private static Image Disc(RectTransform part, Sprite round, Color color)
        {
            var disc = part.gameObject.AddComponent<Image>();
            disc.sprite = round;
            disc.color = color;
            disc.raycastTarget = false;
            return disc;
        }

        // By its share of the canvas and not by way of the camera: the canvas follows the camera only as it is drawn, so while the camera moves
        // that way ends somewhere else, and the score would stay there.
        private static void Put(RectTransform place, ScreenBox at, RectTransform canvas)
        {
            place.sizeDelta = OnCanvas(place, canvas, at.Right, at.Top) - OnCanvas(place, canvas, at.Left, at.Bottom);
            place.localPosition = OnCanvas(place, canvas, at.Left, at.Bottom);
        }

        private static Vector2 OnCanvas(RectTransform place, RectTransform canvas, float x, float y)
        {
            Rect all = canvas.rect;
            var point = new Vector3(all.xMin + all.width * x / Screen.width, all.yMax - all.height * y / Screen.height, 0f);
            return place.parent.InverseTransformPoint(canvas.TransformPoint(point));
        }
    }
}
