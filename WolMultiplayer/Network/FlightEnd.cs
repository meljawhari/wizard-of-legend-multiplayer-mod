namespace WolMultiplayer.Network
{
    /// <summary>
    /// The end of a water shot. It is over after so many walls and touches, and each screen counted its own: one touch more or less, and the guest's was over 0.9 s
    /// before the host's, or flew on 6 units further (spells-water 2026-12-29_00-44-04, 238.6 and 242.7 s). So the host says where it ended. A guest's that is
    /// there first waits for that word; one that still flies ends as it comes by that place, or a moment later. Uses no Unity type.
    /// </summary>
    internal sealed class FlightEnd
    {
        internal const float ComesBySec = 0.2f; // the copy began up to a tenth of a second after the host's

        private const float SameWall = 2f, JustNowSec = 0.5f; // a round trip and a long frame

        private const float SamePlace = 0.5f;

        /// <summary>The guest's copy has struck the wall that ended the host's: it did so this far from there and this long ago.</summary>
        /// <param name="waits">What that shows still waits for this word (HeldLooks). Then only if it was at the host's place, or it is shown there instead: a copy on its own
        /// way after five walls splashed 1.5 units beside, and its burst was at the host's place (spells-water 2026-12-30_07-14-40, 236.3 s). Else it has been seen already.</param>
        internal static bool StruckItself(float dx, float dy, float agoSec, bool waits = false)
        {
            float most = waits ? SamePlace : SameWall;
            return dx * dx + dy * dy < most * most && agoSec < JustNowSec;
        }

        /// <summary>
        /// The host's shot has ended at a wall that this copy may never meet: has the guest to be shown that now? Not if the copy met a wall itself. One that has touched
        /// nobody on its way, or only whom the host's touched, still flies there by itself; one that was over before, or went for somebody whom the host's never touched, does not.
        /// </summary>
        internal static bool ShowsWall(bool struckItself, bool isOver, bool leftTheWay) => !struckItself && (isOver || leftTheWay);

        /// <summary>
        /// Host: an orb of Thunder Orb is over, and bursts here. Has that to be told? Not if it burst at a wall, or ended at the last one it touched: those words are out.
        /// </summary>
        internal static bool TellsOrbsEnd(bool hasBurstAtWall, bool lastTouchTold) => !hasBurstAtWall && !lastTouchTold;

        /// <summary>
        /// Guest: the host's orb burst so far from where this copy was over. Has the burst to be shown there too? Not if the copy only ran out of time as well: that is the same burst, a frame of flight away.
        /// </summary>
        internal static bool BurstsThereToo(bool metSomething, float dx, float dy) => metSomething && dx * dx + dy * dy >= FlightLog.Near * FlightLog.Near;

        /// <summary>
        /// Guest: the host's orb burst at somebody or at a wall, so far from where this copy was over. Is that the burst which the copy has shown already? Only if nothing but its time ended it.
        /// How far apart they are does not say it alone: two orbs at one big enemy burst in the same place, on the host too.
        /// </summary>
        internal static bool IsThatBurst(bool byTime, float dx, float dy) => byTime && dx * dx + dy * dy < FlightLog.Near * FlightLog.Near;

        /// <summary>
        /// An orb of Thunder Orb meets a wizard or an enemy. Does it fly on until the host says where it burst? A friend's does, whose picture is late anyhow; the own one bursts at once.
        /// </summary>
        internal static bool OrbAsksFirst(bool isGuest, int castBy, int ownSlot) => isGuest && castBy != ownSlot;

        /// <summary>
        /// Guest: the time of a wizard's dart of Shock Volley or Shock Spear is up. Does it wait for the host's word? That tells of each end, or that it touched somebody at the last moment and flies on.
        /// </summary>
        /// <param name="touch">Its last touch still waits for a word of its own, or ended it.</param>
        /// <param name="lost">That word never came: it has waited long enough.</param>
        /// <param name="stopped">The host's is over, or a wall or somebody ended this one.</param>
        /// <param name="hasMore">It may still go on from one.</param>
        internal static bool WaitsForWord(bool isWizards, bool touch, bool lost, bool stopped, bool hasMore) => isWizards && !touch && !lost && !stopped && hasMore;

        /// <summary>
        /// So long a guest's that is over first waits for the host's word. The host tells of every end of such a shot, and its own can fly on until its time is up: one that had met a wall more here gave up after
        /// half a second and burst there, 57 ms before the host's was over 10 units away (spells-versus-water-host 2027-01-02_09-35-23, 198.6 s). It is not seen meanwhile.
        /// </summary>
        /// <param name="answerBy">When a word that is sent now is here at the latest.</param>
        internal static float WaitsUntil(float answerBy, float now, float born, float flyTime) => answerBy + System.Math.Max(0f, born + flyTime - now);

        private ShotEnd? _place;
        private float _by, _heldUntil;

        internal bool IsTold => _place != null;
        internal float X { get; private set; }
        internal float Y { get; private set; }

        /// <summary>The host's word.</summary>
        internal void Told(float x, float y, float now)
        {
            if (IsTold) return;
            _place = new ShotEnd(x, y);
            X = x;
            Y = y;
            _by = now + ComesBySec;
        }

        /// <summary>The guest's is over by itself. False: it waits, unseen, until then at most.</summary>
        internal bool MayEnd(float until)
        {
            if (IsTold) return true;
            _heldUntil = until;
            return false;
        }

        /// <summary>It lies there unseen, and the word can still come.</summary>
        internal bool Waits(float now) => !IsTold && now < _heldUntil;

        /// <summary>It flies on after all: the host's did something more.</summary>
        internal void GoesOn() => _heldUntil = 0f;

        /// <summary>The guest's flies here now. True: it ends, at X and Y.</summary>
        internal bool IsDue(float x, float y, float now) => _place != null && (_place.Reached(x, y) || now >= _by);
    }
}
