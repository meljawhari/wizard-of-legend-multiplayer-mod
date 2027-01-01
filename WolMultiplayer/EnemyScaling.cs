using BepInEx.Configuration;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Host option "Tougher Enemies": keeps the amount of enemy health per wizard at what the game has
    // for two. The game knows only one or two players and gives ordinary enemies and bosses the same
    // health for both, so nothing changes below three wizards.
    //
    // Only the host does this. A guest shows the health and the maximum it is sent (EnemyState), also when its copy starts.
    [ModFeature]
    internal static class EnemyScaling
    {
        internal const byte SettingId = 17;
        private const string ModId = "MultiplayerEnemyHealth";
        private const int GamePlayers = 2;

        private static bool _on; // read once per level, so a level is not half and half

        private static void Init(ConfigFile cfg)
        {
            Settings.Register(new SettingDef
            {
                Id = SettingId, Section = "Session", Key = "TougherEnemies",
                Owner = SettingOwner.Host, Kind = SettingKind.Bool, Default = false,
                Apply = SettingApply.NextScene, Synced = true,
                Label = "Tougher Enemies",
                Help = "Enemies have 1.5 times the health with three wizards, twice the health with four.",
            });
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Enemy), "ApplyGlobalStats"),
                postfix: new HarmonyMethod(typeof(EnemyScaling), nameof(AfterGlobalStats)));
        }

        private static void OnSceneLoaded(string scene)
        {
            _on = Settings.GetBool(SettingId);
            if (NetManager.IsHost && Globals.InGameScene(scene))
                Plugin.Log.LogInfo($"[Scaling] {(_on ? "on" : "off")}, {Players} wizards, enemy health x{(_on ? Factor(Players) : 1f)}");
        }

        internal static int Players => NetManager.PeerSlotCount + 1;

        internal static float Factor(int players) => players > GamePlayers ? players / (float)GamePlayers : 1f;

        private static float FactorOf(Enemy enemy)
        {
            if (!_on || !NetManager.IsHost || !GameController.coopOn || GameController.pvp) return 1f;
            return enemy is TrainingDummy ? 1f : Factor(Players); // for practice: the number that it shows at the end is the damage
        }

        /// <summary>Host: guests cannot know the health of this new enemy. It has it now, and not only as it starts; that changes nothing then, as each mod is there once.</summary>
        internal static bool GivesHealthNow(Enemy enemy)
        {
            if (FactorOf(enemy) <= 1f) return false;
            GlobalStats.Invoke(enemy, null);
            return true;
        }

        private static readonly System.Reflection.MethodInfo GlobalStats = AccessTools.Method(typeof(Enemy), "ApplyGlobalStats");

        // Runs in Enemy.Start. An enemy in a room nobody has entered yet starts later, with the
        // number of wizards at that time.
        private static void AfterGlobalStats(Enemy __instance)
        {
            if (NetManager.IsConnected && !NetManager.IsHost) EnemyStateSync.KeepHostsHealth(__instance);
            float factor = FactorOf(__instance);
            if (factor <= 1f) return;
            // LateMultiplicative comes after everything the game adds, now or later (boss phases).
            // fillToNewMax like the game's own health modifier: recalculating must not leave a gap.
            __instance.health.healthStat.AddMod(new NumVarStatMod(ModId, factor - 1f, 0,
                VarStatModType.LateMultiplicative, true));
        }
    }
}
