namespace WolMultiplayer.Network
{
    /// <summary>Guest: how far away a copy's attack finds a wizard, when it goes one way or another by that (AsksDistance). Uses no Unity type.</summary>
    internal static class AskedDistance
    {
        /// <summary>A stab of a thunder rogue, squared units.</summary>
        /// <param name="told">The host's has struck, or was left out; null: no word of it yet.</param>
        /// <param name="here">To the wizard as this screen shows it.</param>
        /// <param name="hosts">To where the host last had it; null if that is unknown, or it is no wizard.</param>
        internal static float OfStab(bool? told, float here, float? hosts) => told is bool struck ? struck ? 0f : float.MaxValue : hosts ?? here;
    }
}
