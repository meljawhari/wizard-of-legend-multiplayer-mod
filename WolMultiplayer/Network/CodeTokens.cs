using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace WolMultiplayer.Network
{
    /// <summary>Which methods a method's code names, as the numbers (tokens) that stand in it. Reads the bytes only: nothing is looked up or put together.</summary>
    internal static class CodeTokens
    {
        private static readonly OpCode?[] Short = new OpCode?[256], Long = new OpCode?[256]; // Long: after 0xFE

        static CodeTokens()
        {
            foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!(field.GetValue(null) is OpCode code)) continue;
                int value = (ushort)code.Value;
                if (code.Size == 1) Short[value] = code;
                else if (value >> 8 == 0xFE) Long[value & 0xFF] = code;
            }
        }

        /// <summary>False: there is something in it that this does not know. What was found until then is in the list.</summary>
        internal static bool Read(byte[] code, List<int> called)
        {
            for (int at = 0; at < code.Length;)
            {
                OpCode? here = code[at] != 0xFE ? Short[code[at]] : at + 1 < code.Length ? Long[code[at + 1]] : null;
                if (here == null) return false;
                at += here.Value.Size;
                int size = SizeOf(here.Value.OperandType);
                if (at + size > code.Length) return false;
                if (here.Value.OperandType == OperandType.InlineMethod) called.Add(Number(code, at));
                if (here.Value.OperandType == OperandType.InlineSwitch)
                {
                    int ways = Number(code, at);
                    if (ways < 0 || ways > (code.Length - at - size) / 4) return false;
                    size += 4 * ways;
                }
                at += size;
            }
            return true;
        }

        private static int Number(byte[] code, int at) => code[at] | code[at + 1] << 8 | code[at + 2] << 16 | code[at + 3] << 24;

        private static int SizeOf(OperandType kind)
        {
            switch (kind)
            {
                case OperandType.InlineNone: return 0;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar: return 1;
                case OperandType.InlineVar: return 2;
                case OperandType.InlineI8:
                case OperandType.InlineR: return 8;
                default: return 4;
            }
        }
    }
}
