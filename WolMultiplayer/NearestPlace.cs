using System;
using System.Collections.Generic;

namespace WolMultiplayer
{
    // Where a name or an arrow goes if the place that is right for it is taken: to the nearest one that is free, to any side. Until 1.9.0 a name went to the
    // side of each bar and score in turn, and ended 262 pixels from its wizard where 33 further down was room (the owner's match of three, 2027-01-01).
    // Called once a picture for each thing. A thing that has given way stays where it is while that is nearly as good, so nothing jumps
    // to and fro when something moves by a pixel. In screen pixels, y down. No Unity types: the unit tests link this file.
    internal sealed class NearestPlace
    {
        private struct Before { public bool Aside; public float AwayX, AwayY, Left, Top; public int Waited; }

        private const float Resting = 1f; // a place right beside something is up to this far from it: places are whole pixels

        private const float Nearly = 2f;  // so near to the right place it slides back to it
        private const float Leaving = 3f; // a pixel away from where it was counts as so many towards the right place, up to the room
        private const int Patience = 30;  // pictures. A better place with less room than that is taken once it was free for so long without a break: a name stood 54 pixels to the side for good, with a
                                          // place 23 below free, because between bar and wizard were 7 pixels to spare and not 8 (arrows-4p 2027-01-01_18-51-33)

        private readonly Before[] _before;
        private readonly List<float> _lefts = new List<float>(), _tops = new List<float>();

        internal NearestPlace(int things) { _before = new Before[things]; }

        /// <summary>Whether it had to give way in the last picture.</summary>
        internal bool IsAside(int thing) => _before[thing].Aside;

        /// <param name="right">The place that is right for it, if nothing is there.</param>
        /// <param name="within">It may not leave this.</param>
        /// <param name="room">How much better another place has to be, and how far from everything, before the thing goes there.</param>
        internal ScreenBox Find(int thing, ScreenBox right, List<ScreenBox> taken, ScreenBox within, float room)
        {
            float width = right.Width, height = right.Height;
            right.MoveTo(Held(right.Left, within.Left, within.Right - width), Held(right.Top, within.Top, within.Bottom - height));
            Before before = _before[thing];
            bool back = before.Aside && Math.Max(Math.Abs(before.AwayX), Math.Abs(before.AwayY)) > Nearly;
            bool fits = IsFree(right, taken, 0f);
            if (fits && (!back || before.Waited >= Patience || IsFree(right, taken, room)))
            {
                _before[thing] = default(Before);
                return right;
            }
            _lefts.Clear();
            _tops.Clear();
            _lefts.Add(right.Left);
            _tops.Add(right.Top);
            foreach (ScreenBox one in taken)
            {
                _lefts.Add((float)Math.Floor(one.Left - width));
                _lefts.Add((float)Math.Ceiling(one.Right));
                _tops.Add((float)Math.Floor(one.Top - height));
                _tops.Add((float)Math.Ceiling(one.Bottom));
            }
            // If anything is free, one of these is: whatever lies free can be pushed towards the right place until it touches something on each way.
            ScreenBox best = right, narrow = right;
            float least = float.MaxValue, leastNarrow = fits ? 0f : float.MaxValue;
            foreach (float left in _lefts)
            {
                if (left < within.Left || left + width > within.Right) continue;
                foreach (float top in _tops)
                {
                    if (top < within.Top || top + height > within.Bottom || left == right.Left && top == right.Top) continue;
                    float acrossX = left - right.Left, acrossY = top - right.Top;
                    float far = (float)Math.Sqrt(acrossX * acrossX + acrossY * acrossY);
                    var place = new ScreenBox(left, top, left + width, top + height);
                    float moved = before.Aside ? Moved(before, place, right) : 0f;
                    far += Math.Min(room, Leaving * moved);
                    if (far >= least || !IsFree(place, taken, 0f)) continue;
                    if (moved > room && !IsFree(place, taken, room))
                    {
                        if (far >= leastNarrow) continue;
                        leastNarrow = far;
                        narrow = place;
                        continue;
                    }
                    least = far;
                    best = place;
                }
            }
            // Only places with little room are left: better than lying on something.
            if (least == float.MaxValue && before.Aside)
            {
                _before[thing] = default(Before);
                return Find(thing, right, taken, within, room);
            }
            int waited = leastNarrow < least ? before.Waited + 1 : 0;
            if (waited > Patience && !fits)
            {
                best = narrow;
                waited = 0;
            }
            _before[thing] = new Before { Aside = true, Waited = waited, AwayX = best.Left - right.Left, AwayY = best.Top - right.Top, Left = best.Left, Top = best.Top };
            return best;
        }

        // How far it would be from where it was, either on the screen (beside a bar) or for its wizard (beside another name), each way by itself.
        private static float Moved(Before before, ScreenBox place, ScreenBox right) =>
            Math.Min(Math.Abs(place.Left - before.Left), Math.Abs(place.Left - right.Left - before.AwayX))
            + Math.Min(Math.Abs(place.Top - before.Top), Math.Abs(place.Top - right.Top - before.AwayY));

        private static bool IsFree(ScreenBox box, List<ScreenBox> taken, float room)
        {
            foreach (ScreenBox one in taken)
            {
                float apart = Math.Max(Math.Max(one.Left - box.Right, box.Left - one.Right), Math.Max(one.Top - box.Bottom, box.Top - one.Bottom));
                if (apart < 0f || apart > Resting && apart < room) return false;
            }
            return true;
        }

        private static float Held(float at, float least, float most) => Math.Max(least, Math.Min(most, at));
    }

    /// <summary>Which way something on the screen points. 0 = right, 90 = down, in degrees as OnGUI turns.</summary>
    internal static class PointsTo
    {
        /// <summary>From where it is drawn, not from the middle of the screen: whatever had to give way stands elsewhere.</summary>
        internal static float Degrees(float fromX, float fromY, float toX, float toY) =>
            (float)(Math.Atan2(toY - fromY, toX - fromX) * 180.0 / Math.PI);

        /// <summary>How far apart two ways are, 0 to 180.</summary>
        internal static float Apart(float one, float other)
        {
            float apart = Math.Abs(one - other) % 360f;
            return apart > 180f ? 360f - apart : apart;
        }

        /// <summary>
        /// The same for a mark, whose picture points down. Over its spot it stays upright, and so it does with the spot inside its picture (reach), where a
        /// pixel more or less would turn it right round. wasTurned: of the picture before.
        /// </summary>
        internal static float Mark(float fromX, float fromY, float toX, float toY, float reach, ref bool wasTurned)
        {
            float x = toX - fromX, y = toY - fromY, far = (float)Math.Sqrt(x * x + y * y);
            wasTurned = far > (wasTurned ? reach : reach * 1.25f);
            return wasTurned ? Degrees(fromX, fromY, toX, toY) - 90f : 0f;
        }
    }
}
