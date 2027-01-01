using System;

namespace WolMultiplayer.Network
{
    // The relics of which the host says with each blow whether it set them off (HurtRelics.cs), one bit each in WizardHit.SetOff. Uses no Unity type.
    internal static class SetOffRelics
    {
        // The place in this list is the bit on the wire. Not ResetCooldownsOnHurt: the game has its class, but its table of relics does not name it, and no wizard can get it.
        internal static readonly string[] Names =
        {
            "StunShield", "ShockShield", "RootShield", "DestroyEnemyProjectilesOnHit", "InvulnerableOnMultiHurt",
            "FreeCooldownsAtLowHealth", "BurstOnDotItem"
        };

        internal const byte All = 127;

        internal static byte BitOf(string name)
        {
            int at = Array.IndexOf(Names, name);
            if (at < 0) throw new ArgumentException(name);
            return (byte)(1 << at);
        }

        internal static bool Has(byte setOff, byte bit) => (setOff & bit) != 0;
    }
}
