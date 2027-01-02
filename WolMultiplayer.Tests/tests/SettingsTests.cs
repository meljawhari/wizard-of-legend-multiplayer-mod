// The settings registry (PLAN 2.4): ids, range checks, host values on a guest, README table.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SettingsTests
    {
        private static byte[] Payload(params (byte Id, int Value)[] values)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((byte)values.Length);
            foreach (var (id, value) in values) { w.Write(id); w.Write(value); }
            return ms.ToArray();
        }

        private static bool Refused(SettingDef def)
        {
            try { Settings.Register(def); return false; }
            catch (ArgumentException) { return true; }
        }

        private static readonly System.Reflection.BindingFlags Hidden =
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;

        private static System.Reflection.FieldInfo Held(string name) =>
            typeof(Settings).GetField(name, Hidden) ?? throw new MissingFieldException("Settings", name);

        // As when the game starts: nothing of the settings that a test before this one, in the same process, bound to its own config
        // (a Session does: then "existing config value kept" read that one's address, 30 Dec, version 916). Afterwards all is as it was.
        private static void AtTheStartOfTheGame(Action test)
        {
            var items = (System.Collections.IDictionary)Held("_items").GetValue(null)!;
            var defs = (System.Collections.IList)Held("_defs").GetValue(null)!;
            var keptItems = new List<System.Collections.DictionaryEntry>();
            foreach (System.Collections.DictionaryEntry e in items) keptItems.Add(e);
            var keptDefs = defs.Cast<object>().ToList();
            var fields = new[] { Held("_config"), Held("_hostValues"), Held("Changed") };
            var kept = fields.Select(f => f.GetValue(null)).ToArray();
            var players = Plugin.MaxPlayers;
            items.Clear(); defs.Clear();
            fields[0].SetValue(null, null); fields[1].SetValue(null, new Dictionary<byte, int>()); fields[2].SetValue(null, null);
            try { test(); }
            finally
            {
                items.Clear(); defs.Clear();
                foreach (var e in keptItems) items.Add(e.Key, e.Value);
                foreach (var d in keptDefs) defs.Add(d);
                for (int i = 0; i < fields.Length; i++) fields[i].SetValue(null, kept[i]);
                Plugin.MaxPlayers = players;
            }
        }

        // Settings is static, so everything is one test that runs in this order.
        [Test]
        private static void Registry()
        {
            AtTheStartOfTheGame(FromTheRegistryOn);
            // the same after a test with a session in this process, and that one's settings are back afterwards
            Session.Clear();
            var before = Settings.All.Select(d => d.Id).ToList();
            var config = Held("_config").GetValue(null);
            AtTheStartOfTheGame(FromTheRegistryOn);
            T.Check(Settings.All.Select(d => d.Id).SequenceEqual(before) && ReferenceEquals(Held("_config").GetValue(null), config), "a session's settings are as before");
        }

        private static void FromTheRegistryOn()
        {
            var cfg = new ConfigFile();
            Plugin.MaxPlayers = cfg.Bind("Network", "MaxPlayers", 4, new ConfigDescription("x", new AcceptableValueRange<int>(2, 4)));
            var ip = cfg.Bind("Network", "HostIP", "127.0.0.1", "x");
            var snap = cfg.Bind("Fairness", "OwnSnapThreshold", 1.5f, "x"); // unranged, as Plugin.cs binds it
            ip.Value = "10.0.0.7";
            snap.Value = 99f;

            T.Check(Settings.All.Select(d => (int)d.Id).SequenceEqual(new[] { 1, 2, 3, 4, 5, 6, 7, 8 }), "built-in ids 1-8 in order");
            T.Equal("10.0.0.7", Settings.GetString(4), "existing config value kept");
            T.Equal(5f, Settings.GetFloat(5), "out of range config value reads as the limit");
            T.Check(snap.Value == 5f && Plugin.Log.Drain().Any(l => l.StartsWith("warn") && l.Contains("99") && l.Contains("\"5\"")), "and is put right with a word");
            snap.Value = float.NaN;
            T.Equal(1.5f, Settings.GetFloat(5), "NaN in the config reads as the default");

            T.Equal("1: 2-4 by 1 / 2: 0-20 by 0 / 3: 0-0 by 0 / 4: 0-253 by 0 / 5: 0.5-5 by 0.5 / 6: 0-0 by 0 / 7: 0-0 by 0 / 8: 0-300 by 15",
                string.Join(" / ", Settings.All.Select(d => FormattableString.Invariant($"{d.Id}: {d.Min}-{d.Max} by {d.Step}"))), "ranges and steps");

            var changed = new List<byte>();
            Settings.Changed += changed.Add;
            Settings.Set(1, 99); T.Check(Settings.GetInt(1) == 4 && changed.Count == 0, "too high -> max, unchanged = no event");
            Settings.Set(1, -5); T.Check(Settings.GetInt(1) == 2 && Plugin.MaxPlayers.Value == 2, "too low -> min, Plugin's entry follows");
            T.Check(changed.SequenceEqual(new byte[] { 1 }), "one Changed per change");
            Settings.Set(1, "abc"); Settings.Set(1, null!); Settings.Set(1, float.NaN);
            T.Equal(2, Settings.GetInt(1), "unusable values refused");
            Settings.Set(5, 0.1f); T.Equal(0.5f, Settings.GetFloat(5), "float low");
            Settings.Set(5, double.PositiveInfinity); T.Equal(5f, Settings.GetFloat(5), "float infinity");
            Settings.Set(3, "false"); T.Check(!Settings.GetBool(3), "bool from text");
            Settings.Set(4, "1.2.3.4\r\n\0" + new string('9', 300));
            T.Check(ip.Value.Length == 253 && !ip.Value.Any(char.IsControl), "text cleaned and capped");
            changed.Clear();
            ip.Value = "5.6.7.8";
            T.Check(changed.SequenceEqual(new byte[] { 4 }) && Settings.GetString(4) == "5.6.7.8", "outside write seen");

            Settings.Set(2, "hunter2");
            T.Check(!System.Text.Encoding.UTF8.GetString(Settings.BuildHostValues()).Contains("hunter2"), "password not in host values");
            T.Check(!Settings.All.Any(d => d.Synced && (d.Kind == SettingKind.Secret || d.Owner != SettingOwner.Host)), "only host non-secrets synced");
            T.Check(Settings.All.All(d => d.Help.Length > 0 && d.Help.Length <= 100 && d.Help.All(c => c >= 32 && c < 128)), "help is one plain line");

            // Guest: host values win, wrong ones are skipped, malformed ones throw and change nothing.
            Settings.ApplyHostValues(Payload((1, 3)));
            T.Equal(2, Settings.Effective(1), "not a guest: own value");
            Session.SetState(ConnectionState.Connected);
            T.Check(Settings.Effective(1) == 3 && Settings.GetInt(1) == 2, "guest: host value, own value untouched");
            foreach (int wrong in new[] { -1, 0, 1, 5, int.MinValue, int.MaxValue })
            {
                Settings.ApplyHostValues(Payload((1, wrong)));
                T.Equal(2, Settings.Effective(1), "Max Players " + wrong + " from the host ignored");
            }
            Settings.ApplyHostValues(Payload((1, 9), (6, 2), (2, 1), (3, 0), (200, 1), (8, 30)));
            T.Check(Settings.Effective(1) == 2 && Settings.Effective(6) == 0 && Settings.Effective(3) == 0 && Settings.Effective(8) == 30,
                    "bad, secret, personal and unknown ids skipped");
            T.Throws<InvalidDataException>(() => Settings.ApplyHostValues(new byte[] { 1, 1, 0 }), "short entry");
            T.Throws<InvalidDataException>(() => Settings.ApplyHostValues(new byte[] { 0, 0 }), "trailing byte");
            var full = Settings.BuildHostValues();
            for (int len = 1; len < full.Length; len++)
            {
                var cut = Hostile.Cut(full, len);
                T.Throws<InvalidDataException>(() => Settings.ApplyHostValues(cut), $"cut to {len}/{full.Length}");
            }
            T.Equal(30, Settings.Effective(8), "state kept after malformed payloads");

            var bad = new Hostile();
            foreach (var (data, what) in Hostile.Random(501, 2000, 60).Concat(Hostile.Mutated(502, 2000, full)))
            {
                bad.Run(() => Settings.ApplyHostValues(data), what);
                foreach (var d in Settings.All.Where(d => d.Synced))
                {
                    int v = Settings.Effective(d.Id);
                    bool ok = d.Kind == SettingKind.Bool ? v == 0 || v == 1 : v >= d.Min && v <= d.Max;
                    if (!ok) T.Check(false, $"{what}: setting {d.Id} took {v}");
                }
                Plugin.Log.Drain();
            }
            T.Check(!bad.Any, "HostSettings noise: " + bad);

            Settings.ApplyHostValues(full);
            T.Equal(2, Settings.Effective(1), "own values round trip");
            Settings.ApplyHostValues(new byte[0]);
            T.Equal(60, Settings.Effective(8), "empty payload forgets the host");
            T.Check(Settings.All.First(d => d.Id == 1).LockedReason!() != null, "locked in a session");
            Session.SetState(ConnectionState.Idle);
            T.Check(Settings.All.First(d => d.Id == 1).LockedReason!() == null, "free when idle");

            // A later package's entry, including a Choice.
            var def = new SettingDef
            {
                Id = 19, Section = "Test", Key = "Pick", Kind = SettingKind.Choice, Owner = SettingOwner.Host, Synced = true,
                Choices = new[] { "Low", "Mid|", "High" }, Default = "Low", Label = "Pick", Help = "h",
            };
            Settings.Register(def);
            Settings.Set(19, 2);
            T.Check(Settings.GetInt(19) == 2 && Settings.GetString(19) == "High", "choice by position");
            Settings.Set(19, "Nope"); Settings.Set(19, 3); Settings.Set(19, -1);
            T.Equal("High", Settings.GetString(19), "unknown choice refused");
            T.Check(Refused(def), "id reuse refused");
            T.Check(Refused(new SettingDef { Id = 18, Section = "T", Key = "S", Owner = SettingOwner.Host, Kind = SettingKind.Secret, Synced = true }), "synced secret refused");
            T.Check(Refused(new SettingDef { Id = 18, Section = "AutoTest", Key = "S", Kind = SettingKind.Text }), "test option refused");

            string table = Settings.BuildReadmeTable();
            T.Check(Settings.All.All(d => table.Contains("`" + d.Section + "/" + d.Key + "`")), "README table lists every option");
            T.Check(table.TrimEnd().Split('\n').All(l => l.Replace("\\|", "").Count(c => c == '|') == 7), "README rows well formed");
            T.Check(!table.Contains("hunter2"), "README table shows defaults only");
            T.Check(table.Contains("| Max Players | 4 | Host | How many wizards can play together, counting you. | Next time you host or join | `Network/MaxPlayers` |"), "a number");
            T.Check(table.Contains("| Password | None | Host |") && table.Contains("| Fast Connection | On | Each player |"), "text and on");
            T.Check(table.Contains("| Problem Recorder | Off | Each player | Remembers the last 30 seconds so you can report something that felt wrong. | At once |"), "off, at once");
            LaterEntries();
        }

        private static void LaterEntries()
        {
            string? reason = "not now";
            var speed = new SettingDef
            {
                Id = 17, Section = "Test", Key = "Speed", Kind = SettingKind.Float, Owner = SettingOwner.Host, Synced = true, Min = 0.5f, Max = 2f, Default = 1f,
                Label = "Speed", Help = "h", Apply = SettingApply.NextScene, LockedReason = () => reason,
            };
            var name = new SettingDef { Id = 18, Section = "Test", Key = "Name", Kind = SettingKind.Text, Owner = SettingOwner.Personal, Label = "Name", Help = "h", Apply = SettingApply.NextSession, LockedReason = () => reason };
            Settings.Register(name);
            Settings.Register(speed);
            T.Check(Settings.All.Select(d => (int)d.Id).SequenceEqual(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 17, 18, 19 }), "in order of their ids, whenever they came");
            T.Check(Refused(new SettingDef { Id = 16, Section = "Test", Key = "Speed", Kind = SettingKind.Bool, Default = false }), "the same key twice");
            T.Check(Refused(new SettingDef { Id = 16, Section = "Test", Key = "P", Kind = SettingKind.Bool, Default = false, Owner = SettingOwner.Personal, Synced = true }), "a synced option of each player");
            T.Check(Refused(new SettingDef { Id = 16, Section = "Test", Key = "C", Kind = SettingKind.Choice, Choices = new[] { "a" }, Default = "b" }), "a default that is no choice");
            Settings.Register(new SettingDef { Id = 16, Section = "Test2", Key = "Speed", Kind = SettingKind.Bool, Default = false });
            T.Equal("not now", name.LockedReason!(), "its own reason stays");
            T.Check(Settings.BuildReadmeTable().Contains("| Speed | 1 | Host | h | In the next level |"), "in the next level");

            Settings.Set(18, new string('a', 100));
            T.Equal(64, Settings.GetString(18).Length, "text without a limit of its own");
            T.Throws<ArgumentException>(() => Settings.Effective(18), "text has no number");
            T.Throws<ArgumentException>(() => Settings.GetBool(1), "no yes or no");
            T.Throws<ArgumentException>(() => Settings.GetInt(17), "no whole number");
            T.Throws<ArgumentException>(() => Settings.GetFloat(15), "no such setting");
            Settings.Set(17, 1.25f);
            T.Equal(1250, Settings.Effective(17), "thousandths");
            T.Equal(2, Settings.Effective(19), "position of a choice");
            Settings.Set(6, true);
            T.Equal(1, Settings.Effective(6), "yes");
            Settings.Set(6, false);

            // The limits of what a host may say.
            T.Check(Settings.IsKnown(2) && !Settings.IsGuest, "not a guest: everything is known");
            Session.SetState(ConnectionState.Connected);
            Settings.ApplyHostValues(new byte[0]);
            var changed = new List<byte>();
            Action<byte> note = changed.Add;
            Settings.Changed += note;
            foreach (var (id, value, taken) in new[]
            {
                (1, 2, true), (1, 4, true), (1, 1, false), (1, 5, false), (8, 0, true), (8, 300, true), (8, 301, false), (8, -1, false),
                (6, 0, true), (6, 1, true), (6, 2, false), (6, -1, false), (19, 0, true), (19, 2, true), (19, 3, false), (19, -1, false),
                (17, 500, true), (17, 2000, true), (17, 499, false), (17, 2001, false),
            })
            {
                Settings.ApplyHostValues(new byte[0]);
                changed.Clear();
                Settings.ApplyHostValues(Payload(((byte)id, value)));
                T.Equal(taken, Settings.IsKnown((byte)id), $"{value} for setting {id}");
                T.Equal(taken ? 1 : 0, changed.Count, $"news of {value} for setting {id}");
                if (taken) T.Equal(value, Settings.Effective((byte)id), $"setting {id}");
                Settings.ApplyHostValues(Payload(((byte)id, value)));
                T.Equal(taken ? 1 : 0, changed.Count, "the same again is no news");
            }
            T.Check(Settings.IsKnown(3) && !Settings.IsKnown(2), "own options are known, the host's password is not");
            Settings.ApplyHostValues(Payload((1, 3)));
            changed.Clear();
            Settings.ApplyHostValues(Payload((1, 2)));
            T.Check(changed.SequenceEqual(new byte[] { 1 }), "another value is news");
            Settings.Changed -= note;
            Settings.ApplyHostValues(new byte[0]);
            Session.SetState(ConnectionState.Idle);
            Plugin.Log.Drain();
        }

        // A file as version 1.1.0 wrote it (its Plugin.cs, tag v1.1.0, bound these five and no others), every value changed.
        private const string FileOf110 =
