using System.IO;
using Rewired;
using UnityEngine;

namespace WolMultiplayer.Network
{
    // Host → client, 60 times a second: authoritative position/facing/HP for both players.
    // The client's player objects are puppets — local simulation runs but these values
    // overwrite it each LateUpdate.
    [ModFeature]
    public static class PlayerStateSync
    {
        // The local player predicts from its own input. When the prediction was wrong by more
        // than this (units) it is put right at once, less is walked off (OwnActionPrediction).
        // Fairness config: own-wizard prediction budget (see README Fairness section).
        internal static float LocalSnapThreshold => Plugin.InputSnapThresholdCfg?.Value ?? 1.5f;
        private static OwnFall _ownFall = new OwnFall();
        private static OwnFall[] _copyFalls = NewCopyFalls();
        private static readonly DiedFirst[] _diedFirst = new DiedFirst[NetManager.MaxSlots];
#if DEBUG
        internal static int CastsFirst; // news that waited; for the tests
#endif
        private static readonly CastFirst[] _castFirst = { new CastFirst(), new CastFirst(), new CastFirst(), new CastFirst() };

        private static OwnFall[] NewCopyFalls()
        {
            var falls = new OwnFall[NetManager.MaxSlots];
            for (int i = 0; i < falls.Length; i++) falls[i] = new OwnFall(0f);
            return falls;
        }
        private static readonly OwnShield _ownShield = new OwnShield();
        private static readonly MoreHealthSoon[] _moreSoon = new MoreHealthSoon[NetManager.MaxSlots], _moreShieldSoon = new MoreHealthSoon[NetManager.MaxSlots];

        private const float SendIntervalSec = 1f / 60f;
        // held: something drags, carries or holds the wizard (GrabSync). free: it stands or walks (CopiedCast).
        private static float _nextSendAt; // unscaled time
        private static readonly MemoryStream _buffer = new MemoryStream();
        private static readonly BinaryWriter _writer = new BinaryWriter(_buffer);
        private static readonly WireReader _reader = new WireReader();
        private static byte[] _packet = new byte[0]; // the transports copy it before Send returns

        public static void HostSend()
        {
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            var players = GameController.playerScripts;
            for (int i = 0; i < _stuns.Length; i++)
            {
                if (!_met[i]) continue;
                _met[i] = false;
                // The own keys are read in the frame in which they are pressed, before they get their number.
                bool numberedNow = i == NetManager.OwnSlot;
                _stuns[i].Record(numberedNow ? NetManager.LastInputSeq : _metInput[i], _metStunned[i]);
                var wizard = WizardOf(i);
                if (wizard == null) continue;
                CountCharges(wizard);
                _shots[i].Note(_counts, numberedNow ? NetManager.LastInputSeq : _aimInput[i]);
            }
            float now = Time.unscaledTime;
            if (now < _nextSendAt) return;
            // Advance from the schedule, not from now, or 100 fps would send at 50 Hz.
            _nextSendAt = Mathf.Max(_nextSendAt, now - SendIntervalSec) + SendIntervalSec;
            if (players == null) return;
            // On a slow line a guest, already at its start position, was put back to where the host created it.
            if (WolMultiplayer.VersusRound.Placing) return;

            var w = _writer;
            _buffer.SetLength(0);
            w.Write(_number = Numbers.After(_number));
            byte count = 0;
            w.Write(count); // placeholder

            for (int i = 0; i < players.Length; i++)
            {
                var p = players[i];
                if (p == null) continue;
                var pos = p.transform.position;
                var speed = p.rigidbody2D != null ? p.rigidbody2D.velocity : Vector2.zero;
                var row = new PlayerRow
                {
                    Slot = (byte)i, X = pos.x, Y = pos.y, Heading = Heading.Of(speed.x, speed.y),
                    Hp = p.health != null ? p.health.CurrentHealthValue : 0,
                    Shield = p.health != null ? p.health.CurrentShieldValue : 0,
                    // Exact match: the dead FSM state is registered as "Dead" for
                    // players too. Contains("Dead") false-positived on other states.
                    Dead = p.fsm != null && p.fsm.currentStateName == "Dead",
                    Free = IsFree(p),
                    Falling = p.fsm != null && p.fsm.currentStateName == "Fall",
                    Pulled = p.fsm != null && p.fsm.currentStateName == "TeleToLoc",
                    Held = WolMultiplayer.GrabSync.IsHeld(i), Shoved = WolMultiplayer.BodyShoves.IsShoved(i),
                    Casting = CastingSlot(p), Moves = WizardMoves.CountOf(i),
                    Faces = (byte)p.facingDirection,
                    // Inputs can arrive meanwhile: with the number read first, the vector is never older than it.
                    Applied = AppliedInput(i),
                    Charge = p.OverdriveProgress, Charged = WolMultiplayer.OwnActionPrediction.HasSignature(p), Uses = WolMultiplayer.OwnActionPrediction.UsesOf(i),
                    Met = _stuns[i].Newest, MetStunned = _stuns[i].Stunned, MetByButton = _stuns[i].ByButton, Shot = _shots[i].Input,
                    FallCut = WolMultiplayer.LateShots.CutByFall(i),
                };
                // Walk-anim relay: the FSM transitions Idle<->Run purely from
                // inputDevice.GetMoveVector(). Without streaming the vector,
                // remote puppets on clients sit in Idle while their bodies are
                // drag-corrected (slide/jitter, owner report 2026-08-26).
                var mv = p.inputDevice != null ? p.inputDevice.GetMoveVector() : Vector2.zero;
                row.MoveX = mv.x;
                row.MoveY = mv.y;
                CountCharges(p);
                PlayerStateWire.Write(w, row, _counts);
                count++;
            }
            if (count == 0) return;

            w.Flush();
            if (_packet.Length != _buffer.Length) _packet = new byte[_buffer.Length];
            System.Buffer.BlockCopy(_buffer.GetBuffer(), 0, _packet, 0, _packet.Length);
            _packet[PlayerStateWire.CountOffset] = count;
            NetManager.SendMsg(MsgType.PlayerState, _packet);
        }

        private static ushort _number; // host: of the last message, see StreamOrder
        internal static ushort LastSent => _number;

        // Guest: the host has emptied its arena. What it sent up to this message shows the old wizards, and
        // would kill the new ones here.
        private static readonly StreamOrder _applied = new StreamOrder();
        internal static void IgnoreUpTo(ushort number) => _applied.IsNewer(System.BitConverter.GetBytes(number));

        private static ushort AppliedInput(int slot) => slot == NetManager.OwnSlot ? NetManager.LastInputSeq
            : slot < NetManager.MaxSlots ? NetManager.RemoteInputs[slot].Seq : (ushort)0;

        private static readonly byte[] _counts = SkillCharges.NewCounts();
        private static void CountCharges(Player wizard)
        {
            for (int s = 0; s < SkillCharges.Slots; s++) _counts[s] = ChargesOf(ArcanaAt(wizard, s));
        }

        private static LastShot[] _shots = NewShots();

