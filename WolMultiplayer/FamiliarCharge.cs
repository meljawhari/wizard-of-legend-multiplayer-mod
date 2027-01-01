using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The familiar of a relic flies up to its target, stands still, charges at it and flies back. Each screen measured by itself when it was
    // close enough: 6 units. The copy's body is held where the host's is, and its target stands a little elsewhere, so at the edge it came no closer.
    // It charged half a second late, when the host's already came back, or not at all (playthrough-hard 2026-12-28_06-41-42, eight times).
    // Now it also charges when the host's does. It never gives up by itself: the host's next state ends its attack.
    // That state can come in the middle of its own charge. The game takes the blow away only at the end of one, so the copy kept it, and struck
    // whoever it flew past beside its wizard: a splash and a sound that nobody else had (ten times in the same run).
    // And it charges the way the host's does. Its target can have gone elsewhere since: a summoner teleported to the other side in just that frame, and
    // both guests saw the line and the charge 163 degrees off (playthrough-loop 2026-12-28_09-57-30, 1937.6 s).
    // And as far. The game moves its place beside the wizard by dice, also towards the camera, and counts that in the way to the target: nobody sees it, and
    // the charge is shorter by it. The host's went 0.7 of its reach, the guest's all of it (helpers 2026-12-28_19-36-48, 478.2 s).
    // A relic that is taken away takes its familiar along at once. If that was winding up, the guest's went on for a frame that is meant for what an attack has let off, 65 ms in place
    // of 16, and drew the line of a charge that never came: a warning of nothing (moments-random 2026-12-30_06-09-53, 150.0 s, and three more).
    // One that went a little later had its line up for two frames, and its copy, which was not that far, went without (moments-random 2026-12-31_00-53-32, 145.1 s).
    // So its death says whether the line had been seen, and the copy goes as soon as its own has been.
    [ModFeature]
    internal static class FamiliarCharge
    {
        private const float Everywhere = 1e6f;

        private static readonly AccessTools.FieldRef<ChargeFamiliar.AttackState, bool> InRange =
            AccessTools.FieldRefAccess<ChargeFamiliar.AttackState, bool>("inRange");
        private static readonly AccessTools.FieldRef<ChargeFamiliar.AttackState, float> LeashSquared =
            AccessTools.FieldRefAccess<ChargeFamiliar.AttackState, float>("atkDist");
        private static readonly AccessTools.FieldRef<ChargeFamiliar.AttackState, UnityEngine.Vector3> Way =
            AccessTools.FieldRefAccess<ChargeFamiliar.AttackState, UnityEngine.Vector3>("attackVector");
        private static readonly AccessTools.FieldRef<ChargeFamiliar.AttackState, UnityEngine.Vector3> End =
            AccessTools.FieldRefAccess<ChargeFamiliar.AttackState, UnityEngine.Vector3>("endVector");
        private static readonly AccessTools.FieldRef<ChargeFamiliar.AttackState, UnityEngine.Vector2> Start =
            AccessTools.FieldRefAccess<ChargeFamiliar.AttackState, UnityEngine.Vector2>("startVector");
        private static readonly AccessTools.FieldRef<ChargeFamiliar, float> Reach = AccessTools.FieldRefAccess<ChargeFamiliar, float>("attackRadius");
        private static readonly AccessTools.FieldRef<ChargeFamiliar, TargetLine> Line = AccessTools.FieldRefAccess<ChargeFamiliar, TargetLine>("targetLine");

        private static readonly AccessTools.FieldRef<ChargeFamiliar.AttackState, int> WindsUp = AccessTools.FieldRefAccess<ChargeFamiliar.AttackState, int>("chargeUpStopwatchID");

        private static readonly AccessTools.FieldRef<TargetLine, bool> LineIsUp = AccessTools.FieldRefAccess<TargetLine, bool>("lineVisible");

        private static bool HasLine(ChargeFamiliar familiar) => Line(familiar) != null && LineIsUp(Line(familiar));

        /// <summary>The line of its charge is up, and a frame has shown it.</summary>
        internal static bool ShowedLine(EnemyNetId netId, ChargeFamiliar.AttackState attack) => InRange(attack) && HasLine(attack.parent) && UnityEngine.Time.frameCount > netId.LineFrame;

        /// <summary>It was close enough and has wound up, which is to be heard. The line comes a frame later.</summary>
        internal static bool Began(ChargeFamiliar.AttackState attack) => InRange(attack);

        /// <summary>It flies at its target, or has. Before that there is only the line, and nothing of it is owed to anybody.</summary>
        internal static bool IsWoundUp(ChargeFamiliar.AttackState attack) => InRange(attack) && ChaosStopwatch.Check(WindsUp(attack));

        private struct Before
        {
            public bool WasInRange, LineWasUp;
#if DEBUG
            public bool Flew;
#endif
            public float? Reach; // guest: its own, while the host's word counts
        }

#if DEBUG
        /// <summary>For the tests: charges that began on this screen, and those that only the host's word began.</summary>
        internal static int Charges, ByWord;
        /// <summary>For the tests: frames in which the line of a charge was up on this screen.</summary>
        internal static int Lines;
        /// <summary>Host, for the tests: each familiar goes in its attack, as with its relic: before it is close enough, or in the frame in which it winds up.</summary>
        internal static bool GoesBefore, GoesAsItBegins;
        /// <summary>Host, for the tests: or as the line of its charge has been up for a frame.</summary>
        internal static bool GoesWithLine;
        /// <summary>Host, for the tests: how many did.</summary>
        internal static int Went;
        /// <summary>Guest, for the tests: its own measure never says that it is close enough.</summary>
        internal static bool Blind;
        /// <summary>Guest, for the tests: its target went to the other side a frame before.</summary>
        internal static bool Mirrored;
        /// <summary>Host, for the tests: it is this much closer to the camera than its target, as by the game's dice.</summary>
        internal static float Raised;
        /// <summary>For the tests: the way of each charge that flew on this screen.</summary>
        internal static readonly System.Collections.Generic.List<UnityEngine.Vector2> Ways = new System.Collections.Generic.List<UnityEngine.Vector2>();
        private const int MostWays = 200;

        private static void Go(ChargeFamiliar familiar)
        {
            if (familiar.fsm.queuedState == "Dead") return;
            Went++;
            familiar.fsm.QueueChangeState("Dead", false); // as ChargeFamiliarItem.Deactivate does: it is in its attack for one frame, so guests hear of that
        }
#endif

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(ChargeFamiliar.AttackState), "Update"),
                prefix: new HarmonyMethod(typeof(FamiliarCharge), nameof(MayCharge)), finalizer: new HarmonyMethod(typeof(FamiliarCharge), nameof(Charged)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChargeFamiliar.FollowState), "OnEnter"), postfix: new HarmonyMethod(typeof(FamiliarCharge), nameof(FliesBack)));
        }

        // False: the host's went as it wound up, and this one has done so. From the next frame on there would be a line.
        private static bool MayCharge(ChargeFamiliar.AttackState __instance, out Before __state)
        {
            var familiar = __instance.parent;
            __state = new Before { WasInRange = InRange(__instance), LineWasUp = HasLine(familiar) };
#if DEBUG
            __state.Flew = Flies(familiar);
#endif
#if DEBUG
            if (Raised != 0f && !__state.WasInRange && NetManager.IsHost && familiar.closestTarget?.hurtBoxTransform is UnityEngine.Transform target && target != null)
                familiar.transform.position = new UnityEngine.Vector3(familiar.transform.position.x, familiar.transform.position.y, target.position.z - Raised);
#endif
#if DEBUG
            if (GoesBefore && NetManager.IsHost && !__state.WasInRange)
            {
                __state.Reach = Reach(familiar);
                Reach(familiar) = 1f;
                Go(familiar);
                return true;
            }
#endif
            var puppet = EnemyStateSync.PuppetOf(familiar);
            if (puppet == null) return true;
            bool windsUpOnly = EnemyStateSync.WentInWindup(puppet);
            if (__state.WasInRange) return !windsUpOnly || IsWoundUp(__instance);
            LeashSquared(__instance) = float.MaxValue;
            bool told = windsUpOnly || EnemyStateSync.WentWithLine(puppet) || EnemyStateSync.HostHasCharged(puppet, out _, out _);
#if DEBUG
            if (Blind && !told)
            {
                __state.Reach = Reach(familiar);
                Reach(familiar) = 1.2f; // the game takes one off: only right beside it
                return true;
            }
#endif
            if (!told && EnemyStateSync.GoesNow(puppet))
            {
                __state.Reach = Reach(familiar);
                Reach(familiar) = 1f; // the host's went before it was close enough
                return true;
            }
            if (!told) return true;
            __state.Reach = Reach(familiar);
            Reach(familiar) = Everywhere;
            return true;
        }

        /// <summary>
        /// Host: it has its id now. With an enemy close by it attacks in the frame in which the relic makes it, one frame before that, and guests heard neither at
        /// whom nor that it charged: the first charge was left to their own measure (helpers 2026-12-28_08-44-43, 461.2 s and four more).
        /// </summary>
        internal static void HostNamed(ChargeFamiliar familiar)
        {
            EnemyStateSync.HostNamed(familiar);
            if (familiar.fsm.currentState is ChargeFamiliar.AttackState attack && InRange(attack)) EnemyStateSync.HostCharges(familiar, Way(attack));
        }

        // Also when the game threw: its reach must be its own again.
        private static void Charged(ChargeFamiliar.AttackState __instance, Before __state)
        {
            var familiar = __instance.parent;
            bool begins = InRange(__instance) && !__state.WasInRange;
            if (!__state.LineWasUp && HasLine(familiar) && EnemyStateSync.IdOf(familiar.fsm) is EnemyNetId its) its.LineFrame = UnityEngine.Time.frameCount;
            if (__state.Reach is float own)
            {
                Reach(familiar) = own;
                if (begins) End(__instance) = familiar.transform.position + Way(__instance) * own; // as the game has it
            }
#if DEBUG
            if (begins && Mirrored) Turn(__instance, -Way(__instance));
            if (__state.WasInRange && HasLine(familiar)) Lines++;
            if (GoesWithLine && NetManager.IsHost && __state.LineWasUp && HasLine(familiar)) Go(familiar);
            if (Flies(familiar) && !__state.Flew)
            {
                if (Ways.Count >= MostWays) Ways.RemoveAt(0);
                Ways.Add(Way(__instance));
            }
#endif
            if (InRange(__instance) && !Flies(familiar) && EnemyStateSync.PuppetOf(familiar) is EnemyNetId puppet) TurnAsOnHost(__instance, puppet);
            if (!begins) return;
            if (NetManager.IsHost) EnemyStateSync.HostCharges(familiar, Way(__instance));
#if DEBUG
            Charges++;
            if (GoesAsItBegins && NetManager.IsHost) Go(familiar);
            if (__state.Reach != null) ByWord++;
#endif
        }

        // It strikes only while it flies, not as it winds up.
        private static bool Flies(ChargeFamiliar familiar) => familiar.attack != null && familiar.attack.collider != null && familiar.attack.collider.enabled;

        // The word can come after the copy has begun by its own measure.
        private static void TurnAsOnHost(ChargeFamiliar.AttackState attack, EnemyNetId puppet)
        {
            const float SameLength = 0.02f;
            UnityEngine.Vector2 own = Way(attack);
            if (!EnemyStateSync.HostHasCharged(puppet, out byte way, out float length)
                || way == Heading.Of(own.x, own.y) && UnityEngine.Mathf.Abs(own.magnitude - length) <= SameLength) return;
            Heading.Read(way, out float x, out float y);
            Turn(attack, new UnityEngine.Vector3(x, y) * length);
        }

        private static void Turn(ChargeFamiliar.AttackState attack, UnityEngine.Vector3 way)
        {
            var familiar = attack.parent;
            Way(attack) = way;
            End(attack) = (UnityEngine.Vector3)Start(attack) + way * Reach(familiar);
            familiar.attack.knockbackOverwriteVector = way;
        }

        private static void FliesBack(ChargeFamiliar.FollowState __instance)
        {
            var familiar = __instance.parent;
            if (EnemyStateSync.PuppetOf(familiar) == null) return;
            if (familiar.attack != null && familiar.attack.collider != null) familiar.attack.collider.enabled = false;
            if (Line(familiar) != null) Line(familiar).IsVisible(false);
        }
    }
}
