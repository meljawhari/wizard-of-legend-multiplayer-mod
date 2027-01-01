#if DEBUG
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// What a screen saw in the states of an enemy, each with the number of its state, which is the same on every screen. A guest is some frames behind: listening from
    /// the same moment on as the host, it also hears what the host's enemy had begun before (ground-aims 2026-12-29_19-10-39). Uses no Unity type.
    /// </summary>
    internal sealed class NumberedWords
    {
        private readonly List<KeyValuePair<byte, string>> _all = new List<KeyValuePair<byte, string>>();

        internal void Clear() => _all.Clear();

        internal void Add(byte number, string word) => _all.Add(new KeyValuePair<byte, string>(number, word));

        /// <summary>The words of the states after this one, with commas. The numbers begin again after 255.</summary>
        internal string After(byte number)
        {
            var words = new List<string>();
            foreach (var one in _all)
                if ((sbyte)(byte)(one.Key - number) > 0) words.Add(one.Value);
            return string.Join(",", words.ToArray());
        }
    }
}
#endif
