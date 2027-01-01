using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What the players are called: the name they chose, else their Steam name, else the game's own
    // "Player N". The own name travels in PlayerConfig; a received one is cleaned on arrival.
    [ModFeature]
    internal static class PlayerNames
    {
        internal const int MaxChars = 32; // what PlayerConfig accepts
        private const byte NameSetting = 11;

        private static readonly Regex Tags = new Regex("<[^<>]*>");
        private static string? _steamName;

        private static void Init(ConfigFile cfg) => Settings.Register(new SettingDef
        {
            Id = NameSetting, Section = "Players", Key = "Name", Owner = SettingOwner.Personal, Kind = SettingKind.Text,
            Max = MaxChars, Default = "",
            Label = "Your Name", Help = "The name your friends see. Leave it empty to use your Steam name.",
        });

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(LevelSummary), "SetValues"),
                postfix: new HarmonyMethod(typeof(PlayerNames), nameof(NameSummaryColumns)));

        /// <summary>Makes a name safe to draw: no markup, no control or invisible characters, at most 32.</summary>
        internal static string Clean(string? name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var kept = new StringBuilder(MaxChars);
            bool space = false;
            foreach (char c in Tags.Replace(name!, ""))
            {
                if (char.IsWhiteSpace(c)) { space = kept.Length > 0; continue; }
                if (c == '<' || c == '>' || !IsPrintable(c)) continue;
                if (kept.Length + (space ? 2 : 1) > MaxChars) break;
                if (space) kept.Append(' ');
                kept.Append(c);
                space = false;
            }
            return kept.ToString();
        }

        // Surrogates are refused too: the pixel font has no glyphs beyond the basic plane.
        private static bool IsPrintable(char c)
        {
            switch (char.GetUnicodeCategory(c))
            {
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.Surrogate:
                case UnicodeCategory.PrivateUse:
                case UnicodeCategory.OtherNotAssigned:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>The name this player sends to the others; empty if there is none.</summary>
        internal static string Own()
        {
            string chosen = Clean(Settings.GetString(NameSetting));
            return chosen.Length > 0 ? chosen : SteamName();
        }

        /// <summary>The name to show for the wizard in a slot.</summary>
        internal static string Of(int slot)
        {
            string name = slot == SessionLoadout.OwnSlot ? Own() : PlayerConfigSync.NameOf(slot);
            return name.Length > 0 ? name : Numbered(slot);
        }

        // The game ships "Player 1" and "Player 2" only, so the number is swapped into the first.
        private static string Numbered(int slot)
        {
            string first = TextManager.GetUIText("playerName-0");
            for (int i = first.Length - 1; i >= 0; i--)
                if (char.IsDigit(first[i]))
                    return first.Substring(0, i) + (slot + 1) + first.Substring(i + 1);
            return "P" + (slot + 1);
        }

        // Asks the Steam client on this computer, and only once the game has started Steam itself.
        // Reading SteamManager's fields, not its properties, never creates or initialises anything.
        private static string SteamName()
        {
            if (_steamName != null) return _steamName;
#if DEBUG
            // Test runs take screenshots, which must not carry anyone's name.
            if (AutoTest.SaveSandbox.Installed) return _steamName = "";
#endif
            try
            {
                var manager = AccessTools.TypeByName("SteamManager");
                var instance = AccessTools.Field(manager, "s_instance").GetValue(null) as UnityEngine.Object;
                if (instance == null || !(bool)AccessTools.Field(manager, "m_bInitialized").GetValue(instance))
                    return ""; // not yet; ask again next time
                var friends = AccessTools.TypeByName("Steamworks.SteamFriends");
                return _steamName = Clean(AccessTools.Method(friends, "GetPersonaName").Invoke(null, null) as string);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Names] Steam name not available: {e.GetType().Name}");
                return _steamName = "";
            }
        }

        // The level summary titles its two columns "Player 1" and "Player 2".
        private static void NameSummaryColumns(LevelSummary __instance)
        {
            var players = GameController.playerScripts;
            if (!NetManager.IsConnected || players == null) return;
            var columns = (Array)Traverse.Create(__instance).Field("playerStatRefs").GetValue();
            for (int slot = 0; slot < columns.Length && slot < players.Length; slot++)
            {
                if (players[slot] == null) continue;
                var title = (Text)Traverse.Create(columns.GetValue(slot)).Field("buildName").GetValue();
                title.horizontalOverflow = HorizontalWrapMode.Overflow; // a long name must not wrap out of sight
                title.text = Of(slot);
            }
        }
    }
}
