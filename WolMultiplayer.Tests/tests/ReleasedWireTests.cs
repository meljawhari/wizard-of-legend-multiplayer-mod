// Two versions with the same protocol number let each other in. If their messages differ, a guest reads the host's numbers in the wrong places. So the first change after a release needs a new number.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ReleasedWireTests
    {
        private const string List = "coverage/released-wire.tsv";

        internal static string SumOf(string entry)
        {
            using var sha = SHA256.Create();
            string plain = string.Join("\n", entry.Replace("\r", "").Trim().Split('\n').Select(l => l.TrimEnd()));
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(plain))).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>What is wrong with this protocol number and these messages, "" if nothing is. The versions are those that CHANGELOG.md names, the newest first.</summary>
        private static string Fault(IEnumerable<string> rows, IEnumerable<string> versions, int protocol, string sum)
        {
            var released = rows.Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            foreach (var row in released)
                if (row.Length != 3 || !int.TryParse(row[1], out _) || !Regex.IsMatch(row[2], "^(-|[0-9a-f]{64})$")) return $"{List}: no row: {string.Join(" ", row)}";
            string? newest = versions.FirstOrDefault();
            if (newest != null && released.All(row => row[0] != newest)) return $"{newest} is released, and {List} does not say with which messages. If they are still the same, its row is: {newest}\t{protocol}\t{sum}";
            foreach (var row in released)
                if (protocol < int.Parse(row[1])) return $"protocol {protocol} is older than that of the released {row[0]}, {row[1]}";
            foreach (var row in released)
            {
                int its = int.Parse(row[1]);
                if (protocol == its && row[2] != sum) return $"{row[0]} went out with protocol {its} and other messages: raise Handshake.Protocol to {its + 1}, with an entry of its own in WireFormats.cs, and leave the entry of {its} as it was";
            }
            return "";
        }

        [Test]
        private static void OtherMessagesThanAReleasedVersionNeedANewProtocol()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string? entry = WireFormatTests.Entry(Handshake.Protocol);
            T.Check(entry != null, "the protocol has an entry in WireFormats.cs");
            var versions = Regex.Matches(File.ReadAllText(Path.Combine(root, "CHANGELOG.md")), @"(?m)^## \[(\d+\.\d+\.\d+)\]").Cast<Match>().Select(m => m.Groups[1].Value);
            T.Equal("", Fault(File.ReadAllLines(Path.Combine(root, List)), versions, Handshake.Protocol, SumOf(entry ?? "")), "the messages and the released versions");
        }

        // The entry of a released protocol says what those who have that version send.
        [Test]
        private static void TheEntriesOfReleasedProtocolsStayAsTheyWere()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            foreach (var row in File.ReadAllLines(Path.Combine(root, List)).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')))
                if (row[2] != "-") T.Equal(row[2], SumOf(WireFormatTests.Entry(ushort.Parse(row[1])) ?? ""), $"the messages of {row[0]}, protocol {row[1]}");
        }

        [Test]
        private static void WhatTheGuardRefuses()
        {
            string now = SumOf("01 InputState\n02 Other"), other = SumOf("01 InputState\n02 Other\n03 New");
            string[] rows = { "# a word", "1.1.0\t7\t-", "1.9.0\t8\t" + now }, both = { "1.9.0", "1.1.0" };
            T.Equal(now, SumOf("\r\n01 InputState\r\n02 Other\r\n"), "line ends do not count");
            T.Equal("", Fault(rows, both, 8, now), "nothing changed since the release");
            T.Check(Fault(rows, both, 8, other).Contains("raise Handshake.Protocol to 9"), "a change under the released number");
            T.Equal("", Fault(rows, both, 9, other), "a change under a new number");
            T.Check(Fault(rows, both, 7, now).Contains("is older"), "back to an old number");
            T.Check(Fault(rows.Take(2), new[] { "1.1.0" }, 7, now).Contains("to 8"), "a release whose messages nobody wrote down");
            T.Equal("", Fault(rows.Take(2), new[] { "1.1.0" }, 8, other), "not released yet: it may change");
            T.Check(Fault(rows.Take(2), both, 8, now).Contains("1.9.0\t8\t" + now), "a release without a row says which row is missing");
            T.Check(Fault(new[] { "1.9.0 8" }, both, 8, now).Contains("no row"), "a row that cannot be read");
        }
    }
}
