// Stand-ins for the game, Harmony and the parts of the mod that touch wizards and levels, so that
// NetManager.cs, WorldReplay.cs, PluginPump.cs, ReconnectFlow.cs and VersusRound.cs run here
// unchanged. They only remember what they were told; see tests/WholeSession*.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace UnityEngine
{
    public class Object
    {
        public static readonly List<object> InScene = new List<object>();
        public static int Searches;
        public static T? FindObjectOfType<T>() where T : class => FindObjectsOfType<T>().FirstOrDefault();
        public static T[] FindObjectsOfType<T>() where T : class { Searches++; return InScene.OfType<T>().ToArray(); }
    }

    public class MonoBehaviour : Object { }

    public static class Mathf
    {
        public static int Max(int a, int b) => Math.Max(a, b);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
    }
}

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public string name;
        public int buildIndex => 0;
        public static bool operator ==(Scene a, Scene b) => a.name == b.name;
        public static bool operator !=(Scene a, Scene b) => a.name != b.name;
        public override bool Equals(object? other) => other is Scene scene && scene == this;
        public override int GetHashCode() => name?.GetHashCode() ?? 0;
    }

    public static class SceneManager
    {
        public static string Active = "TitleScreen";
        public static Scene GetActiveScene() => new Scene { name = Active };
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string method) { } }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPriority : Attribute { public HarmonyPriority(int priority) { } }
    public static class Priority { public const int First = 0; }

    public sealed class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }

    public sealed class Harmony
    {
        public void Patch(MethodBase original, HarmonyMethod? prefix = null, HarmonyMethod? postfix = null,
                          HarmonyMethod? finalizer = null) { }
    }

    public static class AccessTools
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public delegate ref TField FieldRef<TOwner, TField>(TOwner owner);

        public static FieldInfo Field(Type type, string name) =>
            type.GetField(name, All) ?? throw new MissingFieldException(type.Name, name);
        public static MethodInfo Method(Type type, string name) =>
            type.GetMethod(name, All) ?? throw new MissingMethodException(type.Name, name);
        public static Type? FirstInner(Type type, Func<Type, bool> wanted) => type.GetNestedTypes(All).FirstOrDefault(wanted);
        public static Type[] GetTypesFromAssembly(Assembly assembly) => assembly.GetTypes();

        public static FieldRef<TOwner, TField> FieldRefAccess<TOwner, TField>(string name)
        {
            var body = new DynamicMethod(name, typeof(TField).MakeByRefType(), new[] { typeof(TOwner) }, typeof(TOwner), true);
            var il = body.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldflda, Field(typeof(TOwner), name));
            il.Emit(OpCodes.Ret);
            return (FieldRef<TOwner, TField>)body.CreateDelegate(typeof(FieldRef<TOwner, TField>));
        }
    }

    // Only for the picture on the loading screen, which nobody looks at here.
    public sealed class Traverse
    {
        public static Traverse Create(object o) => new Traverse();
        public Traverse Field(string name) => this;
        public Traverse Method(string name) => this;
        public object? GetValue() => null;
    }
}

public sealed class LoadingScreen { public static bool loading; public GameProgressBoard? gameProgressBoard; }
public sealed class GameProgressBoard { public void InitializeTierOrders() { } }
public static class LayoutGenerator { public static bool isGenerating; }
public static class NextLevelLoader { public static bool InTierScene(string scene) => scene.StartsWith("Tier"); }
public static class SoundManager
{
    public static readonly List<string> Played = new List<string>();
    public static void PlayBGM(string name) { }
    public static void PlayAudio(string name, float pitch, bool loops, float at, float volume) => Played.Add(name);
}
public static class TextManager { public static string GetUIText(string id) => "<" + id + ">"; }

public static class GameUI
{
    public static object? dialogManager = new object();
    public static readonly List<string> Notices = new List<string>();
    public static string noticeText = "";
    public static void BroadcastNoticeMessage(string text) => Notices.Add(noticeText = text);
    public static void BroadcastNoticeMessage(string text, float seconds) => BroadcastNoticeMessage(text);
}