        private static LastShot[] NewShots()
        {
            var all = new LastShot[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new LastShot();
            return all;
        }

        private static SkillCharges[] _charges = NewCharges();

        private static SkillCharges[] NewCharges()
        {
            var all = new SkillCharges[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new SkillCharges();
            return all;
        }

        private static readonly Player.SkillState[] NoArcana = new Player.SkillState[0];

        /// <summary>None as long as its Start has not run: the game gives a wizard its arcana there, a frame after it is made. News can come in between.</summary>
        internal static Player.SkillState[] ArcanaOf(Player wizard) => wizard.assignedSkills ?? NoArcana;

        internal static Player.SkillState? ArcanaAt(Player wizard, int skillSlot)
        {
            var arcana = wizard.assignedSkills;
            return arcana != null && skillSlot < arcana.Length ? arcana[skillSlot] : null;
        }

        // The button of the arcana that this slot's wizard is casting here, or -1.
        internal static int CastingSlot(int slot)
        {
            var wizard = WizardOf(slot);
            return wizard == null ? -1 : CastingSlot(wizard);
        }

        internal static bool Slides(int slot)
        {
            var wizard = WizardOf(slot);
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.SlideState;
        }

        internal static int CastingSlot(Player wizard) =>
            wizard.fsm != null && wizard.fsm.currentState is Player.SkillState cast ? SlotOf(wizard, cast) : -1;

        /// <summary>
        /// The button with which this wizard began the cast that it is in, or -1: also when another arcana has taken that place since. From a cast's cancel point on the game takes
        /// every button that is still down, so the new arcana goes off with the old press.
        /// </summary>
        internal static int ButtonOfCast(int slot)
        {
            int button = CastingSlot(slot);
            return button >= 0 || !(WizardOf(slot) is Player wizard) || !(wizard.fsm?.currentState is Player.SkillState cast) || cast.skillSlot >= SkillCharges.Slots ? button : cast.skillSlot;
        }

        internal static int SlotOf(Player wizard, Player.SkillState cast)
        {
            for (int i = 0; i < SkillCharges.Slots; i++)
                if (ReferenceEquals(ArcanaAt(wizard, i), cast)) return i;
            return -1;
        }

        private static byte ChargesOf(Player.SkillState? arcana) => arcana != null && arcana.isChargeSkill
            ? SkillCharges.Count(arcana.cooldownRef.chargeCount, arcana.cooldownRef.MaxChargeCount) : SkillCharges.Full;

        // The arcana of the game that set their charges themselves as they begin, and only as the signature: arrows take 20, the ice boomerang
        // takes none and throws all at once. Given the host's count from before the cast, guests showed 2 boomerangs where the host had 0.
        private static bool FillsItself(Player.SkillState arcana) =>
            arcana.isUltimate && (arcana is Player.ShootArrowState || arcana is Player.UseIceBoomerang);

        // hostCasts: the slot of the arcana that the host's wizard is casting, or -1.
        private static void TakeCharges(Player wizard, SkillCharges host, bool own, ushort met, int hostCasts)
        {
            if (wizard.fsm == null || !wizard.gameObject.activeSelf) return;
            var cast = wizard.fsm.currentState as Player.SkillState;
            // The own wizard is a round trip ahead of what the host says.
            float ahead = own ? Mathf.Max(NetManager.LastRttMs, 0) / 1000f : 0f;
            for (int i = 0; i < SkillCharges.Slots; i++)
            {
                var arcana = ArcanaAt(wizard, i);
                if (arcana == null || !arcana.isChargeSkill) continue;
                var cooldown = arcana.cooldownRef;
                bool casting = cast != null && cast.cooldownRef == cooldown;
                bool firesAll = arcana is Player.ProjectileChainAttackState;
                host.NoteMost(i, cooldown.MaxChargeCount, casting);
                int AtStart(byte count) => host.AtStart(i, count, cooldown.MaxChargeCount);
                int onHost = host[i] == SkillCharges.Full ? cooldown.MaxChargeCount : host[i];
                if (own)
                {
                    if (firesAll && host.OwnCastCount(i, casting && cast is Player.ProjectileChainAttackState, cooldown.chargeCount, AtStart(host.AtOwnCastStart(i)), AttackDice.BegunAt(i), met, hostCasts == i, Time.unscaledTime,
                                                      FillsItself(arcana), casting ? WolMultiplayer.VolleyShots.OwnBeganWith : 0) is int now)
                    {
                        if (now != cooldown.chargeCount) Refill((Player.ProjectileChainAttackState)cast!, now, host.SinceShot(i, Time.unscaledTime));
                        continue;
                    }
                    casting = host.OwnCastOpen(i, casting, NetManager.LastInputSeq, met);
                    if (host.SetsClock(i, cooldown.chargeCount, onHost, casting))
                    {
                        RegainWithHost(wizard, arcana, onHost, ahead, host.TakenOffNext(i, cooldown.chargeCount, onHost, ahead, Time.time));
                        continue;
                    }
                }
                else if (host.CastBegins(i, casting) && firesAll)
                {
                    // Its timers start when the cast is over.
#if DEBUG
                    int had = cooldown.chargeCount;
#endif
                    cooldown.chargeCount = host.AtCopysStart(i, cooldown.chargeCount, cooldown.MaxChargeCount, FillsItself(arcana), Time.unscaledTime);
#if DEBUG
                    // A volley that fired more than the host's shows in these: whether it was counted anew, with what, and before it began to fire.
                    Diagnostics.SyncRecorder.Feel("volleyRecount", wizard.playerID, $"{arcana.skillID}:{had}>{cooldown.chargeCount},host={host[i]},atStart={host.AtCastStart(i, Time.unscaledTime)}");
#endif
                    continue;
                }
                // A friend's clock drifts as the own one does. Its charge came back 0.09 s late, the copy cast so much later, and by then
                // the friend aimed elsewhere: its fire flew to the right, on the host up (playthrough-hard 2026-12-28_06-41-42, 210.8 s).
                else if (host.SetsClock(i, cooldown.chargeCount, onHost, casting))
                {
                    RegainWithHost(wizard, arcana, onHost, 0f, host.TakenOffNext(i, cooldown.chargeCount, onHost, 0f, Time.time));
                    continue;
                }
                bool toCome = !own && onHost < cooldown.chargeCount && !NetManager.PressLeftOut(wizard.playerID, i) && CastHands.NextHasBegun(wizard.playerID, i, out _);
                if (!host.MustTake(i, ChargesOf(arcana), casting, Time.unscaledTime, ahead, toCome)) continue;
                ThrottledLog.Info("charges", $"[Sync] P{wizard.playerID} {arcana.skillID}: {cooldown.chargeCount} charges here, on the host {(host[i] == SkillCharges.Full ? "all" : host[i].ToString())}");
                if (host[i] == SkillCharges.Full)
                {
                    cooldown.Reset();
                    continue;
                }
                cooldown.chargeCount = host[i];
                if (own) host.Given(i, host[i]);
                CountMissing(wizard, arcana);
            }
        }

        /// <summary>
        /// Guest: the own wizard has just begun a cast that the host's began a round trip ago. The host may have fired
        /// some of it by now, so the count is that from the start of its cast.
        /// </summary>
        internal static void CountLateCast(Player own, int skillSlot)
        {
            if (!(ArcanaAt(own, skillSlot) is Player.ProjectileChainAttackState volley) || !volley.isChargeSkill) return;
            var host = _charges[NetManager.OwnSlot];
            int count = host.AtCopysStart(skillSlot, volley.cooldownRef.chargeCount, volley.cooldownRef.MaxChargeCount, FillsItself(volley), Time.unscaledTime);
            if (count > 0) volley.cooldownRef.chargeCount = count;
            host.CountedAtStart(skillSlot);
        }

        // Guest: how many charges this arcana has left on the host.
        internal static int HostCharges(Player wizard, int skill) =>
            _charges[wizard.playerID].AtStart(skill, _charges[wizard.playerID][skill], wizard.assignedSkills[skill].cooldownRef.MaxChargeCount,
                                              FillsItself(wizard.assignedSkills[skill]));

        private static ShotAims[] _shotAims = NewShotAims();

        private static ShotAims[] NewShotAims()
        {
            var all = new ShotAims[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new ShotAims();
            return all;
        }

        internal static ShotAims AimsOf(int slot) => _shotAims[slot];

        // Guest: where the host's wizard aimed at the shot that this copy fires next.
        internal static bool ShotAim(int slot, out Vector2 aim)
        {
            aim = Vector2.zero;
            if (NetManager.IsHost || slot == NetManager.OwnSlot) return false;
            var wizard = WizardOf(slot);
            if (wizard == null || wizard.fsm == null || !(wizard.fsm.currentState is Player.ProjectileChainAttackState volley)
                || !volley.updateInput || !volley.attackStarted || volley.firstAnim || !volley.isChargeSkill) return false;
            int skill = CastingSlot(wizard);
            return skill >= 0 && _shotAims[slot].Of(skill, ChargesOf(volley), Time.time, out aim);
        }

        // How many shots follow is settled when the first one goes off. After the last one the cast only waits for
        // the end of its pose; if the host's has another shot, it fires again. (These two have an end of their own.)
        private static void Refill(Player.ProjectileChainAttackState volley, int count, float sinceShot)
        {
            bool over = volley.attackStarted && volley.cooldownRef.chargeCount <= 0;
            if (over && (volley is Player.UseBaseBeam || volley is Player.UseIceBoomerang)) return;
            volley.cooldownRef.chargeCount = count;
            if (!volley.attackStarted) return;
            float next = Mathf.Max(over ? volley.shotDelay - sinceShot : ChaosStopwatch.GetRemainingTime(volley.shotStopwatchID), 0f);
            if (over)
            {
                volley.skillExecuted = false;
                ThrottledLog.Info("own-late-shot", $"[Sync] {volley.skillID}: the host's cast has {count} more; fired here too.");
            }
            ChaosStopwatch.Stop(volley.shotStopwatchID);
            if (count > 0) volley.shotStopwatchID = ChaosStopwatch.Begin(next, true, volley.shotDelay, count, 0);
        }

        // Every cast pauses the clock for the next charge, on each screen for a slightly different time. After a
        // few casts the own one ran a sixth of a second behind the host's (measured), and a cast in between had
        // a charge less here, or was refused. So each new charge of the host sets it.
        // shorter: what relics have taken off this new clock already, here and on the host.
        private static void RegainWithHost(Player wizard, Player.SkillState arcana, int count, float ahead, float shorter)
        {
            var cooldown = arcana.cooldownRef;
            if (count >= cooldown.MaxChargeCount)
            {
                cooldown.Reset();
                return;
            }
            if (cooldown.MaxTime > ahead) CountFrom(wizard, arcana, count, Mathf.Max(cooldown.MaxTime - ahead - shorter, 0.01f));
        }

        /// <summary>Guest: this arcana has no charge left on the host, and gets the next one in so many seconds.</summary>
        internal static void NextChargeIn(Player wizard, Player.SkillState arcana, float sec) => CountFrom(wizard, arcana, 0, sec);

        private static void CountFrom(Player wizard, Player.SkillState arcana, int count, float sec)
        {
            var cooldown = arcana.cooldownRef;
            cooldown.chargeCount = count;
            ChaosStopwatch.Stop(cooldown.remainingTimeStopwatchID);
            cooldown.remainingTimeStopwatchID = ChaosStopwatch.Begin(sec, false, 0f, 0, 0);
            cooldown.IsCharging = true;
            CountMissing(wizard, arcana);
        }

        // Counts the missing charges from here on; the time that has passed for the next one stays. The game
        // also begins the pause after a cast, which there was not.
        internal static void CountMissing(Player wizard, Player.SkillState arcana)
        {
            var cooldown = arcana.cooldownRef;
            int pause = cooldown.delayStopwatchID;
            wizard.StartCoroutine(wizard.cooldownManager.StartChargeCounter(arcana.skillID));
            if (cooldown.delayStopwatchID == pause) return;
            ChaosStopwatch.Stop(cooldown.delayStopwatchID);
            cooldown.delayStopwatchID = pause;
        }

        // The game's Cooldown.ReduceRemainingTime and ReduceTimePercentage are so short that the runtime may build them into their callers; this one is not.
        private static void ClockShortened(int entryID, float timeReduction)
        {
            if (NetManager.IsHost || !NetManager.IsConnected || LostTimeSync.IsMoving || GameController.playerScripts == null) return;
            foreach (var wizard in GameController.playerScripts)
            {
                if (wizard == null || wizard.assignedSkills == null || wizard.playerID < 0 || wizard.playerID >= _charges.Length) continue;
                for (int i = 0; i < SkillCharges.Slots; i++)
                    if (ArcanaAt(wizard, i) is { isChargeSkill: true } arcana && arcana.cooldownRef.remainingTimeStopwatchID == entryID)
                        _charges[wizard.playerID].Shortened(i, timeReduction, ChaosStopwatch.GetRemainingTime(entryID), Time.time);
            }
        }

        private static void Patch(HarmonyLib.Harmony h)
        {
            h.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(ChaosStopwatch), nameof(ChaosStopwatch.ReduceTimeRemaining)),
                prefix: new HarmonyLib.HarmonyMethod(typeof(PlayerStateSync), nameof(ClockShortened)));
            h.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player), nameof(Player.Update)),
                prefix: new HarmonyLib.HarmonyMethod(typeof(PlayerStateSync), nameof(MeetInput)));
            h.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Entity.HurtState), nameof(Entity.HurtState.ExitTransition)),
                prefix: new HarmonyLib.HarmonyMethod(typeof(PlayerStateSync), nameof(StunEnds)));
            h.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player.PlayerFrozenState), nameof(Player.PlayerFrozenState.Update)),
                prefix: new HarmonyLib.HarmonyMethod(typeof(PlayerStateSync), nameof(IceEnds)));
        }

        // Guest: the game asks again in every frame until the stun has ended.
        private static bool StunEnds(Entity.HurtState __instance) => !(__instance is Player.PlayerHurtState hurt) || MayEnd(hurt.parent.playerID);

        // The same for ice. A blow that froze the host's wizard anew just as the ice was over came 85 ms after a friend's copy had left it: it stood free
        // for a moment, with the sound of breaking ice. The host's own ice had lasted longer, for its game had stood still for 143 and 74 ms
        // (ground-aims 2026-12-28_10-12-43, 109.4 s).
        private static bool IceEnds(Player.PlayerFrozenState __instance, int ___freezeStopwatchID) =>
            !ChaosStopwatch.Check(___freezeStopwatchID) || MayEnd(__instance.parent.playerID);

        private static bool MayEnd(int slot)
        {
            if (NetManager.IsHost || !NetManager.IsConnected) return true;
            if (slot == NetManager.OwnSlot || slot < 0 || slot >= NetManager.MaxSlots || !_stuns[slot].StaysLonger(HostFree[slot], Time.unscaledTime)) return true;
#if DEBUG
            StunsLonger[slot]++;
#endif
            return false;
        }
