#if DEBUG
using System;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// The texts of a SweepSession: step|stage|what the stage adds|number and mark of the end, and an answer number|stage|words|mark. Each order has
    /// a number of its own besides that of its step, and an answer names it: "greets" for the book took the answer to "greets" for the wardrobe, two orders
    /// of one step (hit-count 2026-12-28_19-17-59), and swap-press asked twice in the same words how the dummies lie and took the first answer for both
    /// (2026-12-28_19-33-57). Uses no Unity type.
    /// </summary>
    internal sealed class OrderWords
    {
        internal const string End = "end"; // a file without it is still being written

        private int _step, _count;

        /// <summary>Each call gives a new order, in the same words too. "arm" begins a step.</summary>
        internal string Order(string stage, params string[] what)
        {
            if (stage == "arm") _step++;
            _count++;
            return $"{_step}|{stage}|{string.Join("|", what)}|{_count}{End}";
        }

        internal static bool IsWhole(string order) => order.EndsWith(End, StringComparison.Ordinal);

        internal static string Answer(string[] order, string what) => $"{order[order.Length - 1]}|{order[1]}|{what}|{End}";

        /// <summary>Whether this is the Answer to that order, in those words. Asked in every frame, so it builds none to compare with.</summary>
        internal static bool Says(string answer, string[] order, string what)
        {
            int at = 0;
            return Next(answer, order[order.Length - 1], ref at) && Next(answer, "|", ref at) && Next(answer, order[1], ref at) && Next(answer, "|", ref at)
                && Next(answer, what, ref at) && Next(answer, "|", ref at) && Next(answer, End, ref at) && at == answer.Length;
        }

        private static bool Next(string text, string part, ref int at)
        {
            if (string.CompareOrdinal(text, at, part, 0, part.Length) != 0) return false;
            at += part.Length;
            return true;
        }

        /// <summary>
        /// The parts of a text that is asked for in every frame and seldom changes: split once, as long as it is the same one. An order of a random fight has its whole
        /// stretch in it, more than 1 KB, and splitting it in each frame made more garbage than all of the mod. Whoever gets the parts only reads them.
        /// </summary>
        internal sealed class Parts
        {
            private string? _text;
            private string[] _parts = new string[0];

            internal string[] Of(string text)
            {
                if (ReferenceEquals(text, _text)) return _parts;
                _parts = text.Split('|');
                _text = text;
                return _parts;
            }
        }

        /// <summary>What Read says, kept while neither the answer nor the order is another one.</summary>
        internal sealed class LastRead
        {
            private string? _answer, _order;
            private string _said = "";

            internal string Of(string answer, string order)
            {
                if (ReferenceEquals(answer, _answer) && ReferenceEquals(order, _order)) return _said;
                _said = Read(answer, order);
                _answer = answer;
                _order = order;
                return _said;
            }
        }

        /// <summary>Whether whoever gave this order knows an answer to these words as one to it. swing-turn changed the name of its stage before it answered: the host waited 60 s in vain in each of four
        /// stages, though the guest had cast all (2026-12-30_08-56-11). An answer to an older order is none of that kind: it is let through and not read.</summary>
        internal static bool Knows(string order, string[] answered)
        {
            string[] asked = order.Split('|');
            return asked.Length < 3 || asked[asked.Length - 1] != answered[answered.Length - 1] || asked[1] == answered[1];
        }

        /// <summary>"" = nothing about this order yet.</summary>
        internal static string Read(string answer, string order)
        {
            string[] told = answer.Split('|'), asked = order.Split('|');
            return told.Length == 4 && told[3] == End && told[0] == asked[asked.Length - 1] && told[1] == asked[1] ? told[2] : "";
        }
    }
}
#endif
