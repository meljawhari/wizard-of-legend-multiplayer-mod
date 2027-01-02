// Which shots of a wizard that has fallen go out again.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class UnfiredShotsTests
    {
        [Test]
        private static void ShotsOfLaterCastsGoWithTheSecondWordOnly()
        {
            var shots = new UnfiredShots<string>();
            shots.Fired("first", 2, -1, 1, 50, 1f, new CastId { Skill = 2, Press = 50, Number = 1 });
            shots.Fired("second", 2, -1, 1, 50, 1.3f, new CastId { Skill = 2, Press = 50, Number = 2 });
            T.Equal("first", string.Join(",", shots.OfPress(2, 50, 1.4f).ToArray()), "at first");
            T.Equal("second", string.Join(",", shots.OfPress(2, 50, 2f, true).ToArray()), "the host cast none");
        }

        // A dash that a held button began a second time, with the same press: the host's word is of one of the two.
        [Test]
        private static void WhatADashLeftGoesByItsVeryCast()
        {
            CastId Of(byte number) => new CastId { Skill = 1, Press = 50, Number = number };
            var things = new UnfiredShots<string>();
            foreach (byte number in new byte[] { 1, 2 })
                foreach (string kind in new[] { "wall", "burst" }) things.Fired(kind + number, 1, -1, 0, 0, 1f, Of(number), UnfiredShots<string>.OfARelic);
            T.Equal("none", things.FindOfCast(Of(1), 1.1f, one => one == "nothing of it") ?? "none", "found only what is asked for");
            T.Equal("wall1", things.FindOfCast(Of(1), 1.1f, one => one == "wall1") ?? "none", "and it stays in the list: it is taken below");
            T.Equal("none", things.FindOfCast(Of(1), 9f, one => one == "wall1") ?? "none", "not one too old");
            string Bursts(CastId cast, float now) => string.Join(",", things.OfCast(cast, now, one => one.StartsWith("burst")).ToArray());
            T.Equal("", Bursts(default(CastId), 1.1f), "no cast is known");
            T.Equal("burst2", Bursts(Of(2), 1.1f), "the second one, and not its wall");
            T.Equal("", Bursts(Of(2), 1.1f), "only once");
            T.Equal("burst1", Bursts(Of(1), 1.1f), "the first one is still there");
            T.Equal("wall1", string.Join(",", things.OfCast(Of(1), 1.1f, one => true).ToArray()), "and its wall");
            T.Equal("", string.Join(",", things.OfCast(Of(2), 9f, one => true).ToArray()), "too long ago");
        }

        // moments-4 2026-12-28_13-43-03, shot.strike-1.death.guest: a friend's screen that never showed the cast began no cooldown.
        [Test]
        private static void ACastThatDeathCutIsPaidForOnceWhereItWasNeverShown()
        {
            CastId Of(ushort press, byte number, int skill = 2) => new CastId { Skill = skill, Press = press, Number = number };
            T.Check(new PaidCasts().Owes(Of(50, 1), default(CastId)) && new PaidCasts().Owes(Of(50, 1), Of(40, 1)), "never shown, or only the one before");
            T.Check(!new PaidCasts().Owes(Of(50, 1), Of(50, 1)) && !new PaidCasts().Owes(Of(50, 1), Of(50, 2)), "shown, and the next one too");
            T.Check(!new PaidCasts().Owes(default(CastId), Of(40, 1)), "no cast was cut");
            var paid = new PaidCasts();
            T.Check(paid.Owes(Of(50, 1), Of(40, 1)) && !paid.Owes(Of(50, 1), Of(40, 1)), "told twice, paid once");
            T.Check(paid.Owes(Of(60, 1), Of(40, 1)) && paid.Owes(Of(60, 1, 3), default(CastId)), "the next death, another arcana");
        }

        // moments-2 2026-12-28_13-30-48, 97.4 s: the copy had begun the second cast when the news came that the first was cut.
        [Test]
        private static void WhichCastComesAfterTheOther()
        {
            CastId Of(ushort press, byte number, int skill = 2) => new CastId { Skill = skill, Press = press, Number = number };
            T.Check(Of(50, 2).ComesAfter(Of(50, 1)) && !Of(50, 1).ComesAfter(Of(50, 2)) && !Of(50, 1).ComesAfter(Of(50, 1)), "with the same press");
            T.Check(Of(60, 1).ComesAfter(Of(50, 3)) && !Of(50, 3).ComesAfter(Of(60, 1)), "with a later one");
            T.Check(Of(3, 1).ComesAfter(Of(65530, 1)), "the numbers start over");
            T.Check(!Of(60, 1).ComesAfter(Of(50, 1, 3)) && !Of(60, 1).ComesAfter(Of(0, 1)) && !Of(0, 1).ComesAfter(Of(50, 1)), "another button, or not known");
        }

        // versus-match-chaos 2027-01-01_22-02-21, 196.1 s: the copy had struck its first swing, and the host's wizard was hit in its third. The second was never seen.
        [Test]
        private static void ACopyOwesTheSwingsThatTheHostsHadStruck()
        {
            CastId Of(byte number, ushort press = 8145, int skill = 0) => new CastId { Skill = skill, Press = press, Number = number };
            T.Check(Of(1).OwesNext(Of(3), false), "the second one, which the host's had struck before it began the third");
            T.Check(!Of(2).OwesNext(Of(3), false), "not the third, which the blow cut before it struck");
            T.Check(Of(2).OwesNext(Of(3), true) && Of(1).OwesNext(Of(2), true), "but if that one had struck too");
            T.Check(!Of(3).OwesNext(Of(3), true) && !Of(4).OwesNext(Of(3), true) && !Of(4).OwesNext(Of(3), false), "none beyond the one that was cut");
            T.Check(!Of(1).OwesNext(Of(3, 8200), true) && !Of(1).OwesNext(Of(3, 8145, 2), true) && !Of(0).OwesNext(Of(3, 0), true), "another press, another button, or not known");
            T.Check(!Of(255).OwesNext(Of(1), false) && Of(255).OwesNext(Of(1), true) && Of(254).OwesNext(Of(1), false), "the numbers start over after 255 and leave out 0");
        }

        [Test]
        private static void ShotsThatWentWithTheirFloorAreForgotten()
        {
            var shots = new UnfiredShots<string>();
            var cast = new CastId { Skill = 2, Press = 50, Number = 1 };
            shots.Fired("gone", 2, -1, 1, 50, 1f, cast);
            shots.Fired("here", 2, -1, 1, 50, 1f, cast, 1);
            shots.Forget(shot => shot == "gone");
            T.Equal("here", string.Join(",", shots.OfPress(2, 50, 1.1f).ToArray()), "only the one that is still there");
        }

        // memory-rounds 2026-12-30_06-29-40: the shots of wizards that never fired again kept those wizards in memory.
        [Test]
        private static void OldShotsAreForgottenWithoutANewOne()
        {
            var shots = new UnfiredShots<string>();
            var cast = new CastId { Skill = 2, Press = 50, Number = 1 };
            shots.Fired("old", 2, -1, 1, 50, 1f, cast);
            shots.Fired("new", 2, -1, 1, 50, 2.5f, cast, 1);
            shots.ForgetOld(2.9f);
            T.Equal(2, shots.Count, "both can still be taken back");
            shots.ForgetOld(3.1f);
            T.Equal(1, shots.Count, "the old one is let go of");
            T.Equal("new", string.Join(",", shots.OfPress(2, 50, 3.1f).ToArray()), "and the new one is still there");
        }

        [Test]
        private static void AskingAgainForARefusedPressMakesNothing()
        {
            var shots = new UnfiredShots<string>();
            var cast = new CastId { Skill = 2, Press = 50, Number = 1 };
            shots.Fired("wave", 2, -1, 1, 50, 1f, cast);
            shots.Fired("other", 2, -1, 1, 60, 1f, new CastId { Skill = 2, Press = 60, Number = 1 });
            T.Equal("wave", string.Join(",", shots.OfPress(2, 50, 1.1f).ToArray()), "found once");
            shots.OfPress(2, 50, 1.1f);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            int found = 0;
            for (int i = 0; i < 1000; i++) found += shots.OfPress(2, 50, 1.2f).Count;
            T.Equal(0L, System.GC.GetAllocatedBytesForCurrentThread() - before, "bytes in 1000 frames");
            T.Equal(0, found, "nothing twice");
        }

        // A signature that makes a thing a frame: with room for 24 its first ones were forgotten before the host's word came, and stayed.
        [Test]
        private static void AllOfALongCastGoIfThereIsRoomForThem()
        {
            var cast = new CastId { Skill = 2, Press = 50, Number = 1 };
            foreach (int room in new[] { 24, 256 })
            {
                var made = new UnfiredShots<string>(room);
                for (int i = 0; i < 100; i++) made.Fired("rain" + i, 2, -1, 0, 0, 1f + i / 100f, cast);
                T.Equal(System.Math.Min(room, 100), made.OfPress(2, 50, 2f).Count, "taken back with room for " + room);
            }
        }

        // The signature of Sonic Boom: twelve times three. The host's was cut after the first three, and the word came when the last ones had left here.
        [Test]
        private static void EveryShotOfASignatureBeyondTheCutGoes()
        {
            var cast = new CastId { Skill = 2, Press = 50, Number = 1 };
            var shots = new UnfiredShots<string>(); // as LateShots makes it
            for (int i = 0; i < 36; i++) shots.Fired("boom" + i, 2, -1, 40, 50, 1f + i / 3 * 0.05f, cast, i);
            T.Equal(33, shots.BeyondTheCut(cast, 3, 1.6f).Count, "taken back");
        }

        private static string After(UnfiredShots<string> shots, ushort met, bool own, int chargesThere, float now = 1f) =>
            string.Join(",", shots.NotOnTheHost(met, own, _ => chargesThere, now).ToArray());

        // Four charges, one shot every six inputs; pressed at input "press".
        private static UnfiredShots<string> Volley(ushort press)
        {
            var shots = new UnfiredShots<string>();
            for (int i = 0; i < 4; i++) shots.Fired("arc" + (i + 1), 0, 3 - i, unchecked((ushort)(press + 4 + 6 * i)), press, 1f);
            return shots;
        }

        // fault-jitter-50 2026-12-27_10-38-47_L4, 99.5 s: the host's wizard fell 107 ms after its first shot, just before the second.
        [Test]
        private static void TheShotsOfAVolleyThatTheHostStillHadGoOut()
        {
            T.Equal("arc2,arc3,arc4", After(Volley(100), 109, false, 3), "a copy");
            T.Equal("arc2,arc3,arc4", After(Volley(100), 109, true, 3), "the own wizard");
            T.Equal("arc2,arc3,arc4", After(Volley(65530), 3, false, 3), "the numbers wrap");
            T.Equal("", After(Volley(100), 125, false, 0), "all fired there too");
            T.Equal("arc1,arc2,arc3,arc4", After(Volley(100), 103, false, 4), "none fired there");
        }

        [Test]
        private static void AChargeThatCameBackLaterSaysNothing()
        {
            T.Equal("", After(Volley(100), 140, false, 4), "long after the shots");
        }

        [Test]
        private static void OnlyWhatTheHostCannotHaveFired()
        {
            UnfiredShots<string> One(ushort input, ushort press)
            {
                var shots = new UnfiredShots<string>();
                shots.Fired("ball", 2, -1, input, press, 1f);
                return shots;
            }
            T.Equal("ball", After(One(120, 110), 109, false, 9), "the press came after the fall");
            T.Equal("", After(One(120, 110), 110, false, 9), "a copy fires late: the host's may have fired it");
            T.Equal("ball", After(One(120, 110), 110, true, 9), "the own wizard is never late");
            T.Equal("", After(One(116, 110), 110, true, 9), "nearly the same moment");
            T.Equal("", After(One(120, 0), 110, false, 9), "a press nobody knows");
            T.Equal("", After(One(120, 110), 109, true, 9, now: 3.5f), "long ago");
        }

        private static CastId Cast(int skill, int press, int number) => new CastId { Skill = skill, Press = (ushort)press, Number = (byte)number };

        // A blow that does not kill: the host says which cast it cut short, and how many shots that had made.
        [Test]
        private static void ABlowTakesBackTheShotsBeyondTheHosts()
        {
            UnfiredShots<string> Two()
            {
                var shots = new UnfiredShots<string>();
                var made = new ShotsOfCast();
                foreach (var cast in new[] { Cast(3, 90, 1), Cast(3, 100, 1) })
                    for (int i = 0; i < 4; i++) shots.Fired($"{cast.Press}-{i + 1}", 3, 3 - i, (ushort)(cast.Press + 6 * i), cast.Press, 1f, cast, made.Next(cast));
                return shots;
            }
            string Cut(UnfiredShots<string> shots, CastId cast, int made, float now = 1.2f) => string.Join(",", shots.BeyondTheCut(cast, made, now).ToArray());
            T.Equal("100-2,100-3,100-4", Cut(Two(), Cast(3, 100, 1), 1), "one there");
            T.Equal("90-3,90-4", Cut(Two(), Cast(3, 90, 1), 2), "a late word about the volley before");
            T.Equal("100-1,100-2,100-3,100-4", Cut(Two(), Cast(3, 100, 1), 0), "hit before the first");
            T.Equal("", Cut(Two(), Cast(3, 100, 1), 4), "all there");
            T.Equal("", Cut(Two(), Cast(3, 100, 2), 0), "the next cast of the same press, not begun here");
            T.Equal("", Cut(Two(), Cast(2, 100, 1), 0), "another arcana");
            T.Equal("", Cut(Two(), Cast(3, 0, 1), 0), "a press nobody knows");
            T.Equal("", Cut(Two(), Cast(3, 100, 1), 0, 3.5f), "long ago");
            var shots = Two();
            Cut(shots, Cast(3, 100, 1), 1);
            T.Equal("", Cut(shots, Cast(3, 100, 1), 1), "each only once");
            T.Equal("90-1,90-2,90-3,90-4,100-1", After(shots, 80, true, 0), "the others are still known when the wizard falls");
        }

        // The ring of a Bubble Dash, cut-place 2026-12-29_15-07-53: the host's word counts the bubbles on the way alone.
        [Test]
        private static void WhatACastLeavesAtItsEndIsNoneOfItsSteps()
        {
            var shots = new UnfiredShots<string>();
            var cast = Cast(1, 100, 1);
            for (int i = 0; i < 5; i++) shots.Fired("way" + i, 1, -1, 100, 100, 1f, cast, i);
            shots.Fired("ring", 1, -1, 100, 100, 1f, cast, UnfiredShots<string>.OfItsEnd);
            T.Equal("way4", string.Join(",", shots.BeyondTheCut(cast, 4, 1.1f).ToArray()), "one too many on the way, and the ring stays");
            T.Equal("way0,way1,way2,way3", string.Join(",", shots.BeyondTheCut(cast, 0, 1.1f, false, false).ToArray()), "cut before the first bubble: the host's left its ring");
            T.Equal("ring", string.Join(",", shots.OfPress(1, 100, 1.1f).ToArray()), "never cast there: nothing stays");
        }

        [Test]
        private static void ShotsAreCountedForEachCast()
        {
            var made = new ShotsOfCast();
            T.Equal(0, made.MadeBy(Cast(0, 5, 1)), "none yet");
            T.Equal(0, made.Next(Cast(0, 5, 1)), "the first");
            T.Equal(1, made.Next(Cast(0, 5, 1)), "the second");
            T.Equal(2, made.MadeBy(Cast(0, 5, 1)), "made");
            T.Equal(0, made.MadeBy(Cast(0, 5, 2)), "the key is held: the next cast has made none");
            T.Equal(0, made.Next(Cast(0, 5, 2)), "its first");
            T.Equal(0, made.MadeBy(Cast(0, 5, 1)), "over");
            T.Check(!new CastId().IsKnown && made.MadeBy(new CastId()) == 0, "no cast");
        }

        // The great Ice Lance makes five lances from one side to the other and lets them go from the middle. Ice or a fall takes only those that still wait.
        [Test]
        private static void LancesAreKnownByTheOrderInWhichTheyLeave()
        {
            var order = new[] { 2, 1, 3, 0, 4 };
            for (int thrown = 0; thrown <= order.Length; thrown++)
            {
                var guest = new UnfiredShots<string>();
                var count = new ShotsOfCast();
                var cast = Cast(2, 100, 1);
                for (int i = 0; i < order.Length; i++)
                    guest.Fired("lance" + i, 2, -1, 101, 100, 1f, cast, UnfiredShots<string>.PlaceIn(order, count.Next(cast)));
                int told = count.LeftBy(cast, order.Length - thrown); // the host's still holds the others
                T.Equal(thrown, told, "so many have left the host's hand");
                var beyond = guest.BeyondTheCut(cast, told, 1.1f);
                beyond.Sort();
                var wanted = new System.Collections.Generic.List<string>();
                for (int i = thrown; i < order.Length; i++) wanted.Add("lance" + order[i]);
                wanted.Sort();
                T.Equal(string.Join(",", wanted.ToArray()), string.Join(",", beyond.ToArray()), $"{thrown} thrown on the host: the others go");
            }
            T.Equal(5, UnfiredShots<string>.PlaceIn(order, 5), "the big one comes after them all");
        }

        // moments-3 2026-12-29_11-49-36, 81.0 s: the host's wizard was hit with the fire ball still in its hand, and the guest had thrown its own.
        [Test]
        private static void AShotThatNeverLeftTheHandIsNotToldAsMade()
        {
            foreach (var (made, dropped, held, left) in new[] { (1, 1, 0, 0), (1, 0, 0, 1), (1, 0, 1, 0), (3, 1, 0, 2), (0, 1, 0, 0), (1, 1, 1, 0) })
            {
                var count = new ShotsOfCast();
                var shots = new UnfiredShots<string>();
                var cast = Cast(2, 100, 1);
                for (int i = 0; i < made; i++) shots.Fired("ball" + i, 2, -1, 101, 100, 1f, cast, count.Next(cast));
                count.Drop(cast, dropped);
                T.Equal(left, count.LeftBy(cast, held), $"{made} made, {dropped} dropped, {held} still held");
                T.Equal(made, count.MadeBy(cast), "the count of those made stays");
                T.Equal(made - left, shots.BeyondTheCut(cast, count.LeftBy(cast, held), 1.1f).Count, "so many go out on the guest");
            }
            var next = new ShotsOfCast();
            next.Next(Cast(2, 100, 1));
            next.Drop(Cast(2, 100, 1), 1);
            next.Next(Cast(2, 110, 1));
            T.Equal(1, next.LeftBy(Cast(2, 110, 1)), "the next cast has its own");
            next.Drop(Cast(2, 100, 1), 1);
            T.Equal(1, next.LeftBy(Cast(2, 110, 1)), "what an older one drops is not its");
            T.Equal(0, next.LeftBy(new CastId()), "no cast");
        }

        // versus-match-air 2026-12-27_21-32-54, 118.2 s: the host's wizard was hit before it threw its axe. Things that are no
        // projectile are kept apart from the shots, but the host's news has one number for both.
        [Test]
        private static void ThingsAndShotsOfACastShareItsCount()
        {
            var cast = Cast(2, 100, 1);
            foreach (var (there, shotsOut, thingsOut) in new[] { (0, "arrow", "axe,wave"), (1, "arrow", "wave"), (2, "", "wave"), (3, "", "") })
            {
                var shots = new UnfiredShots<string>();
                var things = new UnfiredShots<string>();
                var made = new ShotsOfCast();
                things.Fired("axe", 2, -1, 101, 100, 1f, cast, made.Next(cast));
                shots.Fired("arrow", 2, -1, 101, 100, 1f, cast, made.Next(cast));
                things.Fired("wave", 2, -1, 101, 100, 1f, cast, made.Next(cast));
                T.Equal(shotsOut, string.Join(",", shots.BeyondTheCut(cast, there, 1.1f).ToArray()), $"shots, the host had made {there}");
                T.Equal(thingsOut, string.Join(",", things.BeyondTheCut(cast, there, 1.1f).ToArray()), $"things, the host had made {there}");
            }
        }

        // relics-duel-7 2026-12-28_03-51-27, 39.5 s: the relic's two fire arcs and its twister came with a strike that the host's wizard never made.
        [Test]
        private static void WhatARelicAddsToAStrikeGoesOutWithIt()
        {
            UnfiredShots<string> Strike()
            {
                var shots = new UnfiredShots<string>();
                shots.Fired("slash", 0, -1, 101, 100, 1f, Cast(0, 100, 1), 0);
                foreach (string added in new[] { "arc", "twister" }) shots.Fired(added, 0, -1, 101, 100, 1f, Cast(0, 100, 1), UnfiredShots<string>.OfARelic);
                shots.Fired("later arc", 0, -1, 110, 100, 1.1f, Cast(0, 100, 2), UnfiredShots<string>.OfARelic);
                return shots;
            }
            string Cut(int made, bool acted, bool andLater, int press = 100) =>
                string.Join(",", Strike().BeyondTheCut(Cast(0, press, 1), made, 1.2f, andLater, acted).ToArray());
            T.Equal("slash,arc,twister", Cut(0, false, false), "hit before it struck");
            T.Equal("", Cut(1, true, false), "hit after it");
            T.Equal("slash", Cut(0, true, false), "it had struck, and something else of it is missing there");
            T.Equal("slash,arc,twister,later arc", Cut(0, false, true), "with the next strike of the held button");
            T.Equal("later arc", Cut(1, true, true), "only the next one was too many");
            T.Equal("", Cut(0, false, false, 90), "another cast");
        }

        // moments-3 2026-12-29_03-25-04, 83.7 s: the host's wizard was hit before its dragon was there, the guests' dragons came down.
        [Test]
        private static void ABuffEndsOnlyIfTheCutCastBeganItHere()
        {
            var cast = new CastId { Skill = 3, Press = 700, Number = 1 };
            var next = new CastId { Skill = 3, Press = 701, Number = 1 };
            T.Check(new CutCast { Cast = cast }.EndsBuff(true, cast), "the host's was hit before it, and here it runs");
            T.Check(!new CutCast { Cast = cast, Fired = true }.EndsBuff(true, cast), "the host's has it too");
            T.Check(!new CutCast { Cast = cast }.EndsBuff(false, cast), "cut before it here too: what runs is of a cast before");
            T.Check(!new CutCast { Cast = cast }.EndsBuff(true, next), "of a later cast");
        }

        [Test]
        private static void OnlyACastThatMadeNothingGoesOutWhole()
        {
            bool Nothing(CastId cast, byte made = 0, bool fired = false) => new CutCast { Cast = cast, Made = made, Fired = fired }.MadeNothing;
            T.Equal(true, Nothing(Cast(3, 100, 1)), "hit before it did its work");
            T.Equal(false, Nothing(Cast(3, 100, 1), 1), "the dragon was there, though the cast had steps to go");
            T.Equal(false, Nothing(Cast(3, 100, 1), 0, true), "it had done its work");
            T.Equal(false, Nothing(Cast(3, 100, 1), WizardHit.GoesOn), "what it made goes on");
            T.Equal(false, Nothing(Cast(3, 100, 2)), "the first cast of this press was made");
            T.Equal(false, Nothing(Cast(3, 0, 1)), "a press nobody knows");
        }

        [Test]
        private static void OfEachStrikeItIsKnownThatItStruckNothing()
        {
            bool Nothing(byte number, byte made = 0, bool fired = false, ushort press = 100) => new CutCast { Cast = Cast(0, press, number), Made = made, Fired = fired }.StruckNothing;
            T.Equal(true, Nothing(1), "the first strike of the press");
            T.Equal(true, Nothing(3), "the third one of a held button");
            T.Equal(false, Nothing(3, 1), "its shot was there");
            T.Equal(false, Nothing(3, 0, true), "it had struck");
            T.Equal(false, Nothing(1, 0, false, 0), "a press nobody knows");
        }

        // soak-versus-4p 2026-12-30_08-25-10, 1290.8 s: the host's wizard still held its ball of water, and the guests had thrown theirs. 2026-12-29_22-02-09, 1749.6 s: it had no hammer yet.
        [Test]
        private static void WhatWasStillInTheHandIsToldFromWhatNeverWas()
        {
            var cast = Cast(2, 100, 1);
            string Out(int madeThere, int heldThere, int madeHere, bool never)
            {
                var there = new ShotsOfCast();
                for (int i = 0; i < madeThere; i++) there.Next(cast);
                int made = there.LeftBy(cast, heldThere), held = there.HeldBy(cast, heldThere);
                var here = new UnfiredShots<string>();
                for (int i = 0; i < madeHere; i++) here.Fired("shot " + i, 2, -1, 101, 100, 1f, cast, i);
                string beyond = string.Join(",", here.BeyondTheCut(cast, made + held, 1.1f).ToArray()), inHand = string.Join(",", here.BeyondTheCut(cast, made, 1.1f).ToArray());
                return never ? beyond : inHand;
            }
            T.Equal("", Out(1, 1, 1, true), "a ball in the hand there was there");
            T.Equal("shot 0", Out(1, 1, 1, false), "and ended in the hand");
            T.Equal("shot 0", Out(0, 0, 1, true), "no hammer there");
            T.Equal("", Out(0, 0, 1, false), "so none ended in the hand");
            T.Equal("shot 3", Out(3, 1, 4, true), "lances: two had left, one waited, and the fourth was never made");
            T.Equal("shot 2", Out(3, 1, 4, false), "the one that waited");
            T.Equal("", Out(2, 0, 2, true) + Out(2, 0, 2, false), "all had left");
            var dropped = new ShotsOfCast();
            dropped.Next(cast);
            dropped.Drop(cast, 1);
            T.Equal(1, dropped.HeldBy(cast), "dropped before the word was written");
            T.Equal(0, dropped.HeldBy(Cast(2, 101, 1)), "of another cast");
        }

        // The own wizard swings on until the news of the blow is here.
        [Test]
        private static void SwingsAfterTheBlowGoOutToo()
        {
            UnfiredShots<string> Swings()
            {
                var things = new UnfiredShots<string>();
                foreach (int number in new[] { 254, 255, 0, 1 }) things.Fired("swing" + number, 0, -1, 101, 100, 1f, Cast(0, 100, number));
                things.Fired("before", 0, -1, 90, 89, 1f, Cast(0, 89, 255));
                things.Fired("axe", 2, -1, 101, 100, 1f, Cast(2, 100, 255));
                return things;
            }
            string Cut(int made, bool andLater) => string.Join(",", Swings().BeyondTheCut(Cast(0, 100, 254), made, 1.1f, andLater).ToArray());
            T.Equal("swing255,swing1", Cut(1, true), "the host's had struck"); // number 0 is not known
            T.Equal("swing254,swing255,swing1", Cut(0, true), "it had not");
            T.Equal("swing254", Cut(0, false), "a copy of another player's wizard can only be behind");
        }

        [Test]
        private static void AShotCountsOnce()
        {
            var shots = Volley(100);
            After(shots, 109, true, 3);
            T.Equal("", After(shots, 109, true, 3), "forgotten with the fall");
            shots.Fired("arc", 0, 3, 200, 199, 1f);
            shots.Fired("arc", 0, 2, 206, 199, 1f);
            T.Equal("arc", After(shots, 198, true, 4), "the game uses its projectiles again");
        }

        [Test]
        private static void AShotThatAnotherWizardTookOverIsStillTheSame()
        {
            T.Equal(true, SameShot.IsStill(active: true, itsMakers: true, ofAPool: false), "it flies as it was thrown");
            T.Equal(true, SameShot.IsStill(true, false, false), "a magnetic sphere bent it, or a shield threw it back");
            T.Equal(true, SameShot.IsStill(true, true, true), "one of a pool, still its maker's");
            T.Equal(false, SameShot.IsStill(true, false, true), "one of a pool flies again for somebody else");
            T.Equal(false, SameShot.IsStill(false, true, false), "it has ended");
        }

        [Test]
        private static void ARefusedPressTakesOnlyWhatItsOwnFirstCastMade()
        {
            var made = new UnfiredShots<string>();
            CastId Of(int skill, ushort press, byte number) => new CastId { Skill = skill, Press = press, Number = number };
            made.Fired("channel", 1, -1, 0, 0, 1f, Of(1, 40, 1));
            made.Fired("the dash before", 1, -1, 0, 0, 1f, Of(1, 30, 1));
            made.Fired("another button", 2, -1, 0, 0, 1f, Of(2, 40, 1));
            made.Fired("held on", 1, -1, 0, 0, 1f, Of(1, 40, 2));
            made.Fired("slam", 1, -1, 0, 0, 1f, Of(1, 40, 1));
            made.Fired("of no cast", 1, -1, 0, 0, 1f);
            T.Equal("channel,slam", string.Join(",", made.OfPress(1, 40, 1.1f).ToArray()), "of the press");
            T.Equal("", string.Join(",", made.OfPress(1, 40, 1.1f).ToArray()), "once");
            T.Equal("", string.Join(",", made.OfPress(1, 30, 9f).ToArray()), "long over");
        }
    }
}
