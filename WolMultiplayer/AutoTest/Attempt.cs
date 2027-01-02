#if DEBUG
using System;
using System.Collections;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// One try of a step that has to meet a short moment: "just before it lands", "before the next message". A long picture can swallow such a moment on any computer, and that says nothing
    /// of the mod. So the step is played again, up to a fixed number of times. If the moment never came the step fails all the same, by its name and with words that say where to look.
    /// Five steps had each written this loop for themselves, and each only after it had been red for it. SweepSession.UntilMet plays a step so. Uses no Unity type: unit tests.
    /// </summary>
    internal sealed class Attempt
    {
        internal const int Most = 6;

        /// <summary>
        /// How much later a repeated try begins, for a moment that lies between two messages. One try lasted exactly as long as 73 messages, so nine in a row met the same picture
        /// between two of them, the wrong one (last-shots-2 2027-01-01_12-24-14: 219 pictures of 16.566 ms). Two tries each at no, one and two thirds: however long a try
        /// is, one of the six begins elsewhere, and at 60 pictures a second, three to a message, in each of them.
        /// </summary>
        /// <param name="before">How many tries there were before the one that has missed.</param>
        internal static float OffTheBeat(int before, float beat) => before / 2 % 3 * beat / 3f;

        internal readonly int Number, Of;

        internal Attempt(int number, int of)
        {
            Number = number;
            Of = of;
        }

        /// <summary>For a step that is played once only.</summary>
        internal static Attempt Single => new Attempt(1, 1);

        /// <summary>Why this try has met nothing, or null.</summary>
        internal string? Missed { get; private set; }

        /// <summary>The moment went by, or never was there: the step gives no verdict of this try and ends it.</summary>
        internal void Miss(string why) => Missed = Missed ?? why;

        /// <summary>The verdict would be red, but something of the test's or the computer's own may have made it so. True: this try does not count and there will be another. The last one is judged as it is.</summary>
        internal bool Again(string why)
        {
            if (Number >= Of) return false;
            Miss(why);
            return true;
        }

        /// <summary>
        /// Whether a long picture of the host may have put things apart that go by its word: it was long, and each that is apart had not heard that word. One that had heard it is the mod's fault.
        /// </summary>
        /// <param name="longest">The host's longest picture until then, in seconds.</param>
        /// <param name="knewNothing">For each one that is apart: it acted without the word.</param>
        internal static bool PictureMadeIt(float longest, float tooLong, bool[] knewNothing) => longest > tooLong && knewNothing.Length > 0 && Array.TrueForAll(knewNothing, one => one);

        /// <param name="again">Before each further try: what the last one waited for in vain is forgotten.</param>
        /// <param name="note">Why a try did not count.</param>
        /// <param name="never">The verdict if no try met its moment.</param>
        internal static IEnumerator Until(int most, Func<Attempt, IEnumerator> play, Action again, Action<string> note, Action<string> never)
        {
            for (int number = 1; ; number++)
            {
                var one = new Attempt(number, most);
                yield return play(one);
                if (one.Missed == null) yield break;
                if (number >= most)
                {
                    never($"nothing was tested: the moment never came in {most} tries. Look at the step first, not at the mod. The last one: {one.Missed}");
                    yield break;
                }
                note($"try {number} of {most} does not count: {one.Missed}");
                again();
            }
        }
    }
}
#endif
