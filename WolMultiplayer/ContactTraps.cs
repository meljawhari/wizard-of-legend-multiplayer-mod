using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Traps that go off when somebody steps on them: the gas, fire and ice of the arenas and floors (Hazard), floor spikes, the ice traps of a frost archer.
    // Each screen set them off by where it had the wizards. A few centimetres at the edge decide: in versus-match 2026-12-28_01-06-41 (291.4 s) the
    // gas rose on the host and killed a wizard, no guest saw any, and 2.1 s later it rose on all three guests and hurt nobody.
    // So only the host's steps count. It tells them (MsgType.TrapSprung), and the guest lets the game do the rest. The warning before the gas comes together with the
    // host's hits, as late as they do.
    // Ice traps of a wizard's own arcana burst after half a second anyway and stay as they are.
    [ModFeature]
    internal static class ContactTraps
    {
        private const float SamePlace = 0.5f, SameThrow = 1f; // an ice trap was thrown

        private static readonly AccessTools.FieldRef<Hazard, bool> Triggered = AccessTools.FieldRefAccess<Hazard, bool>("hazardTriggered");
        private static readonly AccessTools.FieldRef<Hazard, bool> Changes = AccessTools.FieldRefAccess<Hazard, bool>("queueStateChange");
        private static readonly AccessTools.FieldRef<Hazard, Hazard.ActivationState> State = AccessTools.FieldRefAccess<Hazard, Hazard.ActivationState>("currentState");
        private static readonly AccessTools.FieldRef<Hazard, Collider2D> Plate = AccessTools.FieldRefAccess<Hazard, Collider2D>("activationCollider");
        private static readonly AccessTools.FieldRef<FloorSpike, FloorSpike.FloorSpikeState> SpikeState = AccessTools.FieldRefAccess<FloorSpike, FloorSpike.FloorSpikeState>("currentState");
        private static readonly AccessTools.FieldRef<IceTrap, bool> Burst = AccessTools.FieldRefAccess<IceTrap, bool>("explodeCompleted");
        private static readonly AccessTools.FieldRef<IceTrap, bool> AtWizards = AccessTools.FieldRefAccess<IceTrap, bool>("attackAllies");
        private static readonly MethodInfo Prime = AccessTools.Method(typeof(FloorSpike), "Prime"), ComeOut = AccessTools.Method(typeof(FloorSpike), "Activate"),
                                           Explode = AccessTools.Method(typeof(IceTrap), "Explode");

        private sealed class News
        {
            public Sprung Trap;
            public bool Earlier;
            public float Received; // unscaled time
        }

        private static readonly List<Sprung> _toSend = new List<Sprung>(); // host
        private static readonly List<News> _news = new List<News>();       // guest; only the host's NewFloor empties it

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static bool Hosting => NetManager.IsHost && NetManager.HostsSession;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.TrapSprung, (from, data) => GuestReceive(TrapSprungWire.Read(data)));
            WorldReplay.Served += (connId, slot) => SendSpikesTo(slot);
            Pump.Add(659, "contact traps", () => Tick());
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ContactTraps), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Hazard), "OnTriggerEnter2D"), prefix: Own(nameof(TrapPrefix)), postfix: Own(nameof(TrapPostfix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FloorSpike), "OnTriggerEnter2D"), prefix: Own(nameof(SpikesPrefix)), postfix: Own(nameof(SpikesPostfix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(IceTrap), "OnTriggerEnter2D"), prefix: Own(nameof(IceTrapPrefix)), postfix: Own(nameof(IceTrapPostfix)));
        }

        private static void OnSceneLoaded(string scene)
        {
            // A scene loaded on top of the current one leaves the floor as it is.
            if (SceneManager.GetActiveScene().name == scene) NewFloor();
        }

        // The rooms are thrown away and built anew: a guest looked for what broke in the first ones (chest-sync 2026-12-30_20-19-09).
        private static void OnLayoutAgain() => NewFloor();

        private static void NewFloor()
        {
            _toSend.Clear();
            if (Hosting) NetManager.SendMsg(MsgType.TrapSprung, TrapSprungWire.Write(new SprungMessage { NewFloor = true }));
        }

        private static void OnSessionEnd()
        {
            _toSend.Clear();
            _news.Clear();
        }

        // ---- somebody steps on one ----

        private static bool TrapPrefix(Hazard __instance, out bool __state)
        {
            __state = Triggered(__instance);
            return !IsGuest;
        }

        private static void TrapPostfix(Hazard __instance, bool __state)
        {
            if (Hosting && !__state && Triggered(__instance)) Tell(SprungKind.Trap, __instance);
        }

        private static bool SpikesPrefix(FloorSpike __instance, out bool __state)
        {
            __state = AreIn(__instance);
            return !IsGuest;
        }

        private static void SpikesPostfix(FloorSpike __instance, bool __state)
        {
            if (Hosting && __state && !AreIn(__instance)) Tell(SprungKind.Spikes, __instance);
        }

        private static bool IceTrapPrefix(IceTrap __instance, out bool __state)
        {
            __state = Burst(__instance);
            return !IsGuest || !AtWizards(__instance);
        }

        private static void IceTrapPostfix(IceTrap __instance, bool __state)
        {
            if (Hosting && !__state && AtWizards(__instance) && Burst(__instance)) Tell(SprungKind.IceTrap, __instance);
        }

        private static bool AreIn(FloorSpike spikes) => SpikeState(spikes) == FloorSpike.FloorSpikeState.Disabled;

        private static bool SetOffBySteps(FloorSpike spikes) => spikes.mode == FloorSpike.FloorSpikeMode.Trigger;

        private static void Tell(SprungKind kind, Component trap)
        {
            _toSend.Add(At(kind, trap));
            ThrottledLog.Info("trap-sprung", $"[Traps] {trap.name} at {(Vector2)trap.transform.position} was set off.");
        }

        private static Sprung At(SprungKind kind, Component trap)
        {
            Vector2 at = trap.transform.position;
            return new Sprung { Kind = kind, X = at.x, Y = at.y, Number = NumberOf(trap) };
        }

        // Three fly from one throw, and two throws can lie in one place. Its flight is what was numbered as it was thrown.
        private static int NumberOf(Component trap) =>
            trap is IceTrap ice && ice.GetComponent<ThrownItem>() is ThrownItem thrown && thrown != null ? AttackDice.SeedOf(thrown) : 0;

        private static void Tick()
        {
            if (Hosting)
            {
                if (_toSend.Count == 0) return;
                for (int first = 0; first < _toSend.Count; first += TrapSprungWire.MaxTraps)
                {
                    var message = new SprungMessage();
                    message.Traps.AddRange(_toSend.GetRange(first, Mathf.Min(TrapSprungWire.MaxTraps, _toSend.Count - first)));
                    NetManager.SendMsg(MsgType.TrapSprung, TrapSprungWire.Write(message));
                }
                _toSend.Clear();
            }
            else if (_news.Count > 0 && IsGuest && !LoadingScreen.loading && NetManager.PendingSceneName == null) ShowNews();
        }

        // Spikes that are out stay out. The other traps are over within a few seconds, before whoever joins can walk.
        private static void SendSpikesTo(int slot)
        {
            var message = new SprungMessage { NewFloor = true, Earlier = true };
            foreach (var spikes in SceneLook.All<FloorSpike>())
                if (SetOffBySteps(spikes) && !AreIn(spikes) && message.Traps.Count < TrapSprungWire.MaxTraps) message.Traps.Add(At(SprungKind.Spikes, spikes));
            NetManager.SendToSlot(slot, MsgType.TrapSprung, TrapSprungWire.Write(message));
        }

        // ---- guest ----

        private static void GuestReceive(SprungMessage message)
        {
            if (message.NewFloor) _news.Clear();
            _hazards.Soon();
            _spikes.Soon();
            _iceTraps.Soon();
            foreach (var trap in message.Traps) SprungTrap.Keep(_news, new News { Trap = trap, Earlier = message.Earlier, Received = Time.unscaledTime });
        }

        // Looking through the whole scene is slow: each kind once at most, however much news there is, and not in every frame while it waits.
        private static readonly SharedSearch<Hazard> _hazards = new SharedSearch<Hazard>(() => Object.FindObjectsOfType<Hazard>());
        private static readonly SharedSearch<FloorSpike> _spikes = new SharedSearch<FloorSpike>(() => Object.FindObjectsOfType<FloorSpike>());
        private static readonly SharedSearch<IceTrap> _iceTraps = new SharedSearch<IceTrap>(() => Object.FindObjectsOfType<IceTrap>());

        private static void ShowNews()
        {
            float now = Time.unscaledTime;
            _hazards.Frame(now);
            _spikes.Frame(now);
            _iceTraps.Frame(now);
            for (int i = 0; i < _news.Count; i++)
            {
                var news = _news[i];
                var kind = news.Trap.Kind;
                Component? trap = kind == SprungKind.Trap ? Nearest(_hazards.Look(now), news.Trap, SamePlace, h => h.activationType == Hazard.ActivationType.Trigger)
                    : kind == SprungKind.Spikes ? (Component?)Nearest(_spikes.Look(now), news.Trap, SamePlace, SetOffBySteps)
                    : Nearest(_iceTraps.Look(now), news.Trap, SameThrow, t => AtWizards(t) && !Burst(t));
                bool busy = trap is Hazard hazard ? Triggered(hazard) : trap is FloorSpike spikes && !AreIn(spikes);
                var step = SprungTrap.Next(kind, trap != null, busy, Time.unscaledTime - news.Received);
                if (step == SprungTrap.Step.Wait) continue;
                // A thrown one bursts where the host's did.
                if (step == SprungTrap.Step.Show && trap is IceTrap) trap.transform.position = new Vector3(news.Trap.X, news.Trap.Y, trap.transform.position.z);
                if (step == SprungTrap.Step.Show) SetOff(trap!, news.Earlier);
                else if (trap == null) ThrottledLog.Info("trap-missing", $"[Traps] No {kind} is at ({news.Trap.X:F1}, {news.Trap.Y:F1}) to be set off.");
                _news.RemoveAt(i--);
            }
        }

        private static void SetOff(Component trap, bool earlier)
        {
            if (trap is Hazard hazard) // as in Hazard.OnTriggerEnter2D
            {
                Triggered(hazard) = true;
                Changes(hazard) = true;
                State(hazard) = Hazard.ActivationState.Windup;
                if (Plate(hazard) != null) Plate(hazard).enabled = false;
            }
            else if (trap is IceTrap) Explode.Invoke(trap, null);
            else if (earlier) PropSync.Quietly(() => ComeOut.Invoke(trap, null));
            else Prime.Invoke(trap, null);
        }

        private static T? Nearest<T>(T[] traps, Sprung news, float within, System.Predicate<T> fits) where T : Component
        {
            T? best = null;
            foreach (var trap in traps)
            {
                float distance = (float)Closest.Between(NumberOf(trap), news.Number, Vector2.Distance(trap.transform.position, new Vector2(news.X, news.Y)));
                if (distance >= within || !fits(trap)) continue;
                within = distance;
                best = trap;
            }
            return best;
        }
    }
}
