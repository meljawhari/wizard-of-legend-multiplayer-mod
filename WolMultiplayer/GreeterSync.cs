using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Tomi, Mimi and Ward of the hub come out when a wizard first walks up, or buys at their shelves. Each screen saw that for itself:
    // a guest that stops at the very edge of the area is a little further on its own screen than on the others, and Ward stood there
    // alone (hub-places 2026-12-28_19-24-45: 8 s before the host). Whoever comes out on one screen comes out on all of them now.
    [ModFeature]
    internal static class GreeterSync
    {
        private const float LookSec = 0.25f;

        private sealed class One
        {
            public byte Bit;
            public string Speaker = "";
            public FieldInfo Out = null!;
            public MethodInfo Spawn = null!;
        }

        private static readonly One[] All =
        {
            Of(Greeters.Tomi, "SpellBook", typeof(SkillStoreItem), "tomiSpawned", "SpawnTomi"),
            Of(Greeters.Mimi, "Mimic", typeof(ItemStoreItem), "mimiSpawned", "SpawnMimi"),
            Of(Greeters.Ward, "Wardrobe", typeof(OutfitStoreItem), "wardSpawned", "SpawnWard"),
        };

        private static readonly Greeters State = new Greeters();
        private static float _nextLook;

        private static One Of(byte bit, string speaker, System.Type shelf, string field, string spawn) =>
            new One { Bit = bit, Speaker = speaker, Out = AccessTools.Field(shelf, field), Spawn = AccessTools.Method(shelf, spawn) };

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.Greeters, (from, data) =>
            {
                if (NetManager.IsHost) State.HearGuest(Greeters.Read(data));
                else State.HearHost(Greeters.Read(data));
            });
            WorldReplay.Served += (connId, slot) => NetManager.SendToSlot(slot, MsgType.Greeters, Greeters.Write(Shown()));
            Pump.Add(961, "greeters", () => Tick());
        }

        private static void OnSceneLoaded(string scene)
        {
            if (NetManager.IsHost && SceneManager.GetActiveScene().name == scene) State.ForgetDue();
        }

        private static void OnSessionEnd()
        {
            State.Clear();
            _nextLook = 0f;
        }

        private static byte Shown() => (byte)All.Where(one => (bool)one.Out.GetValue(null)).Sum(one => one.Bit);

        private static void Tick()
        {
            if (!NetManager.SessionActive || NetManager.State == ConnectionState.Idle || LoadingScreen.loading || Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + LookSec;
            byte shown = Shown();
            byte? news = NetManager.IsHost ? State.HostNews(shown) : State.GuestNews(shown);
            if (news != null) NetManager.SendMsg(MsgType.Greeters, Greeters.Write(news.Value));
            byte due = State.Due(shown);
            if (due == 0) return;
            var spawners = Object.FindObjectsOfType<NPCSpawner>(); // only while somebody is due: there are none outside the hub
            foreach (One one in All)
            {
                if ((due & one.Bit) == 0 || !spawners.Any(spawner => spawner.speakerID == one.Speaker)) continue;
                State.CameOut(one.Bit);
                one.Out.SetValue(null, true);
                one.Spawn.Invoke(null, null);
            }
        }
    }
}
