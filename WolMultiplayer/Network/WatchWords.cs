namespace WolMultiplayer.Network
{
    /// <summary>The line that says whom a fallen player watches in versus. Uses no Unity type.</summary>
    internal static class WatchWords
    {
        /// <param name="name">"" = everybody.</param>
        /// <param name="button">"" = no key is set for it.</param>
        internal static string Of(string name, string button) =>
            (name.Length == 0 ? "Watching everyone" : "Watching " + name)
            + (button.Length == 0 ? "" : $".\nPress {button} to " + (name.Length == 0 ? "watch one player" : "switch"));
    }
}
