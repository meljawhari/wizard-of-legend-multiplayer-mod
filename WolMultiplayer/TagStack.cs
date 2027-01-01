using System.Collections.Generic;

namespace WolMultiplayer
{
    // Keeps the tags above the wizards readable when the wizards stand close: a tag that would cover
    // one placed before it goes up on top of it, or below where the screen ends. Called in the same order every frame, and a raised
    // tag only comes down again with some room to spare, so nothing flickers. In screen pixels, y down.
    // No Unity types: the unit tests link this file.
    internal sealed class TagStack
    {
        private struct Box { public float Left, Right, Top, Bottom; }

        private readonly List<Box> _boxes = new List<Box>();
        private readonly bool[] _raised;

        internal TagStack(int tags) { _raised = new bool[tags]; }

        internal void Clear() => _boxes.Clear();

        internal void Reserve(float left, float right, float top, float bottom) =>
            _boxes.Add(new Box { Left = left, Right = right, Top = top, Bottom = bottom });

        internal void Reserve(ScreenBox box) => Reserve(box.Left, box.Right, box.Top, box.Bottom);

        /// <summary>Places a tag and returns how far up it has to go. Below 0 = down: there was no room up to the edge.</summary>
        internal float Place(int tag, float left, float right, float top, float bottom, float room)
        {
            const float Touching = 0.01f;
            float spare = _raised[tag] ? room : 0f;
            float up = 0f;
            for (int i = 0; i < _boxes.Count; i++)
            {
                Box box = _boxes[i];
                float below = up == 0f ? spare : 0f;
                if (left - spare >= box.Right || right + spare <= box.Left
                    || top - up >= box.Bottom + below || bottom - up <= box.Top + Touching) continue;
                up = bottom - box.Top;
                i = -1; // the new place has to be clear of all of them
            }
            if (up > 0f && top - up < 0f) up = -Down(left, right, top, bottom, spare);
            _raised[tag] = up != 0f;
            Reserve(left, right, top - up, bottom - up);
            return up;
        }

        private float Down(float left, float right, float top, float bottom, float spare)
        {
            const float Touching = 0.01f;
            float down = 0f;
            for (int i = 0; i < _boxes.Count; i++)
            {
                Box box = _boxes[i];
                float above = down == 0f ? spare : 0f;
                if (left - spare >= box.Right || right + spare <= box.Left
                    || top + down >= box.Bottom - Touching || bottom + down + above <= box.Top) continue;
                down = box.Bottom - top;
                i = -1;
            }
            return down;
        }
    }
}
