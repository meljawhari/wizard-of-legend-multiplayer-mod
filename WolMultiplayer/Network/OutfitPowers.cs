using System;

namespace WolMultiplayer.Network
{
    // What a robe does is not always in its name. The two of the beginning do nothing until their player has unlocked five others, and then the game gives them powers;
    // the one behind the last boss has the powers of whatever was worn before it. Both hang on the save of the wizard's own player, so the player says it (PlayerConfig).
    internal static class OutfitPowers
    {
        internal const string Hope = "Hope", Patience = "Patience", Strong = "+";

        internal static bool GrowsWithUnlocks(string outfit) => outfit == Hope || outfit == Patience;

        /// <summary>
        /// What a player said, or "" if it cannot be. "" is a robe with the powers of its name, or none. "Hope+" is Hope with its later powers.
        /// </summary>
        /// <param name="borrower">The robe that takes over the powers of another one.</param>
        /// <param name="isRobe">Whether the game has a robe of this name.</param>
        internal static string Checked(string outfit, string powers, string borrower, Func<string, bool> isRobe)
        {
            if (powers.Length == 0) return "";
            bool strong = powers.EndsWith(Strong);
            string of = strong ? powers.Substring(0, powers.Length - Strong.Length) : powers;
            if (strong != GrowsWithUnlocks(of)) return ""; // without it these two have no powers
            if (outfit != borrower) return strong && of == outfit ? powers : "";
            return of != borrower && isRobe(of) ? powers : "";
        }
    }
}
