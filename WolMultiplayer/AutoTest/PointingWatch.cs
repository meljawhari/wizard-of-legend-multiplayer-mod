#if DEBUG
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Measures, for every arrow and mark that is drawn, by how much it points past what it is for: from the matrix with which it was drawn and from where the
    // wizard or spot is in the camera's picture at that moment. It does not ask the code that turned it. Also how far each name is from its wizard.
    internal static class PointingWatch
    {
        private const float Near = 12f; // pixels: so close to its aim the way is no longer to be seen

        internal static int Arrows, Marks; // measured since Forget
        internal static readonly int[] ArrowsTo = new int[NetManager.MaxSlots]; // the same by whom they are for, also those too close to measure
        internal static float ArrowWorst, MarkWorst;
        internal static string ArrowWhere = "", MarkWhere = "";

        internal static void Forget()
        {
            Arrows = Marks = 0;
            System.Array.Clear(ArrowsTo, 0, ArrowsTo.Length);
            ArrowWorst = MarkWorst = 0f;
            ArrowWhere = MarkWhere = "";
        }

        internal static void Arrow(Player wizard, int slot, Rect icon, Matrix4x4 drawnWith, ScreenBox column)
        {
            ArrowsTo[slot]++;
            Vector2 tip = drawnWith.MultiplyPoint(new Vector3(icon.xMax, icon.center.y)), middle = drawnWith.MultiplyPoint(icon.center);
            if (!Measure(tip - middle, middle, wizard.transform.position + Vector3.up * 0.75f, out float off, out string where)) return;
            Arrows++;
            if (off < ArrowWorst) return;
            ArrowWorst = off;
            ArrowWhere = $"slot {slot}, its column at ({column.Left:F0},{column.Top:F0})-({column.Right:F0},{column.Bottom:F0}), {where}";
        }

        internal static void Mark(int slot, Vector2 spot, Vector2 middle, Matrix4x4 drawnWith, float reach)
        {
            Vector2 tip = drawnWith.MultiplyPoint(middle + Vector2.up * reach); // OnGUI counts down, so this is its lower end
            Vector2 at = drawnWith.MultiplyPoint(middle);
            if (!Measure(tip - at, at, spot, out float off, out string where) || Vector2.Distance(at, OnScreen(spot)) < reach * 1.5f) return;
            Marks++;
            if (off < MarkWorst) return;
            MarkWorst = off;
            MarkWhere = $"slot {slot}, {where}";
        }

        /// <summary>From the middle of a wizard to the nearest point of its name, in units. Below 0: none is drawn.</summary>
        internal static float NameAway(int slot)
        {
            if (!OffscreenIndicators.DrawsTags || !OffscreenIndicators.TagOf.TryGetValue(slot, out ScreenBox tag)) return -1f;
            Vector3 body = GameController.playerScripts[slot].transform.position + Vector3.up * 0.75f;
            Vector2 at = OnScreen(body);
            var nearest = new Vector2(Mathf.Clamp(at.x, tag.Left, tag.Right), Mathf.Clamp(at.y, tag.Top, tag.Bottom));
            return Vector2.Distance(at, nearest) / Mathf.Abs(OnScreen(body + Vector3.up).y - at.y);
        }

        private static bool Measure(Vector2 drawn, Vector2 from, Vector3 aim, out float off, out string where)
        {
            Vector2 at = OnScreen(aim);
            off = Vector2.Angle(drawn, at - from);
            where = $"drawn at ({from.x:F0},{from.y:F0}), what it shows at ({at.x:F0},{at.y:F0}) of {Screen.width}x{Screen.height}, {off:F1} degrees past it";
            return Vector2.Distance(at, from) > Near;
        }

        private static Vector2 OnScreen(Vector3 world)
        {
            Vector3 at = Camera.main.WorldToScreenPoint(world);
            return new Vector2(at.x, Screen.height - at.y);
        }
    }
}
#endif
