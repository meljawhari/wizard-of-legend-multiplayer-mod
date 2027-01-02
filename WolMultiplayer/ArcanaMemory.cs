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
            internal Func<string> Id;
            internal Func<Player.SkillState, float> Get;
            internal Action<Player.SkillState, float> Put;
            internal bool Turns; // a bool that is turned round
            internal bool ByHits; // a cast sets it only when it hits: what a cut one of the host has done to it nobody knows here
            internal bool Way; // of the last strike, for every basic arcana
            internal bool Counts; // Wind Slam: how many more it has sent, and whether its signature is under way
        }

        // The place in this list goes over the wire (RunState).
        private static readonly List<Kept> All = new List<Kept>();
        private static readonly CastMemory[,] _casts = new CastMemory[NetManager.MaxSlots, InputState.Skills];
        private static readonly Player.SkillState?[,] _of = new Player.SkillState?[NetManager.MaxSlots, InputState.Skills];

        private static void Patch(Harmony h) // not before the game's types can be touched
        {
            Charged<Player.ShootBallLightningState>(() => Player.ShootBallLightningState.staticID);
            Charged<Player.ShootChargedArrowState>(() => Player.ShootChargedArrowState.staticID);
            Charged<Player.UseChaosBall>(() => Player.UseChaosBall.staticID);
            Charged<Player.UseExplodingBoulder>(() => Player.UseExplodingBoulder.staticID);
            Charged<Player.UseVacuumFlame>(() => Player.UseVacuumFlame.staticID);
            Charged<Player.UseWaterBall>(() => Player.UseWaterBall.staticID);
            Charged<Player.UseWindBall>(() => Player.UseWindBall.staticID);
            Keep<Player.SwordThrowState>(() => Player.SwordThrowState.staticID, one => one.positiveArc ? 1f : 0f, (one, to) => one.positiveArc = to != 0f, turns: true);
            Keep<Player.UseFireBombard>(() => Player.UseFireBombard.staticID, one => one.posArc ? 1f : 0f, (one, to) => one.posArc = to != 0f, turns: true);
            Keep<Player.UseWindSlam>(() => Player.UseWindSlam.staticID, one => SentSlams.Of(one.empCompleted, one.empCounter, one.ultInProgress),
                (one, to) => SentSlams.Read(to, out one.empCompleted, out one.empCounter, out one.ultInProgress), counts: true);
            Keep<Player.UseFireBeam>(() => Player.UseFireBeam.staticID, one => one.animStartTime, (one, to) => one.animStartTime = to);
            Keep<Player.UseFlamePunch>(() => Player.UseFlamePunch.staticID, one => one.jumpRange, (one, to) => one.jumpRange = to, byHits: true);
            Keep<Player.UseShockWhip>(() => Player.UseShockWhip.staticID, one => one.targetHit ? 1f : 0f, (one, to) => one.targetHit = to != 0f, byHits: true);
            Keep<Player.SkillState>(() => "", one => StrikeWay.Of(one.inputVector.x, one.inputVector.y), (one, to) =>
            {
                StrikeWay.Read(to, out float x, out float y);
                one.inputVector = new Vector2(x, y);
            }, way: true);
            for (int slot = 0; slot < _casts.GetLength(0); slot++)
                for (int skill = 0; skill < _casts.GetLength(1); skill++) _casts[slot, skill] = new CastMemory();
        }

        private static void Charged<T>(Func<string> id) where T : Player.ProjectileChargeAttackState => Keep<T>(id, one => one.calcChargeTime, (one, to) => one.calcChargeTime = to);

        private static void Keep<T>(Func<string> id, Func<T, float> get, Action<T, float> put, bool turns = false, bool byHits = false, bool counts = false, bool way = false)
            where T : Player.SkillState => All.Add(new Kept
            {
                Arcana = typeof(T), Id = id, Get = arcana => get((T)arcana), Put = (arcana, to) => put((T)arcana, to), Turns = turns, ByHits = byHits, Counts = counts, Way = way
            });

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
            if (kept.Arcana == null && arcana != null && arcana.isBasic) kept = All.Find(k => k.Way);
            return kept.Arcana != null;
        }

        /// <summary>AttackDice: this cast begins and has its number; its state has done nothing yet.</summary>
        internal static void Begins(Player.SkillState arcana, int slot, int skill)
        {
            if (NetManager.IsHost || !Find(arcana, out var kept)) return;
            if (!ReferenceEquals(_of[slot, skill], arcana)) _casts[slot, skill].Clear();
            _of[slot, skill] = arcana;
            var cast = AttackDice.LastCast(slot, skill);
            float now = kept.Get(arcana), first = _casts[slot, skill].Begins(cast.Press, cast.Number, now);
            if (first != now) kept.Put(arcana, first);
        }

        /// <summary>Guest: the host's wizard did not cast with this press. later: not after its stun either.</summary>
        internal static void Refused(int slot, int skill, ushort press, bool later) =>
            TakeOut(slot, skill, (CastMemory casts, bool turns, ref float now) => casts.NeverMade(press, later, turns, ref now));

        /// <summary>Guest: the host's wizard never began exactly this cast: a blow, a death or a fall came first. Said again, it changes nothing.</summary>
        internal static void NeverBegan(int slot, CastId cast) =>
            TakeOut(slot, cast.Skill, (CastMemory casts, bool turns, ref float now) => casts.NeverMadeThis(cast.Press, cast.Number, turns, ref now));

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
            float sets = arcana is Player.UseFireBeam ? arcana.isUltimate ? arcana.animExecTime : 0.1f // as UseFireBeam.OnEnter
                : arcana is Player.ProjectileChargeAttackState charged ? charged.chargeTime * (charged.lowerChargeTimeOnEmpower && charged.IsEmpowered ? 0.5f : 1f) : 0f;
            float was = kept.Get(arcana), now = was;
            if (!_casts[slot, skill].CutThere(cut.Cast.Press, cut.Cast.Number, kept.Turns, (cut.Made & 1) != 0, sets, ref now)) return;
            kept.Put(arcana, now);
            ThrottledLog.Info("arcana-memory", $"[Sync] P{slot}'s {arcana.skillID} remembered {was:0.##}; the host's was hit out of a cast after {cut.Made} shots; now {now:0.##}");
        }

        private delegate bool Change(CastMemory casts, bool turns, ref float now);

        private static void TakeOut(int slot, int skill, Change change)
        {
            if (slot < 0 || slot >= NetManager.MaxSlots || skill < 0 || skill >= InputState.Skills || !Find(_of[slot, skill], out var kept)) return;
            var arcana = _of[slot, skill]!;
            float was = kept.Get(arcana), now = was;
            if (!change(_casts[slot, skill], kept.Turns, ref now)) return;
            kept.Put(arcana, now);
            ThrottledLog.Info("arcana-memory", $"[Sync] P{slot}'s {arcana.skillID} remembered {was:0.##} from a cast that the host never made; now {now:0.##}");
        }

        // -- For whoever joins -----------------------------------------------------------------

        internal const byte Dragons = 255; // not a place in the list: DragonGrades

        internal static void Collect(Player wizard, List<RunMemory> into)
        {
            if (DragonGrades.TakenBy(wizard) is byte taken && taken != 0) into.Add(new RunMemory { Slot = (byte)wizard.playerID, Which = Dragons, Value = taken });
            for (int i = 0; i < All.Count; i++)
                if (StateOf(wizard, All[i]) is Player.SkillState arcana)
                    into.Add(new RunMemory { Slot = (byte)wizard.playerID, Which = (byte)i, Value = All[i].Get(arcana) });
        }

        internal static void Restore(Player wizard, List<RunMemory> from)
        {
            foreach (var one in from.Where(each => each.Which == Dragons && each.Slot == wizard.playerID)) DragonGrades.Give(wizard, (byte)((int)one.Value & DragonNames.All));
            foreach (var one in from)
                if (one.Slot == wizard.playerID && one.Which < All.Count && StateOf(wizard, All[one.Which]) is Player.SkillState arcana)
                    All[one.Which].Put(arcana, one.Value);
        }

#if DEBUG
        /// <summary>For refused-sweep: what this arcana remembers now. Not Wind Slam, which counts its slams as they go out, nor what goes by hits or by the aim.</summary>
        internal static bool TryRemembered(Player.SkillState arcana, out float value)
        {
            bool found = Find(arcana, out var kept) && !kept.Counts && !kept.ByHits && !kept.Way;
            value = found ? kept.Get(arcana) : 0f;
            return found;
        }
#endif

        private static Player.SkillState? StateOf(Player wizard, Kept kept)
        {
            if (kept.Way) return PlayerStateSync.ArcanaOf(wizard).Length > 0 && wizard.assignedSkills[0] is Player.SkillState basic && basic.isBasic ? basic : null;
            string id = kept.Id();
            return wizard.fsm != null && wizard.fsm.HasState(id) ? wizard.fsm.GetState(id) as Player.SkillState : null;
        }
    }
}
