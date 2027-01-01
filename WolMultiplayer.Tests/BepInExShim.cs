// Stand-ins for what Settings.cs takes from BepInEx. The config is kept in
// memory and behaves like BepInEx where Settings relies on it: a key binds once, numbers are
// clamped to their range, SettingChanged fires only on a change.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BepInEx.Configuration
{
    public abstract class AcceptableValueBase
    {
        public abstract object Clamp(object value);
    }

    public sealed class AcceptableValueRange<T> : AcceptableValueBase where T : IComparable
    {
        private readonly T _min, _max;
        public AcceptableValueRange(T min, T max) { _min = min; _max = max; }
        public override object Clamp(object value) =>
            _min.CompareTo(value) > 0 ? _min : _max.CompareTo(value) < 0 ? _max : value;
    }

    public sealed class AcceptableValueList<T> : AcceptableValueBase
    {
        private readonly T[] _values;
        public AcceptableValueList(params T[] values) { _values = values; }
        public override object Clamp(object value) => Array.IndexOf(_values, (T)value) >= 0 ? value : _values[0]!;
    }

    public sealed class ConfigDescription
    {
        public readonly AcceptableValueBase? Range;
        public ConfigDescription(string description, AcceptableValueBase? range = null) { Range = range; }
    }

    public abstract class ConfigEntryBase
    {
        public abstract object BoxedValue { get; set; }
    }

    public sealed class ConfigEntry<T> : ConfigEntryBase
    {
        private T _value;
        private readonly AcceptableValueBase? _range;
        public ConfigFile ConfigFile { get; }
        public event EventHandler? SettingChanged;

        internal ConfigEntry(ConfigFile file, T value, AcceptableValueBase? range)
        {
            ConfigFile = file;
            _value = value;
            _range = range;
        }

        public T Value
        {
            get => _value;
            set
            {
                T next = _range == null ? value : (T)_range.Clamp(value!);
                if (Equals(next, _value)) return;
                _value = next;
                SettingChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public override object BoxedValue { get => _value!; set => Value = (T)value; }
    }

    public sealed class ConfigFile
    {
        private readonly Dictionary<string, ConfigEntryBase> _entries = new Dictionary<string, ConfigEntryBase>();
        private readonly Dictionary<string, string> _file = new Dictionary<string, string>();

        public ConfigFile() { }

        /// <summary>The text of a file as BepInEx 5 writes it: a value counts from the moment its key is bound.</summary>
        public ConfigFile(string text)
        {
            string section = "";
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("#")) continue;
                if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2); continue; }
                int cut = line.IndexOf('=');
                if (cut > 0) _file[section + "/" + line.Substring(0, cut).Trim()] = line.Substring(cut + 1).Trim();
            }
        }

        /// <summary>What the file has and nobody has bound.</summary>
        public IEnumerable<string> Unread => _file.Keys.Where(k => !_entries.ContainsKey(k));

        public ConfigEntry<T> Bind<T>(string section, string key, T standard, string description) =>
            Bind(section, key, standard, new ConfigDescription(description));

        public ConfigEntry<T> Bind<T>(string section, string key, T standard, ConfigDescription description)
        {
            string id = section + "/" + key;
            if (!_entries.TryGetValue(id, out var entry))
            {
                var made = new ConfigEntry<T>(this, standard, description.Range);
                _entries[id] = entry = made;
                if (_file.TryGetValue(id, out string? text)) made.Value = (T)Convert.ChangeType(text, typeof(T), CultureInfo.InvariantCulture);
            }
            return (ConfigEntry<T>)entry;
        }
    }
}
