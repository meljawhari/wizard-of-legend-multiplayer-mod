using System;
using BepInEx.Configuration;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // For players with a mod manager. Steam starts a closed game for an invite, and without the manager's arguments it has no mod.
    // So "Online" has a line that opens a window (LobbyScreen), which copies those arguments and says where they go.
    // Nothing in Steam is changed by us. Who installed by hand needs none of it and sees no line.
    [ModFeature]
    internal static class SteamStart
    {
        internal const string Label = "Set Up Steam Invites";
        internal const string Steps = "Steam starts the game without the mod. To change that:\n"
            + "1. Choose Copy, then quit the game.\n"
            + "2. In Steam, right-click the game: Properties, General.\n"
            + "3. Click into the box Launch Options and press Ctrl+V.\n"
            + "From then on, start the game from Steam.";
        internal const string Copied = "Copied. Now quit the game.\n"
            + "In Steam, right-click the game: Properties, General.\n"
            + "Click into the box Launch Options and press Ctrl+V.\n"
            + "From then on, start the game from Steam.\n"
            + "Empty the box again when you remove the mod.";

        private static string _line = ""; // never into a log: it names a folder of this player
        private static bool _open, _copied;

        private static void Init(ConfigFile cfg)
        {
            _line = LaunchLine.From(Environment.GetCommandLineArgs());
            if (_line != "") Plugin.Log.LogInfo("[Steam] Started by a mod manager: the line for Steam's launch options is offered.");
            TitleScreenPatch.Extras.Add(new MenuEntry(() => Label, Open, () => _line != ""));
        }

        /// <summary>The player has asked for the window.</summary>
        internal static bool IsOpen => _open;
        internal static string Status => _copied ? Copied : Steps;
        internal static string CopyLabel => _copied ? "Copy Again" : "Copy";

        private static void Open()
        {
            _open = true;
            _copied = false;
        }

        internal static void Close() => _open = false;

        internal static void Copy()
        {
#if DEBUG
            if (Clipboard != null) Clipboard(_line);
            else
#endif
            GUIUtility.systemCopyBuffer = _line;
            _copied = true;
        }

        private static void OnSessionEnd()
        {
            _open = false;
            _copied = false;
        }

#if DEBUG
        /// <summary>A test never writes into the clipboard of the computer, which its user may need.</summary>
        internal static Action<string>? Clipboard;

        /// <summary>As if the game had been started like this.</summary>
        internal static void StartedWith(string[] arguments) => _line = LaunchLine.From(arguments);
#endif
    }
}
