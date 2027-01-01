using System.Collections.Generic;
using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: presses of arcana buttons that the own wizard and the host's copy of it may have met in
    /// different states, because a hit stun begins and ends later on this screen.
    ///   - Stunned here, free there: the press is repeated here as soon as that is certain.
    ///   - Cast here, stunned there: the cast did not happen; its cooldown is given back.
    ///   - Stunned here, cast there and hit out of it at once: the stun goes on, and only the cooldown begins.
    /// The same for a cooldown that ended a moment sooner there: a press that met the rest of it here is
    /// repeated if the host's wizard casts that arcana with it. And for one in the last moment of another cast: when it reaches the host
    /// late, that cast is over there. And for whatever else an arcana asks for (MetRefusal).
    /// While nobody knows yet what became of a press in the stun, the next one of another button waits behind it (MustWait).
    /// </summary>
    internal sealed class OwnPresses
    {
        // Inputs that the host's wizard has met since a press that did nothing there either: about a second, and it will cast nothing with it any more.
        // Never by the inputs sent here. Counted so, a press that the host refused after three waits of its queue and 200 ms of way was
        // forgotten before the answer came, and stayed a cast here (review of version 619).
        internal const int Forgotten = 60;

        internal struct Press
        {
            public ushort Seq;
            public int Skill;       // number of the button
            public bool Cast;       // it worked here; else it met a stun
            public bool Cold;       // or not a stun but an arcana that was not ready (MetRefusal), or another cast
            public bool InCast;     // Cold: another cast
            public bool Waits;      // the press before it met a stun (MustWait), and it met none or is the signature: the wizard has not seen it yet
            public bool Signs;      // and it is the signature: the host has been told so, and it is that when it is repeated
            public float CastThereAt; // Cold: when the host's cast was heard of, 0 = not yet
            public Vector2 Aim;
            public byte Near;       // how close the pointer was then (PointerNear)
            public bool AimRests;   // that is only where the wizard looked
            public float At, ReleasedAt; // ReleasedAt 0: still held
            public ushort ReleasedSeq; // the input that says so
        }

        internal enum Step { None, Repeat, EndStunAndRepeat, GiveBack, Pay }

        /// <summary>
        /// The first of these presses that came after this one, 0 = none did. A press from more than nine minutes ago has a number that looks later than
        /// this one's (Numbers.Far), but it is ahead of the newest input too, and no press is.
        /// </summary>
        internal static ushort FirstAfter(ushort press, ushort newest, ushort[] others)
        {
            ushort next = 0;
            foreach (ushort other in others)
                if (other != 0 && unchecked((short)(other - press)) > 0 && unchecked((short)(newest - other)) >= 0 && (next == 0 || unchecked((short)(next - other)) > 0)) next = other;
            return next;
        }

        internal const float WaitSec = 0.5f; // no longer does a press wait for the word about the one before it: the line is dead

        /// <summary>
        /// The own wizard has just come out of its stun, and the player presses another button. A press in the last moment of that stun was made just as long ago as the host's answer
        /// takes, and the host's wizard, free sooner, casts with it. Cast here at once, the second one took its place: the player saw a Tele Strike where all others saw an Earth
        /// Dash (moments-random-fight 2026-12-30_09-21-49, 56.6 s, and 2026-12-29_19-04-59, 56.9 s). The host's order counts, so the second one waits until the first is answered; both
        /// then follow each other as they were pressed. Not a second press of the same button: that is the same cast.
        /// The signature cuts any arcana short that stands on the ground, but it does not begin in the air. Cast at once here, it left the host's wizard to dash alone and to begin it 0.23 s
        /// later in another place (moments-random-fight 2026-12-30_20-48-26, 224.5 s). So it waits as well, behind such a press only.
        /// </summary>
        /// <param name="behind">Bit n: it waits behind a press of button n.</param>
        internal bool MustWait(int skill, StunnedInput news, bool stunnedHere, float now, int behind = -1)
        {
            // The one before it was answered a frame ago and begins in this one: with both down the game takes the signature, or the arcana with the lower button, and the other was lost.
            if (Repeating >= 0 && Repeating != skill && (behind & 1 << Repeating) != 0) return true;
            for (int i = 0; i < _open.Count; i++)
            {
                var p = _open[i];
                if (p.Cast || p.Cold || now - p.At > WaitSec) continue;
                if (p.Waits || p.Skill != skill && (behind & 1 << p.Skill) != 0 && news.OfOwn(p.Seq, p.Skill, stunnedHere) == StunnedInput.Fate.Wait) return true;
            }
            return false;
        }

        /// <summary>The button is down, but its press still waits: the wizard does not feel it yet.</summary>
        internal bool Hides(int skill)
        {
            for (int i = 0; i < _open.Count; i++) if (_open[i].Waits && _open[i].Skill == skill) return true;
            return false;
        }

        internal const float ColdSec = 0.25f; // a press during a longer rest of a cooldown is not kept, nor one longer than this

        internal const float OwnCastSec = 0.5f; // the host's cast of an arcana that was cast here so short a time ago would be that cast
        internal const float OwnDashSec = 0.35f; // the same for a dash: it takes a quarter of a second and the news of its beginning a few pictures

        /// <summary>
        /// A press of an arcana that was cast here so long ago: the host's cast would be that one, so the press is not kept. A player dashed again 0.46 s after its dash, still in the slide:
        /// the host's wizard was through with that and dashed, and with 0.5 s for a dash too the own one stayed, 1.8 units away (moments-random-fight 2026-12-30_20-34-44, 61.1 s).
        /// </summary>
        internal static bool IsThatCast(bool dash, float sinceCast) => sinceCast <= (dash ? OwnDashSec : OwnCastSec);

        /// <summary>
        /// Whether a press in the middle of a cast is kept, for the host's wizard may be through with that one. same: it is of the arcana that is being cast, sinceCast
        /// seconds ago. Not of a basic one: there a press asks for the next blow, and HeldCasts answers.
        /// </summary>
        internal static bool CanMeet(bool same, bool basic, float sinceCast) => !same || !basic && sinceCast > OwnCastSec;

        /// <summary>
        /// The game refused this press although the wizard stood free: that arcana was not ready. What it asks for can end a moment later here than on the host, and then the host's
        /// wizard casts with the press and its player's own does not. So the press is kept, whatever the reason was: a root, in which no dash begins (soak-versus-4p
        /// 2026-12-29_07-31-13, 1692.7 s: the own wizard stood still and was led after the host's, 3 to 5 units), a claymore, a vortex, a vine or seekers of its own that are still
        /// about, a buff that still lasts, charges that are not back yet. All that the game's arcana ask for is in coverage/refusals.tsv. How long it goes on here does not
        /// count: while the host's wizard is refused too it casts nothing, and the press is forgotten.
        /// </summary>
        /// <param name="free">Before the press and after it. In a cast, a slide or a stun other rules hold.</param>
        /// <param name="rest">Of its cooldown (s), 0 = none. Of a long one the host's cannot be through. A dash begins during its cooldown too, so it was refused for something else.</param>
        /// <param name="sinceCast">Since this arcana was cast here (s): the host's cast could still be that one.</param>
        internal static bool MetRefusal(bool free, bool ready, bool dash, float rest, float sinceCast) =>
            free && !ready && (rest > 0f && !dash ? rest <= ColdSec : sinceCast > OwnCastSec);

        private readonly List<Press> _open = new List<Press>();
        private int _hostCasts = -1; // the button whose arcana the host's wizard was casting at the last news
        private float _delay; // how much later than pressed the last one was repeated

        private Press _repeated;
        private bool _down, _held, _up, _worked;
        private float _holdUntil;

        // The repeated press met another cast, mostly the dash before it, and so it counts only if its button is still down as that is over. That dash began late here, and the
        // player lets go by the time of the press: held for 0.5 s, the ball was let go 25 ms before the end of a dash that had come 150 ms late, and no screen had it (stun-edge
        // 2026-12-30_19-21-31, 56.9 s). So the button goes up as much later as the press was repeated: held for as long as it was, no longer. Only until that cast begins, or a
        // stun: whoever charges an arcana lets it go by the finger, and all copies go by this wizard then (HoldTells).
        private float _repeatedLate; // how much later; _delay is 0 again as soon as nothing is open, in the same frame
        private float _late;     // the same, once it has met that cast with its button down
        private bool _stretched; // the button is up by now, and is held for that rest

        internal void Add(Press press)
        {
            // The player has gone on; an older press would now come after this one.
            // But not one of another button that met a cast: the host's wizard can have begun with it as that cast ended, for its release was lost. It is
            // only repeated when that is heard (OrdersTests).
            if (press.Cast) _open.RemoveAll(p => !p.Cast && (!p.InCast || p.Skill == press.Skill));
            _open.Add(press);
        }

        /// <summary>The own wizard has begun this arcana. One that is held casts as soon as the cast before it can be cut short: that was its answer.</summary>
        /// <param name="held">The number of an earlier press with which this is the first cast. The host's wizard may never come to it: a blow in the cast before it
        /// (StunnedInput.StunBegins). 0: it is a cast by a press of this frame, which is added by itself, or a later one, or the host has refused that press by now.</param>
        internal void Began(int skill, ushort held = 0, float now = 0f)
        {
            for (int i = _open.Count - 1; i >= 0; i--)
                if (!_open[i].Cast && _open[i].Cold && _open[i].Skill == skill) _open.RemoveAt(i);
            if (_repeated.Skill == skill) LetGo();
            if (held != 0 && !_open.Exists(p => p.Cast && p.Skill == skill && p.Seq == held)) _open.Insert(0, new Press { Seq = held, Skill = skill, Cast = true, At = now });
        }

        /// <summary>The player presses a button: from here on the real one counts.</summary>
        internal void Pressed(int skill)
        {
            if (_repeated.Skill != skill) return;
            _held = _stretched = false;
            _late = 0f;
        }

        // The rest of a button that is up already is over: it goes up in the next frame.
        private void LetGo()
        {
            _late = 0f;
            if (_stretched) _holdUntil = float.NegativeInfinity;
        }

        internal void Released(int skill, float now, ushort seq = 0)
        {
            for (int i = 0; i < _open.Count; i++)
            {
                var press = _open[i];
                if (press.Cast || press.Skill != skill || press.ReleasedAt > 0f) continue;
                press.ReleasedAt = now;
                press.ReleasedSeq = seq;
                _open[i] = press;
            }
            if (_late <= 0f || _repeated.Skill != skill || _held) return;
            _held = _stretched = true;
            _holdUntil = now + _late;
            _late = 0f;
        }

        /// <summary>
        /// With each news of the host's wizard. met: the newest input it has met. casting: the button of the arcana
        /// that it is casting, or -1. The first news with a press says whether the press was a cast, unless it is in another one, or that one has just ended and the button is down there:
        /// a dash ends in a slide of a frame or more, in no cast, and only then the next one begins. Forgotten in that frame, a signature was on every screen but its player's
        /// (moments-random-fight 2026-12-31_01-03-25, 227.3 s).
        /// </summary>
        internal void HostCasts(ushort met, int casting, float now)
        {
            bool begins = casting >= 0 && casting != _hostCasts;
            _hostCasts = casting;
            for (int i = _open.Count - 1; i >= 0; i--)
            {
                var press = _open[i];
                if (press.Cast || !press.Cold || press.CastThereAt > 0f || (short)(met - press.Seq) < 0) continue;
                if (begins && press.Skill == casting)
                {
                    press.CastThereAt = now;
                    _open[i] = press;
                    begins = false;
                }
                // Still in the cast before it: a press whose release is late can begin its own after that.
                else if (casting < 0 ? !press.InCast || !IsDownThere(press, met) : casting == press.Skill) _open.RemoveAt(i);
            }
        }

        // The host's wizard has not met the release yet, which can be late or lost on its way.
        private static bool IsDownThere(Press press, ushort met) =>
            press.ReleasedAt <= 0f || press.ReleasedSeq != 0 && unchecked((short)(met - press.ReleasedSeq)) < 0;

        /// <summary>
        /// What to do now; ask again until it is None. newest: the own input sent last. ready: bit n = the own
        /// wizard could cast the arcana of button n now. played: gives back what a standstill took of the wait for the rest of a cooldown. It ended in the very frame
        /// in which the press was forgotten.
        /// </summary>
        internal Step Next(StunnedInput news, ushort newest, bool stunnedHere, float now, out Press press, int ready = 0, PlayedTime? played = null)
        {
            // Asked in every frame, so without a lambda: it makes garbage even when nothing is open.
            for (int i = _open.Count - 1; i >= 0; i--)
            {
                var p = _open[i];
                // Not a signature told in a dash that a blow ended: the host's wizard begins it out of its stun if the button is down there. Forgotten here, it was missing on its
                // player's screen alone (OrdersTests.ABlowBehindASignatureInADash).
                if (p.Cold && !p.Cast && (stunnedHere && !p.Signs || (p.CastThereAt > 0f ? (played?.Waited(p.CastThereAt, now) ?? now - p.CastThereAt) > ColdSec : (short)(news.Newest - p.Seq) >= Forgotten))) _open.RemoveAt(i);
            }
            LetGoOfOld(now);
            if (stunnedHere) LetGo();
            bool open = false;
            for (int i = 0; i < _open.Count; i++)
            {
                press = _open[i];
                bool answered = (short)(news.Newest - press.Seq) >= 0;
                open |= !press.Cast || !answered;
                if (press.Cast)
                {
                    if (!answered) continue;
                    bool refused = news.Refuses(press.Seq, press.Skill);
                    // The host's wizard can have met it in the middle of another cast, and say only at a blow that it began nothing with it. So it is kept for
                    // as long as the host speaks of it.
                    if (!refused && !news.IsPast(press.Seq)) continue;
                    _open.RemoveAt(i--);
                    if (refused) return Step.GiveBack;
                    continue;
                }
                if (_down) break; // one in a frame, as the host does it
                if (press.Cold)
                {
                    if (press.CastThereAt <= 0f || !stunnedHere && (ready & (1 << press.Skill)) == 0) continue;
                    _open.RemoveAt(i);
                    Repeat(press, now);
                    return stunnedHere ? Step.EndStunAndRepeat : Step.Repeat;
                }
                var fate = news.OfOwn(press.Seq, press.Skill, stunnedHere);
                if (press.Waits && !stunnedHere && now - press.At > WaitSec && fate == StunnedInput.Fate.Wait) fate = StunnedInput.Fate.Works;
                if (fate == StunnedInput.Fate.Wait) break;
                if (fate == StunnedInput.Fate.Ignored)
                {
                    _open.RemoveAt(i--);
                    continue;
                }
                if (fate == StunnedInput.Fate.CutShort)
                {
                    _open.RemoveAt(i);
                    return Step.Pay;
                }
                // A second one follows the first at the player's own pace.
                if (now < press.At + _delay) break;
                _open.RemoveAt(i);
                Repeat(press, now);
                return fate == StunnedInput.Fate.EndsStun ? Step.EndStunAndRepeat : Step.Repeat;
            }
            if (!open) _delay = 0f;
            press = default(Press);
            return Step.None;
        }

        // One waits behind a press that nobody answers any more: that one is forgotten, as if the player had gone on.
        private void LetGoOfOld(float now)
        {
            int next = -1;
            for (int i = 0; i < _open.Count && next < 0; i++) if (_open[i].Waits) next = i;
            for (int i = next - 1; i >= 0; i--)
                if (!_open[i].Cast && !_open[i].Cold && now - _open[i].At > WaitSec) _open.RemoveAt(i);
        }

        private void Repeat(Press press, float now)
        {
            press.Waits = false;
            _repeated = press;
            _delay = _repeatedLate = now - press.At;
            _down = true;
            _up = _worked = _stretched = false;
            _late = 0f;
            // Still held: from here on the real button counts.
            _held = press.ReleasedAt > 0f;
            _holdUntil = press.ReleasedAt + _delay;
        }

        /// <summary>The button that is down again in this frame, or -1.</summary>
        internal int Repeating => _down ? _repeated.Skill : -1;

        internal ushort RepeatedSeq => _repeated.Seq;
        /// <summary>For the log: how much longer the button that has just been let go counts as down (s).</summary>
        internal float HeldOn(float now) => _stretched ? _holdUntil - now : 0f;
        internal bool RepeatedCold => _repeated.Cold;
        /// <summary>That press is the signature, on the host too. Any other that is repeated is the ordinary arcana.</summary>
        internal bool RepeatedSigns => _repeated.Signs;

        /// <summary>The host's wizard cast with a press that waits for its cooldown here.</summary>
        internal bool WaitsForCooldown => _open.Exists(p => !p.Cast && p.CastThereAt > 0f);

        /// <summary>The host's wizard has begun the signature that was told in a dash (Press.Signs), and the own one not yet.</summary>
        internal bool WaitsToSign(int skill)
        {
            for (int i = 0; i < _open.Count; i++) if (_open[i].Signs && !_open[i].Cast && _open[i].CastThereAt > 0f && _open[i].Skill == skill) return true;
            return false;
        }

        /// <summary>The repeated press was a cast. The host may still meet it in the next stun.</summary>
        internal void RepeatWorked()
        {
            var press = _repeated;
            press.Cast = true;
            _worked = true;
            _open.Insert(0, press);
        }

        /// <summary>The repeated press came in the middle of another cast, mostly that of the press before it. It goes on as any press in a cast.</summary>
        internal void RepeatMetCast()
        {
            _repeated.Cold = _repeated.InCast = true;
            if (!_held) _late = _repeatedLate;
        }

        /// <summary>The own wizard has seen the buttons of this frame.</summary>
        internal void FrameOver(float now)
        {
            // Not every arcana lets another one follow at that moment. So it is tried again, for as long as the press counts.
            if (_down && _repeated.InCast && !_worked) _open.Insert(0, _repeated);
            _down = _up = false;
            if (!_held || now < _holdUntil) return;
            _held = _stretched = false;
            _up = true;
        }

        internal bool IsDown(int skill) => _down && _repeated.Skill == skill;
        internal bool IsHeld(int skill) => (_held || _down) && _repeated.Skill == skill;
        internal bool IsUp(int skill) => _up && _repeated.Skill == skill;

        /// <summary>Where the player aimed at the press that is repeated in this frame.</summary>
        internal bool Aims(out Vector2 aim)
        {
            aim = _repeated.Aim;
            return _down;
        }

        /// <summary>How close the pointer was at the press that is repeated in this frame (PointerNear).</summary>
        internal bool Points(out byte near)
        {
            near = _repeated.Near;
            return _down;
        }

        /// <summary>The press that is repeated in this frame was made without an aim.</summary>
        internal bool AimsNowhere => _down && _repeated.AimRests;

        internal void Clear()
        {
            _open.Clear();
            _hostCasts = -1;
            _delay = 0f;
            _down = _held = _up = _stretched = false;
            _late = _repeatedLate = 0f;
        }
    }
}
