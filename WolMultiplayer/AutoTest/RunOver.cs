#if DEBUG
using System;
using System.Globalization;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Tells the other games of a run that one of them has ended with an error: the run cannot pass any more, and each step would
    /// wait for that game until its time is up. Goes by a file, past the mod. Uses no Unity type.
    /// </summary>
    internal sealed class RunOver
    {
        private const float LookEverySec = 0.5f;
        private const string End = "end"; // a file without it is still being written

        private readonly Func<string> _said;
        private readonly long _began;
        private float _nextLook;

        /// <param name="said">What the file says by now; "" = there is none.</param>
        /// <param name="began">When this game started. The file of a run before is older.</param>
        internal RunOver(Func<string> said, DateTime began)
        {
            _said = said;
            _began = began.Ticks;
        }

        internal static string Word(DateTime utcNow, string role, string why) =>
            utcNow.Ticks.ToString(CultureInfo.InvariantCulture) + "\n" + role + ": " + why.Replace('\r', ' ').Replace('\n', ' ') + "\n" + End;

        /// <summary>Who ended and why; "" = nobody.</summary>
        internal string Look(float now)
        {
            if (now < _nextLook) return "";
            _nextLook = now + LookEverySec;
            string[] said = _said().Split('\n');
            return said.Length == 3 && said[2] == End && long.TryParse(said[0], NumberStyles.None, CultureInfo.InvariantCulture, out long at) && at >= _began ? said[1] : "";
        }
    }
}
#endif