public sealed class Fsm
{
    public string currentStateName = "Idle";
    public void ChangeState(string name) => currentStateName = name;
}

public sealed class Player
{
    public int playerID;
    public Fsm fsm = new Fsm();
}

public sealed class GameController
{
    public static GameController? Instance = new GameController();
    public static string? queuedLevelName = "";
    public static void Quit() { }
    public static object? cameraController = new object();
    public static LoadingScreen? loadingScreen = new LoadingScreen();
    public static List<string> levelNameList = new List<string>();
    public static Player[] activePlayers = new Player[0], playerScripts = new Player[4];

    // A load ends at once.
    public static readonly List<string> Loaded = new List<string>();
    public static Exception? LoadFails;
    public static Action? Loading;
    public static void LoadLevel(string givenLevelName)
    {
        if (LoadFails != null) throw LoadFails;
        Loading?.Invoke();
        Loaded.Add(givenLevelName);
        UnityEngine.SceneManagement.SceneManager.Active = givenLevelName;
    }
}

public class Hazard
{
    public enum ActivationState { Deactivated, Windup, Activated }
    public static ActivationState globalState, globalAltPri, globalAltSec, gRapidAltPri, gRapidAltSec;
    public static void HandleGlobalTime() { }
}

public sealed class PvpController
{
    public bool playersReady, matchInProgress, matchOver;
    public int[] playerWinCounts = new int[0];
    public int maxRoundCount = 5, numberOfPlayers = 2, roundCounter = 1;
    public Player? playerCheck = null;

    public readonly List<string> Did = new List<string>();
    public void StopAllCoroutines() => Did.Add("stop");
    public void ResetStage(bool fullReset) => Did.Add(fullReset ? "reset all" : "reset");

    public bool applyAirRoomBuffs, applyEarthRoomBuffs, applyFireRoomBuffs;
    public void ApplyAirBuffs() => Did.Add("air buffs");
    public void ApplyEarthBuffs() => Did.Add("earth buffs");
    public void ApplyFireBuffs() => Did.Add("fire buffs");
    public void TogglePlayerInvulnerable(bool status) => Did.Add("invulnerable " + status);
    public System.Collections.IEnumerator StartBattle() { yield break; }
    public void StartCoroutine(System.Collections.IEnumerator steps) => Did.Add("countdown");
}

namespace WolMultiplayer
{
    internal static class PluginInfo { internal const string Version = "9.9.9"; }

    // The clock of the world: it stands while a host has paused alone (Network/WorldClock.cs). Here StoodAtMs, 0 = it runs.
    internal static class PauseSync
    {
        internal static long StoodAtMs;
        internal static long WorldMs => StoodAtMs != 0 ? StoodAtMs : Network.NetManager.LocalClockMs + Network.NetManager.HostClockOffsetMs;
    }

    internal static class InputCapture
    {
        internal static int Asked, Sent; // how often the stages came by
        internal static void PollScriptedProvider() => Asked++;
        // The order is wire contract, so it is written out here: a reorder in the mod is not
        // caught, a reorder in InputState is.
        internal static readonly string[] GameplayActions =
            { "Skill0", "Skill1", "Skill2", "Skill3", "Skill4", "Skill5", "Interact", "Confirm" };
        internal static void FlushAndSend() => Sent++;
    }

    internal static class SurvivalRoomSync { internal static byte PullsOf(int slot) => 0; internal static byte PullsBehind() => 0; }

    internal static class WizardHitSync { internal static ushort LastBlow(int slot) => 0; }

    internal static class UpgradeWaits
    {
        internal static void EndFor(int slot, int skill) { }
    }

    internal static class SwingWays
    {
        internal static byte Aiming(int slot) => 0;
        internal static byte AimingDash(int slot) => 0;
        internal static int FirstOfPress(int slot) => -1;
        internal static ushort Pointing(int slot, out int first) { first = -1; return 0; }
    }