#if DEBUG
        internal static readonly int[] StunsLonger = new int[NetManager.MaxSlots]; // frames
#endif

        // Host: what the wizard is about to meet its buttons with. Afterwards its stun may be over, and a
        // press in that very frame was lost all the same.
        private static readonly bool[] _met = new bool[NetManager.MaxSlots], _metStunned = new bool[NetManager.MaxSlots], _wasStunned = new bool[NetManager.MaxSlots];
        // A press waits for its turn, the aim does not.
        private static readonly ushort[] _metInput = new ushort[NetManager.MaxSlots], _aimInput = new ushort[NetManager.MaxSlots];

        private static void MeetInput(Player __instance)
        {
            int slot = __instance.playerID;
            if (!NetManager.IsConnected || !NetManager.IsHost || slot < 0 || slot >= NetManager.MaxSlots) return;
            _met[slot] = true;
            bool stunned = __instance.fsm != null && StunnedInput.TakesNoPress(__instance.fsm.currentStateName, __instance.fsm.queuedState) && !SignatureEndsStun(__instance);
            if (stunned && !_wasStunned[slot] && slot != NetManager.OwnSlot) WolMultiplayer.HeldCasts.StunBegins(__instance, _stuns[slot]);
            else if (stunned && slot != NetManager.OwnSlot) WolMultiplayer.HeldCasts.StunGoesOn(__instance, _stuns[slot]);
            _wasStunned[slot] = stunned;
            if (slot != NetManager.OwnSlot) WolMultiplayer.RefusedPresses.Look(__instance, _stuns[slot], stunned);
            _metStunned[slot] = stunned || (slot != NetManager.OwnSlot && NetManager.PressIgnored(slot));
            if (_metStunned[slot] && slot != NetManager.OwnSlot) NetManager.PressMetStun(slot);
            _metInput[slot] = slot == NetManager.OwnSlot ? NetManager.LastInputSeq : NetManager.MetInput(slot);
            _aimInput[slot] = AppliedInput(slot);
        }

        // Host: the newest input this wizard has met by now. A press that is counted here but still waits for the
        // wizard's next frame meets it stunned, and is told apart by that.
        internal static ushort InputMetBy(int slot) =>
            slot != NetManager.OwnSlot ? NetManager.MetInput(slot)
            : _met[slot] ? NetManager.NextInputSeq : NetManager.LastInputSeq; // the own keys of this frame get their number after it

        /// <summary>Host: the newest input that this wizard has met in its own turn. One that came since the last turn does its work after a blow of now.</summary>
        internal static ushort InputSeenBy(int slot) => slot == NetManager.OwnSlot || _met[slot] ? InputMetBy(slot) : _metInput[slot];

        /// <summary>Host: this wizard was stunned just now, before its turn of this frame, and in that turn the game begins its signature out of the stun.</summary>
        internal static bool SignatureFollows(Player wizard) => !_met[wizard.playerID] && SignatureEndsStun(wizard);

        private static StunnedInput[] _stuns = NewStuns();

        private static StunnedInput[] NewStuns()
        {
            var all = new StunnedInput[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new StunnedInput();
            return all;
        }

        // The two states in which the game ignores presses, for as long as a hit says.
        internal static bool IsStunned(Player? wizard) =>
            wizard != null && wizard.fsm != null && (wizard.fsm.currentStateName == "Hurt" || wizard.fsm.currentStateName == "Frozen");

        internal static bool IsStunned(int slot) => IsStunned(WizardOf(slot));

        internal static bool Parries(int slot) => WizardOf(slot) is Player wizard && wizard != null && wizard.fsm != null && wizard.fsm.currentStateName == "PlayerParry";

        /// <summary>This wizard has the relic that gives health for a full meter, and no signature.</summary>
        internal static bool HealsInstead(int slot) => WizardOf(slot) is Player wizard && wizard != null && wizard.overdriveForceInstead.CurrentValue;

        // Host: in this frame the game begins the signature out of the stun (StunnedInput.SignatureEndsIt).
        private static bool SignatureEndsStun(Player wizard)
        {
            var signature = wizard.GetSignatureSkill();
            return signature != null && wizard.inputDevice != null && WolMultiplayer.OwnActionPrediction.MayBeginSignature(wizard) && SignatureEndsStun(wizard, wizard.inputDevice.GetButton("Skill" + signature.skillSlot));
        }

        private static bool SignatureEndsStun(Player wizard, bool buttonDown) =>
            StunnedInput.SignatureEndsIt(wizard.fsm.currentStateName, wizard.fsm.queuedState, WolMultiplayer.OwnActionPrediction.HasSignature(wizard), buttonDown,
                wizard.airborneStat.CurrentValue, wizard.health.CurrentHealthValue, wizard.overdriveForceInstead.CurrentValue);

        /// <summary>A press of this button waits for no stun to end, for it ends the stun itself.</summary>
        internal static bool EndsItsStun(int slot, int skill) => skill >= 0 && WizardOf(slot) is Player wizard && wizard != null && IsStunned(wizard)
            && ArcanaAt(wizard, skill) is Player.SkillState arcana && ReferenceEquals(arcana, wizard.GetSignatureSkill()) && SignatureEndsStun(wizard, true);

        /// <summary>
        /// Guest: this copy of another player's wizard is free sooner than the host's, whose stun is not over. After a long frame that can be
        /// 0.06 s. With the stick held it took a step on the spot meanwhile (spells-versus-lightning-guest 2026-12-27_23-35-45, 43.4 s).
        /// One that still walks has not heard of the blow yet; it goes on.
        /// </summary>
        internal static bool IsFreeTooSoon(int slot) => !NetManager.IsHost && slot != NetManager.OwnSlot && _stuns[slot].HostIsStunned(HostFree[slot])
            && WizardOf(slot) is Player wizard && wizard != null && wizard.fsm != null && wizard.fsm.currentStateName == "Idle";

        /// <summary>Guest: by the last news. The blow itself can still be on its way.</summary>
        internal static bool IsStunnedOnHost(int slot) => !NetManager.IsHost && _stuns[slot].HostIsStunned(HostFree[slot]);

        /// <summary>On its way back after a fall: the game ignores its presses.</summary>
        internal static bool IsFlyingBack(int slot) => WizardOf(slot) is Player wizard && wizard != null && wizard.fsm != null && wizard.fsm.currentStateName == "TeleToLoc";

        internal static bool IsFallen(int slot) => WizardOf(slot) is Player wizard && wizard != null && wizard.IsDead;

        private static Player? WizardOf(int slot)
        {
            var players = GameController.playerScripts;
            return players != null && slot < players.Length ? players[slot] : null;
        }

        internal static bool IsFree(Player wizard) =>
            wizard.fsm != null && (wizard.fsm.currentStateName == "Idle" || wizard.fsm.currentStateName == "Run");

        /// <summary>
        /// The game lets this wizard begin the arcana now: it is free, or in the last part of another cast, which can be cut short by an arcana whose button is down
        /// (SkillState.ExitToSkillOrRunOrIdle). A press that is given to a wizard once more comes then. Waiting until it stood was too long: a fireball goes on for
        /// 0.3 s after that moment, and by then the press was too old. The host's wizard cast six times out of six and the own one never (tap-edge
        /// 2026-12-29_04-06-09, free); a friend's copy missed the same cast (OrdersTests.ALateTap).
        /// </summary>
        internal static bool CanBegin(Player wizard, Player.SkillState? arcana) =>
            IsFree(wizard) || wizard.fsm != null && wizard.fsm.currentState is Player.SkillState cast && !ReferenceEquals(cast, arcana)
                && Chaos.AnimatorExtensions.AnimationExtension.GetAnimTime(wizard.anim) >= cast.cancelThreshold;

        /// <summary>See <see cref="CastFirst.StillComes"/>.</summary>
        internal static bool StillComes(Player wizard, int skill) =>
            CastFirst.StillComes(IsFree(wizard) || wizard.fsm != null && wizard.fsm.currentStateName == "PlayerSlide", IsStunned(wizard), CastingSlot(wizard), skill);

        /// <summary>What is left of this arcana's cooldown (s), 0 = none. Not for a signature, which has a meter.</summary>
        internal static float ColdRest(Player wizard, int skill, bool alsoAsSignature = false)
        {
            var arcana = wizard.assignedSkills[skill];
            if (arcana == null || arcana.cooldownRef == null || arcana.isUltimate && !alsoAsSignature || arcana.cooldownRef.Ready) return 0f;
            var cooldown = arcana.cooldownRef;
            // The clock of the charges goes on to the next one at once, and the game counts the charge that is over only after the wizards had
            // their turn. For that one frame it said 4 s: a press in it was refused for good, here or on the host (playthrough 2026-12-27_20-52-37,
            // 60.6, 64.7 and 226.8 s: the host's wizard swung an axe that its player never saw).
            int clock = cooldown.remainingTimeStopwatchID;
            bool isBack = cooldown.isChargeSkill && (cooldown.chargeCount > 0 || ChaosStopwatch.GetRemainingCharges(clock) > 0);
            float rest = isBack ? 0f : ChaosStopwatch.GetRemainingTime(clock);
            // Over, but the game has not noticed yet: that takes until the next frame.
            return Mathf.Max(0.001f, rest, cooldown.OnChargeDelay ? cooldown.RemainingDelayTime : 0f);
        }

        /// <summary>The cooldown (ms) that a press of this button would meet now. 0: none, or the wizard is busy, and then other rules hold.</summary>
        internal static int ColdRestMs(int slot, int skill)
        {
            var wizard = WizardOf(slot);
            return wizard != null && IsFree(wizard) ? Mathf.CeilToInt(ColdRest(wizard, skill) * 1000f) : 0;
        }

        // Guest: what this press does to another player's wizard.
        internal static StunnedInput.Fate FateOf(int slot, ushort seq, ushort blow, int signature) =>
            _stuns[slot].Of(seq, IsStunned(WizardOf(slot)), WolMultiplayer.WizardHitSync.IsToCome(slot, blow), signature >= 0 && _hostCasting[slot] == signature);

        internal static StunnedInput StunsOf(int slot) => _stuns[slot];

        // Guest: the host's wizard is free again. A stun here can last longer: in slow motion the few hundredths of a second that this screen is behind
        // are half a second (relics-duel-8 2026-12-28_00-03-53, 47.6 s).
        internal static void EndStun(int slot)
        {
            var wizard = WizardOf(slot);
            if (!IsStunned(wizard)) return;
            if (StunnedInput.IsWayOut(wizard!.fsm.queuedState, wizard.fsm.defaultStateName)) wizard.fsm.QueueChangeState(string.Empty, false);
            wizard.fsm.ChangeState(wizard.fsm.defaultStateName);
            ThrottledLog.Info("stun-end", $"[Input] P{slot} is free on the host, so its stun ends here too.");
        }

        private static CopiedCast[] _casts = NewCasts();
        private static NeverCast[] _neverCast = NewNeverCast();

        private static NeverCast[] NewNeverCast()
        {
            var all = new NeverCast[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new NeverCast();
            return all;
        }

        private static CopiedCast[] NewCasts()
        {
            var all = new CopiedCast[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new CopiedCast();
            return all;
        }

        // Guest: another player's wizard was hit on the host in the middle of this cast. The copy may have been hit before
        // it met the press. It has to wait for the cooldown all the same, or it casts the next time alone.
        internal static void PayForCast(Player wizard, int skill)
        {
            var arcana = ArcanaAt(wizard, skill);
            if (arcana == null || arcana.cooldownRef == null || arcana.isUltimate || arcana.isChargeSkill || arcana.disableStartCooldown) return;
            float rest = ColdRest(wizard, skill);
            if (rest > PressQueue.ColdMs / 1000f) return; // it cast too
            if (rest > 0f) arcana.cooldownRef.Reset(); // the last moment of the one before
            WolMultiplayer.OwnActionPrediction.Pay(arcana);
        }

        /// <summary>
        /// Guest: this press did nothing on its player's own screen, and the copy here is free and would cast with it: it is behind or ahead, or its cooldown has
        /// just ended. Or the host's wizard has met it and casts nothing. While it is in another cast it can still begin this one, with the button down, as
        /// that one can be cut short (OrdersTests). The copy leaves it out too; should the host's wizard cast after all, so does
        /// the copy (CastWithHost). Not for the basic arcana, where a press also asks for the next blow of a series.
        /// </summary>
        internal static bool DoesNothing(int slot, int skill, ushort press) =>
            skill > 0 && slot != NetManager.OwnSlot
            && (_stuns[slot].LeftItOut(press, _hostCasting[slot] >= 0) || WizardOf(slot) is Player wizard && wizard != null && IsFree(wizard));

        /// <summary>Guest: that press, which DoesNothing left out here, may still be cast by CastWithHost.</summary>
        internal static bool MayComeAfterAll(int slot, int skill, ushort press) =>
            slot != NetManager.OwnSlot && _stuns[slot].MayComeAfterAll(press, _hostCasting[slot] == skill);

        private static readonly int[] _hostCasting = new int[NetManager.MaxSlots]; // the button of the arcana that it casts by the last news, or -1

        // Guest: a copy cast with a press that the host's wizard met in a stun, so nobody waits for that cooldown on the host. The player
        // gets it back on their own screen (OwnPresses). A copy that kept it refused their next cast, which was then shown 0.05 s late, or never.
        private static void GiveBackWithHost(Player wizard, int casting, ushort met)
        {
            int slot = wizard.playerID;
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                int made = WolMultiplayer.AttackDice.CastsSincePress(slot, skill);
                bool hostCasts = casting == skill && !NetManager.LaterPressWaits(slot, skill, met); // else with that one
                ushort press = NetManager.LastPress(slot, skill);
                var arcana = ArcanaAt(wizard, skill);
                bool refused = _stuns[slot].Refuses(press, skill);
                // Heard also before the copy has begun, and of a press that it left out: it begins with the host's word (CastWithHost). With a blow a moment later the host
                // was in no cast any more, and the copy's cooldown was given back (OrdersTests.TheSignatureAndAnotherAtOnceInAStun).
                if (_casts[slot].CastAfterAll(skill, press, refused, hostCasts) || made < 1 || NetManager.PressLeftOut(slot, skill)) continue;
                bool casts = arcana != null && ReferenceEquals(wizard.fsm.currentState, arcana);
                if (CopiedCast.CutsShort(refused, slot == NetManager.OwnSlot, hostCasts, casts))
                {
                    WolMultiplayer.UnthrownBalls.EndsHere(wizard);
                    WolMultiplayer.WizardHitSync.StunAfterAll(wizard, skill, press);
                    if (ReferenceEquals(wizard.fsm.currentState, arcana)) wizard.fsm.ChangeState(wizard.fsm.defaultStateName);
                    casts = false;
                }
                bool busy = hostCasts || casts;
                if (!_casts[slot].WasRefused(skill, press, refused, busy)) continue;
                WolMultiplayer.OwnActionPrediction.GiveBack(wizard, arcana);
                if (slot == NetManager.OwnSlot) WolMultiplayer.OwnActionPrediction.MovedAlone(arcana, press);
                WolMultiplayer.LateShots.TakeRefused(wizard, skill, press);
            }
        }

        // Guest, own wizard and copies: the casts that a refused press made after its first one go once the host's wizard had its chance.
        private static void EndLaterCasts(Player wizard, int casting, bool hostFree, ushort met)
        {
            int slot = wizard.playerID;
            ushort inputHere = slot == NetManager.OwnSlot ? NetManager.LastInputSeq : NetManager.MetInput(slot);
            for (int skill = 1; skill < InputState.Skills; skill++)
            {
                ushort press = NetManager.LastPress(slot, skill);
                var arcana = ArcanaAt(wizard, skill);
                bool refused = press != 0 && _stuns[slot].Refuses(press, skill);
                if (refused) WolMultiplayer.SignatureSlowMo.Refused(slot, skill, press);
                ushort none = _neverCast[slot].Look(skill, press, WolMultiplayer.AttackDice.AllCastsSincePress(slot, skill),
                    refused, casting == skill, hostFree, met,
                    arcana != null && ReferenceEquals(wizard.fsm.currentState, arcana), inputHere);
                if (none != 0) WolMultiplayer.LateShots.TakeRefused(wizard, skill, none, true);
            }
        }

        private static void EndCastWithHost(Player wizard, bool free, ushort met, bool gapless, bool wasBusy)
        {
            int slot = wizard.playerID;
            var cast = wizard.fsm != null ? wizard.fsm.currentState as Player.SkillState : null;
            int skill = CastingSlot(wizard);
            _casts[slot].HostCasts(_hostCasting[slot], met);
            _casts[slot].HostIs(free, _hostCasting[slot]);
            _casts[slot].CopyCasts(skill, Time.unscaledTime);
            ushort press = skill >= 0 && WolMultiplayer.AttackDice.CastsSincePress(slot, skill) > 0 ? NetManager.LastPress(slot, skill) : (ushort)0;
            bool idle = press != 0 && NetManager.IsIdlePress(slot, skill);
            int hosts = _hostCasting[slot];
            if (_casts[slot].Refused(free && !wasBusy, met, press, gapless, Time.unscaledTime, skill, idle)
                || _casts[slot].TookAnother(skill, press, idle, met, hosts, hosts >= 0 && WolMultiplayer.AttackDice.CastsSincePress(slot, hosts) > 0, Time.unscaledTime))
            {
                WolMultiplayer.UnthrownBalls.EndsHere(wizard);
                wizard.fsm!.ChangeState(wizard.fsm.defaultStateName);
                if (!cast!.isChargeSkill && cast.cooldownRef != null) WolMultiplayer.CastCosts.GiveBack(cast, slot, skill);
                WolMultiplayer.LateShots.TakeUnready(wizard, skill);
                ThrottledLog.Info("cast-refused", $"[Sync] P{slot}'s {cast.skillID} met a cooldown on the host and not here, so it ends here too.");
                return;
            }
            // Both ask with every news.
            bool missed = _casts[slot].MissedTheBlow(_stuns[slot].HostIsStunned(free), met, skill < 0 ? new CastId { Skill = -1 }
                : new CastId { Skill = skill, Press = NetManager.LastPress(slot, skill), Number = (byte)WolMultiplayer.AttackDice.CastsSincePress(slot, skill) });
            if (!_casts[slot].IsOver(free, cast, Time.unscaledTime) && !missed) return;
            if (!missed && _casts[slot].RanOut(skill)) WolMultiplayer.LateStrikes.StrikeBeforeTheEnd(wizard, skill);
            WolMultiplayer.UnthrownBalls.EndsHere(wizard);
            wizard.fsm!.ChangeState(wizard.fsm.defaultStateName);
            ThrottledLog.Info("cast-end", $"[Sync] P{wizard.playerID}'s {cast!.skillID} {(missed ? "was ended by a blow" : "ended long ago")} on the host, so it ends here too.");
        }

        // An arcana that repeats while its button is held and takes a charge for each cast, such as Water Bounce and Circle Strike.
        private static bool TakesChargeEachCast(Player.SkillState cast) =>
            (cast is Player.ProjectileAttackState || cast is Player.UseThunderAnchor || cast is Player.CircleStrikeState) && !cast.isBasic
            && !cast.isUltimate && cast.isChargeSkill && cast.allowSelfTransition && cast.allowRepeating
            && cast.startCooldownOnEnter && !cast.disableStartCooldown && cast.cooldownRef != null;

        /// <summary>
        /// The button of another player's wizard counts as up for now: it casts such an arcana, and nothing has been heard from its player
        /// for a moment, or its release is here and has not had its turn. The next cast would take a charge, and once it has fired it cannot be undone
        /// (<see cref="EndExtraCast"/>). Casts that its player did make are owed (NetManager.OwesCast). The first cast of a press is no repeat and never waits.
        /// </summary>
        internal static bool RepeatWaits(int slot, string button)
        {
            var wizard = WizardOf(slot);
            if (wizard == null || wizard.fsm == null || !(wizard.fsm.currentState is Player.SkillState cast)) return false;
            int skill = SlotOf(wizard, cast);
            return skill >= 0 && skill < InputState.Skills && WolMultiplayer.InputCapture.GameplayActions[skill] == button
                && TakesChargeEachCast(cast) && WolMultiplayer.AttackDice.CastsSincePress(slot, skill) > 0 && NetManager.MayBeUp(slot, button);
        }

        /// <summary>
        /// The button of another player's wizard was up here a moment too late, and it began one swing more than on its
        /// player's own screen. It ends before it strikes: it would only be seen here, or on the host hit somebody.
        /// </summary>
        internal static void EndExtraCast(int slot)
        {
            var wizard = WizardOf(slot);
            if (wizard == null || !(wizard.fsm.currentState is Player.SkillState cast)) return;
            // All basic arcana are swings. Others that repeat while held take a charge for each cast (Water Bounce).
            var swing = cast as Player.MeleeAttackState;
            bool basic = swing != null && swing.isBasic;
            // The kinds that act in ExecuteSkill, so that skillExecuted tells whether anything is out yet, and Circle Strike.
            bool circle = cast is Player.CircleStrikeState;
            bool charge = TakesChargeEachCast(cast);
            bool done = PressQueue.HasActed(circle, circle && CircleVortex.Running(slot), basic ? swing!.attackExecuted : cast.skillExecuted);
            var extra = PressQueue.Undoable(basic, charge, done);
            if (extra == PressQueue.Extra.Keep) return;
            int step = basic ? swing!.comboCounter : 0;
            Diagnostics.SyncRecorder.ExtraCastEnds(slot, cast.skillID);
            wizard.fsm.ChangeState(wizard.fsm.defaultStateName);
            if (extra == PressQueue.Extra.Swing)
            {
                // Back to the numbers of the swing before, as on its player's screen.
                if (swing!.updateSkillLevel) swing.SetSkillLevel(step > 1 ? step - 1 : swing.maxComboCount);
            }
            else
            {
                if (circle) CircleVortex.End(slot);
                var rest = cast.cooldownRef!;
                rest.chargeCount = Mathf.Min(rest.chargeCount + 1, rest.MaxChargeCount);
                // With a charge left the game has begun its pause after a cast (Aqua Prison, Current Burst, Thunder Anchor with a
                // third charge). No cast begins during a pause, so before this one there was none.
                ChaosStopwatch.Stop(rest.delayStopwatchID);
                rest.delayStopwatchID = -1;
                CountMissing(wizard, cast);
            }
            ThrottledLog.Info("cast-extra", $"[Sync] P{slot} let go before another {cast.skillID}, which had begun here; it ends.");
        }

        private static CopiedCast[] _falls = NewCasts();

        // Guest: a slow frame carried a dash over a pit here, and the host's wizard still stands. It would stay in the fall
        // for two seconds and show none of the casts in it. The own wizard is a round trip ahead of the news.
        private static void EndFallWithHost(Player wizard, bool hostActs, bool own)
        {
            var fall = wizard.fsm != null && wizard.fsm.currentStateName == "Fall" ? wizard.fsm.currentState : null;
            float ahead = own ? Mathf.Max(NetManager.LastRttMs, 0) / 1000f : 0f;
            if (!_falls[wizard.playerID].IsWrong(hostActs, fall, Time.unscaledTime, ahead)) return;
            Place(wizard, LastStreamPos[wizard.playerID]);
            wizard.fsm!.ChangeState(wizard.fsm.defaultStateName);
            (own ? _ownFall : _copyFalls[wizard.playerID]).Undone();
            Plugin.Log.LogInfo($"[Sync] P{wizard.playerID} fell only here; it stands again, as on the host.");
        }

        /// <summary>See <see cref="CopiedCast.StandsBy"/>. Not for a press that this wizard is not to cast with.</summary>
        internal static bool StandsByToCast(Player wizard, int casting, ushort met)
        {
            int slot = wizard.playerID;
            return casting >= 0 && !NetManager.PressLeftOut(slot, casting) && _casts[slot].StandsBy(casting, met, NetManager.MetBeside(slot, casting, met), NetManager.LastPress(slot, casting),
                WolMultiplayer.AttackDice.CastsSincePress(slot, casting), CanBegin(wizard, ArcanaAt(wizard, casting)), Time.unscaledTime);
        }

        // The copy casts after all, with the same press.
        private static void CastWithHost(Player wizard, int casting, ushort met)
        {
            int slot = wizard.playerID;
            if (SignWithHost(wizard, casting, met)) return;
            bool free = casting < 0 ? IsFree(wizard) : CanBegin(wizard, ArcanaAt(wizard, casting));
            ushort press = casting < 0 ? (ushort)0 : NetManager.LastPress(slot, casting);
            int here = casting < 0 ? 0 : WolMultiplayer.AttackDice.CastsSincePress(slot, casting);
            bool held = _casts[slot].MissedHeld(casting, casting >= 0 && WolMultiplayer.HoldTells.IsHeldThere(wizard, slot, casting), free, here, Time.unscaledTime);
            if (!_casts[slot].Missed(casting, met, NetManager.MetBeside(slot, casting, met), press, here, free, Time.unscaledTime, casting >= 0 && NetManager.PressLeftOut(slot, casting)) && !held) return;
            var arcana = ArcanaAt(wizard, casting);
            if (arcana == null || arcana.cooldownRef == null) return;
            CastWithPress(wizard, arcana, casting);
            if (held) Plugin.Log.LogInfo($"[Sync] P{slot} holds {arcana.skillID} since before this screen saw it; it is cast here too.");
            else ThrottledLog.Info("cast-missed", $"[Sync] P{slot} casts {arcana.skillID} on the host and met a cooldown here; it is cast here too.");
        }

        private static readonly ToldSignature[] _told = { new ToldSignature(), new ToldSignature(), new ToldSignature(), new ToldSignature() }; // per slot

        // A signature that was told in a dash. True: the copy begins it now.
        private static bool SignWithHost(Player wizard, int casting, ushort met)
        {
            int slot = wizard.playerID;
            if (casting >= 0 && NetManager.SignedThere(slot, casting, met)) _told[slot].HostCasts(casting, NetManager.LastPress(slot, casting), Time.unscaledTime);
            int skill = _told[slot].Skill;
            if (skill < 0 || !_told[slot].Comes(NetManager.LastPress(slot, skill), WolMultiplayer.AttackDice.CastsSincePress(slot, skill),
                !wizard.airborneStat.CurrentValue && !StunnedInput.TakesNoPress(wizard.fsm.currentStateName, wizard.fsm.queuedState), Time.unscaledTime)) return false;
            var arcana = ArcanaAt(wizard, skill);
            if (arcana == null || arcana.cooldownRef == null) return false;
            CastWithPress(wizard, arcana, skill);
            ThrottledLog.Info("sign-with-host", $"[Sync] P{slot}'s {arcana.skillID}, pressed in a dash, has begun on the host; it begins here too.");
            return true;
        }

        private static readonly CastId[] _owed = new CastId[NetManager.MaxSlots]; // the last one that the copy began for the news of its end

        /// <summary>
        /// Guest: the host's wizard was ended in this cast, and its copy here has met the press and not cast (CastFirst.IsOwed). It casts now, and the news of the end waits for that.
        /// </summary>
        internal static bool BeginsOwed(Player wizard, CastId cut)
        {
            int slot = wizard.playerID;
            if (slot == NetManager.OwnSlot || !cut.IsKnown || !CastFirst.IsOwed(cut, NetManager.LastPress(slot, cut.Skill), WolMultiplayer.AttackDice.CastsSincePress(slot, cut.Skill))) return false;
            var arcana = ArcanaAt(wizard, cut.Skill);
            if (arcana == null || arcana.cooldownRef == null || !CanBegin(wizard, arcana)) return false;
            if (_owed[slot].Equals(cut)) return true; // it sees the press as it is updated, later in this frame
            _owed[slot] = cut;
            CastWithPress(wizard, arcana, cut.Skill);
            ThrottledLog.Info("cast-before-end", $"[Sync] P{slot} was stopped in {arcana.skillID} on the host, which it had not begun here; it begins here first.");
            return true;
        }

        private static void CastWithPress(Player wizard, Player.SkillState arcana, int casting)
        {
            int slot = wizard.playerID;
            if (NetManager.RepeatPress(slot, casting)) WolMultiplayer.OwnActionPrediction.UseWithPress(slot); // it needs the meter, and not the end of that cooldown
            else if (!arcana.cooldownRef.Ready)
            {
                arcana.cooldownRef.Reset();
                byte count = _charges[slot].AtCastStart(casting, Time.unscaledTime);
                if (arcana.isChargeSkill && count != SkillCharges.Full) arcana.cooldownRef.chargeCount = Mathf.Max((int)count, 1);
            }
        }

        // Per-player retry throttle — a shared timestamp would delay the second
        // missing puppet by up to a full interval behind the first.
        // F2: sized to ALL network slots — the old length-2 array silently
        // early-returned ids >= 2, so clients could NEVER spawn slot-2/3
        // puppets from the host stream.
        private static readonly float[] _lastSpawnAttempt = BuildRetryWindow();

        // F2 wave-R3: one-shot INITIAL alignment for own-slot players. A
        // host-side placement teleport right after spawn (TeleportToPartner,
        // typically ~1u) never crosses LocalSnapThreshold, so without this the
        // client's own wizard would sit at the spawn origin indefinitely while
        // the host's copy stands elsewhere (observed run 2026-08-25_16-03-00).
        // This is spawn INITIALIZATION, not per-frame correction — the
        // predict-locally / snap-only-on-gross-divergence law is untouched
        // afterwards.
        private static readonly bool[] _ownAligned = new bool[NetManager.MaxSlots];

        // The host may have sent its first position before the arena put everybody in place. Such a jump
        // right after the start is followed at once too.
        private const float PlacingSec = 0.5f, PlacedJump = 2f;
        private static float _ownAlignedAt;
        private static Vector2 _ownHostPos;

        private static float[] BuildRetryWindow()
        {
            var arr = new float[NetManager.MaxSlots];
            for (int i = 0; i < arr.Length; i++) arr[i] = -10f;
            return arr;
        }

        // Guest: where the host last had each wizard. Enemies aim there (EnemyTarget), and scenarios compare with it.
        internal static readonly Vector2[] LastStreamPos = new Vector2[NetManager.MaxSlots];
        internal static readonly bool[] HasStreamPos = new bool[NetManager.MaxSlots];
        internal static readonly bool[] HostFree = new bool[NetManager.MaxSlots]; // stands or walks, by the last news
        internal static bool OwnFallIsAsked => _ownFall.IsAsked;
        internal static readonly bool[] HostFalls = new bool[NetManager.MaxSlots]; // into a pit, by the last news
        internal static readonly byte[] LastHeading = new byte[NetManager.MaxSlots]; // see AimAhead

        // Guest: what is remembered of the wizard in this slot says nothing about the next one there.
        private static void ForgetWizard(int id)
        {
            OwnActionPrediction.ForgetSlot(id);
            WolMultiplayer.WizardHitSync.ForgetSlot(id);
            WolMultiplayer.UnthrownBalls.ForgetSlot(id);
            WolMultiplayer.GhostEmotes.ForgetSlot(id);
            WolMultiplayer.WizardFacing.ForgetSlot(id);
        }

        private static void TrySpawnPuppet(int id, Vector2 at)
        {
            if (LoadingScreen.loading) return;
            // F4-S2: never materialize puppets outside a game floor. A rejoined
            // peer receives PlayerState frames while still at the title menu
            // (the host streams continuously once a slot is granted) — observed
            // live in 18-45-27 client2 L108/L110 spawning puppets INTO the menu.
            string sceneName = ActiveScene.Name;
            if (sceneName == "TitleScreen" || sceneName == "InitialLoad") return;
            if (id < 0 || id >= _lastSpawnAttempt.Length) return;
#if DEBUG
            AutoTest.CoverageProbe.Hit("F2.puppet.attempt");
            if (id >= 2) AutoTest.CoverageProbe.Hit("F2.puppet.slot2plus");
#endif
            if (Time.unscaledTime - _lastSpawnAttempt[id] < 1f) return; // throttle retries
            _lastSpawnAttempt[id] = Time.unscaledTime;
            _ownAligned[id] = false; // fresh spawn -> first stream sample aligns (see field doc)
            if (id == NetManager.OwnSlot)
            {
                OwnActionPrediction.Forget();
                _ownShield.Clear(); // what the last wizard had is no change here: the host's counts at once
            }
            ForgetWizard(id);
                try
                {
                    var rewired = ReInput.players.GetPlayer(0); // backing only — queries are intercepted
                    if (rewired == null) return;
                    var dev = new ChaosInputDevice(rewired);
                    // ROUTING: injector keys off device.playerID == this slot.
                    dev.playerID = id;
                    // Without a primary controller, inputScheme defaults to Gamepad and
                    // every UI prompt renders controller glyphs. Only the own wizard
                    // follows what this player really uses.
                    if (ReInput.controllers.Keyboard != null)
                        dev.SetPrimaryController(ReInput.controllers.Keyboard);
                    if (id == NetManager.OwnSlot) InputInjector.FollowLastUsed(dev);
                    var player = Player.Spawn(dev);
                    player.AssignPlayerID(id);
                Player.UpdateActivePlayers();
                if (id == 0) GameController.p1Joined = true;
                else GameController.p2Joined = true;

                // Disable any active select panel for this slot so a local Confirm
                // press cannot spawn a duplicate.
                foreach (var ui in Object.FindObjectsOfType<PlayerCharacterSelectUI>())
                    if (ui.playerID == id && ui.activated)
                        ui.Disable(false);

                // Someone arrives while we stand in the hub: the host's game shows this, so show it here.
                // Right after a load nobody arrives, the wizards are simply there; only in the tutorial's
                // wake-up room do they always come this way.
                // In the arena every wizard of a new round comes with an effect: the first at the spot where the game creates it, the others beside it, where the host
                // sets them down before each goes to its place (P2JoinPatch.PlaceNearPartner).
                // Everywhere else a wizard that comes later than the others has joined. The second one comes through
                // a portal where the game has its panel for joining, as on the host.
                bool arena = sceneName == "PvPArena";
                bool joinRoom = sceneName == "PlayerRoom" || sceneName == "Tutorial" || sceneName == "PvP"
                                || arena;
                bool joins = _arrivals.Joins(id, Time.unscaledTime) && !joinRoom && !arena;
                if ((joinRoom && Time.timeSinceLevelLoad > 2f) || joins || sceneName == "PlayerRoomTutorial")
                {
                    Vector2 created = player.transform.position;
                    Vector2 effectAt = arena ? created + new Vector2(Arrivals.BesideX(id), Arrivals.BesideY(id)) : at;
#if DEBUG
                    if (arena) AutoTest.CoverageProbe.Hit("F2.puppet.blink" + id);
#endif
                    if (id == 1 && !arena && (!joins || CharacterSelectUI.P2CharacterSelectUI != null) && Arrivals.ThroughPortal(created.x, created.y, at.x, at.y)) Player.SpawnAllyPortal(effectAt, 1f, true);
                    else PoolManager.GetPoolItem<AnimEffect>("TeleportEffect").Play(effectAt, string.Empty);
                }

                Place(player, at);
                Plugin.Log.LogInfo($"[Sync] Puppet player {id} spawned from host stream");
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[Sync] Puppet spawn {id} failed: {e.Message}");
            }
        }

        private static readonly Arrivals _arrivals = new Arrivals(NetManager.MaxSlots);

        private static void OnSceneLoaded(string scene)
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == scene) _arrivals.SceneBegins();
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            foreach (var one in _casts) one.ForgetIf(GoneThings.IsGone);
            foreach (var one in _falls) one.ForgetIf(GoneThings.IsGone);
        }

        // What is there, for a line of the log.
        internal static string Near(Vector2 at, float within)
        {
            var near = new System.Collections.Generic.List<string>();
            foreach (var other in Physics2D.OverlapCircleAll(at, within))
                near.Add(other.transform.root.name + "/" + other.name + " " + LayerMask.LayerToName(other.gameObject.layer));
            return string.Join(", ", near.ToArray());
        }

        // The log names what was near.
        internal static void ReportThrown(Player wizard, Vector2 to, Vector2 was)
        {
            const float Far = 2f;
            float off = Vector2.Distance(to, was);
            if (off <= Far) return;
            ThrottledLog.Info("thrown", $"[Sync] P{wizard.playerID} was thrown {off:F1} units here, not on the host: {wizard.fsm?.currentStateName}, "
                + $"velocity {wizard.rigidbody2D.velocity}, from {was}, near: {Near(was, Far)}");
        }

        internal static void Place(Player player, Vector2 at)
        {
            var body = player.rigidbody2D;
            if (body != null) { body.position = at; body.velocity = Vector2.zero; }
            player.transform.position = new Vector3(at.x, at.y, player.transform.position.z);
            WolMultiplayer.WizardCopies.WasPlaced(player, at);
        }

        // Guest: a wizard the host no longer sends is gone (its player left for good). Not while a level
        // loads, and not while the host's own wizard is missing too: the arena reset between versus
        // rounds removes all of them for a moment.
        private const float AbsentSec = 0.7f;
        private static readonly float[] _absentSince = new float[NetManager.MaxSlots]; // unscaled time, 0 = present

        private static void OnSessionEnd()
        {
            _applied.Clear();
            System.Array.Clear(_absentSince, 0, _absentSince.Length);
            System.Array.Clear(HasStreamPos, 0, HasStreamPos.Length);
            System.Array.Clear(HostFalls, 0, HostFalls.Length);
            System.Array.Clear(_wasStunned, 0, _wasStunned.Length);
            System.Array.Clear(HostFree, 0, HostFree.Length);
            _stuns = NewStuns();
            System.Array.Clear(_met, 0, _met.Length);
            System.Array.Clear(_metStunned, 0, _metStunned.Length);
            // InputSeenBy reads this before a wizard's first turn too: a blow then named an input of the last session.
            System.Array.Clear(_metInput, 0, _metInput.Length);
            System.Array.Clear(_aimInput, 0, _aimInput.Length);
            _charges = NewCharges();
            _shotAims = NewShotAims();
            _shots = NewShots();
            _casts = NewCasts();
            _neverCast = NewNeverCast();
            foreach (var told in _told) told.Clear();
            _falls = NewCasts();
            _ownFall = new OwnFall(); // a session that ends during a fall would have the next one take its first fall for the same
            _copyFalls = NewCopyFalls();
            System.Array.Clear(_diedFirst, 0, _diedFirst.Length);
            foreach (var first in _castFirst) first.Clear();
            System.Array.Clear(_owed, 0, _owed.Length);
#if DEBUG
            CastsFirst = 0;
#endif
            System.Array.Clear(_hostCasting, 0, _hostCasting.Length);
            System.Array.Clear(_wasBusy, 0, _wasBusy.Length);
            System.Array.Clear(_aliveSince, 0, _aliveSince.Length);
            System.Array.Clear(_moreSoon, 0, _moreSoon.Length);
            System.Array.Clear(_moreShieldSoon, 0, _moreShieldSoon.Length);
            System.Array.Clear(_ownAligned, 0, _ownAligned.Length);
            _ownShield.Clear();
            for (int id = 0; id < NetManager.MaxSlots; id++) WolMultiplayer.WizardFacing.ForgetSlot(id);
        }

        // In the arena everybody comes back with the host's reset, which can arrive a moment after
        // this stream has shown the new wizards alive. The old one is not to rise for that moment.
        private const float ArenaResetSec = 0.3f;
        private static readonly float[] _aliveSince = new float[NetManager.MaxSlots]; // unscaled time, 0 = as here

        private static bool RevivalDue(int slot)
        {
            float wait = Globals.IsPvPScene ? ArenaResetSec : 0f;
#if DEBUG
            wait = Mathf.Max(wait, RevivalLateSec);
#endif
            if (wait == 0f) return true;
            if (_aliveSince[slot] == 0f) _aliveSince[slot] = Time.unscaledTime;
            return Time.unscaledTime - _aliveSince[slot] >= wait;
        }

