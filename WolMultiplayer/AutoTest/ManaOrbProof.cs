#if DEBUG
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // mana-orb: an orb lies in the own room that fills the signature of whoever walks over it and takes away all cooldowns; three seconds later the next one lies there. First the guest's
    // wizard casts an arcana and walks over it and back, then the host's. Each screen looks at both. Each orb hops to a place of its own near by: the host tells the walker where it lies.
    //   orb-lies        the orb is there, before anybody came and again some time after each one took it
    //   orb-P1, orb-P0  one sound, one glow, the signature is ready, and the arcana that had just been cast can be cast again
    // Without the fix (FloorLootSync.KindOf without ManaPowerup) orb-lies, orb-P1 and orb-P0 fail on the guest, which saw no orb and heard nothing.
    // Co-op only: no scene of versus has such an orb (the arena has a zone instead: signature-zone).
    [Scenario("mana-orb", 1)]
    internal sealed class ManaOrbProof : HubScenario
    {
        private const int Skill = 2;
        private const string Arcana = "UseCombustionWave";
        // From the start of each turn. It is put there, casts, stands again, walks over the orb and back to where it was: one that stays there takes the next one too.
        private const float CastAt = 1f, WalkAt = 2.4f, WalkEnds = 5f, LooksAfter = 0.6f, BackAt = 8f, TurnSec = 8.5f, FirstTurn = 1.5f;
        private static readonly int[] Turns = { 1, 0 };
        private const float HopsWithin = 2f, AskEvery = 0.2f, IsThere = 0.3f;

        private readonly StageFile _hostSays = new StageFile("mana-orb-at");
        private float _asksAt;

        private static int _sounds;
        private Vector2 _place;
        private bool _hasPlace, _lay, _put, _tapped, _released, _cast, _cold, _glowed, _ready, _canCast, _looked;
        private readonly bool[] _back = new bool[2];
        private float _from, _tookAt;
        private int _turn = -1;

        public ManaOrbProof(IScenarioHost host, int guests) : base(host, guests)
        {
            if (host.IsHostRole) _hostSays.Clear();
        }

        private Vector2 HomeOf(int slot) => _place + new Vector2(slot == 0 ? 0.7f : -0.7f, 3f);

        private Player Walker => GameController.playerScripts[Turns[_turn]];
        private bool IsMine => _turn >= 0 && _turn < Turns.Length && Turns[_turn] == NetManager.OwnSlot;
        private float InTurn(float now) => now - _from - FirstTurn - _turn * TurnSec;

        protected override void Begin(float now)
        {
            _from = now;
            _sounds = 0;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudio)), prefix: new HarmonyMethod(typeof(ManaOrbProof), nameof(Heard)));
            var place = SceneThings.All<ItemRespawner>().FirstOrDefault();
            _hasPlace = place != null;
            if (place != null) _place = place.transform.position;
            foreach (int slot in Turns) GameController.playerScripts[slot].AssignSkillSlot(Skill, Arcana, false, false);
        }

        private static void Heard(string __0)
        {
            if (__0 == "Powerup") _sounds++;
        }

        private ManaPowerup? Orb() => SceneThings.All<ManaPowerup>().FirstOrDefault(orb => orb.gameObject.activeInHierarchy && Vector2.Distance(orb.transform.position, _place) < HopsWithin);

        private bool OrbLies() => Orb() != null;

        private void SayWhere(float now)
        {
            if (!IsHost || now < _asksAt) return;
            _asksAt = now + AskEvery;
            if (Orb() is ManaPowerup orb && orb != null && orb.finishedMoving)
                _hostSays.Write(string.Format(CultureInfo.InvariantCulture, "{0} {1}", orb.transform.position.x, orb.transform.position.y));
        }

        private Vector2 WhereTold()
        {
            string[] told = _hostSays.Read().Split(' ');
            return told.Length == 2 ? new Vector2(float.Parse(told[0], CultureInfo.InvariantCulture), float.Parse(told[1], CultureInfo.InvariantCulture)) : _place;
        }

        protected override void Drive(InputState state)
        {
            if (!IsMine) return;
            float t = InTurn(Time.unscaledTime);
            if (t >= CastAt && !_tapped)
            {
                _tapped = true;
                state.AimVector = Vector2.up;
                state.PressedButtons.Add("Skill" + Skill);
                state.HeldButtons.Add("Skill" + Skill);
            }
            else if (_tapped && !_released)
            {
                _released = true;
                state.ReleasedButtons.Add("Skill" + Skill);
            }
            if (t < WalkAt || t >= WalkEnds) return;
            // A guest that hears nothing, as without the fix, goes on for a second and then back as well.
            bool back = _sounds > 0 || t >= WalkAt + 1f;
            Vector2 way = (back ? HomeOf(Turns[_turn]) : WhereTold()) - (Vector2)Walker.transform.position;
            if (way.magnitude > IsThere) state.MoveVector = way.normalized;
        }

        protected override bool Act(float now)
        {
            if (!_hasPlace)
            {
                Check("orb-lies", false, "this room has no place that lays an orb");
                return true;
            }
            if (_turn < 0)
            {
                if (now - _from < FirstTurn) return false;
                _lay = OrbLies();
                Next();
            }
            SayWhere(now);
            float t = InTurn(now);
            if (!_put)
            {
                _put = true;
                if (IsHost) HostPlaces.Put(Walker, HomeOf(Turns[_turn]));
            }
            var wizard = Walker;
            _cast |= wizard.fsm.currentStateName == Arcana;
            if (_sounds == 0) _cold = !wizard.assignedSkills[Skill].IsReady();
            else if (_tookAt == 0f) _tookAt = now;
            if (_tookAt > 0f && !_looked)
            {
                _glowed |= wizard.GetComponentsInChildren<Transform>().Any(part => part.name.StartsWith("ManaEffect"));
                _canCast |= wizard.assignedSkills[Skill].IsReady();
                _ready |= wizard.overdriveReady;
                _looked = now - _tookAt >= LooksAfter;
            }
            if (t < BackAt) return false;
            _back[_turn] = OrbLies();
            Judge();
            if (_turn < Turns.Length - 1)
            {
                if (t < TurnSec) return false;
                Next();
                return false;
            }
            Check("orb-lies", _lay && _back.All(back => back), $"at {_place}: at first {Says(_lay)}, after P{Turns[0]} took it {Says(_back[0])}, after P{Turns[1]} {Says(_back[1])}");
            return true;
        }

        private static string Says(bool lies) => lies ? "there" : "MISSING";

        private bool _judged;

        private void Judge()
        {
            if (_judged) return;
            _judged = true;
            string name = "orb-P" + Turns[_turn];
            if (!_cast || _sounds == 0 && IsHost)
            {
                Check(name, false, $"nothing was tested: cast {_cast}, taken {_sounds} times");
                return;
            }
            Check(name, _sounds == 1 && _glowed && _ready && _cold && _canCast,
                $"heard {_sounds} times, 1 wanted; glow {_glowed}, signature ready {_ready}, {Arcana} rested before it {_cold} and can be cast after it {_canCast}");
        }

        private void Next()
        {
            _turn++;
            _sounds = 0;
            _tookAt = 0f;
            _put = _tapped = _released = _cast = _cold = _glowed = _ready = _canCast = _looked = _judged = false;
        }
    }
}
#endif
