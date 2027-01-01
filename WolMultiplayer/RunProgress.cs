using System.IO;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // How far the host's run is. The game derives the difficulty from it: enemy health and colours,
    // boss moves, the stage shown while loading, what the run history stores. It counts the
    // tiers in NextLevelLoader.LoadNextLevel, which guests do not run, so without this a guest stays
    // in the first tier for the whole run. Travels at the end of PvpMode, before every level load,
    // with the winner of a finished run (RunEnd).
    internal static class RunProgress
    {
        private const int MaxTier = 10;
        private const int MaxStage = 100;
        private const int MaxStartingDifficulty = 10;

        // joiner: the host already is in the level that the receiver is about to load.
        // LoadLevel counts the stage up, so the receiver needs the number from before.
        internal static void Write(BinaryWriter w, bool joiner)
        {
            int stage = GameController.stageCount;
            if (joiner && stage > 0 && Globals.InGameScene(SceneManager.GetActiveScene().name)) stage--;
            w.Write(GameController.loopCount);
            w.Write(GameController.tierCount);
            w.Write(stage);
            w.Write(GameController.startingDifficulty);
            w.Write(EnemyGlobalStatManager.useDiffScaling);
            w.Write(Level.isBossRushMode);
            RunEnd.Write(w, EndingSync.State);
        }

        internal static void ReadAndApply(BinaryReader r)
        {
            int loop = ReadCount(r, int.MaxValue);
            int tier = ReadCount(r, MaxTier);
            int stage = ReadCount(r, MaxStage);
            int starting = ReadCount(r, MaxStartingDifficulty);
            bool steeper = r.ReadBoolean();
            bool bossRush = r.ReadBoolean();
            RunEnd end = RunEnd.Read(r);
            GameController.loopCount = loop;
            GameController.tierCount = tier;
            GameController.stageCount = stage;
            GameController.startingDifficulty = starting;
            EnemyGlobalStatManager.useDiffScaling = steeper;
            Level.isBossRushMode = bossRush;
            EndingSync.Follow(end);
        }

        // A guest whose session ended. The game itself resets the rest on the way to the title screen.
        internal static void Reset() => GameController.startingDifficulty = 0;

        // Both roles, for the log: the same line on both sides means the same enemies.
        internal static string Describe() =>
            $"loop={GameController.loopCount} tier={GameController.tierCount} stage={GameController.stageCount} " +
            $"difficulty={GameController.CurrentDifficulty} enemyHp+{EnemyGlobalStatManager.healthMod.modValue:F0}";

        private static int ReadCount(BinaryReader r, int max)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > max) throw new InvalidDataException("run progress out of range: " + n);
            return n;
        }
    }
}
