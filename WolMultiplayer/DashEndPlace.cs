using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some dashes leave something where they end: the second post of a Chained Dash, whose lightning strikes a second later, a trap, a burst, a decoy. A blow that ends a
    // dash meets the guest's copy elsewhere on its way, and its player's own wizard up to a whole dash further on: the post stood 2.3 units from the host's
    // (moments-versus 2026-12-29_03-08-54, 106.2 s). The host says where its wizard was, and these ends count from there. The wizard itself is not moved: it comes back
    // by its own rules. The same for a fall, a pull and death (CutCast.X).
    // Others let go of something that goes along with the wizard: the shards of a Frost Wing Dash flew off from 1.9 units further on (moments-versus 2026-12-29_13-34-35,
    // 108.2 s), and a lunge breaks up what it holds in front of it. That thing is put where the host's was.
    // What is held follows its wizard once in each picture, so in a long one it is a part of the dash behind. Its distance from the wizard was taken as it was just then, and a lunge broke up
    // 3.2 units from the host's, behind the wizard (soak-versus-4p 2026-12-30_15-26-47, 1260.1 s). So for these the host names the place of the thing itself: nothing else counts as they end.
    // Ice ends a cast a picture after the blow, and the word goes out with the blow. The host's own dash was a step further by then: the two posts of a Chained Dash that was frozen as it began
    // stood 0.39 apart on the host and in one place on the guests, and the lightning between them struck on the host only (moments-versus 2027-01-01_05-51-26, 105.6 s). So the host's ends where its word said, too.
    // Which arcana ask for a place as they end, PatchCheck reads in the game's code (Leaving.cs): a new one needs a row here or a reason there.
    [ModFeature]
    internal static class DashEndPlace
    {
        // Those whose OnExit asks where the wizard is, or where the thing in this field is, which goes along with it. "": only the wizard.
        internal static readonly Dictionary<Type, string> Leave = new Dictionary<Type, string>
        {
            { typeof(Player.ChainedDash), "" }, { typeof(Player.AirTrapDash), "" }, { typeof(Player.BubbleDash), "" }, { typeof(Player.FireDashState), "" },
            { typeof(Player.IceDashState), "" }, { typeof(Player.WaterDash), "" }, { typeof(Player.ChaosCloneDash), "" },
            { typeof(Player.FrostWingDash), "" }, // FrostWings puts the shards to the wizard as they fly off
            { typeof(Player.FreezingLungeState), "currentFL" }, { typeof(Player.UseEarthDrill), "currentED" }, { typeof(Player.UsePiercingShock), "currentPS" },
            { typeof(Player.UseShieldCharge), "currentSC" }, { typeof(Player.UseTornadoKick), "currentTK" }, { typeof(Player.UseLightningFist), "curLightningFist" },
            { typeof(Player.UseFrostSurf), "curSurfboard" }
        };

        private const float SoonSec = 0.1f; // ice begins in the wizard's next frame

        private struct End
        {
            public Player.SkillState? Cast;
            public Vector2 At;
            public float Until;
        }

        private static readonly End[] _ends = new End[NetManager.MaxSlots];

        private struct Held
        {
            public CastId Cast;
            public Vector2 At;
        }

        private static readonly Held[] _held = new Held[NetManager.MaxSlots]; // host: what the last cast of each wizard held as it ended, and where

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (var each in Leave.Keys)
            {
                var one = each;
                yield return () => h.Patch(AccessTools.DeclaredMethod(one, "OnExit"), prefix: new HarmonyMethod(typeof(DashEndPlace), nameof(ToThePlace)),
                    finalizer: new HarmonyMethod(typeof(DashEndPlace), nameof(AndBack)));
            }
        }

        /// <summary>What goes along with the wizard in this cast and stays where it ends, or null.</summary>
        internal static Component? HeldBy(Player.SkillState cast) =>
            Leave.TryGetValue(cast.GetType(), out string field) && field != "" && AccessTools.DeclaredField(cast.GetType(), field).GetValue(cast) is Component thing && thing != null ? thing : null;

        private static void OnSceneLoaded(string scene) => Clear();

        private static void Clear()
        {
            Array.Clear(_ends, 0, _ends.Length);
            Array.Clear(_held, 0, _held.Length);
        }

        /// <summary>Host: from where this cast ends: the place of what it holds, or of the wizard. Ice comes a frame after the news of it: where that is now.</summary>
        internal static Vector2 PlaceOf(Player wizard, int skill)
        {
            var arcana = wizard.assignedSkills[skill];
            if (arcana != null)
            {
                var cast = LateShots.CastOf(arcana);
                if (cast.IsKnown && _held[wizard.playerID].Cast.Equals(cast)) return _held[wizard.playerID].At;
                if (ReferenceEquals(wizard.fsm.currentState, arcana) && HeldBy(arcana) is Component thing) return thing.transform.position;
            }
            return wizard.transform.position;
        }

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _ends.Length; slot++)
                if (_ends[slot].Cast is Player.SkillState cast && GoneThings.IsGone(cast)) _ends[slot] = default(End);
        }

        private static void OnSessionEnd() => Clear();

        /// <summary>Guest: before the blow, the fall, the pull or the death is shown. Only of the very cast that it ended on the host.</summary>
        internal static void Cut(Player wizard, CastId there, float x, float y)
        {
            if (!there.IsKnown || !(wizard.fsm.currentState is Player.SkillState cast) || !Leave.ContainsKey(cast.GetType()) || PlayerStateSync.CastingSlot(wizard) != there.Skill) return;
            if (!AttackDice.LastCast(wizard.playerID, there.Skill).Equals(there)) return;
            _ends[wizard.playerID] = new End { Cast = cast, At = new Vector2(x, y), Until = Time.unscaledTime + SoonSec };
        }

        /// <summary>Host: the word of a blow whose ice ends this cast in the next picture has named this place.</summary>
        internal static void Told(Player wizard, int skill, Vector2 at)
        {
            var arcana = wizard.assignedSkills[skill];
            _ends[wizard.playerID] = arcana != null && ReferenceEquals(wizard.fsm.currentState, arcana) && Leave.TryGetValue(arcana.GetType(), out string field) && field == ""
                ? new End { Cast = arcana, At = at, Until = Time.unscaledTime + SoonSec } : default(End);
        }

        private struct Stood
        {
            public Vector3 At;
            public Vector2 Body; // ahead of the picture by what the physics have moved it since
        }

        private static void ToThePlace(Player.SkillState __instance, out Stood? __state)
        {
            __state = null;
            var wizard = __instance.parent;
            if (wizard == null || wizard.playerID < 0 || wizard.playerID >= _ends.Length) return;
            if (NetManager.IsHost && HeldBy(__instance) is Component its) _held[wizard.playerID] = new Held { Cast = LateShots.CastOf(__instance), At = its.transform.position };
            var end = _ends[wizard.playerID];
            if (!ReferenceEquals(end.Cast, __instance)) return;
            _ends[wizard.playerID] = default(End);
            if (Time.unscaledTime > end.Until) return;
            if (Leave[__instance.GetType()] != "")
            {
                // It does not come back: it is let go here.
                if (HeldBy(__instance) is Component thing) BodyMoves.By(thing.transform, thing.GetComponent<Rigidbody2D>(), end.At - (Vector2)thing.transform.position);
                return;
            }
            var stands = wizard.transform.position;
            __state = new Stood { At = stands, Body = wizard.rigidbody2D.position };
            wizard.transform.position = new Vector3(end.At.x, end.At.y, stands.z);
        }

        private static void AndBack(Player.SkillState __instance, Stood? __state)
        {
            if (!(__state is Stood stood)) return;
            __instance.parent.transform.position = stood.At;
            __instance.parent.rigidbody2D.position = stood.Body;
        }
    }
}
