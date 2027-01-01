namespace WolMultiplayer.Network
{
    /// <summary>A wizard's relics as one line, by which the host sees whether they changed: "group/id" or "group/id=memory", with commas between. Uses no Unity type.</summary>
    internal static class RelicList
    {
        /// <summary>The guests were told of this relic with this list. Null: they were told of none.</summary>
        internal static bool Names(string? list, string relic)
        {
            if (list == null) return false;
            foreach (string entry in list.Split(','))
            {
                string id = entry.Substring(entry.IndexOf('/') + 1);
                int memory = id.IndexOf('=');
                if ((memory < 0 ? id : id.Substring(0, memory)) == relic) return true;
            }
            return false;
        }
    }
}
