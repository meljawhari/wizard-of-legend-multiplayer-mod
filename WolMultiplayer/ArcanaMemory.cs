using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some arcana remember something from one cast to the next, and nothing ever sets it back:
    //   - The seven that are charged begin to charge at the pace of the cast before (ProjectileChargeAttackState.OnEnter makes the ball, and
    //     only then sets the pace). At the first cast that pace is 0, so it is fully charged at once. That is the game's own.
    //   - Sword Throw and Fire Bombard throw to the other side each time.
    //   - Wind Slam: an empowered one sends two more slams, and it keeps that it has sent them. Before its first cast it has not, so
    //     that one sends them unasked (the game's own). The refused cast was that first one for the guest only, and the host's three
    //     slams of the next cast were one there (refused-sweep-air 2026-12-28_08-14-25, 261.2 s).
    //   - Fire Beam sets where its picture begins only after it has begun to play it, so each cast begins where the last one meant to:
    //     0.1 of the way in after a plain one, 0.25 after a signature. After a refused signature the next one's beams came 74 ms sooner in
    //     the picture on both guests (refused-sweep-fire 2026-12-28_09-25-37, 152.3 s). It is the only one whose OnEnter does so.
    // A cast that the host refused had used that up on the guests only. The next Water Ball then ended without its explosion there, a Wind
    // Ball without its tornado, a Ball Lightning without its second strike, an Exploding Boulder without its caltrops, all of which the
    // host's had (refused-sweep-water 2026-12-28_07-27-46, 212.1 s, -earth 07-33-12, 175.2 s); Sword Throw changed sides for good.
    // Now a refused cast is taken out of what they remember, and whoever joins gets it with the run (RunState).
    // The other way round: a cast that a blow cut on the host counts as the host's did, also if the wizard was stunned here before it began.
    //   - Every basic arcana keeps the way of its last strike, and Earth Enhance reads it: it is told of a strike before that has its own way,
    //     so without an aim its rock flies where the strike before went, and before the first one towards the wizard. A strike that the host's
    //     wizard never began left its way on the guest only, and the rock of the next one landed 21 units from the host's (O543).
    //   - Flame Punch leaps back 2.5 units until it has once gripped somebody, and 4 from then on.
    //   - Shock Whip is over sooner if the one before has hit.
    // Which fields of the game's arcana live on is asked by PatchCheck (KeptFromBefore.cs), and coverage/kept-from-before.tsv answers for each.
    [ModFeature]
    internal static class ArcanaMemory
    {
        private struct Kept
        {
            internal Type Arcana;
            internal FieldInfo Field;
            internal bool Turns; // a bool that is turned round
            internal bool ByHits; // a cast sets it only when it hits: what a cut one of the host has done to it nobody knows here
            internal bool Way; // of the last strike, for every basic arcana
            internal FieldInfo? Count, Flying; // Wind Slam: how many more it has sent, and whether its signature is under way
        }

        // The place in this list goes over the wire (RunState).
        private static readonly List<Kept> All = new List<Kept>();
        private static readonly CastMemory[,] _casts = new CastMemory[NetManager.MaxSlots, InputState.Skills];
        private static readonly Player.SkillState?[,] _of = new Player.SkillState?[NetManager.MaxSlots, InputState.Skills];

        private static void Patch(Harmony h) // not before the game's types can be touched
        {
            foreach (var charged in new[] { typeof(Player.ShootBallLightningState), typeof(Player.ShootChargedArrowState), typeof(Player.UseChaosBall),
                typeof(Player.UseExplodingBoulder), typeof(Player.UseVacuumFlame), typeof(Player.UseWaterBall), typeof(Player.UseWindBall) })
                All.Add(new Kept { Arcana = charged, Field = AccessTools.Field(typeof(Player.ProjectileChargeAttackState), "calcChargeTime") });
            All.Add(new Kept { Arcana = typeof(Player.SwordThrowState), Field = AccessTools.Field(typeof(Player.SwordThrowState), "positiveArc"), Turns = true });
            All.Add(new Kept { Arcana = typeof(Player.UseFireBombard), Field = AccessTools.Field(typeof(Player.UseFireBombard), "posArc"), Turns = true });
            All.Add(new Kept
            {
                Arcana = typeof(Player.UseWindSlam), Field = AccessTools.Field(typeof(Player.UseWindSlam), "empCompleted"),
                Count = AccessTools.Field(typeof(Player.UseWindSlam), "empCounter"), Flying = AccessTools.Field(typeof(Player.UseWindSlam), "ultInProgress")
            });
            All.Add(new Kept { Arcana = typeof(Player.UseFireBeam), Field = AccessTools.Field(typeof(Player.SkillState), "animStartTime") });
            All.Add(new Kept { Arcana = typeof(Player.UseFlamePunch), Field = AccessTools.Field(typeof(Player.BaseJumpState), "jumpRange"), ByHits = true });
            All.Add(new Kept { Arcana = typeof(Player.UseShockWhip), Field = AccessTools.Field(typeof(Player.UseShockWhip), "targetHit"), ByHits = true });
            All.Add(new Kept { Arcana = typeof(Player.SkillState), Field = AccessTools.Field(typeof(Player.SkillState), "inputVector"), Way = true });
            for (int slot = 0; slot < _casts.GetLength(0); slot++)
                for (int skill = 0; skill < _casts.GetLength(1); skill++) _casts[slot, skill] = new CastMemory();
        }

        private static void OnSessionEnd()
        {
            Array.Clear(_of, 0, _of.Length);
            foreach (var casts in _casts) casts?.Clear();
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _of.GetLength(0); slot++)
                for (int skill = 0; skill < _of.GetLength(1); skill++)
                    if (_of[slot, skill] is Player.SkillState arcana && arcana.parent == null) _of[slot, skill] = null;
        }

        private static bool Find(Player.SkillState? arcana, out Kept kept)
        {
            kept = arcana == null ? default(Kept) : All.Find(k => k.Arcana == arcana.GetType());
            if (kept.Field == null && arcana != null && arcana.isBasic) kept = All.Find(k => k.Way);
            return kept.Field != null;
        }

        private static float ValueOf(Kept kept, object arcana)
        {
            if (kept.Count != null) return SentSlams.Of((bool)kept.Field.GetValue(arcana), (int)kept.Count.GetValue(arcana), (bool)kept.Flying!.GetValue(arcana));
            object now = kept.Field.GetValue(arcana);
            return now is Vector2 way ? StrikeWay.Of(way.x, way.y) : now is bool yes ? yes ? 1f : 0f : (float)now;
        }

        private static void Set(Kept kept, object arcana, float value)
        {
            if (kept.Count == null)
            {
                if (kept.Way)
                {
                    StrikeWay.Read(value, out float x, out float y);
                    kept.Field.SetValue(arcana, new Vector2(x, y));
                }
                else kept.Field.SetValue(arcana, kept.Field.FieldType == typeof(bool) ? (object)(value != 0f) : value);
                return;
            }
            SentSlams.Read(value, out bool sent, out int count, out bool flying);
            kept.Field.SetValue(arcana, sent);
            kept.Count.SetValue(arcana, count);
            kept.Flying!.SetValue(arcana, flying);
        }

        /// <summary>AttackDice: this cast begins and has its number; its state has done nothing yet.</summary>
        internal static void Begins(Player.SkillState arcana, int slot, int skill)
        {
            if (NetManager.IsHost || !Find(arcana, out var kept)) return;
            if (!ReferenceEquals(_of[slot, skill], arcana)) _casts[slot, skill].Clear();
            _of[slot, skill] = arcana;
            var cast = AttackDice.LastCast(slot, skill);
            float now = ValueOf(kept, arcana), first = _casts[slot, skill].Begins(cast.Press, cast.Number, now);
            if (first != now) Set(kept, arcana, first);
        }

        /// <summary>Guest: the host's wizard did not cast with this press. later: not after its stun either.</summary>
        internal static void Refused(int slot, int skill, ushort press, bool later) =>
            TakeOut(slot, skill, (CastMemory casts, bool turns, ref float now) => casts.NeverMade(press, later, turns, ref now));

        /// <summary>Guest: the host's wizard never began exactly this cast: a blow, a death or a fall came first. Said again, it changes nothing.</summary>
        internal static void NeverBegan(int slot, CastId cast) =>
            TakeOut(slot, cast.Skill, (CastMemory casts, bool turns, ref float now) => casts.NeverMadeThis(cast.Press, cast.Number, turns, ref now));

        private static readonly AccessTools.FieldRef<Player.ProjectileChargeAttackState, float> ChargeTime =
            AccessTools.FieldRefAccess<Player.ProjectileChargeAttackState, float>("chargeTime");
        private static readonly AccessTools.FieldRef<Player.SkillState, float> BeginsToAct = AccessTools.FieldRefAccess<Player.SkillState, float>("animExecTime");
        private static readonly AccessTools.FieldRef<Player.ProjectileChargeAttackState, bool> FasterEmpowered =
            AccessTools.FieldRefAccess<Player.ProjectileChargeAttackState, bool>("lowerChargeTimeOnEmpower");

        /// <summary>Guest: something cut this cast short on the host. After what it still owes has been fired here.</summary>
        internal static void CutThere(Player wizard, CutCast cut)
        {
            int slot = wizard.playerID, skill = cut.Cast.Skill;
            if (NetManager.IsHost || slot < 0 || slot >= NetManager.MaxSlots || skill < 0 || skill >= InputState.Skills || skill >= PlayerStateSync.ArcanaOf(wizard).Length) return;
            var arcana = wizard.assignedSkills[skill];
            // Each blade of Sword Throw turns it, but only as the signature, which throws several. After a single one nobody knows here which it was.
            // Nor does the word say whom a cut one had hit, or which way a strike went that never began here.
            if (!Find(arcana, out var kept) || kept.ByHits || kept.Way || arcana is Player.SwordThrowState && cut.Made == 1) return;
            if (!ReferenceEquals(_of[slot, skill], arcana)) _casts[slot, skill].Clear();
            _of[slot, skill] = arcana;
            // As ProjectileChargeAttackState.OnEnter.
            float sets = arcana is Player.UseFireBeam ? arcana.isUltimate ? BeginsToAct(arcana) : 0.1f // as UseFireBeam.OnEnter
                : arcana is Player.ProjectileChargeAttackState charged ? ChargeTime(charged) * (FasterEmpowered(charged) && charged.IsEmpowered ? 0.5f : 1f) : 0f;
            float was = ValueOf(kept, arcana), now = was;
            if (!_casts[slot, skill].CutThere(cut.Cast.Press, cut.Cast.Number, kept.Turns, (cut.Made & 1) != 0, sets, ref now)) return;
            Set(kept, arcana, now);
            ThrottledLog.Info("arcana-memory", $"[Sync] P{slot}'s {arcana.skillID} remembered {was:0.##}; the host's was hit out of a cast after {cut.Made} shots; now {now:0.##}");
        }

        private delegate bool Change(CastMemory casts, bool turns, ref float now);

        private static void TakeOut(int slot, int skill, Change change)
        {
            if (slot < 0 || slot >= NetManager.MaxSlots || skill < 0 || skill >= InputState.Skills || !Find(_of[slot, skill], out var kept)) return;
            var arcana = _of[slot, skill]!;
            float was = ValueOf(kept, arcana), now = was;
            if (!change(_casts[slot, skill], kept.Turns, ref now)) return;
            Set(kept, arcana, now);
            ThrottledLog.Info("arcana-memory", $"[Sync] P{slot}'s {arcana.skillID} remembered {was:0.##} from a cast that the host never made; now {now:0.##}");
        }

        // -- For whoever joins -----------------------------------------------------------------

        internal const byte Dragons = 255; // not a place in the list: DragonGrades

        internal static void Collect(Player wizard, List<RunMemory> into)
        {
            if (DragonGrades.TakenBy(wizard) is byte taken && taken != 0) into.Add(new RunMemory { Slot = (byte)wizard.playerID, Which = Dragons, Value = taken });
            for (int i = 0; i < All.Count; i++)
                if (StateOf(wizard, All[i]) is Player.SkillState arcana)
                    into.Add(new RunMemory { Slot = (byte)wizard.playerID, Which = (byte)i, Value = ValueOf(All[i], arcana) });
        }

        internal static void Restore(Player wizard, List<RunMemory> from)
        {
            foreach (var one in from.Where(each => each.Which == Dragons && each.Slot == wizard.playerID)) DragonGrades.Give(wizard, (byte)((int)one.Value & DragonNames.All));
            foreach (var one in from)
                if (one.Slot == wizard.playerID && one.Which < All.Count && StateOf(wizard, All[one.Which]) is Player.SkillState arcana)
                    Set(All[one.Which], arcana, one.Value);
        }

#if DEBUG
        /// <summary>For refused-sweep: what this arcana remembers now. Not Wind Slam, which counts its slams as they go out, nor what goes by hits or by the aim.</summary>
        internal static bool TryRemembered(Player.SkillState arcana, out float value)
        {
            bool found = Find(arcana, out var kept) && kept.Count == null && !kept.ByHits && !kept.Way;
            value = found ? ValueOf(kept, arcana) : 0f;
            return found;
        }
#endif

        private static Player.SkillState? StateOf(Player wizard, Kept kept)
        {
            if (kept.Way) return PlayerStateSync.ArcanaOf(wizard).Length > 0 && wizard.assignedSkills[0] is Player.SkillState basic && basic.isBasic ? basic : null;
            string id = (string)AccessTools.Field(kept.Arcana, "staticID").GetValue(null);
            return wizard.fsm != null && wizard.fsm.HasState(id) ? wizard.fsm.GetState(id) as Player.SkillState : null;
        }
    }
}
