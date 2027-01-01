namespace WolMultiplayer.Network
{
    /// <summary>
    /// The last wait of the countdown before the duel after a boss. The game waits for the picture of the title "fight" to be 0.8 through, and a game that stood still over that moment waits on
    /// for the picture after it. So this wait has an end. A guest waits for the host's bell, as everybody stands still until then and fights from then on: with a clock of its own its bell rang
    /// 0.22 s before the host's (boss-duel). Uses no Unity type.
    /// </summary>
    internal sealed class TitleWait
    {
        internal const float LongestSec = 0.45f; // the game's own takes 0.36 s

        internal const float LongestForTheHostSec = 3f; // guest: no bell heard by then, and it goes on alone. Its countdown can be a second ahead after a long picture of the host

        private float _waited;

        internal void Passed(float sec) => _waited += sec;

        internal bool IsOver(bool hostsBell, bool isGuest) => hostsBell || _waited >= (isGuest ? LongestForTheHostSec : LongestSec);
    }
}
