using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some arcana make their shot in the hand and throw it later: a ball of fire, a lance, the boulder. A blow before the throw makes the game drop it.
    // LateShots counts a shot when it is made, so the host's word of the blow said "one shot" for a ball that never left the hand there, and a guest who was
    // a few milliseconds ahead let its own fly on to the wall, where it burst on that screen alone (moments-3 2026-12-29_11-49-36, 81.0 s).
    // So the host takes off what its wizard dropped. And what the guest's copy still holds is left to the game, which drops it with the blow, as on the host.
    // Not here, with the reason in tools/PatchCheck/InTheHand.cs, which fails for an arcana that drops a shot and is in neither place.
    [ModFeature]
    internal static class HeldShots
    {
        private delegate void Finder(Player.SkillState cast, bool hurt, List<Projectile> into);

        private static readonly AccessTools.FieldRef<Player.SkillState, bool> Executed = AccessTools.FieldRefAccess<Player.SkillState, bool>("skillExecuted");
        private static readonly AccessTools.FieldRef<Player.ShootFireball, Fireball> Ball = AccessTools.FieldRefAccess<Player.ShootFireball, Fireball>("currentFB");
        private static readonly AccessTools.FieldRef<Player.UseThrowBoulder, Boulder> Rock = AccessTools.FieldRefAccess<Player.UseThrowBoulder, Boulder>("currentTB");
        private static readonly AccessTools.FieldRef<Player.UseThrowBoulder, bool> RockThrown = AccessTools.FieldRefAccess<Player.UseThrowBoulder, bool>("boulderThrown");
        private static readonly AccessTools.FieldRef<Player.UseHammerThrow, EarthHammer> Hammer = AccessTools.FieldRefAccess<Player.UseHammerThrow, EarthHammer>("currentEH");
        private static readonly AccessTools.FieldRef<Player.UseHammerThrow, bool> HammerThrown = AccessTools.FieldRefAccess<Player.UseHammerThrow, bool>("spinCompleted");
        private static readonly AccessTools.FieldRef<Player.UseBlazingCombo, BlazingComboProjectile> Fist = AccessTools.FieldRefAccess<Player.UseBlazingCombo, BlazingComboProjectile>("currentBC");
        private static readonly AccessTools.FieldRef<Player.ThrowIceLance, IceLance[]> Lances = AccessTools.FieldRefAccess<Player.ThrowIceLance, IceLance[]>("lanceArray");
        private static readonly AccessTools.FieldRef<Player.ThrowIceLance, int> LanceCount = AccessTools.FieldRefAccess<Player.ThrowIceLance, int>("spawnCount");
        private static readonly AccessTools.FieldRef<IceLance, bool> LanceThrown = AccessTools.FieldRefAccess<IceLance, bool>("thrown");
        private static readonly AccessTools.FieldRef<Player.AirDartBasic, AirDart> Dart = AccessTools.FieldRefAccess<Player.AirDartBasic, AirDart>("currentAD");
        private static readonly AccessTools.FieldRef<Player.AirSpinBasic, AirSpinner> Spinner = AccessTools.FieldRefAccess<Player.AirSpinBasic, AirSpinner>("currentAS");

        private static readonly AccessTools.FieldRef<Player.MultiShotState, List<Projectile>> Arrows = AccessTools.FieldRefAccess<Player.MultiShotState, List<Projectile>>("arrowList");
        private static readonly AccessTools.FieldRef<MultiShotArrow, bool> Released = AccessTools.FieldRefAccess<MultiShotArrow, bool>("isReleased");

        // For which next states the OnExit of an arcana takes more than what waits in the hand: it asks whether the name has this in it. Death was taken for a stun with all three, so an air
        // spinner that the host's dead wizard had never made went on round the guest's (last-cast 2026-12-29_23-41-51). coverage/cast-ends.tsv has all arcana that ask, and PatchCheck
        // (InTheHand.cs) compares both with the game.
        private static readonly Dictionary<Type, string[]> Asks = new Dictionary<Type, string[]>
        {
            { typeof(Player.ThrowIceLance), new[] { "Hurt", "Dead" } },
            { typeof(Player.AirDartBasic), new[] { "Hurt" } },
            { typeof(Player.AirSpinBasic), new[] { "Hurt" } },
            { typeof(Player.MultiShotState), new[] { "Hurt", "Dead" } },
            { typeof(Player.WaterDash), new[] { "Hurt", "Dead" } }, // these two: LeftAtTheEnd
            { typeof(Player.FireDashState), new[] { "Hurt", "Dead" } },
        };

        // Whose OnExit drops shots, and which ones, as that method decides it. ThrowIceLance calls the one of the held arcana, and is found first.
        private static readonly KeyValuePair<Type, Finder>[] Droppers =
        {
            Row<Player.ShootFireball>((cast, hurt, into) => { if (!Executed(cast)) Add(Ball(cast), into); }),
            Row<Player.UseThrowBoulder>((cast, hurt, into) => { if (!RockThrown(cast)) Add(Rock(cast), into); }),
            Row<Player.UseHammerThrow>((cast, hurt, into) => { if (!HammerThrown(cast)) Add(Hammer(cast), into); }),
            Row<Player.UseBlazingCombo>((cast, hurt, into) => Add(Fist(cast), into)), // it lets go of each that it throws
            Row<Player.ThrowIceLance>(OfLances),
            Row<Player.ProjectileHoldAttackState>((cast, hurt, into) => { if (!Executed(cast)) Add(cast.currentProjectile, into); }),
            // These two go only with a wizard that is stunned, not with one that dies (Asks), and also when they are on their way.
            Row<Player.AirDartBasic>((cast, hurt, into) => { if (hurt) Add(Dart(cast), into); }),
            Row<Player.AirSpinBasic>((cast, hurt, into) => { if (hurt) Add(Spinner(cast), into); }),
            // Its arrows hang in the air for a moment before they shoot off, and a stun or a death takes those that still hang. They shoot off in the order in which they were made.
            Row<Player.MultiShotState>((cast, hurt, into) =>
            {
                if (!hurt) return;
                foreach (var arrow in Arrows(cast))
                    if (arrow is MultiShotArrow one && one != null && !Released(one)) Add(one, into);
            }),
        };

        // What these leave as they end, but not if a stun or a death cuts them short: the ball of a Water Dash flies on, an upgraded Fire Dash ends with a burst.
        private static readonly Dictionary<Type, Type> AtTheEnd = new Dictionary<Type, Type>
        {
            { typeof(Player.WaterDash), typeof(WaterBallProjectile) },
            { typeof(Player.FireDashState), typeof(FlameBurst) },
        };

        /// <summary>The kind of thing that this cast would have left at its end, and that the host's, which this has cut short, did not leave; null: none. One whose dash was over here
        /// a moment before the host's was cut had it alone. next: as in Of.</summary>
        internal static Type? LeftAtTheEnd(Player.SkillState? cast, string next) =>
            cast != null && AtTheEnd.TryGetValue(cast.GetType(), out var kind) && Array.Exists(Asks[cast.GetType()], next.Contains) ? kind : null;

        // Things that are no shots and that a cast lets go of as it does its work. Stopped before, its OnExit stops them. All other arcana end such a thing before they let go of it
        // (tools/PatchCheck/SwungOut.cs).
        private static readonly Dictionary<Type, Type> SetOff = new Dictionary<Type, Type> { { typeof(Player.UseShockNova), typeof(ShockNova) } };

        /// <summary>The kind of thing that the host's wizard still held and so never set off, or null. A nova went on for a guest whose copy had set it off: four strokes with their
        /// sounds, 0.3 s long (soak-versus-4p 2026-12-29_22-02-09, 62.7 s).</summary>
        internal static Type? NeverSetOff(Player.SkillState? cast, bool fired) => !fired && cast != null && SetOff.TryGetValue(cast.GetType(), out var kind) ? kind : null;

        private static readonly AccessTools.FieldRef<ShockNova, bool> NovaWentOff = AccessTools.FieldRefAccess<ShockNova, bool>("isReleased");

        /// <summary>This thing of SetOff has gone off here, or has ended. What it sounded and showed before that, the host's had too while it was held.</summary>
        internal static bool HasGoneOff(Component? thing) => thing is ShockNova nova && NovaWentOff(nova);

        /// <summary>The host's wizard had made this shot too, and what ended its cast broke it there: arrows and a ball that a guest's copy had already let go. Such a one does not
        /// just vanish: seven arrows did, without the puff that the host saw, and the ball of a Water Dash without its splash (last-cast 2026-12-30_06-49-01, 28.7 and 32.5 s).
        /// fired: the host's cast had done its work (HitFlags.CastFired). next: as in Of.</summary>
        internal static bool BrokeThere(Player.SkillState? cast, string next, bool fired) =>
            (cast is Player.WaterDash || fired && cast is Player.MultiShotState) && Array.Exists(Asks[cast.GetType()], next.Contains);

        /// <summary>The game breaks what this cast holds as that state ends it, on every screen by itself. So a copy that was behind makes those too, just before: eight arrows of a
        /// Multi Shot came with their sound and broke with their puff on the host's screen alone (steps-cut-versus 2026-12-30_21-17-43, 46.4 s). next: as in Of.</summary>
        internal static bool BreaksThem(Player.SkillState? cast, string next) => cast != null && Asks.TryGetValue(cast.GetType(), out var asks) && Array.Exists(asks, next.Contains);

        private static KeyValuePair<Type, Finder> Row<T>(Action<T, bool, List<Projectile>> find) where T : Player.SkillState =>
            new KeyValuePair<Type, Finder>(typeof(T), (cast, hurt, into) => find((T)cast, hurt, into));

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (var row in Droppers)
            {
                var type = row.Key;
                if (type == typeof(Player.ThrowIceLance)) continue; // calls the base one before it does anything itself
                yield return () => h.Patch(AccessTools.DeclaredMethod(type, "OnExit"), prefix: new HarmonyMethod(typeof(HeldShots), nameof(Leaves)));
            }
        }

        private static void Leaves(Player.SkillState __instance)
        {
            if (NetManager.IsConnected && NetManager.IsHost) LateShots.Dropped(__instance, Of(__instance, __instance.parent.fsm.nextStateName ?? "").Count);
        }

        /// <summary>What the game drops if this cast ends now. next: the name of the state that ends it, "" for ice, a fall or a pull.</summary>
        internal static List<Projectile> Of(Player.SkillState? cast, string next)
        {
            var held = new List<Projectile>();
            if (cast == null) return held;
            foreach (var row in Droppers)
            {
                if (!row.Key.IsInstanceOfType(cast)) continue;
                row.Value(cast, Asks.TryGetValue(row.Key, out var asks) && Array.Exists(asks, next.Contains), held);
                break;
            }
            return held;
        }

        /// <summary>
        /// Guest: that many arrows of the host's Multi Shot had shot off when a stun or a death ended it, and those are not broken here either, however many still hang. The copy was some
        /// frames behind, all nine broke here, and the host's flew on and could hurt somebody who did not see them (steps-cut-versus 2026-12-30_21-49-14, 42.3 s). They shoot off in their own time.
        /// </summary>
        internal static void HadShotOff(Player wizard, Player.SkillState? arcana, string next, int made)
        {
            if (!(arcana is Player.MultiShotState volley) || !ReferenceEquals(wizard.fsm.currentState, arcana) || !Array.Exists(Asks[typeof(Player.MultiShotState)], next.Contains)) return;
            var all = Arrows(volley);
            for (int i = 0; i < made && i < all.Count; i++)
                if (all[i] is MultiShotArrow one && one != null) Released(one) = true;
        }

        /// <summary>The hammer that this cast swings and has not thrown yet, or null.</summary>
        internal static EarthHammer? HammerIn(Player.SkillState cast) => cast is Player.UseHammerThrow swing && !HammerThrown(swing) && Hammer(swing) != null ? Hammer(swing) : null;

        /// <summary>This cast forgets a shot of Of, and the game does not end it as the cast ends.</summary>
        internal static void LetGo(Player.SkillState cast, Projectile shot)
        {
            // Its own fields and those of the states under it: a ball of water is in two.
            for (Type? each = cast.GetType(); each != null && each != typeof(object); each = each.BaseType)
                foreach (var field in each.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (typeof(Projectile).IsAssignableFrom(field.FieldType) && ReferenceEquals(field.GetValue(cast), shot)) field.SetValue(cast, null);
                    else if (typeof(Projectile[]).IsAssignableFrom(field.FieldType) && field.GetValue(cast) is Projectile[] all)
                        for (int i = 0; i < all.Length; i++)
                            if (ReferenceEquals(all[i], shot)) all[i] = null!;
                }
            if (cast is Player.MultiShotState volley) Arrows(volley).Remove(shot);
        }

        private static void OfLances(Player.ThrowIceLance cast, bool hurt, List<Projectile> into)
        {
            if (Executed(cast)) return;
            var all = Lances(cast);
            for (int i = 0; all != null && i < all.Length && i < LanceCount(cast); i++)
            {
                // Ice or a fall takes only those that wait. They leave in another order than they were made in: PlaceOf.
                if (hurt || all[i] == null || !LanceThrown(all[i])) Add(all[i], into);
            }
            Add(cast.currentProjectile, into);
        }

        private static readonly int[] Order = (int[])AccessTools.Field(typeof(Player.ThrowIceLance), "shootArr").GetValue(null);

        /// <summary>
        /// Which one of its cast a shot is that was made as number made: in the order in which they leave the hand, for the word of a cut is only how many have left.
        /// The lances of the signature are made from one side to the other, and leave from the middle.
        /// </summary>
        internal static int PlaceOf(Player.SkillState cast, int made) => cast is Player.ThrowIceLance && cast.isUltimate ? UnfiredShots<Projectile>.PlaceIn(Order, made) : made;

        private static void Add(Projectile? shot, List<Projectile> into)
        {
            if (shot != null && shot.gameObject.activeSelf && !into.Contains(shot)) into.Add(shot);
        }
    }
}