@"## Settings file was created by plugin Wol Multiplayer v1.1.0
## Plugin GUID: dev.wol.multiplayer

[Fairness]

## Max prediction error (units) before the own wizard is snapped.
# Setting type: Single
# Default value: 1.5
OwnSnapThreshold = {0}

## EXPERIMENTAL
# Setting type: Boolean
# Default value: false
InputDelayEqualization = true

[Network]

## Host IP address to connect to when joining an online game.
# Setting type: String
# Default value: 127.0.0.1
HostIP = {1}

# Setting type: Boolean
# Default value: true
UseUDP = false

# Setting type: Int32
# Default value: 4
# Acceptable value range: From 2 to 4
MaxPlayers = 3
";

        // Settings is static: Registry has it first, so this looks at the same steps with settings of its own ids.
        [Test]
        private static void AFileOf110IsReadInFull()
        {
            string longName = new string('a', 60) + ".example.net";
            foreach (var (snap, host, snapNow) in new[] { ("2.5", "10.1.2.3", 2.5f), ("0.5", "myhost.example.net", 0.5f), ("8", longName, 5f), ("0.1", "127.0.0.2", 0.5f), ("NaN", "127.0.0.2", 1.5f) })
            {
                var cfg = new ConfigFile(string.Format(FileOf110, snap, host));
                Fresh(cfg);
                try
                {
                    Plugin.Log.Drain();
                    T.Equal(host, Settings.GetString(4), "the host's address");
                    T.Equal(host, JoinTarget.ReadAddress(host, 7890, out _), "and it can be dialled");
                    T.Check(!Settings.GetBool(3), "the slower connection");
                    T.Equal(3, Settings.GetInt(1), "the number of players");
                    T.Check(Settings.GetBool(6), "the even delay");
                    T.Equal(snapNow, Settings.GetFloat(5), "smoothing " + snap);
                    T.Equal(snapNow, cfg.Bind("Fairness", "OwnSnapThreshold", 1.5f, "x").Value, "the wizard goes by what the options show");
                    string[] said = Plugin.Log.Drain().Where(l => l.StartsWith("warn")).ToArray();
                    bool kept = snap == "2.5" || snap == "0.5";
                    T.Check(kept ? said.Length == 0 : said.Length == 1 && said[0].Contains("Movement Smoothing") && said[0].Contains("\"" + snap + "\""),
                        $"smoothing {snap}: said {string.Join(" / ", said)}");
                    T.Equal("", string.Join(" ", cfg.Unread.ToArray()), "every line of the file still means something");
                }
                finally { Fresh(null); }
            }
        }

        // The real mod reads its settings once in its life.
        private static void Fresh(ConfigFile? cfg)
        {
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            object Field(string name) => typeof(Settings).GetField(name, own)!.GetValue(null)!;
            if (cfg != null)
            {
                _before = (Field("_config"), Plugin.MaxPlayers, new List<SettingDef>((List<SettingDef>)Field("_defs")), new System.Collections.DictionaryEntry[((System.Collections.IDictionary)Field("_items")).Count]);
                ((System.Collections.IDictionary)Field("_items")).CopyTo(_before.Items, 0);
            }
            var defs = (List<SettingDef>)Field("_defs");
            var items = (System.Collections.IDictionary)Field("_items");
            defs.Clear();
            items.Clear();
            typeof(Settings).GetField("_config", own)!.SetValue(null, cfg == null ? _before.Config : null);
            if (cfg != null)
            {
                // As Plugin.Awake does it, before the options are there.
                cfg.Bind("Network", "HostIP", "127.0.0.1", "x");
                cfg.Bind("Network", "UseUDP", true, "x");
                cfg.Bind("Fairness", "OwnSnapThreshold", 1.5f, "x");
                cfg.Bind("Fairness", "InputDelayEqualization", false, "x");
                Plugin.MaxPlayers = cfg.Bind("Network", "MaxPlayers", 4, new ConfigDescription("x", new AcceptableValueRange<int>(2, 4)));
                return;
            }
            Plugin.MaxPlayers = _before.Players;
            defs.AddRange(_before.Defs);
            foreach (var pair in _before.Items) items.Add(pair.Key, pair.Value);
        }

        private static (object Config, ConfigEntry<int> Players, List<SettingDef> Defs, System.Collections.DictionaryEntry[] Items) _before;

        // Every option that the mod registers, read from its source: most of them sit beside code that needs the game.
        // An id goes over the wire and a key stands in the players' files: neither may change its meaning. New options are
        // added here; a line is never reused for another one.
        private static readonly string[] Known =
        {
            "1 Network/MaxPlayers", "2 Network/Password", "3 Network/UseUDP", "4 Network/HostIP", "5 Fairness/OwnSnapThreshold",
            "6 Fairness/InputDelayEqualization", "7 Diagnostics/FeelRecorder", "8 Session/RejoinGraceSeconds",
            "9 Diagnostics/SaveProblemKey", "11 Players/Name", "12 Players/OffscreenArrows", "13 Players/FriendHealth",
            "14 Network/ConnectionDisplay", "16 Social/PingAndEmotes", 
            // 17 was Session/TougherEnemies until 1.9.0.
            "20 Balance/GroupBalance", "21 Balance/EnemyHealth", "22 Balance/EnemyNumber", "23 Balance/RoomsPerFloor",
            "24 Balance/BossStuns", "25 Balance/Loot", "26 Balance/Gold", "27 Players/ClearView",
        };

        [Test]
        private static void IdsAndKeysNeverChange()
        {
            string? folder = AppContext.BaseDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "WolMultiplayer", "Settings.cs"))) folder = Path.GetDirectoryName(folder);
            if (folder == null) throw new SkipException("the source is not here");
            var found = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(folder, "WolMultiplayer"), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)) continue;
                if (file.Contains(Path.DirectorySeparatorChar + "AutoTest" + Path.DirectorySeparatorChar)) continue;
                string code = File.ReadAllText(file);
                foreach (Match def in Regex.Matches(code, @"new SettingDef\b\s*(\(\))?\s*\{(?<body>.*?)\bKey\s*=\s*""(?<key>\w+)""", RegexOptions.Singleline))
                {
                    string id = Regex.Match(def.Groups["body"].Value, @"\bId\s*=\s*(\w+)").Groups[1].Value;
                    string section = Regex.Match(def.Groups["body"].Value, @"\bSection\s*=\s*""(\w+)""").Groups[1].Value;
                    var constant = Regex.Match(code, $@"const byte [^;]*\b{id}\s*=\s*(\d+)");
                    found.Add($"{(constant.Success ? constant.Groups[1].Value : id)} {section}/{def.Groups["key"].Value}");
                }
                T.Equal(Regex.Matches(code, @"new SettingDef\b").Count, Regex.Matches(code, @"new SettingDef\b\s*(\(\))?\s*\{.*?\bKey\s*=\s*""\w+""", RegexOptions.Singleline).Count, "all options could be read in " + Path.GetFileName(file));
            }
            foreach (string gone in Known.Except(found)) T.Check(false, "gone or changed: " + gone);
            foreach (string added in found.Except(Known)) T.Check(false, "new: " + added);
            T.Equal(found.Count, found.Select(f => f.Split(' ')[0]).Distinct().Count(), "every id once");
            T.Equal(found.Count, found.Select(f => f.Split(' ')[1]).Distinct().Count(), "every key once");
        }
    }
}
