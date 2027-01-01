using System.Collections.Generic;
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EnemyMaxHealthTests
    {
        private static List<EnemyStateEntry> Enemies(int count)
        {
            var list = new List<EnemyStateEntry>();
            for (int i = 0; i < count; i++)
                list.Add(new EnemyStateEntry { Id = (ushort)i, X = i, Y = -i, Facing = 1, Hp = 100 + i, MaxHp = 450 + i, StateSeq = 7, State = "Attack" });
            return list;
        }

        [Test]
        private static void MaximumSurvivesTheWire()
        {
            var got = new List<EnemyStateEntry>();
            var entries = new List<EnemyStateEntry>();
            foreach (byte[] message in EnemyWire.WriteState(3, Enemies(300)))
            {
                T.Equal((ushort)3, EnemyWire.ReadState(message, entries), "tick");
                got.AddRange(entries);
            }
            T.Equal(300, got.Count, "enemies");
            for (int i = 0; i < got.Count; i++)
            {
                T.Equal(100 + i, got[i].Hp, "hp");
                T.Equal(450 + i, got[i].MaxHp, "maximum");
                T.Equal("Attack", got[i].State, "state");
            }
        }

        [Test]
        private static void FlagsShareTheFacingByte()
        {
            var sent = Enemies(2);
            var ultimate = sent[1];
            ultimate.Facing = 4;
            ultimate.Ultimate = true;
            sent[1] = ultimate;
            var bare = sent[0];
            bare.Choice = true;
            bare.Target = 2;
            sent[0] = bare;
            var got = new List<EnemyStateEntry>();
            EnemyWire.ReadState(EnemyWire.WriteState(3, sent)[0], got);
            T.Equal(false, got[0].Ultimate, "ordinary attack");
            T.Equal(true, got[1].Ultimate, "ultimate");
            T.Equal((byte)4, got[1].Facing, "facing");
            T.Equal(true, got[0].Choice, "it had decided");
            T.Equal(false, got[1].Choice, "it had not");
            T.Equal((byte)2, got[0].Target, "target beside it");
        }

        [Test]
        private static void SummoningCardSurvivesTheWire()
        {
            foreach (bool sent in new[] { true, false })
            {
                EnemyWire.ReadSpawn(EnemyWire.WriteSpawn(20000, "Ghoul", 1f, 2f, new ParentRef(), sent),
                    out int id, out string key, out _, out _, out _, out bool card, out _);
                T.Equal(20000, id, "id");
                T.Equal("Ghoul", key, "key");
                T.Equal(sent, card, "card");
            }
        }

        [Test]
        private static void CutMessageThrows()
        {
            byte[] message = EnemyWire.WriteState(3, Enemies(1))[0];
            System.Array.Resize(ref message, message.Length - 9);
            T.Throws<EndOfStreamException>(() => EnemyWire.ReadState(message, new List<EnemyStateEntry>()), "cut message");
        }
    }
}