    internal static class VolleyShots
    {
        internal static int CutByPress(int slot) => 0;
        internal static bool Owes(int slot, int firedThere) => false;
        internal static bool FireNow(int slot) => false;
        internal static int NextShot(int slot) => 0;
    }
    internal static class ColdDashes { internal static bool OwnWasPlain(int skill, ushort press) => false; }
    internal static class RunOuts { internal static UnityEngine.Vector2 Stick(int slot, UnityEngine.Vector2 arrived, Network.RunOut told) => arrived; }
    internal static class RunSlide { internal static UnityEngine.Vector2 Stick(int slot, UnityEngine.Vector2 arrived) => arrived; }
    internal static class OwnActionPrediction
    {
        internal static bool UsedSignature(int slot, int skill) => false;
        internal static bool MayUseSignature(int slot) => false;
        internal static void UseWithPress(int slot) { }
        internal static int StartsAnew => -1;
        internal static bool SignsLater(int skill) => false;
        internal static bool SignsAfterTheDash(int skill) => false;
        internal static bool Lifts(int slot, int skill) => false;
        internal static void PressSent(ushort seq, int signs) { }
    }
    internal static class AttackDice { internal static int Begun; internal static int CastsSincePress(int slot, int skill) => Begun; internal static int RealCastsSincePress(int slot, int skill) => Begun; }
    internal static class RefusedCounts { private static readonly Network.PressCasts None = new Network.PressCasts(); internal static Network.PressCasts Of(int slot, int skill) => None; }
    internal static class CastHands
    {
        internal static int Told = -1; // how many casts in a row its player's screen has named
        internal static void InARow(int slot, int skill, out int here, out int there) { here = AttackDice.CastsSincePress(slot, skill); there = Told; }
        internal static bool NextHasBegun(int slot, int skill, out byte cut) { cut = 0; return false; }
    }
    internal static class HeldCasts { internal static bool IsWaiting(int slot, int skill, ushort press) => false; internal static bool Waits(int slot, string button) => false; }
    internal static class SteamInvites
    {
        internal static Network.SteamTransport? CreateTransport(Network.JoinTarget? target) => Steam;
        internal static Network.SteamTransport? Steam;
        internal static void Quit() { }
    }
    internal static class QuitLog { internal static void Step(string what) { } }
    internal static class RunRestore { internal static bool KeepBack(int slot, byte[] config) => false; }
    internal static class GuestClaims { internal static byte[] Correct(int slot, byte[] data) => data; } // its rules: LoadoutClaim
    internal static class SurvivalRoomRecordPatch { internal static void ResetSeen() { } }
    internal static class P2JoinPatch { internal static void TickDirectSpawns() { } }
    internal static class PvpSkillDropRelayPatch { internal static void ClientApply(byte[] data) { } }
    internal static class MuseumSync { internal static void SendTo(int connId, string scene) { } }
    internal static class EndingSync { internal const string CreditsScene = "Credits"; }
    internal static class PlayerNames { internal static string Of(int slot) => "Name" + slot; }
    internal static class SpawnApplier { internal static void Apply(Network.SpawnData data) { } }

    internal static class GuestFloor
    {
        internal static void Fail(string reason) { }
        internal static void Finish() { }
    }

    internal static class PvpModePatch
    {
        internal static void ClientHoldCoopFlag() { }
        internal static void LogChanges() { }
        internal static byte[]? Applied;
        internal static void ClientApply(byte[] data) => Applied = data;
        internal static int AppliedAgain;
        internal static void ClientApplyAgain() => AppliedAgain++;
        internal static void ForgetApplied() { }
        internal static void SendPvpModeTo(int connId) { }
    }

    internal static class PickupSyncPatch
    {
        internal static void PumpRetries() { }
        internal static void Receive(int senderSlot, byte[] data) { }
        internal static void ApplySkillPickup(byte[] data) { }
    }

