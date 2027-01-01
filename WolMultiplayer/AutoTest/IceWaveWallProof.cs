#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ice-wave-wall / ice-wave-wall-versus   An Ice Wave of the host's wizard goes past a wall, three times. The guest's begins 0.7 units aside, as that of a copy that casts a little behind,
    // and straight on from there it meets the wall. It must come over to the host's way before that. Far outside of the level, where nothing else is.
    //   past-the-wall     the host's wave went by without a wall, and it sent one wave back. If not, nothing was tested
    //   began-aside       the guest's first piece came up aside. If not, nothing was tested
    //   passes-it-too     the guest's met no wall either, and sent one wave back, not two
    //   Without the fix: in WaveWays.cs, IsLed, let "WavesMeet.IsWizards(wave)" count on the host only (its word begins the guest's wave here). Expected then: passes-it-too fails on the guest.
    [Scenario("ice-wave-wall", 0)]
    [Scenario("ice-wave-wall-versus", 1)]
    internal sealed class IceWaveWallProof : HubScenario
    {
        private const int Laps = 3, Pieces = 10, WallAt = 6, FirstNumber = 0x1CE0A11; // no cast has these numbers
        private const float BeginSec = 1.5f, EverySec = 3f, GivesUpSec = 20f, Spacing = 1.25f, RateSec = 0.05f;
        private const float Aside = 0.7f, Free = 0.3f, LooksAside = 0.5f; // units: the guest's wave; from the host's wave to the wall; what must be seen of it at least
        private const float ApartY = 20f;
        private static readonly Vector2 Far = new Vector2(300f, 300f);

        private static readonly AccessTools.FieldRef<Wave, int> Step = AccessTools.FieldRefAccess<Wave, int>("wavesElapsed");
        private static readonly AccessTools.FieldRef<Wave, Vector2> Last = AccessTools.FieldRefAccess<Wave, Vector2>("lastWavePosition");
        private static readonly AccessTools.FieldRef<Wave, bool> MetWall = AccessTools.FieldRefAccess<Wave, bool>("hitStopLayerMask");
        private static readonly AccessTools.FieldRef<Wave, float> Radius = AccessTools.FieldRefAccess<Wave, float>("layerMaskRadius");
        private static readonly AccessTools.FieldRef<IceWaveBase, IceWaveBase> WayBack = AccessTools.FieldRefAccess<IceWaveBase, IceWaveBase>("returnWave");

        private sealed class Lap
        {
            public IceWaveBase? It;
            public float At;      // when it began
            public int Came;      // pieces
            public bool Wall;
            public float? First;  // how far beside the host's way its first piece was
            public readonly HashSet<int> Back = new HashSet<int>();
            public override string ToString() => It is null ? "never began" : $"{Came} pieces, wall={Wall}, {Back.Count} back, first {First ?? -1f:0.00} aside";
        }

        private readonly List<Lap> _laps = new List<Lap>();
        private float _from;

        public IceWaveWallProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 1) { }

        protected override void Begin(float now) => _from = now;

        private static Vector2 WayOf(int lap) => Far + lap * ApartY * Vector2.up;

        private Lap Make(int lap, float now)
        {
            Vector2 way = WayOf(lap);
            var wizard = GameController.playerScripts[0];
            var wave = Object.Instantiate(IceWaveBase.Prefab, way + (IsHost ? 0f : Aside) * Vector2.up, Quaternion.identity).GetComponent<IceWaveBase>();
            wave.moveVector = Vector2.right;
            wave.SetSkillData(wizard.skillCategory, Player.SummonIceWaveState.staticID, 1, false, false);
            wave.spacing = Spacing;
            wave.spawnRate = RateSec;
            wave.maxWaveCount = Pieces;
            wave.spawnReturnWave = true;
            WavesMeet.Give(wave, FirstNumber + lap, true);
            var wall = new GameObject("IceWaveWall") { layer = LayerMask.NameToLayer("Wall") }; // ice stops at walls only
            var box = wall.AddComponent<BoxCollider2D>();
            box.size = new Vector2(2f * Spacing, 2f);
            wall.transform.position = way + new Vector2(WallAt * Spacing, Radius(wave) + Free + box.size.y / 2f);
            return new Lap { It = wave, At = now };
        }

        private static void Look(Lap lap, int number)
        {
            if (lap.It == null) return;
            lap.Came = Mathf.Max(lap.Came, Step(lap.It));
            lap.Wall |= MetWall(lap.It);
            if (lap.First == null && Step(lap.It) == 1) lap.First = Last(lap.It).y - WayOf(number).y;
            var back = WayBack(lap.It);
            if (back != null) lap.Back.Add(back.GetInstanceID());
        }

        protected override bool Act(float now)
        {
            for (int i = 0; i < _laps.Count; i++) Look(_laps[i], i);
            int next = _laps.Count;
            if (next < Laps && (IsHost ? now - _from >= BeginSec + next * EverySec : WaveWays.IsAwaited(FirstNumber + next))) _laps.Add(Make(next, now));
            bool isOver = _laps.Count == Laps && now - _laps[Laps - 1].At >= EverySec;
            if (!isOver && now - _from < GivesUpSec) return false;
            string all = string.Join("; ", _laps.ConvertAll(lap => lap.ToString()).ToArray());
            bool passed = _laps.Count == Laps && _laps.TrueForAll(lap => lap.Came >= Pieces && !lap.Wall && lap.Back.Count == 1);
            if (IsHost) Check("past-the-wall", passed, all + ": if not, nothing was tested");
            else
            {
                Check("began-aside", _laps.Count == Laps && _laps.TrueForAll(lap => lap.First >= LooksAside), all + ": if not, nothing was tested");
                Check("passes-it-too", passed, all);
            }
            return true;
        }
    }
}
#endif
