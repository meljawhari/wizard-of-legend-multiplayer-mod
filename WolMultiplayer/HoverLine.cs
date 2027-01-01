using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace WolMultiplayer
{
    /// <summary>
    /// A line of a menu takes the focus when the mouse moves on it. Not when it only appears under a pointer
    /// that rests there: that would take the focus away from a player with a controller or the keyboard.
    /// </summary>
    internal sealed class HoverLine : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        // Tests put their own mouse here.
        internal static Func<Vector3> Pointer = () => Input.mousePosition;

        private static Vector3 _place;   // of the pointer, one for all lines
        private static int _seenFrame = -10, _movedFrame = -10;

        private Action _focus = null!;
        private bool _inside;

        internal static HoverLine Add(GameObject line, Action focus)
        {
            var hover = line.AddComponent<HoverLine>();
            hover._focus = focus;
            return hover;
        }

        public void OnPointerEnter(PointerEventData data) => _inside = true;
        public void OnPointerExit(PointerEventData data) => _inside = false;
        private void OnDisable() => _inside = false;

        private void Update()
        {
            // Every line follows the mouse, also when it is elsewhere: that is how it counts as resting.
            if (_seenFrame != Time.frameCount) FollowMouse();
            // The line may hear of the pointer a frame after the mouse has moved.
            if (_inside && Time.frameCount - _movedFrame <= 1) _focus();
        }

        private static void FollowMouse()
        {
            Vector3 now = Pointer();
            // After a while without any menu nobody knows whether the mouse has moved just now.
            if (now != _place && _seenFrame >= Time.frameCount - 1) _movedFrame = Time.frameCount;
            _place = now;
            _seenFrame = Time.frameCount;
        }
    }
}
