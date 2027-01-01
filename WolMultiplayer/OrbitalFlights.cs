using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Vortex Orbitals circle their wizard for 3 s, then each flies off the way it was going, comes to rest after about three units and strikes there four times a second for 2.5 s.
    // They fly off from where the wizard is on each screen, and a guest's own wizard in motion is ahead of the host's: in 70 casts of guests on kept recordings the place differed by up to
    // 1.3 units, and behind a wall by up to 4. In 8 of them one struck somebody on one screen only, up to 13 times (spells-air 2026-12-29_12-08-30, 83.5 s): blows without damage, or damage
    // without a blow. Now the host says where each is as it flies off, and once more when it has nearly come to rest, because a wall turns it another way; SetDowns brings a guest's there.
    // While they circle they strike around their wizard as every blow of a wizard does.
    [ModFeature]
    internal static class OrbitalFlights
    {
        internal const int RestTicks = 5; // of the ten: about a second after flying off they creep by a tenth of a unit

        private sealed class Flight
        {
            public VortexOrbital It = null!;
            public ShotPlace Cast; // the button may hold another arcana by the time it flies off
            public int Which;
            public bool Flies;
        }

        private static readonly List<Flight> _flights = new List<Flight>();

        private static readonly AccessTools.FieldRef<Player.UseVortexOrbital, VortexOrbital[]> Made = AccessTools.FieldRefAccess<Player.UseVortexOrbital, VortexOrbital[]>("voArray");
        private static readonly AccessTools.FieldRef<Player.UseVortexOrbital, int> Count = AccessTools.FieldRefAccess<Player.UseVortexOrbital, int>("spawnCount");
        private static readonly AccessTools.FieldRef<VortexOrbital, int> Clock = AccessTools.FieldRefAccess<VortexOrbital, int>("atkStopwatchID");
        private static readonly AccessTools.FieldRef<VortexOrbital, bool> Over = AccessTools.FieldRefAccess<VortexOrbital, bool>("atkCompleted");

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_flights, one => one.It == null); // one that was cut short, and with it its wizard, until the next cast
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseVortexOrbital), "ExecuteSkill"), postfix: new HarmonyMethod(typeof(OrbitalFlights), nameof(Begin)));
            h.Patch(AccessTools.DeclaredMethod(typeof(VortexOrbital), "FixedUpdate"), postfix: new HarmonyMethod(typeof(OrbitalFlights), nameof(Moved)));
        }

        private static void OnSceneLoaded(string scene) => _flights.Clear();
        private static void OnSessionEnd() => _flights.Clear();

        private static void Begin(Player.UseVortexOrbital __instance)
        {
            _flights.RemoveAll(one => one.It == null);
            if (!SetDowns.CastOf(__instance, out var cast)) return;
            var orbitals = Made(__instance);
            for (int i = 0; orbitals != null && i < orbitals.Length && i < Count(__instance); i++) // behind these are the ones of a greater cast before
                if (orbitals[i] != null) _flights.Add(new Flight { It = orbitals[i], Cast = cast, Which = i });
        }

        private static void Moved(VortexOrbital __instance)
        {
            if (_flights.Count == 0 || LastingThings.Circles(__instance)) return;
            var flight = _flights.Find(one => ReferenceEquals(one.It, __instance));
            if (flight == null) return;
            if (!flight.Flies)
            {
                flight.Flies = true;
                Tell(flight, false);
            }
            else if (IsAtRest(__instance))
            {
                _flights.Remove(flight);
                if (!IsOver(__instance)) Tell(flight, true);
            }
        }

        private static void Tell(Flight flight, bool atRest)
        {
            var word = flight.Cast;
            word.Heading = ShotPlace.OfOrbital(flight.Which, atRest);
            SetDowns.Follow(flight.It, word);
        }

#if DEBUG
        /// <summary>For helpers: a cast has made orbitals that have not come to rest yet.</summary>
        internal static bool AreAbout => _flights.Exists(one => one.It != null);
#endif

        internal static bool IsOver(VortexOrbital orbital) => Over(orbital);

        internal static bool IsAtRest(VortexOrbital orbital) =>
            !LastingThings.Circles(orbital) && (!ChaosStopwatch.entries.TryGetValue(Clock(orbital), out var clock) || clock.intervalsRemaining <= RestTicks);
    }
}
