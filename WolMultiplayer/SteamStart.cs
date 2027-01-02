using System;
using BepInEx.Configuration;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // For players with a mod manager. Steam starts a closed game for an invite, and without the manager's arguments it has no mod.
    // So "Online" has a line that opens a window (LobbyScreen), which copies those arguments and says where they go.
    // Nothing in Steam is changed by us. Who installed by hand needs none of it and sees no line.
    // Steam with the pasted line gives the very same arguments as the manager, so a start does not tell whether the line was pasted.
    // What we know is that it was copied: then the line is called "Help" and no longer asks for anything, but whoever copied and
    // never pasted still finds the way. Another profile or a moved folder makes another line, and then it is to be set up again.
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

        internal const string HelpLabel = "Steam Invites Help";
        internal const string Again = "You have copied the line for Steam.\n"
            + "If Steam starts the game with the mod, all is done.\n"
            + "If not: choose Copy Again, then quit the game.\n"
            + "In Steam, right-click the game: Properties, General.\n"
            + "Click into the box Launch Options and press Ctrl+V.";

        private static string _line = ""; // never into a log: it names a folder of this player
        private static string _checksum = "";
        private static ConfigEntry<string> _copiedLine = null!;
        private static bool _open, _copied;

        private static void Init(ConfigFile cfg)
        {
            _copiedLine = cfg.Bind("Steam", "CopiedLine", "",
                "Written by the mod: a checksum of the line that you last copied under \"Set Up Steam Invites\", so that the menu does not ask for it again. Empty it to be asked again.");
            Started(Environment.GetCommandLineArgs());
            if (_line != "") Plugin.Log.LogInfo("[Steam] Started by a mod manager: the line for Steam's launch options is offered.");
            TitleScreenPatch.Extras.Add(new MenuEntry(() => WasCopied ? HelpLabel : Label, Open, () => _line != ""));
        }

        /// <summary>The player has asked for the window.</summary>
        internal static bool IsOpen => _open;
        internal static string Status => _copied ? Copied : WasCopied ? Again : Steps;
        internal static string CopyLabel => WasCopied ? "Copy Again" : "Copy";

        /// <summary>The line of this very start has been copied, now or at an earlier start.</summary>
        private static bool WasCopied => _copiedLine.Value == _checksum;

        private static void Started(string[] arguments)
        {
            _line = LaunchLine.From(arguments, BepInEx.Paths.BepInExAssemblyDirectory);
            _checksum = LaunchLine.Checksum(_line);
        }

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
            _copiedLine.Value = _checksum; // writes the file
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
        internal static void StartedWith(string[] arguments)
        {
            _copiedLine.ConfigFile.Reload(); // what the next start reads
            Started(arguments);
        }

        internal static string Kept => _copiedLine.Value;
        internal static void Forget() => _copiedLine.Value = "";
#endif
    }
}
