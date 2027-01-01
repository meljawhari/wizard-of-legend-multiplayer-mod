#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // cast-hands          in the hub
    // cast-hands-versus   in the arena
    // Each player holds the button of Wind Slash for two swings, and presses that of Fire Arc in turn. Before each press every screen
    // turns the hand of the other wizard's copy the wrong way round, as a stroke more or fewer would. The copy must still strike
    // with the hand that its player sees, or the swing comes from the other side and the arc bends the other way.
    //
    // Just before each press of Wind Slash the player says the name of the fourth swing of that press, too early, as an older cast could have had it while names were sums of
    // 13 bits, and then that of its last cast once more: so they lay in versus-match 2026-12-31_00-43-53, 256.7 s, where chance did it. Since names are exact only the numbers of the inputs that
    // start over can bring this about. The copies must still strike twice and not make up for two more. Before one press
    // a word of another arcana follows instead: then the older one lies right after the last cast, and the copies would number their swings from it on.
    //
    // The player lets go after two swings, not three: a copy makes up for a swing only within 250 ms (PressQueue.OwedMs), the next one comes 0.2 s after the second, and the third,
    // the finisher, lasts 0.45 s. With three the copies believed the old word ("3 of 5 casts begun here") and still could not strike once more (rehearsal of 02:34).
    //
    // Without the fix: in Network/ToldHands.cs let ToldHands.Hear begin with "return;".
    // Expected then: both every-cast-with-the-same-hand checks fail, and hands-were-wrong passes.
    // Without the fix for older words: let ToldHands.IsSince return true.
    // Expected then: both no-swing-its-player-never-made checks fail, and every-cast-with-the-same-hand with them (the press with the other word; a stroke too many turns the hand).
    [Scenario("cast-hands")]
    [Scenario("cast-hands-versus")]
    internal sealed class CastHandsProof : SweepSession, IAutoTestScenario
    {
        private static readonly string[] Arcana = { "WindSlashBasic", "ShootFireArc" };
        private static readonly int[] Buttons = { 0, 2 };
        private const int Series = 10, SwingsEach = 2;
        private const int NameOfSwing = SwingsEach + 2, OtherCast = 99, OtherWordAt = 4 /* which of the series */, InputsAhead = 12, InputsBetween = 6;
        private const float LimitSec = 90f, SettleSec = 1f, PauseSec = 0.6f;

        private bool _go, _down;
        private int _series, _begun, _seenCasts, _spoilt;
        private float _nextAt;
        // Of each wizard: the button and its press, and the hand of the next stroke after each cast since.
        private readonly Dictionary<string, string>[] _hands = { new Dictionary<string, string>(), new Dictionary<string, string>() };
        // Of each wizard: the press of Wind Slash and the number of its last swing that struck.
        private readonly Dictionary<ushort, int>[] _struck = { new Dictionary<ushort, int>(), new Dictionary<ushort, int>() };
        private ushort _planned; // the input that will have the next press of Wind Slash, 0 = none
        private int _oldWords;
        private ulong _lastWord; // of the own wizard's last cast
        private string _guestSaid = "";

        public CastHandsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            CastHands.OnShown = Note;
            InputCapture.SetScriptedProvider(Poll);
        }

        private void Note(int slot, Player.SkillState cast, int number, bool hand)
        {
            int skill = Array.IndexOf(cast.parent.assignedSkills, cast);
            if (!_go || slot >= _hands.Length || !Buttons.Contains(skill)) return;
            string key = skill + "/" + AttackDice.LastCast(slot, skill).Press;
            _hands[slot].TryGetValue(key, out string before);
            before ??= "";
            // Said again when the word comes after the beginning.
            _hands[slot][key] = before.Substring(0, Math.Min(before.Length, number - 1)) + (hand ? "F" : "B");
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            Order("go");
            yield return Within(LimitSec, () => _series >= Series && GuestSays().StartsWith(Series + ";", StringComparison.Ordinal));
            yield return Wait(SettleSec);
            _guestSaid = GuestSays();
        }

        private string Seen() => $"{_series};{_spoilt};" + string.Join(";", _hands.Select(all => string.Join(",", all.Select(p => p.Key + ":" + p.Value).ToArray())).ToArray())
            + $";{_oldWords};" + string.Join(";", _struck.Select(all => string.Join(",", all.Select(p => p.Key + ":" + p.Value).ToArray())).ToArray());

        private void NoteStrokes()
        {
            for (int slot = 0; slot < _struck.Length; slot++)
                if (Wizard(slot).fsm?.currentState is Player.MeleeAttackState swing && swing.attackExecuted && ReferenceEquals(swing, Wizard(slot).assignedSkills[Buttons[0]]))
                {
                    var cast = AttackDice.LastCast(slot, Buttons[0]);
                    _struck[slot][cast.Press] = cast.Number;
                }
        }

        /// <summary>The words of the older casts are said, and this input is the one whose press they were chosen for.</summary>
        private bool OldWordsAreSaid()
        {
            ushort next = NetManager.NextInputSeq, blow = WizardHitSync.LastBlow(InputCapture.LocalSlot);
            int left = unchecked((short)(_planned - next));
            if (_planned == 0 || left < 0)
            {
                if (_planned == 0) _lastWord = CastHands.OwnWord; // not one that this test said, if the plan is made anew
                _planned = unchecked((ushort)(next + InputsAhead));
                CastHands.SayInstead(HandWord.NameOf(Buttons[0], _planned, blow, NameOfSwing));
                return false;
            }
            if (left == InputsBetween) CastHands.SayInstead(_lastWord == 0 || _series == OtherWordAt ? HandWord.NameOf(Buttons[1], _planned, blow, OtherCast) : _lastWord);
            if (left > 0) return false;
            _planned = 0;
            _oldWords++;
            return true;
        }

        private static bool Has(Player wizard) =>
            Enumerable.Range(0, Buttons.Length).All(i => PlayerConfigSync.Is(wizard.assignedSkills[Buttons[i]], new RunArcana { Id = Arcana[i] }));

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            if (!Has(Wizard(0)) || !Has(Wizard(Guest)))
            {
                if (isNew && !Has(Own)) Equip();
                return;
            }
            _go = true;
            Answer(order, Seen());
        }

        private static void Equip()
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            for (int i = 0; i < Buttons.Length; i++) Wardrobe.Put(arcana, Buttons[i], new RunArcana { Id = Arcana[i] });
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            var state = new InputState();
            if (!_go || GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return state;
            NoteStrokes();
            state.AimVector = _series % 4 < 2 ? Vector2.right : Vector2.down;
            float now = Time.unscaledTime;
            int skill = Buttons[_series % Buttons.Length], wanted = skill == 0 ? SwingsEach : 1;
            string button = InputCapture.GameplayActions[skill];
            if (_down)
            {
                int casts = AttackDice.CastsSincePress(InputCapture.LocalSlot, skill);
                if (ReferenceEquals(Own.fsm.currentState, Own.assignedSkills[skill]) && casts != _seenCasts)
                {
                    _seenCasts = casts;
                    _begun++;
                }
                bool held = _begun < wanted && now < _nextAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                if (held) return state;
                _down = false;
                _series++;
                _begun = 0;
                _nextAt = now + PauseSec;
                return state;
            }
            var other = Wizard(1 - InputCapture.LocalSlot);
            if (_series >= Series || now < _nextAt || !IsFree(Own) || !IsFree(other) || !Own.assignedSkills[skill].IsReady()) return state;
            if (skill == Buttons[0] && !OldWordsAreSaid()) return state;
            CastHands.Spoil(other);
            _spoilt++;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = true;
            _begun = _seenCasts = 0;
            _nextAt = now + 3f;
            return state;
        }

        // Host: compares each press as far as both screens show it.
        private static void Compare(string own, string other, out int same, out int apart)
        {
            same = apart = 0;
            var there = other.Split(',').Select(p => p.Split(':')).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
            foreach (string[] press in own.Split(',').Select(p => p.Split(':')).Where(p => p.Length == 2))
            {
                if (!there.TryGetValue(press[0], out string hands)) continue;
                for (int i = 0; i < Math.Min(hands.Length, press[1].Length); i++)
                    if (hands[i] == press[1][i]) same++;
                    else apart++;
            }
        }

        protected override void Judge(bool isHost)
        {
            CastHands.OnShown = null;
            if (!isHost) return; // the host asks the guest
            string[] here = Seen().Split(';'), there = _guestSaid.Split(';');
            if (there.Length != 7)
            {
                Test.Fail("every-cast-with-the-same-hand", $"the guest's answer is '{_guestSaid}'");
                return;
            }
            string all = $"host {Seen()}, guest {_guestSaid}";
            const int Enough = Series / 2 * SwingsEach; // of 15 casts
            Compare(there[3], here[3], out int same, out int apart);
            Check("every-cast-with-the-same-hand", apart == 0 && same >= Enough, $"the guest's wizard: {same} casts the same on the host, {apart} not; {all}");
            Compare(here[2], there[2], out same, out apart);
            Check("every-cast-with-the-same-hand-on-the-guest", apart == 0 && same >= Enough, $"the host's wizard: {same} casts the same on the guest, {apart} not; {all}");
            CheckStrokes("no-swing-its-player-never-made", there[6], here[6]);
            CheckStrokes("no-swing-its-player-never-made-on-the-guest", here[5], there[5]);
            bool said = _oldWords >= Series / 2 && there[4] == here[4];
            Check("older-words-were-said", said, $"{(said ? "" : "nothing was tested, too few older words: ")}{_oldWords} times on the host, {there[4]} on the guest");
            Check("hands-were-wrong", _spoilt >= Series && there[1] == here[1], $"{_spoilt} times on the host, {there[1]} on the guest");
        }

        // Host: how often a wizard struck with each press of Wind Slash, on its own screen and on the other.
        private void CheckStrokes(string name, string own, string other)
        {
            Dictionary<string, int> Of(string said) => said.Split(',').Select(p => p.Split(':')).Where(p => p.Length == 2).ToDictionary(p => p[0], p => int.Parse(p[1]));
            Dictionary<string, int> mine = Of(own), its = Of(other);
            var both = mine.Keys.Where(its.ContainsKey).ToList();
            Check(name, both.Count >= Series / 2 && both.All(press => its[press] <= mine[press]), $"{(both.Count >= Series / 2 ? "" : "too few presses on both screens; ")}press and strokes on its own screen {own}, on the other {other}");
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }
    }
}
#endif
