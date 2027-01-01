using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Heroic Leap dashes until it meets somebody and leaps from there, and so does Flame Punch with its leap back. When only the guest's met somebody, because the wizard there evaded on the
    // host, the guest's leapt up to five units before the host's. "Nobody" (ArcanaMeets) took back the touch, but nothing is corrected in a flight (WizardFlights), so it flew all of its
    // leap beside the host's and jumped as it had landed: the own wizard and every copy (soak-versus-4p 2026-12-29_22-02-09, 474 and 651 s).
    // So "nobody" says where the host's leap lands, and the flight here glides over there (LeapGlide). What it does as it lands comes there too. What that hits the host alone decides, from
    // where its own wizard lands.
    // The same for every other leap (Catcher.Leap, once in each cast): a blow threw the host's wizard 2.4 units aside, the news of it came in a long frame of its player's own game, and his
    // Wind Slam had begun from the old place by then. It flew beside the host's for half a second and struck there (soak-versus-4p 2026-12-29_22-02-09, 1429.2 s).
    // And where it begins. A guest whose game stood still hears of the cast late and of the host's place in the same picture, so the copy was first put to where the host's wizard had leapt to
    // and leapt on from there: the lightning field of a Thunder Drop lay 4.7 units behind its blow (no-aim 2026-12-30_12-00-10, 18.9 s). So the word says where the cast began on the
    // host, and a copy that is elsewhere begins it there: its dust, its sound, what it leaves and its way are the host's.
    [ModFeature]
    internal static class LeapPlaces
    {
        private sealed class Waiting
        {
            public CastId Cast;
            public Vector2 HostLands;
            public float Until; // by when it has to begin here; it may be under way already
            public bool Begun;
            public readonly LeapGlide Glide = new LeapGlide();
        }

        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> From = AccessTools.FieldRefAccess<ThrownItem, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> To = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly Waiting?[] _waiting = new Waiting?[NetManager.MaxSlots]; // null: nothing to do

        private const float WaitSec = 1f; // a friend's cast may come here after the word

        // Places that these keep in the cast for a later throw, and by which they go down. The first is where the cast comes down, the same all through it; all are moved with the flight.
        private static readonly Dictionary<System.Type, FieldInfo[]> Kept = new Dictionary<System.Type, FieldInfo[]>
        {
            { typeof(Player.UseWindSlam), Fields(typeof(Player.UseWindSlam), "ultStartPos", "ultEndPos") }, // the signature; the ordinary one goes by startPosition (GoalOf)
            { typeof(Player.UseThunderDrop), Fields(typeof(Player.UseThunderDrop), "dropPosition") },
            { typeof(Player.UseWaterSlam), Fields(typeof(Player.UseWaterSlam), "targetPosition") },
        };
        // These fly by a clock of their own, in 0.125 s, and are no ThrownItem. The host tells of them too, for where they begin; in so short a flight nothing is led over.
        private static readonly Dictionary<System.Type, FieldInfo> ByOwnClock = new Dictionary<System.Type, FieldInfo>
        {
            { typeof(Player.UseChaosDrop), Fields(typeof(Player.UseChaosDrop), "dropPos")[0] },
            { typeof(Player.TeleStrikeState), Fields(typeof(Player.TeleStrikeState), "endPosition")[0] },
        };
        // A vine leaps to whom it touched, which has words of its own; Whirlpool is steered all the way.
        private static readonly HashSet<System.Type> Otherwise = new HashSet<System.Type> { typeof(Player.UseVineJump), typeof(Player.UseWhirlpool) };
        private static readonly FieldInfo Start = AccessTools.DeclaredField(typeof(Player.BaseJumpState), "startPosition");
        private static readonly FieldInfo Field = AccessTools.DeclaredField(typeof(Player.UseThunderDrop), "lightningField") ?? throw new System.MissingFieldException("UseThunderDrop", "lightningField");
        private static readonly Vector2[] _began = new Vector2[NetManager.MaxSlots]; // host: where the last cast of each wizard began
        private static readonly KeyValuePair<CastId, Vector2>?[] _hostBegan = new KeyValuePair<CastId, Vector2>?[NetManager.MaxSlots]; // guest: the same, by the last word
        private static readonly KeyValuePair<CastId, Vector2>?[] _hostLands = new KeyValuePair<CastId, Vector2>?[NetManager.MaxSlots]; // guest: where the last leap of each came down there, or will
        private static readonly AccessTools.FieldRef<Player.BaseJumpState, bool> HasLanded = AccessTools.FieldRefAccess<Player.BaseJumpState, bool>("hasLanded");
        private static readonly CastId[] _flew = new CastId[NetManager.MaxSlots]; // guest: the last cast of each wizard that carried it off here
        private static readonly CastId[] _told = new CastId[NetManager.MaxSlots]; // host: the last leap of each wizard that the guests were told of

        private static FieldInfo[] Fields(System.Type type, params string[] names) => names.Select(name => AccessTools.DeclaredField(type, name)
            ?? throw new System.MissingFieldException(type.Name, name)).ToArray();

#if DEBUG
        /// <summary>Where the last leap of each wizard went on this screen, for the test.</summary>
        internal static readonly Vector2?[] Lands = new Vector2?[NetManager.MaxSlots];
        /// <summary>Where the last cast of each wizard began on this screen, and how far from there it had been before it was put there.</summary>
        internal static readonly Vector2[] Began = new Vector2[NetManager.MaxSlots];
        internal static readonly float[] WasOff = new float[NetManager.MaxSlots];
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "leaps go where the host's do", Tick); // the word is done at 651

        // Every cast calls it before it asks where its wizard is. After AttackDice, which gives the cast its number.
        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "BaseOnEnter"),
            postfix: new HarmonyMethod(typeof(LeapPlaces), nameof(Begins)) { priority = Priority.Last });

        private static void Begins(Player.SkillState __instance)
        {
            if (!NetManager.SessionActive) return;
            var wizard = __instance.parent;
            int slot = wizard.playerID;
            if (slot < 0 || slot >= _began.Length) return;
            Vector2 at = wizard.transform.position;
#if DEBUG
            WasOff[slot] = 0f;
#endif
            if (NetManager.IsHost) _began[slot] = at;
            else if (slot != NetManager.OwnSlot && _hostBegan[slot] is KeyValuePair<CastId, Vector2> told && CastOf(wizard, slot, __instance).Equals(told.Key))
            {
                Vector2 from = told.Value;
                float off = Vector2.Distance(at, from);
#if DEBUG
                WasOff[slot] = off;
#endif
                if (off >= LeapGlide.Least && off <= LeapGlide.Most)
                {
                    WizardCopies.GoesTo(wizard, from);
                    ThrottledLog.Info("leap-begins", $"[Meets] P{slot}'s leap came late, {off:F1} units on: it begins at the host's place {from}", burst: 5);
                }
            }
#if DEBUG
            Began[slot] = wizard.transform.position;
#endif
        }

        /// <summary>Host: where the leap of this wizard comes down. (0, 0), which no leap hits by chance: it is on none.</summary>
        internal static Vector2 LandsAt(Player? wizard) =>
            RefusedCasts.FlightOf(wizard?.fsm?.currentState as Player.SkillState) is ThrownItem flight ? To(flight) : Vector2.zero;

        // Where this cast comes down on this screen; null: that is not settled yet, or it does not leap.
        private static Vector2? GoalOf(Player.SkillState? cast)
        {
            if (cast == null || Otherwise.Contains(cast.GetType())) return null;
            if (cast is Player.UseWindSlam && !cast.isUltimate) return (Vector2)Start.GetValue(cast);
            if (Kept.TryGetValue(cast.GetType(), out var kept)) return (Vector2)kept[0].GetValue(cast);
            return RefusedCasts.FlightOf(cast) is ThrownItem flight ? To(flight) : (Vector2?)null;
        }

        // The same, also for those by their own clock.
        private static Vector2? WayOf(Player.SkillState? cast) => cast != null && ByOwnClock.TryGetValue(cast.GetType(), out var end) ? (Vector2)end.GetValue(cast) : GoalOf(cast);

