using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
    // A cast can let go of its thing by itself and run on for a moment. A blow in that moment found nothing in the host's hand and named the wizard's place, and a friend's copy, which still held
    // the thing, let it burst there: the great drill of Earth Drill 3.2 units from the host's (moments-3 2027-01-02_00-08-33, 112.7 s). So the host keeps where the thing was in the last step of its cast.
    // The ball of a Water Dash flies on from where the dash ends, and its time runs from the press. The own dash of a guest ran on until the word was here, and the ball then flew from the host's place
    // for what was left of its time: it burst 2.4 units short of the host's (moments-1 2027-01-01_23-47-40, 65.3 s). Or the dash was over already, and the ball burst further on than the host's. So it is
    // put where the host's is at the same age (Network/BallAhead.cs), and its time stays as it is.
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

        private static readonly Dictionary<Type, FieldInfo> Holds = Leave.Where(row => row.Value != "").ToDictionary(row => row.Key, row => AccessTools.DeclaredField(row.Key, row.Value));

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

        private static readonly Held[] _held = new Held[NetManager.MaxSlots]; // host: where the last thing that each wizard held was, in the last step of its cast or as that ended

        private static readonly AccessTools.FieldRef<Player.WaterDash, WaterBallProjectile?> Ball = AccessTools.FieldRefAccess<Player.WaterDash, WaterBallProjectile?>("currentWB");
        private static BallAhead _ball; // guest: of the own wizard's last Water Dash that was cut on the host

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (var each in Leave.Keys)
            {
                var one = each;
                yield return () => h.Patch(AccessTools.DeclaredMethod(one, "OnExit"), prefix: new HarmonyMethod(typeof(DashEndPlace), nameof(ToThePlace)),
                    finalizer: new HarmonyMethod(typeof(DashEndPlace), nameof(AndBack)));
            }
            // Only there does a cast let go of its thing before it ends (PatchCheck, Leaving.cs).
            foreach (var step in Holds.Keys.Select(type => AccessTools.DeclaredMethod(type, "ExecuteSkill")).Where(step => step != null))
            {
                var one = step;
                yield return () => h.Patch(one, prefix: new HarmonyMethod(typeof(DashEndPlace), nameof(KeepPlace)));
            }
        }

        /// <summary>What goes along with the wizard in this cast and stays where it ends, or null.</summary>
        internal static Component? HeldBy(Player.SkillState cast) =>
            Holds.TryGetValue(cast.GetType(), out var field) && field.GetValue(cast) is Component thing && thing != null ? thing : null;

        // Host, every picture of such a cast: this step may be the one that lets go.
        private static void KeepPlace(Player.SkillState __instance)
        {
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            var wizard = __instance.parent;
            if (wizard != null && wizard.playerID >= 0 && wizard.playerID < _held.Length && HeldBy(__instance) is Component its) Keep(__instance, its);
        }

        private static void Keep(Player.SkillState cast, Component its) => _held[cast.parent.playerID] = new Held { Cast = LateShots.CastOf(cast), At = its.transform.position };

        private static void OnSceneLoaded(string scene) => Clear();

        private static void Clear()
        {
            Array.Clear(_ends, 0, _ends.Length);
            Array.Clear(_held, 0, _held.Length);
            _ball = default(BallAhead);
        }

        /// <summary>Host: from where this cast ends: the place of what it holds or held last, or of the wizard. Ice comes a frame after the news of it: where that is now.</summary>
        internal static Vector2 PlaceOf(Player wizard, int skill)
        {
            var arcana = wizard.assignedSkills[skill];
            if (arcana != null)
            {
                if (ReferenceEquals(wizard.fsm.currentState, arcana) && HeldBy(arcana) is Component thing) return thing.transform.position;
                var cast = LateShots.CastOf(arcana);
                if (cast.IsKnown && _held[wizard.playerID].Cast.Equals(cast)) return _held[wizard.playerID].At;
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
        /// <param name="met">The newest input that the host's wizard had met then.</param>
        internal static void Cut(Player wizard, CastId there, float x, float y, ushort met)
        {
            BallIsCut(wizard, there, new Vector2(x, y), met);
            if (!there.IsKnown || !(wizard.fsm.currentState is Player.SkillState cast) || !Leave.ContainsKey(cast.GetType()) || PlayerStateSync.CastingSlot(wizard) != there.Skill) return;
            if (!AttackDice.LastCast(wizard.playerID, there.Skill).Equals(there)) return;
            _ends[wizard.playerID] = new End { Cast = cast, At = new Vector2(x, y), Until = Time.unscaledTime + SoonSec };
        }

        // The word of a fall comes with every news of it, and the wizard is led back in between: the first one counts.
        // Only the own wizard is ahead by more than a picture or two: a friend's copy begins its dash by the same line on which the word comes.
        private static void BallIsCut(Player wizard, CastId there, Vector2 at, ushort met)
        {
            if (NetManager.IsHost || wizard.playerID != NetManager.OwnSlot || !there.IsKnown || _ball.Cast.Equals(there)) return;
            if (!(AttackDice.CastBy(wizard, there.Skill, there.Press) is Player.WaterDash dash) || !AttackDice.LastCast(wizard.playerID, there.Skill).Equals(there)) return;
            if (!OwnActionPrediction.TryGetAge(there.Press, met, out float age)) return;
            bool rides = ReferenceEquals(wizard.fsm.currentState, dash);
            var ball = rides ? Ball(dash) : RefusedThings.MadeByCast(wizard.playerID, there, typeof(WaterBallProjectile)) as WaterBallProjectile;
            if (ball == null || !ball.gameObject.activeInHierarchy) return;
            Vector2 from = at + (Vector2)(wizard.attackOriginTrans.position - wizard.transform.position), way = rides ? dash.inputVector : ball.moveVector;
            _ball = new BallAhead { Cast = there, HostsAge = age, FromX = from.x, FromY = from.y, Reach = Vector2.Dot((Vector2)ball.transform.position - from, way) };
            if (!rides && AttackDice.CastAgo(dash) is float ago) PutBall(ball, way, ago); // else as the dash ends, which is now or in the next picture
        }

        private static void PutBall(WaterBallProjectile ball, Vector2 way, float ago)
        {
            Vector2 to = new Vector2(_ball.FromX, _ball.FromY) + _ball.Ahead(ago, ball.moveSpeed) * way;
            BodyMoves.By(ball.transform, ball.rigidbody2D, to - (Vector2)ball.transform.position);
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
            if (NetManager.IsHost && HeldBy(__instance) is Component its) Keep(__instance, its);
            if (!NetManager.IsHost && wizard.playerID == NetManager.OwnSlot && __instance is Player.WaterDash dash && Ball(dash) is WaterBallProjectile ball && ball != null
                && _ball.Cast.IsKnown && LateShots.CastOf(dash).Equals(_ball.Cast) && AttackDice.CastAgo(dash) is float ago) PutBall(ball, dash.inputVector, ago);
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
