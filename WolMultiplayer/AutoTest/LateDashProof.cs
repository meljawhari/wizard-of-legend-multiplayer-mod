#if DEBUG
using System.Globalization;
using System.Linq;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // late-dash / late-dash-versus: the host's wizard dashes there and back six times, and the guest's game stands still for a moment as its copy does.
    // ends-with-the-host   the frame in which the copy begins its dash is long, so the news behind it already has the host's wizard on its way. The copy goes
    //                      its dash and no farther. Without the fix (CopyPath.WithoutLead: begin with "return off;") it goes about a unit farther.
    // struck-in-a-long-frame   a blow stops the host's wizard in its dash while the guest's frame is long. As soon as the guest's picture goes on, the copy is where
    //                      the host's was stopped. Without the fix (CopyPath.FollowsAtOnce: "return false;") it is drawn more than a unit farther.
    // begins-where-it-stood   the guest's frame is long before its copy reads the press: it is there, and so is the news of the host's wizard on its way. The next picture's physics come
    //                      before the press is read. Without the fix (WizardCopies.Hear: "false" instead of CastComes) they take the copy along, and it ends more than two units farther.
    [Scenario("late-dash", -1)]
    [Scenario("late-dash-versus", 2)]
    internal sealed class LateDashProof : HubScenario
    {
        private const int Dashes = 6, NapMs = 80; // two of each kind. The nap: relics-duel-5 and -7 of 2026-12-28 had frames of 71 and 79 ms
        private const float FirstAt = 2f, EverySec = 2.5f, StruckAfterSec = 0.04f, DoneAt = FirstAt + Dashes * EverySec, WaitSec = 15f;
        private const float Free = 7f;         // a dash goes 5 units
        private const float LeastDash = 0.5f;  // of the way until it was struck
        // A copy is a frame or two of a dash (0.4 units a physics step) beside the host's, whose own way is read once a frame.
        private const float MostFarther = 0.8f;

        private const int Late = 0, Struck = 1, Unread = 2;
        private static readonly int[] Kinds = { Late, Unread, Unread, Late, Struck, Struck }; // there and back, so that it stays where there is room. Each kind goes both ways

        private static readonly StageFile _hosts = new StageFile("late-dash");
        private static LateDashProof? _test;

        private readonly float[] _went = new float[Dashes]; // the farthest on the way of that dash, from where it began
        private readonly bool[] _napped = new bool[Dashes];
        private ScenarioTimeline? _script;
        private Vector2 _way = Vector2.right, _start;
        private int _dash = -1;
        private float _from, _dashedAt = -1f;
        private bool _struck, _drew;

        public LateDashProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            _test = this;
            if (IsHost) { _hosts.Clear(); return; }
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseDashState), "OnEnter"),
                postfix: new HarmonyMethod(typeof(LateDashProof), nameof(Begins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(NetManager), nameof(NetManager.FlushRemoteInput)),
                postfix: new HarmonyMethod(typeof(LateDashProof), nameof(PressIsThere)));
        }

        private static bool IsStruck(int dash) => Kinds[dash] == Struck;
        private static Player Dasher => GameController.playerScripts[0];

        protected override void Begin(float now)
        {
            _from = now;
            if (IsHost)
            {
                Vector2 at = Dasher.transform.position;
                _way = new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down }.OrderByDescending(way =>
                {
                    var wall = Physics2D.Raycast(at, way, Free, ChaosCollisions.layerAllWallAndObst);
                    return wall.collider == null ? Free : wall.distance;
                }).First("a way to dash");
                _script = new ScenarioTimeline();
                for (int i = 0; i < Dashes; i++)
                {
                    float starts = FirstAt + i * EverySec;
                    _script.Move(starts, starts + 0.05f, WayOf(i)).Tap(starts + 0.02f, "Skill1");
                }
            }
            else Camera.onPreCull += Draws;
        }

        private Vector2 WayOf(int dash) => dash % 2 == 0 ? _way : -_way;

        protected override void Drive(InputState state)
        {
            if (!IsHost || _script == null) return;
            var now = _script.Poll(Time.unscaledTime - _from);
            state.MoveVector = now.MoveVector;
            state.PressedButtons.UnionWith(now.PressedButtons);
            state.HeldButtons.UnionWith(now.HeldButtons);
            state.ReleasedButtons.UnionWith(now.ReleasedButtons);
        }

        // Guest: the copy begins its dash. The rest of this frame, with the news in it, comes after the nap.
        private static void Begins(Player ___parent)
        {
            if (_test == null || ___parent.playerID != 0 || _test._dash >= Dashes - 1) return;
            _test.Starts(___parent);
            if (Kinds[_test._dash] == Late) _test.Nap(_test._dash);
        }

        // Guest: the copy has the press and reads it in the next picture. The news of this one is taken after the nap.
        private static void PressIsThere()
        {
            int next = _test == null ? Dashes : _test._dash + 1;
            if (next >= Dashes || Kinds[next] != Unread || _test!._napped[next] || Dasher == null || !NetManager.RemoteInputs[0].PressedButtons.Contains("Skill1")) return;
            _test._start = Dasher.transform.position;
            _test.Nap(next);
        }

        private void Starts(Player wizard)
        {
            _dash++;
            if (IsHost || Kinds[_dash] != Unread) _start = wizard.transform.position;
            _way = wizard.movement.dashVector.normalized;
            _dashedAt = Time.unscaledTime;
            _drew = false;
        }

        private void Nap(int dash)
        {
            _napped[dash] = true;
            LaneLink.Nap(NapMs);
        }

        // Guest: as it is drawn. The nap of a dash that is struck comes after its first picture: its news is there only after the physics of the long frame.
        private void Draws(Camera camera)
        {
            if (_dash < 0 || Dasher == null) return;
            Measure(Dasher);
            if (_drew || !IsStruck(_dash)) return;
            _drew = true;
            Nap(_dash);
        }

        private void Measure(Player wizard) =>
            _went[_dash] = Mathf.Max(_went[_dash], Vector2.Dot((Vector2)wizard.transform.position - _start, _way));

        protected override bool Act(float now)
        {
            float since = Time.unscaledTime - _from;
            if (IsHost) return Hosts(since);
            string[] said = _hosts.Read().Split(' ');
            if (said.Length < Dashes && since < DoneAt + WaitSec) return false;
            Camera.onPreCull -= Draws;
            _test = null;
            var there = said.Length < Dashes ? new float[Dashes] : said.Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            Judge("ends-with-the-host", Late, there);
            Judge("struck-in-a-long-frame", Struck, there);
            Judge("begins-where-it-stood", Unread, there);
            return true;
        }

        private void Judge(string name, int kind, float[] there)
        {
            bool good = true;
            string all = "";
            for (int i = 0; i < Dashes; i++)
            {
                if (Kinds[i] != kind) continue;
                good &= _napped[i] && there[i] > LeastDash && _went[i] > LeastDash && _went[i] - there[i] <= MostFarther;
                all += $"{_went[i]:F2} units here and {there[i]:F2} on the host{(_napped[i] ? "" : ", without a long frame")}; ";
            }
            Check(name, good, all + $"at most {MostFarther} farther");
        }

        private bool Hosts(float since)
        {
            var wizard = Dasher;
            bool dashes = wizard.fsm.currentState is Player.BaseDashState;
            if (dashes && _dashedAt < 0f && _dash < Dashes - 1)
            {
                Starts(wizard);
                _struck = false;
            }
            if (!dashes && _dashedAt >= 0f && Time.unscaledTime - _dashedAt > 0.5f * EverySec) _dashedAt = -1f;
            if (_dash >= 0) Measure(wizard);
            if (dashes && IsStruck(_dash) && !_struck && Time.unscaledTime - _dashedAt >= StruckAfterSec)
            {
                _struck = true;
                Strike(wizard);
            }
            if (since < DoneAt) return false;
            Check("dashed", _dash == Dashes - 1 && _went.All(went => went > LeastDash), $"{_dash + 1} of {Dashes} dashes, {string.Join(", ", Said())} units");
            _hosts.Write(string.Join(" ", Said()));
            return true;
        }

        private string[] Said() => _went.Select(went => went.ToString("F2", CultureInfo.InvariantCulture)).ToArray();

        private static void Strike(Player wizard)
        {
            var by = GameController.playerScripts[1];
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "LateDash", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
        }
    }

    // parry-relic / parry-relic-versus: EarthArcanaCountItem guards a blow by chance, here always. Its wizard parries it with a burst of stones and a sound that no other
    // parry has. Every screen shows both, once, with one parry and the small spark. Without the fix (WizardHitSync.Describe: leave out RelicParry)
    // the guest shows neither, and the large spark of the other parry.
    [Scenario("parry-relic", -1)]
    [Scenario("parry-relic-versus", 2)]
    internal sealed class RelicParryProof : HubScenario
    {
        private const float StrikeAt = 3f, DoneAt = 6f;

        private static readonly AccessTools.FieldRef<EleArcanaUnlockCountItem, NumVarStatMod> Chance =
            AccessTools.FieldRefAccess<EleArcanaUnlockCountItem, NumVarStatMod>("chanceMod");
        private static int _stones, _sounds, _parries, _large;
        private float _from;
        private bool _struck;

        public RelicParryProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            var harmony = F4Patches.Harmony;
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthArcanaCountItem), "OnTakeDamage"), prefix: new HarmonyMethod(typeof(RelicParryProof), nameof(Always)));
            // The one that the relic calls: the other has the kind of stone in front.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RockDebrisEmitter), "EmitSingle",
                    new[] { typeof(int?), typeof(Vector3?), typeof(ParticleSystemOverride), typeof(Vector3?), typeof(float), typeof(float?) }), postfix: new HarmonyMethod(typeof(RelicParryProof), nameof(Stones)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(SoundManager), "PlayWithDistAndSPR"), postfix: new HarmonyMethod(typeof(RelicParryProof), nameof(Sounds)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HitSparkEmitter), "EmitSingle"), postfix: new HarmonyMethod(typeof(RelicParryProof), nameof(Sparks)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.ParryState), "OnEnter"), postfix: new HarmonyMethod(typeof(RelicParryProof), nameof(Parries)));
        }

        // On every screen: a guest's relic that decided by itself would show it twice.
        private static void Always(EarthArcanaCountItem __instance) => Chance(__instance).modValue = 1f;
        private static void Stones() => _stones++;
        private static void Sounds(string __0) { if (__0 == "EarthDust") _sounds++; }
        private static void Sparks(HitSparkType __0) { if (__0 == HitSparkType.Large) _large++; }
        private static void Parries(Player ___parent) { if (___parent.playerID == 0) _parries++; }

        protected override void Begin(float now)
        {
            _from = now;
            _stones = _sounds = _parries = _large = 0; // not what the hub or the start of the round made
            if (IsHost) FoundRelic.Give(0, EarthArcanaCountItem.staticID);
        }

        protected override bool Act(float now)
        {
            if (IsHost && !_struck && now - _from > StrikeAt)
            {
                _struck = true;
                var wizard = GameController.playerScripts[0];
                var by = GameController.playerScripts[1];
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo
                {
                    entity = by, skillID = "RelicParry", damage = 1, canHitStun = true, attackingVector = Vector2.left, attackerPosition = wizard.transform.position + Vector3.right,
                    targetPosition = wizard.hurtBoxTransform.position,
                }, by);
            }
            if (now - _from < DoneAt) return false;
            Check("stones-and-sound", _stones == 1 && _sounds == 1 && _parries == 1 && _large == 0,
                (IsHost && _parries == 0 ? "nothing was tested, the relic did not guard the blow: " : "") + $"{_stones} bursts of stones, {_sounds} times their sound, {_parries} parries, {_large} large sparks");
            return true;
        }
    }
}
#endif
