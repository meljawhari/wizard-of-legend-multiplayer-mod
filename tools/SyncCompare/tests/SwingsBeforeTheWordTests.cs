// The swing of a guest's knight that sounded while the word of the blow that stopped the host's was on its way (SwingsBeforeTheWord.cs).
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SwingsBeforeTheWordTests
    {
        private static Ev New(double ms, string kind, string key, params string[] fields) => new Ev { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = fields };

        // spells-earth+fps120 2026-12-31_21-57-32, 53.4 s, and 22-51-41, 53.2 s. The times count from the host's blow.
        [Test]
        private static void ASwingMaySoundBeforeTheWordOfTheBlowThatStoppedTheHosts()
        {
            foreach (var (what, sound, heard, hostCame, copyCame, place, name, hosts, copys, struck, clean) in new[]
            {
                ("as recorded", 24, 33, 291, 317, "3.00", "KnightAttack", "Hurt", "Hurt", true, true), ("as recorded, before the blow", -3, 35, 301, 344, "3.00", "KnightAttack", "Hurt", "Hurt", true, true),
                ("the word took longer than the stream does", 24, 90, 291, 374, "3.00", "KnightAttack", "Hurt", "Hurt", true, false), ("the copy had heard of it", 24, 20, 291, 304, "3.00", "KnightAttack", "Hurt", "Hurt", true, false),
                ("the host's was far from its swing", 24, 33, 250, 317, "3.00", "KnightAttack", "Hurt", "Hurt", true, false), ("the host's was past it and made no sound", 24, 33, 330, 317, "3.00", "KnightAttack", "Hurt", "Hurt", true, false),
                ("the guest saw no blow", 24, 33, 291, 317, "3.00", "KnightAttack", "Hurt", "Hurt", true, false), ("nothing struck the host's", 24, 33, 291, 317, "3.00", "KnightAttack", "Hurt", "Hurt", false, false), ("the host's went on by itself", 24, 33, 291, 317, "3.00", "KnightAttack", "Chase", "Hurt", true, false),
                ("the copy went on by itself", 24, 33, 291, 317, "3.00", "KnightAttack", "Hurt", "Chase", true, false), ("another place", 24, 33, 291, 317, "9.00", "KnightAttack", "Hurt", "Hurt", true, false),
                ("another sound", 24, 33, 291, 317, "3.00", "MeteorLoop", "Hurt", "Hurt", true, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(-21000, "esp", Knight, "Knight", "3.00", "4.00"));
                    side.Add(New(-20000, "snd", "1", name, "3.00", "4.00", "1", "0", "0", "-1.00", "1.00")); // the name is known on both, long before
                    for (int ms = -500; ms < 0; ms += 100) side.Add(New(ms, "ene", Knight, "3.00", "4.00", "185", "Attack", "0", "AttackUp"));
                }
                s.Host.Add(New(-533, "est", Knight, "Attack"));
                if (struck) s.Host.Add(New(-1, "hit", "e" + Knight, "5", "0", "w0"));
                s.Host.Add(New(0, "est", Knight, hosts));
                s.Host.Add(New(1, "pic", "e" + Knight, "AttackUp", "0.00", "0.39", hostCame.ToString(), "533", "0.00", "750"));
                s.Guest.Add(New(-420, "est", Knight, "Attack"));
                if (what != "the guest saw no blow") s.Guest.Add(New(8, "hit", "e" + Knight, "5", "0", "w0"));
                s.Guest.Add(New(sound, "snd", "627", name, place, "4.00", "1", "0", "0", "-1.00", "0.90"));
                s.Guest.Add(New(heard, "est", Knight, copys));
                s.Guest.Add(New(heard + 10, "pic", "e" + Knight, "AttackUp", "0.00", "0.42", copyCame.ToString(), "452", "0.00", "750"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Excused.Any(e => e.Rule == "SwungBeforeTheWordOfTheBlow") == clean, $"{what}: by its own rule should be {clean}");
                T.Check(c.Mismatches.Any(m => m.Text.Contains("sound " + name)) != clean, $"{what}: clean should be {clean}");
            }
        }

        // O1148, spells-fire 2027-01-01_18-31-37, 116.3 s: frames of 20 ms, so the row of the guest's picture came 34 ms after the word. A swing that really was the guest's alone is still told.
        [Test]
        private static void TheRowOfThePictureThatTheWordEndedMayComeLate()
        {
            const string Same = "OfASwingCutOffAsItSounded", Before = "SwungBeforeTheWordOfTheBlow";
            foreach (var (what, hostCame, copyCame, lasted, next, struck, rule) in new[]
            {
                ("as recorded", 304, 324, 374, "Hurt", true, Same), ("the word took longer than one picture", 290, 324, 374, "Hurt", true, Before),
                ("the copy swung on after the word", 304, 374, 424, "Hurt", true, null), ("the host's was far from its swing", 200, 324, 374, "Hurt", true, null),
                ("the host's had swung already", 400, 324, 374, "Hurt", true, null), ("no stun was shown", 304, 324, 374, "RunRight", true, null),
                ("a picture that began after the word", 304, 324, 20, "Hurt", true, null), ("it was its last picture", 304, 324, 374, null, true, null),
                ("nothing struck the host's", 304, 324, 374, "Hurt", false, (string?)null),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(-21000, "esp", Knight, "Knight", "3.00", "4.00"));
                    side.Add(New(-20000, "snd", "1", "KnightAttack", "3.00", "4.00", "1", "0", "0", "-1.00", "1.00"));
                    for (int ms = -300; ms < 0; ms += 100) side.Add(New(ms, "ene", Knight, "3.00", "4.00", "190", "Attack", "3", "AttackRight"));
                    for (int ms = -300; ms < 300; ms += 117) side.Add(New(ms, "feel", "-", "frameMs", "17.20"));
                }
                s.Host.Add(New(-382, "est", Knight, "Attack"));
                if (struck) s.Host.Add(New(0, "hit", "e" + Knight, "4", "0", "w0"));
                s.Host.Add(New(0, "est", Knight, "Hurt"));
                s.Host.Add(New(2, "pic", "e" + Knight, "AttackRight", "0.00", "0.41", hostCame.ToString(), "383", "1.00", "750"));
                s.Guest.Add(New(-311, "est", Knight, "Attack"));
                s.Guest.Add(New(-13, "hit", "e" + Knight, "4", "0", "w0"));
                s.Guest.Add(New(41, "snd", "2198", "KnightAttack", "3.00", "4.00", "1", "0", "0", "-1.00", "0.85"));
                s.Guest.Add(New(43, "est", Knight, "Hurt"));
                s.Guest.Add(New(77, "pic", "e" + Knight, "AttackRight", "0.00", "0.43", copyCame.ToString(), lasted.ToString(), "1.00", "750"));
                if (next != null) s.Guest.Add(New(253, "pic", "e" + Knight, next, "0.00", "0.66", "164", "176", "0.00", "250"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                foreach (string one in new[] { Same, Before }) T.Check(c.Excused.Any(e => e.Rule == one) == (one == rule), $"{what}: {one} should be {one == rule}");
                T.Check(c.Mismatches.Any(m => m.Text.Contains("sound KnightAttack")) == (rule == null), $"{what}: told should be {rule == null}");
            }
        }

        private const string Knight = "16384";
    }
}
