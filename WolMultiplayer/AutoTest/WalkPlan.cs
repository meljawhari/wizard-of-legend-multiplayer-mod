#if DEBUG
namespace WolMultiplayer.AutoTest
{
    // How a wizard gets to a portal or a person in a scripted run (StepRun.WalkAndInteract). Without the game, so
    // that the unit tests can check it.
    internal static class WalkPlan
    {
        internal const float Reach = 0.8f; // units; well inside a portal or circle
        internal const float WalkUnits = 3f;
        internal const float WalkSec = 8f;

        internal enum Help { None, PutNear, PutThere }

        /// <summary>One frame on one screen. walks: this player's own wizard sets out.</summary>
        /// <param name="walkedSec">Since the host first looked; negative on its first look.</param>
        internal static Help Next(bool ownWalk, bool isHost, float distance, float walkedSec, bool carried, out bool walks)
        {
            // From farther away the host puts it near first, its own wizard too.
            walks = ownWalk && distance <= WalkUnits + Reach;
            if (!isHost) return Help.None;
            if (walkedSec < 0f) return distance > WalkUnits ? Help.PutNear : Help.None;
            return !carried && distance > Reach && walkedSec > WalkSec ? Help.PutThere : Help.None;
        }
    }
}
#endif
