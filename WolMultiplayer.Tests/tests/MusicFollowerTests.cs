using System;
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class MusicFollowerTests
    {
        private const float Wait = MusicFollower.PatienceSec;

        // A guest joins a versus arena in the middle of a round: its scene began with "Hub", the host has long gone on to "Boss".
        [Test]
        private static void WhoComesLaterFollowsTheHost()
        {
            var music = new MusicFollower();
            music.Asked("Hub", 100f);
            T.Check(music.Due("PvPArena", false, 200f) == null, "the host has said nothing");
            music.Hear("PvPArena", "Boss", 200f);
            T.Check(music.Due("PvPArena", false, 200f + Wait - 0.1f) == null, "its own game may still change it");
            T.Equal("Boss", music.Due("PvPArena", false, 200f + Wait), "the host's");
            music.Asked("Boss", 200f + Wait);
            T.Check(music.Due("PvPArena", false, 300f) == null, "done");
        }

        [Test]
        private static void ItsOwnChangeBeginsTheTimeAnew()
        {
            var music = new MusicFollower();
            music.Hear("Ice", "Boss", 10f);
            music.Asked("", 14f);
            T.Check(music.Due("Ice", false, 10f + Wait) == null, "a moment of silence before the fight");
            music.Asked("Boss", 16f);
            T.Check(music.Due("Ice", false, 60f) == null, "then the same");
        }

        [Test]
        private static void AnotherSceneOrALoadIsNotCompared()
        {
            var music = new MusicFollower();
            music.Asked("Ice", 0f);
            music.Hear("Earth", "Earth", 0f);
            T.Check(music.Due("Ice", false, 60f) == null, "the host is on the next floor already");
            T.Check(music.Due("Earth", true, 61f) == null, "still loading");
            T.Check(music.Due("Earth", false, 61f + Wait - 0.1f) == null, "the time begins when it is there");
            T.Equal("Earth", music.Due("Earth", false, 61f + Wait), "then it counts");
            music.Forget();
            T.Check(music.Due("Earth", false, 200f) == null, "no session");
        }

        [Test]
        private static void SilenceIsATrackToo()
        {
            var music = new MusicFollower();
            music.Hear("InitialLoad", "", 0f);
            T.Check(music.Due("InitialLoad", false, 60f) == null, "neither game has asked for anything yet");
            music.Asked("Hub", 0f);
            music.Hear("Hub", "", 0f);
            T.Equal("", music.Due("Hub", false, Wait), "silence");
        }

        [Test]
        private static void GoesOverTheWire()
        {
            MusicWire.Read(MusicWire.Write("PvPArena", ""), out string scene, out string track);
            T.Equal("PvPArena", scene, "scene");
            T.Equal("", track, "track");
            MusicWire.Read(MusicWire.Write("Ice", new string('x', MusicWire.MaxName + 1)), out scene, out track);
            T.Equal("", track, "a name that every guest would refuse is not sent");
            byte[] good = MusicWire.Write("Ice", "Boss"), more = new byte[good.Length + 1];
            Array.Copy(good, more, good.Length);
            Refused(more, "more than two names");
            for (int length = 0; length < good.Length; length++)
            {
                byte[] cut = new byte[length];
                Array.Copy(good, cut, length);
                Refused(cut, $"cut after {length}");
            }
        }

        private static void Refused(byte[] data, string what)
        {
            try { MusicWire.Read(data, out _, out _); }
            catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException) { return; }
            T.Check(false, what + " is read");
        }
    }
}