    internal static class PvpWinTokenWidenPatch
    {
        internal static void Hang(PvpController ctrl, int slot) => ctrl.Did.Add($"token {slot}/{ctrl.playerWinCounts[slot]}");
        internal static void TakeOff(PvpController ctrl, int slot) => ctrl.Did.Add($"no tokens {slot}");
    }

    internal static class GoneThings
    {
        internal static bool IsGone(object thing) => false;
    }

    internal static class PvpMatchEnd
    {
        internal static bool RelayDrivenReset, ClientRelayLoad;
        internal static PvpController? Controller;
        internal static bool PromptActive() => false;
        internal static void ResetPromptGuards() { }
    }

    internal static class TitleScreenPatch
    {
        internal static bool IsQuiet => UnityEngine.SceneManagement.SceneManager.Active == "TitleScreen";
    }

    internal static class Departures
    {
        internal static bool IsAway(int slot) => false;
    }

    internal static class LobbyScreen
    {
        internal static string? Message;
        internal static void ShowMessage(string text) => Message = text;
        internal static void ClearMessage() => Message = null;
    }
}

namespace WolMultiplayer.Diagnostics
{
    internal static class SyncRecorder { internal static void FinishSaves() { } }
}

namespace WolMultiplayer.Network
{
    internal static class LayoutReplay
    {
        internal static bool HasPendingOffset;
        internal static void BeginRecording() { }
    }

    internal static class SpawnSync
    {
        internal static bool ClientLevelReady;
        internal static void Reset() => ClientLevelReady = false;
    }

    [ModFeature]
    internal static class PlayerConfigSync
    {
        internal static readonly List<int> Forgotten = new List<int>();
        private static void OnPlaceFreed(int slot) => Forgotten.Add(slot);
        internal static byte Own;
        internal static readonly byte[] Arrived = new byte[NetManager.MaxSlots];
        internal static byte NumberForPress() => Own;
        internal static byte NumberOf(int slot) => Arrived[slot];
        internal static void Reset() { }
        internal static void Update() { }
    }

    internal static class EnemyStateSync
    {
        internal const int FloorMark = -1;
        internal static void HostTick() { }
        internal static void ClientTick() { }
    }

    internal static class PlayerStateSync
    {
        internal static readonly List<ushort> Ignored = new List<ushort>();
        private static readonly ShotAims Aims = new ShotAims();

        internal static void IgnoreUpTo(ushort number) => Ignored.Add(number);
        internal static void HostSend() { }
        internal static void ClientApply(byte[] data, System.Collections.Generic.List<byte[]>? passed = null) { }
        internal static bool IsFallen(int slot) => false;
        internal static bool IsFlyingBack(int slot) => false;
        internal static bool IsStunned(int slot) => false;
        internal static bool EndsItsStun(int slot, int skill) => false;
        internal static bool HealsInstead(int slot) => false;
        internal static bool IsFreeTooSoon(int slot) => false;
        internal static int Casting = -1;
        internal static int CastingSlot(int slot) => Casting;
        internal static int? Button; // of the running cast, if its arcana was swapped out
        internal static int ButtonOfCast(int slot) => Button ?? Casting;
        internal static bool Slides(int slot) => false;
        internal static bool Parries(int slot) => false;
        internal static void EndExtraCast(int slot) { }
        internal static bool ShotAim(int slot, out UnityEngine.Vector2 aim) { aim = default; return false; }
        internal static ShotAims AimsOf(int slot) => Aims;
        internal static int ColdRestMs(int slot, int skill) => 0;
        internal static bool DoesNothing(int slot, int skill, ushort press) => false;
        internal static bool MayComeAfterAll(int slot, int skill, ushort press) => false;
        internal static StunnedInput.Fate FateOf(int slot, ushort seq, ushort blow, int signature) => StunnedInput.Fate.Works;
        internal static void EndStun(int slot) { }
    }
}
