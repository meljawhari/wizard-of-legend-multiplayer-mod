// Diagnostics/RecordWriter.cs (W1-G), the "WOLREC 1" format of PLAN 2.6. Built in once W1-G is merged.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class RecordWriterTests
    {
        [Test]
        private static void LinesAreTabSeparatedWhateverTheTextHolds()
        {
            T.Equal("12\twiz\t1\ta b\tc", RecordWriter.Line(12, RecordWriter.Body("wiz", "1", "a\tb", "c")), "line");
            foreach (var nasty in new[] { "a\nb", "a\r\nb", "a\tb", "a\u2028b", "a\0b" })
                T.Check(!RecordWriter.Text(nasty).Any(c => char.IsControl(c) || c == '\u2028'), "control character kept");
            foreach (var empty in new[] { null, "", " ", "\n\t" })
                T.Equal("-", RecordWriter.Text(empty), "nothing");
            T.Equal(200, RecordWriter.Text(new string('x', 1000)).Length, "length cap");
        }

        // An axe in the air: its attack has no category yet, the axe has. Without it the comparison knew of no wizard whose
        // strike it was, and could not tell that it had been taken back (cast-back).
        [Test]
        private static void AThrownThingIsItsWizards()
        {
            T.Equal("w1", RecordWriter.WizardOwner("Player1", ""), "the attack's own");
            T.Equal("w3", RecordWriter.WizardOwner(null, "Player3"), "no attack");
            T.Equal("w1", RecordWriter.WizardOwner("", "Player1"), "the thing's");
            T.Equal("w0", RecordWriter.WizardOwner("Player0", "Player1"), "the attack's first");
            T.Equal(null, RecordWriter.WizardOwner("Enemy", ""), "an enemy's");
            T.Equal(null, RecordWriter.WizardOwner("", "Enemy"), "an enemy's thing");
        }

        // Also on a machine that writes decimals with a comma.
        [Test]
        private static void NumbersAreInvariant()
        {
            var old = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            try
            {
                T.Equal("1.50", RecordWriter.Num(1.5f), "decimal point");
                T.Equal("-1234567.00", RecordWriter.Num(-1234567f), "no group separators");
                T.Equal("0.00", RecordWriter.Num(-0.001f), "no negative zero");
                foreach (float f in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                    T.Equal("0.00", RecordWriter.Num(f), f.ToString());
                T.Equal("-5", RecordWriter.Int(-5), "int");
                var utc = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
                T.Equal("rec_host_slot0_20260102-030405.wolrec", RecordWriter.FileName("host", 0, utc, null), "file name");
                T.Equal("rec_guest_slot2_20260102-030405_dump0000002a.wolrec", RecordWriter.FileName("guest", 2, utc, 42), "dump name");
                T.Equal("hdr\t-\thost\t0\t1.1.0\t8\t-\talso\t2026-01-02T03:04:05Z", RecordWriter.Header("host", 0, "1.1.0", 8, "", utc), "header");
            }
            finally { Thread.CurrentThread.CurrentCulture = old; }
        }

        private static string[] Write(RecordRing ring)
        {
            var file = new StringWriter();
            ring.WriteTo(file, "hdr");
            return file.ToString().TrimEnd('\n').Split('\n');
        }

        [Test]
        private static void RingKeepsTheLastSecondsAndTheCurrentScene()
        {
            var ring = new RecordRing(1000, 100);
            ring.Add(0, 100, "scene", "scene-a");
            ring.Add(1, 101, "clk", "clk-a");
            ring.Add(2, 102, "scene", "scene-b");
            ring.Add(3, 103, "wiz", "old");
            ring.Add(5000, 5100, "wiz", "new");
            T.Equal(1, ring.Count, "old records dropped");
            T.Check(Write(ring).SequenceEqual(new[] { "WOLREC 1", "5100\thdr", "5100\tclk-a", "5100\tscene-b", "5100\tnew", "5100\tend\t-" }),
                    "file: " + string.Join(" | ", Write(ring)));
            ring.Clear();
            ring.Add(6000, 6100, "wiz", "after");
            T.Equal(4, Write(ring).Length, "nothing carried over a Clear");
        }

        // The key that saves it: the game goes on recording, and may even end the session, while the file is written.
        [Test]
        private static void ACopyIsWrittenElsewhereWhileTheGameGoesOn()
        {
            var ring = new RecordRing(1000, 100);
            ring.Add(0, 100, "scene", "scene-a");
            ring.Add(1, 101, "clk", "clk-a");
            ring.Add(5000, 5100, "wiz", "then");
            var copy = new RecordRing(ring);
            int gameThread = Thread.CurrentThread.ManagedThreadId, writer = 0, told = 0;
            string[]? file = null;
            using (var disk = new ManualResetEvent(false))
            {
                var saves = new BackgroundSave();
                saves.Start(() => { disk.WaitOne(); writer = Thread.CurrentThread.ManagedThreadId; file = Write(copy); },
                    error => { told = error == null ? Thread.CurrentThread.ManagedThreadId : -1; });
                saves.Poll();
                T.Check(told == 0 && !saves.Finish(0), "the game does not wait for the disk, and says nothing yet");
                ring.Add(5001, 5101, "wiz", "later");
                ring.Clear();
                disk.Set();
                T.Check(saves.Finish(10000), "written");
                T.Check(told == 0, "told only when the game asks");
                saves.Poll();
                T.Equal(gameThread, told, "told on the game's thread");
                T.Check(writer != 0 && writer != gameThread, "written on another thread");
                T.Check(file!.SequenceEqual(new[] { "WOLREC 1", "5100\thdr", "5100\tclk-a", "5100\tscene-a", "5100\tthen", "5100\tend\t-" }),
                    "as it was when the key was pressed: " + string.Join(" | ", file!));
            }
        }

        [Test]
        private static void ADiskThatRefusesIsToldAndTheNextFileIsWritten()
        {
            var saves = new BackgroundSave();
            var told = new System.Collections.Generic.List<string?>();
            saves.Start(() => throw new IOException("full"), told.Add);
            saves.Start(() => { }, told.Add);
            T.Check(saves.Finish(10000), "both done");
            saves.Poll();
            T.Equal("IOException, fine", string.Join(", ", told.Select(e => e ?? "fine")), "how they ended, in order");
            saves.Start(() => { }, told.Add); // its thread had ended
            T.Check(saves.Finish(10000), "once more");
            saves.Poll();
            saves.Poll();
            T.Equal(3, told.Count, "each told once");
        }

        [Test]
        private static void RingIsBoundedByCount()
        {
            var ring = new RecordRing(long.MaxValue / 2, 10);
            for (int i = 0; i < 1000; i++) ring.Add(i, i, "wiz", "r" + i);
            T.Equal(10, ring.Count, "entries");
            T.Equal("999\tr999", Write(ring).Reverse().Skip(1).First(), "newest kept");
        }

        // O719: the lines are built in one place that stays. As the recorder wrote them before, word for word.
        private static string TextBefore(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "-";
            var sb = new System.Text.StringBuilder(value!.Length);
            foreach (char c in value)
            {
                if (sb.Length == 200) break;
                sb.Append(char.IsControl(c) || c == '\u2028' || c == '\u2029' ? ' ' : c);
            }
            string text = sb.ToString().Trim();
            return text.Length == 0 ? "-" : text;
        }

        private static string LineBefore(long hostMs, string kind, string key, string[] fields)
        {
            var sb = new System.Text.StringBuilder(kind).Append('\t').Append(TextBefore(key));
            foreach (string field in fields) sb.Append('\t').Append(TextBefore(field));
            return hostMs.ToString(CultureInfo.InvariantCulture) + "\t" + sb + "\n";
        }

        [Test]
        private static void LinesAreToTheLetterAsBefore()
        {
            const string Letters = "aZ09.-_ ~|\t\n\r\0\u007f\u0085\u00a0\u00e9\u200b\u2028\u2029\u3000\ufeff";
            var random = new Random(719);
            string Any()
            {
                int length = random.Next(8) == 0 ? 195 + random.Next(12) : random.Next(12);
                bool plain = random.Next(2) == 0;
                return new string(Enumerable.Range(0, length).Select(_ => Letters[random.Next(plain ? 10 : Letters.Length)]).ToArray());
            }
            var before = new System.Text.StringBuilder();
            var now = new StringWriter();
            for (int i = 0; i < 20000; i++)
            {
                long at = random.Next(-5, 400000);
                string key = Any();
                string[] fields = Enumerable.Range(0, random.Next(6)).Select(_ => Any()).ToArray();
                string line = LineBefore(at, "wiz", key, fields);
                before.Append(line);
                RecordWriter.WriteTo(now, at, "wiz", key, fields);
                if (line != RecordWriter.Line(at, RecordWriter.Body("wiz", key, fields)) + "\n") T.Check(false, "the body of " + line);
            }
            T.Check(before.ToString() == now.ToString(), "20000 lines");
        }

        [Test]
        private static void ALineLeavesNoGarbageOfItsOwn()
        {
            string[] fields = { "Idle", "12.50", "-3.25" };
            long Made(Action write)
            {
                write();
                long from = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 1000; i++) write();
                return (GC.GetAllocatedBytesForCurrentThread() - from) / 1000;
            }
            long before = Made(() => TextWriter.Null.Write(LineBefore(123456, "wiz", "w1", fields))), now = Made(() => RecordWriter.WriteTo(TextWriter.Null, 123456, "wiz", "w1", fields));
            T.Check(now * 3 < before && now < 100, $"{now} bytes a line, before {before}");
        }
    }
}
