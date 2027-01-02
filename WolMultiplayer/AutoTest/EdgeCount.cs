#if DEBUG
namespace WolMultiplayer.AutoTest
{
    // What the pictures of a copy hold, for EdgePixels. No Unity types: the unit tests link this file.
    // The same copy is drawn with both rings, without the inner one's colour, and without both. What is there without both is the body, whatever its colour.
    // What is there only with them is a ring, whatever its colour: a lit shader takes the colours of the lights around, and a ring in a changed colour is no body.
    internal static class EdgeCount
    {
        internal struct Dot
        {
            internal readonly byte R, G, B, A;
            internal Dot(byte r, byte g, byte b, byte a) { R = r; G = g; B = b; A = a; }
            internal int Most => R > G ? (R > B ? R : B) : (G > B ? G : B);
            internal bool Bright => Most >= 26;        // a tenth: less is not to be seen
            internal bool Lit => Bright || A >= 25;
            internal bool Same(Dot other) => R == other.R && G == other.G && B == other.B && A == other.A;
        }

        internal struct Counted
        {
            internal int Ring, Sign, Body;
            internal int Off;        // of Ring: in another colour than the ring's
            internal Dot FirstOff;
        }

        // signed: the inner ring holds a sign of the game, and is counted for itself. colour: what the outer ring is to have.
        internal static Counted Of(Dot[] full, Dot[] noInner, Dot[] noRings, bool signed, Dot colour)
        {
            var counted = new Counted();
            for (int i = 0; i < full.Length; i++)
            {
                if (noRings[i].Lit) { counted.Body++; continue; }
                if (!full[i].Bright) continue;
                if (signed && !full[i].Same(noInner[i])) { counted.Sign++; continue; }
                counted.Ring++;
                if (Alike(full[i], colour)) continue;
                if (counted.Off++ == 0) counted.FirstOff = full[i];
            }
            return counted;
        }

        private static bool Alike(Dot one, Dot colour)
        {
            float its = one.Most, most = colour.Most;
            return Near(one.R / its - colour.R / most) && Near(one.G / its - colour.G / most) && Near(one.B / its - colour.B / most);
        }

        private static bool Near(float apart) => apart < 0.15f && apart > -0.15f;
    }
}
#endif