#if DEBUG
        /// <summary>For spectate-*: the word that a wizard is up again comes this much later, as after a lost packet.</summary>
        internal static float RevivalLateSec;
#endif

        private static void RemoveAbsent(Player[] players, int present)
        {
            bool stable = !LoadingScreen.loading && !WolMultiplayer.VersusRound.Over && (present & 1) != 0;
            for (int id = 0; id < _absentSince.Length && id < players.Length; id++)
            {
                if (!stable || (present & (1 << id)) != 0 || players[id] == null || id == NetManager.OwnSlot)
                    _absentSince[id] = 0f;
                else if (_absentSince[id] == 0f) _absentSince[id] = Time.unscaledTime;
                else if (Time.unscaledTime - _absentSince[id] >= AbsentSec)
                {
                    _absentSince[id] = 0f;
                    NetManager.RemoteInputs[id] = new InputState();
                    WolMultiplayer.Departures.RemoveWizard(id);
                    ForgetWizard(id);
                }
            }
        }

        // True: none is lacking between them.
        private static bool LooksThrough(System.Collections.Generic.List<byte[]>? passed)
        {
            System.Array.Clear(_wasBusy, 0, _wasBusy.Length);
            bool gapless = true;
            if (passed == null) return true;
            foreach (var data in passed)
            {
                if (!_applied.IsNewer(data)) continue;
                gapless &= _applied.IsNext;
                var r = _reader.Over(data);
                int count = PlayerStateWire.ReadCount(r, NetManager.MaxSlots);
                for (int i = 0; i < count; i++)
                {
                    var row = PlayerStateWire.Read(r, _counts);
                    if (!row.IsUsable(NetManager.MaxSlots)) continue;
                    if (!row.Free) _wasBusy[row.Slot] = true;
                    _casts[row.Slot].HostCasts(row.Casting, row.Met);
                }
            }
            return gapless;
        }

        // Guest: the newest own input (InputState.Seq) the host had when it sent its last state.
        internal static ushort AppliedInputSeq { get; private set; }

        private static readonly bool[] _wasBusy = new bool[NetManager.MaxSlots]; // in one of the news that no picture showed

        // passed: news that came since the last picture and that this one took the place of. They are looked through for what must not be missed: that the host's wizard was busy.
        public static void ClientApply(byte[] data, System.Collections.Generic.List<byte[]>? passed = null)
        {
            var players = GameController.playerScripts;
            ushort before = _applied.Newest;
            if (players == null) return;
            bool gapless = LooksThrough(passed);
            if (!_applied.IsNewer(data)) return;
            int news = (ushort)(_applied.Newest - before);
            gapless &= _applied.IsNext;

            var r = _reader.Over(data);
            {
                int count = PlayerStateWire.ReadCount(r, NetManager.MaxSlots);
                int present = 0; // bit n = slot n
                for (int i = 0; i < count; i++)
                {
                    var row = PlayerStateWire.Read(r, _counts);
                    byte id = row.Slot;
                    float x = row.X, y = row.Y;
                    int hp = row.Hp, casting = row.Casting;
                    bool dead = row.Dead;
                    ushort applied = row.Applied, met = row.Met, shot = row.Shot;
                    if (id == NetManager.OwnSlot)
                    {
                        AppliedInputSeq = applied;
                        OwnActionPrediction.HostHas(applied, news);
                    }
                    if (!row.IsUsable(NetManager.MaxSlots)) continue;
                    present |= 1 << id;
                    _stuns[id].Hear(met, row.MetStunned, row.MetByButton);
                    _charges[id].Hear(_counts, Time.unscaledTime, gapless);
                    _shotAims[id].Hear(_counts, shot, Time.time);

                    // 0: a wizard without input (its player left). For all others the vector comes with
                    // the input itself. From here it could come before the press of the same moment: a
                    // wizard that stops to cast would begin to slide, and a slide ignores a short press.
                    if (applied == 0) NetManager.RemoteInputs[id].MoveVector = new Vector2(row.MoveX, row.MoveY);

                    LastStreamPos[id] = new Vector2(x, y);
                    LastHeading[id] = row.Heading;
                    HasStreamPos[id] = true;
                    HostFalls[id] = row.Falling;
                    HostFree[id] = row.Free;
                    _hostCasting[id] = casting;
                    WizardMoves.HearLying(id, dead, row.Moves);
                    if (id >= players.Length) continue;
                    var p = players[id];
                    if (p == null)
                    {
                        // The host has a player we don't — spawn the puppet directly.
                        // This replaces char-select mirroring entirely: the client's
                        // select panels are never activated (no local mode selection),
                        // and PvP ResetStage destroys players between rounds, so
                        // puppets must materialize from the stream every time.
                        TrySpawnPuppet(id, new Vector2(x, y));
                        continue; // state applies next frame
                    }

                    // The host's wizard already stands at its new place. The body here stays where it
                    // fell until it rises, and then stands there at once.
                    if (!dead && p.fsm != null && p.fsm.currentStateName == "Dead" && !RevivalDue(id))
                    {
                        _ownAligned[id] = false;
                        continue;
                    }

                    // Its cast was ended in its first frame there, and here it is about to begin: this news is said again.
                    if ((dead || row.Falling || row.Pulled) && id != NetManager.OwnSlot && p.fsm != null && p.fsm.currentStateName != "Dead"
                        && _castFirst[id].Holds(row.FallCut.Cast, StillComes(p, row.FallCut.Cast.Skill)
                            && (NetManager.CastWaits(id, row.FallCut.Cast.Skill, row.FallCut.Cast.Press) || BeginsOwed(p, row.FallCut.Cast)), Time.unscaledTime,
                            NetManager.StepOf(id, row.FallCut.Cast.Skill, row.FallCut.Cast.Press)))
                    {
#if DEBUG
                        CastsFirst++;
#endif
                        continue;
                    }

                    // Position correction is per ROLE. Players are Rigidbody2D-driven,
                    // so we correct the BODY (transform writes are ignored by physics
                    // interpolation — that caused the earlier permanent drift).
                    //   - REMOTE player (P1 on the client): walks by its relayed input, and only what is
                    //     really off is taken back (WizardCopies). Until 2026-12-28 it was put on the
                    //     host's place with every message: it stepped back while it walked.
                    //   - LOCAL player (P2 on the client): controlled by the local human.
                    //     The host's position is this input echoed a round trip later;
                    //     writing it every frame yanked the wizard back (vibration, found
                    //     2026-08-03). OwnActionPrediction compares it with where the
                    //     wizard was at that input.
                    var rb = p.rigidbody2D;
                    var hostPos = new Vector2(x, y);
                    // The locally-controlled player is THIS instance's own slot; all
                    // others are remote puppets.
                    bool isLocal = id == NetManager.OwnSlot;
                    EndFallWithHost(p, !dead && !row.Held && (row.Free || casting >= 0), isLocal);
                    bool diedFirst = _diedFirst[id].Hear(row.Falling && !dead, hp);
                    if ((row.Falling || row.Pulled) && !dead)
                    {
                        WolMultiplayer.LateShots.EndByFall(p, row.FallCut, row.Falling ? "fall" : WolMultiplayer.LateShots.Pull, diedFirst);
                        WolMultiplayer.LateShots.TakeUnbegun(p, row.FallCut, row.Falling ? "fallen" : "been pulled away");
                    }
                    if (_stuns[id].EndsWithHost(row.Free)) EndStun(id);
                    if (p.fsm != null) WolMultiplayer.WizardHitSync.HostCasts(p, casting); // before a cast is refused
                    if (!dead && p.fsm != null) EndLaterCasts(p, casting, row.Free, met);
                    if (isLocal && !dead) SessionLoadout.OwnDeath.Alive();
                    if (!isLocal)
                    {
                        WolMultiplayer.WizardCopies.Hear(p, row);
                        // After a fall the game flies it to a place that this screen chose for itself.
                        if (p.fsm != null && p.fsm.currentStateName == "TeleToLoc") p.reqTeleLocation = hostPos;
                        EndCastWithHost(p, row.Free, met, gapless, _wasBusy[id]);
                        GiveBackWithHost(p, casting, met); // before the next cast needs it
                        CastWithHost(p, casting, met);
                        string shown = p.fsm != null ? p.fsm.currentStateName : "";
                        if ((_copyFalls[id].Due(row.Falling && !dead, shown == "Fall", shown == "TeleToLoc", Time.unscaledTime)
                             || _copyFalls[id].WasLost(row.Falling && !dead, shown == "Fall", shown == "TeleToLoc", Time.unscaledTime)) && shown != "Dead")
                            OwnActionPrediction.LetFall(p);
                    }
                    else
                    {
                        if (!dead && _casts[id].EndsWithoutABlow(OwnActionPrediction.RefusedCast(p), row.Free && !_wasBusy[id], gapless, Time.unscaledTime)) OwnActionPrediction.EndRefused(p);
                        if (!_ownAligned[id]) _ownAlignedAt = Time.unscaledTime;
                        bool placed = !_ownAligned[id] || (Time.unscaledTime - _ownAlignedAt < PlacingSec
                                                           && Vector2.Distance(hostPos, _ownHostPos) > PlacedJump);
                        if (WizardMoves.Hear(row.Moves))
                        {
                            placed = true;
                            BossRoomGathering.HostMoved(id, hostPos);
                        }
                        bool held = row.Held || row.Shoved;
                        if (dead) OwnActionPrediction.Lie(p, hostPos);
                        else if (held || (!placed && WizardHitSync.Reacting(p))) OwnActionPrediction.Follow(p, hostPos, held);
                        else if (casting >= 0 && !placed && OwnActionPrediction.IsInFlight(p, applied)) { }
                        else if (!OwnActionPrediction.HostsPlaceIsOld(p, row.Free || casting >= 0) || placed)
                            OwnActionPrediction.Correct(p, hostPos, applied, placed, LocalSnapThreshold, row.Free, OwnActionPrediction.BothWalkInCast(p, casting));
                        if (placed && !dead && !row.Pulled) OwnActionPrediction.LandHere(p, row.Falling);
                        _ownAligned[id] = true;
                        _ownHostPos = hostPos;
                        string state = p.fsm != null ? p.fsm.currentStateName : "";
                        if ((_ownFall.Due(row.Falling && !dead, state == "Fall", state == "TeleToLoc", Time.unscaledTime, row.Falling && OwnActionPrediction.StandsFirmly(p))
                             || _ownFall.WasLost(row.Falling && !dead, state == "Fall", state == "TeleToLoc", Time.unscaledTime)) && state != "Dead")
                            OwnActionPrediction.Fall(p, hostPos);
                    }
                    OwnActionPrediction.ApplyCharge(p, id, row, applied);
                    if (isLocal) OwnActionPrediction.HostCasts(met, casting);
                    TakeCharges(p, _charges[id], isLocal, met, casting);
                    // Which way it looks comes from the input; the host's is for one that stands (see there why).
                    if (!dead) WolMultiplayer.WizardFacing.Follow(p, (FacingDirection)row.Faces, isLocal, applied);
                    if (p.health != null && p.health.CurrentHealthValue != hp && !_moreSoon[id].Waits(hp, (int)p.health.healthStat.ModifiedValue, Time.unscaledTime))
                        p.health.CurrentHealthValue = hp;
                    // The shield like the health, also what a relic or a shown hit changed on this screen alone.
                    // Not through CurrentShieldValue, which makes the sound of a new shield.
                    if (p.health != null)
                    {
                        int here = p.health.CurrentShieldValue;
                        int shield = isLocal ? _ownShield.Next(here, row.Shield, NetManager.LastInputSeq, applied) : row.Shield;
                        if (shield != here && !_moreShieldSoon[id].Waits(shield, (int)p.health.shieldStat.ModifiedValue, Time.unscaledTime)) p.health.shieldStat.CurrentValue = shield;
                    }

                    // Alive/dead is a FULLY authoritative correction from the host,
                    // both directions — the same principle as position and HP above.
                    // Earlier this only forced INTO Dead and left revival to the
                    // client's own PvpController, which raced the TCP-ordered dead-flag
                    // stream: trailing dead=true frames (sent through the whole death
                    // anim) re-killed a player the client had already reset, with
                    // nothing to revive it → stuck-dead on P2's instance only
                    // (host never applies the flag). Correcting both directions
                    // removes the client's dependence on its own round timing.
                    if (p.fsm != null)
                    {
                        bool clientDead = p.fsm.currentStateName == "Dead";
                        if (dead && !clientDead && p.fsm.HasState("Dead"))
                        {
                            // Killed by a fall: the game puts the body beside the pit with this effect at the
                            // end of the fall, and here the fall has not ended yet.
                            if (p.fsm.currentStateName == "Fall") Player.SpawnAllyPortal(hostPos, 1f, true);
                            WolMultiplayer.LateShots.EndByFall(p, row.FallCut, "death");
                            WolMultiplayer.LateShots.TakeUnbegun(p, row.FallCut, "died");
                            WolMultiplayer.LateShots.TakeBack(p, met, isLocal, HostCharges);
                            WolMultiplayer.RefusedCasts.EndFlight(p, hostPos);
                            p.fsm.ChangeState("Dead");
                            Plugin.Log.LogInfo($"[Sync] Player {id} death mirrored from host");
                        }
                        if (dead || !clientDead) _aliveSince[id] = 0f;
                        else if (RevivalDue(id))
                        {
                            // Host is alive but our puppet is stuck Dead — revive via
                            // the game's own path (Dead calls Hide(), so a bare
                            // ChangeState wouldn't restore the sprite/hurtbox).
                            // originPosition:false — the stream owns position. It also
                            // fills the health, so the host's value is set again.
                            p.ResetPlayer(false, true, true, true);
                            _ownAligned[id] = false; // it stands somewhere else now
                            if (p.health != null) p.health.CurrentHealthValue = hp;
                            Plugin.Log.LogInfo($"[Sync] Player {id} revival mirrored from host");
                        }
                    }
                }
                _reader.Done();
                RemoveAbsent(players, present);
            }
        }
    }
}
