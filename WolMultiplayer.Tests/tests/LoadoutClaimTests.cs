// What the host believes when a guest says what its wizard has.
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LoadoutClaimTests
    {
        // "Id" plain, "Id+" upgraded, "Id!+" signature and upgraded. The seventh is the spare one.
        private static PlayerConfig Claim(params string[] arcana)
        {
            var claim = new PlayerConfig { Outfit = "Hope", Relic = "Start" };
            for (int i = 0; i < arcana.Length; i++)
            {
                var one = new RunArcana { Id = arcana[i].TrimEnd('+', '!'), Signature = arcana[i].Contains("!"), Upgraded = arcana[i].EndsWith("+") };
                if (i < PlayerConfig.SkillSlots) claim.Arcana[i] = one;
                else claim.Stock = one;
            }
            return claim;
        }

        private static void Believed(LoadoutClaim known, PlayerConfig claim, string why, bool inRun = true)
        {
            string before = claim.ToString();
            T.Equal("", known.Correct(claim, inRun), why);
            T.Equal(before, claim.ToString(), why);
        }

        private static void Becomes(string expected, LoadoutClaim known, PlayerConfig claim, string why, bool inRun = true)
        {
            T.Check(known.Correct(claim, inRun).Length > 0, why + ": reported");
            T.Equal(expected, claim.ToString(), why);
        }

        [Test]
        private static void ALoadoutHasOneSignature()
        {
            var known = new LoadoutClaim();
            Believed(known, Claim("A", "B", "C", "D!+"), "the loadout", inRun: false);
            Believed(known, Claim("A", "B", "C!+", "D"), "another one chosen in the hub", inRun: false);
            Believed(known, Claim("A", "D!+", "C", "B"), "the last change arrives after the start");
            Becomes("Hope|A|D!+|C|||||Start", known, Claim("A", "D!+", "C!+"), "a second one");
            Becomes("Hope|A|D!+|C|||||Start", known, Claim("A+", "D!+", "C+"), "upgraded ones");
            Becomes("Hope|A||||||B|Start", known, Claim("A", "", "", "", "", "", "B+"), "the spare one");
        }

        [Test]
        private static void ANewcomersLoadoutIsBelievedInTheMiddleOfARun() =>
            Believed(new LoadoutClaim(), Claim("A", "B", "C", "D!+"), "late joiner");

        [Test]
        private static void WhatWasPickedUpIsBelieved()
        {
            var known = new LoadoutClaim();
            Believed(known, Claim("A", "B", "C", "D!+"), "the loadout");
            known.PickedUp("E", false, true);
            known.PickedUp("F", true, false); // the game upgrades a signature by itself
            known.PickedUp("G", false, false);
            Believed(known, Claim("A", "B", "C", "D!+"), "sent before the pickup was known there");
            Believed(known, Claim("A", "E+", "C", "D!+", "F!+", "G", "B"), "all of them");
            Believed(known, Claim("A", "D!+", "E+", "C", "", "", "F!+"), "moved about");
            Becomes("Hope|A|D!+|E+|G||||Start", known, Claim("A", "D!+", "E!+", "G+"), "more than was picked up");
        }

        [Test]
        private static void PickingUpTheOwnSignatureAgainMakesNoRoom()
        {
            var known = new LoadoutClaim();
            Believed(known, Claim("A", "B", "C", "D!+"), "the loadout");
            Believed(known, Claim("A", "B", "C"), "dropped");
            known.PickedUp("D", true, true);
            Believed(known, Claim("A", "B", "C", "D!+"), "picked up");
            Becomes("Hope|A|B|C|D!+||||Start", known, Claim("A!+", "B", "C", "D!+"), "no second one");
        }

        [Test]
        private static void TheSwapRelicKeepsTheStrength()
        {
            var known = new LoadoutClaim();
            Believed(known, Claim("A", "B", "C", "D!+"), "the loadout");
            known.PickedUp("E", false, true);
            Becomes("Hope|A|B|X|D!+||||Start", known, Claim("A", "B", "X+", "D!+"), "without the relic");
            known.CarriesSwapRelic();
            Believed(known, Claim("A", "B", "X+", "D!+"), "the one that was picked up");
            Believed(known, Claim("A", "B", "X+", "Y!+"), "the signature too");
            Believed(known, Claim("A", "B", "Z+", "Y!+"), "again");
            Becomes("Hope|Z+|Y!+|C|||||Start", known, Claim("Z+", "Y!+", "C+"), "one too many");
        }

        [Test]
        private static void ANewWizardStartsWithItsLoadout()
        {
            var known = new LoadoutClaim();
            known.PickedUp("E", false, true);
            known.CarriesSwapRelic();
            known.TailorPaid();
            known.NewWizard();
            var claim = Claim("A", "E+", "C", "D!+");
            claim.OutfitUpgraded = true;
            Becomes("Hope|A|E|C|D!+||||Start", known, claim, "nothing of the last match or run", inRun: false);
        }

        [Test]
        private static void DragonGradeHasOnlyTakenInWhatWasThere()
        {
            var known = new LoadoutClaim();
            Believed(known, Claim("UseDragonGrade!+", "ShootFireArc"), "before its first cast");
            known.PickedUp("UseAquaDragon", false, false);
            var after = Claim("UseDragonGrade!+");
            after.Dragons = (byte)(DragonNames.BitOf("ShootFireArc") | DragonNames.BitOf("UseAquaDragon"));
            T.Equal(17, (int)after.Dragons, "the first and the last");
            Believed(known, after, "after it, one of them picked up a moment before");
            Believed(known, after, "and from then on");
            after.Dragons = DragonNames.All;
            known.Correct(after, true);
            T.Equal(17, (int)after.Dragons, "never more");
            known.NewWizard();
            known.Correct(after, true);
            T.Equal(0, (int)after.Dragons, "nor for another wizard");
            T.Equal((byte)0, DragonNames.BitOf("ShootFireball"), "no dragon");
        }

        [Test]
        private static void AnOutfitIsUpgradedOncePaid()
        {
            var known = new LoadoutClaim();
            var better = Claim("A");
            better.OutfitUpgraded = true;
            Becomes("Hope|A|||||||Start", known, better, "not paid");
            known.TailorPaid();
            better.OutfitUpgraded = true;
            Believed(known, better, "paid");
            Believed(known, better, "and still");
            better.Outfit = "Patience";
            Becomes("Patience|A|||||||Start", known, better, "another outfit");
            better.Outfit = "Hope";
            better.OutfitUpgraded = true;
            Becomes("Hope|A|||||||Start", known, better, "taken off since");
            known.TailorPaid();
            Believed(known, Claim("A"), "paid, not upgraded");
            better.OutfitUpgraded = true;
            Becomes("Hope|A|||||||Start", known, better, "a payment is for the next claim only");
        }

        [Test]
        private static void AnOutfitIsAlteredOnlyWhereTheMerchantIs()
        {
            var known = new LoadoutClaim();
            PlayerConfig Altered(string outfit = "Hope") { var claim = Claim("A"); claim.Outfit = outfit; claim.OutfitAltered = true; return claim; }
            T.Check(known.Correct(Altered(), inRun: true).Length > 0, "in the middle of a run: reported");
            var there = Altered();
            T.Equal("", known.Correct(there, inRun: false, atMerchant: true), "at the merchant");
            T.Check(there.OutfitAltered, "it stays");
            T.Equal("", known.Correct(Altered(), inRun: true), "and in the run");
            var other = Altered("Patience");
            known.Correct(other, inRun: true);
            T.Check(!other.OutfitAltered, "another outfit");
            var again = Altered();
            known.Correct(again, inRun: true);
            T.Check(!again.OutfitAltered, "taken off since");
            known.Correct(Altered(), inRun: false, atMerchant: true);
            known.NewWizard();
            T.Check(known.Correct(Altered(), inRun: true).Length > 0, "nothing of the last wizard");
        }

        // The host charges the guest for each.
        [Test]
        private static void AnAlterationIsNewOnce()
        {
            var known = new LoadoutClaim();
            bool IsNew(bool altered, string outfit = "Hope", bool atMerchant = true)
            {
                var claim = Claim("A");
                claim.Outfit = outfit;
                claim.OutfitAltered = altered;
                known.Correct(claim, inRun: false, atMerchant: atMerchant);
                return known.NewlyAltered;
            }
            T.Check(!IsNew(true, atMerchant: false), "refused");
            T.Check(IsNew(true), "bought");
            T.Check(!IsNew(true), "the same one again, also after a return");
            known = known.NewBuild();
            T.Check(!IsNew(true), "a random build leaves the outfit as it is");
            T.Check(!IsNew(false, "Patience"), "other clothes");
            T.Check(IsNew(true, "Patience"), "these altered too");
        }

        // What the host refuses is on its way while the guest goes on. The guest pays for an alteration before it hears that its
        // upgrade was refused, and has told the host of both by then.
        [Test]
        private static void ARefusalLeavesWhatWasPaidForSince()
        {
            var known = new LoadoutClaim();
            PlayerConfig Has(bool up, bool alt) { var claim = Claim("A"); claim.OutfitUpgraded = up; claim.OutfitAltered = alt; return claim; }
            OutfitRefused Host(PlayerConfig claim)
            {
                bool up = claim.OutfitUpgraded, alt = claim.OutfitAltered;
                known.Correct(claim, inRun: false, atMerchant: true);
                return new OutfitRefused { Outfit = claim.Outfit, Upgrade = up && !claim.OutfitUpgraded, Alteration = alt && !claim.OutfitAltered };
            }
            bool upgraded = true, altered = false;
            var first = Host(Has(upgraded, altered));
            T.Check(first.Upgrade && !first.Alteration, "the upgrade is refused");
            altered = true; // paid for, before the refusal arrives
            var newer = Has(upgraded, altered);
            var second = Host(newer);
            T.Check(second.Upgrade && !second.Alteration, "the upgrade once more, not the alteration");

            T.Check(first.TakeOff("Hope", ref upgraded, ref altered), "something to undo");
            T.Check(!upgraded && altered, "the alteration stays");
            T.Check(!second.TakeOff("Hope", ref upgraded, ref altered), "the second refusal finds nothing");
            T.Check(!upgraded && altered, "and changes nothing");
            T.Equal((upgraded, altered), (newer.OutfitUpgraded, newer.OutfitAltered), "both screens have the same");
        }

        [Test]
        private static void ARefusalIsForThatWorkOnThatOutfit()
        {
            bool upgraded = true, altered = true;
            T.Check(!new OutfitRefused { Outfit = "Hope", Upgrade = true, Alteration = true }.TakeOff("Patience", ref upgraded, ref altered), "other clothes since");
            T.Check(upgraded && altered, "they stay as they are");
            T.Check(new OutfitRefused { Outfit = "Hope", Alteration = true }.TakeOff("Hope", ref upgraded, ref altered), "the alteration");
            T.Check(upgraded && !altered, "not what the tailor was paid for");
            altered = true;
            T.Check(new OutfitRefused { Outfit = "Hope", Upgrade = true, Alteration = true }.TakeOff("Hope", ref upgraded, ref altered), "both");
            T.Check(!upgraded && !altered, "both are gone");
        }

        [Test]
        private static void ARefusalThatCannotBeIsNotRead()
        {
            byte[] good = new OutfitRefused { Outfit = "Hope", Upgrade = true }.Write();
            var back = OutfitRefused.Read(good);
            T.Check(back.Outfit == "Hope" && back.Upgrade && !back.Alteration, "as it was written");
            for (int length = 0; length < good.Length; length++)
                T.Throws<EndOfStreamException>(() => OutfitRefused.Read(good.Take(length).ToArray()), $"cut to {length}");
            T.Throws<InvalidDataException>(() => OutfitRefused.Read(good.Concat(new byte[1]).ToArray()), "too long");
            T.Throws<InvalidDataException>(() => OutfitRefused.Read(new OutfitRefused { Outfit = "Hope" }.Write()), "nothing refused");
            T.Throws<InvalidDataException>(() => OutfitRefused.Read(new byte[] { 1, 65, 4 }), "unknown work");
            T.Throws<InvalidDataException>(() => OutfitRefused.Read(new OutfitRefused { Outfit = new string('a', 65), Upgrade = true }.Write()), "a name too long");
        }

        [Test]
        private static void TheStartingRelicStaysInARun()
        {
            var known = new LoadoutClaim();
            PlayerConfig With(string relic) { var claim = Claim("A"); claim.Relic = relic; return claim; }
            Believed(known, With("R1"), "the first", inRun: false);
            Believed(known, With("R2"), "another", inRun: false);
            Believed(known, With("R3"), "still on its way when the run began");
            Believed(known, With(""), "not known there");
            Believed(known, With("R3"), "the same");
            Becomes("Hope|A|||||||R3", known, With("R4"), "a second change");
            Believed(known, With("R4"), "in the hub again", inRun: false);
            Believed(known, With("R5"), "and once more on its way");
            Believed(new LoadoutClaim(), With("R1"), "late joiner");
        }
    }
}
