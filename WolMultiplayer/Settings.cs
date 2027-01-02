using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx.Configuration;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    internal enum SettingOwner { Host, Personal }
    internal enum SettingKind { Bool, Int, Float, Choice, Secret, Text }
    internal enum SettingApply { Immediately, NextScene, NextSession }

    internal sealed class SettingDef
    {
        public byte Id;                       // stable wire id, unique, never reused
        public string Section = "", Key = ""; // BepInEx config section/key; existing keys keep their names
        public SettingOwner Owner;
        public SettingKind Kind;
        public SettingApply Apply;
        public float Min, Max, Step;          // Text and Secret: Max is the longest allowed text (0 = 64)
        public string[] Choices = new string[0];
        public object Default = "";           // Choice: the text of one of Choices
        public string Label = "", Help = "";  // Help is one plain line
        public bool Synced;                   // host settings only: sent to guests. Never true for a Secret.
        public Func<string?>? LockedReason;   // null, or returns null = editable now; else greyed out with this reason
    }

    /// <summary>
    /// Every option a player can change. The settings screen, the host-to-guest message and the
    /// README table are all built from this list, so a new option is one Register call.
    /// </summary>
    internal static class Settings
    {
        // Taken ids (never reuse one, guests and hosts exchange them):
        //   1 MaxPlayers   2 Password                3 UseUDP        4 HostIP
        //   5 OwnSnapThreshold   6 InputDelayEqualization   7 FeelRecorder   8 RejoinGraceSeconds
        //   9 SaveProblemKey   11 Name   12 OffscreenArrows   13 FriendHealth   14 ConnectionDisplay
        //   16 PingAndEmotes   20 GroupBalance   21 EnemyHealth   22 EnemyNumber   23 RoomsPerFloor   24 BossStuns   25 Loot   26 Gold   27 ClearView
        //   The next new one: 28. 10, 15, 18 and 19 were set aside once and are not used. 17 was TougherEnemies until 1.9.0 (now 21).
        private const string InSessionReason = "Can't be changed while hosting or connected.";
        private const int DefaultTextLength = 64;
        private const float FloatWireScale = 1000f;

        private sealed class Item
        {
            public SettingDef Def = null!;
            public ConfigEntryBase Entry = null!;
        }

        private static readonly Dictionary<byte, Item> _items = new Dictionary<byte, Item>();
        private static readonly List<SettingDef> _defs = new List<SettingDef>();
        private static Dictionary<byte, int> _hostValues = new Dictionary<byte, int>();
        private static ConfigFile? _config;

        /// <summary>Raised with the setting's id after its value changed, whatever changed it.</summary>
        internal static event Action<byte>? Changed;

        /// <summary>All settings, ordered by id.</summary>
        internal static IList<SettingDef> All { get { EnsureInit(); return _defs.AsReadOnly(); } }

        internal static void Register(SettingDef def)
        {
            EnsureInit();
            Add(def);
        }

        // Binding a key that Plugin.Awake already bound returns that same entry, so code that still
        // reads Plugin's fields and code that reads Settings always see one value.
        private static void EnsureInit()
        {
            if (_config != null) return;
            if (Plugin.MaxPlayers == null)
                throw new InvalidOperationException("Settings used before Plugin.Awake bound the config.");
            _config = Plugin.MaxPlayers.ConfigFile;

            Add(new SettingDef
            {
                Id = 1, Section = "Network", Key = "MaxPlayers", Owner = SettingOwner.Host, Kind = SettingKind.Int,
                Min = 2, Max = 4, Step = 1, Default = 4, Apply = SettingApply.NextSession, Synced = true,
                Label = "Max Players", Help = "How many wizards can play together, counting you.",
            });
            Add(new SettingDef
            {
                // 20 characters are at most 60 bytes on the wire, inside the 64 the join message allows.
                Id = 2, Section = "Network", Key = "Password", Owner = SettingOwner.Host, Kind = SettingKind.Secret,
                Max = 20, Default = "", Apply = SettingApply.NextSession,
                Label = "Password", Help = "Host and friends enter the same one here. Steam invites need none. " +
                                           "Don't reuse a private password.",
            });
            Add(new SettingDef
            {
                Id = 3, Section = "Network", Key = "UseUDP", Owner = SettingOwner.Personal, Kind = SettingKind.Bool,
                Default = true, Apply = SettingApply.NextSession,
                Label = "Fast Connection", Help = "Leave this on. If joining never works, everyone can try turning it off.",
            });
            Add(new SettingDef
            {
                // The longest name that a computer can have. With 40 a longer one from the file was cut without a word, and led nowhere.
                Id = 4, Section = "Network", Key = "HostIP", Owner = SettingOwner.Personal, Kind = SettingKind.Text,
                Max = 253, Default = "127.0.0.1", Apply = SettingApply.NextSession,
                Label = "Host Address", Help = "The address Join Game suggests. It remembers the last one you used.",
            });
            Add(new SettingDef
            {
                Id = 5, Section = "Fairness", Key = "OwnSnapThreshold", Owner = SettingOwner.Personal, Kind = SettingKind.Float,
                Min = 0.5f, Max = 5f, Step = 0.5f, Default = 1.5f,
                Label = "Movement Smoothing", Help = "For laggy games you join. Higher: your wizard jumps back less often, but further.",
            });
            Add(new SettingDef
            {
                Id = 6, Section = "Fairness", Key = "InputDelayEqualization", Owner = SettingOwner.Host, Kind = SettingKind.Bool,
                Default = false, Synced = true,
                Label = "Even Out Delay", Help = "Experimental: friends' movement updates at a steady, slightly slower pace.",
            });
            Add(new SettingDef
            {
                Id = 7, Section = "Diagnostics", Key = "FeelRecorder", Owner = SettingOwner.Personal, Kind = SettingKind.Bool,
                Default = false,
                Label = "Problem Recorder", Help = "Remembers the last 30 seconds so you can report something that felt wrong.",
            });
            Add(new SettingDef
            {
                Id = 8, Section = "Session", Key = "RejoinGraceSeconds", Owner = SettingOwner.Host, Kind = SettingKind.Int,
                Min = 0, Max = 300, Step = 15, Default = 60, Synced = true,
                Label = "Rejoin Time (seconds)", Help = "How long a friend who drops out can come back to the same wizard. 0 turns this off.",
            });
        }

        private static void Add(SettingDef def)
        {
            if (_items.ContainsKey(def.Id)) throw new ArgumentException($"Setting id {def.Id} is already taken.");
            if (def.Section == "AutoTest") throw new ArgumentException("Test options are never player settings.");
            bool isText = def.Kind == SettingKind.Text || def.Kind == SettingKind.Secret;
            if (def.Synced && (def.Owner != SettingOwner.Host || isText))
                throw new ArgumentException($"Setting {def.Key} cannot be synced.");
            if (def.Kind == SettingKind.Choice && Array.IndexOf(def.Choices, def.Default) < 0)
                throw new ArgumentException($"Setting {def.Key} needs its default among its choices.");
            foreach (var other in _defs)
                if (other.Section == def.Section && other.Key == def.Key)
                    throw new ArgumentException($"Setting {def.Section}/{def.Key} is already registered.");

            if (def.Apply == SettingApply.NextSession && def.LockedReason == null)
                def.LockedReason = () => NetManager.State == ConnectionState.Idle ? null : InSessionReason;

            var item = new Item { Def = def, Entry = Bind(_config!, def) };
            TakeOver(item);
            byte id = def.Id;
            Listen(item.Entry, (_, __) => Changed?.Invoke(id));
            _items.Add(id, item);
            int at = _defs.FindIndex(d => d.Id > id);
            _defs.Insert(at < 0 ? _defs.Count : at, def);
        }

        // What the file held from an older version or from a player's own hand, and the options do not have: put right there and said. A Movement Smoothing
        // of 8 from version 1.1.0, which had no limit, was shown as 5 while the wizard went by 8.
        private static void TakeOver(Item item)
        {
            object stored = item.Entry.BoxedValue;
            object right = Own(item);
            if (Equals(stored, right)) return;
            string was = item.Def.Kind == SettingKind.Secret ? "It" : string.Format(CultureInfo.InvariantCulture, "\"{0}\"", stored);
            string now = item.Def.Kind == SettingKind.Secret ? "a part of it" : string.Format(CultureInfo.InvariantCulture, "\"{0}\"", right);
            Plugin.Log.LogWarning($"[Settings] {item.Def.Label} ({item.Def.Section}/{item.Def.Key}): {was} is not possible, now {now}.");
            try { item.Entry.BoxedValue = right; }
            catch (Exception e) { Plugin.Log.LogError($"[Settings] {item.Def.Key} could not be saved: {e.GetType().Name}"); } // in effect all the same
        }

        private static ConfigEntryBase Bind(ConfigFile config, SettingDef def)
        {
            switch (def.Kind)
            {
                case SettingKind.Bool:
                    return config.Bind(def.Section, def.Key, (bool)def.Default, def.Help);
                case SettingKind.Int:
                    return config.Bind(def.Section, def.Key, Convert.ToInt32(def.Default),
                        new ConfigDescription(def.Help, new AcceptableValueRange<int>((int)def.Min, (int)def.Max)));
                case SettingKind.Float:
                    return config.Bind(def.Section, def.Key, Convert.ToSingle(def.Default),
                        new ConfigDescription(def.Help, new AcceptableValueRange<float>(def.Min, def.Max)));
                case SettingKind.Choice:
                    return config.Bind(def.Section, def.Key, (string)def.Default,
                        new ConfigDescription(def.Help, new AcceptableValueList<string>(def.Choices)));
                default:
                    return config.Bind(def.Section, def.Key, (string)def.Default, def.Help);
            }
        }

        private static void Listen(ConfigEntryBase entry, EventHandler handler)
        {
            if (entry is ConfigEntry<bool> b) b.SettingChanged += handler;
            else if (entry is ConfigEntry<int> i) i.SettingChanged += handler;
            else if (entry is ConfigEntry<float> f) f.SettingChanged += handler;
            else if (entry is ConfigEntry<string> s) s.SettingChanged += handler;
        }

        // ── This player's own values ─────────────────────────────────────────

        // Read every frame: without boxing, and there is no wrong value to clean.
        internal static bool GetBool(byte id) => Find(id).Entry is ConfigEntry<bool> entry
            ? entry.Value : throw new ArgumentException($"Setting {id} is not a {SettingKind.Bool}.");
        /// <summary>An Int's value, or the position of a Choice in its list.</summary>
        internal static int GetInt(byte id)
        {
            var item = Find(id);
            if (item.Def.Kind == SettingKind.Choice) return Array.IndexOf(item.Def.Choices, (string)Own(item));
            return (int)Own(id, SettingKind.Int);
        }
        internal static float GetFloat(byte id) => (float)Own(id, SettingKind.Float);
        /// <summary>The value as text. For a Secret this is the real text: never log or display it.</summary>
        internal static string GetString(byte id) => Convert.ToString(Own(Find(id)), CultureInfo.InvariantCulture) ?? "";

        private static Item Find(byte id)
        {
            EnsureInit();
            if (!_items.TryGetValue(id, out var item)) throw new ArgumentException($"Unknown setting id {id}.");
            return item;
        }

        private static object Own(byte id, SettingKind kind)
        {
            var item = Find(id);
            if (item.Def.Kind != kind) throw new ArgumentException($"Setting {item.Def.Key} is not a {kind}.");
            return Own(item);
        }

        // The config file can be edited by hand, so stored values are checked on the way out too.
        private static object Own(Item item) =>
            TryClean(item.Def, item.Entry.BoxedValue, out var value) ? value : item.Def.Default;

        internal static void Set(byte id, object value)
        {
            var item = Find(id);
            if (!TryClean(item.Def, value, out var clean))
            {
                Plugin.Log.LogWarning($"[Settings] {item.Def.Key}: value not usable, kept the old one.");
                return;
            }
            try { item.Entry.BoxedValue = clean; }
            catch (Exception e)
            {
                // The value is already in effect; only writing the file failed, which skips the change event.
                Plugin.Log.LogError($"[Settings] {item.Def.Key} could not be saved: {e.GetType().Name}");
                Changed?.Invoke(id);
            }
        }

        // Numbers are moved into range; anything that is not a value of the right kind is refused.
        private static bool TryClean(SettingDef def, object? value, out object clean)
        {
            clean = def.Default;
            if (value == null) return false;
            try
            {
                switch (def.Kind)
                {
                    case SettingKind.Bool:
                        clean = Convert.ToBoolean(value, CultureInfo.InvariantCulture);
                        return true;
                    case SettingKind.Int:
                    case SettingKind.Float:
                        double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                        if (double.IsNaN(number)) return false;
                        number = Math.Max(def.Min, Math.Min(def.Max, number));
                        if (def.Kind == SettingKind.Int) clean = (int)Math.Round(number);
                        else clean = (float)number;
                        return true;
                    case SettingKind.Choice:
                        int index = value is string text ? Array.IndexOf(def.Choices, text)
                                                         : Convert.ToInt32(value, CultureInfo.InvariantCulture);
                        if (index < 0 || index >= def.Choices.Length) return false;
                        clean = def.Choices[index];
                        return true;
                    default:
                        if (!(value is string raw)) return false;
                        int max = MaxLength(def);
                        var kept = new StringBuilder();
                        foreach (char c in raw)
                            if (!char.IsControl(c) && kept.Length < max) kept.Append(c);
                        clean = kept.ToString();
                        return true;
                }
            }
            catch (FormatException) { return false; }
            catch (InvalidCastException) { return false; }
            catch (OverflowException) { return false; }
        }

        internal static int MaxLength(SettingDef def) => def.Max > 0 ? (int)def.Max : DefaultTextLength;

        // ── Host values on a guest ───────────────────────────────────────────

        /// <summary>True while this player is joining or has joined someone else's game.</summary>
        internal static bool IsGuest => NetManager.State != ConnectionState.Idle && !NetManager.IsHost;

        /// <summary>
        /// The value in force for this session: on a guest a synced host setting is the host's value,
        /// otherwise this player's own. Bool is 0/1, Choice its position, Float in thousandths.
        /// </summary>
        internal static int Effective(byte id)
        {
            var item = Find(id);
            if (IsGuest && item.Def.Synced && _hostValues.TryGetValue(id, out int host)) return host;
            return ToWire(item);
        }

        /// <summary>False on a guest for a host setting whose value the host has not sent.</summary>
        internal static bool IsKnown(byte id) =>
            !IsGuest || Find(id).Def.Owner != SettingOwner.Host || _hostValues.ContainsKey(id);

        private static int ToWire(Item item)
        {
            switch (item.Def.Kind)
            {
                case SettingKind.Bool: return GetBool(item.Def.Id) ? 1 : 0;
                case SettingKind.Int:
                case SettingKind.Choice: return GetInt(item.Def.Id);
                case SettingKind.Float: return (int)Math.Round(GetFloat(item.Def.Id) * FloatWireScale);
                default: throw new ArgumentException($"Setting {item.Def.Key} is text.");
            }
        }

        private static bool WireValueInRange(SettingDef def, int value)
        {
            switch (def.Kind)
            {
                case SettingKind.Bool: return value == 0 || value == 1;
                case SettingKind.Int: return value >= def.Min && value <= def.Max;
                case SettingKind.Choice: return value >= 0 && value < def.Choices.Length;
                case SettingKind.Float:
                    return value >= Math.Round(def.Min * FloatWireScale) && value <= Math.Round(def.Max * FloatWireScale);
                default: return false;
            }
        }

        /// <summary>HostSettings payload: [u8 n]{[u8 settingId][i32 value]}, every synced host setting.</summary>
        internal static byte[] BuildHostValues()
        {
            EnsureInit();
            var synced = _defs.FindAll(d => d.Synced);
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)synced.Count);
                foreach (var def in synced)
                {
                    w.Write(def.Id);
                    w.Write(ToWire(_items[def.Id]));
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>
        /// Guest: replaces everything known about the host's settings with this payload. A malformed
        /// payload throws and changes nothing. An empty payload forgets the host (call it on session end).
        /// </summary>
        internal static void ApplyHostValues(byte[] hostSettingsPayload)
        {
            EnsureInit();
            var received = new Dictionary<byte, int>();
            if (hostSettingsPayload.Length > 0)
            {
                int count = hostSettingsPayload[0];
                if (hostSettingsPayload.Length != 1 + count * 5)
                    throw new InvalidDataException("HostSettings has the wrong length.");
                using (var r = new BinaryReader(new MemoryStream(hostSettingsPayload, 1, count * 5)))
                    for (int i = 0; i < count; i++)
                    {
                        byte id = r.ReadByte();
                        int value = r.ReadInt32();
                        if (_items.TryGetValue(id, out var item) && item.Def.Synced && WireValueInRange(item.Def, value))
                            received[id] = value;
                        else
                            Plugin.Log.LogWarning($"[Settings] host value for setting {id} ignored (unknown or out of range).");
                    }
            }

            var old = _hostValues;
            _hostValues = received;
            foreach (var def in _defs.ToArray())
            {
                bool had = old.TryGetValue(def.Id, out int before);
                bool has = received.TryGetValue(def.Id, out int after);
                if (had != has || before != after) Changed?.Invoke(def.Id);
            }
        }

        // ── README ───────────────────────────────────────────────────────────

        internal static string BuildReadmeTable()
        {
            EnsureInit();
            var sb = new StringBuilder();
            sb.Append("| Option | Default | Who sets it | What it does | Takes effect | Config file key |\n");
            sb.Append("|---|---|---|---|---|---|\n");
            foreach (var def in _defs)
            {
                string standard = def.Kind == SettingKind.Bool ? ((bool)def.Default ? "On" : "Off")
                    : Convert.ToString(def.Default, CultureInfo.InvariantCulture) ?? "";
                if (standard.Length == 0) standard = "None";
                string when = def.Apply == SettingApply.Immediately ? "At once"
                    : def.Apply == SettingApply.NextScene ? "In the next level" : "Next time you host or join";
                sb.Append("| ").Append(Cell(def.Label))
                  .Append(" | ").Append(Cell(standard))
                  .Append(" | ").Append(def.Owner == SettingOwner.Host ? "Host" : "Each player")
                  .Append(" | ").Append(Cell(def.Help))
                  .Append(" | ").Append(when)
                  .Append(" | `").Append(def.Section).Append('/').Append(def.Key).Append("` |\n");
            }
            return sb.ToString();
        }

        private static string Cell(string text) => text.Replace("|", "\\|");
    }
}
