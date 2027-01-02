using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CastLedgerTests
    {
        private static readonly HashSet<string> Active = new HashSet<string>(), Pooled = new HashSet<string>();

        private static CastLedger<string> New()
        {
            Active.Clear();
            Pooled.Clear();
            return new CastLedger<string>(_ => false, Active.Contains, Pooled.Contains);
        }

        private static void ReadOffItsOwn(CastLedger<string> ledger, string maker)
        {
            ledger.Note(maker + "'s own", 1, "2/a", 50, 1, 10f);
            ledger.MakerRead(maker, maker + "'s own", 10f);
        }

        private static string Goes(CastLedger<string> ledger, ushort press, float now) => string.Join(",", ledger.Refuse(1, "2/a", press, now).ToArray());

        [Test]
        private static void OneOfAPoolThatComesRoundAgainHasBeenShownSinceThen()
        {
            var ledger = New();
            Pooled.Add("strike");
            ledger.Note("strike", 1, "2/a", 50, 1, 10f);
            ledger.Note("strike", 1, "2/a", 50, 1, 11.5f);
            T.Check(ledger.TryGet("strike", out _, out _, out float at) && at == 11.5f, "from its use now, not from the first");
            ledger.Note("aura", 1, "2/a", 50, 1, 10f);
            ledger.Note("aura", 1, "2/a", 50, 1, 11.5f);
            T.Check(ledger.TryGet("aura", out _, out _, out at) && at == 10f, "one that is not of a pool has been there all along");
        }

        [Test]
        private static void OneThatCannotBeEndedStopsNeitherTheOthersNorTheCaller()
        {
            var ended = new List<string>();
            var faults = new List<string>();
            var late = new List<string> { "first", "broken", "last" };
            CastLedger<string>.EndAll(late, it =>
            {
                if (it == "broken") throw new System.InvalidOperationException("no");
                ended.Add(it);
                if (it == "first") late.Add("made as the first ended");
            }, e => faults.Add(e.Message));
            T.Equal("first,last,made as the first ended", string.Join(",", ended.ToArray()), "all but the broken one");
            T.Check(faults.Count == 1 && late.Count == 0, "told once, and nothing is left to fail again");
        }

        [Test]
        private static void WhatWasReadOffAPooledMakerIsForgottenWhatItWasGivenStays()
        {
            var ledger = New();
            ReadOffItsOwn(ledger, "pull");
            ledger.ForgetRead("pull");
            T.Check(!ledger.TryMaker("pull", out _, out _, out _, out _), "read before, not now");
            ledger.Maker("meteor", 1, "2/a", 50, 1, 10f);
            ledger.ForgetRead("meteor");
            T.Check(ledger.TryMaker("meteor", out _, out _, out ushort press, out _) && press == 50, "given as it was made");
            ReadOffItsOwn(ledger, "both");
            ledger.Maker("both", 1, "2/a", 60, 1, 11f);
            ledger.ForgetRead("both");
            T.Check(ledger.TryMaker("both", out _, out _, out press, out _) && press == 60, "given since");
        }

        [Test]
        private static void MakersThatAreGoneDoNotPileUp()
        {
            var gone = new HashSet<object>();
            var ledger = new CastLedger<string>(_ => true, _ => false, _ => false, gone.Contains);
            ledger.Maker("finished", 1, "2/a", 50, 1, 0f);
            ledger.Maker("at work", 1, "2/a", 50, 1, 0f);
            gone.Add("finished");
            for (int i = 0; i < 600; i++) ledger.Note("shot " + i, 1, "2/a", 50, 1, i);
            T.Check(!ledger.TryMaker("finished", out _, out _, out _, out _), "gone with the next clearing out");
            T.Check(ledger.TryMaker("at work", out _, out _, out _, out _), "the other stays");
            ledger.ForgetMaker("at work");
            T.Check(!ledger.TryMaker("at work", out _, out _, out _, out _), "a coroutine that has run out");
        }

        [Test]
        private static void TheLaterCastsOfAPressGoOnlyWhenNoneOfItsCastsWasTheHosts()
        {
            var ledger = New();
            ledger.Note("first nova", 1, "2/a", 50, 1, 10f, true);
            ledger.Note("second nova", 1, "2/a", 50, 2, 10.3f, true);
            ledger.Maker("ward of the second", 1, "2/a", 50, 2, 10.3f);
            T.Equal("first nova", Goes(ledger, 50, 10.4f), "at first");
            T.Check(!ledger.NoteBy("pulse", "ward of the second", 10.5f), "its wave stays as well");
            T.Equal("first nova,second nova,pulse", string.Join(",", ledger.Refuse(1, "2/a", 50, 11f, true).ToArray()), "the host cast none");
            T.Check(ledger.NoteBy("third wave", "ward of the second", 11.5f), "also what is made after that word");
        }

        // A plain Chaos Clone Dash has its slash too; only the clones go.
        [Test]
        private static void WhatTheHostsPlainDashHasTooStays()
        {
            var ledger = New();
            ledger.Note("slash", 1, "2/a", 50, 1, 10f);
            ledger.Note("clone", 1, "2/a", 50, 1, 10f);
            ledger.Keep("slash");
            ledger.Keep("of nobody");
            T.Equal("clone", Goes(ledger, 50, 10.05f), "goes");
            T.Check(!ledger.Note("slash", 1, "2/a", 50, 1, 10.06f), "nor later");
        }

        [Test]
        private static void WhatTheRefusedPressMadeGoes()
        {
            var ledger = New();
            T.Check(!ledger.Note("shot", 1, "2/a", 50, 1, 10f), "not refused yet");
            ledger.Note("wave", 1, "2/a", 50, 1, 10.1f);
            ledger.Note("another wizard's", 0, "2/a", 50, 1, 10.1f);
            ledger.Note("another arcana's", 1, "3/b", 50, 1, 10.1f);
            T.Equal("shot,wave", Goes(ledger, 50, 10.2f), "its own");
            T.Check(ledger.Note("made later", 1, "2/a", 50, 1, 11f), "what it makes after the refusal goes too");
            T.Check(!ledger.Note("made much later", 1, "2/a", 50, 1, 20f), "but not for good");
        }

        [Test]
        private static void WhatTheWizardItselfMakesIsOfThePresentCast()
        {
            var ledger = New();
            ledger.Note("earlier", 1, "2/a", 40, 1, 10f);
            ledger.Note("made by the wizard's code", 1, "2/a", 50, 1, 10.5f, true);
            ledger.Note("made by some thing", 1, "2/a", 50, 1, 10.6f);
            T.Equal("made by the wizard's code", Goes(ledger, 50, 10.7f), "only what is certain, and never the earlier one's");

            ledger = New();
            Pooled.Add("pooled");
            ledger.Note("pooled", 1, "2/a", 40, 1, 10f);
            ledger.Note("pooled", 1, "2/a", 50, 1, 10.5f, true);
            ledger.Note("a second cast of one press", 1, "2/a", 50, 2, 10.5f, true);
            T.Equal("pooled", Goes(ledger, 50, 10.7f), "handed out again to this cast; a second cast may be the host's own");
        }

        [Test]
        private static void WhatAThingMakesIsOfItsOwnCast()
        {
            var ledger = New();
            object sentry = new object(), unknown = new object();
            ledger.Maker(sentry, 1, "2/a", 40, 1, 10f);
            T.Check(!ledger.NoteBy("arrow 1", sentry, 10f), "not refused");
            // Quiet for longer than OthersSec, then a second press, which the host refuses (REVIEW-450, M1).
            T.Check(!ledger.NoteBy("arrow 2", sentry, 13.5f), "of the first cast");
            T.Equal("", Goes(ledger, 50, 13.6f), "nothing goes");
            T.Check(!ledger.NoteBy("arrow 3", sentry, 13.7f), "nor after the refusal");
            T.Equal("arrow 1,arrow 2,arrow 3", Goes(ledger, 40, 13.8f), "they go with the sentry's own press");
            T.Check(ledger.NoteBy("arrow 4", sentry, 14f), "and what it still makes then");

            ledger = New();
            ledger.Maker("first", 1, "2/a", 40, 1, 10f);
            ledger.Note("plain", 1, "2/a", 40, 1, 10f);
            ledger.Maker("clone", 1, "2/a", 50, 1, 10.5f);
            ledger.NoteBy("its strike", "clone", 10.6f);
            T.Equal("its strike", Goes(ledger, 50, 10.7f), "however close the cast before was");

            ledger = New();
            ledger.Note("pooled burst", 1, "2/a", 50, 1, 10f);
            T.Check(!ledger.NoteBy("pooled burst", unknown, 11f), "a maker that is not known");
            T.Equal("", Goes(ledger, 50, 11.1f), "leaves it standing, whatever it was before");

            ledger = New();
            Pooled.Add("sword");
            Goes(ledger, 50, 10f);
            T.Check(ledger.Note("sword", 1, "2/a", 50, 1, 10.1f), "made after the refusal");
            T.Check(ledger.Note("sword", 1, "2/a", 50, 1, 10.2f), "and again as it comes round in the pool");
        }

        [Test]
        private static void WhatAHostsCastMadeStays()
        {
            var ledger = New();
            ledger.Note("earlier", 1, "2/a", 40, 1, 10f);
            ledger.Note("may be the earlier one's", 1, "2/a", 50, 1, 11.5f);
            T.Equal("", Goes(ledger, 50, 11.6f), "another cast of the arcana was here a moment ago");

            ledger = New();
            ledger.Note("minion", 1, "2/a", 40, 1, 10f);
            Active.Add("minion");
            ledger.Note("its new shot", 1, "2/a", 50, 1, 60f);
            T.Equal("", Goes(ledger, 50, 60.1f), "an earlier cast's thing is still at work");

            ledger = New();
            ledger.Note("minion", 1, "2/a", 40, 1, 10f);
            ledger.Note("minion", 1, "2/a", 50, 1, 60f);
            T.Equal("", Goes(ledger, 50, 60.1f), "used again: it is what it was");
            T.Equal("", Goes(ledger, 40, 60.2f), "and cannot be told any more");

            ledger = New();
            ledger.Note("repeat of a held button", 1, "2/a", 50, 2, 10f);
            T.Equal("", Goes(ledger, 50, 10.1f), "the host can have cast with the same press");
        }

        // fault-dropout-on-purchase 2027-01-02_12-12-21, 83.7 s: Fire Arc was refused, and the arcs of a relic went with it.
        [Test]
        private static void WhatARelicMakesUnderTheNameOfARefusedArcanaStays()
        {
            var ledger = New();
            ledger.Note("arc", 1, "2/a", 3523, 1, 10f);
            T.Check(Goes(ledger, 3523, 10.1f) == "arc", "the refused cast's own goes");
            T.Check(ledger.Note("its late one", 1, "2/a", 3523, 1, 11.5f, true), "and what it still makes");
            ledger.NoteLent("relic's", 1, 11.5f);
            T.Check(!ledger.TryGet("relic's", out _, out _, out _) && !ledger.TryCast("relic's", out _, out _, out _, out _), "the relic's is of no cast");
            T.Check(!ledger.Note("relic's", 1, "2/a", 3523, 1, 11.6f, true), "also when it is given its name once more");
            ledger.MakerRead("what it makes", "relic's", 11.7f);
            T.Check(!ledger.NoteBy("burst", "what it makes", 11.8f), "nor is what it makes in turn");
            T.Check(Goes(ledger, 3523, 11.9f).IndexOf("relic", System.StringComparison.Ordinal) < 0, "a second word of the refusal leaves it too");
            ledger.NoteLent("relic's second", 1, 14f);
            ledger.Note("next", 1, "2/a", 3600, 1, 14.1f);
            T.Check(Goes(ledger, 3600, 14.2f) == "next", "and it keeps no other cast's thing here");
        }

        [Test]
        private static void AnotherArcanaThatWasThereBeforeIsNothingToIt()
        {
            var ledger = New();
            ledger.Note("the old arcana's, still at work", 1, "2/a", 40, 1, 10f);
            Active.Add("the old arcana's, still at work");
            ledger.Note("the new one's", 1, "2/b", 50, 1, 10.5f);
            T.Equal("the new one's", string.Join(",", ledger.Refuse(1, "2/b", 50, 10.6f).ToArray()), "goes");
            T.Check(ledger.TryCast("the new one's", out int slot, out string arcana, out ushort press, out int number)
                && slot == 1 && arcana == "2/b" && press == 50 && number == 1, "what it makes without a name is of the same cast");
        }

        [Test]
        private static void OneOfAPoolIsNewEachTime()
        {
            var ledger = New();
            Pooled.Add("pooled");
            ledger.Note("pooled", 1, "2/a", 40, 1, 10f);
            ledger.Note("pooled", 1, "2/a", 50, 1, 60f);
            T.Equal("pooled", Goes(ledger, 50, 60.1f), "it belongs to the later press");
        }

        private static string MadeBy(CastLedger<string> ledger, object root, float since = float.MinValue)
        {
            var all = ledger.MadeBy(root, since);
            all.Sort(System.StringComparer.Ordinal);
            return string.Join(",", all.ToArray());
        }

        // moments-random 2026-12-28_22-25-18, 132.2 s: the shot of a Flak Field went, its field stayed and struck.
        [Test]
        private static void WhatAShotHadMadeGoesWithItAndNothingElseOfTheCast()
        {
            var ledger = New();
            ledger.Note("shot 1", 1, "2/a", 50, 1, 10f);
            ledger.Note("shot 2", 1, "2/a", 50, 1, 10f);
            ledger.MakerRead("one", "shot 1", 10f);
            ledger.MakerRead("two", "shot 2", 10f);
            ledger.NoteBy("field 1", "one", 10.1f);
            ledger.NoteBy("field 2", "two", 10.1f);
            ledger.MakerRead("field one", "field 1", 10.1f);
            ledger.NoteBy("burst 1", "field one", 10.2f);
            T.Equal("burst 1,field 1", MadeBy(ledger, "one"), "its field, and what that made");
            T.Equal("field 2", MadeBy(ledger, "two"), "the other's");
            T.Equal("", MadeBy(ledger, "three"), "one that made nothing");
        }

        [Test]
        private static void OneThatNamesItsOwnAttackAnewStillComesFromItsMaker()
        {
            var ledger = New();
            Pooled.Add("field's own");
            ledger.Note("shot's own", 1, "2/a", 50, 1, 10f);
            ledger.MakerRead("shot", "shot's own", 10f);
            ledger.NoteBy("field's own", "shot", 10.1f);
            ledger.MakerRead("field", "field's own", 10.1f);
            ledger.NoteBy("field's own", "field", 10.2f);
            ledger.MakerRead("field", "field's own", 10.2f);
            ledger.NoteBy("burst", "field", 10.3f);
            T.Equal("burst,field's own", MadeBy(ledger, "shot"), "all of it");
        }

        [Test]
        private static void OneOfAPoolAnswersOnlyForWhatItMadeSinceItFlew()
        {
            var ledger = New();
            ledger.Maker("shot", 1, "2/a", 50, 1, 10f);
            ledger.NoteBy("of the first flight", "shot", 10.1f);
            ledger.NoteBy("of the second", "shot", 11.1f);
            T.Equal("of the second", MadeBy(ledger, "shot", 11f), "the host made the first one");
        }

        [Test]
        private static void WhatALaterCastMadeIsKnownWhenItGoes()
        {
            var ledger = New();
            ledger.Note("of the second cast", 1, "2/a", 50, 2, 10f);
            T.Equal("of the second cast", string.Join(",", ledger.Refuse(1, "2/a", 50, 10.1f, true).ToArray()), "goes");
            T.Check(ledger.TryGet("of the second cast", out int slot, out string arcana, out _) && slot == 1 && arcana == "2/a", "whose it is: without that nothing ended it");
        }

        [Test]
        private static void ACastUnderTheNameOfOneThatNeverWasKeepsWhatItMakes()
        {
            var ledger = New();
            ledger.Note("orb of the refused one", 1, "0/a", 50, 1, 10f);
            ledger.Maker("old maker", 1, "0/a", 50, 1, 10f);
            T.Equal(1, ledger.Refuse(1, "0/a", 50, 10.1f).Count, "the orb goes");
            ledger.NamedAgain(1, "0/a", 50, 1);
            T.Check(!ledger.Note("orb of the next", 1, "0/a", 50, 1, 10.5f), "the refusal was of the other one");
            T.Check(ledger.TryMaker("old maker", out _, out _, out ushort press, out int number) && ledger.Note("late orb", 1, "0/a", press, number, 10.6f), "what the refused one still makes goes");
            T.Equal(1, ledger.Refuse(1, "0/a", 50, 10.7f).Count, "the next one can be refused as well");
        }
    }
}