#if DEBUG
        /// <summary>Where the present cast of this wizard goes down on this screen; of a Thunder Drop, where its field lies.</summary>
        internal static Vector2 HeadsFor(Player wizard)
        {
            var now = wizard.fsm?.currentState as Player.SkillState;
            return now is Player.UseThunderDrop && Field.GetValue(now) is ParticleEffect field && field != null ? (Vector2)field.transform.position : WayOf(now) ?? Vector2.zero;
        }
#endif

        /// <summary>A cast begins under the name of one that never was. That one had carried the wizard off, this one has yet to.</summary>
        internal static void NamedAgain(int slot, CastId cast)
        {
            if (_flew[slot].Equals(cast)) _flew[slot] = default(CastId);
        }

        private static CastId CastOf(Player wizard, int slot, Player.SkillState? cast) =>
            cast == null ? default(CastId) : AttackDice.LastCast(slot, System.Array.IndexOf(wizard.assignedSkills, cast));

        /// <summary>Guest: the host's met nobody and leaps on, or it leaps anyway. This screen's may have met somebody, or may still do so, or it leapt from elsewhere. If not, both land in
        /// the same place, and nothing is done (LeapGlide.Least), but at the edge of a pit.</summary>
        internal static void Hear(TargetCaught word)
        {
            // Only this word says it, not the second one of Heroic Leap and Flame Punch.
            if (!NetManager.IsHost && word.By == Catcher.Leap && word.Caster < _hostBegan.Length) _hostBegan[word.Caster] = new KeyValuePair<CastId, Vector2>(word.Cast, new Vector2(word.FromX, word.FromY));
            var place = new Vector2(word.X, word.Y);
            if (NetManager.IsHost || place == Vector2.zero || word.Caster >= _waiting.Length) return;
            _hostLands[word.Caster] = new KeyValuePair<CastId, Vector2>(word.Cast, place);
            // Heroic Leap and Flame Punch say it twice.
            if (_waiting[word.Caster] is Waiting before && before.Cast.Equals(word.Cast) && Vector2.Distance(before.HostLands, place) < LeapGlide.LeastAtAPit) return;
            _waiting[word.Caster] = new Waiting { Cast = word.Cast, HostLands = place, Until = Time.time + WaitSec };
        }

        /// <summary>Guest: the feet of this copy are over a pit at the end of its leap, and the host's falls there too. The news of that comes after the blow (LeapGlide.FallsBeforeTheNews).</summary>
        internal static bool FallsWithTheHosts(Player wizard)
        {
            int slot = wizard.playerID;
            if (slot < 0 || slot >= _hostLands.Length || !(wizard.fsm?.currentState is Player.SkillState now)) return false;
            Vector2 at = wizard.transform.position;
            if (_hostLands[slot] is KeyValuePair<CastId, Vector2> lands && lands.Key.Equals(CastOf(wizard, slot, now)))
                return LeapGlide.FallsBeforeTheNews(true, Vector2.Distance(at, lands.Value), PitReturn.IsPitAt(lands.Value), false);
            return Otherwise.Contains(now.GetType()) && HasLanded((Player.BaseJumpState)now)
                && LeapGlide.FallsBeforeTheNews(false, 0f, false, Around.All(by => PitReturn.IsPitAt(at + LeapGlide.Least * by)));
        }

        private static readonly Vector2[] Around = { Vector2.zero, Vector2.up, Vector2.right, Vector2.down, Vector2.left };

        /// <summary>Guest: this copy is in a leap of which the host has said where it began, and has not set off yet. The host's can be on its way or through already. Tele Strike stands for
        /// 0.17 s and then goes from where it began: led to the host's place meanwhile, the copy ran 3.5 units ahead, struck there and jumped back (no-aim 2026-12-30_13-39-51, 52.8 s).</summary>
        internal static bool HasYetToFly(Player wizard)
        {
            int slot = wizard.playerID;
            return wizard.fsm?.currentState is Player.SkillState now && _hostBegan[slot] is KeyValuePair<CastId, Vector2> told
                && told.Key.Equals(CastOf(wizard, slot, now)) && !told.Key.Equals(_flew[slot]);
        }

        private static void Tick()
        {
            if (!NetManager.SessionActive) return;
            var wizards = GameController.playerScripts;
            for (int slot = 0; wizards != null && slot < wizards.Length && slot < _waiting.Length; slot++)
            {
                var wizard = wizards[slot];
                var now = wizard == null ? null : wizard.fsm?.currentState as Player.SkillState;
#if DEBUG
                if (RefusedCasts.FlightOf(now) is ThrownItem any) Lands[slot] = To(any);
#endif
                if (NetManager.IsHost) Tell(slot, wizard, now);
                else
                {
                    if (now != null && NetManager.IsConnected && WizardFlights.Goes(wizard!)) _flew[slot] = CastOf(wizard!, slot, now);
                    if (_waiting[slot] is Waiting one && !Glides(one, slot, wizard, now)) _waiting[slot] = null;
                }
            }
        }

        private static void Tell(int slot, Player? wizard, Player.SkillState? now)
        {
            if (wizard == null || !(WayOf(now) is Vector2 lands)) return;
            var cast = CastOf(wizard, slot, now);
            if (!cast.IsKnown || cast.Equals(_told[slot])) return;
            _told[slot] = cast;
            NetManager.SendMsg(MsgType.TargetCaught, TargetCaughtWire.Write(new TargetCaught
            {
                Caster = (byte)slot, By = Catcher.Leap, Target = TargetCaught.Nobody, X = lands.x, Y = lands.y, FromX = _began[slot].x, FromY = _began[slot].y, Cast = cast
            }));
        }

        // False: there is nothing more to do.
        private static bool Glides(Waiting one, int slot, Player? wizard, Player.SkillState? now)
        {
            if (wizard == null) return false;
            if (now == null || !CastOf(wizard, slot, now).Equals(one.Cast))
                return !one.Begun && Time.time < one.Until && !AttackDice.LastCast(slot, one.Cast.Skill).Equals(one.Cast); // it has yet to begin here
            one.Begun = true;
            if (!(GoalOf(now) is Vector2 goal)) return one.Glide.Active || Time.time < one.Until; // it leaps in a moment, or has landed: then its place is put right as ever
            if (!one.Glide.Active && !one.Glide.Begin(goal, one.HostLands, PitReturn.IsPitAt(goal) != PitReturn.IsPitAt(one.HostLands))) return false;
            Vector2 by = one.Glide.Step(Time.deltaTime);
            if (RefusedCasts.FlightOf(now) is ThrownItem flight)
            {
                From(flight) += by;
                To(flight) += by;
                AxeLanding.CountsToTheEnd(flight);
            }
            if (now is Player.BaseJumpState) Start.SetValue(now, (Vector2)Start.GetValue(now) + by);
            if (Kept.TryGetValue(now.GetType(), out var kept))
                foreach (var place in kept) place.SetValue(now, (Vector2)place.GetValue(now) + by);
            if (now is Player.UseThunderDrop && Field.GetValue(now) is ParticleEffect field && field != null) field.transform.position += (Vector3)by; // it lies where the drop will strike
            if (one.Glide.Active || Time.deltaTime <= 0f) return true;
            ThrottledLog.Info("leap-glides", $"[Meets] P{slot}'s leap went elsewhere on this screen: it lands at the host's place {one.HostLands}", burst: 5);
            return false;
        }

        private static void ForgetGone() => Clear();

        private static void OnSessionEnd()
        {
            Clear();
            System.Array.Clear(_began, 0, _began.Length);
#if DEBUG
            System.Array.Clear(Began, 0, Began.Length);
            System.Array.Clear(WasOff, 0, WasOff.Length);
#endif
        }

        private static void Clear()
        {
            System.Array.Clear(_waiting, 0, _waiting.Length);
            System.Array.Clear(_hostBegan, 0, _hostBegan.Length);
            System.Array.Clear(_hostLands, 0, _hostLands.Length);
            System.Array.Clear(_flew, 0, _flew.Length);
            System.Array.Clear(_told, 0, _told.Length);
#if DEBUG
            System.Array.Clear(Lands, 0, Lands.Length);
#endif
        }
    }
}
