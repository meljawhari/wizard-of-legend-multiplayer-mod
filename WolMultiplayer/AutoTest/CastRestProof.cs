#if DEBUG
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // cast-rest / -versus: the host's wizard and a guest's both wear the relic that makes the first arcana after 7 s of rest hit critically. Four casts, two by each:
    //   1. The guest casts, and the host's wizard is hit before it meets that press: it never begins the cast. The guest's relic has to be ready again.
    //   2. The guest casts another arcana: the relic goes off with that one, on both screens.
    //   3. The host casts and is hit in the next frame, while the guest hears no press of it, as when the line is silent for a tenth of a second: the copy never begins the cast. Its relic has to rest.
    //   4. The host casts another arcana: the relic rests on both screens.
    // Without the fix (let CastRestSync.NeverWas and Hear return at once): "ready-again", "spent" and "next-rests" fail on the guest.
    [Scenario("cast-rest", -1)]
    [Scenario("cast-rest-versus", 2)]
    internal sealed class CastRestProof : HubScenario
    {
        private const int Guest = 1, First = 2, Second = 3;
        private const string FirstArcana = "UseCombustionWave", SecondArcana = "UseAquaCooling";
        private const float LooksAfter = 0.35f, Critical = 0.5f, RestsStill = 4.5f, DoneAt = 12f, LongestDeaf = 1.5f;
        private static readonly float[] CastAt = { 2f, 4f, 6.5f, 8.5f };

        private static CastRestProof? _running;
        private readonly StageFile _guestSays = new StageFile("cast-rest-guest"), _hostSays = new StageFile("cast-rest-host");
        private readonly int[] _taps = new int[4]; // 0 to come, 1 down, 2 over
        private readonly bool[] _began = new bool[4], _looked = new bool[4];
        private readonly float[] _beganAt = new float[4], _left = new float[4], _crit = new float[4];
        private readonly bool[] _wasHurt = new bool[2];
        private readonly float[] _hurtAt = new float[2];
        private readonly int[] _blows = new int[2];
        private readonly float[] _plain = new float[4];
        private float _from, _deafFrom;
        private bool _holds, _hitGuest, _hitHost;

        public CastRestProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            if (!host.IsHostRole) return;
            _guestSays.Clear();
            _hostSays.Clear();
        }

        private static Player Of(int cast) => GameController.playerScripts[WhoseCast(cast)];
        private static int WhoseCast(int cast) => cast < 2 ? Guest : 0;
        private static int SlotOf(int cast) => cast % 2 == 0 ? First : Second;

        protected override void Begin(float now)
        {
            _from = now;
            _running = this;
            for (int slot = 0; slot <= Guest; slot++)
            {
                var wizard = GameController.playerScripts[slot];
                wizard.AssignSkillSlot(First, FirstArcana, false, false);
                wizard.AssignSkillSlot(Second, SecondArcana, false, false);
                wizard.inventory.AddItem(OutOfCombatCrit.staticID, false, true);
            }
            for (int cast = 0; cast < 4; cast++) _plain[cast] = CastRestSync.CritOf(Of(cast), SlotOf(cast));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(CastRestProof), nameof(MeetsNoPress)));
        }

        // The press waits until the blow has come: the guest's on the host, and then the host's on the guest.
        private static bool MeetsNoPress() => _running == null || !_running._holds;

        protected override void Drive(InputState state)
        {
            for (int cast = 0; cast < 4; cast++)
            {
                if (WhoseCast(cast) != (IsHost ? 0 : Guest) || _taps[cast] == 2 || Time.unscaledTime - _from < CastAt[cast]) continue;
                if (_taps[cast] == 0 && cast == 0 && _hostSays.Read() != "holds" || _taps[cast] == 0 && cast == 2 && _guestSays.Read() != "holds") continue; // the other one holds the press first
                if (_taps[cast]++ == 0)
                {
                    state.PressedButtons.Add("Skill" + SlotOf(cast));
                    state.HeldButtons.Add("Skill" + SlotOf(cast));
                }
                else state.ReleasedButtons.Add("Skill" + SlotOf(cast));
            }
        }

        protected override bool Act(float now)
        {
            float since = now - _from;
            for (int cast = 0; cast < 4; cast++)
            {
                if (_began[cast] || Of(cast).fsm.currentStateName != (SlotOf(cast) == First ? FirstArcana : SecondArcana)) continue;
                _began[cast] = true;
                _beganAt[cast] = now;
                if (cast == 0 && !IsHost) _guestSays.Write("casts");
                if (cast == 2 && IsHost) Hit(0, ref _hitHost);
            }
            for (int slot = 0; slot <= Guest; slot++)
            {
                bool hurt = GameController.playerScripts[slot].fsm.currentStateName == "Hurt";
                if (hurt && !_wasHurt[slot])
                {
                    _hurtAt[slot] = now;
                    _blows[slot]++;
                }
                _wasHurt[slot] = hurt;
            }

            if (IsHost)
            {
                if (!_hitGuest && !_holds && since >= CastAt[0] - 0.4f) Holds(true);
                if (_holds && _guestSays.Read() == "casts") Hit(Guest, ref _hitGuest);
                if (_holds && _hitGuest) Holds(false);
            }
            else if (!_holds && _deafFrom == 0f && since >= CastAt[2] - 0.4f)
            {
                _deafFrom = now;
                Holds(true);
            }
            else if (_holds && (_blows[0] > 0 || now - _deafFrom > LongestDeaf)) Holds(false);

            for (int cast = 0; cast < 4; cast++)
            {
                bool struck = SlotOf(cast) == First;
                if (_looked[cast] || !(struck ? _blows[WhoseCast(cast)] > 0 && now - _hurtAt[WhoseCast(cast)] >= LooksAfter : _began[cast] && now - _beganAt[cast] >= LooksAfter)) continue;
                _looked[cast] = true;
                _left[cast] = CastRestSync.Of(Of(cast)) is OutOfCombatCrit relic ? TimedRelics.RestLeft(relic) : -1f;
                _crit[cast] = CastRestSync.CritOf(Of(cast), SlotOf(cast)) - _plain[cast];
            }
            if (since < DoneAt) return false;

            _running = null;
            bool wasThere = _blows[0] == 1 && _blows[1] == 1 && _began[0] == !IsHost && _began[1] && _began[2] == IsHost && _began[3] && System.Array.TrueForAll(_looked, looked => looked);
            string says = $"blows {_blows[0]} and {_blows[1]}, begun here: {_began[0]} {_began[1]} {_began[2]} {_began[3]}, looked: {_looked[0]} {_looked[1]} {_looked[2]} {_looked[3]}";
            Check("each-missed-one", wasThere, wasThere ? says : "nothing was tested: " + says);
            if (!wasThere) return true;
            Check("ready-again", _left[0] == 0f && _crit[0] < Critical, $"after the cast that never was it rests for {_left[0]:F2} s more, 0 wanted; critical chance {_crit[0]:F2} more");
            Check("goes-off", _left[1] > RestsStill && _crit[1] > Critical, $"with the next arcana critical chance {_crit[1]:F2} more, over {Critical} wanted; it rests for {_left[1]:F2} s");
            Check("spent", _left[2] > RestsStill, $"after the host's cut cast it rests for {_left[2]:F2} s more, over {RestsStill} wanted");
            Check("next-rests", _left[3] > RestsStill && _crit[3] < Critical, $"the host's next arcana has critical chance {_crit[3]:F2} more, none wanted; it rests for {_left[3]:F2} s");
            return true;
        }

        private void Holds(bool begins)
        {
            _holds = begins;
            SyncRecorder.PressHeld(IsHost ? Guest : 0, begins);
            if (!begins) return;
            if (IsHost) _hostSays.Write("holds");
            else _guestSays.Write("holds");
        }

        private static void Hit(int slot, ref bool hit)
        {
            if (hit) return;
            hit = true;
            Player wizard = GameController.playerScripts[slot], by = GameController.playerScripts[Guest - slot];
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "CastRest", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
        }
    }
}
#endif
