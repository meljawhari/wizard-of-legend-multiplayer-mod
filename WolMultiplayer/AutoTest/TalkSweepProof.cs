#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // Everybody in the game who only talks, and every sign (2 instances). Both players go through all of them in a scene at
    // the same time, the guest from the other end of the list. Each talk must begin, hold the own wizard only, and end;
    // nobody may be held who talks with nobody; and it must cost nothing and change nothing, except that the museum's worker
    // at the course gives the four arcana to every wizard. Only a talk with that very person counts.
    // Whom the game itself lets nobody talk to: InteractionPlan.Silent. Anybody else without a way to talk to them is a fault.
    //   talk-sweep          hub, the hall before the last boss, the ending, the museum after it and the tutorial
    //   talk-sweep-versus   the lobby of versus
    // Not here: who sells or changes something (run-people, hub-places, room-npcs, menus-room), and the visitors of the
    // tutorial who move it on (tutorial-path).
    // In the ending each of the seven bosses must also strike its pose on this screen for the other player who speaks to it (RoomKeepers).
    // One line per class and side for the coverage list: interaction.<class>-<host or guest>.
    [Scenario("talk-sweep", 0)]
    [Scenario("talk-sweep-versus", 1)]
    internal sealed class TalkSweepProof : EndingRun
    {
        private const string TutorialScene = "Tutorial";
        private const float PosesWithinSec = 450f; // the step has 500
        private const float TalkLimitSec = 20f, OtherSideSec = 3f, FreeWithinSec = 1.5f;
        private const string Teacher = "MuseumWorker-Course", Taught = "WindSlashBasic|Dash|ShootFireArc|ShootFireball!"; // MuseumNpc.Exiting
        private const int MostOthers = 8; // talks with somebody who stands nearer, before a person is given up
        private static readonly string[] MovesOn = { "MuseumWorker-Lobby", "MuseumWorker-Arcana", "MuseumWorker-Signature", "MuseumFinalEventNpc" };
        private static readonly Vector2[] Sides = { new Vector2(0f, -0.8f), new Vector2(0.8f, 0f), new Vector2(-0.8f, 0f), new Vector2(0f, 0.8f) };

        // Where the guest wants to stand: the host decides where wizards are. After the last talk: what came of them.
        private readonly StageFile _guest = new StageFile("talk-sweep-guest");
        private readonly F4HostBootstrapper _versus;

        private List<Component>? _all;
        private readonly Dictionary<string, string> _failed = new Dictionary<string, string>(); // by class
        private int _next, _platinum;
        private float _talkStart, _heldSince = -1f;
        private bool _begun, _finished;
        private int _others; // talks with somebody else on the way to this one
        private float _otherSince = -1f;
        private string _after = ""; // how the wizards must look in the end
        private Vector2 _home;
        private Vector2? _wish; // guest: the host is to put its wizard there, then it goes there too
        private float _wishAt;
        private string _wished = ""; // host: the last wish of the guest

        public TalkSweepProof(IScenarioHost host, int versus) : base(host, "talk-sweep", players: 2, totalLimitSec: 2400f)
        {
            _versus = new F4HostBootstrapper(host, "versus-lobby", menuIndex: 2);
            if (_isHost) _guest.Clear();
            var steps = new List<Step> { new Step("join", 100f, Join) };
            if (versus == 1)
            {
                steps.Add(new Step("lobby", 80f, now => InLobby(now)));
                steps.Add(new Step("lobby-talk", 240f, TalkToAll, needed: false));
            }
            else
            {
                steps.Add(new Step("start", 80f, now => InOwnRoom(_start, now)));
                steps.Add(new Step("hub", 60f, now => Go(HubScene, now)));
                steps.Add(new Step("hub-talk", 400f, TalkToAll, needed: false));
                steps.Add(new Step("last-hall", 60f, now => Go(LastBossScene, now)));
                steps.Add(new Step("last-hall-talk", 100f, TalkToAll, needed: false));
                steps.Add(new Step("run", 10f, BeginRun));
                steps.Add(new Step("ending", 60f, now => Go(EndingScene, now)));
                steps.Add(new Step("ending-bosses", 120f, Ending));
                steps.Add(new Step("ending-talk", 500f, TalkToAll, needed: false));
                steps.Add(new Step("museum", 100f, Museum));
                steps.Add(new Step("museum-talk", 500f, TalkToAll, needed: false));
                steps.Add(new Step("tutorial", 60f, now => Go(TutorialScene, now)));
                steps.Add(new Step("tutorial-talk", 1200f, TalkToAll, needed: false));
            }
            steps.Add(new Step("leave", 25f, Leave));
            Steps = steps.ToArray();
        }

        // The hub shows everybody to a save that has beaten the last boss.
        protected override void BeforeRun()
        {
            foreach (string boss in new[] { "EarthBoss", "FireBoss", "IceBoss", "FinalBoss" }) GameDataManager.gameData.gameStats.EnemyDefeated(boss);
            GameDataManager.Save(false, false);
        }

        protected override void StepBegins()
        {
            _all = null;
            _next = 0;
            _begun = _finished = false;
            _others = 0;
            _otherSince = -1f;
            _heldSince = -1f;
            _failed.Clear();
            _wish = null;
        }

        private bool InLobby(float now)
        {
            if (_versus.Pump(now) == F4HostBootstrapper.Status.Failed) { End(); return false; }
            return Held(SceneName == LobbyScene && Ready, 2f, now);
        }

        private bool Go(string scene, float now)
        {
            if (_isHost && Once(now, 2f)) GameController.LoadLevel(scene);
            if (ArrivedWithoutWizards(scene) && !_start.PumpRejoin(now)) { End(); return false; }
            return Held(Arrived(scene) && !DialogManager.dialogInProgress && AllWizards(p => !Paused(p)), 3f, now);
        }

        // As on the way from the hub to the first floor. The ending asks who has won.
        private bool BeginRun(float now)
        {
            if (Once(now, 1f)) RunData.InitRun();
            return _acted;
        }

        private bool Museum(float now)
        {
            if (_isHost && SceneName == EndingScene && Once(now, 2f)) GameController.LoadLevel(EpilogueScene);
            return Epilogue(now);
        }

        // -- The talks --------------------------------------------------------------------------------

        // Somebody who sells something has a class of their own; in the ending they only talk.
        private static bool OnlyTalks(Npc npc) =>
            (SceneName == EndingScene || npc.GetType() == typeof(Npc) || npc is MuseumNpc) && !MovesOn.Contains(npc.myDialogID);

        private static List<Component> Everybody() =>
            SceneThings.All<Npc>().Where(OnlyTalks).Cast<Component>().Concat(SceneThings.All<MuseumPlacard>().Cast<Component>())
                .OrderBy(c => c.transform.position.y).ThenBy(c => c.transform.position.x).ThenBy(c => c.name, StringComparer.Ordinal).ToList();

        private static string NameOf(Component c)
        {
            string id = c is Npc npc ? npc.myDialogID : ((MuseumPlacard)c).dialogID;
            return string.IsNullOrEmpty(id) ? c.name : id;
        }

        // Npc.OnTriggerStay2D is the only way in.
        private static bool Notices(Component c) => !(c is Npc) || c.GetComponent<Collider2D>().enabled;

        private void LeaveOutSilent()
        {
            string[] silent = _all!.Where(c => !Notices(c)).Select(c => c.name).ToArray();
            _all!.RemoveAll(c => !Notices(c));
            string differ = InteractionPlan.SilentDiffer(SceneName, silent);
            if (differ != "") Wrong("people whom nobody can talk to: " + differ);
            foreach (SilentPeople some in InteractionPlan.Silent.Where(s => s.Scene == SceneName))
                _host.Note("silent", $"{some.Scene} {some.Name} x{some.Count}: {some.Reason}");
        }

        private string LooksAfter()
        {
            if (!_all!.Any(c => NameOf(c) == Teacher)) return Looks();
            return string.Join(" ", Enumerable.Range(0, Players).Select(slot => Wizard(slot)!.outfitID + "/" + Taught).ToArray());
        }

        private readonly HashSet<string> _posed = new HashSet<string>(); // for the other player

        protected override void EveryFrame()
        {
            base.EveryFrame();
            if (StepName != "ending-talk" || _all == null) return;
            foreach (Component one in _all)
                if (one is BossNpc boss && boss != null && RoomKeepers.PosesForFriend(boss)) _posed.Add(boss.myDialogID);
        }

        private bool TalkToAll(float now)
        {
            KeepPartyUnhurt();
            if (_all == null)
            {
                _all = Everybody();
                LeaveOutSilent();
                if (!_isHost) _all.Reverse();
                if (_all.Count == 0) Wrong("there is nobody here");
                _after = LooksAfter();
                _platinum = Player.platWallet.balance;
                _talkStart = now;
                _home = Wizard(_slot)!.transform.position;
            }
            PlaceGuest(now);
            Player me = Wizard(_slot)!;
            if (_wish != null)
            {
                // Going there first would show the wizard elsewhere than on the host's screen.
                bool there = ((Vector2)PlayerStateSync.LastStreamPos[_slot] - _wish.Value).magnitude <= Reach;
                if (!there && now - _wishAt < OtherSideSec) return false; // later: something stands there, try another side
                if (there) Place(me, _wish.Value);
                _wish = null;
            }
            if (_next < _all.Count)
            {
                Component one = _all[_next];
                if (one == null) Next(now);
                else if (one is Npc npc) TalkTo(npc, me, now);
                else Read((MuseumPlacard)one, me, now);
                return false;
            }

            // The other player may still be talking. That must not hold this wizard.
            bool held = Paused(me) || DialogManager.dialogInProgress;
            if (!held) _heldSince = -1f;
            else if (_heldSince < 0f) _heldSince = now;
            else if (now - _heldSince > FreeWithinSec && !_ownDone) Wrong("held, or a text on the screen, although this player talks with nobody");
            if (!_finished)
            {
                _finished = true;
                if (Looks() != _after) Wrong($"the wizards are {Looks()} after the talks, not {_after}");
                if (Player.platWallet.balance != _platinum) Wrong($"talking has cost {_platinum - Player.platWallet.balance} gems");
                if (!_isHost) _guest.Write(StepName + "|end|" + string.Join(";", _failed.Select(f => f.Key + "=" + f.Value).ToArray()));
            }
            _report = $"{_all.Count(c => !(c is MuseumPlacard))} people, {_all.Count(c => c is MuseumPlacard)} signs";
            if (StepName == "ending-talk" && !_ownDone)
            {
                // The other one may still be at it.
                string[] still = _all.OfType<BossNpc>().Select(b => b.myDialogID).Where(id => !_posed.Contains(id)).ToArray();
                if (still.Length > 0 && now - _stepStart < PosesWithinSec) return false;
                if (still.Length > 0) Wrong("struck no pose here for the other player: " + string.Join(" ", still));
            }
            if (!_isHost) return !held;
            string[] end = _guest.Read().Split('|');
            if (held || end.Length != 3 || end[0] != StepName || end[1] != "end") return false;
            if (!_ownDone) Tell(end[2]);
            return true;
        }

        private void Tell(string guestFailed)
        {
            foreach (string kind in _all!.Where(c => c != null).Select(c => c.GetType().Name).Distinct())
            {
                Line(kind + "-host", _failed.TryGetValue(kind, out string own) ? own : "");
                Line(kind + "-guest", guestFailed.Split(';').FirstOrDefault(f => f.StartsWith(kind + "=")) ?? "");
            }
        }

        private void Line(string name, string wrong)
        {
            if (wrong == "") _host.Pass("interaction." + name, StepName);
            else _host.Fail("interaction." + name, $"{StepName}: {wrong}");
        }

        private void Next(float now)
        {
            _next++;
            _others = 0;
            _otherSince = -1f;
            _begun = false;
            _talkStart = now;
        }

        private void GiveUp(Component one, string why, float now)
        {
            Wrong($"{NameOf(one)}: {why}");
            string kind = one.GetType().Name;
            _failed[kind] = (_failed.TryGetValue(kind, out string old) ? old + ", " : "") + NameOf(one);
            Next(now);
        }

        private void Stand(Player me, Vector2 spot)
        {
            if (_isHost) { Place(me, spot); return; }
            _wish = spot;
            _wishAt = Time.unscaledTime;
            _guest.Write(string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}", StepName, spot.x, spot.y));
        }

        private void PlaceGuest(float now)
        {
            if (!_isHost) return;
            string text = _guest.Read();
            if (text == _wished && !Due(now)) return;
            _wished = text;
            string[] wish = text.Split('|');
            Player? guest = Wizard(1);
            if (guest == null || wish.Length != 3 || wish[0] != StepName || wish[1] == "end") return;
            var spot = new Vector2(float.Parse(wish[1], CultureInfo.InvariantCulture), float.Parse(wish[2], CultureInfo.InvariantCulture));
            if (((Vector2)guest.transform.position - spot).magnitude > Reach) Place(guest, spot);
        }

        private void TalkTo(Npc npc, Player me, float now)
        {
            if (Paused(me) && !_begun)
            {
                _begun = DialogManager.dialogInProgress && DialogManager.currentDialogID == npc.myDialogID && npc.player == me;
                if (!_begun && _otherSince < 0f) _otherSince = now; // somebody else, StepRun answers them too
            }
            else if (_begun && !Paused(me) && !DialogManager.dialogInProgress) { Next(now); return; }
            if (_begun) _otherSince = -1f;
            if (_otherSince >= 0f)
            {
                if (now - _otherSince > TalkLimitSec) { GiveUp(npc, "somebody else's talk does not end", now); return; }
                if (Paused(me) || DialogManager.dialogInProgress) return;
                _talkStart += now - _otherSince;
                _otherSince = -1f;
                if (++_others > MostOthers) { GiveUp(npc, "somebody else always answers", now); return; }
            }
            float age = now - _talkStart;
            if (age > TalkLimitSec) { GiveUp(npc, _begun ? "the talk does not end" : "no talk begins", now); return; }
            if (_begun) return; // StepRun answers
            Vector2 spot = (Vector2)npc.transform.position + Sides[(_others + (int)(age / OtherSideSec)) % Sides.Length];
            if (((Vector2)me.transform.position - spot).magnitude > Reach) Stand(me, spot);
            else _tap = "Interact";
        }

        private void Read(MuseumPlacard sign, Player me, float now)
        {
            bool shown = DialogManager.dialogInProgress && DialogManager.currentDialogID == sign.dialogID;
            if (shown)
            {
                if (Paused(me)) { GiveUp(sign, "a sign holds the wizard", now); return; }
                Next(now);
                Stand(me, _home); // the text closes when the wizard goes away
                return;
            }
            if (now - _talkStart > TalkLimitSec) { GiveUp(sign, "it shows no text", now); return; }
            Vector2 spot = sign.GetComponent<Collider2D>().bounds.center;
            if (((Vector2)me.transform.position - spot).magnitude > Reach) Stand(me, spot);
            else if ((int)sign.requiredFacingDirection != AnyDirection && me.facingDirection != sign.requiredFacingDirection)
            {
                me.facingDirection = sign.requiredFacingDirection;
                WizardFacing.StandAsItLooks(me); // as if it had walked there
            }
        }

        private const int AnyDirection = 4; // MuseumPlacard.IsFacingPlacard
    }
}
#endif
