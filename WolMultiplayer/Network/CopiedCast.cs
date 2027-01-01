namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a cast of another player's wizard. The copy here ends it by itself, from the same input as the
    /// host's wizard. If it missed what ended the cast there (a step that lasted a frame or two), it would hold
    /// the pose until the animation is over.
    /// </summary>
    internal sealed class CopiedCast
    {
        // A copy ends its cast up to 0.03 s after the host's without delay, up to 0.25 s on a bad line (measured
        // from the end on the host; the news of it is under way for a part of that).
        internal const float LateSec = 0.25f;

        private object? _cast;
        private bool _shared; // the host's wizard was busy too during this cast
        private float _busyAt;

        /// <summary>Lets go of a cast whose wizard is gone. The next one is another one in any case.</summary>
        internal void ForgetIf(System.Predicate<object> isGone)
        {
            if (_cast != null && isGone(_cast)) _cast = null;
        }

        /// <summary>
        /// With each news of the host's wizard. free: it stands or walks. cast: what the copy is casting, or null.
        /// True: the host's has been free for so long that this cast is over. One that begins here only when the
        /// host's is through (the line had stopped) is shown as a whole.
        /// </summary>
        internal bool IsOver(bool free, object? cast, float now)
        {
            if (!ReferenceEquals(cast, _cast)) _shared = false;
            _cast = cast;
            if (!free)
            {
                _shared = true;
                _busyAt = now;
            }
            return cast != null && _shared && now - _busyAt >= LateSec;
        }

        private int _lastBusyWith = -1;

        /// <summary>With each news of the host's wizard. casting: the button of the arcana that it casts, or -1.</summary>
        internal void HostIs(bool free, int casting)
        {
            if (!free) _lastBusyWith = casting;
        }

        /// <summary>The host's wizard stood free right after its cast with this button: it came to its end by itself. After a blow, a fall, a slide or a dash out of it that is not known.</summary>
        internal bool RanOut(int skill) => skill >= 0 && _lastBusyWith == skill;

        private CastId _struck; // what the copy was casting when the host's wizard was first heard to be stunned
        private bool _wasStunned;

        /// <summary>
        /// With each news of the host's wizard. stunned: it is in a stun. met: the newest input it has met. here: the cast of the copy, with the number of the last press
        /// of that button and the casts begun with that one; Skill -1 = it casts nothing. True: the host's was stunned during this cast and is through with that,
        /// and no copy of the blow came here. The cast is over there. In its tail the copy missed the signature that ended the stun, a cast of the same arcana (OrdersTests).
        /// </summary>
        internal bool MissedTheBlow(bool stunned, ushort met, CastId here)
        {
            bool begins = stunned && !_wasStunned;
            _wasStunned = stunned;
            if (begins) _struck = here.Skill >= 0 && here.IsKnown && (short)(met - here.Press) >= 0 ? here : default(CastId);
            // A newer press of that button that has begun nothing: it still is the cast before.
            else if (_struck.IsKnown && (here.Skill != _struck.Skill || here.Number != 0 && !here.Equals(_struck))) _struck = default(CastId);
            if (stunned || !_struck.IsKnown) return false;
            _struck = default(CastId);
            return true;
        }

        private object? _fall;
        private float _wrongSince;

        /// <summary>
        /// With each news of the host's wizard. acts: it stands, walks or casts, so it does not fall. fall: the fall of the
        /// copy, or null. ahead: by how many seconds the copy is ahead of the news. True: only the copy fell. One that
        /// fell on both sides gets up here at most that late.
        /// </summary>
        internal bool IsWrong(bool acts, object? fall, float now, float ahead = 0f)
        {
            if (!acts || fall == null || !ReferenceEquals(fall, _fall)) _wrongSince = now;
            _fall = fall;
            return acts && fall != null && now - _wrongSince >= LateSec + ahead;
        }

        // Before the first shot, which comes about 0.11 s after the press, and still more than one message.
        internal const float RefusedSec = 0.05f;
        private const float SteadySec = 0.05f; // when messages were lost for longer, nobody knows what the host's wizard did meanwhile
        private const float LongFrameSec = 0.25f; // none was lost: the host was busy with one long frame, and that holds no whole cast

        private bool _free;
        private ushort _freeMet; // the newest input it had met when it became free
        private ushort _unseenMet; // and after the last time without news: nobody knows what it did with a press up to this one
        private float _heardAt = float.NegativeInfinity, _metAt; // _metAt: since when it has met _metPress and stayed free, 0 = not
        private ushort _metPress;
        // The newest input it had met when it was last seen in this arcana, plus 1. 0 = never.
        private readonly int[] _castMet = new int[InputState.Skills];
        private const int LongAgo = 600; // inputs, about ten seconds: the numbers begin anew every 18 minutes

        // The host's wizard was seen in this arcana after it had met that press.
        private bool HasCast(int skill, ushort press)
        {
            int after = (short)(_castMet[skill] - 1 - press);
            return _castMet[skill] != 0 && after >= 0 && after < LongAgo;
        }

        /// <summary>With each news of the host's wizard, before all others. casting: the button of the arcana that it casts, or -1.</summary>
        internal void HostCasts(int casting, ushort met)
        {
            if (casting >= 0 && casting < _castMet.Length) _castMet[casting] = met + 1;
        }

        /// <summary>
        /// With each news of the host's wizard. free: it stands or walks. met: the newest input it has met. press: number of
        /// the press with which the copy is casting, 0 if it is not. gapless: no message was lost since the last news. True: the host's wizard was free before that press
        /// and stayed so after it. It refused the press, in the last moment of a cooldown that was over here already.
        /// skill: the button of the copy's cast. idle: the press did nothing at once on its player's own screen, for that wizard was in another cast. The host's
        /// met it in that cast too, and is through with it. Not if there was no news for a while since: this game stood still for 0.36 s, the host's wizard began and ended its Tele Strike
        /// from the held button meanwhile, and the copy was taken out of its own before the slide (no-aim 2026-12-30_13-39-51, 52.9 s).
        /// Here the button was still down at the end of that cast, because its release came late (OrdersTests).
        /// </summary>
        internal bool Refused(bool free, ushort met, ushort press, bool gapless, float now, int skill = -1, bool idle = false)
        {
            bool unseen = now - _heardAt > (gapless ? LongFrameSec : SteadySec);
            _unseenMet = unseen ? met : Numbers.KeptNear(_unseenMet, met);
            if (!free || !_free || unseen)
            {
                _freeMet = met;
                _metAt = 0f;
            }
            else _freeMet = Numbers.KeptNear(_freeMet, met);
            _free = free;
            _heardAt = now;
            if (press != _metPress) _metAt = 0f;
            _metPress = press;
            if (!free || press == 0 || ((short)(press - _freeMet) <= 0 && (!idle || skill <= 0 || HasCast(skill, press) || (short)(press - _unseenMet) <= 0)) || (short)(met - press) < 0) return false;
            if (_metAt == 0f) _metAt = now;
            return now - _metAt >= RefusedSec;
        }

        /// <summary>
        /// With each news of the host's wizard. Two buttons were down as a cast ended, and this copy, which had not heard yet that one of them was up again, began the arcana
        /// of that one. idle: its press did nothing at once at its player. hosts: the button of the arcana that the host's wizard casts instead, or -1. hostsHere: the copy
        /// has cast that one. True: the copy leaves its cast, and casts with the host.
        /// </summary>
        internal bool TookAnother(int skill, ushort press, bool idle, ushort met, int hosts, bool hostsHere, float now) =>
            idle && skill > 0 && press != 0 && hosts >= 0 && hosts != skill && !hostsHere && !JustLeft(hosts, now) && (short)(met - press) >= 0 && !HasCast(skill, press);

        private readonly float[] _inIt = new float[InputState.Skills]; // when the copy was last seen in this arcana, 0 = never

        /// <summary>With each news of the host's wizard, before TookAnother. casting: the button of the arcana that the copy casts, or -1.</summary>
        internal void CopyCasts(int casting, float now)
        {
            if (casting >= 0 && casting < _inIt.Length) _inIt[casting] = now;
        }

        // The news is a little older than the copy: the host's is still in the cast that the copy has just left, and will begin the same next one. That its button was
        // tapped once more meanwhile made it look like a cast that the copy never had, and a Shock Dragon was ended in the frame after it had begun
        // (moments-random 2026-12-29_15-24-56, 92.3 s: a copy 6 ms ahead of the host's wizard).
        private bool JustLeft(int skill, float now) => skill < _inIt.Length && _inIt[skill] > 0f && now - _inIt[skill] < LateSec;

        private readonly ushort[] _refused = new ushort[InputState.Skills]; // the last such press of each button
        private readonly ushort[] _stunned = new ushort[InputState.Skills]; // the last that the host was heard to meet in a stun

        private readonly ushort[] _afterAll = new ushort[InputState.Skills];

        /// <summary>
        /// By one and the same news the host's wizard met this press in a stun and casts that arcana: it is free again, and the button is still down. A copy that casts
        /// with it now makes the host's cast. The word about the stun can last for longer than that cast, and nothing of it may be taken back then.
        /// </summary>
        internal bool CastAfterAll(int skill, ushort press, bool refused, bool hostCasts)
        {
            if (refused && hostCasts && press != 0)
            {
                _afterAll[skill] = press;
                _stunned[skill] = 0;
            }
            return press != 0 && _afterAll[skill] == press;
        }

        /// <summary>
        /// With each news of the host's wizard, for a button with which the copy cast once. refused: the host's met that press in a stun.
        /// busy: one of the two still casts that arcana. True, once for each press: the copy gets the cost of that cast back.
        /// The host's word is kept: it says for half a second only how its wizard met a press, and a copy can stay in its cast for
        /// longer (the signature of a Chaos Ball stayed 0.55 s, and what it had made stayed on that screen for good).
        /// </summary>
        internal bool WasRefused(int skill, ushort press, bool refused, bool busy)
        {
            if (refused) _stunned[skill] = press;
            if (busy || press == 0 || _stunned[skill] != press || _refused[skill] == press) return false;
            _refused[skill] = press;
            return true;
        }

        /// <summary>
        /// Guest: a copy is in a cast with a press that the host's wizard met in a stun. It ends at once, not only when it is long over there:
        /// a copy that began it just after the blow held it for 0.5 s, with what the cast had made (the orbs of the Chaos Beam signature).
        /// </summary>
        internal static bool CutsShort(bool refused, bool own, bool hostCastsIt, bool copyCastsIt) => refused && !own && !hostCastsIt && copyCastsIt;

        /// <summary>
        /// Guest: the steps of a refused cast are stopped. inIt: the wizard is casting that arcana. True: it is still this cast, and not a newer
        /// one, so it has to leave it. Of a maker is known only whether its cast was the first with the press or a later one (RefusedAttacks.TryMaker).
        /// </summary>
        internal static bool HoldsItsWizard(bool inIt, CastId stopped, CastId newest) => 
            inIt && stopped.IsKnown && stopped.Skill == newest.Skill && stopped.Press == newest.Press && stopped.Number == 1 == (newest.Number == 1);

        private ushort _alone;
        private float _aloneSince, _aloneHeardAt = float.NegativeInfinity;

        /// <summary>
        /// Guest, own wizard, with each news of the host's. press: the one with which it is casting and which the host refused, or 0. free: the host's wizard stands or walks.
        /// The blow that made the host refuse it ends the cast here as well. But a host also leaves out a press from before a standstill of its game, or from before a
        /// room pulled the wizard in: then no blow comes, and an Earth Jump went on to its landing and struck, on that screen alone (moments-versus
        /// 2026-12-29_02-31-43, 174.6 s). True: the host's has been free for a moment and does not cast it with the button still down either, so the cast ends.
        /// gapless: as for Refused. Below 20 pictures a second, on either side, each news came after more than SteadySec, and the cast never ended (package SLOWNEWS).
        /// </summary>
        internal bool EndsWithoutABlow(ushort press, bool free, bool gapless, float now)
        {
            if (press == 0 || !free || press != _alone || now - _aloneHeardAt > (gapless ? LongFrameSec : SteadySec)) _aloneSince = now;
            _alone = press;
            _aloneHeardAt = now;
            return press != 0 && free && now - _aloneSince >= RefusedSec;
        }

        // A copy that casts as well does so within two frames of the news.
        internal const float MissedSec = 0.05f;

        private int _hostCasts = -1;
        private float _begunAt;
        private ushort _begunMet;

        private int _heldThere = -1;
        private float _heldSince;

        /// <summary>
        /// With each news of the host's wizard. casting: the button of the arcana that it casts, or -1. holds: that button is down on its player's own screen too, and the
        /// arcana goes on for as long as it is. free: the copy could begin it. castsHere: the casts begun with the last press. True: the copy has stood by for longer than any
        /// other way of getting the cast takes. That is somebody who joined in the middle of it, for whom the press was before his time (Missed asks for the beginning).
        /// </summary>
        internal bool MissedHeld(int casting, bool holds, bool free, int castsHere, float now)
        {
            bool stands = casting >= 0 && holds && free && castsHere == 0;
            if (!stands || casting != _heldThere) _heldSince = now;
            _heldThere = casting;
            if (!stands || now - _heldSince <= LateSec) return false;
            _heldSince = now; // tried once more later, if it does not begin
            return true;
        }

        /// <summary>
        /// With each news of the host's wizard. casting: the button of the arcana that it casts, or -1. met: the newest
        /// input it has met. metHere: the newest one that the copy has met; a press can come later than the news of its
        /// cast. True: the host's began that cast a moment ago, and the copy, which is free, refused the press.
        /// Every screen counts the cooldowns itself, and with a press in the last moment of one they differ.
        /// leftOut: that press was not given to the copy at all, so nothing is waited for (it stood for 0.07 s, versus-match 2026-12-28_01-06-41, 47.5 s).
        /// lastPress: number of the last press of that button here. castsHere: the casts begun with it.
        /// </summary>
        internal bool Missed(int casting, ushort met, ushort metHere, ushort lastPress, int castsHere, bool free, float now, bool leftOut = false)
        {
            if (casting != _hostCasts)
            {
                _hostCasts = casting;
                _begunAt = now;
                _begunMet = met;
            }
            return HasNotCast(casting, metHere, lastPress, castsHere, free, now, _begunAt, _begunMet) && (leftOut || now - _begunAt >= MissedSec);
        }

        // The host's wizard began that cast a moment ago with a press that the copy has met too, and the copy, which is free, has not begun it.
        private static bool HasNotCast(int casting, ushort metHere, ushort lastPress, int castsHere, bool free, float now, float begunAt, ushort begunMet) =>
            casting >= 0 && free && castsHere == 0 && lastPress != 0 && (short)(begunMet - lastPress) >= 0 && (short)(metHere - begunMet) >= 0 && now - begunAt <= LateSec;

        /// <summary>
        /// With each news of the host's wizard, before Missed and with the same values. True: the copy stands by, and may make that cast yet. Until then it stays where it is: led on by the host's
        /// Chaos Lunge for those MissedSec, it began its own 1.2 units further on and went its whole way from there (moments-random-fight 2026-12-31_19-21-11, 34.6 s).
        /// </summary>
        internal bool StandsBy(int casting, ushort met, ushort metHere, ushort lastPress, int castsHere, bool free, float now)
        {
            bool known = casting == _hostCasts;
            return HasNotCast(casting, metHere, lastPress, castsHere, free, now, known ? _begunAt : now, known ? _begunMet : met);
        }
    }
}
