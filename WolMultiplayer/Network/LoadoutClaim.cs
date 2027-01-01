using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // What the host knows about the wizard of one guest, and what it therefore believes when that guest says what the
    // wizard has (PlayerConfig). A changed game could claim that everything is upgraded.
    //
    //   arcana   A loadout has one signature arcana, which is upgraded. Every other upgraded or signature arcana was
    //            picked up or bought, and both happen on the host. One relic swaps an arcana for another, which keeps
    //            its strength: with it only the number counts.
    //   outfit   Upgraded only after the tailor was paid, altered only where the outfit merchant is (it takes the guest's own
    //            platinum, which the host cannot see). Both last for as long as the outfit stays the same.
    //   dragons  Dragon Grade can only have taken in what the wizard had.
    //   relic    The one of the start is chosen before a run. One change may still be on its way when the run begins.
    //
    // What cannot be, is taken out of the claim; the rest of it counts. The host always hears of a payment or a pickup
    // before the claim that follows from it, so an honest player loses nothing. Which arcana and outfits a player has
    // unlocked is in that player's save, and the host cannot know it. No game types here: the unit tests link this file.
    internal sealed class LoadoutClaim
    {
        private const int Signature = 1, Upgraded = 2;

        private readonly Dictionary<string, int> _picked = new Dictionary<string, int>(); // the strong ones, Signature | Upgraded
        private string _loadoutSignature = "";
        private int _dragons; // that the wizard has had, DragonNames
        private bool _swaps;
        private bool _tailorPaid;
        private string _betterOutfit = "", _alteredOutfit = "";
        private string _relic = "";
        private bool _relicChanged; // since the run began

        /// <summary>A new wizard that starts with its loadout.</summary>
        internal void NewWizard()
        {
            _picked.Clear();
            _dragons = 0;
            _loadoutSignature = _betterOutfit = _alteredOutfit = "";
            _swaps = _tailorPaid = false;
        }

        /// <summary>The same wizard with other arcana and another relic. What it wears was not made anew.</summary>
        internal LoadoutClaim NewBuild() => new LoadoutClaim { _alteredOutfit = _alteredOutfit };

        /// <summary>The last claim was the first one with this alteration, and it was believed: the merchant is to be paid.</summary>
        internal bool NewlyAltered { get; private set; }

        internal void PickedUp(string id, bool signature, bool upgraded)
        {
            _dragons |= DragonNames.BitOf(id);
            int strength = StrengthOf(signature, signature || upgraded); // as Player.PickUpSkill
            if (strength == 0) return;
            _picked.TryGetValue(id, out int before);
            _picked[id] = before | strength;
        }

        internal void CarriesSwapRelic() => _swaps = true;

        internal void TailorPaid() => _tailorPaid = true;

        /// <summary>Changes the claim to what can be. Returns what was taken out, "" if nothing.</summary>
        internal string Correct(PlayerConfig claim, bool inRun, bool atMerchant = false)
        {
            string refused = CorrectArcana(claim);

            for (int i = 0; i <= PlayerConfig.SkillSlots; i++) _dragons |= DragonNames.BitOf(Get(claim, i).Id);
            if ((claim.Dragons & ~_dragons) != 0)
            {
                claim.Dragons &= (byte)_dragons;
                refused += " dragons";
            }

            if (claim.OutfitUpgraded && !_tailorPaid && _betterOutfit != claim.Outfit)
            {
                claim.OutfitUpgraded = false;
                refused += " outfit";
            }
            _betterOutfit = claim.OutfitUpgraded ? claim.Outfit : "";
            _tailorPaid = false;

            if (claim.OutfitAltered && !atMerchant && _alteredOutfit != claim.Outfit)
            {
                claim.OutfitAltered = false;
                refused += " alteration";
            }
            NewlyAltered = claim.OutfitAltered && _alteredOutfit != claim.Outfit;
            _alteredOutfit = claim.OutfitAltered ? claim.Outfit : "";

            bool otherRelic = claim.Relic.Length > 0 && claim.Relic != _relic;
            if (inRun && otherRelic && _relic.Length > 0)
            {
                if (_relicChanged)
                {
                    claim.Relic = _relic;
                    refused += " relic";
                }
                _relicChanged = true;
            }
            else if (!inRun) _relicChanged = false;
            if (claim.Relic.Length > 0) _relic = claim.Relic;
            return refused;
        }

        private string CorrectArcana(PlayerConfig claim)
        {
            int free = _swaps ? 1 + _picked.Count : 1;
            // First, or dropping the loadout's signature and picking it up again would make room for another one.
            bool stillHasIt = false;
            for (int i = 0; i <= PlayerConfig.SkillSlots; i++)
            {
                RunArcana has = Get(claim, i);
                stillHasIt |= has.Signature && has.Id == _loadoutSignature;
            }
            if (stillHasIt) free--;

            string refused = "", counted = stillHasIt ? _loadoutSignature : "";
            for (int i = 0; i <= PlayerConfig.SkillSlots; i++)
            {
                RunArcana has = Get(claim, i);
                int strength = StrengthOf(has.Signature, has.Upgraded);
                if (strength == 0 || (has.Signature && has.Id == counted)) continue;
                _picked.TryGetValue(has.Id, out int known);
                if ((strength & ~known) == 0) continue;
                if (free > 0 && (has.Signature || _swaps))
                {
                    free--;
                    if (has.Signature) counted = _loadoutSignature = has.Id;
                    continue;
                }
                refused += " " + has;
                has.Signature = (known & Signature) != 0 && has.Signature;
                has.Upgraded = (known & Upgraded) != 0 && has.Upgraded;
                if (i < PlayerConfig.SkillSlots) claim.Arcana[i] = has;
                else claim.Stock = has;
            }
            return refused;
        }

        private static RunArcana Get(PlayerConfig claim, int i) => i < PlayerConfig.SkillSlots ? claim.Arcana[i] : claim.Stock;

        private static int StrengthOf(bool signature, bool upgraded) => (signature ? Signature : 0) | (upgraded ? Upgraded : 0);
    }
}
