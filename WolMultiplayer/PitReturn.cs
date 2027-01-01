using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A wizard that fell comes back beside the pit, or at the checkpoint if there is no room there. A checkpoint
    // can lie over a pit itself: the wizard then fell again and again, each time for 25 health. In a session it
    // comes back where it last stood safely instead, or else beside another wizard.
    // In versus the game picks one of the arena's places at random as the fall begins. The host's pick counts: it is
    // on its way for as long as the wizard still falls, which takes more than a second.
    // Elsewhere it comes back beside the place where it stood last, which every screen knows for itself: a guest's own wizard came back
    // up to a unit beside the host's and then glided there (relics-duel-16 of 2026-12-27, 37 s). The host's place counts there too.
    // Around that place the game takes one of the free tiles at random: the same one on every screen.
    // But if a friend stands 10 units away or more, it comes back beside that one, and whoever falls in that moment does not count. Two that fell within 0.1 s: each screen found another
    // friend, and a guest's own wizard flew 10.6 units past the host's place (moments-random-fight 2026-12-30_20-34-44, 185.6 s). So the host says once more, as it comes back, where to.
    // Whom a blow throws fast (20 units a second and more) flies over a pit in the game. On a guest a wizard that was hit follows
    // the host's and has no speed of its own: it fell over the first pit, 0.2 s before the host's
    // (last-shots 2026-12-27_16-54-07, 145.6 s), and would also where the host's comes down behind it. It falls now when the host's does.
    // So does a friend's wizard on a guest, whatever it does: it stands where the host's stands, but between two frames an enemy that
    // appears beside it can push it a quarter of a unit, and at the edge of a pit it fell and was back 0.27 s later, on this
    // screen alone (blow-owner 2026-12-27_18-04-54, 42.5 s). But at the end of a leap that comes down over a pit on the host too it falls by itself: it would strike before the news is here.
    // Nor does a guest's own wizard fall by itself while it only stands there and the host knows that (KnownToStand). Several that are put at one place are pushed apart, on
    // each screen in its own way: 1.1 units on the guest's, over the edge of a pit, and 0.3 on the host's. It fell alone, stood up again after 0.27 s and fell once more in its
    // next step (playthrough 2026-12-29_05-40-33, 761.1 s; attack-meets-2 2026-12-29_04-31-29).
    // Nobody can be hit in the flight back to firm ground. So a blow that meets a guest's copy in its flight tells that the host's
    // wizard has landed: a friend standing by for the fallen one hits it in that moment. The blow ends the flight here, and the portal
    // in which a wizard comes back was missing (relics-duel-16 of 2026-12-27, 5 of about 20 falls). It opens with the blow now.
    // But in the last picture of that flight a blow can meet it after all, before the game has opened the portal: then there is none on the host. A guest cannot know, so it opens one
    // only when the host says that its wizard came down (CameDown).
    // Whom something kills as it falls (a burn, poison) the game lets fall once more from the start: its death sees the pit. Only the host's wizard dies there. On a guest the first fall
    // went on: nothing was to be seen for over a second (memory-floors 2027-01-01_07-35-41, 104.4 s), or the wizard flew out of the pit and lay dead a tenth of a second later, without the
    // portal (2027-01-01_06-59-36, 48.2 s). So the host says that a fall began anew, and a guest's wizard without health waits in the pit for the news of its death (OwnFall.WaitsInThePit).
    [ModFeature]
    internal static class PitReturn
    {
        private const float LookEverySec = 0.2f;

        private static readonly FieldInfo Feet = AccessTools.Field(typeof(Fall), "fallCol");
        private static readonly Vector2?[] _stood = new Vector2?[NetManager.MaxSlots];
        private static Vector2 _toFeet; // from a wizard's place; the fall itself shrinks the wizard
        private static float _nextLook;
        private static Player? _returning; // its fall is being handled right now

        private static readonly AccessTools.FieldRef<PvpController, bool[]> Fallen = AccessTools.FieldRefAccess<PvpController, bool[]>("playerFallCheck");
        private static bool _arena; // its controller picks the places
        private static readonly HostsPlace[] _hosts = NewPlaces();
        private static readonly HostsPlace[] _returns = NewPlaces(); // guest: where the host's wizard came back, as FallPlace says with Number = ComesBack
        private static readonly bool[] _ownWay = new bool[NetManager.MaxSlots]; // guest: it flies back from its fall and the host has not said where to
        internal const byte ComesBack = 1; // what FallPlace says: 0 the fall begins, it flies back to this place
        internal const byte IsDown = 2; // it came down by itself from the flight that the field Blow names
        internal const byte FallsAnew = 3; // it was killed in its fall, and that begins once more
        private static readonly bool[] _killedInFall = new bool[NetManager.MaxSlots]; // host: it enters its death out of a fall
        private static readonly int[] _flights = new int[NetManager.MaxSlots]; // which flight it is in, as CameDown counts
        private static readonly CameDown[] _down = new CameDown[NetManager.MaxSlots]; // guest
        private static KnownToStand _own = new KnownToStand(); // guest

        private static HostsPlace[] NewPlaces()
        {
            var places = new HostsPlace[NetManager.MaxSlots];
            for (int i = 0; i < places.Length; i++) places[i] = new HostsPlace();
            return places;
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            Pump.Add(662, "safe ground", () => Tick());
            Pump.Add(666, "own stand", () => LookAtOwn());
            NetManager.Handle(MsgType.FallPlace, (from, data) =>
            {
                var place = RoomPull.Read(data, NetManager.MaxSlots);
                if (place.Number == IsDown)
                {
                    if (_down[place.Slot].Told(place.Blow, Time.unscaledTime, out float x, out float y)) Player.SpawnAllyPortal(new Vector2(x, y), 1f, true);
                    return;
                }
                if (place.Number == FallsAnew)
                {
                    BeginAnew(place.Slot, new Vector2(place.X, place.Y));
                    return;
                }
                (place.Number == ComesBack ? _returns : _hosts)[place.Slot].Hear(place, Time.unscaledTime);
                if (place.Number == ComesBack) TurnFlight(place.Slot);
            });
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerFallState), "OnEnter"), prefix: new HarmonyMethod(typeof(PitReturn), nameof(FallsThere)));
            h.Patch(AccessTools.Method(typeof(Player), "RequestTeleportMoveToLocation"),
                prefix: new HarmonyMethod(typeof(PitReturn), nameof(ReturnPrefix)));
            h.Patch(AccessTools.Method(typeof(Player.PlayerFallState), "Update"),
                prefix: new HarmonyMethod(typeof(PitReturn), nameof(FallPrefix)), finalizer: new HarmonyMethod(typeof(PitReturn), nameof(FallFinalizer)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerFallState), "OnEnter"), postfix: new HarmonyMethod(typeof(PitReturn), nameof(FallBegins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.DeadState), "OnEnter"), prefix: new HarmonyMethod(typeof(PitReturn), nameof(DeathBegins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerFallState), "TakeFallDamage"), postfix: new HarmonyMethod(typeof(PitReturn), nameof(FallHurts)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerTeleToLocState), "OnEnter"), postfix: new HarmonyMethod(typeof(PitReturn), nameof(FlightBegins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerTeleToLocState), "Update"), prefix: new HarmonyMethod(typeof(PitReturn), nameof(FlightEnds)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Fall), "TransitionToFall"), prefix: new HarmonyMethod(typeof(PitReturn), nameof(FallsAsOnHost)));
            h.Patch(AccessTools.Method(typeof(Entity), "GetAvailableNearbyLocation"),
                prefix: new HarmonyMethod(typeof(PitReturn), nameof(TilePrefix)), finalizer: new HarmonyMethod(typeof(PitReturn), nameof(TileFinalizer)));
            h.Patch(AccessTools.Method(typeof(PvpController), "Update"),
                prefix: new HarmonyMethod(typeof(PitReturn), nameof(BeforeFalls)), postfix: new HarmonyMethod(typeof(PitReturn), nameof(AfterFalls)));
        }

        private static void OnSceneLoaded(string scene)
        {
            System.Array.Clear(_stood, 0, _stood.Length);
            _arena = false;
            foreach (var place in _hosts) place.Forget();
            foreach (var place in _returns) place.Forget();
            System.Array.Clear(_ownWay, 0, _ownWay.Length);
            System.Array.Clear(_down, 0, _down.Length);
            System.Array.Clear(_flights, 0, _flights.Length);
            System.Array.Clear(_killedInFall, 0, _killedInFall.Length);
            _own = new KnownToStand();
        }

        private static void LookAtOwn()
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            var wizards = GameController.playerScripts;
            int slot = NetManager.OwnSlot;
            var own = wizards != null && slot >= 0 && slot < wizards.Length ? wizards[slot] : null;
            _own.Look(own != null && Stands(own), NetManager.LastInputSeq, PlayerStateSync.AppliedInputSeq);
        }

        private static bool Stands(Player wizard) => wizard.fsm != null && wizard.fsm.currentStateName == "Idle";

        private static bool FallsAsOnHost(Fall __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || !(__instance.entityScript is Player wizard)) return true;
            bool follows = wizard.playerID != NetManager.OwnSlot || WizardHitSync.Reacting(wizard) || OwnActionPrediction.Held || _own.Is && Stands(wizard);
            return !follows || wizard.playerID >= PlayerStateSync.HostFalls.Length || PlayerStateSync.HostFalls[wizard.playerID]
                || wizard.playerID != NetManager.OwnSlot && LeapPlaces.FallsWithTheHosts(wizard);
        }

        /// <summary>Guest: a blow that stops this wizard is about to be shown.</summary>
        internal static void LandBefore(Player wizard)
        {
            if (wizard.fsm.currentStateName == "TeleToLoc") Lands(wizard, (Vector2)SurvivalRoomSync.PulledTo.GetValue(wizard));
        }

        // Guest: with the host's word its portal opens at once, else as soon as that comes.
        private static void Lands(Player wizard, Vector2 at)
        {
            int slot = wizard.playerID;
            if (slot < 0 || slot >= _down.Length || _down[slot].Lands(_flights[slot], at.x, at.y, Time.unscaledTime)) Player.SpawnAllyPortal(at, 1f, true);
        }

        private static void FlightBegins(Player ___parent)
        {
            if (___parent.playerID < 0 || ___parent.playerID >= _down.Length) return;
            _down[___parent.playerID].Flies();
            _flights[___parent.playerID] = SurvivalRoomSync.FlightOf(___parent.playerID);
        }

        // The game opens the portal in the picture after the last step of the flight, and the wizard stands.
        private static bool FlightEnds(Player ___parent, bool ___moveCompleted)
        {
            if (!___moveCompleted || !NetManager.IsConnected || ___parent.playerID >= NetManager.MaxSlots) return true;
            Vector2 at = ___parent.transform.position;
            if (NetManager.IsHost)
            {
                Tell(___parent, at, IsDown, (ushort)_flights[___parent.playerID]);
                return true;
            }
            Lands(___parent, at);
            ___parent.fsm.ChangeState(___parent.fsm.defaultStateName);
            return false;
        }

        /// <summary>
        /// Guest: the host's wizard had come down from such a flight, and then the host put it somewhere else. Here the flight still runs for a frame or more. It was turned to the new
        /// place and opened its portal there, up to a room away from the pit (last-shots-3 2026-12-30_10-36-59, 271.4 s; in play when a friend calls it into the boss room).
        /// </summary>
        internal static void EndFlight(Player wizard)
        {
            if (wizard.fsm.currentStateName != "TeleToLoc") return;
            LandBefore(wizard);
            wizard.fsm.ChangeState(wizard.fsm.defaultStateName);
        }

        // Guest: a wizard falls where the host's fell (OwnFall.BeginsAtTheHosts).
        private static void FallsThere(Player ___parent)
        {
            int slot = ___parent.playerID;
            if (!NetManager.IsConnected || NetManager.IsHost || slot < 0 || slot >= NetManager.MaxSlots) return;
            bool own = slot == NetManager.OwnSlot;
            if (!OwnFall.BeginsAtTheHosts(own, PlayerStateSync.OwnFallIsAsked, PlayerStateSync.HostFalls[slot], PlayerStateSync.HasStreamPos[slot])) return;
            if (own) OwnActionPrediction.GoToHosts(___parent, PlayerStateSync.LastStreamPos[slot]);
            else PlayerStateSync.Place(___parent, PlayerStateSync.LastStreamPos[slot]);
        }

        private static void DeathBegins(Player ___parent)
        {
            int slot = ___parent.playerID;
            if (NetManager.IsConnected && NetManager.IsHost && slot >= 0 && slot < _killedInFall.Length) _killedInFall[slot] = ___parent.fsm.previousState is Player.PlayerFallState;
        }

        // Guest. Its own way through the same two states as on the host. If this screen sees no pit under the host's place, straight into the fall: it must not lie down.
        private static void BeginAnew(int slot, Vector2 at)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            if (wizard == null || wizard.fsm == null || wizard.fall == null || !OwnFall.BeginsAnew(wizard.fsm.currentStateName)) return;
            if (slot == NetManager.OwnSlot) OwnActionPrediction.GoToHosts(wizard, at);
            else PlayerStateSync.Place(wizard, at);
            if (wizard.fall.CheckOnPit()) wizard.fsm.ChangeState("Dead");
            else wizard.fsm.ChangeState("Fall", true);
            ThrottledLog.Info("falls-anew", $"[Pit] P{slot} was killed in its fall on the host; it falls once more here too.");
        }

        // Guest: who is dead says the host. With "dead" the game would put it beside the pit, with a portal, in every picture until that news.
        private static void FallHurts(ref bool __result)
        {
            if (NetManager.IsConnected && !NetManager.IsHost) __result = true;
        }

        private static void FallBegins(Player ___parent)
        {
            if (NetManager.IsConnected && NetManager.IsHost && ___parent.playerID >= 0 && ___parent.playerID < _killedInFall.Length && _killedInFall[___parent.playerID])
            {
                _killedInFall[___parent.playerID] = false;
                if (___parent.fsm.previousState is Player.DeadState) Tell(___parent, ___parent.transform.position, FallsAnew);
            }
            if (_arena || !NetManager.IsConnected || !NetManager.IsHost || ___parent.fall == null || ___parent.playerID >= NetManager.MaxSlots) return;
            Tell(___parent, ___parent.fall.preFallPos);
        }

        private static void Tell(Player wizard, Vector2 place, byte number = 0, ushort flight = 0) =>
            NetManager.SendMsg(MsgType.FallPlace, new RoomPull { Slot = (byte)wizard.playerID, X = place.x, Y = place.y, Number = number, Blow = flight }.Write());

        // Guest: this wizard was through with its fall before the host's, as the own one can be, and flies already.
        private static void TurnFlight(int slot)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            string state = wizard == null || wizard.fsm == null ? "" : wizard.fsm.currentStateName;
            if (state == "Fall") return; // it asks as it comes back
            if (!_ownWay[slot] || state != "TeleToLoc")
            {
                _returns[slot].Forget(); // down already: it must not count for the next fall
                return;
            }
            _ownWay[slot] = false;
            if (_returns[slot].Take(Time.unscaledTime, out float x, out float y)) SurvivalRoomSync.PulledTo.SetValue(wizard, new Vector2(x, y));
        }

        private static bool FallPrefix(Player ___parent, bool ___damageTaken)
        {
            _returning = ___parent;
            if (NetManager.IsConnected && !NetManager.IsHost && ___parent.health != null && OwnFall.WaitsInThePit(___damageTaken, ___parent.health.CurrentHealthValue)) return false;
            if (_arena || !NetManager.IsConnected || NetManager.IsHost || ___parent.fall == null || ___parent.playerID >= _hosts.Length) return true;
            if (_hosts[___parent.playerID].Take(Time.unscaledTime, out float x, out float y)) ___parent.fall.preFallPos = new Vector2(x, y);
            return true;
        }

        private static void FallFinalizer() => _returning = null;

        private static void TilePrefix(out object? __state)
        {
            __state = null;
            if (_returning == null || !NetManager.SessionActive) return;
            __state = Random.state;
            Random.InitState(PlaceSeed.Of("fall", _returning.playerID, 0f));
        }

        private static void TileFinalizer(object? __state)
        {
            if (__state != null) Random.state = (Random.State)__state;
        }

        // bit n: the wizard of slot n was falling already
        private static void BeforeFalls(PvpController __instance, out int __state)
        {
            __state = 0;
            _arena = true;
            var fallen = Fallen(__instance);
            for (int slot = 0; fallen != null && slot < fallen.Length; slot++)
                if (fallen[slot]) __state |= 1 << slot;
        }

        private static void AfterFalls(PvpController __instance, int __state)
        {
            var fallen = Fallen(__instance);
            if (!NetManager.SessionActive || fallen == null) return;
            foreach (var wizard in GameController.activePlayers)
            {
                int slot = wizard == null ? -1 : wizard.playerID;
                if (slot < 0 || slot >= fallen.Length || slot >= _hosts.Length || !fallen[slot]) continue;
                if (NetManager.IsHost)
                {
                    if ((__state & (1 << slot)) != 0) continue;
                    Tell(wizard!, wizard!.lastCheckpoint);
                }
                else if (_hosts[slot].Take(Time.unscaledTime, out float x, out float y))
                {
                    wizard!.lastCheckpoint = new Vector2(x, y);
                    wizard.fall.preFallPos = wizard.lastCheckpoint;
                }
            }
        }

        private static void Tick()
        {
            if (!NetManager.SessionActive || LoadingScreen.loading || Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + LookEverySec;
            foreach (var wizard in GameController.activePlayers)
            {
                if (!StandsSafely(wizard)) continue;
                _toFeet = (Vector2)((Collider2D)Feet.GetValue(wizard.fall)).bounds.center - (Vector2)wizard.transform.position;
                _stood[wizard.playerID] = wizard.transform.position;
            }
        }

        private static bool StandsSafely(Player wizard)
        {
            if (wizard == null || wizard.fsm == null || wizard.fall == null || !(Feet.GetValue(wizard.fall) is Collider2D feet) || feet == null) return false;
            string state = wizard.fsm.currentStateName;
            return (state == "Idle" || state == "Run") && !IsPit(feet.bounds.center);
        }

        private static bool IsPit(Vector2 feet) => Physics2D.OverlapPoint(feet, ChaosCollisions.layerPit) != null;

        /// <summary>Whether a wizard that stands there falls.</summary>
        internal static bool IsPitAt(Vector2 place) => IsPit(place + _toFeet);

#if DEBUG
        internal static Vector2 ToFeet => _toFeet; // for a pit of the test's own
#endif

        internal static bool IsPitBetween(Player wizard, Vector2 from, Vector2 to)
        {
            if (wizard.fall == null || !(Feet.GetValue(wizard.fall) is Collider2D feet) || feet == null) return false;
            Vector2 toFeet = (Vector2)feet.bounds.center - (Vector2)wizard.transform.position;
            return Physics2D.Linecast(from + toFeet, to + toFeet, ChaosCollisions.layerPit).collider != null;
        }

#if DEBUG
        internal static Vector2? OwnCameBackAt; // for versus-result
#endif

        private static void ReturnPrefix(Player __instance, ref Vector2 __0)
        {
            if (!NetManager.SessionActive || __instance.fsm == null || __instance.fsm.currentStateName != "Fall") return;
            WhereTo(__instance, ref __0);
#if DEBUG
            if (__instance.playerID == NetManager.OwnSlot) OwnCameBackAt = __0;
#endif
        }

        private static void WhereTo(Player __instance, ref Vector2 __0)
        {
            int slot = __instance.playerID;
            bool known = slot >= 0 && slot < _returns.Length;
            if (known && !NetManager.IsHost)
            {
                _ownWay[slot] = !_returns[slot].Take(Time.unscaledTime, out float x, out float y);
                if (!_ownWay[slot])
                {
                    __0 = new Vector2(x, y);
                    return;
                }
            }
            KeepOffPits(__instance, ref __0);
            if (known && NetManager.IsHost) Tell(__instance, __0, ComesBack);
        }

        private static void KeepOffPits(Player __instance, ref Vector2 __0)
        {
            if (!IsPit(__0 + _toFeet)) return;
            var safe = SafePlace(__instance);
            Plugin.Log.LogInfo($"[Pit] P{__instance.playerID} would come back over a pit at {__0}, " +
                               (safe != null ? $"so at {safe}" : "and no safe place is known"));
            if (safe != null) __0 = safe.Value;
        }

        private static Vector2? SafePlace(Player fallen)
        {
            var stood = _stood[fallen.playerID];
            if (stood != null && !IsPit(stood.Value + _toFeet)) return stood;
            foreach (var other in GameController.activePlayers)
                if (other != fallen && StandsSafely(other)) return other.transform.position;
            return null;
        }
    }
}
