#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // chest-sync: when the floor traps of this instance changed their phase, to compare host and guest.
    // The times are the PC's clock, which all instances share. Spikes that move by themselves do
    // so on each instance alone and have to come to rest in the same state; besides those that happen to
    // stand on the floor, one is made on every floor, far from everything.
    internal sealed class TrapPhaseWatch
    {
        internal const string Mark = "trap phases ";

        private const long SettledMs = 1000;   // the host tells only changes that a guest has seen by now
        private const long KeepMs = 6000;
        private const long ToleranceMs = 500;  // the shortest phase takes 750
        private const long StillMs = 5000;     // no phase stays longer than 2750
        private const long RestMs = 2000;      // no phase of the spikes is longer than 1500

        private static readonly string[] Fields =
            { nameof(Hazard.globalState), nameof(Hazard.globalAltPri), nameof(Hazard.globalAltSec), nameof(Hazard.gRapidAltPri), nameof(Hazard.gRapidAltSec) }; // as Tick reads them

        private struct Change { public byte State; public long At; }

        private readonly List<Change>[] _changes = new List<Change>[TrapClock.Phases];
        private FloorSpike? _own;
        private FloorSpike.FloorSpikeState _spikesWere;
        private long _spikesSince;

        internal TrapPhaseWatch()
        {
            for (int i = 0; i < _changes.Length; i++) _changes[i] = new List<Change>();
        }

        private static long NowMs => DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;

        // Every frame while the wizards stand on a floor.
        internal void Tick()
        {
            if (_own == null)
            {
                Vector2 far = (Vector2)GameController.playerScripts[0].transform.position + new Vector2(0f, 500f);
                var made = (GameObject)UnityEngine.Object.Instantiate(
                    ChaosBundle.Get("Assets/Prefabs/Environment/FloorSpike.prefab"), far, Quaternion.identity);
                _own = made.GetComponent<FloorSpike>();
                _own.mode = FloorSpike.FloorSpikeMode.Auto;
                _spikesSince = NowMs;
            }
            if (DecorationPrefabs.StateOf(_own) != _spikesWere)
            {
                _spikesWere = DecorationPrefabs.StateOf(_own);
                _spikesSince = NowMs;
            }
            Note(0, (byte)Hazard.globalState);
            Note(1, (byte)Hazard.globalAltPri);
            Note(2, (byte)Hazard.globalAltSec);
            Note(3, (byte)Hazard.gRapidAltPri);
            Note(4, (byte)Hazard.gRapidAltSec);
        }

        // What the made-up spikes do and since when. In the game they come out once and stay out.
        internal string Spikes => _own == null ? "none" : $"{DecorationPrefabs.StateOf(_own)}, for {(NowMs - _spikesSince) / 1000} s";

        // Without the time, which differs: they appeared at another moment here.
        private string SpikeState => _own == null ? "none" : DecorationPrefabs.StateOf(_own).ToString();

        private void Note(int phase, byte state)
        {
            var changes = _changes[phase];
            if (changes.Count > 0 && changes[changes.Count - 1].State == state) return;
            changes.Add(new Change { State = state, At = NowMs });
            changes.RemoveAll(c => NowMs - c.At > KeepMs);
        }

        // Host: the last settled change of every phase, then the made-up spikes.
        internal string Describe()
        {
            var parts = new List<string>();
            foreach (var changes in _changes)
            {
                int last = changes.FindLastIndex(c => NowMs - c.At >= SettledMs);
                parts.Add(last < 0 ? "-" : string.Format(CultureInfo.InvariantCulture, "{0}@{1}", changes[last].State, changes[last].At));
            }
            parts.Add(SpikeState);
            return Mark + string.Join(" ", parts.ToArray());
        }

        // Guest: "" if every phase changed to the same state at the same time here, and the spikes are alike.
        internal string DifferenceTo(string host)
        {
            string[] parts = host.Substring(Mark.Length).Split(' ');
            var different = new List<string>();
            for (int i = 0; i < _changes.Length; i++)
            {
                string name = Fields[i];
                if (parts[i] == "-") { different.Add(name + " did not change on the host"); continue; }
                string[] change = parts[i].Split('@');
                byte state = byte.Parse(change[0], CultureInfo.InvariantCulture);
                long at = long.Parse(change[1], CultureInfo.InvariantCulture);
                if (NowMs - at > StillMs)
                {
                    different.Add($"{name} stands still on the host in state {state} since {NowMs - at}ms");
                    continue;
                }
                if (_changes[i].Exists(c => c.State == state && Math.Abs(c.At - at) <= ToleranceMs)) continue;
                different.Add($"{name}: host {state}, here " +
                    string.Join(" ", _changes[i].ConvertAll(c => $"{c.State}@{c.At - at}ms").ToArray()));
            }
            if (parts[_changes.Length] != SpikeState)
                different.Add($"spikes: host {parts[_changes.Length]}, here {SpikeState}");
            if (NowMs - _spikesSince < RestMs) different.Add("spikes still moving here");
            return string.Join("; ", different.ToArray());
        }
    }
}
#endif
