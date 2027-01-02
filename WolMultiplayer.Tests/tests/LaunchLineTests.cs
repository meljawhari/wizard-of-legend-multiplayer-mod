// The line for Steam's launch options, from the arguments that mod managers give. Made-up folders.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LaunchLineTests
    {
        private const string Dll = @"C:\Users\Some Body\AppData\Roaming\manager\WizardOfLegend\profiles\My Profile\BepInEx\core\BepInEx.Preloader.dll";

        private static string Of(params string[] arguments) => LaunchLine.From(arguments);

        [Test]
        public static void OnlyTheLoadersPartAndQuoted()
        {
            T.Equal($"--doorstop-enable true --doorstop-target \"{Dll}\"", Of("game.exe", "--doorstop-enable", "true", "--doorstop-target", Dll), "version 3 of the starter");
            T.Equal($"--doorstop-enabled true --doorstop-target-assembly \"{Dll}\"", Of("game.exe", "--doorstop-enabled", "true", "--doorstop-target-assembly", Dll), "version 4");
            T.Equal($"--doorstop-enable true --doorstop-target \"{Dll}\"",
                Of("game.exe", "+connect_lobby", "123", "--doorstop-enable", "true", "-screen-width", "800", "--doorstop-target", Dll, "-popupwindow"), "an invite and other arguments stay out");
            T.Equal($"--doorstop-enabled true --doorstop-target-assembly \"{Dll}\" --doorstop-mono-dll-search-path-override \"C:\\a b\" --doorstop-mono-debug-enabled false",
                Of("--doorstop-enabled", "true", "--doorstop-target-assembly", Dll, "--doorstop-mono-dll-search-path-override", @"C:\a b", "--doorstop-mono-debug-enabled", "false"), "more of the loader's own");
        }

        [Test]
        public static void TwiceGivesOneLineWithTheLast()
        {
            // The manager starts through Steam, which adds the line that was pasted there. After a move of the profile the two differ.
            string line = Of("game.exe", "--doorstop-enable", "true", "--doorstop-target", @"D:\old\x.dll", "--doorstop-enable", "true", "--doorstop-target", Dll);
            T.Equal($"--doorstop-enable true --doorstop-target \"{Dll}\"", line, "once");
        }

        [Test]
        public static void NothingForAnInstallationByHand()
        {
            T.Equal("", Of(), "no arguments");
            T.Equal("", Of("game.exe", "-screen-width", "800"), "by hand");
            T.Equal("", Of("game.exe", "--doorstop-enable", "false", "--doorstop-target", Dll), "started without mods");
            T.Equal("", Of("game.exe", "--doorstop-enable", "true"), "without a place");
            T.Equal("", Of("game.exe", "--doorstop-enable", "true", "--doorstop-target"), "cut off");
            T.Equal("", Of("game.exe", "--doorstop-enable", "--doorstop-target", Dll), "without its value");
            T.Equal("", Of("game.exe", "--doorstop-enable", "true", "--doorstop-target", "C:\\a\" -x \"b.dll"), "a quote would end the folder's name");
        }
    }
}
