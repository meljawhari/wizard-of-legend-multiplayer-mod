// CodeTokens.cs, and that nobody else takes whole classes of the game apart
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CodeSearchTests
    {
        [Test]
        private static void TheNumbersOfCalledMethodsAreFoundAndNothingElse()
        {
            var code = new List<byte> { (byte)OpCodes.Ldc_I4.Value, 0x28, 1, 0, 6 };      // a number that looks like a call
            code.AddRange(new byte[] { 0x28, 7, 0, 0, 6 });                               // call
            code.AddRange(new byte[] { 0x45, 2, 0, 0, 0, 0x28, 9, 0, 0, 0x6F, 9, 0, 0 }); // switch with two ways that look like calls
            code.AddRange(new byte[] { 0xFE, 0x06, 8, 0, 0, 0x2B });                      // ldftn
            code.AddRange(new byte[] { 0x23, 0x28, 0, 0, 0, 6, 0, 0, 0 });                // ldc.r8
            code.AddRange(new byte[] { 0x6F, 9, 0, 0, 10, 0x2A });                        // callvirt, ret
            var called = new List<int>();
            T.Equal(true, CodeTokens.Read(code.ToArray(), called), "read to its end");
            T.Equal("6000007,2B000008,A000009", string.Join(",", called.Select(token => token.ToString("X"))), "what is called");
        }

        [Test]
        private static void WhatCannotBeReadIsSaid()
        {
            foreach (var broken in new[] { new byte[] { 0x28, 1, 0 }, new byte[] { 0xFE }, new byte[] { 0x24 }, new byte[] { 0x45, 255, 255, 255, 127 }, new byte[] { 0x45, 255, 255, 255, 255 } })
                T.Equal(false, CodeTokens.Read(broken, new List<int>()), string.Join(" ", broken));
        }

        // Real code: every method of these tests is read to its end, and what it calls can be looked up.
        [Test]
        private static void RealCodeIsReadToItsEnd()
        {
            int read = 0, calls = 0;
            foreach (var type in typeof(CodeSearchTests).Assembly.GetTypes().Where(type => !type.ContainsGenericParameters))
                foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var code = method.GetMethodBody()?.GetILAsByteArray();
                    if (code == null || method.ContainsGenericParameters) continue;
                    var called = new List<int>();
                    if (!CodeTokens.Read(code, called)) T.Equal("", $"{type.Name}.{method.Name}", "not read to its end");
                    foreach (int token in called) if (method.Module.ResolveMethod(token) == null) T.Equal("", $"{type.Name}.{method.Name}", "names nothing");
                    read++;
                    calls += called.Count;
                }
            T.Equal(true, read > 1000 && calls > read, $"{read} methods, {calls} calls");
        }

        [Test]
        private static void OnlyTheSearchTakesTheGamesCodeApart()
        {
            string mod = Path.Combine(InteractionTests.Root(), "WolMultiplayer");
            var others = Directory.GetFiles(mod, "*.cs", SearchOption.AllDirectories)
                .Where(file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && File.ReadAllText(file).Contains("GetOriginalInstructions("))
                .Select(Path.GetFileName).Where(name => name != "CodeSearch.cs" && name != "EarlyStartProof.cs");
            T.Equal("", string.Join(", ", others), "takes methods apart to look for a call: use CodeSearch");
        }
    }
}
