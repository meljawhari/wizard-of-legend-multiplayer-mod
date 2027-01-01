// The presses of one guest on three screens: the player's own, the host's and a friend's. The classes that decide are the mod's own. The turn of a press is
// the mod's own too (PressTurn). The rest of what joins them is in PlayerStateSync, WizardHitSync and OwnActionPrediction, which need the game; it is written
// down here once more, as short as possible and in the same order. The wizard is a small one: it stands, casts or is stunned.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal sealed class SmallWizard
    {
        internal const int Plain = 1, Charged = 2, Signature = 3; // buttons. The signature's is an ordinary arcana while the meter is not full.
        internal const int StunFrames = 15, CastFrames = 12, ColdFrames = 90, FiresAfter = 4,
            RepeatFrames = 6, // Water Bounce: 0.09 s after it began, and it goes on for longer
            LongTail = 18;    // a fireball's: 0.3 s

        /// <summary>
        /// The last part of a cast, after CastFrames: another arcana whose button is down may follow in each of its frames, and the wizard still is in the cast
        /// (SkillState.ExitToSkillOrRunOrIdle: from cancelThreshold to exitThreshold). With the stick pushed it is over at once: 0.
        /// </summary>
        internal int Tail;
        /// <summary>Its plain arcana is a dash: in the air the game begins no signature.</summary>
        internal bool Dashes;

        internal sealed class Cast
        {
            public int Skill, Began, Ended = -1, Number, Loadout;
            public ushort Press;
            public bool IsSignature, TakenBack, Fired, CutBySignature; // the last: after it had fired
        }

        internal readonly List<Cast> Casts = new List<Cast>();
        internal readonly List<KeyValuePair<int, int>> Stuns = new List<KeyValuePair<int, int>>(); // the blow, and the frame in which it stunned here
        internal readonly int[] ColdUntil = new int[InputState.Skills];
        internal readonly ushort[] LastPress = new ushort[InputState.Skills];
        internal Cast? Now;
        internal Cast? Entered; // in this frame
        private bool _ready;
        /// <summary>The signature. As the meter fills the game ends the cooldown of its arcana (Player.HandleOverdrive).</summary>
        internal bool Ready
        {
            get => _ready;
            set
            {
                if (value && !_ready) ColdUntil[Signature] = 0;
                _ready = value;
            }
        }
        internal int StunnedUntil, Loadout = 1;
        internal bool Stunned;
        internal bool Parries; // a relic began a parry in the middle of a cast
        internal readonly List<int> Parried = new List<int>(); // how many casts there had been

        internal bool Free => !Stunned && !Parries && Now == null && !Slides;
        internal int Casting => Now == null ? -1 : Now.Skill;
        /// <summary>PlayerStateSync.CanBegin: it stands, or is in the last part of another cast.</summary>
        internal bool CanBegin(int skill, int frame) => Free || !Stunned && !Parries && Now != null && Now.Skill != skill && frame >= Now.Began + CastFrames;
        internal int CastsSincePress(int skill)
        {
            int casts = 0;
            foreach (var cast in Casts) if (cast.Skill == skill && cast.Press == LastPress[skill] && cast.Press != 0) casts++;
            return casts;
        }
        internal int Signatures
        {
            get
            {
                int casts = 0;
                foreach (var cast in Casts) if (cast.IsSignature) casts++;
                return casts;
            }
        }
        internal bool IsReady(int skill, int frame) => ColdUntil[skill] <= frame;
        internal string State => Iced ? "Frozen" : Stunned ? "Hurt" : Parries ? "PlayerParry" : Now != null ? "Cast" : Slides ? "PlayerSlide" : "Idle";
        internal string Queued = ""; // the state that begins in its next frame
        internal bool Iced;

        /// <summary>The game stuns at once, but ice begins in the next frame.</summary>
        internal void Freeze(int blow, int frame, int lasts)
        {
            _iceLasts = lasts;
            Queued = "Frozen";
            Stuns.Add(new KeyValuePair<int, int>(blow, frame));
        }

        private int _iceLasts;

        internal void Stun(int blow, int frame, int lasts)
        {
            Leave(frame);
            Stunned = true;
            StunnedUntil = frame + lasts;
            Stuns.Add(new KeyValuePair<int, int>(blow, frame));
        }

        internal void Parry(int frame)
        {
            Leave(frame);
            Parries = true;
            StunnedUntil = frame + StunFrames;
            Parried.Add(Casts.Count);
        }

        /// <summary>SignatureRest: each cooldown that begins, also one that is paid afterwards (OwnActionPrediction.Pay).</summary>
        internal bool Rests(int skill) => !SignatureStart.NeedsNoRest(Ready, skill == Signature, false, false);

        internal void Leave(int frame)
        {
            if (Now != null) Now.Ended = frame;
            Now = null;
            _slidesUntil = 0;
            Stunned = Iced = Parries = false;
        }

        // As the game: a stun ends or the signature ends it; a cast ends; one that stands takes a press; an arcana with charges repeats while it is held.
        internal void Update(int frame, Func<int, bool> down, Func<int, bool> held, Func<bool> mayEnd, bool signatureAllowed, Func<bool> begins)
        {
            Entered = null;
            if (Queued == "Frozen" && (StunnedInput.IceWins(Queued) || !(Ready && held(Signature) && begins())))
            {
                Leave(frame);
                Stunned = Iced = true;
                StunnedUntil = frame + _iceLasts;
                Queued = "";
                return;
            }
            Queued = "";
            if (Stunned)
            {
                if (signatureAllowed && !Iced && Ready && held(Signature) && begins()) Begin(Signature, frame, true);
                else if (frame >= StunnedUntil && mayEnd()) Stunned = Iced = false;
                return;
            }
            if (Parries) // Player.ParryState.FixedUpdate: at its end it takes the first button that is down
            {
                if (frame < StunnedUntil) return;
                for (int skill = Plain; skill <= Signature; skill++)
                    if (held(skill) && IsReady(skill, frame))
                    {
                        if (!mayEnd()) return;
                        Begin(skill, frame);
                        return;
                    }
                Parries = false;
                return;
            }
            // It cuts any other arcana short.
            bool inTheAir = Dashes && Casting == Plain;
            if (Ready && held(Signature) && Casting != Signature && !inTheAir && begins())
            {
                Begin(Signature, frame, true);
                return;
            }
            // A dash ends in a slide, in no cast. The signature begins in any of its frames, another arcana whose button is down at its end (Player.SlideState.Update, HandleOverdrive).
            // The host's wizard was in it for one frame (moments-random-fight 2026-12-31_01-03-25, 227.3 s).
            if (Dashes && Casting == Plain && frame >= Now!.Began + CastFrames)
            {
                Leave(frame);
                _slidesUntil = frame + SlideFrames;
                return;
            }
            bool slid = Slides && frame >= _slidesUntil;
            if (Slides && !slid) return;
            _slidesUntil = 0;
            if (Now != null)
            {
                int through = Now.Skill;
                if (frame >= Now.Began + FiresAfter) Now.Fired = true;
                if (Now.Skill == Charged && frame >= Now.Began + RepeatFrames && held(Charged)) Begin(Charged, frame);
                if (Now.Began == frame || frame < Now.Began + CastFrames) return;
                // Player.HandleSkills: the first other one whose button is down, whenever it was pressed.
                for (int skill = Plain; skill <= Signature; skill++)
                    if (skill != through && held(skill) && IsReady(skill, frame))
                    {
                        Begin(skill, frame);
                        return;
                    }
                if (frame >= Now.Began + CastFrames + Tail) Leave(frame);
                return;
            }
            for (int skill = Plain; skill <= Signature; skill++)
                if ((down(skill) || slid && held(skill)) && IsReady(skill, frame))
                {
                    Begin(skill, frame);
                    return;
                }
        }

        private const int SlideFrames = 8;
        private int _slidesUntil;
        private bool Slides => _slidesUntil > 0;

        private void Begin(int skill, int frame, bool signature = false)
        {
            if (signature && Now != null) Now.CutBySignature = Now.Fired;
            Leave(frame);
            if (signature) Ready = false;
            else if (skill != Charged && Rests(skill)) ColdUntil[skill] = frame + ColdFrames; // SignatureRest
            Casts.Add(Entered = Now = new Cast { Skill = skill, Loadout = Loadout, Press = LastPress[skill], Number = CastsSincePress(skill) + 1, Began = frame, IsSignature = signature });
        }

        /// <summary>What it did, to compare the screens: each press and what became of it.</summary>
        internal string Did => string.Join(" ", Casts.Where(c => !c.TakenBack).Select(c => (c.IsSignature ? "signature" : "arcana " + c.Skill) + " by " + c.Press + (c.Loadout > 1 ? " of loadout " + c.Loadout : "")).ToArray());
    }

    internal sealed class PressMoment
    {
        internal enum What { Press, Release, Blow, Ice, BriefIce, Swap, Full, HostStops, PlayerStops, LateBlow, Parry, SwapAfter, BriefBlow } // LateBlow: after the inputs of its frame have arrived, before the wizard's turn

        internal struct Event
        {
            public What Kind;
            public int Skill, Frame, Frames; // Frames: how long a game stands still
        }

        private const int Player = 1, Friend = 2, SettleFrames = 50;
        private const int FirstSeq = ushort.MaxValue - 11; // the numbers of the inputs start over right after the first event of a moment (OrdersTests.Begin)
        private static readonly string[] Buttons = InputCapture.GameplayActions;

        private struct Row { public ushort Number, Met, Applied; public uint Stunned; public ulong ByButton; public int Casting; public bool Free, Charged, Uses; }

        private static float Sec(int frame) => frame / 60f;
        private static int Ms(int frame) => frame * 1000 / 60;

        // -- one game --

        private sealed class Game
        {
            public readonly InputStreams Streams = new InputStreams();
            public readonly SmallWizard Wizard = new SmallWizard();
            public readonly StunnedInput Stuns = new StunnedInput();
            public readonly LoadoutTurn<int> Loadouts = new LoadoutTurn<int>();
            public readonly HitNews News = new HitNews();
            // of a remote wizard
            public readonly PressQueue Queue = new PressQueue();
            public readonly InputState Input = new InputState { Slot = Player, Seq = FirstSeq };
            public readonly HeldCast[] Held = new HeldCast[InputState.Skills];
            public readonly CastCount[] Counts = new CastCount[InputState.Skills]; // CastHands
            public HeldCast AfterParry;
            public ulong LastName;
            public int LastSkill = -1;
            public readonly OwedCast[] Owed = new OwedCast[InputState.Skills];
            public readonly NeverCast Never = new NeverCast();
            public int Told; // casts of the held arcana, by its release that has arrived. 0 = it is down
            public string? Fault;
            // guests
            public readonly StreamOrder Order = new StreamOrder();
            public readonly OutlastedBlows<WizardHit> Outlasted = new OutlastedBlows<WizardHit>(4);
            public readonly SpentMeter Meter = new SpentMeter();
            public readonly CopiedCast Copy = new CopiedCast();
            public readonly ToldHands Hands = new ToldHands(); // what the player's screen has cast
            public readonly List<byte[]> Hits = new List<byte[]>();
            public Row? State;
            public bool HostFree, HostMayUse, HostIsElsewhere; // the last: a guest
            public int HostCasting = -1;
            public int FilledIn = -1;
            public ushort Seq = FirstSeq; // of the own input
            private readonly InputState _sent = new InputState();
            /// <summary>The own input of the next frame, with nothing down. One object for all frames: hundreds of thousands of orders have some seventy frames each.</summary>
            public InputState Next(int slot)
            {
                _sent.HeldButtons.Clear();
                _sent.PressedButtons.Clear();
                _sent.ReleasedButtons.Clear();
                _sent.Slot = (byte)slot;
                _sent.Seq = Seq = Numbers.After(Seq);
                return _sent;
            }
            public int StopsFrom = int.MaxValue, StopsFor;
            public Func<int, bool>? Down, IsHeld; // RemoteWizard
            public Func<bool>? Begins;
            public bool Stands(int frame) => frame >= StopsFrom && frame < StopsFrom + StopsFor;
        }

        private readonly Game _own = new Game(), _host = new Game(), _friend = new Game();
        private readonly OwnPresses _presses = new OwnPresses();
        private readonly SignatureStart _start = new SignatureStart();
        private readonly bool[] _owed = new bool[InputState.Skills];
        private readonly List<OwnPresses.Press> _new = new List<OwnPresses.Press>();
        private readonly HashSet<int> _held = new HashSet<int>(); // the player's fingers
        private readonly HashSet<int> _waiting = new HashSet<int>(); // OwnPresses.MustWait, in this frame
        private readonly HashSet<int> _down = new HashSet<int>(), _up = new HashSet<int>(); // since the last frame of the player's game
        private readonly Taker _hostTaker, _friendTaker;
        private readonly Orders _way;
        private readonly Wire _toHost = new Wire("input to the host"), _toFriend = new Wire("input to the friend"), _toOwn = new Wire("answer"),
            _back = new Wire("friend's input"), _stateOwn = new Wire("state to the player"), _stateFriend = new Wire("state to the friend"),
            _hitOwn = new Wire("blow to the player"), _hitFriend = new Wire("blow to the friend"),
            _swapHost = new Wire("loadout to the host", reliable: true), _swapFriend = new Wire("loadout to the friend", reliable: true);
        private readonly Wire[] _wires;
        private readonly Event[] _events;
        private readonly int _from, _to; // the frames whose messages may fare badly
        private int _frame, _blow;
        private bool _met, _metStunned, _ignored;
        private ushort _metInput, _number, _lastBlow;
        private int _blowAt = -1000;
        private ulong _word;

        private PressMoment(Orders way, Event[] events, int before, int after, int tail, int walks)
        {
            _way = way;
            _own.Wizard.Tail = tail;
            _host.Wizard.Tail = (walks & 1) != 0 ? 0 : tail;
            _friend.Wizard.Tail = (walks & 2) != 0 ? 0 : tail;
            _hostTaker = new Taker(this, _host);
            _friendTaker = new Taker(this, _friend);
            _wires = new[] { _toHost, _toFriend, _toOwn, _back, _stateOwn, _stateFriend, _hitOwn, _hitFriend, _swapHost, _swapFriend };
            _events = events;
            _from = events[0].Frame - before;
            _to = events[events.Length - 1].Frame + after;
            if (events.Any(e => e.Skill == SmallWizard.Charged)) // what a held button does hangs on it
                _toHost.BeforeWizards = _toFriend.BeforeWizards = way.Any("input arrives", "before the mod's turn", "before the wizards'") == 1;
        }

        private bool Asks => _frame >= _from && _frame <= _to;

        /// <summary>Plays it to the end, and says what is wrong then.</summary>
        /// <param name="tail">SmallWizard.Tail.</param>
        /// <param name="walks">1: the host's wizard walks out of its cast at once, for the word that the stick was let go is lost. 2: the friend's copy.</param>
        /// <param name="dashes">SmallWizard.Dashes.</param>
        internal static string? Play(Orders way, Event[] events, int before = 0, int after = 3, int tail = 0, int walks = 0, bool dashes = false)
        {
            var moment = new PressMoment(way, events, before, after, tail, walks);
            foreach (var game in new[] { moment._own, moment._host, moment._friend }) game.Wizard.Dashes = dashes;
            return moment.Run();
        }

        private string? Run()
        {
            int last = _events[_events.Length - 1].Frame + _events.Max(e => e.Frames) + SettleFrames + _own.Wizard.Tail;
            for (_frame = 0; _frame < last; _frame++)
            {
                foreach (var one in _events) if (one.Frame == _frame) Happens(one);
                Arrive(0);
                foreach (var one in _events) if (one.Frame == _frame && one.Kind == What.LateBlow) Strike(false);
                if (!_own.Stands(_frame)) OwnWizard();
                if (!_host.Stands(_frame)) HostWizard();
                CopyWizard();
                Arrive(1);
                if (!_own.Stands(_frame)) OwnMod();
                if (!_host.Stands(_frame)) HostMod();
                FriendMod();
            }
            return Wrong();
        }

        private void Arrive(int half)
        {
            foreach (var wire in _wires) wire.Arrive(2 * _frame + half);
        }

        private void Happens(Event one)
        {
            switch (one.Kind)
            {
                case What.Press: _held.Add(one.Skill); _down.Add(one.Skill); break;
                case What.Release: _held.Remove(one.Skill); _up.Add(one.Skill); break;
                case What.Full: _host.Wizard.Ready = true; break;
                case What.HostStops: _host.StopsFrom = _frame; _host.StopsFor = one.Frames; break;
                case What.PlayerStops: _own.StopsFrom = _frame; _own.StopsFor = one.Frames; break;
                case What.Blow: Strike(false); break;
                case What.BriefBlow: Strike(false, lasts: BriefFrames); break;
                case What.Ice: Strike(true); break;
                case What.Parry: Strike(false, true); break;
                case What.BriefIce: _iceLasts = 1; _pressAtIce = one.Skill; Strike(true); break; // runs had ice of 22 ms
                case What.Swap: // PlayerConfigSync, by way of the host
                    Swap(_own.Seq);
                    break;
            }
        }

        private void Swap(ushort after)
        {
            int number = ++_own.Wizard.Loadout;
            _swapHost.Send(_way, _frame, Asks, () =>
            {
                HearLoadout(_host, number, after);
                _swapFriend.Send(_way, _frame, Asks, () => HearLoadout(_friend, number, after));
            });
        }

        private void HearLoadout(Game game, int number, ushort after)
        {
            if (game.Loadouts.Comes(number, after, Ms(_frame))) game.Wizard.Loadout = number;
        }

        private void WearInTurn(Game game) // PlayerConfigSync
        {
            game.Loadouts.Sees(game.Queue.SawPressesTo(game.Input.Seq));
            if (game.Loadouts.Next(Ms(_frame), out int number)) game.Wizard.Loadout = number;
        }

        private int _pressAtIce = -1; // BriefIce: the button that the player presses in the frame in which the ice begins on the own screen
        private int _iceLasts = SmallWizard.StunFrames;

        private readonly Dictionary<int, int> _stunLasts = new Dictionary<int, int>(); // by the number of the blow
        internal const int BriefFrames = 2; // a stun of 34 ms in versus-match

        private void Strike(bool ice, bool parry = false, int lasts = SmallWizard.StunFrames) // WizardHitSync.TakeDamageFinalizer
        {
            var wizard = _host.Wizard;
            var hit = new WizardHit { Slot = Player, Flags = ice ? HitFlags.None : parry ? HitFlags.Guarded | HitFlags.Parried : HitFlags.Stunned, Effects = ice ? HitOutcome.Freeze : HitOutcome.None, Damage = ++_blow, Met = _host.Queue.Met(_host.Input.Seq) };
            if (wizard.Now is SmallWizard.Cast cut)
            {
                hit.Cut = (byte)cut.Skill;
                hit.Press = cut.Press;
                hit.Cast = (byte)cut.Number;
            }
            if (parry)
            {
                wizard.Parry(_frame);
                _host.AfterParry = default(HeldCast);
            }
            else if (ice) wizard.Freeze(_blow, _frame, _iceLasts);
            else
            {
                _stunLasts[_blow] = lasts;
                wizard.Stun(_blow, _frame, lasts);
            }
            if (!ice && !parry && !_met && BeginsSignature(_host) && EndsItsStun(wizard, RemoteHeld(_host, SmallWizard.Signature))) hit.Effects |= HitOutcome.SignatureFollows; // PlayerStateSync.SignatureFollows
            byte[] message = _host.News.Add(hit, Sec(_frame));
            SendHit(message);
            if (!HitNews.Stops(hit)) return;
            _lastBlow = hit.Number;
            _blowAt = _frame;
        }

        private void SendHit(byte[] message)
        {
            _hitOwn.Send(_way, _frame, Asks, () => _own.Hits.Add(message));
            _hitFriend.Send(_way, _frame, Asks, () => _friend.Hits.Add(message));
        }

        // -- the player's game --

        private void OwnWizard() // OwnActionPrediction.BeforeButtons, AfterButtons
        {
            var w = _own.Wizard;
            if (_pressAtIce >= 0 && w.Queued == "Frozen")
            {
                _held.Add(_pressAtIce);
                _down.Add(_pressAtIce);
                _pressAtIce = -1;
            }
            bool metStun = StunnedInput.MeetsStun(w.State, w.Queued), wasFree = w.Free && !metStun;
            var before = w.Now;
            ushort next = Numbers.After(_own.Seq);
            _new.Clear();
            foreach (int skill in _up) _presses.Released(skill, Sec(_frame), next);
            foreach (int skill in _down)
            {
                _presses.Pressed(skill);
                w.LastPress[skill] = next;
                bool signs = w.Ready && skill == SmallWizard.Signature;
                bool waits = (!metStun || signs) && _presses.MustWait(skill, _own.Stuns, w.Stunned, Sec(_frame), !signs ? -1 : w.Dashes ? 1 << SmallWizard.Plain : 0);
                if (waits) _waiting.Add(skill);
                _new.Add(new OwnPresses.Press { Skill = skill, Seq = next, At = Sec(_frame), Waits = waits, Signs = signs && (waits || w.Dashes && w.Casting == SmallWizard.Plain) });
            }
            bool Hides(int skill) => _waiting.Contains(skill) || _presses.Hides(skill);
            int again = _presses.Repeating;
            if (again >= 0) w.LastPress[again] = _presses.RepeatedSeq;
            w.Update(_frame, s => _down.Contains(s) && !Hides(s) || _presses.IsDown(s), s => _held.Contains(s) && !Hides(s) || _presses.IsHeld(s), () => true, true, () =>
            {
                // OwnActionPrediction.OwnBegins, AttackDice.LastPress
                if (_presses.IsDown(SmallWizard.Signature)) return _presses.RepeatedSigns;
                _start.Begins(SmallWizard.Signature, _down.Contains(SmallWizard.Signature), w.LastPress[SmallWizard.Signature], w.CastsSincePress(SmallWizard.Signature));
                if (_start.Skill >= 0) w.LastPress[SmallWizard.Signature] = next;
                return true;
            });
            if (_start.Skill >= 0) _new.Add(new OwnPresses.Press { Skill = _start.Skill, Seq = next, At = Sec(_frame) });
            if (again >= 0 && w.Entered != null && w.Entered.Skill == again) _presses.RepeatWorked();
            else if (again >= 0 && !_presses.RepeatedCold && !metStun && before != null && before.Skill != again && w.Now == before) _presses.RepeatMetCast();
            if (w.Entered != null) // OwnActionPrediction.HeldPress
            {
                var held = w.Entered;
                bool first = held.Number == 1 && held.Press != 0 && (short)(_own.Seq - held.Press) >= 0 && again != held.Skill
                    && (_own.Stuns.HostIsStunned(_own.HostFree) || !_own.Stuns.Refuses(held.Press, held.Skill));
                _presses.Began(held.Skill, first ? held.Press : (ushort)0, Sec(_frame));
            }
            for (int i = _new.Count - 1; i >= 0; i--)
            {
                var press = _new[i];
                if (press.Waits) continue;
                press.Cast = w.Entered != null && w.Entered.Skill == press.Skill;
                float rest = Sec(w.ColdUntil[press.Skill] - _frame);
                press.InCast = !press.Cast && !metStun && before != null && before.Skill != press.Skill && w.Now == before;
                press.Cold = press.InCast || !press.Cast && !metStun && wasFree && w.Free && rest > 0f && rest <= OwnPresses.ColdSec;
                if (press.Cast || metStun || press.Cold) _new[i] = press;
                else _new.RemoveAt(i);
            }
        }

        private void OwnMod()
        {
            var w = _own.Wizard;
            _presses.FrameOver(Sec(_frame));
            var input = _own.Next(Player); // each field that is set here is set in every frame
            input.Blow = _own.News.LastBlow(Player);
            input.Loadout = (byte)(_down.Count > 0 ? w.Entered?.Loadout ?? w.Loadout : 0); // PlayerConfigSync.NumberForPress
            foreach (var one in _events) if (one.Frame == _frame && one.Kind == What.SwapAfter) Swap(input.Seq);
            foreach (int skill in _held) input.HeldButtons.Add(Buttons[skill]);
            if (_start.Skill >= 0) _down.Add(_start.Skill);
            foreach (int skill in _down) input.PressedButtons.Add(Buttons[skill]);
            foreach (int skill in _up) input.ReleasedButtons.Add(Buttons[skill]);
            byte ofPress = 0; // NetManager.SendInput, WhatPressDid
            bool signs = w.Entered != null && w.Entered.IsSignature || _new.Exists(p => p.Signs); // SignsLater
            if (_down.Count > 0)
            {
                ofPress = (byte)InputState.CastByPress(w.CastsSincePress(signs ? SmallWizard.Signature : _down.Min()) > 0, 0);
                if (_new.Exists(p => p.Signs && !p.Waits)) ofPress = InputState.ToSign(SmallWizard.Signature); // SignsAfterTheDash
                else if (signs) ofPress = InputState.Signed(0, ofPress, SmallWizard.Signature);
            }
            _start.Sent(input.Seq, signs && _down.Count > 0 ? SmallWizard.Signature : -1);
            _start.Over();
            input.Casts = _up.Count > 0 ? (byte)w.CastsSincePress(_up.Min()) : ofPress;
            input.Beside = _up.Count > 0 ? ofPress : (byte)0;
            if (w.Entered != null) _word = _own.Counts[w.Entered.Skill].Next(w.Entered.Skill, w.Entered.Press, input.Blow); // CastHands
            input.Hand = _word;
            _down.Clear();
            _up.Clear();
            byte[] message = _own.Streams.Pack(0, input, false);
            _toHost.Send(_way, _frame, Asks, () => HostHears(message));
            _waiting.Clear();
            foreach (var press in _new) _presses.Add(press);
            _new.Clear();

            TakeHits(_own, own: true);
            if (_own.State is Row row)
            {
                _own.State = null;
                Hear(_own, row, _own.Seq);
                EndLaterCasts(_own, row, _own.Seq);
                _presses.HostCasts(row.Met, row.Casting, Sec(_frame));
            }
            Answer();
        }

        private void Answer() // OwnActionPrediction.AnswerPresses
        {
            var w = _own.Wizard;
            int ready = 0;
            if (_presses.WaitsForCooldown)
                for (int skill = SmallWizard.Plain; skill <= SmallWizard.Signature; skill++)
                    if (w.IsReady(skill, _frame) && w.CanBegin(skill, _frame)
                        || _presses.WaitsToSign(skill) && w.Ready && !(w.Dashes && w.Casting == SmallWizard.Plain)) ready |= 1 << skill;
            OwnPresses.Step step;
            while ((step = _presses.Next(_own.Stuns, _own.Seq, w.Stunned, Sec(_frame), out var press, ready)) != OwnPresses.Step.None)
            {
                if (step == OwnPresses.Step.GiveBack)
                {
                    _owed[press.Skill] = true;
                    TakeBack(w, press.Skill, press.Seq);
                    StunAfterAll(_own, press.Skill, press.Seq);
                }
                else if (step == OwnPresses.Step.Pay) Pay(w, press.Skill);
                else if (step == OwnPresses.Step.EndStunAndRepeat) w.Stunned = w.Iced = false;
            }
            for (int skill = 0; skill < _owed.Length; skill++)
                if (_owed[skill] && w.Casting != skill)
                {
                    _owed[skill] = false;
                    w.ColdUntil[skill] = 0;
                }
        }

        private void EndLaterCasts(Game game, Row row, ushort inputHere) // PlayerStateSync.EndLaterCasts
        {
            var w = game.Wizard;
            for (int skill = SmallWizard.Plain; skill <= SmallWizard.Signature; skill++)
            {
                ushort press = w.LastPress[skill];
                bool refused = press != 0 && game.Stuns.Refuses(press, skill);
                ushort none = game.Never.Look(skill, press, w.CastsSincePress(skill), refused, row.Casting == skill, row.Free, row.Met, w.Casting == skill, inputHere);
                if (none != 0) TakeBack(w, skill, none);
            }
        }

        private static void TakeBack(SmallWizard w, int skill, ushort press)
        {
            foreach (var cast in w.Casts) if (cast.Skill == skill && cast.Press == press) cast.TakenBack = true;
        }

        private void Pay(SmallWizard w, int skill)
        {
            if (skill != SmallWizard.Charged && w.IsReady(skill, _frame) && w.Rests(skill)) w.ColdUntil[skill] = _frame + SmallWizard.ColdFrames;
        }

        private void StunAfterAll(Game game, int skill, ushort press) // WizardHitSync
        {
            var hit = game.Outlasted.Refused(Player, skill, press);
            if (hit != null && game.Wizard.Casting == skill) game.Wizard.Stun(hit.Damage, _frame, _stunLasts[hit.Damage]);
        }

        // -- both guests: WizardHitSync.GuestReceive, PlayerStateSync.ClientApply --

        private void TakeHits(Game game, bool own)
        {
            var w = game.Wizard;
            foreach (byte[] message in game.Hits)
            {
                var hit = WizardHitWire.Read(message);
                if (!game.News.IsNew(hit.Number)) continue;
                bool newest = game.News.StillHolds(hit), stuns = newest, ice = (hit.Effects & HitOutcome.Freeze) != 0;
                if ((hit.Flags & HitFlags.Parried) != 0)
                {
                    if (!newest) continue;
                    w.Parry(_frame);
                    game.AfterParry = default(HeldCast);
                    continue;
                }
                bool cut = hit.Cut != WizardHit.NoCast && w.Casting == hit.Cut && w.Now!.Press == hit.Press;
                if (newest && game.Stuns.IsOver(hit.Met) && !cut) continue;
                if (newest && w.Now != null && w.Now.IsSignature && !game.Stuns.Refuses(w.Now.Press, w.Now.Skill)
                    && StunnedInput.SignatureOutlasts(true, w.Now.Press, hit.Met, ice, cut, (hit.Effects & HitOutcome.SignatureFollows) != 0))
                {
                    game.Outlasted.Keep(Player, hit, w.Now.Skill, w.Now.Press);
                    stuns = false;
                }
                if (stuns && ice) w.Freeze(hit.Damage, _frame, _iceLasts);
                else if (stuns) w.Stun(hit.Damage, _frame, _stunLasts[hit.Damage]);
                game.Stuns.Hit(hit.Met);
                if (hit.Cut != WizardHit.NoCast && !own && w.ColdUntil[hit.Cut] - _frame <= PressQueue.ColdMs * 60 / 1000)
                {
                    w.ColdUntil[hit.Cut] = 0;
                    if (!(hit.Cut == SmallWizard.Signature && _host.Wizard.Casts.Any(c => c.Press == hit.Press && c.IsSignature))) Pay(w, hit.Cut);
                }
            }
            game.Hits.Clear();
        }

        private void Hear(Game game, Row row, ushort newest)
        {
            var w = game.Wizard;
            game.Stuns.Hear(row.Met, row.Stunned, row.ByButton);
            game.HostFree = row.Free;
            game.HostCasting = row.Casting;
            game.HostIsElsewhere = true;
            if (game.Stuns.EndsWithHost(row.Free)) w.Stunned = w.Iced = false;
            if (game.Outlasted.Holds(Player)) game.Outlasted.Hear(Player, row.Casting, w.Casting, w.Now?.Press ?? 0);
            if (game == _friend) FollowHost(row);
            // OwnActionPrediction.ApplyCharge
            game.HostMayUse = row.Charged || row.Casting >= 0;
            bool old = game.Meter.IsOld(w.Ready, newest, row.Applied);
            if (game.Meter.MissedFull(row.Uses, w.Ready) && game == _friend && w.Casting != SmallWizard.Signature)
            {
                w.Ready = true;
                game.Meter.FilledForUse();
                game.FilledIn = _frame;
                return;
            }
            if (old) return;
            bool mistaken = game.Meter.IsMistaken(w.Ready, row.Charged, Sec(_frame));
            if (w.Ready && !row.Charged)
            {
                if (!mistaken) return;
                w.Ready = false;
            }
            if (!row.Charged && !w.Ready && game.FilledIn == _frame) return;
            if (row.Charged) w.Ready = true;
            game.Meter.Took(w.Ready ? 100f : 0f, row.Applied);
            if (w.Ready) game.FilledIn = _frame;
        }

        // -- the host's game --

        private void HostHears(byte[] data) // NetManager, InputState
        {
            var news = _host.Streams.Take(data, Player, out var state);
            if (news == null) return;
            _host.Queue.Heard(Ms(_frame), state.Seq);
            ushort blow = _lastBlow != 0 && Ms(_frame - _blowAt) < 300 ? _lastBlow : (ushort)0;
            byte[] forward = _host.Streams.Forward(Friend, state, news, blow, _host.Wizard.Ready);
            _toFriend.Send(_way, _frame, Asks, () => FriendHears(forward));
            Queue(_host, state, news);
        }

        private void Queue(Game game, InputState state, List<InputStreams.Edge> news)
        {
            game.Hands.Hear(state.Hand, Ms(_frame), state.Seq);
            game.Queue.Move(game.Input, state, news);
            game.Queue.Add(news, Ms(_frame));
            foreach (var edge in news)
                if ((edge.Pressed & 1 << SmallWizard.Charged) != 0) game.Told = 0;
                else if ((edge.Released & 1 << SmallWizard.Charged) != 0) game.Told = edge.Casts;
            game.Queue.Hold(game.Input, state.HeldButtons);
        }

        private bool RemoteHeld(Game game, int skill) // PlayerStateSync.RepeatWaits, NetManager.OwesCast
        {
            string button = Buttons[skill];
            var w = game.Wizard;
            if (SignatureWaits(game, skill)) return false;
            bool waits = skill == SmallWizard.Charged && w.Casting == skill && w.CastsSincePress(skill) > 0
                && (game.Queue.IsSilent(Ms(_frame)) || game.Queue.ReleaseWaits(button));
            if (game.Input.HeldButtons.Contains(button) && !game.Queue.LeftOut(skill) && !waits) return !HeldWaits(game, skill);
            if (game.Input.PressedButtons.Contains(button) && game.Queue.RepeatsNow(skill)) return true;
            if (skill == SmallWizard.Signature && game.Input.PressedButtons.Contains(button) && BeginsSignature(game)) return true; // NetManager.TapsSignature
            if (StaysDown(game, skill)) return true;
            int owed = game.Queue.CastsOwed(skill, Ms(_frame)), begun = w.CastsSincePress(skill);
            if (owed < 2 || w.Casting != skill || begun == 0) return false;
            InARow(game, skill, out int here, out int there);
            return PressQueue.IsOwed(here, there);
        }

        private bool StaysDown(Game game, int skill) => // HeldCasts
            game.Wizard.Now != null && game.Wizard.Casting != skill && !game.Queue.LeftOut(skill) && (game.Wizard.CastsSincePress(skill) > 0 || game.Queue.NothingYet(skill)) && game.Wizard.IsReady(skill, _frame)
            && NextIsTold(game, skill);

        private ushort BlowOf(Game game) => game == _host ? _lastBlow : game.News.LastBlow(Player);

        private void InARow(Game game, int skill, out int here, out int there) // CastHands
        {
            ushort press = game.Queue.LastPress(skill), blow = BlowOf(game);
            here = game.Counts[skill].Since(press, blow);
            there = game.Hands.LastInARow(skill, press, blow, here);
            if (there < 0 && game.Wizard.CastsSincePress(skill) > here) there = 0;
        }

        private bool ParryMayEnd(Game game) // HeldCasts
        {
            for (int skill = SmallWizard.Plain; skill <= SmallWizard.Signature; skill++)
            {
                if (!game.Input.HeldButtons.Contains(Buttons[skill]) || !game.Wizard.IsReady(skill, _frame)) continue;
                game.AfterParry.Waits(game.Queue.LastPress(skill), NextIsTold(game, skill), Sec(_frame), out bool waits);
                return !waits;
            }
            return true;
        }

        private void RemoteWizard(Game game, Func<bool> mayEnd, bool signatureAllowed)
        {
            game.Wizard.Update(_frame, game.Down ??= s => game.Input.PressedButtons.Contains(Buttons[s]) && !SignatureWaits(game, s), game.IsHeld ??= s => RemoteHeld(game, s), game.Wizard.Parries ? () => ParryMayEnd(game) : mayEnd, signatureAllowed, game.Begins ??= () => BeginsSignature(game));
            if (game.Wizard.Entered is SmallWizard.Cast entered) // CastHands.Begins
            {
                ref var count = ref game.Counts[entered.Skill];
                ushort blow = BlowOf(game);
                int number = game.LastSkill == entered.Skill ? 0 : game.Hands.NumberAfter(game.LastName, entered.Skill, entered.Press, blow, count.Since(entered.Press, blow) + 1);
                if (number > 0) count.GoOnAt(entered.Press, blow, number);
                game.LastName = count.Next(entered.Skill, entered.Press, blow);
                game.LastSkill = entered.Skill;
            }
            // It can be taken back in the same frame, but its sound and its first picture were there.
            if (game.Wizard.Entered is SmallWizard.Cast cast && cast.Skill == SmallWizard.Charged && cast.Number > 1 && game.Told > 0 && cast.Number > game.Told)
                game.Fault = $"cast {cast.Number} begins in frame {_frame} although the release after {game.Told} is there";
        }

        private bool BeginsSignature(Game game) => // OwnActionPrediction.MayBeginSignature
            SignatureStart.CopyBegins(game.Queue.WasSignature(SmallWizard.Signature), game.Input.PressedButtons.Contains(Buttons[SmallWizard.Signature]), !game.HostIsElsewhere || game.HostMayUse) && game.Wizard.CastsSincePress(SmallWizard.Signature) == 0;

        private bool SignatureWaits(Game game, int skill) => game.HostIsElsewhere && // HeldCasts.Waits
            ToldSignature.Waits(game.Queue.IsToSign(skill), game.Wizard.CastsSincePress(skill), NextIsTold(game, skill));

        private readonly ToldSignature _told = new ToldSignature(); // PlayerStateSync.SignWithHost

        private bool SignWithHost(Row row)
        {
            var w = _friend.Wizard;
            var queue = _friend.Queue;
            if (row.Casting >= 0 && queue.WasToSign(row.Casting) && (short)(row.Met - queue.LastPress(row.Casting)) >= 0)
            {
                queue.SignedThere(row.Casting);
                _told.HostCasts(row.Casting, queue.LastPress(row.Casting), Sec(_frame));
            }
            int skill = _told.Skill;
            if (skill < 0 || !_told.Comes(queue.LastPress(skill), w.CastsSincePress(skill), !w.Stunned && w.Queued == "" && !(w.Dashes && w.Casting == SmallWizard.Plain), Sec(_frame))) return false;
            queue.Repeat(_friend.Input, skill);
            FillForUse(_friend);
            return true;
        }

        private bool IsOpen(Game game, int skill) => // HeldCasts
            !game.Queue.LeftOut(skill) && (game.Wizard.CastsSincePress(skill) > 0 || game.Queue.NothingYet(skill)) && game.Wizard.Casting != skill && _frame >= game.Wizard.ColdUntil[skill];

        private bool NextIsTold(Game game, int skill) => // CastHands
            game.Hands.Of(NextName(game, skill), game.Queue.LastPress(skill), Ms(_frame), out _, out _);

        private ulong NextName(Game game, int skill)
        {
            var count = game.Counts[skill]; // a copy
            return count.Next(skill, game.Queue.LastPress(skill), BlowOf(game));
        }

        private bool HeldWaits(Game game, int skill) // HeldCasts.Waits
        {
            if (game.Wizard.Free || game.Wizard.Stunned || !IsOpen(game, skill)) return false;
            game.Held[skill].Waits(game.Queue.LastPress(skill), NextIsTold(game, skill), Sec(_frame), out bool waits, game.Wizard.CastsSincePress(skill));
            return waits;
        }

        private void MakeUpAfterCast(Game game, int skill) // HeldCasts
        {
            var w = game.Wizard;
            ushort press = game.Queue.LastPress(skill);
            int made = w.CastsSincePress(skill);
            if (press == 0 || w.Stunned || w.Parries || game.Queue.LeftOut(skill) || game.Queue.WasSignature(skill) || !OwedCast.CanBeOwed(made, false, w.Casting == skill)) game.Owed[skill].Over();
            else if (w.Now != null && (w.Casting == skill || made > 0 || game.Queue.NothingYet(skill))) game.Owed[skill].Meets(press, Sec(_frame));
            else if (w.Queued == "" && w.IsReady(skill, _frame) && (made > 0 ? NextIsTold(game, skill) : !game.Queue.NothingYet(skill) || NextIsTold(game, skill)) && game.Owed[skill].Comes(press, Sec(_frame)))
                game.Queue.Repeat(game.Input, skill);
        }

        private void MakeUp(Game game) // HeldCasts
        {
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                MakeUpAfterCast(game, skill);
                if (!game.Held[skill].IsOpen(Sec(_frame)) || !game.Wizard.CanBegin(skill, _frame) || game.Queue.LastPress(skill) != game.Held[skill].Press || !IsOpen(game, skill) || !NextIsTold(game, skill)) continue;
                game.Held[skill].Done();
                game.Queue.Repeat(game.Input, skill);
            }
        }

        private bool EndsItsStun(SmallWizard w, bool held) => StunnedInput.SignatureEndsIt(w.State, w.Queued, w.Ready, held, false, 100, false);

        private bool _wasStunned;
        private readonly UnansweredPress[] _unanswered = Enumerable.Range(0, InputState.Skills).Select(_ => new UnansweredPress()).ToArray();

        private void HostWizard() // PlayerStateSync.MeetInput
        {
            var w = _host.Wizard;
            SeePresses(_host);
            _met = true;
            bool stunned = StunnedInput.TakesNoPress(w.State, w.Queued) && !(BeginsSignature(_host) && EndsItsStun(w, RemoteHeld(_host, SmallWizard.Signature)));
            if (stunned && !_wasStunned) // HeldCasts.StunBegins
            {
                int counts = 0, nothing = 0, letGo = 0;
                var presses = new ushort[InputState.Skills];
                for (int skill = SmallWizard.Plain; skill <= SmallWizard.Signature; skill++)
                {
                    ushort press = presses[skill] = _host.Queue.LeftOut(skill) ? (ushort)0 : _host.Queue.LastPress(skill);
                    if (press == 0) continue;
                    if (!RemoteHeld(_host, skill)) letGo |= 1 << skill;
                    if (StunnedInput.SomethingComesOf(false, skill == SmallWizard.Signature && w.Ready, RemoteHeld(_host, skill), w.Casts.Count(c => c.Skill == skill && c.Press == press))) counts |= 1 << skill;
                    else
                    {
                        nothing |= 1 << skill;
                        if (_host.Held[skill].Press == press) _host.Held[skill].Done();
                    }
                }
                _host.Stuns.StunBegins(presses, counts, nothing, letGo);
            }
            _wasStunned = stunned;
            for (int skill = SmallWizard.Plain; skill <= SmallWizard.Signature; skill++) // RefusedPresses
            {
                string button = Buttons[skill];
                bool down = _host.Input.HeldButtons.Contains(button) || _host.Input.PressedButtons.Contains(button); // NetManager.IsButtonDown. Not RemoteHeld: asking that moves the hold on (HeldCast.Waits)
                if (_unanswered[skill].SaysAgain(_host.Queue.LastPress(skill), stunned || _ignored, w.CastsSincePress(skill), down))
                    _host.Stuns.BeganNothingHere(_host.Queue.LastPress(skill), skill, true);
                if (_unanswered[skill].BeganNothing(_host.Queue.LastPress(skill), _host.Queue.WasCastThere(skill), w.CastsSincePress(skill), stunned || _host.Queue.LeftOut(skill),
                    w.Free, down, Ms(_frame))) _host.Stuns.BeganNothingHere(_host.Queue.LastPress(skill), skill, !RemoteHeld(_host, skill));
            }
            _metStunned = stunned || _ignored;
            if (_metStunned) _host.Queue.MetStun(_host.Input.PressedButtons);
            _metInput = _host.Queue.Met(_host.Input.Seq);
            RemoteWizard(_host, () => true, true);
        }

        private void HostMod()
        {
            var w = _host.Wizard;
            var queue = _host.Queue;
            WearInTurn(_host);
            Flush(_host);
            EndExtraCast(_host);
            MakeUp(_host);
            if (_met) _host.Stuns.Record(_metInput, _metStunned);
            _met = false;
            var row = new Row
            {
                Number = ++_number, Met = _host.Stuns.Newest, Stunned = _host.Stuns.Stunned, ByButton = _host.Stuns.ByButton, Applied = _host.Input.Seq,
                Casting = w.Casting, Free = w.Free, Charged = w.Ready, Uses = w.Signatures % 2 == 1
            };
            _stateOwn.Send(_way, _frame, Asks, () => TakeRow(_own, row));
            _stateFriend.Send(_way, _frame, Asks, () => TakeRow(_friend, row));
            _host.News.Repeat(Sec(_frame), SendHit);
            // The host's own input, which confirms the guests'.
            var input = _host.Next(0);
            byte[] toOwn = _host.Streams.Pack(Player, input, true), toFriend = _host.Streams.Pack(Friend, input, true);
            _toOwn.Send(_way, _frame, false, () => _own.Streams.Take(toOwn, 0, out _));
            _toOwn.Send(_way, _frame, false, () => _friend.Streams.Take(toFriend, 0, out _));
        }

        private static void TakeRow(Game game, Row row)
        {
            if (game.Order.IsNewer(BitConverter.GetBytes(row.Number))) game.State = row;
        }

        private sealed class Taker : IPressTaker // as NetManager.Taker
        {
            private readonly PressMoment _all;
            private readonly Game _game;
            private SmallWizard W => _game.Wizard;
            internal Taker(PressMoment all, Game game) { _all = all; _game = game; }
            public StunnedInput.Fate FateOf(ushort seq, ushort blow, int signature) =>
                _game.Stuns.Of(seq, W.Stunned, _game.News.IsToCome(Player, blow), signature >= 0 && _game.HostCasting == signature);
            public byte Loadout => (byte)W.Loadout;
            public bool IsFallen => false; // whoever dies here has no ghost
            public bool FliesBack => false;
            public bool IsStunned => W.Stunned;
            public bool EndsItsStun(int signature) => _all.EndsItsStun(W, true);
            public ushort LastBlow => _all._lastBlow;
            public ushort RecentBlow => _all._lastBlow != 0 && Ms(_all._frame - _all._blowAt) < PressQueue.BlowMs ? _all._lastBlow : (ushort)0;
            public void Casts(int skill) { }
            public int ColdRestMs(int skill) => W.Free && !(_game.Queue.NextSigns && W.Ready) ? Math.Max(0, Ms(W.ColdUntil[skill]) - Ms(_all._frame)) : 0;
            public bool OwesShots(int shots) => false;
            public bool FireNow() => false;
            public bool IsStillToCast(int skill, int casts)
            {
                int here = W.Casts.Count(c => c.Skill == skill && c.Press == _game.Queue.LastPress(skill));
                if (here > 0 || W.Parries) _all.InARow(_game, skill, out here, out casts);
                return PressTurn.IsStillToCast(W.Casting, W.Parries, skill, here, casts);
            }
            public bool HeldIsToCome(int but, bool inTheAir) => _all.HeldIsToCome(_game, but, inTheAir);
            public bool DoesNothing(int idle, ushort seq) => idle > 0 && (W.Free
                || _game.Stuns.LeftItOut(seq, _game.HostCasting >= 0));
        }

        private void Flush(Game game) // NetManager.FlushRemoteInput
        {
            var queue = game.Queue;
            var w = game.Wizard;
            queue.StartFrame(game.Input);
            if (game == _host) _ignored = false;
            if (queue.Count == 0) return;
            if (!PressTurn.Comes(queue, game == _host ? _hostTaker : _friendTaker, game.Input, game == _host, Ms(_frame), Ms(_frame), out var fate)) return;
            bool signs = game == _friend && fate != StunnedInput.Fate.Ignored && queue.NextSigns;
            if (game == _host && fate == StunnedInput.Fate.Ignored)
            {
                _ignored = true;
                queue.NextWasCut(game.Input);
            }
            else queue.Next(game.Input, fate == StunnedInput.Fate.Ignored);
            if (signs) FillForUse(game);
            if (fate == StunnedInput.Fate.EndsStun) w.Stunned = w.Iced = false;
        }

        private void FillForUse(Game game) // OwnActionPrediction.UseWithPress
        {
            if (game.Wizard.Ready) return;
            game.Wizard.Ready = true;
            game.Meter.FilledForUse();
            game.FilledIn = _frame;
        }

        private bool HeldIsToCome(Game game, int but, bool inTheAir) // NetManager
        {
            if (but < 0) return false;
            const int dash = SmallWizard.Plain;
            if (inTheAir && game != _host && game.Wizard.Dashes && game.Queue.LeftOut(dash) && game.Wizard.Casts.Count(c => c.Skill == dash && c.Press == game.Queue.LastPress(dash)) == 0
                && game.Stuns.MayComeAfterAll(game.Queue.LastPress(dash), game.HostCasting == dash)) return true;
            for (int skill = SmallWizard.Plain; skill <= SmallWizard.Signature; skill++)
                if (skill != but && (!inTheAir || game.Wizard.Dashes && skill == SmallWizard.Plain) && game.Input.HeldButtons.Contains(Buttons[skill]) && !game.Queue.LeftOut(skill)
                    && game.Wizard.Casts.Count(c => c.Skill == skill && c.Press == game.Queue.LastPress(skill)) is var begun
                    && PressTurn.HeldIsToCome(begun, game.Held[skill].IsWaiting(game.Queue.LastPress(skill), Sec(_frame)), game.Wizard.Now != null,
                        game.Hands.Of(NextName(game, skill), game.Queue.LastPress(skill), Ms(_frame), out _, out _))) return true;
            return false;
        }

        private void EndExtraCast(Game game) // NetManager.EndExtraCasts, PlayerStateSync.EndExtraCast
        {
            var w = game.Wizard;
            if (w.Now == null || w.Now.Skill != SmallWizard.Charged || w.Now.Fired) return;
            w.LastPress[w.Now.Skill] = game.Queue.LastPress(w.Now.Skill);
            if (game.Queue.CastsOwed(w.Now.Skill, Ms(_frame)) == 0) return;
            InARow(game, w.Now.Skill, out int here, out int there);
            if (!PressQueue.IsOneTooMany(here, there)) return;
            w.Now.TakenBack = true;
            w.Leave(_frame);
        }

        // -- the friend's game --

        private void FriendHears(byte[] data)
        {
            var news = _friend.Streams.Take(data, 0, out var state);
            if (news == null) return;
            _friend.Queue.Heard(Ms(_frame), state.Seq);
            Queue(_friend, state, news);
        }

        private void CopyWizard()
        {
            SeePresses(_friend);
            RemoteWizard(_friend, () => !_friend.Stuns.StaysLonger(_friend.HostFree, Sec(_frame)), _friend.HostMayUse);
        }

        private static void SeePresses(Game game)
        {
            for (int skill = 0; skill < InputState.Skills; skill++) game.Wizard.LastPress[skill] = game.Queue.LastPress(skill);
        }

        private void FriendMod()
        {
            var w = _friend.Wizard;
            var queue = _friend.Queue;
            var input = _friend.Next(Friend);
            byte[] message = _friend.Streams.Pack(0, input, false);
            _back.Send(_way, _frame, false, () => _host.Streams.Take(message, Friend, out _));
            WearInTurn(_friend);
            Flush(_friend);
            EndExtraCast(_friend);
            MakeUp(_friend);
            TakeHits(_friend, own: false);
            if (!(_friend.State is Row row)) return;
            _friend.State = null;
            Hear(_friend, row, _friend.Input.Seq);
        }

        private void FollowHost(Row row) // PlayerStateSync.EndCastWithHost, GiveBackWithHost, CastWithHost
        {
            var w = _friend.Wizard;
            var queue = _friend.Queue;
            for (int skill = 0; skill < InputState.Skills; skill++) w.LastPress[skill] = queue.LastPress(skill);
            float now = Sec(_frame);
            EndLaterCasts(_friend, row, queue.Met(_friend.Input.Seq));
            _friend.Copy.HostCasts(row.Casting, row.Met);
            _friend.Copy.CopyCasts(w.Casting, now);
            ushort with = w.Now != null && w.CastsSincePress(w.Now.Skill) > 0 ? w.Now.Press : (ushort)0;
            bool idle = w.Now != null && queue.WasIdle(w.Now.Skill);
            if (_friend.Copy.Refused(row.Free, row.Met, with, true, now, w.Casting, idle)
                || _friend.Copy.TookAnother(w.Casting, with, idle, row.Met, row.Casting, row.Casting >= 0 && w.CastsSincePress(row.Casting) > 0, now))
            {
                w.ColdUntil[w.Now!.Skill] = 0;
                w.Now.TakenBack = true;
                w.Leave(_frame);
            }
            else
            {
                bool missed = _friend.Copy.MissedTheBlow(_friend.Stuns.HostIsStunned(row.Free), row.Met, w.Now == null ? new CastId { Skill = -1 }
                    : new CastId { Skill = w.Now.Skill, Press = queue.LastPress(w.Now.Skill), Number = (byte)w.CastsSincePress(w.Now.Skill) });
                if (_friend.Copy.IsOver(row.Free, w.Now, now) || missed) w.Leave(_frame);
            }
            for (int skill = SmallWizard.Plain; skill <= SmallWizard.Signature; skill++)
            {
                ushort press = queue.LastPress(skill);
                bool hostCasts = row.Casting == skill && !queue.LaterPressWaits(skill, row.Met);
                bool refused = _friend.Stuns.Refuses(press, skill), casts = w.Casting == skill;
                if (_friend.Copy.CastAfterAll(skill, press, refused, hostCasts) || w.CastsSincePress(skill) < 1 || queue.LeftOut(skill)) continue;
                if (CopiedCast.CutsShort(refused, false, hostCasts, casts))
                {
                    StunAfterAll(_friend, skill, press);
                    if (w.Casting == skill) w.Leave(_frame);
                    casts = false;
                }
                if (!_friend.Copy.WasRefused(skill, press, refused, hostCasts || casts)) continue;
                w.ColdUntil[skill] = 0;
                TakeBack(w, skill, press);
            }
            int casting = row.Casting;
            if (SignWithHost(row)) return;
            if (!_friend.Copy.Missed(casting, row.Met, casting < 0 ? queue.Met(_friend.Input.Seq) : queue.MetBeside(casting, queue.Met(_friend.Input.Seq), row.Met), casting < 0 ? (ushort)0 : queue.LastPress(casting),
                casting < 0 ? 0 : w.CastsSincePress(casting), casting < 0 ? w.Free : w.CanBegin(casting, _frame), now, casting >= 0 && queue.LeftOut(casting))) return;
            queue.Repeat(_friend.Input, casting);
            if (queue.WasSignature(casting)) FillForUse(_friend);
            else w.ColdUntil[casting] = 0;
        }

        // -- the rule --

        private const int LateFrames = 24; // the last repeat of a blow's news, and its way

        // How far apart the same cast may begin on two screens, in frames, each part by its cause. A wait of the queue that is not over when its reason is
        // makes a cast later than all of them allow (review of version 619: only which casts there are was compared).
        private const int OnTheWay = 2,  // sent at the end of a frame, met in the next but one
                          EndIsTold = 3, // the end of a stun or cooldown is another one here, and the host's word of it has its own way
                          Trouble = 4;   // three frames late, or lost and the three after it as well
        private int MostOff => OnTheWay + EndIsTold + Trouble * _way.Troubles
            + _events.Sum(e => e.Kind == What.HostStops || e.Kind == What.PlayerStops ? e.Frames : 0) // a game that stands
            // Two buttons are down at the end of a cast. If the word that one of them was let go is lost, its arcana goes first there, and the other one after it.
            + (_way.Troubles > 0 && TwoAreDown() ? SmallWizard.CastFrames : 0);

        private bool TwoAreDown()
        {
            var down = new HashSet<int>();
            foreach (var one in _events)
            {
                if (one.Kind == What.Press) down.Add(one.Skill);
                if (one.Kind == What.Release) down.Remove(one.Skill);
                if (down.Count > 1) return true;
            }
            return false;
        }

        private string When(string n, SmallWizard w) => n + ":" + string.Join(" ", w.Casts.Select(c => c.Skill + "@" + c.Began + "-" + c.Ended + (c.TakenBack ? "x" : "")).ToArray());
        private string? Wrong()
        {
            if ((_host.Fault ?? _friend.Fault) is string fault) return fault;
            foreach (var (name, game) in new[] { ("the player's", _own), ("the friend's", _friend) })
            {
                var w = game.Wizard;
                if (_host.Wizard.Parried.Count > 0) // one screen may have begun one more before it; after it all are the same
                {
                    if (w.Parried.Count == 0 && w.Free) continue; // all four copies of the news were lost
                    if (w.Parried.Count != _host.Wizard.Parried.Count) return $"{w.Parried.Count} parries on {name} screen";
                    int after = AfterParry(w), onHost = AfterParry(_host.Wizard);
                    if (after != onHost) return $"{after} casts after the parry on {name} screen, {onHost} on the host: " + Both(name, w);
                    if (!w.Free) return $"the wizard on {name} screen still is in {w.State}";
                    continue;
                }
                // A copy can be some frames late with a cast, and the signature then cuts off its end alone. What it fired is out.
                // A cast that a blow stopped may be missing, or end sooner or later. What ran to its end on the host does so on every screen.
                var must = _host.Wizard.Casts.Where(c => !c.TakenBack && IsWhole(c)).ToList();
                var may = _host.Wizard.Casts.Where(c => !c.TakenBack).ToList();
                var here = w.Casts.Where(c => !c.TakenBack).ToList();
                foreach (var cast in must)
                {
                    if (here.Count(c => Same(c, cast)) < must.Count(c => Same(c, cast))) return "a cast is missing: " + Both(name, w);
                    if (here.Count(c => Same(c, cast) && (IsWhole(c) || c.CutBySignature || StruckAtItsEnd(w, c, cast))) < must.Count(c => Same(c, cast))) return "a cast is cut short: " + Both(name, w);
                }
                foreach (var cast in here)
                    if (here.Count(c => Same(c, cast)) > may.Count(c => Same(c, cast))) return "a cast too many: " + Both(name, w);
                foreach (var cast in here)
                {
                    int off = may.Where(c => Same(c, cast)).Min(c => Math.Abs(cast.Began - c.Began)); // a held button can begin the same arcana twice
                    if (off > MostOff) return $"arcana {cast.Skill} begins {off} frames off on {name} screen, {MostOff} are explained: " + Both(name, w);
                }
                if (!w.Free) return $"the wizard on {name} screen still is in {w.State}";
                if (w.Ready != _host.Wizard.Ready) return $"the signature is ready: {w.Ready} on {name} screen, {_host.Wizard.Ready} on the host";
                if (game.Outlasted.Holds(Player)) return $"a blow is kept for ever on {name} screen";
                foreach (var stun in w.Stuns)
                {
                    var blow = _host.Wizard.Stuns.First(s => s.Key == stun.Key);
                    if (stun.Value - blow.Value > LateFrames) return $"blow {stun.Key} stuns {stun.Value - blow.Value} frames late on {name} screen";
                    if (w.Stuns.Count(s => s.Key == stun.Key) > 1) return $"blow {stun.Key} stuns twice on {name} screen";
                }
                for (int skill = SmallWizard.Plain; skill <= SmallWizard.Signature; skill++)
                {
                    int left = Math.Max(0, w.ColdUntil[skill] - _frame), onHost = Math.Max(0, _host.Wizard.ColdUntil[skill] - _frame);
                    if (Math.Abs(left - onHost) > LateFrames) return $"arcana {skill} has {left} frames of its cooldown left on {name} screen, {onHost} on the host: " + Both(name, w);
                }
            }
            foreach (var (name, game) in new[] { ("the host's", _host), ("the friend's", _friend) })
                if (game.Queue.Count > 0 || game.Input.HeldButtons.Count > _held.Count) return $"on {name} screen {game.Queue.Count} presses wait and {game.Input.HeldButtons.Count} buttons are down";
            if (_presses.Next(_own.Stuns, _own.Seq, false, Sec(_frame), out _) != OwnPresses.Step.None || _presses.WaitsForCooldown) return "a press of the player still waits";
            return null;
        }

        private string Both(string name, SmallWizard w) => $"[events {string.Join(",", _events.Select(e => e.Kind + "" + e.Skill + "@" + e.Frame).ToArray())}; {When("own", _own.Wizard)}; {When("host", _host.Wizard)}; {When("friend", _friend.Wizard)}] on the host \"{_host.Wizard.Did}\", on {name} screen \"{w.Did}\"";

        private static int AfterParry(SmallWizard w) => w.Casts.Skip(w.Parried[w.Parried.Count - 1]).Count(c => !c.TakenBack);
        private static bool IsWhole(SmallWizard.Cast c) => c.Ended - c.Began >= (c.Skill == SmallWizard.Charged ? SmallWizard.RepeatFrames : SmallWizard.CastFrames);
        // A dash that a copy began late, and that a blow met there in its last frames: it has fired and lacks no more than it was late. Asked in the moments with a dash only.
        // The same is so for any arcana (a press, a blow 12 frames after its release, four inputs lost), but the older orders have no blow there.
        private static bool StruckAtItsEnd(SmallWizard w, SmallWizard.Cast c, SmallWizard.Cast onHost) => w.Dashes && c.Fired && w.Stuns.Any(s => s.Value == c.Ended)
            && SmallWizard.CastFrames - (c.Ended - c.Began) <= c.Began - onHost.Began;
        private static bool Same(SmallWizard.Cast a, SmallWizard.Cast b) => a.Skill == b.Skill && a.Press == b.Press && a.Loadout == b.Loadout && a.IsSignature == b.IsSignature;
    }
}
