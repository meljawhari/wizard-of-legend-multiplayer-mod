using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WolMultiplayer.Diagnostics
{
    // The text format "WOLREC 1" (read by tools/SyncCompare). No Unity or BepInEx types: the
    // unit tests link this file.
    // A record is one line: <host clock ms> TAB <kind> TAB <key> { TAB <field> }
    internal static class RecordWriter
    {
        internal const string FirstLine = "WOLREC 1";
        /// <summary>The last record. Without it the recording was cut short.</summary>
        internal static readonly string End = Body("end", "-");
        private const int MaxText = 200;

        /// <summary>Everything of a record after its time.</summary>
        internal static string Body(string kind, string key, params string[] fields)
        {
            var sb = Empty();
            AddBody(sb, kind, key, fields);
            return sb.ToString();
        }

        /// <summary>The record as a line of a file, the same to the letter as Line(hostMs, Body(kind, key, fields)) and its end. The recorder writes hundreds a second: built in one
        /// place that stays, instead of in a text of its own for each part, for the body, for the line and for the line with its end.</summary>
        internal static void WriteTo(TextWriter file, long hostMs, string kind, string key, string[] fields)
        {
            var sb = Empty();
            sb.Append(Int(hostMs)).Append('\t');
            AddBody(sb, kind, key, fields);
            sb.Append('\n');
            if (_letters == null || _letters.Length < sb.Length) _letters = new char[Math.Max(1024, sb.Length * 2)];
            sb.CopyTo(0, _letters, 0, sb.Length);
            file.Write(_letters, 0, sb.Length);
        }

        [ThreadStatic] private static StringBuilder? _line;
        [ThreadStatic] private static char[]? _letters;

        private static StringBuilder Empty()
        {
            var sb = _line ?? (_line = new StringBuilder(1024));
            sb.Length = 0;
            return sb;
        }

        private static void AddBody(StringBuilder sb, string kind, string key, string[] fields)
        {
            sb.Append(kind).Append('\t').Append(Text(key));
            foreach (string field in fields) sb.Append('\t').Append(Text(field));
        }

        // Most texts can stay as they are.
        private static bool IsClean(string value)
        {
            if (value.Length > MaxText || value[0] == ' ' || value[value.Length - 1] == ' ') return false;
            foreach (char c in value)
                if (c < ' ' || c > '~') return false;
            return true;
        }

        internal static string Line(long hostMs, string body) => Int(hostMs) + "\t" + body;

        // "also" says that this recorder writes that kind (SpotLooks): without it the comparison cannot tell that nothing was left out.
        internal static string Header(string role, int slot, string modVersion, int protocol, string scenario, DateTime utc) =>
            Body("hdr", "-", role, Int(slot), modVersion, Int(protocol), scenario, "also",
                 utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));

        // The time in the name is UTC, so it does not tell where the player lives.
        internal static string FileName(string role, int slot, DateTime utc, uint? dumpId) =>
            "rec_" + role + "_slot" + Int(slot) + "_" + utc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
            + (dumpId.HasValue ? "_dump" + dumpId.Value.ToString("x8", CultureInfo.InvariantCulture) : "") + ".wolrec";

        /// <summary>The key of the wizard whose attack it is, by the category of the attack or else of the thrown thing
        /// that it is on. Null = no wizard's.</summary>
        internal static string? WizardOwner(string? ofAttack, string ofThrown)
        {
            const string Wizard = "Player";
            foreach (string category in new[] { ofAttack ?? "", ofThrown })
                if (category.StartsWith(Wizard, StringComparison.Ordinal)) return "w" + category.Substring(Wizard.Length);
            return null;
        }

        internal static string Int(long value) => value.ToString(CultureInfo.InvariantCulture);

        // Not a number and infinity would make the whole file unreadable for the comparer.
        internal static string Num(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) value = 0f;
            string text = value.ToString("F2", CultureInfo.InvariantCulture);
            return text == "-0.00" ? "0.00" : text;
        }

        /// <summary>One line without tabs or line breaks; "-" when there is nothing.</summary>
        internal static string Text(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "-";
            if (IsClean(value!)) return value!;
            var sb = new StringBuilder(value!.Length);
            foreach (char c in value)
            {
                if (sb.Length == MaxText) break;
                sb.Append(char.IsControl(c) || c == '\u2028' || c == '\u2029' ? ' ' : c);
            }
            string text = sb.ToString().Trim();
            return text.Length == 0 ? "-" : text;
        }
    }

    /// <summary>The records of the last seconds, oldest first.</summary>
    internal sealed class RecordRing
    {
        private struct Entry
        {
            public long LocalMs, HostMs;
            public string Kind, Body;
        }

        private readonly Queue<Entry> _entries;
        private readonly long _keepMs;
        private readonly int _maxEntries;
        private string? _scene, _clk; // the newest dropped one: still true when the kept part begins

        internal RecordRing(long keepMs, int maxEntries)
        {
            _keepMs = keepMs;
            _maxEntries = maxEntries;
            _entries = new Queue<Entry>();
        }

        /// <summary>What the other one holds now. The text of a record never changes, so another thread may write the copy.</summary>
        internal RecordRing(RecordRing other)
        {
            _keepMs = other._keepMs;
            _maxEntries = other._maxEntries;
            _entries = new Queue<Entry>(other._entries);
            _scene = other._scene;
            _clk = other._clk;
        }

        internal int Count => _entries.Count;

        // Age is measured on the local clock: the host clock estimate can jump.
        internal void Add(long localMs, long hostMs, string kind, string body)
        {
            _entries.Enqueue(new Entry { LocalMs = localMs, HostMs = hostMs, Kind = kind, Body = body });
            while (_entries.Count > _maxEntries || _entries.Peek().LocalMs < localMs - _keepMs)
            {
                var old = _entries.Dequeue();
                if (old.Kind == "scene") _scene = old.Body;
                else if (old.Kind == "clk") _clk = old.Body;
            }
        }

        internal void Clear()
        {
            _entries.Clear();
            _scene = _clk = null;
        }

        /// <summary>A complete recording file. Needs at least one record.</summary>
        internal void WriteTo(TextWriter file, string header)
        {
            long start = _entries.Peek().HostMs;
            file.Write(RecordWriter.FirstLine + "\n");
            file.Write(RecordWriter.Line(start, header) + "\n");
            if (_clk != null) file.Write(RecordWriter.Line(start, _clk) + "\n");
            if (_scene != null) file.Write(RecordWriter.Line(start, _scene) + "\n");
            long last = start;
            foreach (var e in _entries) file.Write(RecordWriter.Line(last = e.HostMs, e.Body) + "\n");
            file.Write(RecordWriter.Line(last, RecordWriter.End) + "\n");
        }
    }
}
