// PicturesAgain.cs: pictures that begin again, stand or look to another side by the numbers only. The numbers are those of the recordings.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class PicturesAgainTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // ends: the moment of its record; real: how long it was there.
        private static Ev Pic(double ends, string key, string clip, string from, string to, int ms, int real, string left, int whole) =>
            New(ends, "pic", key, clip, from, to, ms.ToString(), real.ToString(), left, whole.ToString());

        private static void Check(string what, bool clean, Session s, string rule)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            if (rule != "") T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        private static void Enemy(List<Ev> side, string prefab, params (double T, string State)[] states)
        {
            side.Add(New(45, "esp", "900", prefab, "100.00", "100.00"));
            foreach (var (t, state) in states) side.Add(New(t, "est", "900", state));
        }

        private static void Wizard(List<Ev> side, params (double T, string State)[] states)
        {
            side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0");
            foreach (var (t, state) in states) side.Add(New(t, "wst", "0", state, "-"));
        }

        // soak-versus-4p 2026-12-29_22-02-09, 418.5 s: two of the other screen's strokes could be this one. Where one screen has a stroke more, nothing is excused, though a slow motion runs and
        // one of the other's lies near enough.
        [Test]
        private static void StrokesInASlowMotionGoByTheirOrder()
        {
            var hosts = new[] { 50.203, 50.722, 51.020, 51.434 };
            var guests = new[] { 50.186, 50.292, 51.024, 51.439 };
            foreach (var (what, onHost, onGuest, slowHost, slowGuest, clean) in new[]
            {
                ("as recorded", hosts, guests, 50.272, 50.293, true), ("blows, each a state of its own", hosts, guests, 50.272, 50.293, false), ("the other way round", guests, hosts, 50.293, 50.272, true),
                ("no slow motion", hosts, guests, 0, 0, false), ("both began together", hosts, guests, 50.272, 50.272, false),
                ("the guest never had the second", hosts, new[] { 50.186, 51.024, 51.439 }, 50.272, 50.293, false),
                ("the host never had it", new[] { 50.186, 51.024, 51.439 }, hosts, 50.293, 50.272, false),
                ("the guest never had the third", hosts, new[] { 50.186, 50.292, 51.439 }, 50.272, 50.293, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, ends, slow) in new[] { (s.Host, onHost, slowHost), (s.Guest, onGuest, slowGuest) })
                {
                    side.RemoveAll(e => e.Kind == "slow"); // the session has one of its own
                    if (what.StartsWith("blows")) Wizard(side, ends.Take(ends.Length - 1).Select(t => (t - 0.002, "Hurt")).Prepend((50.01, "Hurt")).Append((ends[^1] - 0.002, "Idle")).ToArray());
                    else Wizard(side, (50.01, "UseFlameReturner"), (ends[^1] - 0.002, "Idle"));
                    double from = 50.012;
                    foreach (double end in ends)
                    {
                        int real = (int)Math.Round((end - from) * 1000);
                        side.Add(Pic(end, "w0", "ForehandDown", from == 50.012 ? "0.15" : "0.30", "0.46", 80, real, "0.00", 500));
                        from = end;
                    }
                    if (slow == 0) continue;
                    side.Add(New(slow, "slow", "-", "1"));
                    side.Add(New(slow + 0.865, "slow", "-", "0"));
                }
                Check(what, clean, s, "PutOffBySlowMotion");
            }
        }

        // held-casts 2026-12-31_14-22-42, 25.7 s: the host's first drawing of a held picture lay in a long frame.
        [Test]
        private static void AHeldPictureStandsAnewAfterALongFirstDrawing()
        {
            foreach (var (what, frame, guestsCast, guestsFirst, heldTo, clean) in new[]
            {
                ("as recorded", 687.5, "UseChaosBall", true, "0.20", true), ("no long frame", 0.0, "UseChaosBall", true, "0.20", false), ("a frame that explains half of it", 350.0, "UseChaosBall", true, "0.20", false),
                ("the guest never put it back", 687.5, "UseChaosBall", false, "0.20", false), ("it does not stand still", 687.5, "UseChaosBall", true, "0.60", false),
            })
            {
                var s = new Session(0);
                Wizard(s.Host, (48.983, "UseChaosBall"), (50.427, "Idle"));
                Wizard(s.Guest, (48.982, guestsCast), (50.433, "Idle"));
                s.Host.Add(Pic(49.694, "w0", "PBAoEUp", "0.20", "0.23", 17, 709, "0.00", 500));
                s.Host.Add(Pic(50.426, "w0", "PBAoEUp", "0.20", heldTo, 653, 732, "0.00", 500));
                if (guestsFirst) s.Guest.Add(Pic(49.017, "w0", "PBAoEUp", "0.20", "0.23", 16, 32, "0.00", 500));
                s.Guest.Add(Pic(50.432, "w0", "PBAoEUp", "0.20", "0.20", 654, guestsFirst ? 1415 : 1447, "0.00", 500));
                if (frame > 0) s.Host.Add(New(49.690, "feel", "-", "hitchMs", Session.N(frame)));
                Check(what, clean, s, clean ? "HeldAnewAfterALongFirstDrawing" : "");
            }
        }

        // moments-random-fight 2026-12-31_13-49-57, 124.5 s: the pieces of the draw, and the frame of the guest.
        [Test]
        private static void AFrostArcherSetsItsDrawToTheArrowsThatAreThere()
        {
            foreach (var (what, prefab, frame, from, to, secondMs, clean) in new[]
            {
                ("as recorded", "FrostArcher", 111.6, "0.60", "1.21", 398, true), ("no long frame", "FrostArcher", 0.0, "0.60", "1.21", 398, false),
                ("another archer", "ThunderArcher", 111.6, "0.60", "1.21", 398, false), ("to no part of five", "FrostArcher", 111.6, "0.50", "1.11", 398, false),
                ("to its beginning", "FrostArcher", 111.6, "0.00", "0.61", 398, false), ("further back than the frame", "FrostArcher", 111.6, "0.20", "1.21", 398, false),
                ("drew for longer in all", "FrostArcher", 111.6, "0.60", "1.21", 600, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, prefab, (49.30, "Attack"), (50.70, "Idle"));
                Enemy(s.Guest, prefab, (49.33, "Attack"), (50.73 + (secondMs - 398) / 1000.0, "Idle"));
                s.Host.Add(Pic(50.013, "e900", "AttackWindUp", "0.00", "2.99", 696, 713, "0.00", 183));
                s.Guest.Add(Pic(49.633, "e900", "AttackWindUp", "0.00", to, 278, 301, "0.00", 183));
                double end = 49.633 + (secondMs + 17) / 1000.0;
                s.Guest.Add(Pic(end, "e900", "AttackWindUp", from, "2.99", secondMs, secondMs + 17, "0.00", 183));
                if (frame > 0) s.Guest.Add(New(49.620, "feel", "-", "hitchMs", Session.N(frame)));
                Check(what, clean, s, clean ? "SetToItsArrowsAfterALongFrame" : "");
            }
        }

        // moments-random-fight 2026-12-31_20-08-52, 288.3 s: the long frame is the one in which the picture was set back.
        [Test]
        private static void AFrostArchersDrawIsSetBackInTheLongFrameItself()
        {
            foreach (var (what, frame, clockMs, secondMs, clean) in new[]
            {
                ("as recorded", 123.3, 264, 581, true), ("no long frame", 0.0, 264, 581, false), ("drew for less in all", 123.3, 264, 400, false),
                ("more is missing than that frame", 60.0, 330, 481, false), ("drew for longer in all", 123.3, 264, 760, false),
            })
            {
                var s = new Session();
                Enemy(s.Host, "FrostArcher", (49.10, "Attack"), (50.70, "Idle"));
                Enemy(s.Guest, "FrostArcher", (49.16, "Attack"), (50.76, "Idle"));
                s.Host.Add(Pic(50.044, "e900", "AttackWindUp", "0.00", "3.44", 878, 894, "0.00", 183));
                double second = 49.229 + clockMs / 1000.0, end = second + (secondMs + 10) / 1000.0;
                s.Guest.Add(Pic(second, "e900", "AttackWindUp", "0.00", "0.49", 133, clockMs, "0.00", 183));
                s.Guest.Add(Pic(end, "e900", "AttackWindUp", "0.40", "3.35", secondMs, secondMs + 10, "0.00", 183));
                if (frame > 0) s.Guest.Add(New(second, "feel", "-", "hitchMs", Session.N(frame)));
                Check(what, clean, s, clean ? "SetToItsArrowsAfterALongFrame" : "");
            }
        }

        // last-shots-3 2027-01-02_13-07-46, 67.9 s: 67.591 s of the recording is 50.000 here. The archer begins its attack anew at once, and the piece lies nearer to the host's next draw than the next one here.
        [Test]
        private static void ADrawInTwoPiecesIsPutTogetherBeforeTheNextOne()
        {
            foreach (var (what, prefab, frame, from, clean) in new[]
            {
                ("as recorded", "FrostArcher", 73.57, "0.40", true), ("no long frame", "FrostArcher", 0.0, "0.40", false), ("another archer", "ThunderArcher", 73.57, "0.40", false),
                ("to no part of five", "FrostArcher", 73.57, "0.50", false),
            })
                foreach (bool onHost in new[] { false, true })
                {
                    var s = new Session();
                    var (whole, pieces) = onHost ? (s.Guest, s.Host) : (s.Host, s.Guest);
                    // The other way round the numbers are made up: the two screens are then nearly together.
                    double back = onHost ? -0.100 : 0;
                    Enemy(whole, prefab, (49.998, "Attack"), (50.482, "Attack"), (50.590, "Hurt"));
                    Enemy(pieces, prefab, (50.108 + back, "Attack"), (50.599 + back, "Attack"), (50.701 + back, "Hurt"));
                    whole.Add(Pic(50.500, "e900", "AttackWindUp", "0.00", "1.36", 483, 500, "0.00", 183));
                    whole.Add(Pic(50.604, "e900", "AttackWindUp", "0.00", "0.20", 89, 104, "0.00", 183));
                    pieces.Add(Pic(50.381 + back, "e900", "AttackWindUp", "0.00", "0.80", 239, 256, "0.00", 183));
                    pieces.Add(Pic(50.633 + back, "e900", "AttackWindUp", from, "1.45", 233, 252, "0.00", 183));
                    pieces.Add(Pic(50.715 + back, "e900", "AttackWindUp", "0.00", "0.20", 67, 82, "0.00", 183));
                    if (frame > 0) pieces.Add(New(50.364 + back, "feel", "-", "hitchMs", Session.N(frame)));
                    if (!onHost || clean) Check($"{what}, in two on the {(onHost ? "host" : "guest")}", clean, s, clean ? "SetToItsArrowsAfterALongFrame" : "");
                }
        }

        // The same run, 203.4 s: what slot 2 saw, which had begun the attack 60 ms after the host, with a slow motion 3 ms after the host's.
        [Test]
        private static void AnArcherBehindTheHostShootsLateInASlowMotion()
        {
            var hosts = new[] { 49.895, 50.094, 50.558, 51.188, 51.388 };
            var guests = new[] { 49.943, 50.143, 50.960, 51.249, 51.443 };
            foreach (var (what, onGuest, attack, slowGuest, longer, clean) in new[]
            {
                ("as recorded", guests, 49.060, 50.285, 4, true), ("no slow motion", guests, 49.060, 0.0, 4, false), ("the copy was not behind", guests, 49.000, 50.285, 4, false),
                ("it drew for longer in the game's time", guests, 49.060, 50.285, 60, false), ("the guest never shot the third", new[] { 49.943, 50.143, 50.960, 51.443 }, 49.060, 50.285, 4, false),
            })
            {
                var s = new Session();
                foreach (var (side, begins, began, slow) in new[] { (s.Host, hosts, 49.000, slowGuest == 0 ? 0 : 50.282), (s.Guest, onGuest, attack, slowGuest) })
                {
                    side.RemoveAll(e => e.Kind == "slow");
                    Enemy(side, "FrostArcher", (began, "Attack"), (51.80, "Idle"));
                    for (int i = 0; i < begins.Length; i++)
                    {
                        double end = i + 1 < begins.Length ? begins[i + 1] : begins[i] + 0.131;
                        side.Add(Pic(end, "e900", "AttackRelease", "0.40", i + 1 < begins.Length ? "1.40" : "1.03", i + 1 < begins.Length ? 186 + (side == s.Guest && i == 1 ? longer : 0) : 116, (int)Math.Round((end - begins[i]) * 1000), "0.00", 183));
                    }
                    if (slow == 0) continue;
                    side.Add(New(slow, "slow", "-", "1"));
                    side.Add(New(slow + 0.873, "slow", "-", "0"));
                }
                Check(what, clean, s, "PutOffBySlowMotion");
            }
        }

        // moments-random-fight 2026-12-31_15-42-47, 202.9 s: 228.000 s of the recording is 50.000 here.
        [Test]
        private static void AnArrowDueInTheFrameInWhichTheTimeSlowedLeavesLate()
        {
            foreach (var (what, frame, ended, third, longer, clean) in new[]
            {
                ("as recorded", 105.12, 50.014, true, 0, true), ("no long frame", 0.0, 50.014, true, 0, false), ("that frame was over before", 105.12, 49.890, true, 0, false),
                ("it drew for longer in the game's time", 105.12, 50.014, true, 60, false), ("the guest never shot the third", 105.12, 50.014, false, 0, false),
            })
            {
                var s = new Session();
                var guests = third ? new[] { 49.594, 49.801, 50.006, 50.887, 51.084 } : new[] { 49.594, 49.801, 50.887, 51.084 };
                foreach (var (side, begins, began, slow) in new[] { (s.Host, new[] { 49.523, 49.739, 50.439, 50.821, 51.037 }, 48.644, 49.998), (s.Guest, guests, 48.715, 50.006) })
                {
                    side.RemoveAll(e => e.Kind == "slow");
                    Enemy(side, "FrostArcher", (began, "Attack"), (51.40, "Idle"));
                    side.Add(Pic(begins[0], "e900", "AttackWindUp", "0.00", "3.35", side == s.Host ? 863 : 844, side == s.Host ? 878 : 865, "0.00", 183));
                    for (int i = 0; i < begins.Length; i++)
                    {
                        bool last = i + 1 == begins.Length;
                        double end = last ? begins[i] + 0.132 : begins[i + 1];
                        side.Add(Pic(end, "e900", "AttackRelease", "0.40", last ? "1.03" : "1.42", last ? 116 : 188 + (side == s.Host && i == 1 ? longer : 0), (int)Math.Round((end - begins[i]) * 1000), "0.00", 183));
                    }
                    side.Add(New(slow, "slow", "-", "1"));
                    side.Add(New(slow + 0.774, "slow", "-", "0"));
                }
                if (frame > 0) s.Host.Add(New(ended, "feel", "-", "hitchMs", Session.N(frame)));
                Check(what, clean, s, "PutOffBySlowMotion");
            }
        }

        // soak-versus-4p 2026-12-30_08-25-10, 486.1 s; soak-coop-3p 08-35-52, 264.9 s
        [Test]
        private static void AHeldSwingThatIsHitAsItIsLetGo()
        {
            foreach (var (what, cast, theirs, theirMs, ours, ms, blow, clean) in new[]
            {
                ("as recorded", "UseLightningFistBasic", "0.00", 281, "0.23", 315, "Hurt", true), ("the other way round", "UseLightningFistBasic", "0.23", 315, "0.00", 281, "Hurt", true),
                ("624.5 s: let go in that frame", "UseIceChargeSwordBasic", "0.00", 275, "0.08", 301, "Hurt", true), ("the one that goes on from 0", "UseEarthAxeBasic", "0.00", 397, "0.03", 431, "Hurt", true),
                ("it was never held", "UseLightningFistBasic", "0.00", 281, "0.60", 315, "Hurt", false), ("held for less", "UseLightningFistBasic", "0.00", 315, "0.23", 281, "Hurt", false),
                ("no blow", "UseLightningFistBasic", "0.00", 281, "0.23", 315, "Idle", false), ("another arcana", "WindSlashBasic", "0.00", 281, "0.23", 315, "Hurt", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, to, long_) in new[] { (s.Host, theirs, theirMs), (s.Guest, ours, ms) })
                {
                    double end = 50 + long_ / 1000.0;
                    Wizard(side, (49.98, cast), (end, blow), (end + 0.5, "Idle"));
                    side.Add(Pic(end + 0.002, "w0", "ForehandUp", "0.00", to, long_, long_, "0.00", 500));
                }
                Check(what, clean, s, "HeldSwingHitAsItWasLetGo");
            }
        }

        // moments-random-versus 2026-12-30_18-10-31, 297.5 s
        [Test]
        private static void AHeldSwingIsLetGoInALongFrame()
        {
            foreach (var (what, cast, to, frameEnd, frame, clean) in new[]
            {
                ("as recorded", "UseIceChargeSwordBasic", "0.53", 0.407, 106.9, true), ("no long frame", "UseIceChargeSwordBasic", "0.53", 0.407, 17.0, false),
                ("a long frame before it was let go", "UseIceChargeSwordBasic", "0.53", 0.25, 106.9, false), ("let go much sooner", "UseIceChargeSwordBasic", "0.75", 0.407, 106.9, false),
                ("no swing that can be held", "WindSlashBasic", "0.53", 0.407, 106.9, false),
            })
                foreach (bool swapped in new[] { false, true })
                {
                    var s = new Session(0);
                    var (slow, other) = swapped ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    foreach (var (side, went, ms) in new[] { (other, "0.38", 548), (slow, to, 524) })
                    {
                        double end = 50 + ms / 1000.0;
                        Wizard(side, (49.98, cast), (end, "UseChaosSwordStorm"), (end + 0.5, "Idle"));
                        side.Add(Pic(end + 0.002, "w0", "PBAoERight", "0.00", went, ms, ms + 14, "0.00", 500));
                    }
                    if (frame > 50) slow.Add(New(50 + frameEnd, "feel", "-", "hitchMs", Session.N(frame)));
                    Check(what, clean, s, "SwingLetGoInALongFrame");
                }
        }

        // playthrough-air 2026-12-29_21-23-36, 524.1 s
        [Test]
        private static void AMagesHandIsHeldUpInALongFrame()
        {
            foreach (var (what, state, theirs, frame, after, clean) in new[]
            {
                ("as recorded", "NeutralMageAttack", "1.13", 110.17, "Hurt", true), ("no long frame", "NeutralMageAttack", "1.13", 17.0, "Hurt", false),
                ("the balls flew long before", "NeutralMageAttack", "1.30", 110.17, "Hurt", false), ("no volley", "Attack", "1.13", 110.17, "Hurt", false), ("no blow", "NeutralMageAttack", "1.13", 110.17, "Idle", false),
            })
            {
                var s = new Session(0);
                Enemy(s.Host, "SkeletonMage", (49.99, state), (50.687, after));
                Enemy(s.Guest, "SkeletonMage", (50.09, state), (50.777, after));
                s.Host.Add(Pic(50.692, "e900", "Backhand", "0.00", theirs, 687, 692, "0.00", 500));
                s.Guest.Add(Pic(50.81, "e900", "Backhand", "0.00", "0.00", 706, 710, "0.00", 500));
                if (frame > 50) s.Guest.Add(New(50.478, "feel", "-", "hitchMs", Session.N(frame)));
                Check(what, clean, s, "VolleyHeldInALongFrame");
            }
        }

        // enemies-earth 2026-12-30_19-50-38, 71.1 s
        [Test]
        private static void AMageRaisesItsHandsInALongFrame()
        {
            foreach (var (what, state, frame, began, clean) in new[]
            {
                ("as recorded", "EarthMageThrowBoulder", 189.28, 50.141, true), ("no long frame", "EarthMageThrowBoulder", 17.0, 50.141, false), ("a frame shorter than the quarter", "EarthMageThrowBoulder", 110.0, 50.141, false),
                ("the attack began long before that frame", "EarthMageThrowBoulder", 135.0, 50.141, false), ("another attack", "EarthMageEarthWave", 189.28, 50.141, false),
            })
                foreach (bool swapped in new[] { false, true })
                {
                    var s = new Session(0);
                    var (slow, other) = swapped ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    Enemy(other, "EarthMage", (49.843, state), (50.87, "Reposition"));
                    Enemy(slow, "EarthMage", (49.918, state), (50.98, "Reposition"));
                    other.Add(Pic(50.242, "e900", "Raise", "0.00", "1.00", 381, 395, "1.00", 500));
                    int ms = (int)Math.Round((50.332 - began) * 1000);
                    slow.Add(Pic(50.332, "e900", "Raise", "1.00", "1.00", ms, ms, "1.00", 500));
                    if (frame > 50) slow.Add(New(50.094, "feel", "-", "hitchMs", Session.N(frame)));
                    slow.Add(New(50.151, "feel", "-", "slowMs", "44.40"));
                    Check(what, clean, s, "RaisedInALongFrame");
                }
        }

        // last-boss-3 2026-12-30_21-16-43, 66.6 s
        [Test]
        private static void ACoilThatSetItsPictureBackOnOneScreen()
        {
            foreach (var (what, state, came, puts, began, to, clean) in new[]
            {
                ("as recorded", "FinalBossSuperCoil", "0.37", "0.35", 49.955, "0.89", true), ("another attack", "FinalBossSuperScythe", "0.37", "0.35", 49.955, "0.89", false),
                ("the place of another attack", "AirBossGaleBlast", "0.37", "0.35", 49.955, "0.89", false), ("put elsewhere", "FinalBossSuperCoil", "0.47", "0.45", 49.955, "0.89", false), ("it had come much farther", "FinalBossSuperCoil", "0.55", "0.35", 49.955, "0.89", false),
                ("begun long after its attack", "FinalBossSuperCoil", "0.37", "0.35", 49.89, "0.89", false), ("ended elsewhere", "FinalBossSuperCoil", "0.37", "0.35", 49.955, "1.20", false),
            })
                foreach (bool swapped in new[] { false, true })
                {
                    var s = new Session(0);
                    var (two, one) = swapped ? (s.Guest, s.Host) : (s.Host, s.Guest);
                    Enemy(two, "FinalBoss", (49.853, state), (50.341, "Idle"));
                    Enemy(one, "FinalBoss", (began, state), (50.444, "Idle"));
                    two.Add(Pic(50.061, "e900", "ForehandRight", "0.00", came, 187, 206, "1.00", 500));
                    two.Add(Pic(50.340, "e900", "ForehandRight", puts, "0.88", 265, 279, "1.00", 500));
                    one.Add(Pic(50.443, "e900", "ForehandRight", "0.00", to, 452, 468, "1.00", 500));
                    Check(what, clean, s, "PairedWithItsSecondPart");
                }
        }

        // playthrough-loop 2026-12-29_21-47-35, 1789.5 s
        [Test]
        private static void ATremorThatABlowEnded()
        {
            foreach (var (what, state, to, after, clean) in new[]
            {
                ("as recorded", "EarthLancerTremorLance", "1.27", "Hurt", true), ("it never wound up", "EarthLancerTremorLance", "1.36", "Hurt", false),
                ("another attack", "EarthLancerSpearSpike", "1.27", "Hurt", false), ("no blow", "EarthLancerTremorLance", "1.27", "Idle", false),
            })
            {
                var s = new Session(0);
                Enemy(s.Host, "EarthLancer", (49.988, state), (50.303, after));
                Enemy(s.Guest, "EarthLancer", (50.08, state), (50.428, after));
                s.Host.Add(Pic(50.311, "e900", "PointUp", "0.00", "1.19", 287, 320, "1.00", 1000));
                s.Guest.Add(Pic(50.451, "e900", "PointUp", "1.00", to, 326, 335, "1.00", 1000));
                Check(what, clean, s, "TremorCameAsSoon");
            }
        }

        // soak-versus-4p 2026-12-30_08-25-10, 859.1 s
        [Test]
        private static void ACastThatIsStruckInItsFirstDrawings()
        {
            foreach (var (what, theirMs, ms, blow, clean) in new[]
                { ("as recorded", 16, 0, "Hurt", true), ("longer on the host", 50, 0, "Hurt", false), ("longer on the guest", 16, 50, "Hurt", false), ("no blow", 16, 0, "Idle", false) })
            {
                var s = new Session(0);
                foreach (var (side, from, long_, real) in new[] { (s.Host, "0.60", theirMs, theirMs + 19), (s.Guest, "0.45", ms, ms + 20) })
                {
                    Wizard(side, (49.998, "SummonTumbleFist"), (50 + real / 1000.0 - 0.003, blow), (50.5, "Idle"));
                    for (int i = 0; i < 8; i++) side.Add(Pic(44 + i * 0.6, "w0", "BackhandRight", "0.45", "1.00", 275, 275, "0.00", 500)); // tells how long it is
                    side.Add(Pic(50 + real / 1000.0, "w0", "BackhandRight", from, from, long_, real, "0.00", 500));
                }
                Check(what, clean, s, "StruckInItsFirstDrawings");
            }
        }

        // playthrough-air 2026-12-29_21-23-36, 951.1 s; playthrough-loop 21-47-35, 1266.5 s
        [Test]
        private static void ABigGhoulsStrokeIsPutToItsHalf()
        {
            foreach (var (what, prefab, clip, first, firstMs, from, thenMs, clean) in new[]
            {
                ("as recorded", "GhoulLarge", "AttackRight2", "0.60", 137, "0.55", 1308, true), ("in a slow frame", "GhoulLarge", "AttackRight2", "0.71", 189, "0.55", 1256, true),
                ("another enemy", "Knight", "AttackRight2", "0.60", 137, "0.55", 1308, false), ("from its beginning", "GhoulLarge", "AttackRight2", "0.60", 137, "0.33", 1308, false),
                ("far back", "GhoulLarge", "AttackRight2", "0.85", 260, "0.55", 1190, false), ("one stroke more", "GhoulLarge", "AttackRight2", "0.60", 137, "0.55", 1000, false),
                ("the first stroke", "GhoulLarge", "AttackRight0", "0.60", 137, "0.55", 1308, false),
            })
            {
                var s = new Session(0);
                Enemy(s.Host, prefab, (49.655, "Attack"), (51.244, "Idle"));
                Enemy(s.Guest, prefab, (49.835, "Attack"), (51.42, "Idle"));
                s.Host.Add(Pic(49.79, "e900", "AttackRight0Windup", "0.00", "0.57", 133, 133, "0.00", 233));
                s.Host.Add(Pic(51.243, "e900", clip, "0.33", "3.19", 1453, 1453, "0.00", 508));
                double back = 49.97 + firstMs / 1000.0, end = back + thenMs / 1000.0;
                s.Guest.Add(Pic(49.97, "e900", "AttackRight0Windup", "0.00", "0.57", 133, 133, "0.00", 233));
                s.Guest.Add(Pic(back, "e900", clip, "0.33", first, firstMs, firstMs, "0.00", 508));
                s.Guest.Add(Pic(end, "e900", clip, from, "3.17", thenMs, thenMs, "0.00", 508));
                Check(what, clean, s, "StrokePutBackToItsHalf");
            }
        }

        // rooms-lightning-1 2026-12-31_14-41-38, 102.0 s: at 120 pictures a second
        [Test]
        private static void ABigGhoulsStrokeWaitsAtItsHalf()
        {
            var steps = new[] { 25, 28, 21, 22, 76, 132, 21 };
            foreach (var (what, prefab, clip, state, to, last, longer, clean) in new[]
            {
                ("as recorded", "GhoulLarge", "AttackRight2", "Attack", "0.55", "0.57", 0, true), ("another enemy", "Knight", "AttackRight2", "Attack", "0.55", "0.57", 0, false),
                ("another picture", "GhoulLarge", "AttackRight0", "Attack", "0.55", "0.57", 0, false), ("in another state", "GhoulLarge", "AttackRight2", "Chase", "0.55", "0.57", 0, false),
                ("back to another place", "GhoulLarge", "AttackRight2", "Attack", "0.45", "0.57", 0, false), ("from far on", "GhoulLarge", "AttackRight2", "Attack", "0.55", "0.85", 0, false),
                ("the guest held it longer", "GhoulLarge", "AttackRight2", "Attack", "0.55", "0.57", 90, false),
            })
            {
                var s = new Session(0);
                Enemy(s.Host, prefab, (49.859, state), (51.175, "Dead"));
                Enemy(s.Guest, prefab, (49.921, state), (51.3, "Dead"));
                s.Host.Add(Pic(50, "e900", "AttackRight2Windup", "0.00", "0.56", 130, 138, "0.00", 233));
                s.Host.Add(Pic(50.038, "e900", clip, "0.55", "0.58", 30, 38, "0.00", 500));
                s.Host.Add(Pic(51.178, "e900", clip, "0.55", "2.14", 1115, 1140, "0.00", 500));
                double at = 50.083;
                s.Guest.Add(Pic(at, "e900", "AttackRight2Windup", "0.00", "0.58", 135, 153, "0.00", 233));
                for (int i = 0; i < steps.Length; i++)
                {
                    int real = steps[i] + (i == 5 ? longer : 0);
                    at += real / 1000.0;
                    s.Guest.Add(Pic(at, "e900", clip, i == 0 ? "0.55" : to, i == 5 ? last : "0.57", real - 12, real, "0.00", 500));
                }
                s.Guest.Add(Pic(at + 0.782, "e900", clip, to, "2.05", 772, 782, "0.00", 500));
                Check(what, clean, s, "HeldAtItsHalf");
            }
        }

        // playthrough-air 2026-12-29_21-23-36, 953.9 s
        [Test]
        private static void AGhoulThatTurnsBetweenItsRushAndItsStroke()
        {
            foreach (var (what, state, left, clean) in new[]
                { ("as recorded", "Rush", "0.46", true), ("it never turned to the left", "Rush", "0.00", false), ("it turned much later", "Rush", "0.30", false), ("no rush", "Attack", "0.46", false) })
            {
                var s = new Session(0);
                Enemy(s.Host, "Ghoul", (49.98, state), (50.364, "Surround"), (50.378, "Attack"), (50.793, "Hurt"));
                Enemy(s.Guest, "Ghoul", (50.04, state), (50.445, "Attack"), (50.84, "Hurt"));
                s.Host.Add(Pic(50.368, "e900", "AttackRight", "0.00", "0.00", 348, 368, "1.00", 250));
                s.Host.Add(Pic(50.381, "e900", "RunRight", "0.00", "0.00", 0, 13, "1.00", 667));
                s.Host.Add(Pic(50.796, "e900", "AttackRight", "0.00", "0.53", 398, 415, "0.00", 750));
                s.Guest.Add(Pic(50.856, "e900", "AttackRight", "0.00", "0.51", 766, 782, left, 750));
                Check(what, clean, s, "RushedIntoItsStroke");
            }
        }

        // soak-coop-3p 2026-12-30_08-35-52, 1574.8 s
        [Test]
        private static void ASingleDrawingToAnotherSide()
        {
            foreach (var (what, clip, ms, real, clean) in new[]
                { ("as recorded", "Charge", 0, 24, true), ("two drawings", "Charge", 24, 48, false), ("a flinch", "Hurt", 0, 24, false), ("a very long one", "Charge", 0, 80, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    Wizard(side, (49.85, "UseWindBall"), (50.5, "Idle"));
                    side.Add(Pic(host ? 50.017 : 50.02 + real / 1000.0, "w0", clip + (host ? "Up" : "Down"), "0.20", "0.20", host ? 0 : ms, host ? 17 : real, "0.00", 500));
                }
                Check(what, clean, s, "OneDrawingOnBoth");
            }
        }

        // playthrough-lightning 2026-12-29_20-55-26, 95.5 s
        [Test]
        private static void AnEnemysTurnThatWaitedForAFrameOfTheHost()
        {
            foreach (var (what, frame, wrongMs, turns, clean) in new[]
                { ("as recorded", 118.89, 152, true, true), ("no long frame", 17.0, 152, true, false), ("much longer than that frame", 118.89, 300, true, false), ("it never turned", 118.89, 152, false, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, "Knight", (49.998, "Chase"), (50.6, "Idle"));
                if (frame > 50) s.Host.Add(New(50.143, "feel", "-", "hitchMs", Session.N(frame)));
                s.Host.Add(Pic(50.6, "e900", "RunRight", "0.00", "0.80", 600, 600, "1.00", 750));
                double turn = 50 + wrongMs / 1000.0;
                s.Guest.Add(Pic(turn, "e900", "RunRight", "0.00", "0.18", wrongMs - 19, wrongMs, "0.00", 750));
                if (turns) s.Guest.Add(Pic(50.6, "e900", "RunRight", "0.00", "0.50", (int)((50.6 - turn) * 1000), (int)((50.6 - turn) * 1000), "1.00", 750));
                else s.Guest.Add(Pic(50.6, "e900", "IdleRight", "0.00", "1.00", (int)((50.6 - turn) * 1000), (int)((50.6 - turn) * 1000), "0.00", 17));
                Check(what, clean, s, "TurnWaitedForTheHostsFrame");
            }
        }

        // spells-lightning 2026-12-30_18-24-40, 17.4 s: the host's frame of 115 ms had begun 30 ms before the guest's knight set out
        [Test]
        private static void AnEnemysTurnThatWaitedForAFrameThatHadBegunBefore()
        {
            foreach (var (what, frame, ended, clean) in new[]
                { ("as recorded", 114.77, 50.085, true), ("no long frame", 17.0, 50.085, false), ("it was over before", 114.77, 49.99, false), ("a shorter one", 80.0, 50.085, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, "Knight", (49.96, "Chase"), (50.154, "Surround"), (50.6, "Idle"));
                if (frame > 50) s.Host.Add(New(ended, "feel", "-", "hitchMs", Session.N(frame)));
                s.Host.Add(Pic(50.135, "e900", "RunRight", "0.00", "0.02", 53, 191, "0.32", 750));
                s.Host.Add(Pic(50.6, "e900", "AttackRight", "0.00", "1.00", 445, 465, "1.00", 445));
                s.Guest.Add(Pic(50.175, "e900", "RunRight", "0.00", "0.18", 150, 175, "1.00", 750));
                s.Guest.Add(Pic(50.226, "e900", "RunRight", "0.00", "0.04", 33, 51, "1.00", 750));
                Check(what, clean, s, "TurnWaitedForTheHostsFrame");
            }
        }

        // moments-random 2026-12-31_01-53-58, 22.5 s (one frame of 63 ms), and spells-lightning 2026-12-30_16-01-41, 128.5 s (of 98 ms, written down 41 ms after the picture began)
        [Test]
        private static void AnEnemyMirroredAFrameLateBeforeASlowMotion()
        {
            foreach (var (what, left, game, frame, written, slowAt, faces, others, clean) in new[]
                { ("as recorded", "0.88", 517, 63.21, 0.007, 0.207, "3", "1.00", true), ("in the frame after", "0.83", 565, 98.11, 0.041, 0.481, "3", "1.00", true),
                  ("no long frame", "0.88", 517, 17.0, 0.007, 0.207, "3", "1.00", false), ("for longer than the frame", "0.80", 517, 63.21, 0.007, 0.207, "3", "1.00", false),
                  ("the frame came later", "0.88", 517, 63.21, 0.15, 0.207, "3", "1.00", false), ("the frame was over before", "0.88", 517, 63.21, -0.05, 0.207, "3", "1.00", false),
                  ("it turned while the time was slow", "0.88", 517, 63.21, 0.007, 0.207, "1", "1.00", false), ("no slow motion", "0.88", 1761, 63.21, 0.007, 0.0, "3", "1.00", false) })
            {
                foreach (bool onHost in new[] { true, false })
                {
                    var s = new Session(0);
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        Enemy(side, "Knight", (48.0, "Chase"), (49.761, "Hurt"), (50.5, "Idle"));
                        if (slowAt > 0) side.AddRange(new[] { New(48 + slowAt, "slow", "-", "1"), New(49.7, "slow", "-", "0") });
                        for (int i = 0; i < 17; i++) side.Add(New(48.05 + i * 0.1, "ene", "900", "100.00", "100.00", "100", "Chase", i == 9 && side == (onHost ? s.Host : s.Guest) ? faces : "3", "RunRight"));
                    }
                    var (its, there) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    its.Add(New(48 + written, "feel", "-", frame > 50 ? "hitchMs" : "frameMs", Session.N(frame)));
                    its.Add(Pic(49.761, "e900", "RunRight", "0.00", "0.61", game, 1761, left, 750));
                    there.Add(Pic(49.761, "e900", "RunRight", "0.00", "0.61", game, 1761, others, 750));
                    Check(what + (onHost ? ", the host's" : ", the guest's"), clean, s, "MirroredInTheFrameBeforeTheSlowMotion");
                }
            }
        }

        // relic-kinds-2 2026-12-30_18-50-36, 123.4 s, and spells-lightning 2026-12-30_15-50-32, 291.5 s
        [Test]
        private static void AnEnemyThatTurnedAwayAndBackBetweenTwoMessages()
        {
            foreach (var (what, ms, left, after, frame, clean) in new[]
                { ("as recorded", 33, "1.00", "0.00", 0.0, true), ("in one long frame", 113, "0.62", "0.00", 101.0, true), ("for as long, and no long frame", 113, "0.62", "0.00", 0.0, false),
                  ("it stayed on the other side", 33, "1.00", "1.00", 0.0, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, "Knight", (49.4, "Chase"), (50.7, "Idle"));
                double back = 50 + ms / 1000.0;
                s.Host.Add(Pic(50, "e900", "RunRight", "0.00", "0.71", 547, 564, "0.03", 750));
                s.Host.Add(Pic(back, "e900", "RunRight", "0.00", "0.02", ms, ms, left, 750));
                s.Host.Add(Pic(50.7, "e900", "RunRight", "0.00", "0.60", (int)((50.7 - back) * 1000), (int)((50.7 - back) * 1000), after, 750));
                if (frame > 0) s.Host.Add(New(back - 0.005, "feel", "-", "hitchMs", Session.N(frame)));
                s.Guest.Add(Pic(50.7, "e900", "RunRight", "0.00", "1.60", 1264, 1264, "0.00", 750));
                Check(what, clean, s, "");
            }
        }

        // versus-match-chaos 2027-01-01_19-42-22, 31.2 s: a ghoul that went straight up turned to and fro in nearly every frame for 83 ms. Its picture of that time was 0.02 far, and mirrored for half of it.
        [Test]
        private static void AGhoulThatTurnedToAndFroOnItsWayUpBetweenTwoMessages()
        {
            foreach (var (what, game, real, left, last, clean) in new[]
                { ("as recorded", 66, 83, "0.50", "0.99", true), ("it looked away all that time", 66, 83, "0.00", "0.99", false), ("for longer", 116, 133, "0.50", "0.99", false),
                  ("it stayed on the other side", 66, 83, "0.50", "0.00", false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) Enemy(side, "Ghoul", (side == s.Host ? 49.635 : 49.714, "Chase"), (51.5, "Idle"));
                double back = 50 + real / 1000.0;
                int rest = (int)Math.Round((51.5 - back) * 1000);
                s.Host.Add(Pic(49.768, "e900", "RunRight", "0.00", "0.15", 116, 132, "0.15", 667));
                s.Host.Add(Pic(50, "e900", "RunRight", "0.00", "0.32", 215, 232, "1.00", 667));
                s.Host.Add(Pic(back, "e900", "RunRight", "0.00", "0.02", game, real, left, 667));
                s.Host.Add(Pic(51.5, "e900", "RunRight", "0.00", Session.N(rest / 667.0), rest, rest, last, 667));
                s.Guest.Add(Pic(49.78, "e900", "RunRight", "0.00", "0.05", 33, 49, "0.00", 667));
                s.Guest.Add(Pic(51.5, "e900", "RunRight", "0.00", "2.55", 1703, 1720, "1.00", 667));
                Check(what, clean, s, "");
            }
        }

        // soak-coop-3p 2026-12-30_08-35-52, 981.9 s: 26 ms, and the longest frame about then is on record with 21.
        [Test]
        private static void ASingleDrawingOfAHeldSwingHasItsPartner()
        {
            foreach (var (what, ms, real, clean) in new[] { ("as recorded", 0, 26, true), ("four drawings", 50, 67, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "feel" && e.F[0] == "frameMs");
                    for (double t = 40; t < 60; t += 0.1) side.Add(New(t, "feel", "-", "frameMs", "17.00"));
                    double at = host ? 50 : 49.976;
                    int first = host ? real : 15;
                    Wizard(side, (at - 0.001, "UseChaosScytheBasic"), (50.42, "Idle"));
                    for (int i = 0; i < 8; i++) side.Add(Pic(44 + i * 0.6, "w0", "ForehandUp", "0.00", "1.00", 500, 500, "0.00", 500));
                    side.Add(Pic(at + first / 1000.0, "w0", "ForehandUp", "0.20", "0.20", host ? ms : 0, first, "0.00", 500));
                    side.Add(Pic(50.42, "w0", "ForehandUp", "0.00", "0.37", 386, (int)Math.Round((50.42 - at) * 1000) - first, "0.00", 500));
                }
                s.Guest.Add(Pic(58, "w0", "ForehandUp", "0.00", "1.00", 500, 500, "0.00", 500)); // one picture more here, so a glimpse without its like would go
                Check(what, clean, s, "");
            }
        }

        // playthrough-earth 2026-12-30_08-59-33, 143.9 s: the last of the host's states was heard 85 ms after it, and drawn a frame later.
        [Test]
        private static void TheLastWalkThatBeginsAnewWithAStateOfTheHosts()
        {
            foreach (var (what, late, clean) in new[] { ("as recorded", 0.108, true), ("later than news and frames take", 0.135, false) })
            {
                var s = new Session(0) { TripMs = 10 };
                Enemy(s.Host, "Ghoul", (49, "Chase"), (52, "Idle"));
                Enemy(s.Guest, "Ghoul", (49.03, "Chase"), (52.03, "Idle"));
                for (int k = 20; k >= 0; k--) s.Host.Add(New(50 - k * 0.0165, "est", "900", k % 2 == 0 ? "Chase" : "GoBack"));
                s.Host.Add(Pic(49.66, "e900", "RunRight", "0.00", "0.99", 660, 660, "0.00", 667));
                s.Host.Add(Pic(52, "e900", "RunRight", "0.00", "2.90", 1950, 2340, "0.00", 667));
                double from = 49.03;
                foreach (double at in new[] { 49.97, 50.02, 50 + late })
                {
                    s.Guest.Add(New(at - 0.016, "est", "900", at == 50.02 ? "GoBack" : "Chase"));
                    int real = (int)Math.Round((at - from) * 1000);
                    s.Guest.Add(Pic(at, "e900", "RunRight", "0.00", Session.N((real - 17) / 667.0), real - 17, real, "0.00", 667));
                    from = at;
                }
                s.Guest.Add(Pic(52.03, "e900", "RunRight", "0.00", "2.85", 1900, (int)Math.Round((52.03 - from) * 1000), "0.00", 667));
                Check(what, clean, s, "");
            }
        }

        // moments-random 2026-12-30_16-17-16, 59.9 s: the host's knight went to and fro in every frame, one of which took 42 ms, so two of its states lay 48 ms apart.
        [Test]
        private static void AWalkThatBeginsAnewWithAStateOfALongFrame()
        {
            foreach (var (what, frame, clean) in new[] { ("as recorded", 42.0, true), ("no frame was that long", 17.0, false) })
            {
                var s = new Session(0) { TripMs = 10 };
                Enemy(s.Host, "Ghoul", (49, "Chase"), (52, "Idle"));
                Enemy(s.Guest, "Ghoul", (49.03, "Chase"), (52.03, "Idle"));
                for (int k = 20; k > 0; k--) s.Host.Add(New(49.952 - (k - 1) * 0.0165, "est", "900", k % 2 == 0 ? "Chase" : "GoBack"));
                s.Host.Add(New(50, "est", "900", "Chase"));
                if (frame > 40) s.Host.Add(New(50.001, "feel", "-", "slowMs", Session.N(frame)));
                s.Host.Add(Pic(49.62, "e900", "RunRight", "0.00", "0.93", 620, 620, "0.00", 667));
                s.Host.Add(Pic(52, "e900", "RunRight", "0.00", "2.90", 1950, 2380, "0.00", 667));
                double from = 49.03;
                foreach (double at in new[] { 49.97, 50.02, 50.081 })
                {
                    s.Guest.Add(New(at - 0.016, "est", "900", at == 50.02 ? "GoBack" : "Chase"));
                    int real = (int)Math.Round((at - from) * 1000);
                    s.Guest.Add(Pic(at, "e900", "RunRight", "0.00", Session.N((real - 17) / 667.0), real - 17, real, "0.00", 667));
                    from = at;
                }
                s.Guest.Add(Pic(52.03, "e900", "RunRight", "0.00", "2.85", 1900, (int)Math.Round((52.03 - from) * 1000), "0.00", 667));
                Check(what, clean, s, "");
            }
        }

        // clear-view-4p 2027-01-02_03-03-03, 46.6 s: the host's lancer went to and fro for half a second, its walk at the first drawing, and began it again 100 ms after the
        // last Chase, as it turned. The guest's began with a word of that Chase.
        [Test]
        private static void AWalkThatBeginsWithTheLastWordOfAToAndFro()
        {
            static double At(int file) => 50 + (file - 60006) / 1000.0;
            foreach (var (what, changes, again, clean) in new[]
            {
                ("as recorded", 18, true, true), ("no to and fro before it", 2, true, false), ("the guest's does not begin again by the host's", 18, false, false),
            })
            {
                var s = new Session(0) { TripMs = 10 };
                Enemy(s.Host, "Lancer", (49, "Chase"), (52, "Idle"));
                Enemy(s.Guest, "Lancer", (49.03, "Chase"), (52.03, "Idle"));
                foreach (var (at, state) in new[] { (59425, "Chase"), (59442, "GoBack"), (59491, "Chase"), (59541, "GoBack"), (59574, "Chase"), (59624, "GoBack") })
                    if (changes > 2) s.Host.Add(New(At(at), "est", "900", state));
                for (int k = changes; k >= 0; k--) s.Host.Add(New(At(59906 - k * 16), "est", "900", k % 2 == 0 ? "Chase" : "GoBack"));
                s.Host.Add(Pic(At(59327), "e900", "RunRight", "0.00", "0.42", 321, (int)Math.Round((At(59327) - 49) * 1000), "0.00", 750));
                s.Host.Add(Pic(At(59426), "e900", "RunRight", "0.00", "0.09", 82, 99, "0.00", 750));
                s.Host.Add(Pic(At(59492), "e900", "RunRight", "0.00", "0.04", 50, 66, "0.00", 750));
                s.Host.Add(Pic(At(59543), "e900", "RunRight", "0.00", "0.02", 34, 51, "0.51", 750));
                s.Host.Add(Pic(At(59625), "e900", "RunRight", "0.00", "0.02", 66, 82, "0.50", 750));
                s.Host.Add(Pic(At(60006), "e900", "RunRight", "0.00", "0.11", 364, 381, "1.00", 750));
                s.Host.Add(Pic(52, "e900", "RunRight", "0.00", "2.60", 1950, (int)Math.Round((52 - At(60006)) * 1000), "0.00", 750));
                foreach (var (at, state) in new[] { (59516, "GoBack"), (59566, "Chase"), (59599, "GoBack"), (59914, "Chase"), (59963, "GoBack"), (59980, "Chase") }) s.Guest.Add(New(At(at), "est", "900", state));
                s.Guest.Add(Pic(At(59433), "e900", "RunRight", "0.00", "0.52", 390, (int)Math.Round((At(59433) - 49.03) * 1000), "0.00", 750));
                s.Guest.Add(Pic(At(59534), "e900", "RunRight", "0.00", "0.11", 83, 101, "1.00", 750));
                s.Guest.Add(Pic(At(59583), "e900", "RunRight", "0.00", "0.04", 32, 49, "1.00", 750));
                s.Guest.Add(Pic(At(59616), "e900", "RunRight", "0.00", "0.02", 17, 33, "1.00", 750));
                s.Guest.Add(Pic(At(59665), "e900", "RunRight", "0.00", "0.04", 34, 49, "1.00", 750));
                s.Guest.Add(Pic(At(59732), "e900", "RunRight", "0.00", "0.07", 50, 67, "1.00", 750));
                s.Guest.Add(Pic(At(59765), "e900", "RunRight", "0.00", "0.02", 18, 33, "1.00", 750));
                s.Guest.Add(Pic(At(59832), "e900", "RunRight", "0.00", "0.07", 49, 67, "1.00", 750));
                s.Guest.Add(Pic(At(59864), "e900", "RunRight", "0.00", "0.02", 17, 32, "1.00", 750));
                s.Guest.Add(Pic(At(59931), "e900", "RunRight", "0.00", "0.07", 50, 67, "1.00", 750));
                s.Guest.Add(Pic(At(59980), "e900", "RunRight", "0.00", "0.04", 33, 49, "1.00", 750));
                double from = At(59980);
                if (again)
                {
                    s.Guest.Add(Pic(At(60063), "e900", "RunRight", "0.00", "0.07", 67, 83, "1.00", 750));
                    from = At(60063);
                }
                s.Guest.Add(Pic(52.03, "e900", "RunRight", "0.00", "2.60", 1900, (int)Math.Round((52.03 - from) * 1000), "0.00", 750));
                Check(what, clean, s, "");
            }
        }

        // soak-coop-3p 2026-12-30_16-33-58, 75.8 s
        [Test]
        private static void ALateCopyPutsItsPictureBackInTheSlowMotion()
        {
            foreach (var (what, slow, begun, state, clean) in new[]
            {
                ("as recorded", true, 49.597, "AirBossGaleBlast", true), ("the other guest", true, 49.565, "AirBossGaleBlast", true), ("no slow motion", false, 49.597, "AirBossGaleBlast", false),
                ("the copy was not behind", true, 49.485, "AirBossGaleBlast", false), ("another attack", true, 49.597, "AirBossVortex", false),
            })
            {
                var s = new Session(0);
                Enemy(s.Host, "AirBoss", (49.485, "AirBossGaleBlast"), (51.60, "Idle"));
                Enemy(s.Guest, "AirBoss", (begun, state), (51.65, "Idle"));
                if (slow)
                    foreach (var (side, from, to) in new[] { (s.Host, 50.020, 50.892), (s.Guest, 50.031, 50.911) })
                    {
                        side.Add(New(from, "slow", "-", "1"));
                        side.Add(New(to, "slow", "-", "0"));
                    }
                s.Host.Add(Pic(50.000, "e900", "Backhand", "0.00", "0.70", 480, 495, "0.00", 683));
                s.Host.Add(Pic(51.456, "e900", "Backhand", "0.50", "1.59", 742, 1456, "0.00", 683));
                s.Guest.Add(Pic(50.808, "e900", "Backhand", "0.00", "0.72", 495, 1177, "0.00", 683));
                s.Guest.Add(Pic(51.600, "e900", "Backhand", "0.50", "1.60", 751, 792, "0.00", 683));
                Check(what, clean, s, "PutBackLateInSlowMotion");
            }
        }
    }
}
