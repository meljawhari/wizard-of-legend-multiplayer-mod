// The game's methods that know only two players (kind "two-players", Type::method). The game has at most two, a
// session four, so each needs an answer for wizards 3 and 4 in coverage/two-players.tsv (CodeAnswers.cs).
// A method is found by its code: it
//   - asks whether a player's number is 0 or 1, or uses the number as yes or no
//   - takes a place of an array made for two by a player's number
//   - takes the second of the list of players, or a member named after the second player (p2..., P2..., player2)
//   - compares how many players there are with 1 or 2
//   - asks about "both players"
//   - forces a whole number into 0 to 1, as the score of versus does with the slot (the third and fourth wizard become the second)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Text.RegularExpressions;

internal static class TwoPlayers
{
    /// <summary>One instruction. Member: the field or method it names, as Type::member, else null. Number: the one it puts on the stack.</summary>
    internal readonly record struct Step(string Method, OpCode Code, string? Member, int? Number = null);

    // Instructions from one part of an expression to the next.
    private const int NewArrayReach = 40, IndexReach = 14;

    private static readonly Regex Number = new Regex("::(get_)?(playerID|givenID|playerIndex)$", RegexOptions.IgnoreCase);
    private static readonly Regex Second = new Regex(@"::([pP]2[A-Z]\w*|player2\w*)$");
    private static readonly Regex Count = new Regex(@"::\w*(numberOfPlayers|playerCount)$", RegexOptions.IgnoreCase);
    private static readonly Regex Players = new Regex("::(playerScripts|activePlayers)$");

    /// <param name="steps">In the order of the code, method after method.</param>
    internal static SortedSet<string> Find(IEnumerable<Step> steps)
    {
        var methods = steps.GroupBy(s => s.Method).Select(g => (Name: g.Key, Code: g.ToList())).ToList();
        var ofTwo = methods.SelectMany(m => ArraysOfTwo(m.Code)).ToHashSet();
        return new SortedSet<string>(methods.Where(m => KnowsTwo(m.Name, m.Code, ofTwo)).Select(m => m.Name), StringComparer.Ordinal);
    }

    private static IEnumerable<string> ArraysOfTwo(List<Step> code)
    {
        for (int i = 1; i < code.Count; i++)
        {
            if (code[i].Code != OpCodes.Newarr || code[i - 1].Code != OpCodes.Ldc_I4_2) continue;
            string? field = code.Skip(i + 1).Take(NewArrayReach).FirstOrDefault(s => s.Code == OpCodes.Stfld || s.Code == OpCodes.Stsfld).Member;
            if (field != null) yield return field;
        }
    }

    private static bool KnowsTwo(string name, List<Step> code, HashSet<string> ofTwo)
    {
        if (name.Contains("BothPlayers")) return true;
        bool Is(int i, Regex what) => i >= 0 && code[i].Member is string member && what.IsMatch(member);
        for (int i = 0; i < code.Count; i++)
        {
            OpCode op = code[i].Code, next = i + 1 < code.Count ? code[i + 1].Code : OpCodes.Nop;
            string? member = code[i].Member;
            bool zero = op == OpCodes.Ldc_I4_0, one = op == OpCodes.Ldc_I4_1, two = op == OpCodes.Ldc_I4_2;
            bool compared = next.FlowControl == FlowControl.Cond_Branch || next == OpCodes.Ceq || next == OpCodes.Cgt || next == OpCodes.Clt;
            if (Is(i, Second) || (member != null && member.Contains("BothPlayers"))) return true;
            if (Is(i - 1, Number) && (op.FlowControl == FlowControl.Cond_Branch && op.StackBehaviourPop == StackBehaviour.Popi
                                      || (zero || one) && compared)) return true;
            if (Is(i - 1, Count) && (one || two) && compared) return true;
            if (i > 1 && member != null && member.EndsWith("Mathf::Clamp") && code[i - 1].Code == OpCodes.Ldc_I4_1 && code[i - 2].Code == OpCodes.Ldc_I4_0) return true;
            if (Is(i - 1, Players) && one && next == OpCodes.Ldelem_Ref) return true;
            if (Is(i - 3, Players) && code[i - 2].Code == OpCodes.Ldlen && (one || two) && compared) return true;
            if (member == null || !ofTwo.Contains(member)) continue;
            var index = code.Skip(i + 1).Take(IndexReach).TakeWhile(s => !IsElement(s.Code)).ToList();
            if (index.Count < IndexReach && index.Any(s => s.Member != null && Number.IsMatch(s.Member))) return true;
        }
        return false;
    }

    private static bool IsElement(OpCode op) => op.Name!.StartsWith("ldelem") || op.Name!.StartsWith("stelem");
}
