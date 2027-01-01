using System.Collections.Generic;
using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The game's short wait after a cast, which an upgrade of the arcana starts as well (UpgradeWaits). Waits are told apart by the
    /// number of their stopwatch, -1 = none. The one from before the upgrade still runs, and only that counts for a relayed cast.
    /// </summary>
    internal sealed class UpgradeWait
    {
        private int _upgrades = -1, _before = -1;

        /// <summary>An upgrade came or went. before, now: the wait before it and after it.</summary>
        internal void Began(int before, int now)
        {
            if (now == before) return;
            _before = ThatCounts(before);
            _upgrades = now;
        }

        /// <summary>The wait that counts, if this one is running.</summary>
        internal int ThatCounts(int now) => now == _upgrades ? _before : now;
    }

    /// <summary>
    /// Guest: how many pulls of the own wizard are behind it. The host numbers them for each player, and every press says the number
    /// of the last one after which the wizard stood again. So the host knows which came first, however slow the line is.
    /// </summary>
    internal sealed class PullsMet
    {
        private byte _heard;

        internal byte Behind { get; private set; }

        internal void Hear(byte number) => _heard = number;

        /// <summary>flies: the wizard is on its way, and its presses do nothing.</summary>
        internal void Look(bool flies)
        {
            if (!flies) Behind = _heard;
        }

        internal void Clear() => _heard = Behind = 0;
    }

    /// <summary>
    /// The presses and releases of one remote player that the wizard has not seen yet, and the order of
    /// its movement among them.
    ///
    /// Casts read GetButtonDown, which is true for one frame. So every input with a press or release gets
    /// a frame of its own: two in one frame would be one cast (lost casts, found 2026-08-03). A button is
    /// held from the turn of its press to that of its release: a signature starts from a held button. Aim and
    /// options take effect at once.
    ///
    /// Not thread safe: NetManager calls it under its input lock.
    /// </summary>
    internal sealed class PressQueue
    {
        // Bounds the latency (~130 ms at 60 fps) when presses come faster than frames, e.g. after packet
        // loss. Beyond it they join the newest entry: a lost release would leave a spell stuck.
        internal const int Most = 8;

        // A button that is held casts again and again. Let go just after the player's wizard has begun another cast, it
        // could be up here a frame before this wizard was ready for it, and that hit did not happen. So the button
        // stays down here until as many casts have begun, for as long as one cast takes at most to get there.
        // In the game's time, as TapMs: at the end of a round it goes fourteen times slower, and so do the casts.
        internal const int OwedMs = 250;

        // A wizard does one thing in a frame, however long the frame was. One of 257 ms after a release had come used up all that time before the wizard had
        // seen the next picture of its cast: one Water Bounce instead of four (moments-2 2026-12-28_18-57-05, volley.strike.stallhost.guest). So of any
        // frame no more than this counts for the waits that go by the game's time.
        private const double MostOfAFrameMs = 50;
        internal static double Counts(double frameMs) => System.Math.Min(frameMs, MostOfAFrameMs);

        // Each of them that begins gives the next one as long, or three casts of 0.1 s after a late release would not fit. All together no longer than this.
        internal const int AllOwedMs = 600;

        // Every screen counts the cooldowns itself. A press that was a cast on the player's own screen waits here for
        // the last moment of the cooldown, instead of doing nothing. No cooldown gets shorter by it.
        // Measured: the host's charge is back later than the guest's by 0.03 s in 1 of 100 cases, on a bad line by 0.1 s.
        internal const int ColdMs = 100;
        internal const int LongestColdMs = 150; // on the clock, in slow motion or a pause

        private sealed class Entry
        {
            public HashSet<string> Pressed = null!, Released = null!;
            public Vector2 Move, Aim;
            public ushort Seq;
            public int Cast = -1; // the skill button with which the player's own wizard cast at once
            public bool Presses;  // an arcana, by a wizard that lived there
            public byte Pulls;    // see InputState.Pulls
            public ushort Blow;   // see InputState.Blow
            public byte Loadout;  // see InputState.Loadout
            public byte Faces;    // see InputState.Faces
            public bool ByFallen; // the player's own wizard lay there already
            public bool Signs;    // it used the signature there
            public int ToSign = -1; // the button that is to use it after the dash there, if it is still down then
            public bool Plain;    // its cast was a dash during its cooldown there
            public int Shots;     // that a volley had fired there when this cast cut it short, 0 = there was none
            public bool Old;      // from before this game stood still, see AllAreOld
            public int Made = -1; // the skill button that goes up after a cast there
            public int Casts;     // how many with that press
            public int Idles;     // bit n: the press of skill button n, and nothing had been cast there by then
            public int Idle = -1; // the skill button that did nothing there, if the entry is only about that
            public readonly ushort[] Skills = new ushort[InputState.Skills]; // number of the press per skill button, 0 = none
        }
        private readonly List<Entry> _waiting = new List<Entry>();

        internal int Count => _waiting.Count;

        /// <summary>Number of the input whose turn is next, and whether it has a press.</summary>
        internal ushort NextSeq => _waiting[0].Seq;
        internal bool NextPresses => _waiting[0].Pressed.Count > 0;

        private ushort _turnSeq; // the input whose turn came in this frame, and the button of its cast: the wizard reads it at the beginning of the next one
        private int _turnCast = -1;

        /// <summary>This press is here, was a cast on the player's own screen, and the wizard has not read it: it waits for its turn, or has just had it.</summary>
        internal bool CastWaits(int skill, ushort press)
        {
            if (skill >= 0 && _turnCast == skill && _turnSeq == press) return true;
            foreach (var entry in _waiting)
                if (entry.Seq == press && entry.Cast == skill) return true;
            return false;
        }

        /// <summary>A cast of this input or an older one is still to be read by the wizard, as in CastWaits.</summary>
        internal bool CastComes(ushort applied)
        {
            if (_turnCast >= 0 && (short)(applied - _turnSeq) >= 0) return true;
            foreach (var entry in _waiting)
                if (entry.Cast >= 0 && (short)(applied - entry.Seq) >= 0) return true;
            return false;
        }

        /// <summary>See InputState.Blow.</summary>
        internal ushort NextBlow => _waiting[0].Blow;

        /// <summary>The skill button of its press that was a cast on the player's own screen, or -1.</summary>
        internal int NextCast => _waiting[0].Cast;

        /// <summary>Its press used the signature on the player's own screen, and the host's word is that it could.</summary>
        internal bool NextSigns => _waiting[0].Signs;

        /// <summary>The button of that signature, also if it is still to begin there (InputState.ToSign), else -1.</summary>
        internal int NextSignature => !_waiting[0].Signs ? -1 : _waiting[0].ToSign >= 0 ? _waiting[0].ToSign : _waiting[0].Cast;

        /// <summary>Its press was a dash during its cooldown on the player's own screen.</summary>
        internal bool NextPlain => _waiting[0].Plain;

        /// <summary>The player's own wizard lay there already when it was made.</summary>
        internal bool NextByFallen => _waiting[0].ByFallen;

        /// <summary>The skill button of its press that did nothing on the player's own screen, or -1.</summary>
        internal int NextIdle => _waiting[0].Idle;

        // The clock of one kind of wait. It belongs to one input and runs once for it: started anew when the wait was over by its time, it let another reason
        // hold the same input as long again, and one that no input had cleared was over at once for the next (review of version 619).
        private struct Clock
        {
            private ushort _input; // 0 = none
            private int _since;

            internal bool IsOf(ushort input) => _input == input;

            /// <summary>Milliseconds since this input was first asked about. begins: that is now.</summary>
            internal int Ms(ushort input, int nowMs, out bool begins)
            {
                begins = _input != input;
                if (begins) _since = nowMs;
                _input = input;
                return unchecked(nowMs - _since);
            }
        }
        private Clock _cold, _shot, _land, _stun, _tap, _heldFirst;

        /// <summary>
        /// The next press waits. restMs: what is left of the cooldown that the wizard here would meet with it, 0 = none.
        /// </summary>
        internal bool WaitsForCooldown(int restMs, int nowMs)
        {
            if (restMs <= 0) return false;
            bool begins = false;
            if (!_cold.IsOf(NextSeq) && restMs > ColdMs || _cold.Ms(NextSeq, nowMs, out begins) >= LongestColdMs)
            {
                ThrottledLog.Info("cold-refused", $"[InputRelay] Skill{NextCast} was a cast on its player's own screen, but has {restMs} ms of its cooldown left here: it does not wait");
                return false;
            }
            if (begins) ThrottledLog.Info("cold-wait", $"[InputRelay] Skill{NextCast} was a cast on its player's own screen and waits {restMs} ms for its cooldown here");
            return true;
        }

        // A swapped or found arcana is told in a message of its own, which is sent again if it is lost; a press comes with the next input. So a press
        // could overtake it and cast the old arcana here. LiteNetLib sends again after 25 ms and twice the way there and back: enough for 130 ms.
        internal const int LoadoutMs = 300;

        private byte _loadoutAwaited, _loadoutGivenUp; // 0 = none
        private int _loadoutSince;

        /// <summary>
        /// The next press, made by a living wizard with one of its arcana, waits for the loadout with which it was made. has: the number of the
        /// last one that has arrived, 0 = none yet. Each loadout is waited for once: the host may have kept one back.
        /// </summary>
        internal bool WaitsForLoadout(byte has, int nowMs)
        {
            byte wanted = _waiting[0].Presses ? _waiting[0].Loadout : (byte)0;
            if (wanted == 0) return false;
            if (has == 0 || unchecked((sbyte)(wanted - has)) <= 0)
            {
                _loadoutAwaited = _loadoutGivenUp = 0;
#if DEBUG
                if (has != 0) LoadoutsHere++;
#endif
                return false;
            }
            if (wanted == _loadoutGivenUp) return false;
            if (_loadoutAwaited != wanted)
            {
                _loadoutAwaited = wanted;
                _loadoutSince = nowMs;
                ThrottledLog.Info("loadout-wait", $"[InputRelay] a press was made with loadout {wanted} and waits for it, {has} is the last one here");
            }
            if (unchecked(nowMs - _loadoutSince) < LoadoutMs) return true;
            ThrottledLog.Info("loadout-late", $"[InputRelay] loadout {wanted} has not come in {LoadoutMs} ms: the press counts with {has}");
            _loadoutGivenUp = wanted;
#if DEBUG
            LoadoutsGivenUp++;
#endif
            return false;
        }

#if DEBUG
        internal static int LoadoutsGivenUp, LoadoutsHere; // for the faults with a rejoin: waited for in vain; here when a press asked (a press may ask twice)
#endif

        // A cast that cuts a volley short comes after the shots that the volley had fired on the player's own screen. The
        // missing one is fired at once (VolleyShots.FireNow), so this takes a frame or two for each.
        internal const int ShotMs = 50;

        /// <summary>The shots of a volley on the player's own screen that the next press cut short there, or 0.</summary>
        internal int NextShots => _waiting[0].Shots;

        /// <summary>The same, and 0 if no press waits.</summary>
        internal int ToldFired => _waiting.Count > 0 ? _waiting[0].Shots : 0;

        /// <summary>The next press waits. owed: the volley here has fired fewer shots than that and can fire one more.</summary>
        internal bool WaitsForShot(bool owed, int nowMs) => owed && _shot.Ms(NextSeq, nowMs, out _) < ShotMs;

        // After a fall the game flies the wizard back to firm ground, which takes 0.2 s, and presses do nothing until it is there.
        // The player's own wizard was there a moment sooner and cast; the press waits for the one here.
        internal const int LandMs = 250;

        /// <summary>The next press, a cast on the player's own screen, waits. flies: the wizard here is still on its way back.</summary>
        internal bool WaitsForLanding(bool flies, int nowMs)
        {
            if (!flies || NextCast < 0) return false;
            bool waits = _land.Ms(NextSeq, nowMs, out bool begins) < LandMs;
            if (begins) ThrottledLog.Info("land-wait", $"[InputRelay] Skill{NextCast} was a cast on its player's own screen and waits until the wizard is back on its feet here");
            return waits;
        }

        // Each screen ends a stun by its own frames. On a quick line, or when the host's game stood still for a moment, the player's own
        // wizard was free already and cast, and the press came here in the last moment of the stun. It was lost: only its player saw the cast.
        // No longer than the ends were measured apart (up to 0.07 s): a stun that lasts longer is another one.
        internal const int StunMs = 100;

        // For this long a press from before a blow can still be on its way: there and back on a slow line, and a lost message. Without an end a number that its player never heard of would
        // stop every later cast.
        internal const int BlowMs = 1000;

        /// <summary>
        /// Host: the next press, a cast on the player's own screen, waits. stunned: the wizard here still is. blow: number of the
        /// last blow that stunned it. A cast that was made before that blow was shown to its player (InputState.Blow) does not wait: the blow cuts it
        /// short there too. By the time since the blow and the length of the line it waited after a long frame of the player's game, and came out here alone.
        /// </summary>
        internal bool WaitsForStun(bool stunned, ushort blow, int nowMs)
        {
            if (!stunned || NextCast < 0 || NextBlow != blow) return false;
            bool waits = _stun.Ms(NextSeq, nowMs, out bool begins) < StunMs;
            if (begins) ThrottledLog.Info("stun-wait", $"[InputRelay] Skill{NextCast} was a cast on its player's own screen and waits for the end of the stun here");
            return waits;
        }

        /// <summary>
        /// Host: the next press was a cast on its player's own screen, made before this blow was shown there, and the blow cut it short. It does nothing here either, also once the wizard
        /// here is free again: a light blow stuns for two or three frames, and the host cast alone what its player saw cut off (versus-match 2027-01-01_06-46-59, 195.1 s: a stun of 34 ms,
        /// and an Air Spin that hurt somebody). Not the signature, which outlasts a blow from before its press (StunnedInput.SignatureOutlasts). blow: 0 = none lately.
        /// </summary>
        internal bool WasCutByBlow(ushort blow)
        {
            if (blow == 0 || NextCast < 0 || NextSigns || NextBlow != 0 && unchecked((short)(NextBlow - blow)) >= 0) return false;
            ThrottledLog.Info("cut-by-blow", $"[InputRelay] Skill{NextCast} was cast before its player saw blow {blow}, which cut it short there: it does nothing here");
            return true;
        }

        /// <summary>
        /// Host: the next press does nothing here, as on its player's own screen. A room that locks pulls the wizards in, on the
        /// host first; a guest's is pulled when the news is there, which ends its cast. The press of that cast gets here after the
        /// pull, but it was made before it, or during the flight. pulls: the number of the last pull of this wizard (PullsMet).
        /// </summary>
        internal bool WasBeforePull(byte pulls) => _waiting[0].Presses && unchecked((sbyte)(_waiting[0].Pulls - pulls)) < 0;

        // During a cast the game counts a press only if its button is still down at the moment from which that cast can be
        // cut short. The player's own wizard was free already and cast with a tap; the one here still ends its last cast.
        // The button then stays down until this cast has begun too, but not longer than this.
        // The same for a button that was held through the cast before and let go as soon as its own had begun (moments-random 2026-12-28_13-31-11,
        // 113.3 s: a friend's Frost Block was missing on one screen, whose copy was 70 ms behind).
        internal const int TapMs = 150;

        // While no other press waits behind it, as long as a whole cast. Two buttons were down as the one before ended, the release of one was lost, and that arcana came
        // first here (OrdersTests). A cast that its player saw may be late, not missing.
        internal const int LoneTapMs = 600;

        // After a standstill of this game the wizards here are behind by as much: the game counts a third of a second of a long frame, and what they were in goes on. A guest's
        // copy still slid when a dragon was tapped and a dash held after it; the tap was over 30 ms too soon, and that dragon was never seen there
        // (swing-turn 2026-12-28_17-36-49, 77.1 s, after a frame of 742 ms).
        internal const int LongFrameMs = 100, BehindForMs = 1500;
        private int _behindMs, _behindSince;

        /// <summary>frameMs: by the clock, since the last look at the presses. nowMs: the game's time, as for WaitsForCast.</summary>
        internal void FrameTook(int frameMs, int nowMs)
        {
            if (_behindMs > 0 && unchecked(nowMs - _behindSince) >= BehindForMs) _behindMs = 0;
            if (frameMs < LongFrameMs) return;
            _behindMs = System.Math.Min(_behindMs + frameMs, LoneTapMs - TapMs);
            _behindSince = nowMs;
        }

        private int _tapped = -1; // the skill button of the last press that the wizard saw, if it was a cast on the player's own screen

        /// <summary>
        /// The skill button of that press if its release is next, else -1. Also when the press did nothing at once there, and the
        /// release says that the button was down for long enough to begin the cast after the one before (OrdersTests). Also if another press waits behind it: that
        /// one came after the cast there, and would have cut it off here before it began (moments-random 2026-12-28_13-44-49, 149.3 s: a guest's Fire Ward was
        /// missing on the host, which was 90 ms behind).
        /// </summary>
        internal int NextEndsTap =>
            EndsTapped ? _leftOut[_tapped] || IsRefused(_tapped) ? -1 : _tapped
            : _waiting[0].Made is int held && held >= 0 && _arrivedPress[held] == _lastPress[held] && !_leftOut[held] && !IsRefused(held) ? held : -1;

        // A cast at once there, and the press met a stun here: its player has been told so, and that cast is taken back. Down until the end of the next cast, the button began it
        // after all (OrdersTests.TwoPressesAsAStunEnds). Not if more came of that button there: then it was held, and both screens cast with it later.
        private readonly bool[] _refused = new bool[InputState.Skills];
        private bool IsRefused(int skill) => _refused[skill] && (_waiting[0].Made != skill || _waiting[0].Casts < 2);

        /// <summary>How many casts its player's own wizard had made with that press by then.</summary>
        internal int NextEndsCasts => _waiting[0].Made == NextEndsTap ? System.Math.Max(1, _waiting[0].Casts) : 1;

        private static readonly System.Predicate<Entry> _presses = entry => entry.Pressed.Count > 0;
        private bool EndsTapped => _tapped >= 0 && _waiting[0].Released.Contains(WolMultiplayer.InputCapture.GameplayActions[_tapped]);

        // On a guest too, for the copy of another wizard: a copy that is behind still swings when the press comes, and the
        // game has no memory of it. Its player's cast was then missing on that screen (playthrough-earth, version 363, 758.9 s).
        /// <summary>The release of a tap waits. stillToCome: the wizard here is busy with another cast and has not begun this one.</summary>
        internal bool WaitsForCast(bool stillToCome, int nowMs)
        {
            if (stillToCome)
            {
                bool waits = _tap.Ms(NextSeq, nowMs, out bool begins) < (_waiting.Exists(_presses) ? TapMs + _behindMs : LoneTapMs);
                if (begins) ThrottledLog.Info("tap-wait", $"[InputRelay] Skill{NextEndsTap} was a cast on its player's own screen; it stays down until the cast before it is over here");
                if (waits) return true;
            }
            if (EndsTapped) _tapped = -1;
            return false;
        }

        /// <summary>
        /// While the release of a tap waits: the other buttons that went up after it go up all the same. An arcana that charges or goes on for as long as its button is
        /// down did so for up to LoneTapMs longer here, and the tapped one waits for its end. Not past the next press. The movement stays behind: the cast that is awaited
        /// goes where the player walked before it.
        /// </summary>
        internal void OthersGoUp(InputState wizard)
        {
            int tapped = NextEndsTap;
            foreach (var entry in _waiting)
            {
                if (entry.Pressed.Count > 0) return;
                if (entry.Released.Count == 0) continue;
                for (int button = 0; button < WolMultiplayer.InputCapture.GameplayActions.Length; button++)
                {
                    string name = WolMultiplayer.InputCapture.GameplayActions[button];
                    if (button == tapped || !entry.Released.Remove(name)) continue;
                    // A copy: the set can be the one of the newest input.
                    if (wizard.HeldButtons.Contains(name)) wizard.HeldButtons = new HashSet<string>(wizard.HeldButtons);
                    wizard.HeldButtons.Remove(name);
                    wizard.ReleasedButtons.Add(name);
                }
            }
        }

        // At the end of a cast the game takes the first arcana, by the number of its button, that is down. A player held one, and it was cast as the cast before
        // it ended; a frame later another was tapped, which did nothing any more. The wizard here ended that cast 40 ms later, when both were
        // there, and cast the tapped one instead (moments-random 2026-12-28_12-35-13, 131.5 s: Whirlwind for Freezing Lunge). So such a tap waits
        // until the held one has begun here. The player's own screen has said by then that it has (InputState.Hand).
        internal const int HeldMs = 150;

        /// <summary>
        /// The next press, which did nothing on its player's own screen, waits. heldToCome: an arcana that is held was cast there by then, and not yet here.
        /// So does the signature, but only behind one that lifts the wizard: any other it cuts short. A friend's copy leaves a dash out that did nothing on its player's own screen, and makes
        /// it up as the host casts it (PlayerStateSync.DoesNothing, CastWithHost); the signature came in between and went first (OrdersTests.ADashAndTheSignatureAsAStunEnds).
        /// </summary>
        internal bool WaitsForHeld(bool heldToCome, int nowMs)
        {
            if (!heldToCome || NextIdle < 0 && !NextSigns) return false;
            bool waits = _heldFirst.Ms(NextSeq, nowMs, out bool begins) < HeldMs + _behindMs;
            if (begins) ThrottledLog.Info("held-first", NextSigns ? "[InputRelay] The signature begins on no screen in the air; the dash before it comes first here too"
                : $"[InputRelay] Skill{NextIdle} did nothing on its player's own screen; the arcana that was held comes first here too");
            return waits;
        }

        /// <summary>Where the player aimed at the press that the wizard sees now.</summary>
        /// <remarks>Of a release too: both are edges, and each has the aim of its own input.</remarks>
        internal Vector2 PressAim { get; private set; }

        /// <summary>
        /// Where the player walked at that press: a dash goes there. The movement of a later input can arrive after the wizard
        /// was given the press and before it reads it (spells-lightning 2026-12-27, 35.2 s: a dash to the other side).
        /// </summary>
        internal Vector2 PressMove { get; private set; }

        /// <summary>Where the player's own wizard looked at that press, see InputState.Faces.</summary>
        internal byte PressFaces { get; private set; }

        private readonly ushort[] _lastPress = new ushort[InputState.Skills];

        /// <summary>Number of the last press of this skill button whose turn has come, 0 = none yet.</summary>
        internal ushort LastPress(int skill) => _lastPress[skill];

        private readonly bool[] _signature = new bool[InputState.Skills], _idle = new bool[InputState.Skills];

        /// <summary>Its last press of this button did nothing at once on the player's own screen.</summary>
        internal bool WasIdle(int skill) => _idle[skill];

        /// <summary>
        /// With its last press of this button the player's own wizard used the signature, and the one here got that press. Else it begins none, however long the button is
        /// down: the meter, a stun and the release reach each screen at another time (SignatureStart, OrdersTests).
        /// </summary>
        internal bool WasSignature(int skill) => _signature[skill] && !_leftOut[skill];

        private readonly bool[] _toSign = new bool[InputState.Skills];

        /// <summary>That signature had not begun there yet at its press (InputState.ToSign), and nobody has said since that it did: a release, or the host (SignedThere).</summary>
        internal bool IsToSign(int skill) => _toSign[skill] && !_castThere[skill];

        /// <summary>Guest: the host's wizard has begun it, so it is a cast.</summary>
        internal void SignedThere(int skill) => _castThere[skill] = true;

        /// <summary>The same, also if a release has said so.</summary>
        internal bool WasToSign(int skill) => _toSign[skill] && !_leftOut[skill];

        /// <summary>
        /// Host: the wizard sees these presses in a state that takes none. The others are told so. Its button can still be down when that state is over, and the signature
        /// then began on the host alone (OrdersTests). The player's own game begins it again, and says so.
        /// </summary>
        internal void MetStun(HashSet<string> pressed)
        {
            for (int skill = 0; skill < _refused.Length; skill++)
                if (_atOnceThere[skill] && pressed.Contains(WolMultiplayer.InputCapture.GameplayActions[skill])) _refused[skill] = true;
            for (int skill = 0; skill < _signature.Length; skill++)
                if (_signature[skill] && pressed.Contains(WolMultiplayer.InputCapture.GameplayActions[skill])) _signature[skill] = false;
        }

        /// <summary>Guest: a later press of this button is here and waits, and the host's wizard has met it.</summary>
        internal bool LaterPressWaits(int skill, ushort met)
        {
            foreach (var entry in _waiting)
                if (entry.Skills[skill] != 0 && (short)(met - entry.Skills[skill]) >= 0) return true;
            return false;
        }

        /// <summary>
        /// Guest: the newest input that the wizard here has met, as CopiedCast.Missed asks for it. met: by the host's word. The signature waits for a dash that was left out here
        /// (WaitsForHeld), and what waits is not met: the dash would wait for the signature in turn, until its time is over.
        /// </summary>
        internal ushort MetBeside(int skill, ushort metHere, ushort met) =>
            _leftOut[skill] && _waiting.Count > 0 && _waiting[0].Signs && !LaterPressWaits(skill, met) && (short)(met - metHere) > 0 ? met : metHere;

        /// <summary>The host's wizard casts with a press that was left out here: it counts after all.</summary>
        internal void Repeats(int skill) => _leftOut[skill] = false;

        private struct Way
        {
            public Vector2 Aim, Move;
            public byte Faces;
            public bool AtOnce; // the player's own wizard cast with that press itself
        }
        private readonly Way[] _ways = new Way[InputState.Skills]; // of the last press of each button
        private Way _newest;

        private void Goes(Way way)
        {
            PressAim = way.Aim;
            PressMove = way.Move;
            PressFaces = way.Faces;
        }

        /// <summary>
        /// Where its player aimed, walked and looked at the last press of this button, if his own wizard cast with that press itself. The one here can begin that cast some
        /// frames later, out of another cast, because the button is still down: a blow that is known by then has turned it, and its Frost Wing Dash went off to the side
        /// (dash-cut 2026-12-29_14-30-29, 12.7 s). A cast that his own wizard made later from the held button is told by itself (SwingWays).
        /// </summary>
        internal bool WayAtOnce(int skill, out Vector2 aim, out Vector2 move, out byte faces)
        {
            var way = _ways[skill];
            aim = way.Aim;
            move = way.Move;
            faces = way.Faces;
            return way.AtOnce;
        }

        private readonly HashSet<string> _again = new HashSet<string>();
        private int _repeating = -1;

        /// <summary>What the wizard sees in this frame of this button is such a press.</summary>
        internal bool RepeatsNow(int skill) => skill >= 0 && _repeating == skill;

        /// <summary>
        /// The wizard sees its last press of this button once more, and in this frame no other one: of two the game takes the one with the lower number, and the
        /// other was a cast that this screen never showed (OrdersTests). The other comes in the next frame; its button stays down.
        /// </summary>
        /// <remarks>It goes where its player aimed, walked and looked at that press. That of the newest press or release, of any button, took the Ion Spike pressed before a dash
        /// 17 degrees off (moments-random 2026-12-29_13-17-58, 234.3 s).</remarks>
        internal void Repeat(InputState wizard, int skill)
        {
            if (_repeating < 0) _newest = new Way { Aim = PressAim, Move = PressMove, Faces = PressFaces };
            Goes(_ways[skill]);
            Repeats(skill);
            _repeating = skill;
            for (int other = 0; other < InputState.Skills; other++)
            {
                string button = WolMultiplayer.InputCapture.GameplayActions[other];
                if (other != skill && wizard.PressedButtons.Remove(button)) _again.Add(button);
            }
            wizard.PressedButtons.Add(WolMultiplayer.InputCapture.GameplayActions[skill]);
        }

        /// <summary>A new frame: what the wizard saw in the last one is over.</summary>
        internal void StartFrame(InputState wizard)
        {
            if (_repeating >= 0) Goes(_newest); // those that were put off come now
            _turnCast = _repeating = -1;
            wizard.PressedButtons.Clear();
            wizard.ReleasedButtons.Clear();
            if (_again.Count == 0) return;
            wizard.PressedButtons.UnionWith(_again);
            _again.Clear();
        }

        private readonly bool[] _leftOut = new bool[InputState.Skills];

        /// <summary>That press was not given to the wizard: it was made in a stun, or met one.</summary>
        internal bool LeftOut(int skill) => _leftOut[skill];

        private readonly bool[] _nothingYet = new bool[InputState.Skills];

        /// <summary>As WasIdle, also if several buttons were pressed in one frame. It can still cast later, from the held button (HeldCasts).</summary>
        internal bool NothingYet(int skill) => _nothingYet[skill];

        private readonly bool[] _castThere = new bool[InputState.Skills];

        /// <summary>With its last press of this button the player's own wizard cast, at once or, as its release says, later while the button was down.</summary>
        internal bool WasCastThere(int skill) => _castThere[skill];

        private readonly bool[] _plainThere = new bool[InputState.Skills], _atOnceThere = new bool[InputState.Skills];

        /// <summary>Its last press of this button was a dash during its cooldown on the player's own screen, a plain one.</summary>
        internal bool WasPlainThere(int skill) => _plainThere[skill];

        /// <summary>The same for one with everything. Neither: the press came before the dash, from a button that stayed down, and could not say which it would be.</summary>
        internal bool WasFullThere(int skill) => _atOnceThere[skill] && !_plainThere[skill];

        // A game sends its player's input 60 times a second. Nothing new for longer means that it stands still or that the line does, and
        // the button may be up already. A tap of Water Bounce with a garbage collection of 111 ms right after it: the host's wizard still
        // held the button at the moment of the repeat and threw a second ball, which its player never saw (rebound 2026-12-28_10-17-00,
        // 682.3 s). The release came when that ball was out.
        internal const int SilentMs = 40;
        // A game that runs slower sends once a frame. At 20 frames a second a player was "silent" for the last part of every one of them, and a repeat of a held
        // arcana could come a frame or two later on the other screens. That adds up over a series (by a simulation, with 5 % loss: 50 ms and more in 1 of 20).
        // So the limit follows the time between this player's inputs: half as much again, but no more than this.
        internal const int LongestSilentMs = 100;
        private const int Spacings = 8, JitterMs = 7;
        private readonly int[] _spacing = new int[Spacings], _sorted = new int[Spacings]; // the last ones, for each input
        private int _spacings, _heardMs;
        // How old the newest news was when it came. A tap, a slow message, and the player's game stands: that message said "still down" 0.05 s after it was
        // sent, the silence began anew with it, and the host's wizard threw a second ball (OrdersTests).
        private const int AgedMs = 12;
        private int _agedMs;
        private ushort _heardSeq;

        private bool _stood;

        /// <summary>Whether this player's game stood still and goes on now. Says it once.</summary>
        internal bool TakeStood()
        {
            bool stood = _stood;
            _stood = false;
            return stood;
        }

        /// <summary>An input of this player has arrived that is newer than all before.</summary>
        internal void Heard(int nowMs, ushort seq)
        {
            // Those that were lost in between count too: it is how often the player's game sends.
            int inputs = (ushort)(seq - _heardSeq), gap = unchecked(nowMs - _heardMs);
            _agedMs = 0;
            if (_heardSeq != 0 && inputs > 0 && LostTime.GuestsGameStood(gap, inputs)) _stood = true;
            if (_heardSeq != 0 && inputs > 0 && inputs < 60 && gap >= 0)
            {
                // Too few inputs for that time: the line held this one back, or the player's game stood still. The next one tells.
                if (_spacings >= Spacings && gap - inputs * Spacing() is int late && late > AgedMs) _agedMs = late;
                _spacing[_spacings++ % Spacings] = gap / inputs;
            }
            _heardMs = nowMs;
            _heardSeq = seq;
        }

        // By the middle one of them, so one stop of the player's game changes nothing.
        private int SilentLimitMs()
        {
            return _spacings < Spacings ? SilentMs : System.Math.Min(LongestSilentMs, System.Math.Max(SilentMs, Spacing() * 3 / 2 + JitterMs));
        }

        private int Spacing()
        {
            System.Array.Copy(_spacing, _sorted, Spacings);
            System.Array.Sort(_sorted);
            return _sorted[Spacings / 2];
        }

        internal bool HasSpoken => _heardSeq != 0;

        /// <summary>A button that is down by the last news may be up: a cast that would take another charge waits for the next news.</summary>
        internal bool IsSilent(int nowMs)
        {
            int silence = unchecked(nowMs - _heardMs) + _agedMs;
            return silence > SilentMs && silence > SilentLimitMs();
        }

        /// <summary>
        /// The release of this button has arrived and its turn has not come. News arrives at any moment, between the turn of the inputs and that of the
        /// wizards too. So the news that ended the silence was the release, the button was still down, and the cast that had waited for the news
        /// began in that very frame (late-release-arcana-stall-versus 2026-12-28_10-56-55, each of eight series).
        /// </summary>
        internal bool ReleaseWaits(string button)
        {
            foreach (var entry in _waiting)
                if (entry.Released.Contains(button)) return true;
            return false;
        }

        /// <summary>
        /// The movement of an input that has arrived, before its presses are added. It never comes before a
        /// press that is older or of the same moment, or a wizard that stops to cast would begin to slide,
        /// and a slide ignores a short press.
        /// </summary>
        internal void Move(InputState wizard, InputState arrived, List<InputStreams.Edge> news)
        {
            if (news.Count == 0 && _waiting.Count == 0) TakeMove(wizard, arrived.MoveVector, arrived.Seq);
        }

        private readonly ushort[] _arrivedPress = new ushort[InputState.Skills];
        private readonly byte[] _owed = new byte[InputState.Skills];
        private readonly int[] _owedSince = new int[InputState.Skills];
        private readonly int[] _owedFrom = new int[InputState.Skills];
        private readonly int[] _owedBegun = new int[InputState.Skills]; // casts here when the time began anew
        private readonly bool[] _owedIsNew = new bool[InputState.Skills];

        /// <summary>
        /// How many casts the player's own wizard began with the last press of this skill button. 0 = the button is still
        /// down, or that is too long ago, or the wizard here has not seen that press yet.
        /// </summary>
        internal int CastsOwed(int skill, int nowMs) =>
            _arrivedPress[skill] == _lastPress[skill] && nowMs - _owedSince[skill] < OwedMs ? _owed[skill] : 0;

        /// <summary>
        /// For the wizard that casts them: begun of them have. See <see cref="AllOwedMs"/>.
        /// </summary>
        internal int CastsOwed(int skill, int nowMs, int begun)
        {
            int owed = CastsOwed(skill, nowMs);
            if (owed == 0 || begun <= _owedBegun[skill]) return owed;
            _owedBegun[skill] = begun;
            if (nowMs - _owedFrom[skill] < AllOwedMs) _owedSince[skill] = nowMs;
            return owed;
        }

        /// <summary>
        /// Every frame, with the game's time of this frame. A release arrives between two frames and is noted with the time of the one before. When the game
        /// had stood still for 257 ms, what it owed was over as soon as time went on: one ball instead of four
        /// (moments-2 2026-12-28_13-30-48, volley.strike.stallhost.guest).
        /// </summary>
        internal void TimeGoesOn(int nowMs)
        {
            for (int skill = 0; skill < _owedIsNew.Length; skill++)
            {
                if (!_owedIsNew[skill]) continue;
                _owedIsNew[skill] = false;
                _owedSince[skill] = _owedFrom[skill] = nowMs;
            }
        }

        /// <summary>
        /// A swing began here that its player's own wizard did not make. Asked once the release is here (CastsOwed). here, there: the casts with the
        /// last press of that button since the last blow or parry, on this screen and on its player's (CastHands.InARow). there: -1 = nothing is told.
        /// </summary>
        internal static bool IsOneTooMany(int here, int there) => there >= 0 && here == there + 1;

        /// <summary>The other way round: its player's own wizard made one more, and the button is up already.</summary>
        internal static bool IsOwed(int here, int there) => here > 0 && here < there;

        /// <summary>What can still be undone of a cast that is one too many.</summary>
        internal enum Extra { Keep, Swing, Charge }

        /// <summary>
        /// swing: a swing of a basic arcana. charge: the cast took one of the arcana's charges as it began (never the
        /// signature's). done: it has struck or fired, and that cannot be undone.
        /// </summary>
        /// <summary>
        /// Whether a cast can no longer be undone. outAsItBegins: the game counts it as executed at once (Circle Strike);
        /// then only the end of what it made (running: it is still there) is too late, whether it has hit or not.
        /// </summary>
        internal static bool HasActed(bool outAsItBegins, bool running, bool executed) => outAsItBegins ? !running : executed;

        internal static Extra Undoable(bool swing, bool charge, bool done) =>
            done ? Extra.Keep : swing ? Extra.Swing : charge ? Extra.Charge : Extra.Keep;

        private void NoteCasts(InputStreams.Edge edge, int nowMs)
        {
            InputState.NotePresses(_arrivedPress, edge.Pressed, edge.Seq);
            for (int skill = 0; skill < _owed.Length; skill++)
                if ((edge.Pressed & (1 << skill)) != 0) _owed[skill] = 0;
            int released = InputState.FirstSkill(edge.Released);
            if (released < 0) return;
            _owed[released] = edge.Casts == InputState.ByFallen ? (byte)0 : edge.Casts;
            _owedSince[released] = _owedFrom[released] = nowMs;
            _owedBegun[released] = 0;
            _owedIsNew[released] = true;
        }

        /// <summary>Returns how many had to join another.</summary>
        internal int Add(List<InputStreams.Edge> news, int nowMs)
        {
            int joined = 0;
            foreach (var edge in news)
            {
                NoteCasts(edge, nowMs);
                var pressed = InputState.ToSet(edge.Pressed);
                var released = InputState.ToSet(edge.Released);
                Entry entry;
                if (_waiting.Count < Most || _waiting[_waiting.Count - 1].Old) _waiting.Add(entry = new Entry { Pressed = pressed, Released = released });
                else
                {
                    entry = _waiting[_waiting.Count - 1];
                    entry.Pressed.UnionWith(pressed);
                    entry.Released.UnionWith(released);
                    joined++;
                }
                entry.Move = edge.Move;
                entry.Aim = edge.Aim;
                entry.Seq = edge.Seq;
                entry.ByFallen |= edge.Casts == InputState.ByFallen;
                entry.Presses |= edge.Casts != InputState.ByFallen && InputState.FirstSkill(edge.Pressed) >= 0;
                entry.Pulls = edge.Pulls;
                entry.Blow = edge.Blow;
                entry.Loadout = edge.Loadout;
                entry.Faces = edge.Faces;
                byte ofPress = InputState.OfPress(edge.Released, edge.Casts, edge.Beside);
                byte casts = InputState.Unsigned(0, ofPress, out int signs);
                int skill = signs >= 0 && (edge.Pressed & 1 << signs) != 0 ? signs : InputState.FirstSkill(edge.Pressed);
                entry.Signs |= signs >= 0;
                if (InputState.IsToSign(0, ofPress)) entry.ToSign = skill;
                if (casts > 0 && casts != InputState.ByFallen && skill >= 0)
                {
                    entry.Cast = skill;
                    entry.Plain = InputState.IsPlain(0, ofPress);
                    entry.Shots = casts - 1;
                }
                entry.Idle = casts == 0 && skill >= 0 && signs < 0 && edge.Pressed == 1 << skill && entry.Pressed.Count == 1 ? skill : -1;
                int presses = edge.Pressed & ((1 << InputState.Skills) - 1);
                // The game takes one of two buttons that go down at once, and the word is about that one. The other has cast nothing either: with that unsaid the wizard here
                // began it from the held button as the first was over, though its player had let go by then (OrdersTests.TwoButtonsAtOnce).
                entry.Idles &= ~presses;
                if (casts != InputState.ByFallen && skill >= 0) entry.Idles |= casts == 0 ? presses : presses & ~(1 << skill);
                int up = InputState.FirstSkill(edge.Released);
                entry.Made = up >= 0 && edge.Casts > 0 && edge.Casts != InputState.ByFallen ? up : -1;
                entry.Casts = entry.Made >= 0 ? edge.Casts : 0;
                InputState.NotePresses(entry.Skills, edge.Pressed, edge.Seq);
            }
            return joined;
        }

        private HashSet<string> _held = new HashSet<string>(); // by the newest input

        // What a charging arcana does belongs to the buttons of the same input. Told ahead of a press that still waited here, "it charges" met the button of before
        // that press, which was up, and the copy let go (HoldRule).
        private const AimOptions OfTheHold = AimOptions.WindsUp | AimOptions.Holds;
        private AimOptions _charge; // by the newest input

        /// <summary>What the newest input says of a held arcana or a charged swing, also while presses wait here.</summary>
        internal AimOptions NewestOfTheHold => _charge;

        /// <summary>The options of an input that has arrived. What they say of a held arcana waits for Hold.</summary>
        internal static void TakeOptions(InputState wizard, AimOptions arrived) =>
            wizard.Options = (arrived & ~OfTheHold) | (wizard.Options & OfTheHold);

        private void TakeCharge(InputState wizard) => wizard.Options = (wizard.Options & ~OfTheHold) | _charge;

        /// <summary>The buttons an input that has arrived says are down, and what its options say of a held arcana, after its presses were added.</summary>
        internal void Hold(InputState wizard, HashSet<string> held, AimOptions options = AimOptions.None)
        {
            // A copy: the next message fills the same set (InputStreams.Take). A new one only when it says something new.
            if (InputState.MaskOf(held) != InputState.MaskOf(_held)) _held = new HashSet<string>(held);
            _charge = options & OfTheHold;
            if (_waiting.Count > 0) return;
            wizard.HeldButtons = _held;
            TakeCharge(wizard);
        }

#if DEBUG
        internal static int TooLate; // presses for a wizard that had fallen here, for fallen-press
#endif

        /// <summary>
        /// The wizard sees the next one in this frame. fallen: it lies there on this screen. Its ghost answers the skill
        /// buttons with an emote, so a press made for a wizard that still lived on its player's screen is not for the ghost.
        /// </summary>
        internal void Next(InputState wizard, bool ignorePresses, bool fallen = false)
        {
            var entry = _waiting[0];
            _waiting.RemoveAt(0);
            if (fallen && !entry.ByFallen)
            {
                int all = entry.Pressed.Count;
                entry.Pressed.ExceptWith(InputState.ToSet((1 << InputState.Skills) - 1));
#if DEBUG
                if (entry.Pressed.Count < all) TooLate++;
#endif
            }
            PressAim = entry.Aim;
            PressMove = entry.Move;
            PressFaces = entry.Faces;
            for (int skill = 0; skill < _lastPress.Length; skill++)
                if (entry.Skills[skill] != 0)
                {
                    _lastPress[skill] = entry.Skills[skill];
                    _ways[skill] = new Way { Aim = entry.Aim, Move = entry.Move, Faces = entry.Faces, AtOnce = entry.Cast == skill };
                    _leftOut[skill] = ignorePresses;
                    _refused[skill] = false;
                    _signature[skill] = entry.Signs && (entry.Cast == skill || entry.ToSign == skill);
                    _toSign[skill] = entry.ToSign == skill;
                    _idle[skill] = entry.Idle == skill;
                    _nothingYet[skill] = (entry.Idles & (1 << skill)) != 0;
                    _castThere[skill] = entry.Cast == skill;
                    _plainThere[skill] = entry.Plain && entry.Cast == skill;
                    _atOnceThere[skill] = entry.Cast == skill;
                }
            if (entry.Made >= 0 && _arrivedPress[entry.Made] == _lastPress[entry.Made]) _castThere[entry.Made] = true;
            if (entry.Pressed.Count > 0)
                _tapped = ignorePresses ? -1 : entry.Cast;
            if (!ignorePresses) wizard.PressedButtons.UnionWith(entry.Pressed);
            if (!ignorePresses && entry.Pressed.Count > 0)
            {
                _turnSeq = entry.Seq;
                _turnCast = entry.Cast;
            }
            wizard.ReleasedButtons.UnionWith(entry.Released);
            var held = _held;
            if (_waiting.Count > 0)
            {
                held = new HashSet<string>(wizard.HeldButtons);
                held.UnionWith(entry.Pressed);
                held.ExceptWith(entry.Released);
            }
            wizard.HeldButtons = held;
            if (_waiting.Count == 0) TakeCharge(wizard);
            TakeMove(wizard, entry.Move, entry.Seq);
        }

        /// <summary>
        /// Host: the turn of a press that a blow cut short on its player's screen (WasCutByBlow). As if it had met that stun: it does nothing, and its button is down as ever. Were it left
        /// out, an arcana whose button stays down would never begin here, and its player's own would (OrdersTests.TheSignatureAndAnotherAtOnceAndABriefBlow).
        /// </summary>
        internal void NextWasCut(InputState wizard, bool fallen = false)
        {
            var pressed = new HashSet<string>(_waiting[0].Pressed);
            ushort[] presses = _waiting[0].Skills;
            Next(wizard, true, fallen);
            for (int skill = 0; skill < _leftOut.Length; skill++)
                if (presses[skill] != 0) _leftOut[skill] = false;
            MetStun(pressed);
        }

        /// <summary>The newest input whose buttons the wizard sees now.</summary>
        internal ushort Met(ushort newest)
        {
            ushort waiting = _waiting.Count > 0 ? _waiting[0].Seq : (ushort)0;
            if (waiting == 0 || (short)(newest - waiting) < 0) return newest; // 0: LetGo
            return Numbers.Before(waiting);
        }

        /// <summary>
        /// The wizard has seen every press up to this input. One that waits came with all presses before it, so they have had their turn, also if the inputs in between are lost: a loadout that waited for
        /// such an input held up the press that waited for the loadout, for 0.3 s (OrdersTests.ASwapAndAPress).
        /// </summary>
        internal ushort SawPressesTo(ushort newest) => _waiting.Count > 0 && _waiting[0].Seq != 0 ? Numbers.Before(_waiting[0].Seq) : newest;

        /// <summary>The player is gone: instead of all that waits, a release of these and of every waiting press.</summary>
        internal void LetGo(HashSet<string> buttons)
        {
            foreach (var entry in _waiting) buttons.UnionWith(entry.Pressed);
            _waiting.Clear();
            _again.Clear();
            _tapped = _turnCast = -1;
            _held = new HashSet<string>();
            _charge = AimOptions.None;
            System.Array.Clear(_owed, 0, _owed.Length);
            ForgetWaits();
            _waiting.Add(new Entry { Pressed = new HashSet<string>(), Released = buttons });
        }

        /// <summary>
        /// The player's game stands still: the wizard stops and lets go of all buttons, and whatever waits is over. Unlike
        /// with LetGo the numbers go on, and the player's next input counts as always.
        /// </summary>
        internal void HoldStill(InputState wizard)
        {
            ushort seq = _waiting.Count > 0 ? _waiting[_waiting.Count - 1].Seq : wizard.Seq;
            LetGo(new HashSet<string>(wizard.HeldButtons));
            _waiting[0].Seq = seq;
            _waiting[0].Aim = wizard.AimVector;
        }

        /// <summary>This game stood still: what waits now was pressed long ago.</summary>
        internal void AllAreOld()
        {
            foreach (var entry in _waiting) entry.Old = true;
        }

        internal bool NextIsOld => _waiting[0].Old;

        // The next player in this slot counts inputs and loadouts from the start.
        private void ForgetWaits()
        {
            _cold = _shot = _land = _stun = _tap = _heldFirst = default(Clock);
            _behindMs = 0;
            _loadoutAwaited = _loadoutGivenUp = 0;
        }

        /// <summary>The session is over: as new.</summary>
        internal void Clear()
        {
            _waiting.Clear();
            _again.Clear();
            System.Array.Clear(_nothingYet, 0, _nothingYet.Length);
            _tapped = _turnCast = -1;
            _held = new HashSet<string>();
            _charge = AimOptions.None;
            System.Array.Clear(_owed, 0, _owed.Length);
            System.Array.Clear(_lastPress, 0, _lastPress.Length);
            System.Array.Clear(_arrivedPress, 0, _arrivedPress.Length);
            System.Array.Clear(_leftOut, 0, _leftOut.Length);
            System.Array.Clear(_refused, 0, _refused.Length);
            System.Array.Clear(_castThere, 0, _castThere.Length);
            System.Array.Clear(_plainThere, 0, _plainThere.Length);
            System.Array.Clear(_atOnceThere, 0, _atOnceThere.Length);
            System.Array.Clear(_signature, 0, _signature.Length);
            System.Array.Clear(_toSign, 0, _toSign.Length);
            System.Array.Clear(_idle, 0, _idle.Length);
            ForgetWaits();
            _spacings = 0; // the next player in this slot has another computer
            _heardSeq = 0;
            _stood = false;
            _agedMs = 0;
            _newest = new Way();
            Goes(_newest);
            for (int skill = 0; skill < _ways.Length; skill++) _ways[skill] = _newest;
        }

        // Not when a newer one is there already. Far apart means that the player joined again.
        private static void TakeMove(InputState wizard, Vector2 move, ushort seq)
        {
            int behind = (short)(wizard.Seq - seq);
            if (behind > 0 && behind < 60) return;
            wizard.MoveVector = move;
            wizard.Seq = seq;
        }
    }
}
