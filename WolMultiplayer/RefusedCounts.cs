using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The one count of the casts of each wizard's arcana on this screen, and the one place that takes a cast out of it that the host's wizard never made (PressCasts). Every way of taking a
    // cast back in LateShots asks for it; tools/PatchCheck (TakenAlong.cs) fails for one that does not, and for whoever keeps a cast by its name and is not told here that the name comes again.
    // Others count something else: UncastBasics how many basic casts each side began at all, CastHands and SwingWays the strokes since the last blow or press (SwingCount).
    [ModFeature]
    internal static class RefusedCounts
    {
        private static readonly PressCasts[,] _counts = New();

        private static PressCasts[,] New()
        {
            var all = new PressCasts[NetManager.MaxSlots, InputState.Skills];
            for (int slot = 0; slot < all.GetLength(0); slot++)
                for (int skill = 0; skill < all.GetLength(1); skill++) all[slot, skill] = new PressCasts();
            return all;
        }

        private static void OnSessionEnd()
        {
            foreach (var one in _counts) one.Clear(); // press numbers begin anew with each session
        }

        internal static PressCasts Of(int slot, int skill) => _counts[slot, skill];

        /// <summary>AttackDice: a cast begins. Returns its number, from 1.</summary>
        internal static int Begins(int slot, int skill, ushort press)
        {
            int number = _counts[slot, skill].Begins(press, out bool again);
            if (!again) return number;
            var cast = new CastId { Skill = skill, Press = press, Number = Numbers.InAByte(number) };
            ThrottledLog.Info("cast-named-again", $"[AttackDice] slot {slot}: cast {number} of press {press} of skill {skill} never was on the host; this one gets its number", burst: 20);
            string id = GameController.playerScripts[slot].assignedSkills[skill].skillID;
            LateShots.NamedAgain(slot, cast);
            RefusedThings.NamedAgain(slot, cast);
            RefusedAttacks.NamedAgain(slot, cast, id);
            RefusedSounds.NamedAgain(slot, cast);
            ShotTargetSync.NamedAgain(slot, cast);
            StepShots.NamedAgain(slot, cast);
            LeapPlaces.NamedAgain(slot, cast);
            WallPlaces.NamedAgain(slot, cast);
            InReach.NamedAgain(slot, cast);
            ArcanaMeets.NamedAgain(slot, cast);
            EnemyStatusSync.NamedAgain(slot, cast);
            WeaponsBack.NamedAgain(slot, cast);
            RefusedLooks.NamedAgain(slot, cast);
            RunOuts.NamedAgain(slot, cast);
            HunterSync.NamedAgain(slot);
            CloneDashes.NamedAgain(slot);
            WavesMeet.NamedAgain(slot, cast);
            WhipLashes.NamedAgain(slot, cast);
            return number;
        }

        /// <summary>Guest: the host's wizard never began this cast. later: nor any after it with the same press.</summary>
        internal static void NeverWas(int slot, CastId cast, bool later = false)
        {
            CloneDashes.NeverWas(slot, cast, later);
            Take(slot, cast, true, later);
        }

        /// <summary>Guest: the host's wizard was stopped in this cast. What the one here began after it with the same press never was.</summary>
        internal static void NoneAfter(int slot, CastId cast) => Take(slot, cast, false, true);

        private static void Take(int slot, CastId cast, bool it, bool later)
        {
            if (NetManager.IsHost || !cast.IsKnown || slot < 0 || slot >= NetManager.MaxSlots || cast.Skill < 0 || cast.Skill >= InputState.Skills) return;
            var count = _counts[slot, cast.Skill];
            int before = count.Real;
            count.NeverWas(cast.Press, cast.Number, it, later);
            if (it) RunOuts.NamedAgain(slot, cast); // at once: the host's wizard may be in the next one already
            if (count.Real != before) ThrottledLog.Info("cast-uncounted", $"[AttackDice] slot {slot}: {count.Real} of {count.Last} casts of press {cast.Press} of skill {cast.Skill} count, the host's never began the others", burst: 20);
        }
    }
}
