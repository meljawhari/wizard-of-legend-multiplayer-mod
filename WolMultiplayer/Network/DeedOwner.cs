using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    internal enum Deed : byte
    {
        OwnSave,  // asks what this computer's own save has, which only the own player's deeds and the group's change
        Group,    // the whole group did it: it counts for everybody, as with two players at one screen
        OneWizard // one wizard did it: it counts for the player of that wizard alone
    }

    // Whose deed each of the game's achievements is in a session (OwnAchievements.cs). Steam takes none back, so one that has no line here is
    // given to nobody, and in doubt the answer is no. Uses no type of the game: the unit tests link this file.
    internal static class DeedOwner
    {
        private static readonly Dictionary<string, Deed> Of = new Dictionary<string, Deed>
        {
            { "CompleteTutorial", Deed.Group },
            { "DefeatIceBoss", Deed.Group },
            { "DefeatEarthBoss", Deed.Group },
            { "DefeatFireBoss", Deed.Group },
            { "DefeatFinalBoss", Deed.Group },
            { "DefeatPinata", Deed.Group },
            { "StartCoopRun", Deed.Group },
            { "DestroyPaintings", Deed.Group },
            { "SpeedRun", Deed.Group },
            { "UnlockHalfArcana", Deed.OwnSave },
            { "UnlockAllArcana", Deed.OwnSave },
            { "UnlockThreeChaos", Deed.OwnSave },
            { "UnlockHalfRelics", Deed.OwnSave },
            { "UnlockAllRelics", Deed.OwnSave },
            { "UnlockAllOutfits", Deed.OwnSave },
            { "MaxGems", Deed.OwnSave },
            { "HitSpellCombo", Deed.OneWizard },
            { "PerfectBoss", Deed.OneWizard },
            { "HoldFourCursed", Deed.OneWizard },
        };

        internal static IEnumerable<string> Known => Of.Keys;

        /// <summary>Null: an achievement that nobody has looked at.</summary>
        internal static Deed? OwnerOf(string achievement) => Of.TryGetValue(achievement, out var deed) ? deed : (Deed?)null;

        /// <summary>Whether the game's own call may go through in a session. byOwnWizard: the mod has seen that the own wizard did it.
        /// sawTheRun: this screen has been in the run, and did not come straight into its ending.</summary>
        internal static bool MayUnlock(string achievement, bool byOwnWizard, bool sawTheRun)
        {
            switch (OwnerOf(achievement))
            {
                case null: return false;
                // The game asks how many the wizards carry, and SessionLoadout lets it look at the own one only.
                case Deed.OneWizard: return byOwnWizard || achievement == "HoldFourCursed";
                // The clock of who came straight into the ending stands at nothing: every run looked like a quick one.
                case Deed.Group: return sawTheRun || achievement != "SpeedRun";
                default: return true;
            }
        }

        /// <summary>The game's own question for one wizard: no less health than as the fight began. A wizard that was down as it began had nothing to
        /// lose, and the game counts it as unhurt.</summary>
        internal static bool Unhurt(int atStart, int now) => atStart > 0 && now >= atStart;
    }

    // Host: whose blows a row on one stunned boss is made of. The game counts all of them together.
    internal sealed class BlowsOfEach
    {
        private readonly int[] _blows;
        private int _counted;

        internal BlowsOfEach(int slots) { _blows = new int[slots]; }

        /// <summary>begins: the boss was not stunned before. counted: how many the game has now; it leaves out what burns or poisons. slot: -1 = nobody's.</summary>
        internal void Struck(bool begins, int counted, int slot)
        {
            if (begins) System.Array.Clear(_blows, 0, _blows.Length);
            else if (counted == _counted) return;
            _counted = counted;
            if (slot >= 0 && slot < _blows.Length) _blows[slot]++;
        }

        internal int Of(int slot) => _blows[slot];
    }
}
