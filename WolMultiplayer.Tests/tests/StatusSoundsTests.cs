// A guest plays the sound of a status when the host heard it. coverage/status-sounds.tsv says when that is, and PatchCheck holds it against the game's code.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StatusSoundsTests
    {
        [Test]
        private static void EachStatusSoundsWhenTheHostsDoes()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var rows = File.ReadAllLines(Path.Combine(root, "coverage/status-sounds.tsv")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            foreach (StatusKind kind in Enum.GetValues(typeof(StatusKind)))
            {
                var row = rows.SingleOrDefault(r => r[1] == kind.ToString());
                T.Check(row != null, $"coverage/status-sounds.tsv has one row for {kind}");
                if (row == null) continue;
                T.Equal(row[2] == "heard", new EnemyStatus { Kind = kind }.SoundsNow, kind + " as it begins");
                T.Equal(row[3] == "heard", new EnemyStatus { Kind = kind, Again = true }.SoundsNow, kind + " that is made longer");
                T.Equal(row[2] != "silent" || row[3] != "silent", EnemyStatus.IsHeard(kind), kind + ": kept quiet when the host heard nothing");
            }
            T.Equal(Enum.GetValues(typeof(StatusKind)).Length, rows.Count, "rows and kinds");
        }
    }
}
