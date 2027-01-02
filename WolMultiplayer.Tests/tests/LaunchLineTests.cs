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
        public static void OfTwoPlacesTheOneThatTheModWasLoadedFrom()
        {
            // The manager's folder was moved, and Steam still has the old line. The mod runs, so it came from the new one, wherever it stands.
            const string old = @"D:\old\BepInEx\core\x.dll";
            string wanted = $"--doorstop-enable true --doorstop-target \"{Dll}\"", core = Dll.Substring(0, Dll.LastIndexOf('\\'));
            string[] last = { "game.exe", "--doorstop-enable", "true", "--doorstop-target", old, "--doorstop-enable", "true", "--doorstop-target", Dll };
            string[] first = { "game.exe", "--doorstop-enable", "true", "--doorstop-target", Dll, "--doorstop-enable", "true", "--doorstop-target", old };
            T.Equal(wanted, LaunchLine.From(last, core), "the new one last");
            T.Equal(wanted, LaunchLine.From(first, core), "the new one first");
            T.Equal(wanted, LaunchLine.From(first, core.ToUpperInvariant().Replace('\\', '/') + "/"), "written in another way");
            T.Equal(LaunchLine.From(last), LaunchLine.From(last, @"C:\elsewhere"), "neither of them: the last");
        }

        [Test]
        public static void ACopiedLineIsKnownAgain()
        {
            string[] manager = { "game.exe", "--doorstop-enable", "true", "--doorstop-target", Dll };
            string[] steam = { "game.exe", "--doorstop-enable", "true", "--doorstop-target", Dll, "+connect_lobby", "42" };
            string[] both = { "game.exe", "--doorstop-enable", "true", "--doorstop-target", Dll, "--doorstop-enable", "true", "--doorstop-target", Dll };
            string kept = LaunchLine.Checksum(Of(manager));
            T.Equal(kept, LaunchLine.Checksum(Of(steam)), "Steam started the game with it, for an invite");
            T.Equal(kept, LaunchLine.Checksum(Of(both)), "the manager once more, through Steam");
            T.Check(kept != LaunchLine.Checksum(Of("game.exe", "--doorstop-enable", "true", "--doorstop-target", Dll.Replace("My Profile", "Other"))), "another profile");
            T.Check(kept != LaunchLine.Checksum(Of("game.exe", "--doorstop-enable", "true", "--doorstop-target", Dll.Replace("C:", "D:"))), "a moved folder");
        }

        [Test]
        public static void OfTheLineOnlyAChecksumIsKept()
        {
            // It stands in a file that players send along with a question. Fixed: a player who updates must not be asked again.
            T.Equal("811C9DC5", LaunchLine.Checksum(""), "no line, which is never the empty entry of a fresh installation");
            T.Equal("E40C292C", LaunchLine.Checksum("a"), "the published value of FNV-1a");
            T.Equal(8, LaunchLine.Checksum(Of("--doorstop-enable", "true", "--doorstop-target", Dll)).Length, "eight digits, whatever the folder");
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
