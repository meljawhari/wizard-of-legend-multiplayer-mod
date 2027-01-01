// A test that throws must say where: the FAIL line is often all that is read.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class ThrownTests
    {
        private sealed class Told : Exception
        {
            private readonly string _trace;
            internal Told(string trace) : base("Object reference not set\r\nto an instance of an object") => _trace = trace;
            public override string StackTrace => _trace;
        }

        // As the game's Mono writes it (ground-aims 2026-12-29_19-53-31).
        private const string Trace = "  at UnityEngine.Transform.get_position () [0x00000] in <filename unknown>:0 \n"
            + "  at WolMultiplayer.AutoTest.EnemyKept.Rests (.Boss boss) [0x00000] in <filename unknown>:0 \n"
            + "  at WolMultiplayer.AutoTest.SoakSession.Tick (Single now) [0x00000] in <filename unknown>:0 \n";

        [Test]
        private static void TheFirstPlaceOfOursIsNamed()
        {
            T.Equal("Told: Object reference not set  to an instance of an object at EnemyKept.Rests (.Boss boss)", Thrown.Short(new Told(Trace)), "text");
            T.Equal("Told: Object reference not set  to an instance of an object at EnemyKept.Rests (.Boss boss)",
                Thrown.Short(new System.Reflection.TargetInvocationException(new Told(Trace))), "thrown inside a call by reflection");
            T.Equal("EnemyKept.Rests (.Boss boss)|SoakSession.Tick (Single now)", string.Join("|", Thrown.Places(new Told(Trace))), "ours only");
            T.Equal("Foo.Bar ()", string.Join("|", Thrown.Places(new Told("  at Foo.Bar () [0x00000] in <filename unknown>:0"))), "none of ours");
            T.Equal(5, Thrown.Places(new Told(string.Concat(Enumerable.Repeat(Trace, 9)))).Count, "at most");
            T.Check(Thrown.Short(new Told("")).EndsWith("(without a place)"), "no trace");
        }

        // The line that makes a failure of a caught exception, within the next lines after the catch.
        private static List<string> Placeless(string[] lines)
        {
            var found = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                if (!Regex.IsMatch(lines[i], @"catch \((System\.)?Exception e\)")) continue;
                foreach (string line in lines.Skip(i).Take(6))
                    if (Regex.IsMatch(line, @"\b(Fail|Abort|Wrong|Tell)\(.*\be\.(Message|GetType)")) found.Add(line.Trim());
            }
            return found;
        }

        [Test]
        private static void EveryScenarioThatCatchesAnExceptionSaysWhere()
        {
            T.Equal(1, Placeless(new[] { "catch (Exception e)", "{", "    Abort(\"test-code\", e.Message);" }).Count, "a new one is found");
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
                foreach (string line in Placeless(File.ReadAllLines(file))) T.Check(false, $"{Path.GetFileName(file)}: use Thrown.Short(e), it names the place: {line}");
        }
    }
}
