#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // For the steps set-down-* of helpers, on both screens: what the guest's wizard set down with this cast, and where it is once a guest's has had time to go to the host's place.
    // As the guest's wizard sets it down, it stands aside on its own screen for the length of that call, as one in motion stands elsewhere there.
    internal sealed class SetDownStep
    {
        internal const string Kind = "set-down", Mark = "at ";
        private const float LooksAt = 0.6f; // s: a poison bomb has landed by then, and the poison, the shortest of all, has 0.8 s left
        private const float Near = 0.1f;
        private const float MostSec = 3f;   // no longer than SetDowns remembers
        private static readonly Vector2 Aside = new Vector2(0f, 1.2f); // units, the most that was measured in 165 runs

        private static readonly Type[] Kinds =
        {
            typeof(Player.ShootBoltClaymore), typeof(Player.UseAirSentry), typeof(Player.BaseWardState), typeof(Player.UseFlameTrap),
            typeof(Player.FireMineDash), typeof(Player.PoisonDash), typeof(Player.IceDashState), typeof(Player.AirTrapDash),
            typeof(Player.SummonShark), typeof(Player.UseThunderAnchor), typeof(Player.UseChaosCluster), typeof(Player.SummonBlizzardState), typeof(Player.UseVoidShift),
            typeof(Player.UseCircleBurner), typeof(Player.UseShockNova), typeof(Player.SlicingFieldDash), typeof(Player.UseChessPiece), typeof(Player.UseVortexOrbital), typeof(Player.UsePlantBarrage),
            typeof(Player.UseDragonBreath)
        };

        private static bool _patched;
        private static Player? _aside; // guest: its wizard, while a step waits for its cast

        private readonly HashSet<Component> _before = new HashSet<Component>();
        private readonly Dictionary<Component, Vector2> _last = new Dictionary<Component, Vector2>(); // where each was seen last
        private readonly HashSet<Component> _made = new HashSet<Component>(); // in all steps
        private float _begunAt;

        /// <summary>Something that a step set down is still there: a ward goes on striking at whoever comes next.</summary>
        internal bool Stands => _made.Any(it => it && it.gameObject.activeInHierarchy);

        internal string Said { get; private set; } = "";
        internal bool IsSaid => Said != "";
        internal bool HasBegun { get; private set; }

        internal static List<Player.SkillState> Arcana() => ((IEnumerable<Player.SkillState>)GameController.playerScripts[0].skillsDict.Values)
            .Where(arcana => Kinds.Any(kind => kind.IsInstanceOfType(arcana)) && SpellSweepProof.IsOffered(arcana.skillID)).OrderBy(arcana => arcana.skillID, StringComparer.Ordinal).ToList();

        internal void Arm(string id)
        {
            _aside = null;
            Said = "";
            HasBegun = false;
        }

        internal void Go(Player? aside)
        {
            _before.Clear();
            _last.Clear();
            foreach (var one in SetDowns.Now) _before.Add(one.Key);
            _aside = aside;
            if (_patched) return;
            _patched = true;
            var harmony = new Harmony("wol.autotest.set-down");
            // Where each sets its thing down.
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SetDownStep), name);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.ShootBoltClaymore), nameof(Player.ShootBoltClaymore.ExecuteSkill)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseAirSentry), nameof(Player.UseAirSentry.ExecuteSkill)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseWardState), nameof(Player.BaseWardState.ExecuteSkill)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseFlameTrap), nameof(Player.UseFlameTrap.ExecuteSkill)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            foreach (var thrown in new[] { typeof(Player.SummonShark), typeof(Player.UseThunderAnchor), typeof(Player.UseChaosCluster), typeof(Player.SummonBlizzardState), typeof(Player.UseVoidShift),
                         typeof(Player.UseCircleBurner), typeof(Player.UsePlantBarrage), typeof(Player.UseDragonBreath) })
                harmony.Patch(AccessTools.DeclaredMethod(thrown, nameof(Player.UseDragonBreath.ExecuteSkill)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.FireMineDash), nameof(Player.FireMineDash.OnEnter)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            // The pieces stand around the place that the cast takes as it begins, a while before it makes them: put aside in ExecuteSkill its wizard moved none of them, and the step
            // proved nothing in all four of its runs (helpers-1 and -2, 29 December).
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChessPiece), nameof(Player.UseChessPiece.OnEnter)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockNova), nameof(Player.UseShockNova.OnEnter)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.SlicingFieldDash), nameof(Player.SlicingFieldDash.OnEnter)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.PoisonDash), nameof(Player.PoisonDash.OnEnter)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.IceDashState), nameof(Player.IceDashState.OnEnter)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.AirTrapDash), nameof(Player.AirTrapDash.OnExit)), prefix: Own(nameof(StepAside)), finalizer: Own(nameof(StepBack)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(VortexOrbital), nameof(VortexOrbital.FixedUpdate)), prefix: Own(nameof(BeforeItFliesOff)),
                postfix: new HarmonyMethod(typeof(SetDownStep), nameof(FliesOffAside)) { priority = Priority.First }); // before the mod looks where it is
        }

        private static void StepAside(Player.SkillState __instance) => Put(__instance, Aside);
        private static void StepBack(Player.SkillState __instance) => Put(__instance, -Aside);

        private static void Put(Player.SkillState arcana, Vector2 by)
        {
            if (_aside == null || !ReferenceEquals(arcana.parent, _aside)) return;
            BodyMoves.By(_aside.transform, _aside.rigidbody2D, by);
            Diagnostics.SyncRecorder.PlacesLied(); // until the host's word comes, what stands there is aside on purpose
        }

        // Orbitals leave their wizard 3 s after the cast: in the very call in which they fly off, each of the guest's own is put aside instead of the wizard. Behind the game's
        // method: that sets the speed towards the circle once more, and one that already stood 1.2 units beside it flew off with 12 units a second too many, back over
        // them. It ended 4.8 units below the host's, and after the host's second word still crept by 0.2 (helpers-4 2026-12-30_14-09-42).
        private static void BeforeItFliesOff(VortexOrbital __instance, ref bool __state) =>
            __state = _aside != null && LastingThings.Circles(__instance) && __instance.orbitTrans == _aside.transform;

        private static void FliesOffAside(VortexOrbital __instance, bool __state)
        {
            if (!__state || LastingThings.Circles(__instance)) return;
            BodyMoves.By(__instance.transform, __instance.GetComponent<Rigidbody2D>(), Aside);
            Diagnostics.SyncRecorder.PlacesLied();
        }

        // In each frame. Answers once, for all that the cast has set down.
        internal void Look()
        {
            if (IsSaid) return;
            var made = SetDowns.Now.Where(one => !_before.Contains(one.Key)).ToList();
            HasBegun |= OrbitalFlights.AreAbout; // the button is no longer pressed; what counts is where they fly off, 3 s later
            if (made.Count == 0) return;
            if (_last.Count == 0) _begunAt = Time.unscaledTime;
            HasBegun = true;
            foreach (var one in made) _made.Add(one.Key);
            foreach (var one in made)
                if (one.Key) _last[one.Key] = one.Key.transform.position;
            if (Time.unscaledTime - _begunAt > MostSec) { Said = Mark + "too late"; return; }
            // A chess piece jumps slantwise when it is ready, and then stands for 2 s.
            // An orbital flies for about a second first.
            if (made.Any(one => one.Key is ChessPiece piece ? piece && piece.fsm?.currentStateName != "Idle"
                : one.Key is VortexOrbital orbital && orbital && !OrbitalFlights.IsAtRest(orbital) || SetDowns.AgeOf(one.Key) < LooksAt)) return;
            _aside = null;
            Said = Mark + string.Join(" ", made.Select(one =>
            {
                var it = one.Key;
                // A bait and a cluster are gone once they have landed, a nova once it is let go: where they were last.
                if (!Lands(it) && (!it || !it.gameObject.activeInHierarchy)) return "gone";
                Vector2 at = it ? it.transform.position : _last[it];
                // One that flies does so along x, the way of the cast, and is somewhere else there in each frame: where it began and how far it was meant to be moved.
                // Across, where the wizard was put aside, it is asked where it really is: until 29 December it was not, and three kinds passed that stood 1.2 units away.
                if (it is Projectile || it is PlantBarrage || Lands(it)) at.x = one.Value[0].x + one.Value[1].x;
                return string.Join(",", new[] { at.x, at.y, one.Value[1].magnitude }.Select(n => n.ToString("F2", CultureInfo.InvariantCulture)).ToArray());
            }).ToArray());
        }

        private static bool Lands(Component it) => it is SharkBait || it is ChaosCluster || it is VoidShift || it is ShockNova;

        internal static List<string> Judge(string host, string guest)
        {
            var problems = new List<string>();
            List<float[]>? here = Read(host), there = Read(guest);
            if (here == null || there == null) problems.Add("nothing was set down, or it was gone too soon");
            else if (here.Count != there.Count) problems.Add($"{here.Count} on the host's screen, {there.Count} on the guest's");
            else
                for (int i = 0; i < here.Count; i++)
                {
                    float apart = Vector2.Distance(new Vector2(here[i][0], here[i][1]), new Vector2(there[i][0], there[i][1]));
                    if (apart > Near) problems.Add($"number {i + 1} is {apart:F2} units from the host's");
                    else if (there[i][2] < Aside.magnitude / 2f) problems.Add($"proves nothing: number {i + 1} began only {there[i][2]:F2} units away");
                }
            return problems;
        }

        private static List<float[]>? Read(string text)
        {
            if (!text.StartsWith(Mark, StringComparison.Ordinal)) return null;
            var all = text.Substring(Mark.Length).Split(' ').Select(one => one.Split(',')).ToList();
            return all.Any(one => one.Length != 3) ? null : all.Select(one => one.Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray()).ToList();
        }
    }
}
#endif
