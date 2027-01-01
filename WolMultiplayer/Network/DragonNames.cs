namespace WolMultiplayer.Network
{
    /// <summary>
    /// The arcana that Dragon Grade takes in as it is cast, one bit each: from then on it sends that dragon too, and the wizard has the arcana no longer.
    /// In the order of the game's fields. No game types here: the unit tests link this file.
    /// </summary>
    internal static class DragonNames
    {
        internal static readonly string[] Ids = { "ShootFireArc", "UseDragonBreath", "UseDragonStomp", "UseShockDragon", "UseAquaDragon" };
        internal const byte All = 31;

        internal static byte BitOf(string id) => System.Array.IndexOf(Ids, id) is int i && i >= 0 ? (byte)(1 << i) : (byte)0;
    }
}
